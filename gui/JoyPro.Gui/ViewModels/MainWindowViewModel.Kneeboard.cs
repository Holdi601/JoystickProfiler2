using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;

namespace JoyPro.Gui.ViewModels;

// Kneeboard (Layout page, under the cheat sheets): the cheat sheet of each aircraft as a page of the game's kneeboard
// ("engine layout kneeboard", docs/device-reference.md "Kneeboard"). DCS: Saved Games\DCS and DCS.openbeta\Kneeboard\<aircraft>, which DCS
// and OpenKneeboard's "DCS Aircraft" tab show; or a folder of the user's choice (OpenKneeboard's "Folder" tab, other
// games). The devices, the look and the ticked aircraft are the cheat sheets' (Layout* properties); the engine writes
// only JoyPro's own pages (JoyPro_...) and never changes another file. The options are kept (ui-settings.json "layout").
public sealed partial class MainWindowViewModel
{
    // false: the DCS kneeboard; true: KneeboardFolder.
    [ObservableProperty]
    private bool kneeboardToFolder;

    [ObservableProperty]
    private string kneeboardFolder = string.Empty;

    // true: every aircraft the devices have binds in; false: the aircraft ticked for the cheat sheets.
    [ObservableProperty]
    private bool kneeboardAllAircraft = true;

    // Added to the file names (JoyPro 1's "Kneeboard postfix"), e.g. "_VR" for a second set.
    [ObservableProperty]
    private string kneeboardPostfix = string.Empty;

    // The page height in pixels (the page is 3:4 for DCS).
    [ObservableProperty]
    private string kneeboardSize = "2048";

    // One page per aircraft with all devices under each other, else one page per device.
    [ObservableProperty]
    private bool kneeboardOnePage;

    // The page: a list of the bound controls in large text (default), else the cheat sheet picture.
    [ObservableProperty]
    private bool kneeboardListPage = true;

    // The list page shows the device picture at the top (with a number on each control).
    [ObservableProperty]
    private bool kneeboardPicture = true;

    public bool KneeboardToDcs
    {
        get => !KneeboardToFolder;
        set => KneeboardToFolder = !value;
    }

    partial void OnKneeboardToFolderChanged(bool value)
    {
        OnPropertyChanged(nameof(KneeboardToDcs));
        OnPropertyChanged(nameof(ExportKneeboardTargetText));
        RaiseExportKneeboardChanged();
    }

    // The Export page's kneeboard tile follows the games on the page and the kneeboard's target.
    private void RaiseExportKneeboardChanged()
    {
        OnPropertyChanged(nameof(ExportHasKneeboardGame));
        OnPropertyChanged(nameof(ExportShowsKneeboard));
        OnPropertyChanged(nameof(ExportKneeboardPossible));
        OnPropertyChanged(nameof(ExportKneeboardGamesNote));
    }

    partial void OnKneeboardFolderChanged(string value) => OnPropertyChanged(nameof(ExportKneeboardTargetText));

    // Export page, "Kneeboard" target (docs/export.md "Kneeboard"): "Export ticked games" also writes the layout pictures
    // as kneeboard pages of the exported DCS aircraft, with the Layout page's kneeboard options.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ExportKneeboardTargetText))]
    private bool exportKneeboardWithGames;

    // The kneeboard status line of the Export page.
    [ObservableProperty]
    private string exportKneeboardStatus = string.Empty;

    // Where the kneeboard pages go (the Export page's target line).
    public string ExportKneeboardTargetText => KneeboardToFolder
        ? T("Into {0} (Layout page > Kneeboard).", (KneeboardFolder ?? string.Empty).Trim().Length > 0 ? KneeboardFolder!.Trim() : T("the folder you pick on the Layout page"))
        : T("DCS: Saved Games\\DCS\\Kneeboard\\<aircraft> (DCS and OpenKneeboard show them). Options: Layout page > Kneeboard.");

    // DCS (the one game with a kneeboard folder of its own) is on the Export page.
    public bool ExportHasKneeboardGame => ExportGames.Any(g => IsDcsGame(g.GameId));

    // The tile is there whenever the Export page has games: DCS's own kneeboard, or a folder of pages for any game
    // (OpenKneeboard's Folder tab, a VR kneeboard app); for a game without one the tile says so.
    public bool ExportShowsKneeboard => ExportGames.Count > 0;

    // The kneeboard can be written for the games on the page: DCS with the DCS target, any game with a folder.
    public bool ExportKneeboardPossible => KneeboardToFolder || ExportHasKneeboardGame;

