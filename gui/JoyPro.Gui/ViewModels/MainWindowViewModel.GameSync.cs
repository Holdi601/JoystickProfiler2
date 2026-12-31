using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using JoyPro.Watch;

namespace JoyPro.Gui.ViewModels;

// The game config watcher (docs/sync-watcher.md): when a game changed its controls and has closed again, JoyPro asks
// whether to take the changes into the profile (engine sync diff / apply / accept). Only games JoyPro exported to (or
// whose state it accepted) are watched, only while "Watch game configs" is on (the master switch), and only the games
// ticked on the Start page's game cards ("Watch for changes", GameWatchChoices).
public sealed partial class MainWindowViewModel
{
    public ObservableCollection<GameSyncChangeItem> GameSyncChanges { get; } = [];

    [ObservableProperty]
    private bool watchGameConfigs = true;

    [ObservableProperty]
    private bool hasGameSyncChanges;

    [ObservableProperty]
    private string gameSyncTitle = string.Empty;

    [ObservableProperty]
    private string gameSyncStatus = string.Empty;

    // The changes would take many binds out of the profile (MassRemovalThreshold): a game or its launcher may have
    // rewritten its files (Falcon BMS 4.38.2's launcher rebuilt them from its own store, a game update reset them), so the
    // dialog warns with the count and "Keep my JoyPro binds" is the default button instead of "Take over".
    [ObservableProperty]
    private bool gameSyncMassRemoval;

    [ObservableProperty]
    private string gameSyncMassRemovalWarning = string.Empty;

    // More than 10 binds, or more than 20 % of the game's binds in the profile (at least 3, so one bind of a small
    // profile is a normal change).
    internal static bool IsMassRemoval(int removed, int profileBinds) =>
        removed > 10 || (removed >= 3 && profileBinds > 0 && removed * 5 > profileBinds);

    [ObservableProperty]
    private string gameWatchStatus = "Not started.";

    // The dialog came up (title, text): the window shows a notice and, when it is not the active window (the game just
    // closed, JoyPro is behind other windows or minimized), flashes its taskbar button without taking the focus.
    public event Action<string, string>? GameChangesOffered;

    public static string GameChangesNoticeTitle => T("A game changed its controls");

    private GameConfigWatcher? gameConfigWatcher;
    // Watch key ("<game>|<config path>": a game may have several configs, e.g. one exported to a custom path) -> location.
    private readonly Dictionary<string, (string GameId, string ConfigPath)> watchedConfigs = new(StringComparer.OrdinalIgnoreCase);
    // Configs waiting for a check while another one's changes are shown (at most one entry per watch key).
    private readonly List<string> pendingGameSyncChecks = [];
    private bool gameSyncQueueRunning;
    private string gameSyncWatchKey = string.Empty;

    // "Not now" (2.7.8, docs/sync-watcher.md#not-now): the changes of a game for a profile wait while the game's files stay
    // as they were (snooze key -> the game's fingerprint and how many changes); no question at the start or when the
    // profile opens, only a "changes waiting" chip with Review on the game's card. A new change in the game asks again.
    // Kept in ui-settings.json. Up to 2.7.7 the same old changes came at every start (the owner's WARDOGS file, changed
    // by the game a month before, was offered at each start).
    private Dictionary<string, GameChangeSnooze> gameChangeSnoozes = new(StringComparer.OrdinalIgnoreCase);
    // Checks the user asked for (Review on a card, the tray's notification): asked even when snoozed.
    private readonly HashSet<string> forcedGameSyncChecks = new(StringComparer.OrdinalIgnoreCase);
    // The game's fingerprint of the changes shown (what "Not now" snoozes).
    private string gameSyncFingerprint = string.Empty;

    // The profile the changes go into (2.7.8: a tester took DCS changes into the wrong profile without noticing).
    [ObservableProperty]
    private string gameSyncTarget = string.Empty;

    // When the game changed the file and when JoyPro last wrote or read it ("Changed in the game on ... · last export
    // from JoyPro on ..."), so an old change is recognisable.
    [ObservableProperty]
    private string gameSyncWhen = string.Empty;

    // The profile as the snoozes know it (full path, lower case); empty without one.
    private string SnoozeProfileKey()
    {
        if (string.IsNullOrWhiteSpace(ProfilePath))
            return string.Empty;
        try
        {
            return Path.GetFullPath(ProfilePath).TrimEnd('\\', '/').ToLowerInvariant();
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return ProfilePath.Trim().ToLowerInvariant();
        }
    }

