using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JoyPro.Ffb.Core.Graph;
using JoyPro.Ffb.Core.Host;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using JoyPro.TelemetrySessions;

namespace JoyPro.Gui.ViewModels;

// The effect list of the Force Feedback page (grouped, for the game or one aircraft, each with "Try"), the settings
// that protect stick and hand (vibration cap, soft start, safety stop, pause button, weakest push, swapped motors) and
// the buttons for the running forces (pause, go on, start again after a safety stop).
public sealed partial class MainWindowViewModel
{
    private static readonly TimeSpan FfbPauseCaptureTime = TimeSpan.FromSeconds(10);

    // ---- Settings of the device and the forces ----

    [ObservableProperty]
    private double ffbTelemetryMaxVibration = 100;

    [ObservableProperty]
    private double ffbTelemetrySoftStart = TelemetryFfbConfig.DefaultSoftStart;

    [ObservableProperty]
    private bool ffbTelemetrySafetyStop = true;

    [ObservableProperty]
    private bool ffbTelemetrySwapAxes;

    [ObservableProperty]
    private double ffbTelemetryMinForce;

    [ObservableProperty]
    private string ffbPauseButtonText = string.Empty;

    [ObservableProperty]
    private bool ffbPauseButtonSet;

    [ObservableProperty]
    private bool ffbPauseCapturing;

    public string FfbTelemetryMaxVibrationText => FfbTelemetryMaxVibration.ToString("0", CultureInfo.InvariantCulture) + " %";

    public string FfbTelemetrySoftStartText => T("{0} s", FfbTelemetrySoftStart.ToString("0.0", CultureInfo.CurrentCulture));

    public string FfbTelemetryMinForceText => FfbTelemetryMinForce.ToString("0", CultureInfo.InvariantCulture) + " %";

    // Swapped motors and the weakest push belong to one device: they need a picked one.
    public bool HasFfbTelemetryDevice => TelemetryFfbConfig.NormaliseDeviceKey(SelectedFfbTelemetryDevice?.InstanceGuid).Length > 0;

    private void ApplyFfbExtraSettings(TelemetryFfbConfig config)
    {
        FfbTelemetryMaxVibration = Math.Round(config.MaxVibration * 100);
        FfbTelemetrySoftStart = Math.Round(config.SoftStartSeconds, 1);
        FfbTelemetrySafetyStop = config.SafetyStop;
        ShowFfbPauseButton(config);
        ApplyFfbDeviceExtras(config.Device);
        FfbPedalStrength = Math.Round(config.PedalStrength * 100);
        RebuildFfbPedalOptions();
    }

    private void ApplyFfbDeviceExtras(string device)
    {
        DeviceFfbSettings settings = ffbTelemetryConfig.DeviceFor(device);
        FfbTelemetrySwapAxes = settings.SwapAxes;
        FfbTelemetryMinForce = Math.Round(settings.MinForce * 100);
        OnPropertyChanged(nameof(HasFfbTelemetryDevice));
    }

    partial void OnFfbTelemetryMaxVibrationChanged(double value)
    {
        OnPropertyChanged(nameof(FfbTelemetryMaxVibrationText));
        if (!ffbTelemetryLoading)
            QueueFfbTelemetrySet(FfbTelemetryScope.Global, "max-vibration", FfbTelemetrySettingItem.Format(Math.Round(value) / 100.0));
    }

    partial void OnFfbTelemetrySoftStartChanged(double value)
    {
        OnPropertyChanged(nameof(FfbTelemetrySoftStartText));
        if (!ffbTelemetryLoading)
            QueueFfbTelemetrySet(FfbTelemetryScope.Global, "soft-start", FfbTelemetrySettingItem.Format(Math.Round(value, 1)));
    }

    partial void OnFfbTelemetrySafetyStopChanged(bool value)
    {
        if (!ffbTelemetryLoading)
            QueueFfbTelemetrySet(FfbTelemetryScope.Global, "safety-stop", FfbTelemetrySettingItem.Format(value));
    }

