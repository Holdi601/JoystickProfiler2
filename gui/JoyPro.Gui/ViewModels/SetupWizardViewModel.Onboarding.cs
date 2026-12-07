using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using JoyPro.Setup;

namespace JoyPro.Gui.ViewModels;

// The wizard's start and end for a new user (docs/setup-wizard.md#start-and-end, owner list 2026-11-28 items 4, 12, 19):
//   - start: with no profile open, where the profile is saved (a suggestion the user can change), asked on the first
//     screen and made before any work that needs it; and for every picked game that already has binds of the user's
//     own: keep them (they are imported into JoyPro as they are, the layout fills the gaps), ignore the game for this
//     layout, or let JoyPro propose its own layout for it;
//   - end: after Apply, one last screen: where the profile is saved (and a copy under another name), write the layout to
//     the games now (one game at a time, each with its backup), pictures of the layout (PNG or one PDF), Done.
public sealed partial class SetupWizardViewModel
{
    // ---- set by the main window ----

    // Makes the profile at the path (null: done; else the reason, said in the wizard's status).
    public Func<string, Task<string?>>? CreateProfile { get; set; }

    // "Keep my binds": imports the game's binds into the profile (true: done); the aircraft to take (DCS folders), null =
    // the whole game.
    public Func<string, IReadOnlyList<string>?, Task<bool>>? ImportGame { get; set; }

    // Writes the profile into one game (the main window's export with its one plain question); the result line.
    public Func<string, Task<(bool Ok, string Message)>>? WriteGame { get; set; }

    // The open profile (for the last screen).
    public Func<string>? ProfilePathSource { get; set; }

    // The profile's relations after Apply (the Start page counts the same: the wizard's "functions placed" and "binds
    // kept" are not relations, a kept bind and a new function on one input are one relation).
    public Func<int>? RelationCountSource { get; set; }

    // "Save a copy as...": the window asks for the file, the main window copies the profile (and works on the copy).
    public Func<string, Task>? SaveProfileCopy { get; set; }

    public Action<string>? OpenFolder { get; set; }

    // "Done": the main window shows the result (the window closes itself).
    public Action? Finished { get; set; }

