using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JoyPro.Gui.Models;
using JoyPro.Setup;
using JoyPro.Gui.Localization;
using JoyPro.Gui.Services;

namespace JoyPro.Gui.ViewModels;

// The Setup wizard (docs/setup-wizard.md): 1 games (the ones watched on the Start page), 2 devices and their roles,
// 3 priorities (aircraft order, modifiers, realism), 4 the plan, 5 the review (sheets per device, what could not be
// placed, quality per aircraft; move, swap, remove), then Apply (one engine call = one undo step / history version)
// and Export. Every step runs the engine (engine setup devices | aircraft | plan | render | apply), like the CLI.
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public sealed partial class SetupWizardViewModel : ObservableObject
{
    // Runs an engine command; quiet = a background check that leaves the status line alone (cockpit entries).
    public delegate Task<EngineCommandResult?> EngineRunner(IReadOnlyList<string> args, bool includeProfile, bool mutatesProfile, string busyLabel, bool quiet);

    public static readonly string[] StepTitles = [N("Games"), N("Devices"), N("Priorities"), N("Plan"), N("Review")];
    private const string AllAircraft = "";

    private readonly EngineRunner runEngine;
    private readonly Func<Task>? onApplied;
    private readonly Action? onExport;
    private readonly string workFolder;
    private readonly List<SetupAircraftItem> allAircraft = [];
    private readonly Dictionary<string, Task<List<SetupSheetItem>>> sheets = new(StringComparer.OrdinalIgnoreCase);
    private string aircraftGames = string.Empty;
    private int planVersion;

    public SetupWizardViewModel(EngineRunner runEngine, IEnumerable<SetupGameChoice> games, Func<Task>? onApplied = null, Action? onExport = null, string? workFolder = null)
    {
        this.runEngine = runEngine;
        this.onApplied = onApplied;
        this.onExport = onExport;
        this.workFolder = workFolder ?? Path.Combine(Path.GetTempPath(), "JoyPro2", "setup-wizard", Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        for (int i = 0; i < StepTitles.Length; i++)
            Steps.Add(new SetupStepItem(i, T(StepTitles[i])));
        foreach (SetupGameChoice game in games)
            Games.Add(game);
        RoleOptions = SetupRoles.All.Select(r => new SetupRoleOption(r, EngineText.Tr(SetupRoles.Title(r)))).ToList();
        PriorityTree.TickChanged = PriorityTicked;
        InitActionStyles();
        PriorityTree.SearchWatermark = T("Search, e.g. F-16, helicopter, gunner, Star Citizen");
        UpdateSteps();
    }

    public ObservableCollection<SetupStepItem> Steps { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsGamesStep), nameof(IsDevicesStep), nameof(IsPrioritiesStep), nameof(IsPlanStep), nameof(IsReviewStep), nameof(CanGoBack), nameof(NextText), nameof(StepHeading),
        nameof(ShowsGamesStep), nameof(ShowsDevicesStep), nameof(ShowsPrioritiesStep), nameof(ShowsPlanStep), nameof(ShowsNext), nameof(ShowsBack))]
    private int currentStep;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanGoBack), nameof(CanGoNext), nameof(CanApply))]
    private bool isWorking;

    [ObservableProperty]
    private string status = string.Empty;

    public bool IsGamesStep => CurrentStep == 0;
    public bool IsDevicesStep => CurrentStep == 1;
    public bool IsPrioritiesStep => CurrentStep == 2;
    public bool IsPlanStep => CurrentStep == 3;
    public bool IsReviewStep => CurrentStep == 4;
    public bool CanGoBack => CurrentStep > 0 && !IsWorking;
    public bool CanGoNext => !IsWorking && CurrentStep < StepTitles.Length - 1;
    public string NextText => CurrentStep == 2 ? T("Make the plan") : CurrentStep == 3 ? T("Review") : T("Next");

    public string StepHeading => ShowsFinish ? T("Done! What next?") : QuickMode ? QuickHeading : CurrentStep switch
    {
        0 => T("1. Which games should JoyPro set up?"),
        1 => T("2. Your devices and what each one is for"),
        2 => T("3. What matters most to you"),
        3 => T("4. The plan"),
        _ => T("5. Review: what goes where")
    };

    // The quick path shows no step strip and no step numbers: one plain heading for what is on the screen.
    private string QuickHeading => QuickAsksStart ? T("Before JoyPro starts")
        : IsReviewStep && !QuickStuck ? T("Look: what goes where")
        : QuickAsksAircraft ? (Easy ? T("Which planes do you fly?") : T("Which aircraft do you fly?"))
        : QuickPadWorks ? T("Your controller already works")
        : QuickStuck ? T("One thing first")
        : T("Setting it up for you...");

    // The wizard's steps; the quick path shows only its card and the review (never a device list, a Next of the wizard or
    // a step number).
    public bool ShowsGamesStep => IsGamesStep && !QuickMode;

    public bool ShowsDevicesStep => IsDevicesStep && !QuickMode;

    public bool ShowsPrioritiesStep => IsPrioritiesStep && !QuickMode;

    public bool ShowsPlanStep => IsPlanStep && !QuickMode;

    public bool ShowsNext => !QuickMode && !IsReviewStep;

    // The quick review goes back to its aircraft question (when it asked one); the wizard goes back a step.
    public bool ShowsBack => !ShowsFinish && !QuickMode;

    // The main window's Easy words (German "du", the shortest texts) for the quick path's sentences.
    public Func<bool>? EasyWordsSource { get; set; }

    private bool Easy => EasyWordsSource?.Invoke() == true;

    partial void OnCurrentStepChanged(int value)
    {
        UpdateSteps();
        RaiseFinish();
        OnPropertyChanged(nameof(AsksHeadTracking));
        // (2.7.7) the Priorities step asks which grip each aircraft is flown with
        if (value == 2)
            _ = LoadProfileAircraftGripsAsync();
    }

    // The last screen after Apply: every step is done (none is current any more).
    private void UpdateSteps()
    {
        bool finished = ShowsFinish;
        foreach (SetupStepItem step in Steps)
        {
            step.IsCurrent = !finished && step.Index == CurrentStep;
            step.IsDone = finished || step.Index < CurrentStep;
        }
    }

    [RelayCommand]
    private void Back()
    {
        if (QuickMode)
            return;
        if (CurrentStep > 0)
            CurrentStep--;
    }

    [RelayCommand]
    private async Task NextAsync()
    {
        switch (CurrentStep)
        {
            case 0:
                if (ChosenGames.Count == 0)
                {
                    Status = T("Tick at least one game.");
                    return;
                }
                // The profile (when none is open) and the games whose binds the user keeps, before anything needs them.
                if (!await PrepareStartAsync())
                    return;
                CurrentStep = 1;
                if (Devices.Count == 0)
                    await DetectDevicesAsync();
                break;
            case 1:
                if (!Devices.Any(d => SetupRoles.Binds(d.Device.Role)))
                {
                    Status = T("Give at least one device a role (main stick, throttle, panel ...).");
                    return;
                }
                CurrentStep = 2;
                await LoadAircraftAsync();
                PrefillQuickPriorities();
                break;
            case 2:
                CurrentStep = 3;
                await MakePlanAsync();
                break;
            case 3:
                if (Plan == null)
                {
                    await MakePlanAsync();
                    if (Plan == null)
                        return;
                }
                CurrentStep = 4;
                await BuildReviewAsync();
                break;
        }
    }

    // ---- 1 games ----

    public ObservableCollection<SetupGameChoice> Games { get; } = [];

    public List<string> ChosenGames => Games.Where(g => g.TakesPart).Select(g => g.GameId).ToList();

    public bool HasGames => Games.Count > 0;

    // ---- 2 devices ----

    public IReadOnlyList<SetupRoleOption> RoleOptions { get; }

    public ObservableCollection<SetupDeviceItem> Devices { get; } = [];

    public ObservableCollection<string> Rules { get; } = [];

    [RelayCommand]
    private async Task DetectDevicesAsync()
    {
        List<string> args = ["setup", "devices"];
        AddDeviceChoices(args);
        EngineCommandResult? result = await Run(args, false, "Detecting your devices...");
        if (result == null || result.ExitCode != 0)
            return;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(MainWindowViewModel.ExtractJsonPayload(result.StandardOutput));
            Devices.Clear();
            foreach (JsonElement item in Array(doc.RootElement, "Devices"))
            {
                SetupDevice device = ReadDevice(item);
                SetupDeviceItem row = new(device, Int(item, "Inputs"), RoleOptions);
                // (a grip picked on a base: the grip's picture)
                row.Changed = () =>
                {
                    if (row.Picture?.ModelId != (row.Device.Grip.Length > 0 ? row.Device.Grip : row.Device.ModelId))
                        AttachThumbnail(row);
                    UpdateRules();
                };
                // (2.7.7) A grip picked here is the device's grip everywhere (Layout page, cards), and the roles and
                // input counts follow it (a base counts its grip's inputs).
                row.GripPicked = () =>
                {
                    try
                    {
                        if (row.Device.Grip.Length > 0)
                            DeviceReferenceService.SetGrip(row.Device.Device, row.Device.Grip);
                    }
                    catch (Exception)
                    {
                        // An unwritable grips file: the pick still counts for this wizard.
                    }
                    if (!IsWorking)
                        _ = DetectDevicesAsync();
                };
                AttachThumbnail(row);
                Devices.Add(row);
            }
            // (devices of one name keep their answers and pictures per device)
            DeviceTwins.Note(Devices.Select(d => d.Device.Device));
        }
        catch (JsonException)
        {
            Status = T("The device list could not be read; see Engine Output.");
            return;
        }
        // (2.7.7) "I swap grips on this base between aircraft" as this wizard or the profile has it
        await LoadProfileAircraftGripsAsync();
        SyncGripSwapBoxes();
        UpdateRules();
        Status = T("{0} devices. Check each role; change it in the list if JoyPro guessed wrong.", Devices.Count);
        InvalidatePlan();
    }

    // The rules in English (the quick path picks its notes from them) and as shown, in the language shown.
    private readonly List<string> englishRules = [];

    private void UpdateRules()
    {
        Rules.Clear();
        englishRules.Clear();
        foreach (string rule in SetupRoles.Rules(Devices.Select(d => d.Device).ToList()))
        {
            englishRules.Add(rule);
            Rules.Add(EngineText.Tr(rule));
        }
        RebuildAircraftGripRows();
        InvalidatePlan();
    }

    private void AddDeviceChoices(List<string> args)
    {
        // What the user said a device is (a grip picked on the Layout page or here, "Wrong device?"): the engine
        // identifies the device as that model.
        foreach (KeyValuePair<string, string> choice in DeviceReferenceService.AllChoices())
        {
            if (choice.Key.Contains('|') || choice.Key.Contains('=') || choice.Value.Length == 0 ||
                choice.Value.StartsWith(DeviceReferenceService.ClassChoicePrefix, StringComparison.OrdinalIgnoreCase))
                continue;
            args.AddRange(["--grip", choice.Key + "=" + choice.Value]);
        }
        foreach (SetupDeviceItem device in Devices)
        {
            if (device.SelectedRole != null && device.SelectedRole.Id != device.Device.ProposedRole)
                args.AddRange(["--role", device.Device.Device + "=" + device.SelectedRole.Id]);
            if (device.SelectedGrip != null)
                args.AddRange(["--grip", device.Device.Device + "=" + device.SelectedGrip.Id]);
        }
        // (2.7.7) the grip each aircraft is flown with
        AddAircraftGripChoices(args);
    }

    // "Wrong device?" on a device of the list: the user picks the real one (remembered, a report is kept) and the list
    // is detected again.
    [RelayCommand]
    private async Task ReportWrongDeviceAsync(SetupDeviceItem? row)
    {
        if (row == null)
            return;
        SetupDevice d = row.Device;
        // (issue #17) The model the row shows (the engine's: a grip that reports as a USB device of its own picked for a
        // base shows the plain base), the grip picked when the engine names none.
        WrongDetectionViewModel question = new(d.Device, d.VidPid, string.Empty, d.Axes, d.Buttons, d.Hats, null,
            d.ModelId.Length > 0 ? d.ModelId : d.Grip, d.Generic ? string.Empty : row.Name, "setup wizard");
        if (!await WrongDetectionDialog.AskAsync(question))
            return;
        await DetectDevicesAsync();
        Status = question.Reported ? T("JoyPro now treats '{0}' as {1}. A report for the device list is kept.", row.Name, question.Selected?.Name ?? string.Empty)
            : T("Always this grip on the {0}:", row.Name) + " " + (question.Selected?.Name ?? string.Empty);
    }

    // ---- 3 priorities ----

    // Games -> aircraft -> seats (Models/GameTreeItems.cs, docs/setup-wizard.md#seats): a tick puts a game, an aircraft or
    // one seat into the priority list as its next row. A game or an aircraft ticked as a whole keeps the rows its
    // children already have (the F-16 at priority 1, "the rest of DCS" at priority 2).
    public GameTreeModel PriorityTree { get; } = new();

    public ObservableCollection<SetupTierItem> Tiers { get; } = [];

    public IReadOnlyList<int> ModifierChoices { get; } = [0, 1, 2, 3, 4];

    // The tree's search (tests and the old filter box).
    [ObservableProperty]
    private string aircraftFilter = string.Empty;

    [ObservableProperty]
    private SetupTierItem? selectedTier;

    [ObservableProperty]
    private SetupAircraftItem? selectedTierAircraft;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ModifierText))]
    private int modifiers;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ModifierText))]
    private bool preferFewer = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RealismText))]
    private double realism = 50;

    public bool HasTiers => Tiers.Count > 0;

    public string ModifierText => Modifiers == 0
        ? T("No modifiers. JoyPro adds one only when your devices have too few buttons for the most important functions, and tells you.")
        : T("{0}. More only when your devices have too few buttons for the most important functions.", (PreferFewer ? T("Up to {0}, as few as possible", Modifiers) : T("Up to {0}, used where they help", Modifiers)));

    public string RealismText => Realism < 34
        ? T("Same button for the same job: a function is on the same button in every aircraft.")
        : Realism < 67
            ? T("In between: the same button for the same job, but aircraft with a very different real stick get their own buttons.")
            : T("Where the real aircraft has it: each button does what the real aircraft's button at that place does.");

    partial void OnAircraftFilterChanged(string value) => PriorityTree.SearchText = value;

    partial void OnModifiersChanged(int value) => ChoiceChanged();

    partial void OnPreferFewerChanged(bool value) => ChoiceChanged();

    partial void OnRealismChanged(double value) => ChoiceChanged();

    // Phase layers on a latched mode switch (engine setup plan --phase-layers): up = air to air, down = air to ground.
    public IReadOnlyList<string> PhaseLayerChoices => PhaseLayerChoice.All;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PhaseLayersText))]
    private string phaseLayers = PhaseLayerChoice.Automatic;

    public string PhaseLayersText => PhaseLayers switch
    {
        PhaseLayerChoice.Always => T("Always: a latched switch on your throttle or collective becomes a mode switch. Up = air to air, down = air to ground; your buttons do the functions of that phase. Flying, take-off and landing stay the same in every position."),
        PhaseLayerChoice.Off => T("Off: no mode switch; only modifier buttons you hold."),
        _ => T("Automatic: JoyPro uses a latched switch as a mode switch only when your buttons are too few for the functions of one combat phase (air to air, air to ground).")
    };

    partial void OnPhaseLayersChanged(string value) => ChoiceChanged();

    // "Do you use head tracking or VR?" (docs/setup-wizard.md#head-tracking): asked for the sims that support it; yes = no
    // buttons for looking around there (only the view recenter), no = looking around on a grip hat. "yes", "no" or empty
    // (not asked yet: planned like no).
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HeadTrackingYes))]
    [NotifyPropertyChangedFor(nameof(HeadTrackingNo))]
    private string headTrackingAnswer = string.Empty;

    public bool HeadTrackingYes
    {
        get => HeadTrackingAnswer == HeadTrackingChoice.Yes;
        set
        {
            if (value)
                HeadTrackingAnswer = HeadTrackingChoice.Yes;
        }
    }

    public bool HeadTrackingNo
    {
        get => HeadTrackingAnswer == HeadTrackingChoice.No;
        set
        {
            if (value)
                HeadTrackingAnswer = HeadTrackingChoice.No;
        }
    }

    // The question shows when a chosen game is one of those sims.
    public bool AsksHeadTracking => ChosenGames.Any(HeadTrackingChoice.Concerns);

    partial void OnHeadTrackingAnswerChanged(string value)
    {
        ChoiceChanged();
    }

    private Action<SetupWizardViewModel>? settingsChanged;

    // The choices of the last wizard (kept in the settings); later changes are reported back.
    public void UseSettings(AutoPlacementSettings settings, Action<SetupWizardViewModel>? changed)
    {
        settingsChanged = null;
        Modifiers = ModifierChoices.Contains(settings.WizardModifiers) ? settings.WizardModifiers : 0;
        PreferFewer = settings.WizardPreferFewer;
        Realism = Math.Clamp(settings.WizardRealism, 0, 100);
        PhaseLayers = PhaseLayerChoice.FromArgument(settings.WizardPhaseLayers);
        HeadTrackingAnswer = HeadTrackingChoice.Normalize(settings.WizardHeadTracking);
        UseActionStyleSettings(settings.WizardActionStyle, settings.WizardActionStyleFor);
        settingsChanged = changed;
    }

    private void ChoiceChanged()
    {
        InvalidatePlan();
        settingsChanged?.Invoke(this);
    }

    private async Task LoadAircraftAsync()
    {
        string games = string.Join(",", ChosenGames);
        if (games == aircraftGames && allAircraft.Count > 0)
            return;
        EngineCommandResult? result = await Run(["setup", "aircraft", "--games", games], false, "Reading the aircraft of your games...");
        if (result == null || result.ExitCode != 0)
            return;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(MainWindowViewModel.ExtractJsonPayload(result.StandardOutput));
            allAircraft.Clear();
            foreach (JsonElement item in Array(doc.RootElement, "Aircraft"))
            {
                string key = Text(item, "Key"), game = Text(item, "Game");
                // A game's own entry is the game, by the name the Start page shows.
                string name = key == game ? Games.FirstOrDefault(g => string.Equals(g.GameId, game, StringComparison.OrdinalIgnoreCase))?.Name ?? Text(item, "Name") : Text(item, "Name");
                allAircraft.Add(new SetupAircraftItem(key, game, Text(item, "ClassTitle"), name, Text(item, "Module"), Bool(item, "Installed"),
                    item.TryGetProperty("Popular", out JsonElement popular) && popular.ValueKind == JsonValueKind.Number ? popular.GetInt32() : -1, Bool(item, "Seat")));
            }
        }
        catch (JsonException)
        {
            Status = T("The aircraft list could not be read; see Engine Output.");
            return;
        }
        aircraftGames = games;
        BuildPriorityTree();
        // Aircraft of games that are no longer chosen leave the priority list.
        foreach (SetupTierItem tier in Tiers.ToList())
        {
            foreach (SetupAircraftItem plane in tier.Aircraft.Where(a => NodeOf(a) == null).ToList())
                tier.Aircraft.Remove(plane);
        }
        RemoveEmptyTiers();
        AfterTierChange();
        Status = T("Tick what you fly; the first ticks count most. Open a game to pick single aircraft, open an aircraft for its seats.");
        PutCockpitAircraftFirst();
        OpenTickedPaths();
    }

    // The tree of the chosen games, in the order of the first step, closed: every game at one look (DCS alone has more
    // than 60 aircraft). OpenTickedPaths opens the way to what is ticked inside a game.
    private void BuildPriorityTree()
    {
        List<GameTreeNode> roots = GameTree.Build(allAircraft.Select(a => new GameTreeSource(a.Key, a.Game, GameName(a.Game), a.Key == a.Game ? GameName(a.Game) : a.Name, a.Module,
            a.Key == a.Game ? string.Empty : T(a.ClassTitle))));
        roots = roots.OrderBy(r => GameOrder(r.Game)).ToList();
        foreach (GameTreeNode node in roots.SelectMany(r => r.SelfAndDescendants()))
            node.IsExpanded = false;
        PriorityTree.SetRoots(roots, true);
    }

    // A single aircraft or seat ticked inside a game that is not ticked as a whole: its game (and aircraft) open, so the
    // tick is seen; everything else stays closed.
    internal void OpenTickedPaths()
    {
        foreach (GameTreeNode node in PriorityTree.AllNodes().Where(n => n.HasChildren))
            node.IsExpanded = false;
        foreach (GameTreeNode node in PriorityTree.AllNodes().Where(n => n.Parent != null && n.IsChecked == true && n.Parent.IsChecked != true))
        {
            foreach (GameTreeNode above in node.Ancestors())
                above.IsExpanded = true;
        }
    }

    // The name the Start page shows for a game id.
    private string GameName(string game) => Games.FirstOrDefault(g => string.Equals(g.GameId, game, StringComparison.OrdinalIgnoreCase)) is { } choice && choice.Name.Length > 0 ? choice.Name : game;

    private int GameOrder(string game)
    {
        int index = Games.ToList().FindIndex(g => string.Equals(g.GameId, game, StringComparison.OrdinalIgnoreCase));
        return index < 0 ? int.MaxValue : index;
    }

    // ---- the priority rows and the tree's ticks ----

    // Seats the user unticked inside a game or aircraft that is ticked as a whole.
    private readonly HashSet<string> excludedLeaves = new(StringComparer.OrdinalIgnoreCase);

    // The row of each ticked seat / aircraft key (0 = the first row).
    private readonly Dictionary<string, int> leafTier = new(StringComparer.OrdinalIgnoreCase);

    // A chip's id: an aircraft key, "group:<game>|<aircraft>" for an aircraft with its seats, "game:<game>" for a game.
    internal static string NodeId(GameTreeNode node) => node.IsLeaf ? node.Key : node.IsGame ? "game:" + node.Key : "group:" + node.Game + "|" + node.Key; // nonloc

    private GameTreeNode? NodeOf(SetupAircraftItem chip) => PriorityTree.AllNodes().FirstOrDefault(n => string.Equals(NodeId(n), chip.Key, StringComparison.OrdinalIgnoreCase));

    // The chip of a tree entry in the priority list: an aircraft by its name ("Mi-24P: Operator" for one seat), an aircraft
    // with all its seats, a whole game.
    private SetupAircraftItem ChipFor(GameTreeNode node)
    {
        SetupAircraftItem? plane = node.IsLeaf ? allAircraft.FirstOrDefault(a => string.Equals(a.Key, node.Key, StringComparison.OrdinalIgnoreCase)) : null;
        string name = node.Kind == GameTreeKind.Seat && node.Parent != null ? node.Parent.Title + ": " + node.Title
            : !node.IsLeaf && node.Leaves().Any(l => leafTier.ContainsKey(l.Key)) ? (node.IsGame ? T("{0} (the other aircraft)", node.Title) : T("{0} (the other seats)", node.Title))
            : node.IsGame && !node.IsLeaf ? T("{0} (all aircraft)", node.Title)
            : !node.IsLeaf ? T("{0} (all seats)", node.Title)
            : node.Title;
        return plane != null ? plane with { Name = name } : new SetupAircraftItem(NodeId(node), node.Game, string.Empty, name);
    }

    private void ComputeLeafTiers()
    {
        leafTier.Clear();
        var chips = Tiers.SelectMany((t, i) => t.Aircraft.Select(a => (Tier: i, Node: NodeOf(a)))).Where(x => x.Node != null)
            .OrderByDescending(x => x.Node!.Depth).ThenBy(x => x.Tier).ToList();
        // The most specific tick wins: a seat's own row before its aircraft's, an aircraft's before its game's.
        foreach ((int tier, GameTreeNode? node) in chips)
        {
            foreach (GameTreeNode leaf in node!.Leaves())
            {
                if (leaf != node && excludedLeaves.Contains(leaf.Key))
                    continue;
                leafTier.TryAdd(leaf.Key, tier);
            }
        }
    }

    // A tick in the tree: ticked = its next row (only for what is not in a row yet); unticked = out of the list, also
    // inside a game or aircraft that stays ticked.
    private void PriorityTicked(GameTreeNode node, bool ticked)
    {
        List<GameTreeNode> leaves = node.Leaves().ToList();
        if (ticked)
        {
            foreach (GameTreeNode leaf in leaves)
                excludedLeaves.Remove(leaf.Key);
            ComputeLeafTiers();
            if (leaves.Any(l => !leafTier.ContainsKey(l.Key)))
            {
                SetupTierItem tier = NewTier();
                tier.Aircraft.Add(ChipFor(node));
            }
        }
        else
        {
            HashSet<string> ids = node.SelfAndDescendants().Select(NodeId).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (SetupTierItem tier in Tiers)
            {
                foreach (SetupAircraftItem chip in tier.Aircraft.Where(c => ids.Contains(c.Key)).ToList())
                    tier.Aircraft.Remove(chip);
            }
            foreach (GameTreeNode leaf in leaves)
                excludedLeaves.Add(leaf.Key);
            RemoveEmptyTiers();
        }
        AfterTierChange();
    }

    // The ticks and the "Priority n" chips of the tree from the rows.
    private void RefreshPriorityTree()
    {
        // An unticked seat stays out only while a game or aircraft above it is ticked.
        HashSet<string> chipIds = Tiers.SelectMany(t => t.Aircraft).Select(a => a.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (GameTreeNode leaf in PriorityTree.AllNodes().Where(n => n.IsLeaf && excludedLeaves.Contains(n.Key)).ToList())
        {
            if (!leaf.Ancestors().Any(a => chipIds.Contains(NodeId(a))))
                excludedLeaves.Remove(leaf.Key);
        }
        ComputeLeafTiers();
        foreach (GameTreeNode node in PriorityTree.AllNodes())
        {
            List<int> ranks = node.Leaves().Select(l => leafTier.TryGetValue(l.Key, out int t) ? t : -1).Where(t => t >= 0).Distinct().OrderBy(t => t).ToList();
            if (node.IsLeaf)
                node.SetCheckedSilently(ranks.Count > 0);
            node.Badge = ranks.Count == 0 ? string.Empty
                : T("Priority {0}", string.Join(", ", ranks.Take(3).Select(r => (r + 1).ToString(CultureInfo.CurrentCulture))) + (ranks.Count > 3 ? " ..." : string.Empty));
        }
        GameTree.RefreshAll(PriorityTree.Roots);
    }

    // ---- a cockpit layout picked on the Cockpits page ("Use this layout", docs/cockpits.md) ----

    private CockpitLayoutRequest? cockpitLayout;

    public CockpitLayoutRequest? CockpitLayout => cockpitLayout;

    public bool HasCockpitLayout => cockpitLayout != null;

    public string CockpitLayoutText => cockpitLayout == null ? string.Empty
        : T("Cockpit layout: {0} {1} (from the Cockpits page). Its aircraft comes first and the plan places its functions as in this cockpit.", cockpitLayout.AircraftName, cockpitLayout.VariantName);

    // The layout preview window (LayoutPreviewViewModel): the main window opens it with a plan file (null: the profile).
    public Action<string?>? OpenPreview { get; set; }

    private int previewFiles;

    // The plan as it is now (with the review's changes) for the layout preview window; null without a plan.
    public string? WritePreviewPlan()
    {
        if (Plan == null)
            return null;
        Directory.CreateDirectory(workFolder);
        string file = Path.Combine(workFolder, "plan-preview-" + (++previewFiles).ToString(CultureInfo.InvariantCulture) + ".json");
        File.WriteAllText(file, SetupPlanJson.Write(Plan, false), new UTF8Encoding(false));
        return file;
    }

    // "Where is what?": every device of the plan (after Apply: of the profile) for one game and aircraft at a time.
    [RelayCommand]
    private void ShowLayoutPreview()
    {
        OpenPreview?.Invoke(Applied ? null : WritePreviewPlan());
    }

    // The Start page's auto setup asked for these games (an open wizard): they are ticked, the others not, and the wizard
    // starts again at its first step.
    public void ChooseGames(IReadOnlyCollection<string> gameIds)
    {
        if (gameIds.Count == 0)
            return;
        foreach (SetupGameChoice game in Games)
            game.IsChosen = gameIds.Contains(game.GameId, StringComparer.OrdinalIgnoreCase);
        InvalidatePlan();
        CurrentStep = 0;
    }

    // The variant picked on the Cockpits page: its aircraft goes to the top of the priority list (once the aircraft of
    // the chosen games are read) and the plan reads that variant's stick and throttle layout (engine cockpits get
    // <aircraft> <variant> --json) for it, instead of the aircraft's first variant.
    public void UseCockpitLayout(CockpitLayoutRequest request)
    {
        cockpitLayout = request;
        OnPropertyChanged(nameof(CockpitLayout));
        OnPropertyChanged(nameof(HasCockpitLayout));
        OnPropertyChanged(nameof(CockpitLayoutText));
        InvalidatePlan();
        PutCockpitAircraftFirst();
        Status = CockpitLayoutText;
    }

    // An aircraft of the wizard's list that the picked cockpit names ("DCS:F-16C_50"; a game-wide entry by the game).
    private bool IsCockpitLayoutAircraft(string key)
    {
        if (cockpitLayout == null)
            return false;
        foreach (string entry in cockpitLayout.Games)
        {
            int colon = entry.IndexOf(':');
            string name = colon < 0 ? entry : entry[(colon + 1)..];
            if (string.Equals(name.Trim(), key, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private void PutCockpitAircraftFirst()
    {
        if (cockpitLayout == null || allAircraft.Count == 0)
            return;
        SetupAircraftItem? plane = allAircraft.FirstOrDefault(a => IsCockpitLayoutAircraft(a.Key));
        if (plane == null)
            return;
        GameTreeNode? node = PriorityTree.AllNodes().FirstOrDefault(n => n.IsLeaf && string.Equals(n.Key, plane.Key, StringComparison.OrdinalIgnoreCase));
        SetupAircraftItem chip = node != null ? ChipFor(node) : plane;
        if (Tiers.Count > 0 && Tiers[0].Aircraft.Any(a => a.Key == chip.Key))
            return;
        foreach (SetupTierItem tier in Tiers)
        {
            foreach (SetupAircraftItem same in tier.Aircraft.Where(a => a.Key == chip.Key).ToList())
                tier.Aircraft.Remove(same);
        }
        RemoveEmptyTiers();
        SetupTierItem first = new();
        first.Aircraft.Add(chip);
        Tiers.Insert(0, first);
        AfterTierChange();
    }

    // Puts an aircraft, an aircraft with its seats ("group:DCS|Mi-24P") or a game ("game:DCS") into the priority list
    // (tests, and the GUI's drag and drop): a new row at the end, or the last row.
    public void AddPriority(string key, bool equalToLast = false)
    {
        ComputeLeafTiers();
        GameTreeNode? node = PriorityTree.AllNodes().FirstOrDefault(n => string.Equals(NodeId(n), key, StringComparison.OrdinalIgnoreCase))
                             ?? PriorityTree.AllNodes().FirstOrDefault(n => n.IsLeaf && string.Equals(n.Key, key, StringComparison.OrdinalIgnoreCase));
        SetupAircraftItem? chip = node != null ? ChipFor(node) : allAircraft.FirstOrDefault(a => string.Equals(a.Key, key, StringComparison.OrdinalIgnoreCase));
        if (chip == null || Tiers.Any(t => t.Aircraft.Any(a => a.Key == chip.Key)))
            return;
        if (node != null)
        {
            foreach (GameTreeNode leaf in node.Leaves())
                excludedLeaves.Remove(leaf.Key);
            // (the tree shows the tick: the way to it opens)
            foreach (GameTreeNode above in node.Ancestors())
                above.IsExpanded = true;
        }
        SetupTierItem tier = equalToLast && Tiers.Count > 0 ? Tiers[^1] : NewTier();
        tier.Aircraft.Add(chip);
        AfterTierChange();
    }

    public void SetAircraftForTests(IEnumerable<SetupAircraftItem> aircraft, string games)
    {
        allAircraft.Clear();
        allAircraft.AddRange(aircraft);
        aircraftGames = games;
        BuildPriorityTree();
        AfterTierChange();
    }

    // Asks before a delete (MainWindowViewModel.ConfirmDeleteAsync: every time, with the bin); null (tests): no question.
    internal Func<string, string, string, Task<bool>>? ConfirmDelete { get; set; }

    private Task<bool> AskDeleteAsync(string title, string message, string label) => ConfirmDelete?.Invoke(title, message, label) ?? Task.FromResult(true);

    [RelayCommand]
    private async Task RemovePriorityAsync()

    {
        if (SelectedTier == null)
            return;
        bool one = SelectedTierAircraft != null && SelectedTier.Aircraft.Contains(SelectedTierAircraft);
        if (!await AskDeleteAsync(one ? T("Take {0} out of the priorities?", SelectedTierAircraft!) : T("Take the row with {0} aircraft out of the priorities?", SelectedTier.Aircraft.Count),
                T("The setup treats it like any aircraft without a priority."), "Remove"))
            return;
        if (SelectedTierAircraft != null && SelectedTier.Aircraft.Contains(SelectedTierAircraft))
            SelectedTier.Aircraft.Remove(SelectedTierAircraft);
        else
            SelectedTier.Aircraft.Clear();
        RemoveEmptyTiers();
        AfterTierChange();
    }

    [RelayCommand]
    private void PriorityUp() => MoveTier(-1);

    [RelayCommand]
    private void PriorityDown() => MoveTier(1);

    // The selected row counts the same as the one above it.
    [RelayCommand]
    private void MergeWithAbove()
    {
        if (SelectedTier == null)
            return;
        int index = Tiers.IndexOf(SelectedTier);
        if (index <= 0)
            return;
        SetupTierItem above = Tiers[index - 1];
        foreach (SetupAircraftItem plane in SelectedTier.Aircraft.ToList())
            above.Aircraft.Add(plane);
        Tiers.RemoveAt(index);
        SelectedTier = above;
        AfterTierChange();
    }

    // The selected aircraft gets a row of its own right below its current one.
    [RelayCommand]
    private void SplitFromRow()
    {
        if (SelectedTier == null || SelectedTierAircraft == null || SelectedTier.Aircraft.Count < 2)
            return;
        int index = Tiers.IndexOf(SelectedTier);
        // Kept in a local: the list drops its selection with the removed item, and the property is null then.
        SetupAircraftItem plane = SelectedTierAircraft;
        SelectedTier.Aircraft.Remove(plane);
        SetupTierItem tier = new();
        tier.Aircraft.Add(plane);
        Tiers.Insert(index + 1, tier);
        AfterTierChange();
    }

    // Drag and drop: moves an aircraft into another row (or a new row at the end), equal to the aircraft there.
    public void DropAircraft(SetupAircraftItem plane, SetupTierItem? target)
    {
        foreach (SetupTierItem tier in Tiers)
            tier.Aircraft.Remove(plane);
        if (target == null || !Tiers.Contains(target))
            target = NewTier();
        target.Aircraft.Add(plane);
        RemoveEmptyTiers();
        AfterTierChange();
    }

    // Drag and drop of a whole row onto another: it takes that row's place.
    public void MoveTierTo(SetupTierItem tier, SetupTierItem target)
    {
        int from = Tiers.IndexOf(tier);
        int to = Tiers.IndexOf(target);
        if (from < 0 || to < 0 || from == to)
            return;
        Tiers.Move(from, to);
        AfterTierChange();
    }

    private void MoveTier(int delta)
    {
        if (SelectedTier == null)
            return;
        int index = Tiers.IndexOf(SelectedTier);
        int target = index + delta;
        if (index < 0 || target < 0 || target >= Tiers.Count)
            return;
        SetupTierItem tier = SelectedTier;
        Tiers.Move(index, target);
        SelectedTier = tier;
        AfterTierChange();
    }

    private SetupTierItem NewTier()
    {
        SetupTierItem tier = new();
        Tiers.Add(tier);
        return tier;
    }

    private void RemoveEmptyTiers()
    {
        foreach (SetupTierItem tier in Tiers.Where(t => t.Aircraft.Count == 0).ToList())
            Tiers.Remove(tier);
    }

    private void AfterTierChange()
    {
        for (int i = 0; i < Tiers.Count; i++)
        {
            Tiers[i].Rank = i + 1;
            Tiers[i].Refresh();
        }
        OnPropertyChanged(nameof(HasTiers));
        RefreshPriorityTree();
        RebuildAircraftGripRows();
        InvalidatePlan();
    }

    // engine setup plan --priorities: the rows (">") of aircraft keys ("|"); a game or an aircraft ticked as a whole stands
    // for its seats that have no row of their own (never the AI menu).
    public string PriorityArgument()
    {
        ComputeLeafTiers();
        List<string> rows = [];
        HashSet<string> written = new(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < Tiers.Count; i++)
        {
            List<string> keys = [];
            foreach (SetupAircraftItem chip in Tiers[i].Aircraft)
            {
                GameTreeNode? node = NodeOf(chip);
                IEnumerable<string> leaves = node == null ? [chip.Key] : node.Leaves().Select(l => l.Key).Where(k => leafTier.TryGetValue(k, out int t) && t == i);
                foreach (string key in leaves)
                {
                    if (written.Add(key))
                        keys.Add(key);
                }
            }
            if (keys.Count > 0)
                rows.Add(string.Join("|", keys));
        }
        return string.Join(">", rows);
    }

    // The aircraft keys of the priority list, the most important first.
    private List<string> PriorityKeys() => PriorityArgument().Split('>', '|').Where(k => k.Length > 0).ToList();

    // ---- 4 plan ----

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPlan), nameof(PlanHeadline), nameof(ShowsTuuvasCredit))]
    private SetupPlan? plan;

    public bool HasPlan => Plan != null;

    // Settings > Game controllers: the controller style (docs/gamepad-layout.md) or classic; set by the main window.
    public bool ControllerStylePads { get; private set; } = true;

    internal void SetControllerStylePads(bool value)
    {
        ControllerStylePads = value;
        OnPropertyChanged(nameof(ShowsTuuvasCredit));
    }

    // The plan lays out a game controller in the controller style, inspired by Tuuvas's DCS gamepad layouts: his name
    // and a link under the headline.
    public bool ShowsTuuvasCredit => HasPlan && ControllerStylePads &&
        Devices.Any(d => IsGamepad(d.Device) && !string.Equals(d.SelectedRole?.Id, "unused", StringComparison.OrdinalIgnoreCase)); // nonloc

    [RelayCommand]
    private void OpenTuuvasLayouts() => CockpitsViewModel.OpenUrl(MainWindowViewModel.TuuvasLayoutsUrl);

    public ObservableCollection<string> PlanNotes { get; } = [];

    public ObservableCollection<SetupQualityRow> Quality { get; } = [];

    public ObservableCollection<string> PlanModifiers { get; } = [];

    public ObservableCollection<SetupNotPlacedRow> NotPlaced { get; } = [];

    public ObservableCollection<string> PlanRules { get; } = [];

    public bool HasNoPlanModifiers => PlanModifiers.Count == 0;

    // "N of your binds kept": the user's own binds the plan keeps, one per command and aircraft (SetupPlanRelation.OwnBinds),
    // so the number matches "DCS World already has N binds of yours" on the first step.
    internal static int KeptBindCount(SetupPlan plan) => plan.Relations.Where(r => r.Kept && !r.Removed).Sum(r => Math.Max(1, r.OwnBinds));

    public string PlanHeadline
    {
        get
        {
            if (Plan == null)
                return T("No plan yet.");
            int placed = Plan.Placed.Count(r => !r.Kept);
            // The quick path: plain and calm. What did not fit is shown under "Change something", the important ones first.
            if (QuickMode)
            {
                // "Important, no room" only for an essential nothing else covers: not a wheel brake axis next to the
                // wheel brake button, not a lever the devices do not have (propeller, mixture, a second engine).
                bool essentials = !NotPlaced.Any(r => r.IsImportantGap);
                if (NotPlaced.Count == 0)
                    return T("All {0} game controls are set.", placed);
                return essentials
                    ? T("All important buttons are set. Some rare extras had no room ({0}). That is OK.", NotPlaced.Count)
                    : Easy
                        ? T("{0} game controls are on your stick. A few important ones did not fit. Click Change something to see them.", placed)
                        : T("{0} game controls are on your stick. A few important ones had no room: Change something shows them.", placed);
            }
            // (the user's own binds, counted like the question on the first step counts them: one per command and aircraft)
            int kept = KeptBindCount(Plan);
            // (fix 2.7.6, walkthrough 2: "8 of your binds kept" after the first step counted 11 - 3 were on the throttle that
            // was not plugged in) The binds the first step counted that the plan does not hold are said with the reason.
            int counted = Games.Where(g => g.KeepsBinds).Sum(g => g.HasAircraftBinds ? g.AircraftBinds.Where(a => g.ChoiceFor(a.Key) == SetupGameChoice.Keep).Sum(a => a.Binds) : g.OwnBinds);
            string keptText = kept > 0 ? T(", {0} of your binds kept", kept) : string.Empty;
            if (kept > 0 && counted > kept)
                keptText += T(" ({0} are on a device that isn't connected or not part of this setup)", counted - kept);
            return T("{0} functions placed{1}, {2} not placed, {3}.", placed, keptText, Plan.NotPlaced.Count, (Plan.Modifiers.Count == 0 ? T("no modifier") : Plural("{0} modifier", "{0} modifiers", Plan.Modifiers.Count)));
        }
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanApply), nameof(ShowsBack))]
    private bool applied;

    // One main button at a time: after "Use these buttons" the quick path's next button is the only blue one.
    public bool CanApply => !IsWorking && !((QuickMode || StartedQuick) && Applied);

    // The window closes itself (the quick path after "Write to my game" or "Set up the pretend controller").
    public event Action? CloseRequested;

    public void RequestClose() => CloseRequested?.Invoke();

    public string PlanFile => Path.Combine(workFolder, "plan.json");

    private void InvalidatePlan()
    {
        if (Plan == null)
            return;
        Plan = null;
        Applied = false;
        sheets.Clear();
    }

    [RelayCommand]
    private async Task MakePlanAsync()
    {
        Directory.CreateDirectory(workFolder);
        if (File.Exists(PlanFile))
            File.Delete(PlanFile);
        List<string> args = await PlanArgumentsAsync(Modifiers, PlanFile);
        LastPlanArguments = args;
        EngineCommandResult? result = await Run(args, false, "Making the plan...");
        if (result == null || result.ExitCode != 0)
        {
            // An engine without the toggle / separate choice: said in plain words.
            if (result != null && (result.StandardError + result.StandardOutput).Contains("--action-style", StringComparison.Ordinal))
                Status = T("This JoyPro version cannot choose between toggle and separate buttons yet; set it back to Automatic.");
            return;
        }
        SetupPlan? made = ReadPlanFile(PlanFile) ?? ReadPlanText(result.StandardOutput);
        if (made == null)
        {
            Status = T("The plan could not be read; see Engine Output.");
            return;
        }
        ReadGameTitles(File.Exists(PlanFile) ? File.ReadAllText(PlanFile, Encoding.UTF8) : MainWindowViewModel.ExtractJsonPayload(result.StandardOutput));
        LoadPlan(made);
        Status = PlanHeadline;
        // What more modifiers would cover (quietly; the full wizard shows it on the plan page).
        if (!QuickMode)
            _ = MeasureCoverageAsync(false);
    }

    // The arguments of the last engine setup plan (tests: the quick path passes the same choices as the full wizard).
    internal IReadOnlyList<string> LastPlanArguments { get; private set; } = [];

    // engine setup plan with the wizard's choices and the given number of modifiers, written to the given file.
    private async Task<List<string>> PlanArgumentsAsync(int modifiers, string outPlan, bool? preferFewer = null)
    {
        List<string> args = ["setup", "plan", "--games", string.Join(",", ChosenGames), "--modifiers", modifiers.ToString(CultureInfo.InvariantCulture),
            (preferFewer ?? PreferFewer) ? "--prefer-fewer" : "--use-all-modifiers", "--realism", (Realism / 100.0).ToString("0.###", CultureInfo.InvariantCulture),
            "--phase-layers", PhaseLayerChoice.ToArgument(PhaseLayers)];
        if (HeadTrackingAnswer.Length > 0)
            args.AddRange(["--head-tracking", HeadTrackingAnswer]);
        // The quick path: only the aircraft the user said they fly (their seats come with them). Aircraft whose binds the
        // user ignores (the first step's answers per aircraft) are left out of the plan.
        List<string>? only = QuickMode && QuickAircraft.Count > 0 && ChosenAircraftKeys().Count > 0 ? ChosenAircraftKeys() : null;
        if (Games.Any(g => g.LeavesAircraftOut))
        {
            if (!ChosenGames.All(g => allAircraft.Any(a => string.Equals(a.Game, g, StringComparison.OrdinalIgnoreCase))))
                await LoadAircraftAsync();
            HashSet<string> ignored = IgnoredAircraftKeys();
            if (ignored.Count > 0)
            {
                only = (only ?? allAircraft.Where(a => string.Equals(a.Game, "DCS", StringComparison.OrdinalIgnoreCase)).Select(a => a.Key).ToList()).Where(k => !ignored.Contains(k)).ToList();
                // (every listed aircraft left out: no aircraft of its own, only the shared input layers)
                if (only.Count == 0)
                    only.Add("-");
            }
        }
        if (only is { Count: > 0 })
            args.AddRange(["--only-aircraft", string.Join(",", only)]);
        string priorities = PriorityArgument();
        if (priorities.Length > 0)
            args.AddRange(["--priorities", priorities]);
        AddActionStyleArguments(args);
        AddDeviceChoices(args);
        foreach (string file in await CockpitEntriesAsync())
            args.AddRange(["--cockpit-file", file]);
        args.AddRange(["--out-plan", outPlan]);
        return args;
    }

    // The cockpit database (engine cockpits get <aircraft> --json): real HOTAS positions of the priority aircraft for
    // the realism slider. Without it (older engine, unknown aircraft) the plan uses the knowledge map.
    private async Task<List<string>> CockpitEntriesAsync()
    {
        List<string> files = [];
        if (Realism < 1)
            return files;
        foreach (string key in PriorityKeys().Take(12))
        {
            // The variant picked on the Cockpits page for its aircraft, else the aircraft's first variant.
            IReadOnlyList<string> get = IsCockpitLayoutAircraft(key) ? cockpitLayout!.EngineArguments : ["cockpits", "get", key, "--json"];
            EngineCommandResult? result = await runEngine(get, false, false, T("Reading the cockpit of {0}...", key), true);
            if (result == null || result.ExitCode != 0)
            {
                // No cockpit database in this engine: stop asking.
                if (result != null && (result.StandardError + result.StandardOutput).Contains("Unknown command area", StringComparison.OrdinalIgnoreCase))
                    break;
                continue;
            }
            string json = MainWindowViewModel.ExtractJsonPayload(result.StandardOutput);
            if (json.Length == 0 || (json[0] != '{' && json[0] != '['))
                continue;
            string file = Path.Combine(workFolder, "cockpit-" + Safe(key) + ".json");
            File.WriteAllText(file, json, new UTF8Encoding(false));
            files.Add(file);
        }
        return files;
    }

    public void LoadPlan(SetupPlan made)
    {
        Plan = made;
        Applied = false;
        planVersion++;
        sheets.Clear();
        PlanNotes.Clear();
        foreach (string note in made.Notes.Concat(made.Warnings))
            PlanNotes.Add(WithGameNames(EngineText.Tr(note)));
        Quality.Clear();
        foreach (SetupQuality quality in made.Quality)
            Quality.Add(new SetupQualityRow(quality));
        PlanModifiers.Clear();
        foreach (SetupPlanModifier modifier in made.Modifiers)
            PlanModifiers.Add(modifier.Name + " = " + SetupPlanText.DeviceName(made, modifier.Device) + " " + ReadableNames.Where(modifier.Input, modifier.Control) +
                              (modifier.Forced ? " - " + T("added because the inputs are too few") : string.Empty) + " - " + EngineText.Tr(modifier.Reason));
        PlanRules.Clear();
        foreach (string rule in made.Rules)
            PlanRules.Add(EngineText.Tr(rule));
        OnPropertyChanged(nameof(HasNoPlanModifiers));
        RefreshNotPlaced();
        OnPropertyChanged(nameof(PlanHeadline));
        BuildPlanTrees(made);
        BuildDevicePictures(made);
        // (2.7.6, walkthrough: after "Use this" the comparison fell back to "Compare" while it was measured again) The
        // comparison stays until the new numbers replace it (MeasureCoverageAsync runs right after the plan).
        if (!CoverageKnown)
        {
            CoverageChoices.Clear();
            CoverageNote = string.Empty;
        }
        else
        {
            MarkCoverageCurrent(made);
        }
    }

    // "... of IL2Game" -> "... of IL-2 Sturmovik: Great Battles": the plan's notes name the games as the Start page does.
    private string WithGameNames(string text)
    {
        foreach (SetupGameChoice game in Games.Where(g => g.Name.Length > 0 && g.Name != g.GameId))
            text = System.Text.RegularExpressions.Regex.Replace(text, @"(?<![\w-])" + System.Text.RegularExpressions.Regex.Escape(game.GameId) + @"(?![\w-])", game.Name.Replace("$", "$$"));
        return text;
    }

    private void RefreshNotPlaced()
    {
        NotPlaced.Clear();
        if (Plan != null)
        {
            // (fix 2.7.6, walkthrough 2: with the A-10C II shown the list had the F/A-18's launch bar and Elite's roll) The
            // aircraft shown on the review, else the aircraft the user picked (all of them without a priority list).
            string shown = SelectedReviewAircraft?.Id ?? AllAircraft;
            HashSet<string> keys = shown.Length == 0
                ? Plan.Priorities.SelectMany(t => t).ToHashSet(StringComparer.OrdinalIgnoreCase)
                : reviewPickKeys.TryGetValue(shown, out HashSet<string>? picked) ? picked : new HashSet<string>([shown], StringComparer.OrdinalIgnoreCase);
            foreach (SetupNotPlaced item in Plan.NotPlaced.OrderByDescending(n => n.Importance))
            {
                if (keys.Count > 0 && !item.Aircraft.Any(keys.Contains) && !item.Items.Any(i => keys.Contains(i.Plane) || keys.Contains(i.Seat) || keys.Contains(i.Game)))
                    continue;
                // Quick path: an alternative the plan covers (ThrottleLeft / ThrottleRight while the throttle is placed)
                // is no gap for the user.
                if (QuickMode && SetupNotPlacedRow.CoveredByPlan(Plan, item))
                    continue;
                NotPlaced.Add(new SetupNotPlacedRow(item, QuickMode));
            }
        }
        OnPropertyChanged(nameof(HasNotPlaced));
        OnPropertyChanged(nameof(PlanHeadline));
    }

    private static SetupPlan? ReadPlanFile(string file)
    {
        try
        {
            return File.Exists(file) ? SetupPlanJson.Read(File.ReadAllText(file, Encoding.UTF8)) : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static SetupPlan? ReadPlanText(string output)
    {
        try
        {
            return SetupPlanJson.Read(MainWindowViewModel.ExtractJsonPayload(output));
        }
        catch (Exception)
        {
            return null;
        }
    }

    // ---- 5 review ----

    public ObservableCollection<SetupRoleOption> ReviewDevices { get; } = [];

    public ObservableCollection<SetupRoleOption> ReviewAircraft { get; } = [];

    // A game with one setup for all of it (ACE COMBAT, IL-2) has nothing to pick: "All aircraft together" and the game
    // itself show the same; the choice shows only with two aircraft or more.
    public bool ShowsAircraftChoice => ReviewAircraft.Count > 2;

    // (2.7.6) A new list per refresh, never the shown one changed: the rows are renumbered when the device's numbered
    // picture arrives, and a reader of the old list (a test, the list being laid out) never sees it change under it.
    [ObservableProperty]
    private ObservableCollection<SetupReviewRow> reviewRows = [];

    public ObservableCollection<SetupTargetItem> MoveTargets { get; } = [];

    public ObservableCollection<SetupReviewRow> SwapCandidates { get; } = [];

    [ObservableProperty]
    private SetupRoleOption? selectedReviewDevice;

    [ObservableProperty]
    private SetupRoleOption? selectedReviewAircraft;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedRow), nameof(ShowsChangeBox))]
    private SetupReviewRow? selectedRow;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsChangeBox))]
    private SetupNotPlacedRow? selectedNotPlaced;

    [ObservableProperty]
    private SetupTargetItem? selectedMoveTarget;

    [ObservableProperty]
    private SetupReviewRow? selectedSwapRow;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSheet))]
    private Bitmap? sheetImage;

    [ObservableProperty]
    private string sheetNote = string.Empty;

    public bool HasSheet => SheetImage != null;

    // The numbered spots on the shown picture (empty: the picture is the whole callout sheet) and its width / height.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSheetSpots))]
    private IReadOnlyList<SetupSpot> sheetSpots = [];

    public bool HasSheetSpots => SheetSpots.Count > 0;

    [ObservableProperty]
    private double sheetAspect;

    // The device and aircraft the spots belong to ("" = none shown).
    private string spotsKey = string.Empty;

    // Input -> the number of its spot, for the device and aircraft the shown picture belongs to.
    private Dictionary<string, int> SpotsFor(string device, string aircraft)
    {
        Dictionary<string, int> map = new(StringComparer.OrdinalIgnoreCase);
        if (spotsKey.Length == 0 || spotsKey != device + "|" + aircraft)
            return map;
        foreach (SetupSpot spot in SheetSpots)
            foreach (string input in spot.Inputs)
                map.TryAdd(input, spot.Number);
        return map;
    }

    // The review's drawing larger (1 = fits the panel; the labels are small at 1280 pixels): - / Fit / +, Ctrl + mouse wheel.
    public const double MaxSheetZoom = 6;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SheetZoomText), nameof(SheetZoomed))]
    private double sheetZoom = 1;

    public string SheetZoomText => Math.Round(SheetZoom * 100).ToString("0", CultureInfo.CurrentCulture) + " %";

    public bool SheetZoomed => SheetZoom > 1.001;

    partial void OnSheetZoomChanged(double value)
    {
        double clamped = Math.Clamp(value, 1, MaxSheetZoom);
        if (Math.Abs(clamped - value) > 0.0001)
            SheetZoom = clamped;
    }

    [RelayCommand]
    private void ZoomSheetIn() => SheetZoom = Math.Min(MaxSheetZoom, SheetZoom * 1.5);

    [RelayCommand]
    private void ZoomSheetOut() => SheetZoom = Math.Max(1, SheetZoom / 1.5);

    [RelayCommand]
    private void ZoomSheetFit() => SheetZoom = 1;

    public bool HasSelectedRow => SelectedRow != null;

    public bool HasNotPlaced => NotPlaced.Count > 0;

    private async Task BuildReviewAsync()
    {
        if (Plan == null)
            return;
        string? device = SelectedReviewDevice?.Id;
        string? aircraft = SelectedReviewAircraft?.Id;
        ReviewDevices.Clear();
        // The quick path: short names, a gamepad is a controller held with both hands (not "Main stick (right hand)").
        foreach (SetupDevice d in Plan.Devices.Where(d => SetupRoles.Binds(d.Role)))
            ReviewDevices.Add(new SetupRoleOption(d.Device, QuickMode
                ? QuickDeviceName(d) + " (" + (IsGamepad(d) ? T("Controller") : EngineText.Tr(SetupRoles.Title(d.Role))) + ")"
                : SetupRoles.Short(d) + " (" + EngineText.Tr(SetupRoles.Title(d.Role)) + ")"));
        ReviewAircraft.Clear();
        reviewPickKeys.Clear();
        List<SetupAircraftPick> chosen = QuickMode ? QuickAircraft.Where(a => a.IsChosen).ToList() : [];
        if (chosen.Count > 0)
        {
            // The quick path: only the aircraft the user chose, by the names a person reads (the first one shown first).
            if (chosen.Count > 1)
                ReviewAircraft.Add(new SetupRoleOption(AllAircraft, T("All aircraft together")));
            foreach (SetupAircraftPick pick in chosen)
            {
                ReviewAircraft.Add(new SetupRoleOption(PickPrefix + pick.Name, pick.Name));
                reviewPickKeys[PickPrefix + pick.Name] = new HashSet<string>(pick.Keys, StringComparer.OrdinalIgnoreCase);
            }
        }
        else
        {
            // The quick path speaks no JoyPro words ("relation").
            ReviewAircraft.Add(new SetupRoleOption(AllAircraft, QuickMode ? T("All aircraft together") : T("All aircraft (relation names)")));
            foreach (SetupQuality quality in Plan.Quality.Where(q => !SeatGroups.IsPseudoSeat(q.Aircraft)).OrderBy(q => q.Tier < 0 ? int.MaxValue : q.Tier).ThenBy(q => q.Aircraft, StringComparer.OrdinalIgnoreCase))
                ReviewAircraft.Add(new SetupRoleOption(quality.Aircraft, SeatName(quality.Aircraft) + (quality.Tier >= 0 ? T(" (priority {0})", (quality.Tier + 1)) : string.Empty)));
            BuildReviewAircraftTree();
        }
        OnPropertyChanged(nameof(ShowsAircraftChoice));
        OnPropertyChanged(nameof(ShowsAircraftTree));
        OnPropertyChanged(nameof(ShowsAircraftCombo));
        SelectedReviewDevice = ReviewDevices.FirstOrDefault(d => d.Id == device) ?? ReviewDevices.FirstOrDefault();
        SelectedReviewAircraft = ReviewAircraft.FirstOrDefault(a => a.Id == aircraft)
                                 ?? (chosen.Count > 0 ? ReviewAircraft.FirstOrDefault(a => a.Id.StartsWith(PickPrefix, StringComparison.Ordinal)) : null)
                                 ?? (ReviewAircraft.Count > 1 && Plan.Priorities.Count > 0 ? ReviewAircraft[1] : ReviewAircraft.FirstOrDefault());
        // The first look: the device that holds the most of the shown aircraft (not an empty left stick for an F-16).
        if (device == null && !QuickMode && SelectedReviewAircraft is { Id.Length: > 0 } shown)
        {
            SetupRoleOption? best = ReviewDevices.OrderByDescending(d => Plan.Placed.Count(r => r.Device == d.Id && r.Aircraft.Contains(shown.Id, StringComparer.OrdinalIgnoreCase))).FirstOrDefault();
            if (best != null)
                SelectedReviewDevice = best;
        }
        RefreshReviewRows();
        await ShowSheetAsync();
    }

    partial void OnSelectedReviewDeviceChanged(SetupRoleOption? value)
    {
        // (a new device starts fitted: the whole drawing with its labels)
        SheetZoom = 1;
        RaisePictureState();
        RefreshReviewRows();
        _ = ShowSheetAsync();
    }

    partial void OnSelectedReviewAircraftChanged(SetupRoleOption? value)
    {
        SheetZoom = 1;
        ReviewAircraftTree.PickedText = value?.Title ?? string.Empty;
        RefreshReviewRows();
        RefreshNotPlaced();
        _ = ShowSheetAsync();
    }

    partial void OnSelectedRowChanged(SetupReviewRow? value) => RefreshTargets(value?.Relation);

    partial void OnSelectedNotPlacedChanged(SetupNotPlacedRow? value)
    {
        if (value == null || Plan == null)
            return;
        SelectedRow = null;
        RefreshTargets(Plan.Relations.FirstOrDefault(r => r.Name == value.Item.Relation));
    }

    // Whom a relation is for, from the plan's aircraft of it: "for helicopters", "for aircraft without afterburner",
    // "for 14 aircraft", "only for F-16C Block 50/52".
    internal string ScopeOf(SetupPlanRelation relation)
    {
        List<string> planes = relation.Aircraft.Where(a => !SeatGroups.IsPseudoSeat(a)).ToList();
        if (planes.Count == 0)
            return string.Empty;
        List<SetupAircraftItem> known = planes.Select(p => allAircraft.FirstOrDefault(a => string.Equals(a.Key, p, StringComparison.OrdinalIgnoreCase))).OfType<SetupAircraftItem>().ToList();
        // (every aircraft of it JoyPro knows is a helicopter; a key the aircraft list does not name says nothing against it)
        if (known.Count > 0 && known.All(a => a.ClassTitle == "Helicopters")) // nonloc (the engine's class title)
            return T("for helicopters");
        if (System.Text.RegularExpressions.Regex.IsMatch(relation.Name, @"\(no afterburner\)", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            return Plural("for {0} aircraft without afterburner", "for {0} aircraft without afterburner", planes.Count, planes.Count);
        if (planes.Count == 1)
            return T("only for {0}", known.Count == 1 && known[0].Name.Length > 0 ? known[0].Name : planes[0]);
        return Plural("for {0} aircraft", "for {0} aircraft", planes.Count, planes.Count);
    }

    public void RefreshReviewRows()
    {
        ObservableCollection<SetupReviewRow> fresh = [];
        try
        {
            FillReviewRows(fresh);
        }
        finally
        {
            ReviewRows = fresh;
        }
        OnPropertyChanged(nameof(HasNotPlaced));
    }

    private void FillReviewRows(ObservableCollection<SetupReviewRow> target)
    {
        if (Plan == null || SelectedReviewDevice == null)
            return;
        string aircraft = SelectedReviewAircraft?.Id ?? AllAircraft;
        List<SetupPlanRelation> rows;
        if (QuickMode && reviewPickKeys.Count > 0)
        {
            // The quick path: the chosen aircraft (one, or all of them together), only relations with a node of their own
            // (fix 2.7.6: a shared DCS layer - Default, the ground units - is no aircraft and shows nowhere).
            HashSet<string> keys = aircraft.Length > 0 && reviewPickKeys.TryGetValue(aircraft, out HashSet<string>? picked)
                ? picked
                : reviewPickKeys.Values.SelectMany(k => k).ToHashSet(StringComparer.OrdinalIgnoreCase);
            rows = Plan.Relations.Where(r => r.Device == SelectedReviewDevice.Id && r.Input.Length > 0 && r.Aircraft.Any(keys.Contains)).ToList();
            // The flight controls and weapons first, then the rest; the most important first.
            rows = rows.OrderBy(r => r.Modifier, StringComparer.Ordinal).ThenBy(r => CategoryOrder(r.Category)).ThenByDescending(r => r.Importance).ThenBy(r => InputOrder(r.Input)).ThenBy(r => r.Input, StringComparer.Ordinal)
                .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }
        else
        {
            rows = Plan.Relations.Where(r => r.Device == SelectedReviewDevice.Id && r.Input.Length > 0 &&
                                             (aircraft.Length == 0 || r.Aircraft.Contains(aircraft, StringComparer.OrdinalIgnoreCase)))
                .OrderBy(r => r.Modifier, StringComparer.Ordinal).ThenBy(r => QuickMode ? CategoryOrder(r.Category) : 0).ThenBy(r => InputOrder(r.Input)).ThenBy(r => r.Input, StringComparer.Ordinal)
                .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList();
            // (fix 2.7.6, walkthrough: one aircraft showed the X axis twice - its own kept bind and the new relation of the
            // other aircraft that only shares the input) A relation that is not the aircraft's own gives way on an input
            // where the aircraft has one of its own.
            if (aircraft.Length > 0)
            {
                List<SetupPlanRelation> all = rows;
                rows = all.Where(r => r.Aircraft.Contains(aircraft, StringComparer.OrdinalIgnoreCase) ||
                                      !all.Any(o => o != r && o.Input == r.Input && o.Modifier == r.Modifier && o.Aircraft.Contains(aircraft, StringComparer.OrdinalIgnoreCase))).ToList();
            }
        }
        // An aircraft's only throttle lever is "Throttle" (the F-16's lever is the slot "ThrottleRight").
        List<SetupPlanRelation> levers = QuickMode ? Plan.Relations.Where(r => r.Device.Length > 0 && r.IsAxis && FunctionNames.IsThrottleLever(r.Function) && rows.Contains(r)).ToList() : [];
        // "All aircraft": several relations on one input (the collective of the helicopters, the throttle of the aircraft
        // without afterburner ...) each say whom they are for.
        HashSet<string> shared = aircraft.Length == 0 && !QuickMode
            ? rows.GroupBy(r => r.Input + "|" + r.Modifier, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.Ordinal)
            : [];
        // The numbers of the picture (2.7.6): the rows in the order of the numbered spots, a row without a spot last.
        Dictionary<string, int> spotOf = SpotsFor(SelectedReviewDevice.Id, aircraft);
        if (spotOf.Count > 0)
            rows = rows.Select((r, i) => (r, i)).OrderBy(x => spotOf.TryGetValue(x.r.Input, out int n) ? n : int.MaxValue).ThenBy(x => x.i).Select(x => x.r).ToList();
        foreach (SetupPlanRelation relation in rows)
        {
            // "All aircraft": the relation names only; one game or aircraft: the game's own command name and what it does.
            (string title, string description) = aircraft.Length > 0 && !QuickMode ? GameTitleOf(relation, aircraft) : (string.Empty, string.Empty);
            target.Add(new SetupReviewRow(relation, QuickMode, levers.Count == 1 && levers[0] == relation ? FunctionNames.Translate("Throttle") : string.Empty) // nonloc
            {
                GameTitle = title, GameDescription = description,
                Scope = shared.Contains(relation.Input + "|" + relation.Modifier) ? ScopeOf(relation) : string.Empty,
                Spot = spotOf.TryGetValue(relation.Input, out int spot) ? spot : 0
            });
        }
    }

    // The aircraft keys of a quick review choice ("pick:F-16C bl.50").
    private readonly Dictionary<string, HashSet<string>> reviewPickKeys = new(StringComparer.Ordinal);

    private const string PickPrefix = "pick:"; // nonloc

    private static int CategoryOrder(string category) => category switch
    {
        SetupImportance.Flight => 0,
        SetupImportance.Weapons => 1,
        _ => 2
    };

    // The name a person reads for an aircraft key (the full wizard's review): the engine's name, else the key.
    private string AircraftName(string key) =>
        allAircraft.FirstOrDefault(a => string.Equals(a.Key, key, StringComparison.OrdinalIgnoreCase)) is { } plane ? plane.Display : key;

    // An aircraft or one of its seats by the names of the tree ("Mi-24P: Operator"), else by the engine's name.
    private string SeatName(string key)
    {
        GameTreeNode? node = PriorityTree.AllNodes().FirstOrDefault(n => n.IsLeaf && string.Equals(n.Key, key, StringComparison.OrdinalIgnoreCase));
        if (node == null)
            return AircraftName(key);
        return node.Kind == GameTreeKind.Seat && node.Parent != null ? node.Parent.Title + ": " + node.Title : node.Title;
    }

    // The review's aircraft as a tree (game -> aircraft -> seats) with "All aircraft" on top; an aircraft with seats picks
    // its first seat (the pilot).
    public GameTreeModel ReviewAircraftTree { get; } = new() { PicksParents = true };

    public bool ShowsAircraftTree => ShowsAircraftChoice && !QuickMode;

    public bool ShowsAircraftCombo => ShowsAircraftChoice && QuickMode;

    private void BuildReviewAircraftTree()
    {
        List<GameTreeNode> roots = [new GameTreeNode(GameTreeKind.Game, AllAircraft, string.Empty, T("All aircraft (relation names)"))];
        List<GameTreeSource> sources = [];
        foreach (SetupRoleOption option in ReviewAircraft.Where(a => a.Id.Length > 0))
        {
            SetupAircraftItem? known = allAircraft.FirstOrDefault(a => string.Equals(a.Key, option.Id, StringComparison.OrdinalIgnoreCase));
            SetupQuality? quality = Plan?.Quality.FirstOrDefault(q => string.Equals(q.Aircraft, option.Id, StringComparison.OrdinalIgnoreCase));
            string game = known?.Game ?? quality?.Game ?? string.Empty;
            string module = known?.Module ?? (SeatGroups.IsCrewSeat(option.Id) || SeatGroups.IsPilotSeat(option.Id) ? SeatGroups.BaseKey(option.Id) : string.Empty);
            sources.Add(new GameTreeSource(option.Id, game, GameName(game), option.Id == game ? GameName(game) : known?.Name is { Length: > 0 } n ? n : option.Id, module,
                quality is { Tier: >= 0 } ? T("Priority {0}", quality.Tier + 1) : string.Empty));
        }
        List<GameTreeNode> games = GameTree.Build(sources).OrderBy(r => GameOrder(r.Game)).ToList();
        foreach (GameTreeNode game in games)
            game.IsExpanded = games.Count == 1 || game.Children.Count <= 12;
        roots.AddRange(games);
        ReviewAircraftTree.SetRoots(roots, false);
        ReviewAircraftTree.Picked = node =>
        {
            string key = node.IsLeaf ? node.Key : node.Leaves().FirstOrDefault()?.Key ?? string.Empty;
            SelectedReviewAircraft = ReviewAircraft.FirstOrDefault(a => a.Id == key) ?? SelectedReviewAircraft;
        };
    }

    private void RefreshTargets(SetupPlanRelation? relation)
    {
        MoveTargets.Clear();
        SwapCandidates.Clear();
        if (Plan == null || relation == null || relation.Kept)
            return;
        List<string> layers;
        foreach (SetupInput input in SetupPlanEdit.Targets(Plan, relation, out layers).OrderBy(i => i.Reserved.Length > 0).ThenBy(i => i.Device, StringComparer.Ordinal).ThenBy(i => InputOrder(i.Input)))
        {
            // (another program listens to it: at the end of the list, and it says so)
            string reserved = input.Reserved.Length == 0 ? string.Empty
                : " (" + T("reserved for {0}", new ReservedInput(input.Device, input.Input, input.Reserved).ProgramInText) + ")";
            foreach (string layer in layers)
            {
                if (SetupPlanEdit.Conflicts(Plan, relation, input.Device, input.Input, layer, null).Count > 0)
                    continue;
                if (input.Device == relation.Device && string.Equals(input.Input, relation.Input, StringComparison.OrdinalIgnoreCase) && layer == relation.Modifier)
                    continue;
                SetupDevice? device = Plan.Devices.FirstOrDefault(d => d.Device == input.Device);
                MoveTargets.Add(new SetupTargetItem(input.Device, input.Input, layer,
                    (device != null ? SetupRoles.Short(device) : ReadableNames.Device(input.Device)) + " " + ReadableNames.Where(input.Input, input.Control, input.Label) + (layer.Length > 0 ? " + " + layer : string.Empty) + reserved));
            }
        }
        foreach (SetupReviewRow row in ReviewRows.Where(r => r.Relation != relation && !r.IsKept && r.Relation.IsAxis == relation.IsAxis))
            SwapCandidates.Add(row);
    }

    [RelayCommand]
    private void MoveSelected()
    {
        SetupPlanRelation? relation = SelectedRow?.Relation ?? (SelectedNotPlaced != null ? Plan?.Relations.FirstOrDefault(r => r.Name == SelectedNotPlaced.Item.Relation) : null);
        if (Plan == null || relation == null || SelectedMoveTarget == null)
        {
            Status = T("Pick a function and the input to move it to.");
            return;
        }
        Edited(SetupPlanEdit.Move(Plan, relation, SelectedMoveTarget.Device, SelectedMoveTarget.Input, SelectedMoveTarget.Modifier), T("{0} moved to {1}.", relation.Name, SelectedMoveTarget.Text));
    }

    [RelayCommand]
    private void SwapSelected()
    {
        if (Plan == null || SelectedRow == null || SelectedSwapRow == null)
        {
            Status = T("Pick two functions to swap.");
            return;
        }
        Edited(SetupPlanEdit.Swap(Plan, SelectedRow.Relation, SelectedSwapRow.Relation), T("{0} and {1} swapped.", SelectedRow.Relation.Name, SelectedSwapRow.Relation.Name));
    }

    [RelayCommand]
    private async Task RemoveSelectedAsync()
    {
        if (Plan == null || SelectedRow == null)
            return;
        if (!await AskDeleteAsync(T("Leave {0} out of the plan?", SelectedRow.Relation.Name), T("The setup does not bind it; Apply keeps the plan."), "Remove from the plan"))
            return;
        Edited(SetupPlanEdit.Remove(Plan, SelectedRow.Relation), T("{0} is left out of the plan.", SelectedRow.Relation.Name));
    }

    [RelayCommand]
    private void RestoreSelected()
    {
        if (Plan == null || SelectedRow == null)
            return;
        Edited(SetupPlanEdit.Restore(Plan, SelectedRow.Relation), T("{0} is back in the plan.", SelectedRow.Relation.Name));
    }

    private void Edited(string error, string done)
    {
        if (error.Length > 0)
        {
            Status = EngineText.Tr(error);
            return;
        }
        Status = done;
        Applied = false;
        sheets.Clear();
        planVersion++;
        RefreshNotPlaced();
        RefreshReviewRows();
        if (QuickMode)
            UpdateQuickSummary();
        _ = ShowSheetAsync();
    }

    public Task RefreshSheetAsync() => ShowSheetAsync();

    public string SheetFile { get; private set; } = string.Empty;

    // The shown sheet full size in the picture viewer (print it, keep it next to the sim).
    [RelayCommand]
    private void OpenSheet()
    {
        if (SheetFile.Length > 0 && File.Exists(SheetFile))
            JoyPro.Gui.Services.ExternalProcess.Start(new System.Diagnostics.ProcessStartInfo(SheetFile) { UseShellExecute = true });
    }

    // The callout sheet of the shown device (engine setup render): JoyPro's drawing with a table per control group.
    private async Task ShowSheetAsync()
    {
        if (Plan == null || SelectedReviewDevice == null)
            return;
        string aircraft = SelectedReviewAircraft?.Id ?? AllAircraft;
        string device = SelectedReviewDevice.Id;
        int version = planVersion;
        // One engine call per plan version and aircraft draws every device; later requests wait for it.
        if (!sheets.TryGetValue(aircraft, out Task<List<SetupSheetItem>>? pending))
        {
            pending = RenderSheetsAsync(Plan, aircraft, version);
            sheets[aircraft] = pending;
        }
        List<SetupSheetItem> list = await pending;
        if (version != planVersion)
            return;
        SetupSheetItem? sheet = list.FirstOrDefault(s => s.Device == device);
        if (SelectedReviewDevice?.Id != device || (SelectedReviewAircraft?.Id ?? AllAircraft) != aircraft)
            return;
        SetReviewSheetOnPhoto(sheet != null && sheet.OnPhoto && File.Exists(sheet.File));
        if (sheet == null || !File.Exists(sheet.File))
        {
            SheetSpots = [];
            if (spotsKey.Length > 0)
            {
                spotsKey = string.Empty;
                RefreshReviewRows();
            }
            SheetImage = null;
            SheetNote = T("No drawing of this device: the table lists what goes where.");
            return;
        }
        // A sheet the engine just wrote can be held by another reader for a moment (a virus scanner, the folder sync):
        // read again a few times instead of showing an empty panel.
        bool numbered = !QuickMode && sheet.Spots.Count > 0 && File.Exists(sheet.SpotsPicture);
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                SheetImage = new Bitmap(numbered ? sheet.SpotsPicture : sheet.File);
                SheetFile = sheet.File;
                SheetNote = string.Empty;
                SheetSpots = numbered ? sheet.Spots : [];
                SheetAspect = numbered ? sheet.SpotsAspect : 0;
                string key = numbered ? device + "|" + aircraft : string.Empty;
                if (key != spotsKey)
                {
                    spotsKey = key;
                    // (the rows take the numbers; the selected row stays selected)
                    SetupPlanRelation? selected = SelectedRow?.Relation;
                    RefreshReviewRows();
                    if (selected != null)
                        SelectedRow = ReviewRows.FirstOrDefault(r => r.Relation == selected);
                }
                return;
            }
            catch (Exception) when (attempt < 4)
            {
                await Task.Delay(150 * (attempt + 1));
                if (version != planVersion || SelectedReviewDevice?.Id != device)
                    return;
            }
            catch (Exception)
            {
                SheetImage = null;
                SheetSpots = [];
                SheetFile = sheet.File;
                SheetNote = T("No picture this time: the list shows what goes where.");
                return;
            }
        }
    }

    private async Task<List<SetupSheetItem>> RenderSheetsAsync(SetupPlan plan, string aircraft, int version)
    {
        Directory.CreateDirectory(workFolder);
        string tag = version.ToString(CultureInfo.InvariantCulture) + "-" + (aircraft.Length == 0 ? "all" : Safe(aircraft));
        string file = Path.Combine(workFolder, "plan-review-" + tag + ".json");
        File.WriteAllText(file, SetupPlanJson.Write(plan, false), new UTF8Encoding(false));
        List<string> args = ["setup", "render", "--plan", file, "--out-dir", Path.Combine(workFolder, "sheets-" + tag), "--width", "1600", "--spots"];
        args.AddRange(JoyPro.Gui.Services.DeviceReferenceService.ExportDrawingArguments());
        HashSet<string> onPhoto = AddPhotoArguments(args, Path.Combine(workFolder, "photos"));
        if (aircraft.Length > 0)
            args.AddRange(["--aircraft", aircraft]);
        EngineCommandResult? result = await runEngine(args, false, false, T("Drawing the device sheets..."), true);
        List<SetupSheetItem> list = [];
        if (result != null && result.ExitCode == 0)
        {
            try
            {
                using JsonDocument doc = JsonDocument.Parse(MainWindowViewModel.ExtractJsonPayload(result.StandardOutput));
                foreach (JsonElement item in Array(doc.RootElement, "Sheets"))
                {
                    JsonElement numbered = item.TryGetProperty("Numbered", out JsonElement n) ? n : default;
                    list.Add(new SetupSheetItem(Text(item, "Device"), string.Empty, Text(item, "File"))
                    {
                        OnPhoto = onPhoto.Contains(Text(item, "Device")),
                        SpotsPicture = Text(numbered, "Picture"),
                        SpotsAspect = Number(numbered, "Aspect"),
                        Spots = [.. Array(numbered, "Spots").Select(spot => new SetupSpot(Int(spot, "Number"), Text(spot, "Title"), Number(spot, "X"), Number(spot, "Y"),
                            [.. Array(spot, "Inputs").Where(i => i.ValueKind == JsonValueKind.String).Select(i => i.GetString() ?? string.Empty)]))]
                    });
                }
            }
            catch (JsonException)
            {
            }
        }
        return list;
    }

    // ---- apply ----

    [RelayCommand]
    private async Task ApplyAsync()
    {
        if (Plan == null)
            return;
        List<string> problems = SetupPlanEdit.Validate(Plan);
        if (problems.Count > 0)
        {
            Status = EngineText.Tr(problems[0]);
            return;
        }
        Directory.CreateDirectory(workFolder);
        string file = Path.Combine(workFolder, "plan-apply.json");
        File.WriteAllText(file, SetupPlanJson.Write(Plan, true), new UTF8Encoding(false));
        EngineCommandResult? result = await Run(["setup", "apply", "--plan", file], true, "Setting up your controls");
        if (result == null || result.ExitCode != 0)
            return;
        Applied = true;
        // (2.7.7) the grip switches of a profile the wizard made
        await KeepGripSwapsAfterApplyAsync();
        OnPropertyChanged(nameof(ExportText));
        Status = !QuickMode && !StartedQuick
            ? T("Done: the relations and binds are in your profile (one step: Undo takes all of it back). Export writes them to your games.")
            : PadGamesOnly
                ? T("Saved in JoyPro. Now set up the pretend controller: press \"Set up the pretend controller\".")
                : Plural("Saved in JoyPro. {0} does not know it yet: press \"Write to my game\".", "Saved in JoyPro. {0} do not know it yet: press \"Write to my games\".",
                    Games.Count(g => g.TakesPart), ChosenGameNames);
        if (onApplied != null)
            await onApplied();
        if (!QuickMode && !StartedQuick && RelationCountSource?.Invoke() is > 0 and int relations)
            Status = Plural("Done: your profile has {0} relation now, with its binds (one step: Undo takes all of it back). Export writes them to your games.",
                "Done: your profile has {0} relations now, with their binds (one step: Undo takes all of it back). Export writes them to your games.", relations);
    }

    [RelayCommand]
    private void Export() => onExport?.Invoke();

    // ---- the quick path ("Just give me binds, quickly") ----

    // The first start's quick path and the Start page's quick button: JoyPro runs the steps by itself with its defaults
    // (the devices it found and their roles, every aircraft equal, no modifier) and stops at the review. The words stay
    // plain: what is set up, what JoyPro does not know, then "Use these binds" and "Write to my game".
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ApplyText), nameof(ApplyTip), nameof(ExportText), nameof(ExportTip), nameof(CanApply), nameof(ShowsChangeTools), nameof(ShowsChangeBox),
        nameof(ShowsSheetPanel), nameof(ReviewListColumn), nameof(ReviewListSpan), nameof(ReviewListRowSpan), nameof(OpenSheetText), nameof(StepHeading),
        nameof(ShowsGamesStep), nameof(ShowsDevicesStep), nameof(ShowsPrioritiesStep), nameof(ShowsPlanStep), nameof(ShowsNext), nameof(ShowsBack))]
    private bool quickMode;

    // The quick path's games only take an Xbox pad (ACE COMBAT ...): they get no export; "Set up the pretend controller" goes on to the
    // Virtual Joystick page instead of "Write to my game".
    public bool PadGamesOnly => ChosenGames.Count > 0 && ChosenGames.All(g => JoyPro.Gui.Services.Help.TourCatalog.PadGames.Contains(g));

    // The quick review keeps the tools to change the plan (move, swap, remove, the reasons, what did not fit) behind
    // "Change something"; the full wizard always shows them.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsChangeTools), nameof(ShowsChangeBox), nameof(ChangeSomethingText), nameof(ReviewListRowSpan))]
    private bool changeSomething;

    public bool ShowsChangeTools => !QuickMode || ChangeSomething;

    // "Change the selected function" once a function is picked (2.7.6: before, its empty box took the list's room at
    // 1280 pixels; the list of what goes where showed three rows).
    public bool ShowsChangeBox => ShowsChangeTools && (SelectedRow != null || SelectedNotPlaced != null);

    public string ChangeSomethingText => ChangeSomething ? T("Hide the change tools") : T("Change something");

    [RelayCommand]
    private void ToggleChangeSomething() => ChangeSomething = !ChangeSomething;

    // The small device sheet: only in the full wizard. The quick review shows the list full width and opens the picture
    // big on request (a sheet squeezed beside the list cannot be read).
    public bool ShowsSheetPanel => !QuickMode;

    public int ReviewListColumn => QuickMode ? 0 : 1;

    public int ReviewListSpan => QuickMode ? 2 : 1;

    // The quick review's list takes the whole height while the change tools are hidden.
    public int ReviewListRowSpan => ShowsChangeTools ? 1 : 3;

    public string OpenSheetText => QuickMode ? T("Show the picture big") : T("Open the sheet");

    [ObservableProperty]
    private string quickSummary = string.Empty;

    public ObservableCollection<string> QuickNotes { get; } = [];

    public bool HasQuickNotes => QuickNotes.Count > 0;

    public string ApplyText => QuickMode || StartedQuick ? T("Use these buttons") : T("Apply to my profile");

    public string ApplyTip => !QuickMode && !StartedQuick
        ? T("Writes the relations and binds into your profile in one step (Undo takes all of it back)")
        : PadGamesOnly
            ? T("Puts these buttons into JoyPro (Undo takes them back). Then \"Set up the pretend controller\" sends them to the game.")
            : T("Puts these buttons into JoyPro (Undo takes them back). Your game changes only when you press \"Write to my game\".");

    // (a wizard started by "Get me going" ends like it: "Write to my game", then the quick tour)
    public string ExportText => !QuickMode && !StartedQuick ? T("Open the Export page") : PadGamesOnly ? T("Set up the pretend controller")
        : Games.Count(g => g.TakesPart) > 1 ? T("Write to my games") : T("Write to my game");

    public string ExportTip => !QuickMode && !StartedQuick
        ? T("Opens the Export page, where you write the binds into your games")
        : PadGamesOnly
            ? T("Opens the Virtual Joystick page: the pretend controller that sends your stick to the game")
            : T("Writes these buttons into the game. JoyPro keeps a backup, so you can undo it.");

    public string ChosenGameNames => JoinNames(Games.Where(g => g.TakesPart).Select(g => g.Name).ToList());

    // "A", "A and B", "A, B and C" in the language shown.
    private static string JoinNames(IReadOnlyList<string> names) => JoinAnd(names);

    // The quick path stopped before its review (no game, no stick, no plan): it says why, and offers "Try again" and
    // "Set it up step by step" (the usual steps), never a dead end.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StepHeading))]
    private bool quickStuck;

    [RelayCommand]
    private Task QuickTryAgainAsync() => RunQuickAsync();

    [RelayCommand]
    private void QuickStepByStep()
    {
        QuickMode = false;
        QuickStuck = false;
        QuickPadWorks = false;
        QuickAsksAircraft = false;
        QuickLines.Clear();
        Status = string.Empty;
        CurrentStep = 0;
    }

    // ---- the quick path: only a gamepad and only pad games (ACE COMBAT): the controller already works ----

    // The only device is an Xbox controller and every chosen game reads it: nothing to set up. The window says so; the
    // pad remap (other buttons, stick curves through the pretend controller) stays an optional extra.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StepHeading))]
    private bool quickPadWorks;

    // "Make it feel better (optional)": the user wants the pad remap anyway.
    private bool padExtrasWanted;

    // "Close and play": the window closes; the main window ends a pad tour that waits for it.
    public Action? PlayAsIs { get; set; }

    [RelayCommand]
    private void QuickPlayAsIs()
    {
        PlayAsIs?.Invoke();
        RequestClose();
    }

    [RelayCommand]
    private Task QuickPadExtrasAsync()
    {
        padExtrasWanted = true;
        return RunQuickAsync();
    }

    // ---- the quick path: "Which aircraft do you fly?" (DCS: one answer per plane, by the names a person reads) ----

    public ObservableCollection<SetupAircraftPick> QuickAircraft { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StepHeading))]
    private bool quickAsksAircraft;


    // The keys of the chosen aircraft and their seats, for engine setup plan --only-aircraft.
    private List<string> ChosenAircraftKeys() => QuickAircraft.Where(a => a.IsChosen).SelectMany(a => a.Keys).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    // One answer per plane of the chosen games that has several (DCS): by the name a person reads, its seats and
    // same-named variants with it; the ones on this PC first, the most popular first. Ticked: the ones on this PC, else
    // the most popular one. An earlier answer stays.
    private void BuildAircraftPicks()
    {
        HashSet<string> before = QuickAircraft.Where(a => a.IsChosen).Select(a => a.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, int> ranksBefore = QuickAircraft.Where(a => a.Rank > 0).GroupBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Rank, StringComparer.OrdinalIgnoreCase);
        bool answeredBefore = QuickAircraft.Count > 0;
        QuickAircraft.Clear();
        // (the aircraft the engine names: a game's own aircraft list, today DCS)
        List<SetupAircraftItem> planes = allAircraft.Where(a => a.Game != a.Key && a.Name.Length > 0).ToList();
        foreach (IGrouping<string, SetupAircraftItem> group in planes.Where(a => !a.Seat).GroupBy(a => a.Display, StringComparer.OrdinalIgnoreCase))
        {
            HashSet<string> modules = group.Select(a => a.Module).Where(m => m.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
            List<string> keys = group.Select(a => a.Key).Concat(planes.Where(a => a.Seat && modules.Contains(a.Module)).Select(a => a.Key)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            int popular = group.Where(a => a.Popular >= 0).Select(a => a.Popular).DefaultIfEmpty(int.MaxValue).Min();
            QuickAircraft.Add(new SetupAircraftPick(group.Key, keys, group.Any(a => a.Installed), popular, group.First().Game));
        }
        List<SetupAircraftPick> ordered = QuickAircraft.OrderByDescending(a => a.Installed).ThenBy(a => a.Popular).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        QuickAircraft.Clear();
        bool anyInstalled = ordered.Any(a => a.Installed);
        // (2.7.6, walkthrough: the F/A-18C and the Mi-24P had the user's own binds but were not ticked) An aircraft with
        // binds of the user's own is one they fly: ticked too, unless they said to ignore it.
        HashSet<string> ownBinds = Games.Where(g => g.IsChosen).SelectMany(g => g.AircraftBinds)
            .Where(a => a.Binds > 0 && a.Choice.Id != SetupGameChoice.Ignore)
            .SelectMany(a => a.Folders.Append(a.Key)).Select(SeatGroups.BaseKey).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (SetupAircraftPick pick in ordered)
        {
            bool own = pick.Keys.Any(k => ownBinds.Contains(SeatGroups.BaseKey(k)));
            pick.IsChosen = answeredBefore ? before.Contains(pick.Name) : own || (anyInstalled ? pick.Installed : ownBinds.Count == 0 && ReferenceEquals(pick, ordered[0]));
            pick.Rank = ranksBefore.TryGetValue(pick.Name, out int rank) ? rank : 0;
            SetupAircraftPick picked = pick;
            pick.Changed = () =>
            {
                InvalidatePlan();
                TickQuickTreeNode(picked);
                // (unticked = not picked: its number goes too)
                if (!picked.IsChosen && picked.Rank > 0)
                    SetQuickRank(picked, 0);
                else
                    ApplyQuickRanks();
            };
            QuickAircraft.Add(pick);
        }
        BuildQuickAircraftTree();
        ApplyQuickRanks();
    }

    // A priority picked on an aircraft row of the quick question (2.7.6): a number ticks the aircraft too.
    public void SetQuickRank(SetupAircraftPick pick, int rank)
    {
        rank = Math.Clamp(rank, 0, GameTreeNode.RankChoices.Count - 1);
        GameTreeNode? node = quickTreePicks.FirstOrDefault(p => ReferenceEquals(p.Value, pick)).Key;
        if (node != null && node.Rank != rank)
        {
            node.Rank = rank;
            return;
        }
        pick.Rank = rank;
        if (rank > 0 && !pick.IsChosen)
            pick.IsChosen = true;
        else
            ApplyQuickRanks();
    }

    // The tiers the user's own priority list had before the quick ranks replaced it (back when all numbers are cleared).
    private List<List<SetupAircraftItem>>? tiersBeforeQuickRanks;

    // The quick path's priorities, into the same rows as the wizard's priorities step (--priorities, the coverage tree's
    // "Priority n"): the ranked aircraft by their number (the same number = one row), the ticked ones without a number in
    // one row after them. Nothing ranked: the rows stay as they were (all equal).
    private void ApplyQuickRanks()
    {
        if (!QuickMode && tiersBeforeQuickRanks == null)
            return;
        List<SetupAircraftPick> chosen = QuickAircraft.Where(a => a.IsChosen).ToList();
        if (!chosen.Any(a => a.Rank > 0))
        {
            if (tiersBeforeQuickRanks == null)
                return;
            Tiers.Clear();
            foreach (List<SetupAircraftItem> row in tiersBeforeQuickRanks)
            {
                SetupTierItem tier = NewTier();
                foreach (SetupAircraftItem plane in row)
                    tier.Aircraft.Add(plane);
            }
            tiersBeforeQuickRanks = null;
            AfterTierChange();
            return;
        }
        tiersBeforeQuickRanks ??= Tiers.Select(t => t.Aircraft.ToList()).ToList();
        Tiers.Clear();
        excludedLeaves.Clear();
        ComputeLeafTiers();
        foreach (IGrouping<int, SetupAircraftPick> group in chosen.GroupBy(a => a.Rank > 0 ? a.Rank : int.MaxValue).OrderBy(g => g.Key))
        {
            SetupTierItem tier = NewTier();
            foreach (SetupAircraftItem chip in group.SelectMany(QuickRankChips))
            {
                if (!Tiers.Any(t => t.Aircraft.Any(a => string.Equals(a.Key, chip.Key, StringComparison.OrdinalIgnoreCase))))
                    tier.Aircraft.Add(chip);
            }
        }
        RemoveEmptyTiers();
        AfterTierChange();
    }

    // The priority entries of one quick answer: the aircraft with all its seats as one entry, else its seats one by one.
    private IEnumerable<SetupAircraftItem> QuickRankChips(SetupAircraftPick pick)
    {
        HashSet<string> keys = pick.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        List<GameTreeNode> leaves = PriorityTree.AllNodes().Where(n => n.IsLeaf && keys.Contains(n.Key)).ToList();
        HashSet<GameTreeNode> done = [];
        foreach (GameTreeNode leaf in leaves)
        {
            GameTreeNode? parent = leaf.Parent;
            if (parent != null && !parent.IsGame && parent.Leaves().All(l => keys.Contains(l.Key)))
            {
                if (done.Add(parent))
                    yield return ChipFor(parent);
            }
            else
                yield return ChipFor(leaf);
        }
        // (no tree entry: the aircraft list has not been read)
        if (leaves.Count == 0)
        {
            foreach (SetupAircraftItem plane in allAircraft.Where(a => keys.Contains(a.Key) && !a.Seat))
                yield return plane;
        }
    }

    // The question as the same tree as the wizard's "What do you fly?" (games -> aircraft, a plane's seats and variants
    // with it), not a flat grid of 60 boxes (walkthrough 2026-11-29): the game open, the ones on this PC and the popular
    // ones first, ticks kept in step with the answers.
    public GameTreeModel QuickAircraftTree { get; } = new() { SearchWatermark = T("Search, e.g. F-16, helicopter, Hornet") };

    private readonly Dictionary<GameTreeNode, SetupAircraftPick> quickTreePicks = [];

    private void BuildQuickAircraftTree()
    {
        quickTreePicks.Clear();
        List<GameTreeNode> roots = [];
        foreach (IGrouping<string, SetupAircraftPick> game in QuickAircraft.GroupBy(p => p.Game, StringComparer.OrdinalIgnoreCase).OrderBy(g => GameOrder(g.Key)))
        {
            GameTreeNode root = new(GameTreeKind.Game, game.Key, game.Key, GameName(game.Key), Plural("{0} aircraft", "{0} aircraft", game.Count(), game.Count()));
            foreach (SetupAircraftPick pick in game)
            {
                GameTreeNode node = new(GameTreeKind.Aircraft, pick.Keys.FirstOrDefault() ?? pick.Name, game.Key, pick.Name, pick.Hint) { ShowsRank = true, Rank = pick.Rank };
                node.SetCheckedSilently(pick.IsChosen);
                SetupAircraftPick ranked = pick;
                node.RankChanged = (_, rank) => SetQuickRank(ranked, rank);
                quickTreePicks[node] = pick;
                root.Add(node);
            }
            root.IsExpanded = true;
            roots.Add(root);
        }
        QuickAircraftTree.ShowsSearch = QuickAircraft.Count > 8;
        QuickAircraftTree.TickChanged = QuickTreeTicked;
        QuickAircraftTree.SetRoots(roots, true);
        GameTree.RefreshAll(roots);
    }

    // A tick in the tree: an aircraft, or a whole game (all its aircraft).
    private void QuickTreeTicked(GameTreeNode node, bool value)
    {
        foreach (GameTreeNode leaf in node.Leaves().ToList())
        {
            if (quickTreePicks.TryGetValue(leaf, out SetupAircraftPick? pick) && pick.IsChosen != value)
                pick.IsChosen = value;
            leaf.SetCheckedSilently(value);
            GameTree.RefreshParents(leaf);
        }
        if (node.HasChildren)
            GameTree.RefreshAll(QuickAircraftTree.Roots);
    }

    // An answer changed outside the tree (tests, an earlier answer): its row follows.
    private void TickQuickTreeNode(SetupAircraftPick pick)
    {
        GameTreeNode? node = quickTreePicks.FirstOrDefault(p => ReferenceEquals(p.Value, pick)).Key;
        if (node == null || node.IsChecked == pick.IsChosen)
            return;
        node.SetCheckedSilently(pick.IsChosen);
        GameTree.RefreshParents(node);
    }

    // ---- the quick review's lines: what the head-tracking answer changed, which real button the shift is ----

    public ObservableCollection<string> QuickLines { get; } = [];

    public bool HasQuickLines => QuickLines.Count > 0;

    // What must not be missed on the quick review (independent review 7 B11): the flares or the weapon release behind a
    // shift button, no button left for the flares. Shown in the warning colour right under the summary.
    public ObservableCollection<string> QuickWarnings { get; } = [];

    public bool HasQuickWarnings => QuickWarnings.Count > 0;


    // The head-tracking question on the quick review (not on its question and error screens).

    // The question with Easy words ("du" in German) or the full one.
    public string HeadTrackingQuestion => Easy ? T("Do you look around by moving your head (VR or a head tracker)?") : T("Do you use head tracking or VR?");

    public string HeadTrackingYesText => Easy ? T("Yes") : T("Yes – I use head tracking, face tracking, Tobii or VR, or I plan to (no view buttons on the HOTAS)");

    public string HeadTrackingNoText => Easy ? T("No, I use a button") : T("No – put looking around on a hat of my stick or throttle");

    // The quick summary again from the plan (after the head-tracking answer and every change): one count everywhere.
    internal void UpdateQuickSummary()
    {
        if (Plan == null)
            return;
        List<SetupDevice> used = Plan.Devices.Where(d => SetupRoles.Binds(d.Role)).ToList();
        int placed = Plan.Placed.Count(r => !r.Kept);
        string devices = JoinNames(used.Select(QuickDeviceName).ToList());
        // Short sentences, the blue button named by its colour: the list is what to look at (the picture opens big). Once
        // it is applied (the Done screen) only what was done: "Look at the list" there came after the fact (walkthrough
        // 2026-11-29).
        QuickSummary = Applied
            ? (Easy
                ? T("JoyPro put {1} game controls on your {0}.", devices, placed)
                : T("JoyPro put {2} game controls for {1} on your {0}.", devices, ChosenGameNames, placed))
            : Easy
                ? T("JoyPro put {1} game controls on your {0}. Look at the list. Then click the blue button.", devices, placed)
                : T("JoyPro put {2} game controls for {1} on your {0}. Look at the list. Then press the blue button.", devices, ChosenGameNames, placed);
        QuickLines.Clear();
        foreach (SetupPlanModifier modifier in Plan.Modifiers.Where(m => Plan.Placed.Any(r => r.Modifier == m.Name)))
            QuickLines.Add(T("Shift button: {0}. Hold it, and other buttons do a second job. The list calls it \"{1}\".", ButtonPlace(modifier.Device, modifier.Input, modifier.Control), modifier.Name));
        AddPlanNotes();
        OnPropertyChanged(nameof(HasQuickLines));
        OnPropertyChanged(nameof(HasQuickWarnings));
    }

    // The plan's notes a beginner needs, in plain words (the full wizard shows them all on its Plan step): no button for
    // the flares, no button to re-centre the view, nothing left for looking around; and every survival function (flares,
    // chaff, weapon release, gun) that sits behind a shift button.
    private void AddPlanNotes()
    {
        QuickWarnings.Clear();
        if (Plan == null)
            return;
        foreach (string note in Plan.Notes.Concat(Plan.Warnings).Distinct(StringComparer.Ordinal))
        {
            if (note.StartsWith("Countermeasures:", StringComparison.Ordinal)) // nonloc
                QuickWarnings.Add(T("Important: no button was left for the flares. Click Change something and give them a button: flares keep you alive."));
            else if (note.StartsWith("Head tracking: no input", StringComparison.Ordinal) && !QuickLines.Contains(T("Head tracking: the look-around buttons are gone. Re-centre the view with your head tracker's own key."))) // nonloc
                QuickLines.Add(T("Head tracking: no button was left to re-centre the view. Use the re-centre key of your head tracker."));
            else if (note.StartsWith("Looking around: no free hat", StringComparison.Ordinal)) // nonloc
                QuickLines.Add(T("Looking around: no hat was left for it. Use the mouse, the game's view keys or head tracking."));
            else if (note.StartsWith("Looking around in ", StringComparison.Ordinal)) // nonloc
                QuickLines.Add(WithGameNames(EngineText.Tr(note)));
        }
        foreach (SetupPlanRelation relation in Plan.Placed.Where(r => !r.Kept && r.Modifier.Length > 0 && (IsSurvival(r.Function) || r.Reason.StartsWith("survival-critical", StringComparison.Ordinal))) // nonloc
                     .OrderByDescending(r => r.Importance))
        {
            string text = T("Important: {0} is behind the shift button. Press {1}.", FunctionNames.Plain(relation.Name, relation.Function), PlaceOf(relation));
            if (!QuickWarnings.Contains(text))
                QuickWarnings.Add(text);
        }
    }

    // Flares, chaff, the weapon release and the gun: what keeps a pilot alive in a fight.
    private static bool IsSurvival(string function)
    {
        string id = (function ?? string.Empty).ToLowerInvariant();
        return id.StartsWith("cms_fwd", StringComparison.Ordinal) || id.StartsWith("cms_aft", StringComparison.Ordinal) || id.Contains("flare") || id.Contains("chaff") ||
               id.Contains("countermeasure") || id is "launchweapon" or "trigger2ndstage"; // nonloc
    }

    // "Button 23 on your stick while you hold Button 21 (Pinky switch) on your stick".
    private string PlaceOf(SetupPlanRelation relation)
    {
        string where = ButtonPlace(relation.Device, relation.Input, relation.Control, relation.Label);
        SetupPlanModifier? shift = Plan?.Modifiers.FirstOrDefault(m => m.Name == relation.Modifier);
        return shift == null || relation.Modifier.Length == 0 ? where : T("{0} while you hold {1}", where, ButtonPlace(shift.Device, shift.Input, shift.Control));
    }

    // A button by its printed name or position, and the device it is on.
    private string ButtonPlace(string device, string input, string control, string label = "")
    {
        if (label.Length == 0 && Plan?.Inputs.FirstOrDefault(i => i.Device == device && string.Equals(i.Input, input, StringComparison.OrdinalIgnoreCase)) is { } known)
            label = known.Label;
        string where = ReadableNames.Where(input, control, label);
        SetupDevice? owner = Plan?.Devices.FirstOrDefault(d => d.Device == device);
        if (owner == null || Plan!.Devices.Count(d => SetupRoles.Binds(d.Role)) < 2)
            return where;
        return owner.Role is SetupRoles.Throttle or SetupRoles.Collective ? T("{0} on your throttle", where)
            : owner.Role is SetupRoles.MainStick or SetupRoles.HeliStick or SetupRoles.LeftStick ? T("{0} on your stick", where)
            : T("{0} on {1}", where, QuickDeviceName(owner));
    }

    // A device as the quick path names it: an Xbox controller is an Xbox controller, a long catalog name loses its
    // bracket ("WinCtrl URSA MINOR Combat Throttle (Metal / EX)" -> "WinCtrl URSA MINOR Combat Throttle").
    internal static string QuickDeviceName(SetupDevice device)
    {
        if (IsGamepad(device) && (device.ModelId.Contains("xbox", StringComparison.OrdinalIgnoreCase) || device.Model.Contains("Xbox", StringComparison.OrdinalIgnoreCase)))
            return T("Xbox controller");
        string name = SetupRoles.Short(device);
        if (name.Length > 32)
        {
            string shorter = System.Text.RegularExpressions.Regex.Replace(name, @"\s*\([^()]*\)\s*$", string.Empty).Trim();
            if (shorter.Length > 0)
                name = shorter;
        }
        return name;
    }

    internal static bool IsGamepad(SetupDevice device) => string.Equals(device.Kind, "gamepad", StringComparison.OrdinalIgnoreCase); // nonloc

    public async Task RunQuickAsync()
    {
        QuickMode = true;
        StartedQuick = false;
        quickPrefilled = false;
        QuickStuck = false;
        QuickPadWorks = false;
        QuickAsksAircraft = false;
        QuickNotes.Clear();
        QuickLines.Clear();
        QuickWarnings.Clear();
        OnPropertyChanged(nameof(HasQuickNotes));
        OnPropertyChanged(nameof(HasQuickLines));
        OnPropertyChanged(nameof(HasQuickWarnings));
        OnPropertyChanged(nameof(HeadTrackingQuestion));
        OnPropertyChanged(nameof(HeadTrackingYesText));
        OnPropertyChanged(nameof(HeadTrackingNoText));
        // No profile yet, or games with binds of the user's own: one card with those questions first.
        if (await QuickStartQuestionsAsync())
            return;
        if (ChosenGames.Count == 0)
        {
            QuickSummary = T("JoyPro found no game it can set up. Start your game once (so it makes its control files), then try again.");
            QuickStuck = true;
            return;
        }
        CurrentStep = 1;
        await DetectDevicesAsync();
        List<SetupDeviceItem> used = Devices.Where(d => SetupRoles.Binds(d.Device.Role)).ToList();
        if (used.Count == 0)
        {
            // One plain sentence, one blue button (Try again); no device list, no question, no step number.
            QuickSummary = T("JoyPro can't see a stick yet. Plug it in (USB), wait 5 seconds, then click Try again.");
            QuickStuck = true;
            Status = string.Empty;
            return;
        }
        // Only an Xbox controller and only games that read it: it already works, nothing to set up.
        if (!padExtrasWanted && PadGamesOnly && used.All(d => IsGamepad(d.Device)))
        {
            QuickSummary = Easy
                ? T("Good news! Your controller already works in {0}. Just start the game and play.", ChosenGameNames)
                : T("Good news: your controller already works in {0}. Just start the game and play. JoyPro is for flight sticks and throttles; your controller needs nothing from it.", ChosenGameNames);
            QuickPadWorks = true;
            Status = string.Empty;
            return;
        }
        // (2.7.6) From here "Get me going" is the full wizard, filled in with its usual defaults: the devices page, the
        // choices and aircraft page, the plan page (Cover more, toggle or several buttons, pictures), the review and the
        // last screen. Next, Next, ... makes the usual plan; every choice is the full wizard's own (same saved settings).
        QuickMode = false;
        StartedQuick = true;
        Status = string.Empty;
        CurrentStep = 1;
    }

    private bool quickPrefilled;

    // (2.7.6) "Get me going": the priorities page comes filled in like the old quick aircraft question: the aircraft with
    // the user's own binds and the ones on this PC (else the most popular one), each its own row in that order; a game
    // without an aircraft list (Elite Dangerous ...) ticked as a whole, its own row after them. Once; the full wizard
    // and every later visit keep the rows as they are.
    private void PrefillQuickPriorities()
    {
        if (!StartedQuick || quickPrefilled || Tiers.Count > 0 || allAircraft.Count == 0)
            return;
        quickPrefilled = true;
        BuildAircraftPicks();
        ComputeLeafTiers();
        HashSet<string> ignored = IgnoredAircraftKeys();
        foreach (SetupAircraftPick pick in QuickAircraft.Where(a => a.IsChosen && !a.Keys.Any(ignored.Contains)))
        {
            List<SetupAircraftItem> chips = QuickRankChips(pick).Where(c => !Tiers.Any(t => t.Aircraft.Any(a => a.Key == c.Key))).ToList();
            if (chips.Count == 0)
                continue;
            SetupTierItem tier = NewTier();
            foreach (SetupAircraftItem chip in chips)
                tier.Aircraft.Add(chip);
        }
        foreach (string game in ChosenGames.Where(g => allAircraft.Any(a => a.Game == g) && allAircraft.Where(a => a.Game == g).All(a => a.Key == a.Game)))
            AddPriority(game);
        AfterTierChange();
        OpenTickedPaths();
    }

    // The wizard was started by "Get me going" / "Lay it out for me" (its pad-only games end with the pretend controller).
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ExportText), nameof(ExportTip), nameof(ApplyText), nameof(ApplyTip))]
    private bool startedQuick;

    // ---- helpers ----

    private async Task<EngineCommandResult?> Run(IReadOnlyList<string> args, bool mutates, string label)
    {
        IsWorking = true;
        Status = label;
        try
        {
            EngineCommandResult? result = await runEngine(args, true, mutates, label, false);
            if (result == null)
                Status = T("The engine could not be started.");
            else if (result.ExitCode != 0)
                Status = FirstLine(result.StandardError) is { Length: > 0 } error ? error : "The engine reported an error; see Engine Output.";
            return result;
        }
        finally
        {
            IsWorking = false;
        }
    }

    private static string FirstLine(string text) =>
        (text ?? string.Empty).Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? string.Empty;

    private static SetupDevice ReadDevice(JsonElement item)
    {
        SetupDevice device = new()
        {
            Device = Text(item, "Device"),
            Model = Text(item, "Model"),
            ModelId = Text(item, "ModelId"),
            Kind = Text(item, "Kind"),
            Hand = Text(item, "Hand"),
            Connected = Bool(item, "Connected"),
            Generic = Bool(item, "Generic"),
            ForceFeedback = Bool(item, "ForceFeedback"),
            NeedsGrip = Bool(item, "NeedsGrip"),
            VidPid = Text(item, "VidPid"),
            Buttons = Int(item, "Buttons"),
            Hats = Int(item, "Hats"),
            Axes = Int(item, "Axes"),
            ProfileUses = Int(item, "ProfileUses"),
            Role = Text(item, "Role"),
            ProposedRole = Text(item, "ProposedRole"),
            Reason = Text(item, "Reason"),
            Grip = Text(item, "Grip")
        };
        foreach (JsonElement grip in Array(item, "Grips"))
            device.Grips.Add(new SetupGripChoice { Id = Text(grip, "Id"), Name = Text(grip, "Name"), Image = Text(grip, "Image") });
        return device;
    }

    private static IEnumerable<JsonElement> Array(JsonElement item, string name) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out JsonElement list) && list.ValueKind == JsonValueKind.Array ? list.EnumerateArray().ToList() : [];

    private static string Text(JsonElement item, string name) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;

    private static bool Bool(JsonElement item, string name) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.True;

    private static double Number(JsonElement item, string name) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number ? value.GetDouble() : 0;

    private static int Int(JsonElement item, string name) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number ? (int)value.GetDouble() : 0;

    private static int InputOrder(string input)
    {
        if (input.StartsWith("JOY_BTN", StringComparison.Ordinal) && int.TryParse(input.AsSpan(7), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n))
            return 100 + n;
        return input.StartsWith("JOY_BTN_POV", StringComparison.Ordinal) ? 1000 : 0;
    }

    private static string Safe(string name)
    {
        StringBuilder sb = new();
        foreach (char c in name)
            sb.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_');
        return sb.ToString();
    }
}
