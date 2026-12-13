using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JoyPro.DeviceReference;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;

namespace JoyPro.Gui.ViewModels;

// The layout window (docs/setup-wizard.md#layout-window): a window of its own, for a second monitor too. Pick a game and
// an aircraft (or let it follow the running game) and see every device with the function on each control - JoyPro's
// drawings with their tables and lines (the Layout page's callout sheets, drawn by CalloutSheetCanvas). Pressing a
// button, moving an axis or a hat lights that control's row up and names its function in big letters at the top.
// - Source: the profile's binds on the connected devices, or a setup plan before it is applied (engine setup preview
//   --live-data: per device its drawing, its sheet and the row texts).
// - Live input: its own DirectInput monitor, only while the window is open and not minimized and "Light up" is on;
//   after 1.5 s without input it reads the devices every 250 ms only (MonitorAsync's idle delay).
// - Everything chosen (game, aircraft, device, options) and the window's place are kept in LayoutWindowSettings.
public sealed partial class LayoutWindowViewModel : ObservableObject
{
    // How often the devices are read after 1.5 s without input (the first press then shows within this time).
    public static readonly TimeSpan LiveIdleDelay = TimeSpan.FromMilliseconds(250);

    public const string AllDevices = "";

    private readonly SetupWizardViewModel.EngineRunner run;
    private readonly Func<string, string> gameName;
    private readonly Action settingsChanged;
    private readonly IJoystickCaptureService? capture;
    private readonly Action<Action> post;
    private readonly string workFolder;
    private readonly Dictionary<string, List<string>> aircraftByGame = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DevicePictureItem> pictureChoices = new(StringComparer.OrdinalIgnoreCase);
    private string? planFile;
    private bool light;
    private int renderVersion;
    private bool loading;
    private CancellationTokenSource? liveCts;
    private bool windowShown;

