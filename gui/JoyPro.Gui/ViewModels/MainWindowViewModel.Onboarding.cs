using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using JoyPro.Logging;

namespace JoyPro.Gui.ViewModels;

// A new user's first minutes (docs/ui/first-start.md, owner list 2026-11-28 items 1-4):
//   - no profile open: the Start page shows three big choices (open a profile, create a new one, lay it out for me);
//   - a new profile is only made where the user said (the suggestion Documents\JoyPro2\profiles\<name>.pr0file stays
//     editable), never silently, and before any work that needs it (the setup asks on its first screen);
//   - the games' command lists that are missing or older than the game are brought up to date in the background while
//     the user reads the welcome: one plain line why, visible progress, nothing waits for it except the setup's steps
//     that read them, no window is brought to the front.
public sealed partial class MainWindowViewModel
{
    // ---- the Start page without a profile ----

    public bool ShowsNoProfileChoice => !HasProfile;

    // "Open a profile": the window shows its file picker.
    public event Action? OpenProfileRequested;

    [RelayCommand]
    private void ChooseOpenProfile() => OpenProfileRequested?.Invoke();

    [RelayCommand]
    private void ChooseNewProfile() => OpenProfilePrompt();

    // "Lay it out for me" is the quick setup (QuickSetupCommand; it asks where to save the profile on its first card).

    // ---- where a new profile is saved ----

    [ObservableProperty]
    private bool isProfilePromptOpen;