    private string SnoozeKey(string watchKey) => watchKey + "|" + SnoozeProfileKey();

    private bool HasProfileFile => !string.IsNullOrWhiteSpace(ProfilePath) && File.Exists(ProfilePath);

    internal IReadOnlyDictionary<string, GameChangeSnooze> GameChangeSnoozes => gameChangeSnoozes;

    // The "changes waiting" chips of the game cards for the open profile.
    internal void RefreshGameChangesWaiting()
    {
        string profile = SnoozeProfileKey();
        foreach (GameCardItem card in GameCards)
        {
            card.ChangesWaiting = profile.Length == 0 ? 0 : gameChangeSnoozes.Values
                .Where(z => string.Equals(z.GameId, card.GameId, StringComparison.OrdinalIgnoreCase) && string.Equals(z.Profile, profile, StringComparison.OrdinalIgnoreCase))
                .Sum(z => z.Changes);
        }
    }

    private void DropGameChangeSnooze(string watchKey)
    {
        if (gameChangeSnoozes.Remove(SnoozeKey(watchKey)))
        {
            SaveUiSettings();
            RefreshGameChangesWaiting();
        }
    }

    // Review on a game card: the waiting changes of its configs are shown now.
    [RelayCommand]
    private void ReviewGameChanges(GameCardItem? card)
    {
        if (card == null)
            return;
        List<string> keys = watchedConfigs.Where(c => string.Equals(c.Value.GameId, card.GameId, StringComparison.OrdinalIgnoreCase)).Select(c => c.Key).ToList();
        if (keys.Count == 0)
            keys = gameChangeSnoozes.Where(z => string.Equals(z.Value.GameId, card.GameId, StringComparison.OrdinalIgnoreCase)).Select(z => z.Value.WatchKey).Where(k => k.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        foreach (string key in keys)
        {
            forcedGameSyncChecks.Add(key);
            QueueGameSyncCheck(key);
        }
    }

    // "Changed in the game on 01.11.2026 13:37 · last export from JoyPro on 31.10.2026 16:05".
    internal static string GameChangeWhenText(SyncStatusDetail? detail)
    {
        if (detail == null)
            return string.Empty;
        string changed = LocalTimeText(detail.ChangedUtc);
        string recorded = LocalTimeText(detail.RecordedUtc);
        if (changed.Length == 0 || recorded.Length == 0)
            return string.Empty;
        return detail.Reason.ToLowerInvariant() switch
        {
            "export" => T("Changed in the game on {0} · last export from JoyPro on {1}", changed, recorded),
            "import" => T("Changed in the game on {0} · JoyPro last read the game on {1}", changed, recorded),
            _ => T("Changed in the game on {0} · JoyPro last took over or ignored its changes on {1}", changed, recorded)
        };
    }

    private static string LocalTimeText(string utc)
    {
        if (string.IsNullOrWhiteSpace(utc) || !DateTime.TryParse(utc, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out DateTime when))
            return string.Empty;
        DateTime local = when.Kind == DateTimeKind.Local ? when : DateTime.SpecifyKind(when, DateTimeKind.Utc).ToLocalTime();
        return local.ToString("g", System.Globalization.CultureInfo.CurrentCulture);
    }

    partial void OnWatchGameConfigsChanged(bool value)
    {
        SaveUiSettings();
        OnPropertyChanged(nameof(GameWatchHint));
        if (gameSyncWatcherStarted)
            _ = RefreshGameConfigWatcherAsync(checkNow: value);
    }

    private bool gameSyncWatcherStarted;
    private string lastUnwatchedGames = string.Empty;

    // How the watcher's thread hands a change to the UI thread (tests: run it at once, there is no UI thread).
    internal Action<Action> GameSyncPost { get; set; } = action => Dispatcher.UIThread.Post(action);

    // Makes the watcher (tests: other quiet times).
    internal Func<GameConfigWatcher> GameConfigWatcherFactory { get; set; } = () => new GameConfigWatcher();

    // Started once the window is open (RunStartupChecksAsync); also offers what games changed while JoyPro was closed.
    // Once per run. While the GUI runs it owns the watcher: the tray host (JoyPro.Tray) pauses until the GUI ends.
    public async Task StartGameConfigWatcherAsync()
    {
        if (gameSyncWatcherStarted)
            return;
        gameSyncWatcherStarted = true;
        await RefreshGameConfigWatcherAsync(checkNow: true);
    }

    // Asks the engine which configs JoyPro manages and watches those of installed games it exported to.
    private async Task RefreshGameConfigWatcherAsync(bool checkNow)
    {
        if (!WatchGameConfigs)
        {
            StopGameConfigWatcher();
            GameWatchStatus = T("Off: game configs are not watched.");
            return;
        }

        // With the open profile (2.7.8): a game whose changes another profile took over counts as changed for this one
        // until it has them too (engine EngineSyncProfiles).
        EngineCommandResult? result = await RunEngineAsync(["sync", "status"], includeProfile: HasProfileFile, mutatesProfile: false,
            busyLabel: N("Checking game configs..."), forceText: false, background: true);
        if (result == null || result.ExitCode != 0 || !WatchGameConfigs)
            return;
        // The Start page's "Recent activity" (last export / import per game).
        UpdateRecentActivity(result.StandardOutput);

        // Disabled, untracked and missing games are never watched (the parser leaves them out).
        List<SyncStatusEntry>? entries = SyncOutput.ParseStatus(result.StandardOutput);
        if (entries == null)
            return;
        // Diagnostics: why an installed game is not watched (untracked: neither exported nor imported yet).
        string unwatched = string.Join("; ", SyncOutput.DescribeUnwatched(result.StandardOutput));
        if (unwatched != lastUnwatchedGames)
        {
            lastUnwatchedGames = unwatched;
            if (unwatched.Length > 0)
                JoyPro.Logging.JoyProLog.Info("Watcher", "Installed games that are not watched: " + unwatched);
        }
        syncStatusEntries = entries;
        RefreshGameChangesWaiting();
        // Changed while JoyPro was closed: checked once the game is not running (the watcher waits for it).
        ApplyGameWatchChoices(checkNow ? entries.Where(e => e.Changed).Select(e => e.WatchKey).ToList() : []);
    }

    // The configs of the last sync status that the user wants watched (the Start page's ticks) go to the watcher; an
    // unticked game's file watchers are released at once (GameConfigWatcher.Update), a ticked one gets them. No engine
    // call: the ticks take effect live.
    // "IL-2 Sturmovik: Great Battles", not the engine's id "IL2Game".
    private string WatchedGameName(string gameId)
    {
        string name = GameInstalls.FirstOrDefault(g => string.Equals(g.GameId, gameId, StringComparison.OrdinalIgnoreCase))?.Name
                      ?? GameCards.FirstOrDefault(c => string.Equals(c.GameId, gameId, StringComparison.OrdinalIgnoreCase))?.Name
                      ?? string.Empty;
        return name.Length > 0 ? name : DisplayText.Game(gameId);
    }

    private void ApplyGameWatchChoices(IReadOnlyCollection<string> checkKeys)
    {
        if (!WatchGameConfigs || !gameSyncWatcherStarted)
            return;
        List<SyncStatusEntry> entries = gameWatchChoices.Filter(syncStatusEntries);
        watchedConfigs.Clear();
        foreach (SyncStatusEntry entry in entries)
            watchedConfigs[entry.WatchKey] = (entry.GameId, entry.ConfigPath);
        pendingGameSyncChecks.RemoveAll(key => !watchedConfigs.ContainsKey(key));
        if (gameConfigWatcher == null)
        {
            gameConfigWatcher = GameConfigWatcherFactory();
            gameConfigWatcher.ConfigChanged += OnGameConfigChanged;
        }
        gameConfigWatcher.Update(entries.Select(e => e.Spec));

        List<string> unticked = syncStatusEntries.Select(e => e.GameId).Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(id => !gameWatchChoices.IsWatched(id, installed: true)).ToList();
        string notWatched = unticked.Count == 0 ? string.Empty : T(" Not watched (unticked on the Start page): {0}.", string.Join(", ", unticked.Select(WatchedGameName)));
        GameWatchStatus = (entries.Count == 0
            ? T("On: no game to watch yet (JoyPro watches the games it exported to).")
            : T("On: watching {0}.", string.Join(", ", entries.Select(e => e.GameId).Distinct(StringComparer.OrdinalIgnoreCase).Select(WatchedGameName)))) + notWatched;

        foreach (string key in checkKeys.Where(watchedConfigs.ContainsKey))
            gameConfigWatcher.Trigger(key);
    }

    public void StopGameConfigWatcher()
    {
        if (gameConfigWatcher == null)
            return;
        gameConfigWatcher.ConfigChanged -= OnGameConfigChanged;
        gameConfigWatcher.Dispose();
        gameConfigWatcher = null;
    }

    // What the watcher holds right now (tests: only ticked games get file watchers, unticked ones none).
    public IReadOnlyList<string> WatchedConfigKeys => gameConfigWatcher?.WatchedGames ?? [];

    public int GameConfigWatcherHandles => gameConfigWatcher?.HandleCount ?? 0;

    // From the watcher's thread: the game changed its config and is closed.
    private void OnGameConfigChanged(string watchKey)
    {
        GameSyncPost(() =>
        {
            // The game's binds may be others now: the Start card's look at the games asks again.
            RequestAutoSetupStatus(true);
            // A game unticked meanwhile: its late event is dropped.
            if (watchedConfigs.ContainsKey(watchKey))
                QueueGameSyncCheck(watchKey);
            else
                JoyPro.Logging.JoyProLog.Info("Watcher", watchKey + ": change dropped (no longer watched: unticked or watching turned off)");
        });
    }

    // ---- Per game: the "Watch for changes" ticks on the Start page's game cards ---------------------------------------

    // The user's explicit ticks (ui-settings.json "watchedGames", read by the tray host too).
    private GameWatchChoices gameWatchChoices = GameWatchChoices.Empty;

    // The configs of the last engine sync status that can be watched, before the ticks are applied.
    private List<SyncStatusEntry> syncStatusEntries = [];

    private bool settingAllGameWatches;

    public GameWatchChoices GameWatchChoices => gameWatchChoices;

    // The section header's "Watch all": ticked when every installed game is watched, empty when none, mixed otherwise.
    public bool? WatchAllGames
    {
        get
        {
            List<GameCardItem> installed = GameCards.Where(c => c.CanWatch).ToList();
            if (installed.Count == 0 || installed.All(c => !c.Watch))
                return false;
            return installed.All(c => c.Watch) ? true : null;
        }
        set
        {
            if (value == null)
                return;
            List<string> ticked = [];
            settingAllGameWatches = true;
            try
            {
                foreach (GameCardItem card in GameCards.Where(c => c.CanWatch))
                {
                    if (card.Watch != value.Value && value.Value)
                        ticked.Add(card.GameId);
                    card.Watch = value.Value;
                    gameWatchChoices = gameWatchChoices.With(card.GameId, value.Value);
                }
            }
            finally
            {
                settingAllGameWatches = false;
            }
            GameWatchChoicesChanged(ticked);
        }
    }

    public bool HasWatchableGameCards => GameCards.Any(c => c.CanWatch);

    public string GameWatchHint => WatchGameConfigs
        ? T("Ticked games are watched: change binds in a game and JoyPro offers to take them over after the game closed.")
        : T("Watching is off for all games (Settings > Games > Watch game configs); the ticks apply once it is on again.");

    private void OnGameCardWatchChanged(GameCardItem card)
    {
        if (settingAllGameWatches)
            return;
        gameWatchChoices = gameWatchChoices.With(card.GameId, card.Watch);
        GameWatchChoicesChanged(card.Watch ? [card.GameId] : []);
    }

    // Saved at once (the tray host reads the file when the GUI closed) and applied to the running watcher; a game ticked
    // again is checked for what it changed while it was not watched.
    private void GameWatchChoicesChanged(IReadOnlyCollection<string> tickedGames)
    {
        SaveUiSettings();
        OnPropertyChanged(nameof(WatchAllGames));
        List<string> recheck = syncStatusEntries.Where(e => tickedGames.Contains(e.GameId, StringComparer.OrdinalIgnoreCase)).Select(e => e.WatchKey).ToList();
        ApplyGameWatchChoices(recheck);
    }

    private void QueueGameSyncCheck(string watchKey)
    {
        if (!WatchGameConfigs || string.IsNullOrWhiteSpace(watchKey))
        {
            JoyPro.Logging.JoyProLog.Info("Watcher", watchKey + ": change not checked (watching game configs is off)");
            return;
        }
        if (!pendingGameSyncChecks.Contains(watchKey, StringComparer.OrdinalIgnoreCase) &&
            !(HasGameSyncChanges && string.Equals(gameSyncWatchKey, watchKey, StringComparison.OrdinalIgnoreCase)))
            pendingGameSyncChecks.Add(watchKey);
        if (!gameSyncQueueRunning)
            _ = ProcessGameSyncQueueAsync();
    }

    private async Task ProcessGameSyncQueueAsync()
    {
        gameSyncQueueRunning = true;
        try
        {
            // One game's changes at a time; the next one is checked when the panel closes.
            while (pendingGameSyncChecks.Count > 0 && !HasGameSyncChanges)
            {
                string watchKey = pendingGameSyncChecks[0];
                pendingGameSyncChecks.RemoveAt(0);
                await CheckGameChangesAsync(watchKey);
            }
        }
        finally
        {
            gameSyncQueueRunning = false;
        }
    }

    private List<string> SyncPathArgs(string watchKey)
    {
        (string gameId, string path) = GameOfWatchKey(watchKey);
        List<string> args = ["--game", gameId];
        if (!string.IsNullOrWhiteSpace(path))
        {
            args.Add("--path");
            args.Add(path);
        }
        return args;
    }

    private (string GameId, string ConfigPath) GameOfWatchKey(string watchKey)
    {
        if (watchedConfigs.TryGetValue(watchKey, out (string GameId, string ConfigPath) config))
            return config;
        int bar = watchKey.IndexOf('|');
        return bar < 0 ? (watchKey, string.Empty) : (watchKey[..bar], watchKey[(bar + 1)..]);
    }

    private async Task CheckGameChangesAsync(string watchKey)
    {
        string gameId = GameOfWatchKey(watchKey).GameId;
        bool forced = forcedGameSyncChecks.Remove(watchKey);
        // Without a profile there is nothing to take the changes into; the config stays "changed" for later.
        if (string.IsNullOrWhiteSpace(ProfilePath) || !File.Exists(ProfilePath))
        {
            JoyPro.Logging.JoyProLog.Info("Watcher", gameId + ": no profile is loaded; the change waits until one is");
            return;
        }

        EngineCommandResult? status = await RunEngineAsync(["sync", "status", .. SyncPathArgs(watchKey)], includeProfile: true, mutatesProfile: false,
            busyLabel: "Checking " + gameId + " config...", forceText: false, background: true);
        if (status == null || status.ExitCode != 0)
        {
            JoyPro.Logging.JoyProLog.Warn("Watcher", gameId + ": not checked: sync status failed (" + (status == null ? "the engine did not run" : "exit code " + status.ExitCode) + ")");
            return;
        }
        if (!StatusSaysChanged(status.StandardOutput))
        {
            JoyPro.Logging.JoyProLog.Info("Watcher", gameId + ": the config was written, its content is unchanged" +
                                                     (SyncOutput.ParseStatusDetail(status.StandardOutput)?.ProfileNotSynced == true ? " for this profile (it never exported to nor imported from the game)" : string.Empty) + "; nothing to ask");
            DropGameChangeSnooze(watchKey);
            return;
        }
        SyncStatusDetail? detail = SyncOutput.ParseStatusDetail(status.StandardOutput);
        string fingerprint = detail?.Fingerprint ?? string.Empty;
        if (gameChangeSnoozes.TryGetValue(SnoozeKey(watchKey), out GameChangeSnooze? snooze))
        {
            if (!forced && fingerprint.Length > 0 && string.Equals(snooze.Fingerprint, fingerprint, StringComparison.Ordinal))
            {
                JoyPro.Logging.JoyProLog.Info("Watcher", gameId + ": " + snooze.Changes + " change(s) postponed with Not now; the game has not changed since, so not asked again (Review on the game card)");
                RefreshGameChangesWaiting();
                return;
            }
            if (!forced)
            {
                JoyPro.Logging.JoyProLog.Info("Watcher", gameId + ": changed again since Not now; asking");
            }
        }

        EngineCommandResult? diff = await RunEngineAsync(["sync", "diff", .. SyncPathArgs(watchKey)], includeProfile: true, mutatesProfile: false,
            busyLabel: "Reading what " + gameId + " changed...", forceText: false, background: true);
        if (diff == null || diff.ExitCode != 0)
        {
            JoyPro.Logging.JoyProLog.Warn("Watcher", gameId + ": changed, not compared: sync diff failed (" + (diff == null ? "the engine did not run" : "exit code " + diff.ExitCode) + "); nothing asked");
            return;
        }

        List<GameSyncChangeItem> items = [];
        string displayName = gameId;
        int profileBinds = 0;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(ExtractJsonPayload(diff.StandardOutput));
            displayName = ReadJsonString(doc.RootElement, "DisplayName") is { Length: > 0 } name ? name : gameId;
            if (doc.RootElement.TryGetProperty("ProfileBinds", out JsonElement binds) && binds.ValueKind == JsonValueKind.Number && binds.TryGetInt32(out int count))
                profileBinds = count;
            if (doc.RootElement.TryGetProperty("Changes", out JsonElement changes) && changes.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement change in changes.EnumerateArray())
                {
                    items.Add(new GameSyncChangeItem(ReadJsonString(change, "Id"), ReadJsonString(change, "Kind"), ReadJsonString(change, "Description"),
                        ReadStringArray(change, "Candidates"), ReadJsonString(change, "Suggested"), ReadJsonString(change, "NewRelationName"), ReadGameSyncMove(change)));
                }
            }
        }
        catch (JsonException ex)
        {
            JoyPro.Logging.JoyProLog.Warn("Watcher", gameId + ": the diff could not be read (" + ex.Message + "); nothing asked");
            return;
        }