    public LayoutWindowViewModel(SetupWizardViewModel.EngineRunner run, string? planFile, Func<string, string> gameName, LayoutWindowSettings settings,
        Action settingsChanged, bool light, IJoystickCaptureService? capture = null, Action<Action>? post = null, string? workFolder = null)
    {
        this.run = run;
        this.planFile = planFile;
        this.gameName = gameName;
        Settings = settings;
        this.settingsChanged = settingsChanged;
        this.light = light;
        this.capture = capture;
        this.post = post ?? (a => Avalonia.Threading.Dispatcher.UIThread.Post(a));
        this.workFolder = workFolder ?? Path.Combine(Path.GetTempPath(), "JoyPro2", "layout-window", Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        lightUp = settings.LightUp;
        followGame = settings.FollowGame;
    }

    public LayoutWindowSettings Settings { get; }

    // The downloader of the picture bars; replaceable for tests.
    public Func<string, IProgress<double>?, Task<DeviceImageCache.DownloadResult>> DownloadPicture { get; set; } = DeviceImageCache.DownloadToCacheAsync;

    public bool FromPlan => planFile != null;

    public string SourceText => FromPlan
        ? T("Your setup plan, before it is applied: nothing in your profile has changed yet.")
        : T("Your profile: the binds on your connected devices.");

    public ObservableCollection<LayoutPreviewChoice> Games { get; } = [];

    public ObservableCollection<string> Aircraft { get; } = [];

    // Every device of the setup (with its sheet), and the ones shown (all, or the one picked).
    public ObservableCollection<LayoutWindowDevice> Devices { get; } = [];

    public ObservableCollection<LayoutWindowDevice> ShownDevices { get; } = [];

    public ObservableCollection<LayoutPreviewChoice> DeviceChoices { get; } = [];

    [ObservableProperty]
    private LayoutPreviewChoice? selectedGame;

    [ObservableProperty]
    private string? selectedAircraft;

    [ObservableProperty]
    private LayoutPreviewChoice? selectedDevice;

    [ObservableProperty]
    private bool lightUp;

    [ObservableProperty]
    private bool followGame;

    [ObservableProperty]
    private string status = string.Empty;

    [ObservableProperty]
    private bool isWorking;

    // The function of the control pressed last, in big letters ("Weapon release"), and where it is.
    [ObservableProperty]
    private string lastFunction = string.Empty;

    [ObservableProperty]
    private string lastControl = string.Empty;

    // What the running game reported last (follow the game), for the status line.
    [ObservableProperty]
    private string followText = string.Empty;

    public bool HasLastFunction => LastFunction.Length > 0;

    public bool HasDevices => Devices.Count > 0;

    public bool IsEmpty => !IsWorking && Games.Count == 0;

    public bool ShowsAircraft => Aircraft.Count > 1 || (Aircraft.Count == 1 && !string.Equals(Aircraft[0], SelectedGame?.Id, StringComparison.OrdinalIgnoreCase));

    // The live monitor runs (tests).
    internal bool IsLive => liveCts != null;

    partial void OnLastFunctionChanged(string value) => OnPropertyChanged(nameof(HasLastFunction));

    partial void OnIsWorkingChanged(bool value) => OnPropertyChanged(nameof(IsEmpty));

    partial void OnLightUpChanged(bool value)
    {
        Settings.LightUp = value;
        settingsChanged();
        UpdateLive();
        if (!value)
            ClearLive();
    }

    partial void OnFollowGameChanged(bool value)
    {
        Settings.FollowGame = value;
        settingsChanged();
        FollowGameChanged?.Invoke(this, value);
    }

    // The host starts or stops listening to the running game.
    public event EventHandler<bool>? FollowGameChanged;

    // A new source (the wizard's plan, or the profile after Apply): read again.
    public void UseSource(string? plan, bool lightSheets)
    {
        planFile = plan;
        light = lightSheets;
        OnPropertyChanged(nameof(FromPlan));
        OnPropertyChanged(nameof(SourceText));
    }

    [RelayCommand]
    public async Task LoadAsync()
    {
        IsWorking = true;
        loading = true;
        try
        {
            EngineCommandResult? result = await run(SourceArgs(), !FromPlan, false, T("Reading where your functions are..."), true);
            aircraftByGame.Clear();
            aircraftNames.Clear();
            firstAircraft.Clear();
            Games.Clear();
            if (result != null && result.ExitCode == 0)
            {
                using JsonDocument doc = JsonDocument.Parse(MainWindowViewModel.ExtractJsonPayload(result.StandardOutput));
                if (doc.RootElement.TryGetProperty("Games", out JsonElement games) && games.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement game in games.EnumerateArray())
                    {
                        string id = Text(game, "Game");
                        List<string> planes = game.TryGetProperty("Aircraft", out JsonElement a) && a.ValueKind == JsonValueKind.Array
                            ? a.EnumerateArray().Select(x => x.GetString() ?? string.Empty).Where(x => x.Length > 0).ToList()
                            : [];
                        if (id.Length == 0 || planes.Count == 0)
                            continue;
                        aircraftByGame[id] = planes;
                        // (2.7.6) the names a person reads ("A-10A", never "a-10a") and the aircraft to open on
                        List<string> names = game.TryGetProperty("Names", out JsonElement n) && n.ValueKind == JsonValueKind.Array
                            ? n.EnumerateArray().Select(x => x.GetString() ?? string.Empty).ToList()
                            : [];
                        for (int i = 0; i < planes.Count && i < names.Count; i++)
                            if (names[i].Length > 0)
                                aircraftNames[planes[i]] = names[i];
                        if (Text(game, "First") is { Length: > 0 } first)
                            firstAircraft[id] = first;
                        Games.Add(new LayoutPreviewChoice(id, gameName(id)));
                    }
                }
            }
            Status = Games.Count == 0
                ? (FromPlan ? T("The plan has no function on a device yet.") : T("No binds on your connected devices yet: set up your devices first."))
                : string.Empty;
            SelectedGame = Games.FirstOrDefault(g => string.Equals(g.Id, Settings.Game, StringComparison.OrdinalIgnoreCase)) ?? Games.FirstOrDefault();
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            Status = T("The layout could not be read: {0}", UiErrors.Text(ex));
        }
        finally
        {
            loading = false;
            IsWorking = false;
        }
        FillAircraft();
    }