    // Which games get pages, and why the others do not.
    public string ExportKneeboardGamesNote
    {
        get
        {
            List<string> others = ExportGames.Where(g => !IsDcsGame(g.GameId)).Select(g => g.Name).ToList();
            if (KneeboardToFolder)
                return T("Pages for every game you export, each in its own folder there; OpenKneeboard (its Folder tab) or another kneeboard app shows them in the game.");
            if (others.Count == 0)
                return string.Empty;
            return ExportHasKneeboardGame
                ? T("Only DCS has a kneeboard of its own. For {0}: choose \"A folder of my choice\" on the Layout page (Kneeboard) and show that folder with OpenKneeboard.", string.Join(", ", others))
                : T("These games have no kneeboard of their own. To get the pages in the game: choose \"A folder of my choice\" on the Layout page (Kneeboard) and show that folder with OpenKneeboard.");
        }
    }

    private static bool IsDcsGame(string? gameId) => string.Equals(gameId, "DCS", StringComparison.OrdinalIgnoreCase);

    [RelayCommand]
    private async Task ExportKneeboardFromExportPageAsync()
    {
        List<ExportGameItem> ticked = ExportGames.Where(g => g.IsSelected).ToList();
        (_, string status) = await WriteKneeboardForGamesAsync(ticked.Count > 0 ? ticked : ExportGames.ToList());
        ExportKneeboardStatus = status;
        StatusText = status;
    }

    // The kneeboard of the Export page's games: DCS's own kneeboard with the DCS target (its ticked aircraft), or a folder
    // of pages per game with the folder target. A game without a kneeboard of its own is named in the status.
    internal async Task<(bool Ok, string Status)> WriteKneeboardForGamesAsync(IReadOnlyList<ExportGameItem> games)
    {
        static List<string>? TickedPlanes(ExportGameItem game) =>
            game.HasPlanes && !game.AllPlanesSelected ? game.Planes.Where(p => p.IsSelected).Select(p => p.Plane).ToList() : null;
        if (!KneeboardToFolder)
        {
            ExportGameItem? dcs = games.FirstOrDefault(g => IsDcsGame(g.GameId));
            List<string> others = games.Where(g => !IsDcsGame(g.GameId)).Select(g => g.Name).ToList();
            string othersNote = others.Count == 0 ? string.Empty
                : " " + T("No kneeboard pages for {0}: only DCS has a kneeboard of its own (for the others choose \"A folder of my choice\" on the Layout page).", string.Join(", ", others));
            if (dcs == null)
                return (false, othersNote.Trim());
            (bool ok, string status) = await WriteKneeboardAsync(TickedPlanes(dcs));
            return (ok, status + othersNote);
        }
        List<string> lines = [];
        bool any = false;
        foreach (ExportGameItem game in games)
        {
            (bool ok, string status) = await WriteKneeboardAsync(TickedPlanes(game), game.GameId);
            any |= ok;
            lines.Add(game.Name + ": " + status);
            if (!ok && (status.Length == 0 || !KneeboardToFolder))
                break;
        }
        return (any, string.Join(" ", lines));
    }

    [RelayCommand]
    private async Task ExportKneeboardAsync()
    {
        (_, string status) = await WriteKneeboardAsync(null);
        StatusText = status;
    }

