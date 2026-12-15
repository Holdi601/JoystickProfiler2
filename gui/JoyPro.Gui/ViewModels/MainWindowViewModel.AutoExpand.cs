using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JoyPro.Gui.Localization;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;

namespace JoyPro.Gui.Models
{
    // One line of the automatic expand's notice: an aircraft or game that was added, or an aircraft of the profile with
    // new commands (engine relations expand auto, docs/relation-builder.md#automatic-expand).
    public sealed class AutoExpandNoticeItem
    {
        public AutoExpandNoticeItem(string target, string title, string text, string reviewPlan, int toCheck)
        {
            Target = target;
            Title = title;
            Text = text;
            ReviewPlan = reviewPlan;
            ToCheck = toCheck;
        }

        // "GAME|key" (DCS|F-16C_50, FalconBMS|FalconBMS).
        public string Target { get; }

        public string Title { get; }

        public string Text { get; }

        // The plan with what was left open (empty: nothing open).
        public string ReviewPlan { get; }

        public int ToCheck { get; }
    }
}

namespace JoyPro.Gui.ViewModels
{
    // Automatically expand new aircraft and new commands (opt-in, Settings > Games and the Expand window): the look at the
    // games the Start page does anyway (start scan, the config watcher, a command-list refresh) also asks the engine what
    // is new since the last look (relations expand targets --known <file>); when something is, "relations expand auto"
    // only prepares the plan (relations expand auto --dry-run: the profile stays as it is). A notice says what it would add
    // with Insert into profile (applies the sure lines in one history step, then Undo takes that step back), Review (the
    // Expand window) and Not now. What was offered is kept, so the same offer does not come at every start. Nothing is
    // written into a game here (the export is the user's, on the Export page).
    public partial class MainWindowViewModel
    {
        // Off by default; Settings and the Expand window show the same switch (ui-settings.json).
        [ObservableProperty]
        private bool autoExpandNew;

        public ObservableCollection<AutoExpandNoticeItem> AutoExpandNotices { get; } = [];

        [ObservableProperty]
        private bool hasAutoExpandNotice;

        [ObservableProperty]
        private string autoExpandNoticeTitle = string.Empty;

        [ObservableProperty]
        private string autoExpandNoticeStatus = string.Empty;

        // The plan is ready and waits for Insert into profile (nothing is in the profile yet).
        [ObservableProperty]
        private bool autoExpandInsertable;

        // The known file the prepared plan belongs to.
        private string autoExpandPendingKnown = string.Empty;

        // A notice to the window (toast and taskbar flash, never the focus): title, text.
        public event Action<string, string>? AutoExpandNoticeRaised;

        // The history version the last automatic expand made (its Undo takes back only that one).
        private int autoExpandVersionId;

        private bool autoExpandRunning;

        public bool CanUndoAutoExpand => autoExpandVersionId > 0;

        partial void OnAutoExpandNewChanged(bool value)
        {
            SaveUiSettings();
            // Switched on: what is installed now is the start (an aircraft he has had for years is not "new").
            if (value && !loadingUiSettings && HasProfile && File.Exists(ProfilePath))
                AutoExpandBaselineTask = WriteAutoExpandBaselineAsync();
        }

        // The last baseline the switch started (tests wait for it).
        internal Task AutoExpandBaselineTask { get; private set; } = Task.CompletedTask;

        // <data>\AutoExpand\<profile id>.json: what JoyPro knew at the last look, per profile (engine EngineAutoExpand.KnownFile).
        internal static string AutoExpandKnownFile(string profilePath) =>
            Path.Combine(JoyPro.Logging.JoyProDataFolder.Root(), "AutoExpand", JoyPro.History.ProfileHistory.IdFor(profilePath) + ".json");