    private List<string> SourceArgs()
    {
        List<string> args = ["setup", "preview"];
        if (planFile != null)
            args.AddRange(["--plan", planFile]);
        else
        {
            args.Add("--from-profile");
            // (2.7.7) the grip picked for each base: the aircraft with a grip of their own (kept in the profile) show
            // theirs, the others this one
            foreach (KeyValuePair<string, string> choice in DeviceReferenceService.AllChoices())
            {
                if (choice.Key.Contains('|') || choice.Key.Contains('=') || choice.Value.Length == 0 ||
                    choice.Value.StartsWith(DeviceReferenceService.ClassChoicePrefix, StringComparison.OrdinalIgnoreCase))
                    continue;
                args.AddRange(["--grip", choice.Key + "=" + choice.Value]);
            }
        }
        return args;
    }

    partial void OnSelectedGameChanged(LayoutPreviewChoice? value)
    {
        if (!loading)
            FillAircraft();
    }

    private void FillAircraft()
    {
        Aircraft.Clear();
        if (SelectedGame == null || !aircraftByGame.TryGetValue(SelectedGame.Id, out List<string>? planes))
        {
            OnPropertyChanged(nameof(ShowsAircraft));
            SelectedAircraft = null;
            SetDevices([]);
            return;
        }
        foreach (string plane in planes)
            Aircraft.Add(plane);
        BuildAircraftTree();
        OnPropertyChanged(nameof(ShowsAircraft));
        // The aircraft looked at last, else the user's first priority / the one with most functions (the engine's First).
        string? wanted = planes.FirstOrDefault(p => string.Equals(p, Settings.Aircraft, StringComparison.OrdinalIgnoreCase))
                         ?? (firstAircraft.TryGetValue(SelectedGame.Id, out string? first) ? planes.FirstOrDefault(p => string.Equals(p, first, StringComparison.OrdinalIgnoreCase)) : null)
                         ?? planes.FirstOrDefault();
        if (SelectedAircraft == wanted)
            _ = RenderAsync();
        else
            SelectedAircraft = wanted;
    }

    // The aircraft of the game as a tree (docs/setup-wizard.md#seats): each aircraft once, its seats below it; an
    // aircraft with seats picks its first seat (the pilot). The AI menu is no aircraft to pick.
    public JoyPro.Gui.Models.GameTreeModel AircraftTree { get; } = new() { PicksParents = true };

    private readonly Dictionary<string, string> aircraftNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> firstAircraft = new(StringComparer.OrdinalIgnoreCase);

    private void BuildAircraftTree()
    {
        List<JoyPro.Gui.Models.GameTreeNode> roots = [];
        string gameId = SelectedGame?.Id is { Length: > 0 } g ? g : "DCS";
        foreach (JoyPro.Gui.Models.SeatGroups.Group group in JoyPro.Gui.Models.SeatGroups.GroupAll(Aircraft.Select(a =>
                     new JoyPro.Gui.Models.SeatGroups.Entry(a, gameId, aircraftNames.TryGetValue(a, out string? name) ? name : string.Empty))))
        {
            List<JoyPro.Gui.Models.SeatGroups.Member> shown = group.Visible.ToList();
            if (shown.Count == 0)
                shown = group.Members;
            if (shown.Count == 1)
            {
                // (the name a person reads, never the id: "F-16C", not "F-16C_50"; a game's own entry is the game)
                string title = string.Equals(shown[0].Key, group.Game, StringComparison.OrdinalIgnoreCase)
                    ? JoyPro.Gui.Models.DisplayText.Game(group.Game)
                    : group.Name.Length > 0 && !group.Name.Contains('_') ? group.Name : JoyPro.Setup.AircraftGrouping.DisplayName(group.Game, shown[0].Key);
                roots.Add(new JoyPro.Gui.Models.GameTreeNode(JoyPro.Gui.Models.GameTreeKind.Aircraft, shown[0].Key, group.Game, title));
                continue;
            }
            JoyPro.Gui.Models.GameTreeNode node = new(JoyPro.Gui.Models.GameTreeKind.Aircraft, group.Key, group.Game, group.Name);
            foreach (JoyPro.Gui.Models.SeatGroups.Member member in shown)
                node.Add(new JoyPro.Gui.Models.GameTreeNode(JoyPro.Gui.Models.GameTreeKind.Seat, member.Key, group.Game, JoyPro.Gui.Models.GameTree.SeatName(member.Title)));
            roots.Add(node);
        }
        AircraftTree.ShowsSearch = Aircraft.Count > 8;
        AircraftTree.SetRoots(roots, false);
        AircraftTree.Picked = node => SelectedAircraft = node.IsLeaf ? node.Key : node.Leaves().FirstOrDefault()?.Key ?? SelectedAircraft;
        AircraftTree.PickedText = AircraftText(SelectedAircraft);
    }