    // Writes the kneeboard pages; planes: only these aircraft (null: the Layout page's choice, or every aircraft of
    // `game`); game: the game (the Export page; null: the Layout page's choice). (written, status line).
    internal async Task<(bool Ok, string Status)> WriteKneeboardAsync(IReadOnlyList<string>? planes, string? game = null)
    {
        List<string> args = ["layout", "kneeboard"];
        if (KneeboardToFolder)
        {
            string folder = NormalizeUiPath(KneeboardFolder ?? string.Empty);
            if (folder.Length == 0)
            {
                CheatSheetStatus = T("Pick a folder for the kneeboard pages first.");
                return (false, CheatSheetStatus);
            }
            // A folder Windows refuses: asked first (another folder, or how to allow it), the engine does not run.
            if (!await EnsureCanWriteAsync(folder, JoyProFolderKind.Other))
            {
                CheatSheetStatus = T("JoyPro may not write to {0}. Pick another folder for the kneeboard pages (Layout page > Kneeboard).", folder);
                return (false, CheatSheetStatus);
            }
            args.AddRange(["--target", "folder", "--folder", folder]);
            // A folder serves any game: the Export page's game, else the one ticked for the cheat sheets when it is
            // exactly one, else DCS.
            List<string> games = game != null ? [game] : BuildEffectiveLayoutGameFilter();
            if (games.Count == 1)
                args.AddRange(["--game", games[0]]);
        }
        else if (game != null && !IsDcsGame(game))
        {
            CheatSheetStatus = T("Only DCS has a kneeboard of its own. For other games choose \"A folder of my choice\" on the Layout page (Kneeboard).");
            return (false, CheatSheetStatus);
        }
        else
        {
            args.AddRange(["--target", "dcs"]);
            foreach (string savedGames in KneeboardDcsFolders(ExportDcsPath))
                args.AddRange(["--saved-games", savedGames]);
        }

        if (planes != null)
        {
            // The Export page: the DCS aircraft ticked there.
            foreach (string plane in planes)
                args.AddRange(["--plane", plane]);
        }
        else if (game == null && !KneeboardAllAircraft)
        {
            List<string> ticked = BuildEffectiveLayoutPlaneFilter();
            if (ticked.Count == 0)
            {
                CheatSheetStatus = T("Tick the aircraft above, or tick All aircraft.");
                return (false, CheatSheetStatus);
            }
            foreach (string plane in ticked)
                args.AddRange(["--plane", plane]);
        }

        List<string> selectedDevices = BuildEffectiveLayoutDeviceFilter();
        List<string> missing = [];
        foreach (string device in selectedDevices)
        {
            if (AddKeyboardSheet(args, device))
                continue;
            string layoutPath = await ResolveCheatSheetLayoutAsync(device);
            if (layoutPath.Length == 0)
            {
                missing.Add(device);
                continue;
            }
            args.AddRange(["--device", device, "--layout-map", device + "=" + layoutPath]);
        }
        // (2.7.7) the sheets of aircraft flown with a grip of their own
        args.AddRange(AircraftLayoutMapArguments(selectedDevices));
        if (selectedDevices.Count > 0 && missing.Count == selectedDevices.Count)
        {
            CheatSheetStatus = T("No picture with markers yet for: {0}. Pick the device under Device pictures first (or untick it).", string.Join(", ", missing.Select(DeviceDisplayName)));
            return (false, CheatSheetStatus);
        }

        string postfix = (KneeboardPostfix ?? string.Empty).Trim();
        if (postfix.Length > 0)
            args.AddRange(["--postfix", postfix]);
        args.AddRange(["--size", ParseOrDefault(KneeboardSize, 2048, 512, 8192).ToString(CultureInfo.InvariantCulture)]);
        args.AddRange(["--page", KneeboardListPage ? "list" : KneeboardToFolder ? "original" : "portrait"]);
        if (KneeboardListPage)
            args.AddRange(["--picture", KneeboardPicture ? "top" : "none"]);
        if (KneeboardOnePage)
            args.AddRange(["--combine", "true"]);
        args.AddRange(SheetStyleArguments(globalSheetStyle));
        args.AddRange(["--style", LayoutSheetLightStyle ? "light" : "dark"]);
        args.AddRange(DeviceReferenceService.ExportDrawingArguments());

        EngineCommandResult? result = await RunEngineAsync(args, includeProfile: true, mutatesProfile: false, busyLabel: N("Putting the pages on the kneeboard..."));
        bool ok = ShowKneeboardResult(result);
        return (ok, CheatSheetStatus);
    }

    // The DCS Saved Games folders for the kneeboard: the DCS folder of the Export page and the DCS / DCS.openbeta
    // folders next to it that DCS made (with its Config folder). Empty: the engine finds them itself.
    internal static List<string> KneeboardDcsFolders(string? exportDcsPath)
    {
        List<string> folders = [];
        string chosen = (exportDcsPath ?? string.Empty).Trim();
        if (chosen.Length == 0)
            return folders;
        try
        {
            chosen = Path.TrimEndingDirectorySeparator(Path.GetFullPath(chosen));
        }
        catch (Exception)
        {
            return folders;
        }
        if (Directory.Exists(chosen))
            folders.Add(chosen);
        string? parent = Path.GetDirectoryName(chosen);
        if (string.IsNullOrEmpty(parent))
            return folders;
        foreach (string name in new[] { "DCS", "DCS.openbeta" })
        {
            string sibling = Path.Combine(parent, name);
            if (Directory.Exists(Path.Combine(sibling, "Config")) && !folders.Contains(sibling, StringComparer.OrdinalIgnoreCase))
                folders.Add(sibling);
        }
        return folders;
    }

    private bool ShowKneeboardResult(EngineCommandResult? result)
    {
        if (result == null || result.ExitCode != 0)
        {
            CheatSheetStatus = T("No kneeboard pages were written; see Engine Output for why.");
            return false;
        }
        List<string> files = ParseLayoutRenderOutput(result.StandardOutput, out string folder);
        int aircraft = ParseKneeboardAircraftCount(result.StandardOutput);
        LoadCheatSheetPreviews(folder, files);
        CheatSheetStatus = T("Kneeboard pages written: {0} for {1} aircraft. Folder: {2}",
            files.Count.ToString(CultureInfo.InvariantCulture), aircraft.ToString(CultureInfo.InvariantCulture), folder);
        return true;
    }

    // "Aircraft: 3" of the engine's text output.
    internal static int ParseKneeboardAircraftCount(string? output)
    {
        foreach (string raw in (output ?? string.Empty).Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (line.StartsWith("Aircraft:", StringComparison.Ordinal) &&
                int.TryParse(line["Aircraft:".Length..].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int count))
                return count;
        }
        return 0;
    }
}