        private async Task WriteAutoExpandBaselineAsync()
        {
            string enginePath = ResolveEnginePath();
            if (string.IsNullOrWhiteSpace(enginePath) || !File.Exists(enginePath))
                return;
            List<string> args = ["--profile", ProfilePath, "--status", "false", "--benchmark", "false", "--load-corrections", "false",
                "relations", "expand", "auto", "--baseline", "--known", AutoExpandKnownFile(ProfilePath)];
            try
            {
                EngineCommandResult result = await cliClient.RunStreamingAsync(enginePath, args, new EngineRunOptions { LowPriority = true }, System.Threading.CancellationToken.None);
                if (result.ExitCode != 0)
                    JoyPro.Logging.JoyProLog.Warn("AutoExpand", "The start of the automatic expand could not be written: " + FirstLine(result.StandardError));
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
            {
                JoyPro.Logging.JoyProLog.Warn("AutoExpand", "The start of the automatic expand could not be written", ex);
            }
        }

        // The look found something new (its AutoExpand.Changes): the automatic expand runs once, in the background.
        private void AutoExpandAfterLook(JsonElement root, string knownFile)
        {
            if (!AutoExpandNew || autoExpandRunning || !root.TryGetProperty("AutoExpand", out JsonElement check) || check.ValueKind != JsonValueKind.Object)
                return;
            if (!ExpandJson.Elements(check, "Changes").Any())
                return;
            AutoExpandTask = PrepareAutoExpandAsync(knownFile);
        }

        // <data>\AutoExpand\<profile id>.offered.txt: what the notice offered last (so the same offer comes once).
        private static string AutoExpandOfferedFile(string knownFile) => Path.ChangeExtension(knownFile, ".offered.txt");

        // The plan only: relations expand auto --dry-run takes nothing into the profile and writes no known file.
        internal async Task<bool> PrepareAutoExpandAsync(string knownFile)
        {
            if (autoExpandRunning || !HasProfile)
                return false;
            autoExpandRunning = true;
            try
            {
                if (NeedsAutosaveFlush)
                    await FlushAutosaveAsync();
                List<string> args = ["relations", "expand", "auto", "--known", knownFile, "--llm", "off", "--dry-run"];
                args.AddRange(ExpandGripArguments());
                EngineCommandResult? result = await RunEngineAsync(args, includeProfile: true, mutatesProfile: false, busyLabel: N("Expanding to new aircraft..."),
                    forceText: false, background: true, countsAsBusy: false, lowPriority: true);
                if (result == null || result.ExitCode != 0)
                {
                    JoyPro.Logging.JoyProLog.Warn("AutoExpand", "relations expand auto --dry-run failed: " + FirstLine(result?.StandardError) + FirstLine(result?.StandardOutput));
                    return false;
                }
                using JsonDocument doc = JsonDocument.Parse(ExtractJsonPayload(result.StandardOutput));
                List<AutoExpandNoticeItem> lines = [];
                List<string> signature = [];
                int placedTotal = 0;
                foreach (JsonElement target in ExpandJson.Elements(doc.RootElement, "Targets"))
                {
                    int placed = ExpandJson.Get(target, "Placed"), toCheck = ExpandJson.Get(target, "ToCheck");
                    if (placed == 0 && toCheck == 0)
                        continue;
                    string title = ExpandJson.GetString(target, "Title");
                    string text = T("{0}: {1}, {2} to check", title, Plural("{0} command ready to place", "{0} commands ready to place", placed), toCheck);
                    lines.Add(new AutoExpandNoticeItem(ExpandJson.GetString(target, "Target"), title, text, string.Empty, toCheck));
                    signature.Add(ExpandJson.GetString(target, "Target") + "|" + ExpandJson.GetString(target, "Kind") + "|" + ExpandJson.Get(target, "NewCommands"));
                    placedTotal += placed;
                }
                if (lines.Count == 0)
                    return false;
                // The same offer is made once (Not now, or no answer, keeps it quiet until something new appears).
                string offered = string.Join("\n", signature.Order(StringComparer.Ordinal));
                string offeredFile = AutoExpandOfferedFile(knownFile);
                try
                {
                    if (File.Exists(offeredFile) && File.ReadAllText(offeredFile) == offered)
                        return false;
                    Directory.CreateDirectory(Path.GetDirectoryName(offeredFile) ?? ".");
                    File.WriteAllText(offeredFile, offered);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    JoyPro.Logging.JoyProLog.Warn("AutoExpand", "What was offered could not be kept", ex);
                }
                autoExpandPendingKnown = knownFile;
                autoExpandVersionId = 0;
                AutoExpandNotices.Clear();
                foreach (AutoExpandNoticeItem line in lines)
                    AutoExpandNotices.Add(line);
                AutoExpandNoticeTitle = T("Automatic expand");
                AutoExpandNoticeStatus = string.Empty;
                AutoExpandInsertable = placedTotal > 0;
                OnPropertyChanged(nameof(CanUndoAutoExpand));
                HasAutoExpandNotice = true;
                StatusText = string.Join("; ", lines.Select(l => l.Text));
                AutoExpandNoticeRaised?.Invoke(AutoExpandNoticeTitle, string.Join(Environment.NewLine, lines.Select(l => l.Text)));
                return true;
            }
            catch (Exception ex) when (ex is JsonException or IOException or InvalidOperationException)
            {
                JoyPro.Logging.JoyProLog.Warn("AutoExpand", "The automatic expand could not be read", ex);
                return false;
            }
            finally
            {
                autoExpandRunning = false;
            }
        }

        // Insert into profile: the prepared plan's sure lines, in one history step (Undo takes exactly that step back).
        [RelayCommand]
        private async Task InsertAutoExpandAsync()
        {
            if (!AutoExpandInsertable || autoExpandPendingKnown.Length == 0)
                return;
            string known = autoExpandPendingKnown;
            AutoExpandInsertable = false;
            if (!await RunAutoExpandAsync(known))
                AutoExpandNoticeStatus = T("Nothing could be inserted.");
        }

        // The last automatic expand started by a look (tests wait for it).
        internal Task<bool> AutoExpandTask { get; private set; } = Task.FromResult(false);

        internal async Task<bool> RunAutoExpandAsync(string knownFile)
        {
            if (autoExpandRunning || !HasProfile)
                return false;
            autoExpandRunning = true;
            try
            {
                // Edits not saved yet go in first: the engine expands the profile as the user sees it.
                if (NeedsAutosaveFlush)
                    await FlushAutosaveAsync();
                List<string> args = ["--history-note", T("Automatic expand"), "relations", "expand", "auto", "--known", knownFile, "--llm", "off"];
                args.AddRange(ExpandGripArguments());
                EngineCommandResult? result = await RunEngineAsync(args, includeProfile: true, mutatesProfile: true, busyLabel: N("Expanding to new aircraft..."),
                    forceText: false, background: true, countsAsBusy: false, lowPriority: true);
                if (result == null || result.ExitCode != 0)
                {
                    JoyPro.Logging.JoyProLog.Warn("AutoExpand", "relations expand auto failed: " + FirstLine(result?.StandardError) + FirstLine(result?.StandardOutput));
                    return false;
                }
                using JsonDocument doc = JsonDocument.Parse(ExtractJsonPayload(result.StandardOutput));
                JsonElement root = doc.RootElement;
                if (!ExpandJson.Has(root, "Changed"))
                    return false;
                List<AutoExpandNoticeItem> lines = [];
                List<(string Game, string Plane)> planes = [];
                foreach (JsonElement target in ExpandJson.Elements(root, "Targets"))
                {
                    int placed = ExpandJson.Get(target, "Placed"), toCheck = ExpandJson.Get(target, "ToCheck");
                    if (placed == 0 && toCheck == 0)
                        continue;
                    string title = ExpandJson.GetString(target, "Title");
                    string text = ExpandJson.GetString(target, "Kind") == "new-commands"
                        ? T("{0}: {1}, {2} to check", title, Plural("{0} new command placed", "{0} new commands placed", placed), toCheck)
                        : T("{0} added: {1}, {2} to check", title, Plural("{0} command placed", "{0} commands placed", placed), toCheck);
                    lines.Add(new AutoExpandNoticeItem(ExpandJson.GetString(target, "Target"), title, text, ExpandJson.GetString(target, "ReviewPlan"), toCheck));
                    if (placed > 0)
                        planes.Add((ExpandJson.GetString(target, "Game"), ExpandJson.GetString(target, "Plane")));
                }
                List<string> games = ExpandJson.Elements(root, "Games").Select(g => g.GetString() ?? string.Empty).Where(g => g.Length > 0).ToList();
                RefreshHistoryState();
                autoExpandVersionId = historyLog?.UndoSubject?.Id ?? 0;
                await RefreshRelationsAsync();
                await RefreshBindsAsync();
                // The Start page card does not offer what was just expanded.
                HashSet<string> done = new(lines.Select(l => l.Target), StringComparer.OrdinalIgnoreCase);
                newExpandTargets = newExpandTargets.Where(t => !done.Contains(t)).ToList();
                ShowNewExpandTargets();
                // The layouts of the new aircraft: the overlay and the HUD read the profile live; the cheat sheets are drawn
                // when the user makes cheat sheets (his folder, one per aircraft); the kneeboard comes with the export.
                await RenderAutoExpandSheetsAsync(planes);
                await ShowAutoExpandNoticeAsync(lines, games);
                return true;
            }
            catch (Exception ex) when (ex is JsonException or IOException or InvalidOperationException)
            {
                JoyPro.Logging.JoyProLog.Warn("AutoExpand", "The automatic expand could not be read", ex);
                return false;
            }
            finally
            {
                autoExpandRunning = false;
            }
        }

        // (the Expand window's plan uses the same) the grips set on the Devices page, so a twist grip is planned as one.
        private List<string> ExpandGripArguments()
        {
            List<string> args = [];
            Dictionary<string, string> grips = HudGrips();
            foreach (string device in ConnectedDevices.Where(d => d.Contains('{')))
            {
                if (ConfiguredGripOf(device, grips) is { Length: > 0 } grip)
                    args.AddRange(["--grip", device + "=" + grip]);
            }
            return args;
        }

        private Task ShowAutoExpandNoticeAsync(List<AutoExpandNoticeItem> lines, List<string> games)
        {
            AutoExpandNotices.Clear();
            foreach (AutoExpandNoticeItem line in lines)
                AutoExpandNotices.Add(line);
            AutoExpandNoticeTitle = T("Automatic expand");
            AutoExpandNoticeStatus = T("Export your games on the Export page when you are ready.");
            OnPropertyChanged(nameof(CanUndoAutoExpand));
            HasAutoExpandNotice = lines.Count > 0;
            if (lines.Count > 0)
                StatusText = string.Join("; ", lines.Select(l => l.Text)) + Environment.NewLine + AutoExpandNoticeStatus;
            return Task.CompletedTask;
        }

        // (tests and renders) the notice as the automatic expand shows it.
        internal void ShowAutoExpandNoticeForTests(List<AutoExpandNoticeItem> lines, int versionId, bool insertable = false)
        {
            autoExpandVersionId = versionId;
            AutoExpandNotices.Clear();
            foreach (AutoExpandNoticeItem line in lines)
                AutoExpandNotices.Add(line);
            AutoExpandNoticeTitle = T("Automatic expand");
            AutoExpandInsertable = insertable;
            OnPropertyChanged(nameof(CanUndoAutoExpand));
            HasAutoExpandNotice = lines.Count > 0;
        }

        // The cheat sheets of the new aircraft, when the user makes cheat sheets per aircraft into a folder of his: the
        // devices that have a picture with markers already (nothing is looked up or asked here).
        private async Task RenderAutoExpandSheetsAsync(List<(string Game, string Plane)> planes)
        {
            string folder = ResolveCheatSheetFolder();
            if (planes.Count == 0 || !LayoutIncludePlanes || folder.Length == 0 || !Directory.Exists(folder))
                return;
            List<string> devices = [];
            // The devices ticked on the Layout page; none ticked means every device with a picture.
            List<string> ticked = BuildEffectiveLayoutDeviceFilter();
            IEnumerable<string> candidates = ticked.Count > 0 ? ticked
                : layoutTemplateByDevice.Keys.Concat(ProfileDevices).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            foreach (string device in candidates)
            {
                string layout = string.Empty;
                if (TryResolveRememberedLayoutPathForDevice(device, out string remembered) && File.Exists(remembered))
                    layout = remembered;
                else if (DeviceReferenceService.CalloutFileOf(device) is { } callouts)
                    layout = MultiViewStore.PageForSheet(callouts) ?? callouts;
                if (layout.Length > 0)
                    devices.AddRange(["--device", device, "--layout-map", device + "=" + layout]);
            }
            if (devices.Count == 0)
                return;
            foreach (IGrouping<string, (string Game, string Plane)> game in planes.GroupBy(p => p.Game, StringComparer.OrdinalIgnoreCase))
            {
                List<string> args = ["layout", "render", "--path", folder];
                args.AddRange(devices);
                args.AddRange(["--game", game.Key]);
                if (string.Equals(game.Key, "DCS", StringComparison.OrdinalIgnoreCase))
                {
                    foreach ((string _, string plane) in game)
                        args.AddRange(["--plane", plane]);
                }
                args.AddRange(["--include-overview", "false", "--include-planes", "true", "--skip-missing-layouts", "true"]);
                args.AddRange(CheatSheetLookArguments());
                EngineCommandResult? rendered = await RunEngineAsync(args, includeProfile: true, mutatesProfile: false, busyLabel: N("Making cheat sheets..."),
                    background: true, countsAsBusy: false, lowPriority: true);
                if (rendered == null || rendered.ExitCode != 0)
                    JoyPro.Logging.JoyProLog.Warn("AutoExpand", "The cheat sheets of " + game.Key + " could not be drawn: " + FirstLine(rendered?.StandardError));
            }
        }

        // (tests) the picture with markers the cheat sheets of a device are drawn on, as the Layout page remembers it.
        internal void RememberLayoutForTests(string device, string layout) => RememberLayoutDeviceMapping(device, layout);

        // (tests) the look the Start page makes after its game scan.
        internal Task LookForNewExpandTargetsForTestsAsync() => LookForNewExpandTargetsAsync(System.Threading.CancellationToken.None, true);

        // Review: the Expand window with the aircraft ticked and what was left open as its plan.
        [RelayCommand]
        private async Task ReviewAutoExpandAsync(AutoExpandNoticeItem? item)
        {
            item ??= AutoExpandNotices.FirstOrDefault();
            if (item == null)
                return;
            HasAutoExpandNotice = false;
            AutoExpandInsertable = false;
            await OpenExpandReviewAsync(item.Target, item.ReviewPlan);
        }

        internal async Task OpenExpandReviewAsync(string target, string reviewPlan)
        {
            if (!HasProfile)
            {
                StatusText = T("Open or create a profile first.");
                return;
            }
            ResetExpandPlan();
            ExpandApplied = false;
            ExpandStatus = string.Empty;
            LoadExpandChoices();
            await LoadExpandTargetsAsync([target]);
            if (reviewPlan.Length > 0 && File.Exists(reviewPlan))
            {
                try
                {
                    ReadExpandPlan(await File.ReadAllTextAsync(reviewPlan));
                    expandPlanFile = reviewPlan;
                    ExpandStatus = T("What the automatic expand left for you to check. Tick what you want and press Insert into profile.");
                }
                catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
                {
                    ExpandStatus = T("No plan: {0}", ex.Message);
                }
            }
            ExpandRelationsDialogRequested?.Invoke();
        }

        // Undo: the automatic expand's version, when it is still the last change (else the history panel).
        [RelayCommand]
        private async Task UndoAutoExpandAsync()
        {
            RefreshHistoryState();
            if (autoExpandVersionId <= 0 || historyLog?.UndoSubject?.Id != autoExpandVersionId)
            {
                AutoExpandNoticeStatus = T("Other changes came after the automatic expand. Open the history (top bar) to take it back.");
                return;
            }
            await UndoLastChangeAsync();
            autoExpandVersionId = 0;
            OnPropertyChanged(nameof(CanUndoAutoExpand));
            AutoExpandNoticeStatus = T("Taken back.");
        }

        // Not now (and the close button): the notice goes; the same offer does not come again, only something new.
        [RelayCommand]
        private void CloseAutoExpandNotice()
        {
            HasAutoExpandNotice = false;
            AutoExpandInsertable = false;
        }

        [RelayCommand]
        private void NotNowAutoExpand() => CloseAutoExpandNotice();
    }
}