    [ObservableProperty]
    private string profilePromptPath = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProfilePromptError))]
    private string profilePromptError = string.Empty;

    public bool HasProfilePromptError => ProfilePromptError.Length > 0;

    // The window's "Browse..." for the prompt (a save dialog), set by the window.
    public event Action? ProfilePromptBrowseRequested;

    [RelayCommand]
    private void BrowseProfilePrompt() => ProfilePromptBrowseRequested?.Invoke();

    public void OpenProfilePrompt()
    {
        IsHelpModeOn = false;
        ProfilePromptPath = SuggestProfilePath();
        ProfilePromptError = string.Empty;
        IsProfilePromptOpen = true;
    }

    [RelayCommand]
    private async Task ConfirmProfilePromptAsync()
    {
        string? error = await CreateProfileAtAsync(ProfilePromptPath);
        if (error != null)
        {
            ProfilePromptError = error;
            return;
        }
        IsProfilePromptOpen = false;
        bool previousSuppress = suppressStageAutoRefresh;
        suppressStageAutoRefresh = true;
        try
        {
            CurrentStage = UiStage.Relations;
        }
        finally
        {
            suppressStageAutoRefresh = previousSuppress;
        }
    }

    [RelayCommand]
    private void CancelProfilePrompt()
    {
        IsProfilePromptOpen = false;
        ProfilePromptError = string.Empty;
    }

    // Documents\JoyPro2\profiles\My profile.pr0file (or "My profile 2" ...): nothing is made yet.
    public static string SuggestProfilePath()
    {
        string root = ProfilesFolder();
        string candidate = Path.Combine(root, T("My profile") + ".pr0file");
        int suffix = 2;
        while (File.Exists(candidate))
        {
            candidate = Path.Combine(root, T("My profile") + " " + suffix.ToString(CultureInfo.InvariantCulture) + ".pr0file");
            suffix++;
        }
        return candidate;
    }

    // What the user typed as a full profile file: a bare name goes into the profiles folder, ".pr0file" is added. Null
    // (and the reason) when it cannot be one.
    internal static string? ProfileTargetFrom(string typed, out string reason)
    {
        reason = string.Empty;
        string text = (typed ?? string.Empty).Trim().Trim('"').Trim();
        if (text.Length == 0)
        {
            reason = T("Give your profile a name.");
            return null;
        }
        try
        {
            if (text.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || Path.GetFileName(text).IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                reason = T("This name has characters Windows does not allow in a file name.");
                return null;
            }
            if (!Path.IsPathRooted(text))
                text = Path.Combine(ProfilesFolder(), text);
            if (!text.EndsWith(".pr0file", StringComparison.OrdinalIgnoreCase))
                text += ".pr0file";
            string full = Path.GetFullPath(text);
            if (Path.GetFileNameWithoutExtension(full).Trim().Length == 0)
            {
                reason = T("Give your profile a name.");
                return null;
            }
            return full;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            reason = T("This is not a place where JoyPro can save a file: {0}", UiErrors.Text(ex));
            return null;
        }
    }

    // Makes an empty profile at the path the user confirmed and opens it. Null: done; else the reason in plain words.
    public async Task<string?> CreateProfileAtAsync(string typed)
    {
        string? target = ProfileTargetFrom(typed, out string reason);
        if (target == null)
            return reason;
        if (File.Exists(target))
            return T("There is a profile with this name already. Give the new one another name, or open that one with Open a profile.");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return T("JoyPro cannot make the folder {0}: {1}", Path.GetDirectoryName(target) ?? target, UiErrors.Text(ex));
        }
        await FlushAutosaveAsync();
        EngineCommandResult? result = await RunEngineAsync(["profile", "new", target], includeProfile: false, mutatesProfile: false, busyLabel: N("Creating profile..."));
        if (result == null)
            return T("The engine could not be started.");
        if (result.ExitCode != 0)
            return BuildFailureStatus(result);
        pendingModifiersByName.Clear();
        ProfilePath = target;
        RememberLastProfilePath(target);
        await RefreshRelationsAsync();
        await RefreshBindsAndModifiersAfterChangeAsync();
        StatusText = T("New profile {0} in {1}. JoyPro saves every change by itself.", ProfileDisplayName, Path.GetDirectoryName(target) ?? string.Empty);
        return null;
    }

    // ---- the setup's start and end (SetupWizardViewModel.Onboarding.cs) ----

    private void WireSetupWizardStartAndEnd(SetupWizardViewModel wizard)
    {
        if (!HasProfile)
            wizard.UseNoProfile(SuggestProfilePath());
        wizard.CreateProfile = CreateProfileAtAsync;
        wizard.ImportGame = ImportGameForSetupAsync;
        wizard.WriteGame = WriteGameForSetupAsync;
        wizard.ProfilePathSource = () => ProfilePath;
        // (2.7.7) "Use one grip for every aircraft?" and the grips per aircraft read again after a change there
        wizard.Confirm = (title, message, label) => ConfirmAsync(title, message, label);
        wizard.GripsKept = LoadAircraftGripsAsync;
        wizard.RelationCountSource = () => ProfileRelationCount;
        wizard.SaveProfileCopy = async path =>
        {
            if (!string.IsNullOrWhiteSpace(path))
                await SaveProfileAsAsync(path);
        };
        wizard.OpenFolder = folder =>
        {
            try
            {
                ExternalProcess.Start(new System.Diagnostics.ProcessStartInfo(folder) { UseShellExecute = true });
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                StatusText = T("The folder could not be opened: {0}", UiErrors.Text(ex));
            }
        };
        wizard.Finished = () =>
        {
            CurrentStage = UiStage.Start;
            // The Start page says at once what the wizard did (its look at the games follows in the background and
            // only refines it): walkthrough 2026-11-29 showed "Set up your devices for Elite Dangerous - Nothing is
            // assigned yet" right after Elite was laid out and written.
            if (wizard.Applied)
                ShowSetupGamesAsDone(wizard.ChosenGames);
            RequestAutoSetupStatus(true);
        };
    }

    // "Keep my binds": the game's binds into the profile as they are (the import wizard's import, added to the profile).
    // planes: only these aircraft (DCS folders; the setup's answers per aircraft), null = the whole game.
    // Only the user's own binds: never the game's defaults (DCS: "Include defaults" of the import wizard is off for this
    // import whatever the wizard's setting is - the defaults of default.lua would land on every device, also on pedals
    // and panels the user never bound; walkthrough 2026-11-29).
    private async Task<bool> ImportGameForSetupAsync(string gameId, IReadOnlyList<string>? planes)
    {
        GameCardItem? card = GameCards.FirstOrDefault(c => string.Equals(c.GameId, gameId, StringComparison.OrdinalIgnoreCase));
        if (card == null || !card.Installed)
            return false;
        bool addBefore = ImportWizardAddToProfile;
        bool defaultsBefore = ImportIncludeDefaults;
        UiStage stage = CurrentStage;
        try
        {
            StartImportWizard(card);
            ImportWizardAddToProfile = true;
            ImportIncludeDefaults = false;
            dcsImportPlanesOverride = planes is { Count: > 0 } && card.Kind == "dcs" ? planes.ToList() : null;
            await RunImportWizardAsync();
            // (the user's own binds as the game has them: an action the game has on two inputs is the user's choice, not
            // a problem the Relations page warns about after the wizard - walkthrough 2026-11-29)
            DuplicateImportNotice = string.Empty;
            return !ImportWizardFailed && LastExitCode == "0";
        }
        finally
        {
            dcsImportPlanesOverride = null;
            ImportWizardAddToProfile = addBefore;
            ImportIncludeDefaults = defaultsBefore;
            RestartImportWizard();
            if (CurrentStage != stage)
                CurrentStage = stage;
        }
    }

    // The setup's last screen: one game written now (the quick path's write: the one plain question, a backup first).
    private async Task<(bool Ok, string Message)> WriteGameForSetupAsync(string gameId)
    {
        await WriteGamesCoreAsync([gameId]);
        bool ok = LastExportedGames.Contains(gameId, StringComparer.OrdinalIgnoreCase);
        string name = DisplayText.Game(gameId);
        return ok
            ? (true, T("Written to {0}. JoyPro kept a backup of the old files: the game's card on the Start page > Undo export puts them back.", name))
            : (false, StatusText);
    }

    // ---- the games' command lists, brought up to date in the background ----

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsCommandListUpdate), nameof(ShowsDbUpdateNotice))]
    private bool isUpdatingCommandLists;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsCommandListUpdate))]
    private string commandListUpdateText = string.Empty;

    [ObservableProperty]
    private double commandListUpdatePercent;

    public bool ShowsCommandListUpdate => IsUpdatingCommandLists || CommandListUpdateText.Length > 0;

    // Why it runs, in one plain line (the welcome and the Start page show it above the progress).
    public string CommandListUpdateWhy => T("JoyPro is reading the controls of your games, so it knows their current controls. This runs in the background; you can go on.");

    private Task? commandListUpdate;

    internal Task? CommandListUpdateTask => commandListUpdate;

    // A new user (the welcome shows now, or no profile and no JoyPro profiles folder yet): the update starts by itself.
    internal bool IsNewUserForUpdates => !HasProfile && (IsWelcomeOpen || !Directory.Exists(ProfilesFolder()));

    // Starts the update once (a running one is returned). Only the lists JoyPro can build from the game's own files.
    public Task UpdateCommandListsInBackground()
    {
        if (commandListUpdate is { IsCompleted: false })
            return commandListUpdate;
        commandListUpdate = UpdateCommandListsCoreAsync();
        return commandListUpdate;
    }

    private async Task UpdateCommandListsCoreAsync()
    {
        string enginePath = ResolveEnginePath();
        if (string.IsNullOrWhiteSpace(enginePath) || !File.Exists(enginePath))
            return;
        IsUpdatingCommandLists = true;
        CommandListUpdatePercent = 0;
        CommandListUpdateText = T("Looking which command lists are missing or old...");
        int done = 0;
        List<string> failed = [];
        quietKeptPrevious = 0;
        try
        {
            List<DbUpdateItem> items = await ReadDbUpdatesQuietlyAsync(enginePath);
            // HLL Vietnam asks for a consent first: left to the notice on the Start page.
            List<(DbUpdateItem Item, List<string> Args)> work = items
                .Where(i => !string.Equals(i.Game, "HLLVietnam", StringComparison.OrdinalIgnoreCase))
                .Select(i => (i, DbRefreshArguments(i)))
                .Where(w => w.Item2 != null)
                .Select(w => (w.i, w.Item2!))
                .ToList();
            for (int i = 0; i < work.Count; i++)
            {
                (DbUpdateItem item, List<string> args) = work[i];
                CommandListUpdateText = T("Reading the controls of {0} ({1} of {2})...", item.DisplayName, i + 1, work.Count);
                CommandListUpdatePercent = 100.0 * i / Math.Max(1, work.Count);
                bool ok = await RunQuietEngineAsync(enginePath, args);
                // A first DCS list: its clean profiles too (clean and nuke exports need them).
                if (ok && item.MissingList && string.Equals(item.Game, "DCS", StringComparison.OrdinalIgnoreCase))
                    ok = await RunQuietEngineAsync(enginePath, DcsCleanRefreshArguments());
                if (ok)
                    done++;
                else
                    failed.Add(item.DisplayName);
            }
            CommandListUpdatePercent = 100;
            if (work.Count > 0)
            {
                InvalidateDbCaches();
                RebuildRelationNodeGameOptions();
            }
            // Aircraft DCS's Lua could not read keep their previous list: one quiet line, the next update tries again.
            CommandListUpdateText = work.Count == 0
                ? string.Empty
                : failed.Count == 0
                    ? quietKeptPrevious > 0 ? KeptPreviousLine(quietKeptPrevious) : T("The command lists of your games are up to date.")
                    : T("Up to date: {0}. Not read: {1} (the notice on the Start page has the details).", done, JoinAnd(failed));
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception or JsonException)
        {
            JoyProLog.Warn("Onboarding", "The background command list update failed", ex); // nonloc
            CommandListUpdateText = T("The command lists could not be updated now; the notice on the Start page offers it again.");
        }
        finally
        {
            IsUpdatingCommandLists = false;
        }
        // The notice and the game cards follow (a quick check through the usual queue).
        await RunDbUpdateCheckAsync(["db", "check-updates"], "Checking games for updates...");
    }

    // engine db check-updates in a process of its own (not the queue of the app's engine calls): the missing and old lists.
    private async Task<List<DbUpdateItem>> ReadDbUpdatesQuietlyAsync(string enginePath)
    {
        List<DbUpdateItem> items = [];
        EngineCommandResult result = await cliClient.RunStreamingAsync(enginePath, ["--status", "false", "--benchmark", "false", "db", "check-updates"],
            new EngineRunOptions { LowPriority = true });
        if (result.ExitCode != 0)
            return items;
        using JsonDocument doc = JsonDocument.Parse(ExtractJsonPayload(result.StandardOutput));
        if (!doc.RootElement.TryGetProperty("Games", out JsonElement games) || games.ValueKind != JsonValueKind.Array)
            return items;
        foreach (JsonElement game in games.EnumerateArray().Where(g => GetJsonString(g, "State") is "game-updated" or "no-catalog"))
        {
            string id = GetJsonString(game, "Game");
            string name = GetJsonString(game, "DisplayName");
            items.Add(new DbUpdateItem(id, name.Length > 0 ? name : id, GetJsonString(game, "Message"), GetJsonString(game, "RefreshCommand"),
                GetJsonString(game, "State") == "no-catalog"));
        }
        return items;
    }

    // The aircraft the background update's refreshes kept their previous lists for (KeptPreviousAircraft).
    private int quietKeptPrevious;

    // One refresh in a process of its own, below normal priority (it never competes with a game or the app); the busy
    // area and the status line stay the user's.
    private async Task<bool> RunQuietEngineAsync(string enginePath, IReadOnlyList<string> command)
    {
        List<string> args = ["--status", "false", "--benchmark", "false", "--load-corrections", "false", .. command];
        EngineCommandResult result = await cliClient.RunStreamingAsync(enginePath, args, new EngineRunOptions { LowPriority = true });
        if (persistUiFiles)
            AppendSessionLog(BuildOutputText(result, string.Empty));
        if (result.ExitCode == 0)
        {
            List<string> kept = KeptPreviousAircraft(result.StandardOutput);
            if (kept.Count > 0)
            {
                quietKeptPrevious = Math.Max(quietKeptPrevious, kept.Count);
                JoyProLog.Info("Onboarding", "Command list update kept the previous lists of " /* nonloc */ + string.Join(", ", kept) + ": engine " + string.Join(" ", command));
            }
        }
        if (result.ExitCode != 0)
            JoyProLog.Warn("Onboarding", "Command list update failed (exit code " /* nonloc */ + result.ExitCode.ToString(CultureInfo.InvariantCulture) + "): engine " +
                string.Join(" ", command) + Environment.NewLine + JoyProLog.Truncate(result.StandardError.Trim(), 2000));
        return result.ExitCode == 0;
    }

    // The setup's steps that read the command lists wait for a running update (the setup's status says so).
    private async Task WaitForCommandListsAsync(IReadOnlyList<string> args)
    {
        if (commandListUpdate is not { IsCompleted: false } running || args.Count < 2 || args[0] != "setup" || args[1] is not ("aircraft" or "plan"))
            return;
        string before = SetupWizard?.Status ?? string.Empty;
        while (!running.IsCompleted)
        {
            if (SetupWizard != null)
                SetupWizard.Status = T("Waiting for the command lists of your games: {0}", CommandListUpdateText);
            await Task.WhenAny(running, Task.Delay(500));
        }
        if (SetupWizard != null)
            SetupWizard.Status = before;
    }
}