    partial void OnFfbTelemetrySwapAxesChanged(bool value) =>
        QueueFfbDeviceSet("swap-axes", FfbTelemetrySettingItem.Format(value), d => d.SwapAxes = value);

    partial void OnFfbTelemetryMinForceChanged(double value)
    {
        OnPropertyChanged(nameof(FfbTelemetryMinForceText));
        QueueFfbDeviceSet("min-force", FfbTelemetrySettingItem.Format(Math.Round(value) / 100.0), d => d.MinForce = Math.Round(value) / 100.0);
    }

    // A setting of the picked device. Its first entry starts with the directions the device uses now (the engine does
    // the same), so nothing turns round.
    private void QueueFfbDeviceSet(string key, string value, Action<DeviceFfbSettings> change)
    {
        if (ffbTelemetryLoading)
            return;
        string device = TelemetryFfbConfig.NormaliseDeviceKey(SelectedFfbTelemetryDevice?.InstanceGuid);
        if (device.Length == 0)
            return;
        if (!ffbTelemetryConfig.Devices.TryGetValue(device, out DeviceFfbSettings? settings))
            ffbTelemetryConfig.Devices[device] = settings = new DeviceFfbSettings { InvertX = FfbTelemetryInvertX, InvertY = FfbTelemetryInvertY };
        change(settings);
        QueueFfbTelemetrySet(FfbTelemetryScope.ForDevice(device), key, value);
    }

    // ---- Rudder pedals (a second force feedback device) ----