    // "Mi-24P: Operator" for a seat, else the aircraft's name.
    private string AircraftText(string? key)
    {
        if (string.IsNullOrEmpty(key))
            return string.Empty;
        JoyPro.Gui.Models.GameTreeNode? node = AircraftTree.AllNodes().FirstOrDefault(n => n.IsLeaf && string.Equals(n.Key, key, StringComparison.OrdinalIgnoreCase));
        return node is { Kind: JoyPro.Gui.Models.GameTreeKind.Seat, Parent: not null } ? node.Parent.Title + ": " + node.Title : node?.Title ?? key;
    }

    partial void OnSelectedAircraftChanged(string? value)
    {
        AircraftTree.PickedText = AircraftText(value);
        if (value == null || SelectedGame == null)
            return;
        Settings.Game = SelectedGame.Id;
        Settings.Aircraft = value;
        settingsChanged();
        _ = RenderAsync();
    }

    partial void OnSelectedDeviceChanged(LayoutPreviewChoice? value)
    {
        if (value == null)
            return;
        if (!string.Equals(Settings.Device, value.Id, StringComparison.OrdinalIgnoreCase))
        {
            Settings.Device = value.Id;
            settingsChanged();
        }
        FillShown();
    }

    // The sheets of every device for the chosen aircraft; an older request's answer is dropped.
    private async Task RenderAsync()
    {
        string? aircraft = SelectedAircraft;
        LayoutPreviewChoice? game = SelectedGame;
        if (aircraft == null || game == null)
            return;
        int version = ++renderVersion;
        IsWorking = true;
        Status = T("Drawing {0}...", AircraftText(aircraft));
        try
        {
            string folder = Path.Combine(workFolder, "sheets-" + version.ToString(CultureInfo.InvariantCulture));
            List<string> args = SourceArgs();
            args.AddRange(["--game", game.Id, "--aircraft", aircraft, "--out-dir", folder, "--live-data"]);
            if (light)
                args.Add("--light");
            args.AddRange(DeviceReferenceService.ExportDrawingArguments());
            EngineCommandResult? result = await run(args, !FromPlan, false, T("Drawing {0}...", AircraftText(aircraft)), true);
            if (version != renderVersion)
                return;
            List<LayoutWindowDevice> list = [];
            if (result != null && result.ExitCode == 0)
            {
                using JsonDocument doc = JsonDocument.Parse(MainWindowViewModel.ExtractJsonPayload(result.StandardOutput));
                if (doc.RootElement.TryGetProperty("Devices", out JsonElement devices) && devices.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement item in devices.EnumerateArray())
                    {
                        LayoutWindowDevice? device = LayoutWindowDevice.Read(item);
                        if (device != null)
                        {
                            if (device.Model.Length > 0)
                            {
                                // (kept over renders: a new aircraft does not decode the pictures again)
                                string key = device.Device + "|" + device.Model;
                                if (!pictureChoices.TryGetValue(key, out DevicePictureItem? choice))
                                    pictureChoices[key] = choice = Services.DevicePictures.Create(device.Device, device.Name, device.Model, download: () => DownloadPicture);
                                device.SetPictureChoice(choice);
                            }
                            list.Add(device);
                        }
                    }
                }
            }
            // The hands first: main stick, throttle, collective, left stick, then pedals and panels.
            string[] order = [JoyPro.Setup.SetupRoles.MainStick, JoyPro.Setup.SetupRoles.HeliStick, JoyPro.Setup.SetupRoles.Throttle, JoyPro.Setup.SetupRoles.Collective,
                JoyPro.Setup.SetupRoles.LeftStick, JoyPro.Setup.SetupRoles.Pedals, JoyPro.Setup.SetupRoles.Panel];
            list = list.OrderBy(d => Array.IndexOf(order, d.Role) is int i && i >= 0 ? i : order.Length).ToList();
            SetDevices(list);
            Status = list.Count == 0 ? T("No drawing for these devices: they are not in JoyPro's device catalog.") : string.Empty;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or IOException or ArgumentException)
        {
            Status = T("The layout could not be drawn: {0}", UiErrors.Text(ex));
        }
        finally
        {
            if (version == renderVersion)
                IsWorking = false;
        }
    }

    private void SetDevices(List<LayoutWindowDevice> list)
    {
        Devices.Clear();
        foreach (LayoutWindowDevice device in list)
            Devices.Add(device);
        DeviceChoices.Clear();
        DeviceChoices.Add(new LayoutPreviewChoice(AllDevices, T("Every device")));
        foreach (LayoutWindowDevice device in list)
            DeviceChoices.Add(new LayoutPreviewChoice(device.Key, device.Name));
        OnPropertyChanged(nameof(HasDevices));
        LayoutPreviewChoice choice = DeviceChoices.FirstOrDefault(c => string.Equals(c.Id, Settings.Device, StringComparison.OrdinalIgnoreCase)) ?? DeviceChoices[0];
        if (ReferenceEquals(SelectedDevice, choice) || SelectedDevice == choice)
            FillShown();
        else
            SelectedDevice = choice;
        LastFunction = string.Empty;
        LastControl = string.Empty;
    }

    private void FillShown()
    {
        ShownDevices.Clear();
        string wanted = SelectedDevice?.Id ?? AllDevices;
        foreach (LayoutWindowDevice device in Devices.Where(d => wanted.Length == 0 || string.Equals(d.Key, wanted, StringComparison.OrdinalIgnoreCase)))
            ShownDevices.Add(device);
    }

    // ---- live input ----

    // The window is on screen (not minimized): the monitor runs while "Light up" is on.
    public void SetWindowShown(bool shown)
    {
        windowShown = shown;
        UpdateLive();
    }

    private void UpdateLive()
    {
        bool wanted = windowShown && LightUp && capture != null;
        if (!wanted)
        {
            StopLive();
            return;
        }
        if (liveCts != null)
            return;
        liveCts = new CancellationTokenSource();
        CancellationToken token = liveCts.Token;
        // Only the devices the window shows are opened (taken now: the monitor runs on another thread).
        List<string> shown = Devices.Select(d => d.Device).ToList();
        _ = Task.Run(async () =>
        {
            try
            {
                await capture!.MonitorAsync(
                    e => { if (!token.IsCancellationRequested) post(() => OnInput(e)); },
                    s => { if (!token.IsCancellationRequested) post(() => OnAxes(s)); },
                    LiveIdleDelay, name => FindDevice(shown, name) != null, token);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                JoyPro.Logging.JoyProLog.Warn("LayoutWindow", "Live input stopped: " + ex.Message);
            }
        });
    }

    public void StopLive()
    {
        if (liveCts == null)
            return;
        liveCts.Cancel();
        liveCts.Dispose();
        liveCts = null;
        ClearLive();
    }

    private void ClearLive()
    {
        foreach (LayoutWindowDevice device in Devices)
            device.Live.Clear();
    }

    // The sheets of a device (its grip's and, 2.7.10, its base's).
    private List<LayoutWindowDevice> DevicesOf(string device)
    {
        string? name = FindDevice(Devices.Select(d => d.Device), device);
        return name == null ? [] : Devices.Where(d => d.Device == name).ToList();
    }

    // The same instance (GUID); a name without an instance id (an added catalog device) by its name.
    internal static string? FindDevice(IEnumerable<string> shown, string device)
    {
        List<string> list = shown.ToList();
        return list.FirstOrDefault(d => OverlayResolver.SameDevice(d, device)) ??
               list.FirstOrDefault(d => (!d.Contains('{') || !device.Contains('{')) &&
                                        string.Equals(DeviceMarkerText.DeviceName(d), DeviceMarkerText.DeviceName(device), StringComparison.OrdinalIgnoreCase));
    }

    // A button or hat direction went down or up: its row lights up; a press names its function at the top.
    internal void OnInput(JoystickInputEvent input)
    {
        if (!LightUp)
            return;
        // (2.7.10) a grip and its base are one USB device with a sheet each: the sheet that lists the input lights up
        List<LayoutWindowDevice> sheets = DevicesOf(input.Device);
        bool changed = false;
        foreach (LayoutWindowDevice device in sheets)
            changed |= device.Live.SetButton(input.Input, input.Down);
        if (sheets.Count == 0 || !changed || !input.Down || input.FirstReport)
            return;
        Name(sheets.FirstOrDefault(d => d.Lists(input.Input)) ?? sheets[0], input.Input);
    }

    internal void OnAxes(JoystickAxisSnapshot snapshot)
    {
        if (!LightUp)
            return;
        List<(LayoutWindowDevice Device, string Input)> moves = [];
        foreach (LayoutWindowDevice device in DevicesOf(snapshot.Device))
        {
            IReadOnlyList<string> toggled = device.Live.SetAxes(snapshot.Axes, snapshot.FirstReport);
            string? moved = toggled.FirstOrDefault(a => device.Live.IsActive(a));
            if (moved != null)
                moves.Add((device, moved));
        }
        if (moves.Count > 0 && !snapshot.FirstReport)
        {
            (LayoutWindowDevice device, string input) = moves.FirstOrDefault(m => m.Device.Lists(m.Input)) is { Device: not null } listed ? listed : moves[0];
            Name(device, input);
        }
    }

    private void Name(LayoutWindowDevice device, string input)
    {
        string text = device.TextOf(input, 0);
        string shifted = device.TextOf(input, 1);
        LastFunction = text.Length > 0 ? text : shifted.Length > 0 ? shifted : T("Nothing on it for this aircraft");
        LastControl = device.Name + " - " + DeviceMarkerText.ShortLabel(input) + (text.Length == 0 && shifted.Length > 0 ? " (" + T("with a modifier") + ")" : string.Empty);
    }

    // ---- follow the game ----

    // The running game said which aircraft it flies (DCS's hook) or which game runs: switch to it when "Follow the game"
    // is on and the window knows it; otherwise the manual choice stays.
    public void OnRunningGame(string game, string aircraft)
    {
        if (!FollowGame || string.IsNullOrWhiteSpace(game))
            return;
        LayoutPreviewChoice? choice = Games.FirstOrDefault(g => string.Equals(g.Id, game, StringComparison.OrdinalIgnoreCase));
        FollowText = aircraft.Length > 0 ? T("{0} reports {1}.", gameName(game), AircraftText(aircraft)) : T("{0} is running.", gameName(game));
        if (choice == null)
            return;
        if (!ReferenceEquals(SelectedGame, choice))
            SelectedGame = choice;
        string? plane = Aircraft.FirstOrDefault(a => string.Equals(a, aircraft, StringComparison.OrdinalIgnoreCase));
        if (plane != null && plane != SelectedAircraft)
            SelectedAircraft = plane;
    }

    private static string Text(JsonElement item, string key) => item.TryGetProperty(key, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? string.Empty : string.Empty;
}