    // ---- start: the profile ----

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AsksProfileTarget))]
    private bool needsProfile;

    [ObservableProperty]
    private string profileTarget = string.Empty;

    public bool AsksProfileTarget => NeedsProfile;

    // No profile is open: the wizard asks where to save it (the suggestion stays editable).
    public void UseNoProfile(string suggestedPath)
    {
        NeedsProfile = true;
        ProfileTarget = suggestedPath;
    }

    // ---- start: the binds the picked games already have ----

    private Task? bindsLook;

    // The engine's look at the games (engine setup games, read only): which ones have binds of the user's own. Once per
    // wizard; the start screens wait for it.
    public Task LookAtGameBindsAsync() => bindsLook ??= LookAtGameBindsCoreAsync();

    private async Task LookAtGameBindsCoreAsync()
    {
        foreach (SetupGameChoice game in Games)
            game.Changed = RaiseBindsQuestion;
        string ids = string.Join(",", Games.Select(g => g.GameId));
        if (ids.Length == 0)
            return;
        EngineCommandResult? result = await runEngine(["setup", "games", "--games", ids, "--status-only"], true, false, T("Looking at the binds your games already have..."), true);
        if (result == null || result.ExitCode != 0)
            return;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(MainWindowViewModel.ExtractJsonPayload(result.StandardOutput));
            foreach (JsonElement item in Array(doc.RootElement, "Games"))
            {
                string id = item.TryGetProperty("Game", out JsonElement g) ? g.GetString() ?? string.Empty : string.Empty;
                string status = item.TryGetProperty("Status", out JsonElement s) ? s.GetString() ?? string.Empty : string.Empty;
                int binds = item.TryGetProperty("GameBinds", out JsonElement b) && b.TryGetInt32(out int n) ? n : 0;
                SetupGameChoice? game = Games.FirstOrDefault(c => string.Equals(c.GameId, id, StringComparison.OrdinalIgnoreCase));
                if (game == null)
                    continue;
                game.OwnBinds = status == "game" ? Math.Max(1, binds) : 0; // nonloc (engine status)
                // Per aircraft (DCS: one folder per aircraft and seat; an engine without them: the game as a whole).
                Dictionary<string, int> byAircraft = new(StringComparer.OrdinalIgnoreCase);
                if (game.HasOwnBinds && item.TryGetProperty("GameBindsByAircraft", out JsonElement planes) && planes.ValueKind == JsonValueKind.Object)
                {
                    foreach (JsonProperty plane in planes.EnumerateObject())
                    {
                        if (plane.Value.TryGetInt32(out int count) && count > 0 && !string.Equals(plane.Name, game.GameId, StringComparison.OrdinalIgnoreCase))
                            byAircraft[plane.Name] = count;
                    }
                }
                aircraftBinds[game.GameId] = byAircraft;
            }
        }
        catch (JsonException)
        {
            // Not read: no question (the plan keeps every bind of the profile anyway).
        }
        await NameAircraftBindsAsync();
        RaiseBindsQuestion();
    }

    // The games whose import takes single aircraft (engine dcs import --plane).
    internal static readonly IReadOnlySet<string> PerAircraftGames = new HashSet<string>(["DCS"], StringComparer.OrdinalIgnoreCase);

    // The binds per aircraft folder of each game (engine setup games: GameBindsByAircraft).
    private readonly Dictionary<string, Dictionary<string, int>> aircraftBinds = new(StringComparer.OrdinalIgnoreCase);

    // The per-aircraft rows of the games whose binds sit in several aircraft: seats folded into their aircraft (DCS's
    // AH-64D pilot and gunner folders are one AH-64D), named like the priority tree names them.
    private async Task NameAircraftBindsAsync()
    {
        // (only DCS for now: its import takes single aircraft; the other games' imports take the whole game)
        List<SetupGameChoice> several = Games.Where(g => g.HasOwnBinds && PerAircraftGames.Contains(g.GameId) && aircraftBinds.TryGetValue(g.GameId, out var planes) &&
                                                         planes.Keys.Select(SeatGroups.BaseKey).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1).ToList();
        if (several.Count == 0)
            return;
        Dictionary<string, string> names = await AircraftNamesAsync(several.Select(g => g.GameId).ToList());
        foreach (SetupGameChoice game in several)
        {
            game.SetAircraftBinds(aircraftBinds[game.GameId].GroupBy(p => SeatGroups.BaseKey(p.Key), StringComparer.OrdinalIgnoreCase)
                .Select(g => (g.Key, names.TryGetValue(g.Key, out string? name) ? name : g.Key, g.Sum(p => p.Value))));
            foreach (SetupAircraftBinds row in game.AircraftBinds)
                row.Folders = aircraftBinds[game.GameId].Keys.Where(k => string.Equals(SeatGroups.BaseKey(k), row.Key, StringComparison.OrdinalIgnoreCase)).ToList();
        }
    }

    // The names of the aircraft of these games (engine setup aircraft, read quietly; the aircraft of the priority step
    // when they are read already): folded key -> name.
    private async Task<Dictionary<string, string>> AircraftNamesAsync(IReadOnlyList<string> games)
    {
        Dictionary<string, string> names = new(StringComparer.OrdinalIgnoreCase);
        IEnumerable<SetupAircraftItem> known = allAircraft;
        if (!games.All(g => allAircraft.Any(a => string.Equals(a.Game, g, StringComparison.OrdinalIgnoreCase))))
        {
            EngineCommandResult? result = await runEngine(["setup", "aircraft", "--games", string.Join(",", games)], false, false, T("Reading the aircraft of your games..."), true);
            List<SetupAircraftItem> read = [];
            if (result != null && result.ExitCode == 0)
            {
                try
                {
                    using JsonDocument doc = JsonDocument.Parse(MainWindowViewModel.ExtractJsonPayload(result.StandardOutput));
                    foreach (JsonElement item in Array(doc.RootElement, "Aircraft"))
                        read.Add(new SetupAircraftItem(Text(item, "Key"), Text(item, "Game"), Text(item, "ClassTitle"), Text(item, "Name"), Text(item, "Module"), false, -1, Bool(item, "Seat")));
                }
                catch (JsonException)
                {
                }
            }
            known = read;
        }
        // The aircraft's own entry (not a seat) names it: "AH-64D Block II" for AH-64D_BLK_II_PLT and _CPG.
        foreach (SetupAircraftItem plane in known.OrderBy(a => a.Seat ? 1 : 0))
            names.TryAdd(SeatGroups.BaseKey(plane.Key), plane.Name.Length > 0 ? plane.Name : plane.Key);
        return names;
    }

    // The aircraft keys the plan leaves out (games whose binds the user ignores for some aircraft): every aircraft of the
    // priority tree whose answer is "ignore". Empty: nothing left out.
    internal HashSet<string> IgnoredAircraftKeys()
    {
        HashSet<string> ignored = new(StringComparer.OrdinalIgnoreCase);
        foreach (SetupGameChoice game in Games.Where(g => g.LeavesAircraftOut))
        {
            foreach (SetupAircraftItem plane in allAircraft.Where(a => string.Equals(a.Game, game.GameId, StringComparison.OrdinalIgnoreCase) && a.Key != a.Game))
            {
                if (!game.IncludesAircraft(SeatGroups.BaseKey(plane.Key)))
                    ignored.Add(plane.Key);
            }
        }
        return ignored;
    }

    // The write into a game leaves an aircraft out (its answer is "ignore"): the main window's export unticks it.
    public bool WritesAircraft(string gameId, string plane)
    {
        SetupGameChoice? game = Games.FirstOrDefault(g => string.Equals(g.GameId, gameId, StringComparison.OrdinalIgnoreCase));
        return game == null || !game.LeavesAircraftOut || game.IncludesAircraft(SeatGroups.BaseKey(plane));
    }

    public bool LeavesAircraftOutOf(string gameId) => Games.Any(g => string.Equals(g.GameId, gameId, StringComparison.OrdinalIgnoreCase) && g.LeavesAircraftOut);

    public IEnumerable<SetupGameChoice> GamesWithBindsQuestion => Games.Where(g => g.AsksAboutBinds);

    public bool HasBindsQuestion => Games.Any(g => g.AsksAboutBinds);

    private void RaiseBindsQuestion()
    {
        OnPropertyChanged(nameof(GamesWithBindsQuestion));
        OnPropertyChanged(nameof(HasBindsQuestion));
        InvalidatePlan();
    }

    // Before the first step that needs them: the profile (when none is open), then the import of every game whose binds
    // the user keeps. False (the status says why) when something did not work; the user stays on the screen.
    internal async Task<bool> PrepareStartAsync()
    {
        await LookAtGameBindsAsync();
        if (NeedsProfile && CreateProfile != null)
        {
            if (ProfileTarget.Trim().Length == 0)
            {
                Status = T("Say where JoyPro should save your profile.");
                return false;
            }
            IsWorking = true;
            Status = T("Making your profile...");
            string? error;
            try
            {
                error = await CreateProfile(ProfileTarget);
            }
            finally
            {
                IsWorking = false;
            }
            if (error != null)
            {
                Status = error;
                return false;
            }
            NeedsProfile = false;
            Status = string.Empty;
        }
        foreach (SetupGameChoice game in Games.Where(g => g.IsChosen && g.HasOwnBinds && !g.Imported).ToList())
        {
            if (ImportGame == null)
                break;
            // Keep: the whole game, or (answers per aircraft) only the aircraft whose binds the user keeps.
            IReadOnlyList<string>? planes = game.KeptAircraft();
            if (planes is { Count: 0 })
                continue;
            IsWorking = true;
            Status = T("Taking your {0} binds into JoyPro...", game.Name);
            bool ok;
            try
            {
                ok = await ImportGame(game.GameId, planes);
            }
            finally
            {
                IsWorking = false;
            }
            if (!ok)
            {
                Status = T("Your binds of {0} could not be read. Pick \"Ignore this game\" or \"Let JoyPro propose its own layout\" for it, or try again.", game.Name);
                return false;
            }
            game.Imported = true;
            Status = T("Your {0} binds are in JoyPro now. The layout only fills the gaps.", game.Name);
        }
        RaiseBindsQuestion();
        return true;
    }

    // ---- the quick path's first card: the same two questions ----

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StepHeading))]
    private bool quickAsksStart;

    private bool quickStartAnswered;

    private void AskQuickStart()
    {
        QuickAsksStart = true;
        CurrentStep = 0;
        Status = string.Empty;
        QuickSummary = NeedsProfile && HasBindsQuestion
            ? T("Two questions first. Then JoyPro does the rest by itself.")
            : NeedsProfile
                ? T("One question first: where should JoyPro save your setup? Then it does the rest by itself.")
                : T("One question first: some of your games already have binds. Then JoyPro does the rest by itself.");
    }

    [RelayCommand]
    private async Task QuickStartNextAsync()
    {
        if (!await PrepareStartAsync())
            return;
        quickStartAnswered = true;
        QuickAsksStart = false;
        await RunQuickAsync();
    }

    // The quick path stops at its first card when it has a question (no profile, or games with binds of their own).
    private async Task<bool> QuickStartQuestionsAsync()
    {
        if (quickStartAnswered)
            return false;
        await LookAtGameBindsAsync();
        if (!NeedsProfile && !HasBindsQuestion)
        {
            quickStartAnswered = true;
            return false;
        }
        AskQuickStart();
        return true;
    }

    // ---- end: the last screen ----

    public bool ShowsFinish => Applied && IsReviewStep;

    // The review list stays reachable from the last screen ("Show the list again").
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsFinishPanel), nameof(ShowsReviewPanel))]
    private bool reviewAgain;

    public bool ShowsFinishPanel => ShowsFinish && !ReviewAgain;

    public bool ShowsReviewPanel => IsReviewStep && !ShowsFinishPanel;

    [RelayCommand]
    private void ToggleReviewAgain()
    {
        ReviewAgain = !ReviewAgain;
        OnPropertyChanged(nameof(ReviewAgainText));
    }

    public string ReviewAgainText => ReviewAgain ? T("Back to: what next?") : T("Show the list again");

    // Apply is the step's main button until it ran (afterwards the last screen has the next steps).
    public bool ShowsApply => IsReviewStep && !Applied;

    partial void OnAppliedChanged(bool value)
    {
        ReviewAgain = false;
        if (value)
            BuildWriteGames();
        if (QuickMode)
            UpdateQuickSummary();
        RaiseFinish();
    }

    internal void RaiseFinish()
    {
        UpdateSteps();
        OnPropertyChanged(nameof(ShowsApply));
        OnPropertyChanged(nameof(ShowsBack));
        OnPropertyChanged(nameof(ReviewAgainText));
        OnPropertyChanged(nameof(ShowsFinish));
        OnPropertyChanged(nameof(ShowsFinishPanel));
        OnPropertyChanged(nameof(ShowsReviewPanel));
        OnPropertyChanged(nameof(StepHeading));
        OnPropertyChanged(nameof(ProfileSavedText));
        OnPropertyChanged(nameof(ShowsWriteGames));
    }

    public string ProfileSavedText
    {
        get
        {
            string path = ProfilePathSource?.Invoke() ?? string.Empty;
            if (path.Trim().Length == 0)
                return T("Your setup is in JoyPro.");
            return T("Saved in your profile \"{0}\" ({1}). JoyPro saves every change by itself; you never press Save.",
                Path.GetFileNameWithoutExtension(path.Trim()), Path.GetDirectoryName(path.Trim()) ?? string.Empty);
        }
    }

    public async Task SaveCopyToAsync(string path)
    {
        if (SaveProfileCopy != null && !string.IsNullOrWhiteSpace(path))
            await SaveProfileCopy(path);
        OnPropertyChanged(nameof(ProfileSavedText));
    }

    // ---- end: write to the games, one game at a time ----

    public ObservableCollection<SetupWriteGameItem> WriteGames { get; } = [];

    // The full wizard lists every game; the quick path keeps its one blue button ("Write to my game") for all of them.
    public bool ShowsWriteGames => !QuickMode && !StartedQuick && WriteGames.Count > 0;

    private void BuildWriteGames()
    {
        WriteGames.Clear();
        foreach (SetupGameChoice game in Games.Where(g => g.TakesPart && !JoyPro.Gui.Services.Help.TourCatalog.PadGames.Contains(g.GameId)))
            WriteGames.Add(new SetupWriteGameItem(game.GameId, game.Name));
        OnPropertyChanged(nameof(ShowsWriteGames));
    }

    [RelayCommand]
    private async Task WriteOneGameAsync(SetupWriteGameItem? game)
    {
        if (game == null || WriteGame == null || game.IsWriting)
            return;
        game.IsWriting = true;
        IsWorking = true;
        try
        {
            (bool ok, string message) = await WriteGame(game.GameId);
            game.Failed = !ok;
            game.Result = message;
        }
        finally
        {
            game.IsWriting = false;
            IsWorking = false;
        }
    }

    // ---- end: pictures of the layout ----

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPictures))]
    private string picturesFolder = string.Empty;

    [ObservableProperty]
    private string picturesResult = string.Empty;

    public bool HasPictures => PicturesFolder.Length > 0 && Directory.Exists(PicturesFolder);

    // "PNG pictures" (one per device, and per device for the main aircraft) or "One PDF" (the same pictures, one per
    // page). Made from the plan that was applied (engine setup render), into "<profile> - pictures" next to the profile.
    [RelayCommand]
    private async Task MakePicturesAsync(string? format)
    {
        if (Plan == null)
            return;
        bool pdf = string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase); // nonloc
        string profile = (ProfilePathSource?.Invoke() ?? string.Empty).Trim();
        string baseFolder = profile.Length > 0 ? Path.GetDirectoryName(profile) ?? workFolder : workFolder;
        string name = profile.Length > 0 ? Path.GetFileNameWithoutExtension(profile) : "JoyPro";
        string folder = Path.Combine(baseFolder, T("{0} - pictures", name));
        string planFile = Path.Combine(workFolder, "plan-pictures.json");
        try
        {
            Directory.CreateDirectory(workFolder);
            File.WriteAllText(planFile, SetupPlanJson.Write(Plan, true), new UTF8Encoding(false));
            Directory.CreateDirectory(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            PicturesResult = T("The pictures could not be saved: {0}", UiErrors.Text(ex));
            return;
        }
        string target = pdf ? Path.Combine(workFolder, "pictures-" + DateTime.Now.ToString("HHmmss", CultureInfo.InvariantCulture)) : folder;
        List<LayoutPicturesPdf.Page> files = [];
        IsWorking = true;
        try
        {
            Status = T("Drawing the pictures of your layout...");
            files.AddRange(await RenderPicturesAsync(planFile, target, null));
            List<string> planes = PictureAircraft();
            for (int i = 0; i < planes.Count; i++)
            {
                Status = T("Drawing the pictures of your layout ({0} of {1})...", i + 1, planes.Count);
                files.AddRange(await RenderPicturesAsync(planFile, target, planes[i]));
            }
        }
        finally
        {
            IsWorking = false;
        }
        if (files.Count == 0)
        {
            PicturesResult = T("No pictures were made; see the message below.");
            return;
        }
        if (pdf)
        {
            string file = Path.Combine(folder, name + ".pdf");
            try
            {
                LayoutPicturesPdf.Write(files, file, T("{0}: your controls", name), T("Page {0}"));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                PicturesResult = T("The pictures could not be saved: {0}", UiErrors.Text(ex));
                return;
            }
            PicturesResult = T("Saved: {0} ({1} pages).", file, files.Count + 1);
        }
        else
        {
            PicturesResult = T("Saved: {0} pictures in {1}.", files.Count, folder);
        }
        Status = PicturesResult;
        PicturesFolder = folder;
        OnPropertyChanged(nameof(HasPictures));
    }

    private async Task<List<LayoutPicturesPdf.Page>> RenderPicturesAsync(string planFile, string folder, string? aircraft)
    {
        List<string> args = ["setup", "render", "--plan", planFile, "--out-dir", folder, "--width", "1800"];
        // (2.7.7) the devices shown on their original / own picture keep their tables on it (or beside it)
        AddPhotoArguments(args, Path.Combine(workFolder, "photos"));
        if (aircraft != null)
            args.AddRange(["--aircraft", aircraft]);
        EngineCommandResult? result = await runEngine(args, false, false, T("Drawing the pictures of your layout..."), true);
        List<LayoutPicturesPdf.Page> files = [];
        if (result == null || result.ExitCode != 0)
        {
            if (result != null && FirstLine(result.StandardError) is { Length: > 0 } error)
                Status = error;
            return files;
        }
        try
        {
            using JsonDocument doc = JsonDocument.Parse(MainWindowViewModel.ExtractJsonPayload(result.StandardOutput));
            foreach (JsonElement sheet in Array(doc.RootElement, "Sheets"))
            {
                string file = sheet.TryGetProperty("File", out JsonElement f) ? f.GetString() ?? string.Empty : string.Empty;
                // (the device and the aircraft by name: the PDF's contents page)
                if (file.Length > 0 && File.Exists(file))
                    files.Add(new LayoutPicturesPdf.Page(file, Text(sheet, "Name") is { Length: > 0 } device
                        ? T("{0} - {1}", device, Text(sheet, "Plane") is "All aircraft" or "" ? T("All aircraft") : Text(sheet, "Plane")) // nonloc
                        : Path.GetFileNameWithoutExtension(file)));
            }
        }
        catch (JsonException)
        {
        }
        return files;
    }

    // The aircraft that get pictures of their own: the ones the user said they fly (quick path), else the first rows of
    // the priority list, else the plan's first aircraft; at most six (all of DCS would be hundreds of pictures).
    private List<string> PictureAircraft()
    {
        List<string> keys = QuickMode && QuickAircraft.Count > 0
            ? QuickAircraft.Where(a => a.IsChosen).Select(a => a.Keys.FirstOrDefault() ?? string.Empty).ToList()
            : Tiers.SelectMany(t => t.Aircraft).Select(a => a.Key).ToList();
        if (keys.Count == 0 && Plan != null)
            keys = Plan.Quality.Select(q => q.Aircraft).ToList();
        HashSet<string> games = new(ChosenGames, StringComparer.OrdinalIgnoreCase);
        // (a game without aircraft of its own is its own "aircraft": the overview pictures have it already)
        return keys.Where(k => k.Length > 0 && !games.Contains(k)).Distinct(StringComparer.OrdinalIgnoreCase).Take(6).ToList();
    }

    [RelayCommand]
    private void OpenPicturesFolder()
    {
        if (HasPictures)
            OpenFolder?.Invoke(PicturesFolder);
    }

    // ---- Done ----

    [RelayCommand]
    private void Finish()
    {
        Finished?.Invoke();
        RequestClose();
    }
}