    public ObservableCollection<FfbTelemetryDeviceOption> FfbPedalOptions { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFfbPedals))]
    private FfbTelemetryDeviceOption? selectedFfbPedals;

    [ObservableProperty]
    private double ffbPedalStrength = 100;

    [ObservableProperty]
    private bool ffbPedalInvert;

    [ObservableProperty]
    private string ffbPedalNote = string.Empty;

    public string FfbPedalStrengthText => FfbPedalStrength.ToString("0", CultureInfo.InvariantCulture) + " %";

    public bool HasFfbPedals => SelectedFfbPedals is { InstanceGuid.Length: > 0 };

    private bool IsFfbPedalDevice(string guid) =>
        ffbTelemetryConfig.PedalDevice.Length > 0 && string.Equals(ffbTelemetryConfig.PedalDevice, guid, StringComparison.OrdinalIgnoreCase);

    // "No pedals", every force feedback device found, and the saved pedals when they are not plugged in.
    private void RebuildFfbPedalOptions()
    {
        bool loading = ffbTelemetryLoading;
        ffbTelemetryLoading = true;
        try
        {
            string current = ffbTelemetryConfig.PedalDevice;
            FfbPedalOptions.Clear();
            FfbPedalOptions.Add(new FfbTelemetryDeviceOption(string.Empty, T("no force feedback pedals"), string.Empty, false));
            foreach (FfbTelemetryDeviceOption device in FfbTelemetryDevices)
                FfbPedalOptions.Add(device);
            FfbTelemetryDeviceOption? selected = FfbPedalOptions.FirstOrDefault(d => string.Equals(d.InstanceGuid, current, StringComparison.OrdinalIgnoreCase));
            if (selected == null)
            {
                selected = new FfbTelemetryDeviceOption(current, ffbTelemetryConfig.PedalDeviceName.Length > 0 ? ffbTelemetryConfig.PedalDeviceName : current, T("saved; Refresh to check it is connected"), true);
                FfbPedalOptions.Add(selected);
            }
            SelectedFfbPedals = selected;
            FfbPedalInvert = current.Length > 0 && ffbTelemetryConfig.DeviceFor(current).InvertX;
            UpdateFfbPedalNote();
        }
        finally
        {
            ffbTelemetryLoading = loading;
        }
    }

    private void UpdateFfbPedalNote() => FfbPedalNote = !HasFfbPedals ? string.Empty
        : string.Equals(SelectedFfbPedals!.InstanceGuid, SelectedFfbTelemetryDevice?.InstanceGuid, StringComparison.OrdinalIgnoreCase)
            ? T("This is the stick picked above: the stick uses it, the pedals stay without forces.")
            : string.Empty;

    partial void OnSelectedFfbPedalsChanged(FfbTelemetryDeviceOption? value)
    {
        if (ffbTelemetryLoading || value == null)
            return;
        ffbTelemetryConfig.PedalDevice = value.InstanceGuid;
        ffbTelemetryConfig.PedalDeviceName = value.InstanceGuid.Length == 0 ? string.Empty : value.Name;
        ffbTelemetryLoading = true;
        FfbPedalInvert = value.InstanceGuid.Length > 0 && ffbTelemetryConfig.DeviceFor(value.InstanceGuid).InvertX;
        ffbTelemetryLoading = false;
        UpdateFfbPedalNote();
        QueueFfbTelemetrySet(FfbTelemetryScope.Global, "pedal-device", ffbTelemetryConfig.PedalDevice);
        QueueFfbTelemetrySet(FfbTelemetryScope.Global, "pedal-device-name", ffbTelemetryConfig.PedalDeviceName);
    }

    partial void OnFfbPedalStrengthChanged(double value)
    {
        OnPropertyChanged(nameof(FfbPedalStrengthText));
        if (!ffbTelemetryLoading)
            QueueFfbTelemetrySet(FfbTelemetryScope.Global, "pedal-strength", FfbTelemetrySettingItem.Format(Math.Round(value) / 100.0));
    }

    partial void OnFfbPedalInvertChanged(bool value)
    {
        string device = TelemetryFfbConfig.NormaliseDeviceKey(SelectedFfbPedals?.InstanceGuid);
        if (ffbTelemetryLoading || device.Length == 0)
            return;
        if (!ffbTelemetryConfig.Devices.TryGetValue(device, out DeviceFfbSettings? settings))
            ffbTelemetryConfig.Devices[device] = settings = new DeviceFfbSettings();
        settings.InvertX = value;
        QueueFfbTelemetrySet(FfbTelemetryScope.ForDevice(device), "invert-x", FfbTelemetrySettingItem.Format(value));
    }

    // ---- Pause button ----

    private void ShowFfbPauseButton(TelemetryFfbConfig config)
    {
        FfbPauseButtonSet = config.PauseButton.Length > 0;
        FfbPauseButtonText = FfbPauseButtonSet ? (config.PauseDevice + "  " + config.PauseButton).Trim() : T("no button");
    }

    [RelayCommand]
    private async Task CaptureFfbPauseButtonAsync()
    {
        if (FfbPauseCapturing)
            return;
        FfbPauseCapturing = true;
        try
        {
            (string Device, string Input)? pressed = await CaptureFfbInputAsync(FfbPauseCaptureTime, true, CancellationToken.None);
            if (pressed is not { } button)
            {
                FfbTelemetryMessage = T("No button was pressed; the pause button stays as it was.");
                return;
            }
            SetFfbPauseButton(button.Device, button.Input);
        }
        finally
        {
            FfbPauseCapturing = false;
        }
    }

    [RelayCommand]
    private void ClearFfbPauseButton() => SetFfbPauseButton(string.Empty, string.Empty);

    internal void SetFfbPauseButton(string device, string input)
    {
        ffbTelemetryConfig.PauseDevice = device;
        ffbTelemetryConfig.PauseButton = input;
        ShowFfbPauseButton(ffbTelemetryConfig);
        QueueFfbTelemetrySet(FfbTelemetryScope.Global, "pause-device", device);
        QueueFfbTelemetrySet(FfbTelemetryScope.Global, "pause-button", input);
    }

    // ---- The running forces ----

    public bool FfbForcesPaused => ffbHost != null && ffbHostLastState == "paused";

    public bool FfbForcesSafetyStopped => ffbHost != null && ffbHostLastState == "safetystop";

    public bool FfbForcesCanPause => ffbHost != null && ffbHostLastState is not ("paused" or "safetystop" or "faulted" or "");

    [RelayCommand]
    private void PauseFfbForces() => SendFfbHostCommand(HostProtocol.PauseOn);

    [RelayCommand]
    private void ResumeFfbForces() => SendFfbHostCommand(HostProtocol.PauseOff);

    [RelayCommand]
    private void RearmFfbForces() => SendFfbHostCommand(HostProtocol.Rearm);

    // ---- The effect list ----

    private IReadOnlyList<FfbFeelOption>? ffbFeelOptions;

    // Built on first use, when the language is known.
    public IReadOnlyList<FfbFeelOption> FfbFeelOptions => ffbFeelOptions ??=
    [
        new(string.Empty, T("Feel: by aircraft type")),
        new("cable", T("Feel: cables and rods")),
        new("hydraulic", T("Feel: hydraulic")),
        new("flybywire", T("Feel: fly-by-wire")),
        new("helicopter", T("Feel: helicopter"))
    ];

    public ObservableCollection<FfbEffectTarget> FfbEffectTargets { get; } = [];

    [ObservableProperty]
    private FfbEffectTarget? selectedFfbEffectTarget;

    public ObservableCollection<FfbEffectGroupItem> FfbEffectGroups { get; } = [];

    // Headings the user closed (ui-settings.json).
    private readonly HashSet<string> ffbClosedEffectGroups = new(StringComparer.Ordinal);

    private GameFfbSettings FfbGameSettings(string game)
    {
        if (!ffbTelemetryConfig.Games.TryGetValue(game, out GameFfbSettings? settings))
            ffbTelemetryConfig.Games[game] = settings = new GameFfbSettings();
        return settings;
    }

    // What the engine's file says now for an effect: the aircraft's own entry, the game's, else the default.
    private (EffectSetting Setting, bool Own) FfbEffectSetting(string game, string? plane, string name)
    {
        GameFfbSettings settings = ffbTelemetryConfig.Game(game);
        if (plane != null && settings.Aircraft.TryGetValue(plane, out AircraftFfbSettings? aircraft) && aircraft.Effects.TryGetValue(name, out EffectSetting? own))
            return (own, true);
        return settings.Effects.TryGetValue(name, out EffectSetting? stored)
            ? (stored, plane == null)
            : (new EffectSetting { Enabled = FfbEffectNames.IsOnByDefault(name, game) }, false);
    }

    private FfbTelemetryEffectItem CreateFfbEffectItem(string game, string? plane, string name, string title)
    {
        FfbEffectInfo? info = FfbEffectNames.Find(name);
        FfbTelemetryEffectItem item = new(game, name, T(info?.Title ?? title), info == null ? string.Empty : T(info.Description), plane) { Changed = OnFfbTelemetryItemChanged };
        LoadFfbEffectItem(item, game);
        return item;
    }

    private void LoadFfbEffectItem(FfbTelemetryEffectItem item, string game)
    {
        (EffectSetting setting, bool own) = FfbEffectSetting(game, item.Plane, item.Name);
        item.Loading = true;
        item.Enabled = setting.Enabled;
        item.Strength = Math.Round(setting.Strength * 100);
        item.IsOwn = own;
        item.Loading = false;
    }

    // The page's copy of the settings follows every change, so an aircraft's list starts from the game's current one.
    private void RememberFfbItemChange(FfbTelemetryScope scope, string key, string value)
    {
        if (scope.Game == null)
            return;
        GameFfbSettings game = FfbGameSettings(scope.Game);
        AircraftFfbSettings? plane = null;
        if (scope.Plane != null && !game.Aircraft.TryGetValue(scope.Plane, out plane))
            game.Aircraft[scope.Plane] = plane = new AircraftFfbSettings();
        if (scope.Effect == null)
        {
            if (plane != null && key == "feel")
                plane.Feel = value == "auto" ? string.Empty : value;
            return;
        }
        Dictionary<string, EffectSetting> effects = plane?.Effects ?? game.Effects;
        if (!effects.TryGetValue(scope.Effect, out EffectSetting? setting))
        {
            EffectSetting now = FfbEffectSetting(scope.Game, scope.Plane, scope.Effect).Setting;
            effects[scope.Effect] = setting = new EffectSetting { Enabled = now.Enabled, Strength = now.Strength };
        }
        if (key == "enabled")
            setting.Enabled = value == "true";
        else if (key == "strength" && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double strength))
            setting.Strength = strength;
        if (FfbEffectGroups.SelectMany(g => g.Effects).FirstOrDefault(e => e.Name == scope.Effect && e.Plane == scope.Plane) is { } shown)
            shown.IsOwn = true;
    }

    // "every aircraft of DCS World" and one line per aircraft with settings of its own; keeps the choice if it still exists.
    private void RebuildFfbEffectTargets()
    {
        FfbTelemetryGameItem? game = SelectedFfbTelemetryGame;
        string current = SelectedFfbEffectTarget?.Plane ?? string.Empty;
        FfbEffectTargets.Clear();
        if (game != null)
        {
            FfbEffectTargets.Add(new FfbEffectTarget(string.Empty, T("every aircraft of {0}", game.Title)));
            foreach (FfbTelemetryAircraftItem plane in game.Aircraft)
                FfbEffectTargets.Add(new FfbEffectTarget(plane.Name, T("only {0}", plane.Name)));
        }
        FfbEffectTarget? next = FfbEffectTargets.FirstOrDefault(t => t.Plane == current) ?? FfbEffectTargets.FirstOrDefault();
        if (next == SelectedFfbEffectTarget)
            RebuildFfbEffectGroups();
        else
            SelectedFfbEffectTarget = next;
    }

    partial void OnSelectedFfbEffectTargetChanged(FfbEffectTarget? value)
    {
        // A combo box clears its selection while its list is rebuilt.
        if (value != null)
            RebuildFfbEffectGroups();
    }

    private void RebuildFfbEffectGroups()
    {
        foreach (FfbEffectGroupItem group in FfbEffectGroups)
            group.PropertyChanged -= OnFfbEffectGroupChanged;
        FfbEffectGroups.Clear();
        FfbTelemetryGameItem? game = SelectedFfbTelemetryGame;
        if (game == null)
            return;
        string plane = SelectedFfbEffectTarget?.Plane ?? string.Empty;
        IReadOnlyList<FfbTelemetryEffectItem> items = plane.Length == 0
            ? game.Effects
            : [.. ffbTelemetryEffects.Select(e => CreateFfbEffectItem(game.Id, plane, e.Name, e.Title))];
        foreach (IGrouping<string, FfbTelemetryEffectItem> group in items.GroupBy(e => FfbEffectNames.Find(e.Name)?.Group ?? "Other"))
        {
            FfbEffectGroupItem item = new(group.Key, T(group.Key), [.. group]) { IsOpen = !ffbClosedEffectGroups.Contains(group.Key) };
            item.PropertyChanged += OnFfbEffectGroupChanged;
            FfbEffectGroups.Add(item);
        }
        MarkFfbTrying();
    }

    private void OnFfbEffectGroupChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(FfbEffectGroupItem.IsOpen) || sender is not FfbEffectGroupItem group)
            return;
        if (group.IsOpen ? ffbClosedEffectGroups.Remove(group.Id) : ffbClosedEffectGroups.Add(group.Id))
            SaveUiSettings();
    }

    // Back to the recommendation (an aircraft: back to the game's setting).
    [RelayCommand]
    private async Task ResetFfbEffectAsync(FfbTelemetryEffectItem? item)
    {
        if (item != null && SelectedFfbTelemetryGame is { } game)
            await ClearFfbEffectsAsync(game, [item]);
    }

    [RelayCommand]
    private async Task ResetFfbEffectsAsync()
    {
        if (SelectedFfbTelemetryGame is not { } game)
            return;
        List<FfbTelemetryEffectItem> own = FfbEffectGroups.SelectMany(g => g.Effects).Where(e => e.IsOwn).ToList();
        if (own.Count == 0)
        {
            FfbTelemetryMessage = T("Every effect already has the recommended setting.");
            return;
        }
        if (!await ConfirmDeleteAsync(T("Reset the effects for {0}?", SelectedFfbEffectTarget?.Label ?? game.Title),
                T("{0} changed effects go back to the recommended setting. The other settings stay.", own.Count.ToString(CultureInfo.InvariantCulture)), "Reset"))
            return;
        await ClearFfbEffectsAsync(game, own);
    }

    private async Task ClearFfbEffectsAsync(FfbTelemetryGameItem game, IReadOnlyList<FfbTelemetryEffectItem> items)
    {
        await FlushFfbTelemetrySettingsAsync();
        foreach (FfbTelemetryEffectItem item in items)
        {
            List<string> args = ["ffb", "telemetry", "config", "clear", .. new FfbTelemetryScope(game.Id, item.Plane, item.Name).ToArguments()];
            if (!await RunFfbTelemetryEngineAsync(args, "Saving telemetry force feedback..."))
                break;
            GameFfbSettings settings = FfbGameSettings(game.Id);
            if (item.Plane == null)
                settings.Effects.Remove(item.Name);
            else if (settings.Aircraft.TryGetValue(item.Plane, out AircraftFfbSettings? plane))
                plane.Effects.Remove(item.Name);
            LoadFfbEffectItem(item, game.Id);
        }
        SendFfbHostCommand(HostProtocol.Reload);
    }

    // ---- Try an effect without a game ----

    private IFfbEffectTryOutput? ffbTryOutput;

    // Test seam (the app starts JoyPro.Ffb test).
    internal Func<string, IFfbEffectTryOutput>? FfbTryOutputFactory { get; set; }

    // The effect playing now, "" = none.
    [ObservableProperty]
    private string ffbTryingEffect = string.Empty;

    [ObservableProperty]
    private string ffbTryText = string.Empty;

    public bool FfbTryRunning => ffbTryOutput != null;

    partial void OnFfbTryingEffectChanged(string value) => MarkFfbTrying();

    private void MarkFfbTrying()
    {
        foreach (FfbTelemetryEffectItem item in FfbEffectGroups.SelectMany(g => g.Effects))
            item.IsTrying = FfbTryingEffect.Length > 0 && item.Name == FfbTryingEffect;
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task TryFfbEffectAsync(FfbTelemetryEffectItem? item)
    {
        if (item == null)
            return Task.CompletedTask;
        if (item.IsTrying)
        {
            CloseFfbTry();
            return Task.CompletedTask;
        }
        return StartFfbTryAsync(item.Name, output => output.EffectAsync(item.Name, Math.Max(0.1, item.Strength / 100.0), CancellationToken.None));
    }

    // Every effect that is switched on and has a force of its own, one after another.
    [RelayCommand]
    private Task TryAllFfbEffectsAsync()
    {
        List<string> names = FfbEffectGroups.SelectMany(g => g.Effects)
            .Where(e => e.Enabled && FfbEffectNames.Find(e.Name) is { Adjustment: false })
            .Select(e => e.Name).ToList();
        return names.Count == 0 ? Task.CompletedTask : StartFfbTryAsync(names[0], output => output.TourAsync(names, CancellationToken.None));
    }

    [RelayCommand]
    private void StopFfbTry() => CloseFfbTry();

    private const string FfbReplayName = "replay";

    // A recorded flight plays (Settings > Telemetry recording has the button; both pages can stop it).
    public bool FfbReplayRunning => FfbTryingEffect == FfbReplayName;

    // The recorded session picked in Settings > Telemetry recording, on the stick, with the settings of its game.
    [RelayCommand]
    internal async Task PlayTelemetrySessionOnStickAsync()
    {
        if (SelectedTelemetrySession is not { } session)
            return;
        FfbTelemetryMessage = string.Empty;
        await StartFfbTryAsync(FfbReplayName, output => output.ReplayAsync(session.Path, CancellationToken.None));
        TelemetryRecordingMessage = ffbTryOutput == null ? FfbTelemetryMessage : T("Plays on the stick: {0}. Hold it loosely.", session.FileName);
    }

    private async Task StartFfbTryAsync(string first, Func<IFfbEffectTryOutput, Task> play)
    {
        if (ffbHost != null)
        {
            FfbTelemetryMessage = T("Trying an effect needs the stick to itself: close the game first.");
            return;
        }
        if (FfbWizardOpen)
        {
            FfbTelemetryMessage = T("Close the direction test first.");
            return;
        }
        // The process reads the saved settings (overall strength, force cap), so they are saved first.
        await FlushFfbTelemetrySettingsAsync();
        CloseFfbTry(wait: true);
        string device = SelectedFfbTelemetryDevice?.InstanceGuid ?? string.Empty;
        IFfbEffectTryOutput output = FfbTryOutputFactory?.Invoke(device) ?? new FfbTestProcessOutput(FfbHostLauncher, FfbTelemetryExePath, device, FfbTelemetryGuiPid);
        output.EffectChanged += (name, message) => FfbTelemetryDispatch(() => OnFfbTryChanged(output, name, message));
        ffbTryOutput = output;
        OnPropertyChanged(nameof(FfbTryRunning));
        ShowFfbTrying(first);
        try
        {
            await output.SetInvertAsync(FfbTelemetryInvertX, FfbTelemetryInvertY, FfbTelemetrySwapAxes, CancellationToken.None);
            await play(output);
        }
        catch (Exception ex) when (ex is InvalidOperationException or TimeoutException or OperationCanceledException or Win32Exception or System.IO.IOException)
        {
            if (!ReferenceEquals(output, ffbTryOutput))
                return;     // stopped by the user meanwhile
            CloseFfbTry();
            FfbTelemetryMessage = T("The effect could not be played: {0}", UiErrors.Text(ex));
        }
    }

    private void ShowFfbTrying(string name, string at = "")
    {
        FfbTryingEffect = name;
        OnPropertyChanged(nameof(FfbReplayRunning));
        if (name == FfbReplayName)
        {
            FfbTryText = T("The recorded flight plays: {0}", TelemetrySessionStore.FormatDuration(int.TryParse(at, out int second) ? second : 0));
            return;
        }
        FfbTryText = name.Length == 0 ? string.Empty : T("You feel now: {0}", T(FfbEffectNames.Find(name)?.Title ?? name));
    }

    private void OnFfbTryChanged(IFfbEffectTryOutput output, string name, string message)
    {
        if (!ReferenceEquals(output, ffbTryOutput))
            return;
        if (name.Length > 0)
        {
            ShowFfbTrying(name, message);
            return;
        }
        bool replay = FfbReplayRunning;
        CloseFfbTry();
        if (message.Length > 0)
            FfbTelemetryMessage = T("The effect could not be played: {0}", message);
        if (replay)
            TelemetryRecordingMessage = message.Length > 0 ? FfbTelemetryMessage : T("The recorded flight is over.");
    }

    // Ends the process, which stops every force and releases the stick.
    private void CloseFfbTry(bool wait = false)
    {
        IFfbEffectTryOutput? output = ffbTryOutput;
        ffbTryOutput = null;
        if (output == null)
            return;
        OnPropertyChanged(nameof(FfbTryRunning));
        ShowFfbTrying(string.Empty);
        if (wait)
            output.Dispose();
        else
            _ = Task.Run(output.Dispose);
    }
}