public sealed record LayoutPreviewChoice(string Id, string Name)
{
    public override string ToString() => Name;
}

// One device of the layout window: its drawing, its callout sheet with the functions of the aircraft, and what it does
// right now (the canvas lights the row of a held input up). Its picture bar (DevicePictureBar) offers the original
// picture or an own one instead of the drawing (the model's choice, the same in every place of JoyPro).
public sealed class LayoutWindowDevice : ObservableObject
{
    private readonly Dictionary<string, string[]> texts;

    public LayoutWindowDevice(string device, string name, string role, CalloutSheet sheet, Bitmap? picture, Dictionary<string, string[]> texts)
    {
        Device = device;
        Name = name;
        Role = role;
        Picture = picture;
        this.texts = new Dictionary<string, string[]>(texts, StringComparer.OrdinalIgnoreCase);
        Callouts = new CalloutSheetViewModel { TextOfColumn = TextOf };
        Callouts.ShowFixed(sheet);
    }

    // The catalog model id (engine setup preview --live-data "Model").
    public string Model { get; init; } = string.Empty;

    // The picture bar; null without a model.
    public DevicePictureItem? PictureChoice { get; private set; }

    public bool HasPictureChoice => PictureChoice != null;

    // The original or the own picture instead of the drawing (the model's choice).
    public bool ShowsPhoto => PictureChoice?.HasShownPicture == true;