        if (items.Count == 0)
        {
            // Only changes JoyPro does not manage (or only formatting): nothing to ask, the state is known now.
            JoyPro.Logging.JoyProLog.Info("Watcher", gameId + ": the config changed, but nothing JoyPro manages; accepted without asking (" + SyncOutput.DiffCounts(diff.StandardOutput) + ")");
            await RunEngineAsync(["sync", "accept", .. SyncPathArgs(watchKey)], includeProfile: true, mutatesProfile: false,
                busyLabel: "Marking the " + gameId + " config as known...", forceText: false, background: true);
            DropGameChangeSnooze(watchKey);
            return;
        }

        GameSyncChanges.Clear();
        foreach (GameSyncChangeItem item in items)
            GameSyncChanges.Add(item);
        gameSyncWatchKey = watchKey;
        gameSyncFingerprint = fingerprint;
        GameSyncTitle = T("{0}: {1}{2} made in the game", displayName, items.Count, (items.Count == 1 ? " change" : " changes"));
        GameSyncTarget = T("Into your profile '{0}'", Path.GetFileNameWithoutExtension(ProfilePath));
        GameSyncWhen = GameChangeWhenText(detail);
        GameSyncStatus = string.Empty;
        // A moved bind leaves its old input too (counted as before 2.7.17, when it was removed + added): a game that reset
        // its controls itself still warns.
        int removed = items.Count(i => i.Kind == "removed" || i.Kind == "moved");
        GameSyncMassRemoval = IsMassRemoval(removed, profileBinds);
        GameSyncMassRemovalWarning = GameSyncMassRemoval
            ? T("Taking over would remove binds from JoyPro: {0} of {1} for {2}. The game may have rewritten its files itself (for example its launcher or an update). Keep your JoyPro binds unless you removed them in the game on purpose.",
                removed, Math.Max(profileBinds, removed), displayName)
            : string.Empty;
        if (GameSyncMassRemoval)
            JoyPro.Logging.JoyProLog.Warn("Watcher", gameId + ": the changes would remove " + removed + " of " + profileBinds + " bind(s); warned, keeping the profile is the default");
        HasGameSyncChanges = true;
        JoyPro.Logging.JoyProLog.Info("Watcher", gameId + ": offering " + items.Count + " change(s) to profile " + Path.GetFileName(ProfilePath) + (forced ? " (Review)" : string.Empty) +
                                                 (detail?.ProfileRecord == true ? " (its own record: another profile took or ignored them)" : string.Empty) + " in the dialog: " +
                                                 string.Join(" | ", items.Select(i => i.Kind + " " + i.Description)));
        JoyPro.Logging.JoyProLog.Info("Watcher", gameId + ": the user is asked (notice in the window" + (GameChangesOffered == null ? ", no notice handler" : string.Empty) + ")");
        GameChangesOffered?.Invoke(GameChangesNoticeTitle, T("{0} changed controls JoyPro manages. Review them in JoyPro.", displayName));
    }

    private static bool StatusSaysChanged(string output) => SyncOutput.StatusSaysChanged(output);

    // A moved bind of engine sync diff (2.7.17): the relation that had the old input, both inputs as the pages show them,
    // the choices (MoveScopes, MoveScope), where "only" goes, what moves along, what stayed and the conflicts.
    internal static GameSyncMove? ReadGameSyncMove(JsonElement change)
    {
        if (ReadJsonString(change, "Kind") != "moved")
            return null;
        List<string> relations = ReadStringArray(change, "Relations");
        if (relations.Count == 0)
            return null;
        static string Input(string device, string input, List<string> modifiers) =>
            (DisplayText.ShortDevice(device) + " " + input).Trim() + (modifiers.Count > 0 ? " + " + string.Join(" + ", modifiers) : string.Empty);
        List<GameSyncMoveConflict> conflicts = [];
        if (change.TryGetProperty("MoveConflicts", out JsonElement list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement conflict in list.EnumerateArray())
                conflicts.Add(new GameSyncMoveConflict(ReadJsonString(conflict, "Relation"), ReadStringArray(conflict, "Places")));
        }
        string place = ReadJsonString(change, "PlaneLabel");
        return new GameSyncMove(relations[0], place.Length > 0 ? place : ReadJsonString(change, "Plane"),
            Input(ReadJsonString(change, "OldDevice"), ReadJsonString(change, "OldInput"), ReadStringArray(change, "OldModifiers")),
            Input(ReadJsonString(change, "Device"), ReadJsonString(change, "Input"), ReadStringArray(change, "Modifiers")),
            ReadStringArray(change, "MoveScopes"), ReadJsonString(change, "MoveScope"), ReadJsonString(change, "OnlyTarget"),
            ReadStringArray(change, "MoveAlong"), ReadStringArray(change, "MoveKept"), conflicts);
    }

    // (2.7.11) All / None above the list: tick or untick every change (Take over then takes only the ticked ones).
    [RelayCommand]
    private void SelectAllGameChanges()
    {
        foreach (GameSyncChangeItem item in GameSyncChanges)
            item.IsSelected = true;
    }

    [RelayCommand]
    private void SelectNoGameChanges()
    {
        foreach (GameSyncChangeItem item in GameSyncChanges)
            item.IsSelected = false;
    }

    // Take over: the ticked changes go into the chosen relations (sync apply); unticked ones count as ignored.
    [RelayCommand]
    private async Task TakeOverGameChangesAsync()
    {
        if (!HasGameSyncChanges || GameSyncChanges.Count == 0 || string.IsNullOrWhiteSpace(gameSyncWatchKey))
            return;
        List<Dictionary<string, string>> choices = [];
        foreach (GameSyncChangeItem item in GameSyncChanges)
        {
            (string target, string name) = item.Choice();
            choices.Add(new Dictionary<string, string> { ["Id"] = item.Id, ["Target"] = target, ["Name"] = name });
        }
        string choicesFile = Path.Combine(Path.GetTempPath(), "joypro-sync-" + Guid.NewGuid().ToString("N") + ".json");
        HashSet<string>? duplicatesBefore = await DuplicateKeysAsync();
        List<string> joined = [];
        List<string> created = [];
        try
        {
            File.WriteAllText(choicesFile, JsonSerializer.Serialize(new Dictionary<string, object> { ["Choices"] = choices }));
            EngineCommandResult? result = await RunEngineAsync(["sync", "apply", .. SyncPathArgs(gameSyncWatchKey), "--choices", choicesFile],
                includeProfile: true, mutatesProfile: true, busyLabel: N("Taking over the game's changes..."), forceText: false);
            if (result == null || result.ExitCode != 0)
            {
                GameSyncStatus = result == null ? T("The engine could not be started.") : BuildFailureStatus(result);
                return;
            }
            try
            {
                using JsonDocument applied = JsonDocument.Parse(ExtractJsonPayload(result.StandardOutput));
                joined = ReadStringArray(applied.RootElement, "ChangedRelations").ToList();
                created = ReadStringArray(applied.RootElement, "NewRelations").ToList();
            }
            catch (JsonException)
            {
            }
        }
        finally
        {
            try { File.Delete(choicesFile); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        JoyPro.Logging.JoyProLog.Info("Watcher", GameOfWatchKey(gameSyncWatchKey).GameId + ": took over " + choices.Count(c => c["Target"] != "ignore") + " of " + choices.Count + " change(s)");
        DropGameChangeSnooze(gameSyncWatchKey);
        CloseGameSyncPanel();
        await ReportNewDuplicatesAsync(duplicatesBefore, T("Taking over the game's changes"));
        await RefreshRelationsAsync();
        await RefreshBindsAsync();
        // Which relation each change went into: a new bind on a button joins the relation on that button (2.4.2).
        List<string> parts = [];
        if (joined.Count > 0)
            parts.Add(T("added to {0}", string.Join(", ", joined.Select(n => "'" + n + "'"))));
        if (created.Count > 0)
            parts.Add(T("new relation {0}", string.Join(", ", created.Select(n => "'" + n + "'"))));
        StatusText = parts.Count == 0 ? T("Took over the game's changes.") : T("Took over the game's changes: {0}.", string.Join("; ", parts));
        _ = ProcessGameSyncQueueAsync();
    }

    // Not now: the changes wait (2.7.8: snoozed); JoyPro asks again when the game changes its files again, Review on the
    // game's card shows them any time.
    [RelayCommand]
    private void PostponeGameChanges()
    {
        if (!HasGameSyncChanges)
            return;
        if (gameSyncWatchKey.Length > 0 && gameSyncFingerprint.Length > 0)
        {
            (string gameId, _) = GameOfWatchKey(gameSyncWatchKey);
            gameChangeSnoozes[SnoozeKey(gameSyncWatchKey)] = new GameChangeSnooze
            {
                GameId = gameId,
                WatchKey = gameSyncWatchKey,
                Profile = SnoozeProfileKey(),
                Fingerprint = gameSyncFingerprint,
                Changes = GameSyncChanges.Count
            };
            SaveUiSettings();
            JoyPro.Logging.JoyProLog.Info("Watcher", gameId + ": " + GameSyncChanges.Count + " change(s) postponed (Not now): not asked again until the game changes its files again");
        }
        CloseGameSyncPanel();
        RefreshGameChangesWaiting();
        _ = ProcessGameSyncQueueAsync();
    }

    // Ignore these: the game's state counts as known (sync accept); the next export writes the profile over it.
    [RelayCommand]
    private async Task IgnoreGameChangesAsync()
    {
        if (!HasGameSyncChanges || string.IsNullOrWhiteSpace(gameSyncWatchKey))
            return;
        await RunEngineAsync(["sync", "accept", .. SyncPathArgs(gameSyncWatchKey)], includeProfile: HasProfileFile, mutatesProfile: false,
            busyLabel: N("Ignoring the game's changes..."), forceText: false);
        JoyPro.Logging.JoyProLog.Info("Watcher", GameOfWatchKey(gameSyncWatchKey).GameId + ": ignored " + GameSyncChanges.Count + " change(s)");
        DropGameChangeSnooze(gameSyncWatchKey);
        CloseGameSyncPanel();
        _ = ProcessGameSyncQueueAsync();
    }

    private void CloseGameSyncPanel()
    {
        HasGameSyncChanges = false;
        GameSyncMassRemoval = false;
        GameSyncMassRemovalWarning = string.Empty;
        GameSyncChanges.Clear();
        gameSyncWatchKey = string.Empty;
        gameSyncFingerprint = string.Empty;
        GameSyncTarget = string.Empty;
        GameSyncWhen = string.Empty;
    }

    // After an export or an import the game may be watched for the first time (its fingerprint was just recorded: an
    // import records a game that had no record yet). Up to 2.2.8 only an export refreshed the watch list, so a game only
    // imported was watched from the next start of JoyPro on.
    internal void OnEngineCommandFinished(IReadOnlyList<string> commandArgs, int exitCode)
    {
        // (an export or import of OpenKneeboard also writes the list of reserved buttons)
        if (IsExportOrImportCommand(commandArgs) && !commandArgs.Contains("--dry-run", StringComparer.OrdinalIgnoreCase))
            GameSyncPost(ReloadReservedInputs);
        if (exitCode != 0 || !gameSyncWatcherStarted || !WatchGameConfigs || commandArgs.Count < 2)
            return;
        if ((string.Equals(commandArgs[1], "export", StringComparison.OrdinalIgnoreCase) || string.Equals(commandArgs[1], "import", StringComparison.OrdinalIgnoreCase)) &&
            !commandArgs.Contains("--dry-run", StringComparer.OrdinalIgnoreCase))
            GameSyncPost(() => _ = RefreshGameConfigWatcherAsync(checkNow: false));
    }
}

// A postponed set of game changes ("Not now", ui-settings.json "snoozedGameChanges").
public sealed class GameChangeSnooze
{
    public string GameId { get; set; } = string.Empty;

    public string WatchKey { get; set; } = string.Empty;

    // The profile's full path in lower case.
    public string Profile { get; set; } = string.Empty;

    // The game's fingerprint (engine sync status) when the user said Not now.
    public string Fingerprint { get; set; } = string.Empty;

    public int Changes { get; set; }
}