    public bool ShowsSheet => !ShowsPhoto;

    // Width / height of the shown photo (the window gives it the height that fits its width, like the sheet).
    public double PhotoAspect => PictureChoice?.ShownPicture is { Size.Height: > 0 } photo ? photo.Size.Width / photo.Size.Height : 0.75;

    public void SetPictureChoice(DevicePictureItem? item)
    {
        if (PictureChoice != null)
            PictureChoice.PropertyChanged -= OnPictureChoiceChanged;
        PictureChoice = item;
        if (item != null)
            item.PropertyChanged += OnPictureChoiceChanged;
        OnPropertyChanged(nameof(PictureChoice));
        OnPropertyChanged(nameof(HasPictureChoice));
        OnPropertyChanged(nameof(ShowsPhoto));
        OnPropertyChanged(nameof(ShowsSheet));
        OnPropertyChanged(nameof(PhotoAspect));
    }

    private void OnPictureChoiceChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DevicePictureItem.ShownPicture) or nameof(DevicePictureItem.HasShownPicture) or nameof(DevicePictureItem.Mode))
        {
            OnPropertyChanged(nameof(ShowsPhoto));
            OnPropertyChanged(nameof(ShowsSheet));
            OnPropertyChanged(nameof(PhotoAspect));
        }
    }

    public string Device { get; }

    // The name without the instance id: the device choice that survives a restart.
    // (2.7.10) "base": the sheet of the base's own switches and knobs (a grip and its base are one USB device).
    public string Part { get; init; } = string.Empty;

    public string Key => DeviceMarkerText.DeviceName(Device) + (Part.Length > 0 ? " (" + Part + ")" : string.Empty);

    // The sheet has a row for this input.
    public bool Lists(string input) => Callouts.Sheet?.Tables.Any(t => t.Rows.Any(r => string.Equals(r.Input, input, StringComparison.OrdinalIgnoreCase))) == true;

    public string Name { get; }

    public string Role { get; }

    public string Title => Role.Length > 0 ? Name + " - " + EngineText.Tr(JoyPro.Setup.SetupRoles.Title(Role)) : Name;

    public Bitmap? Picture { get; }

    public CalloutSheetViewModel Callouts { get; }

    public LiveInputState Live { get; } = new();

    // Width / height of the sheet: the window gives it the height that fits its width.
    public double Aspect => Callouts.Sheet is { } s && s.Height > 0 ? s.Width / s.Height : 1.6;

    public string TextOf(string input, int column)
    {
        return texts.TryGetValue(input, out string[]? row) && column >= 0 && column < row.Length ? row[column] : string.Empty;
    }

    internal static LayoutWindowDevice? Read(JsonElement item)
    {
        string sheetFile = item.TryGetProperty("Sheet", out JsonElement s) ? s.GetString() ?? string.Empty : string.Empty;
        if (!File.Exists(sheetFile))
            return null;
        CalloutSheet? sheet = CalloutSheet.Parse(File.ReadAllText(sheetFile));
        if (sheet == null)
            return null;
        string pictureFile = item.TryGetProperty("Picture", out JsonElement p) ? p.GetString() ?? string.Empty : string.Empty;
        Bitmap? picture = File.Exists(pictureFile) ? new Bitmap(pictureFile) : null;
        Dictionary<string, string[]> texts = new(StringComparer.OrdinalIgnoreCase);
        if (item.TryGetProperty("Texts", out JsonElement t) && t.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty row in t.EnumerateObject())
                texts[row.Name] = row.Value.ValueKind == JsonValueKind.Array ? row.Value.EnumerateArray().Select(x => x.GetString() ?? string.Empty).ToArray() : [];
        }
        string Get(string key) => item.TryGetProperty(key, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? string.Empty : string.Empty;
        return new LayoutWindowDevice(Get("Device"), Get("Name"), Get("Role"), sheet, picture, texts) { Model = Get("Model"), Part = Get("Part") };
    }
}
