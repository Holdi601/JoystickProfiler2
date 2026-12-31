using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JoyPro.DeviceReference;
using JoyPro.Gui.Localization;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;

namespace JoyPro.Gui.ViewModels;

// One line of "Buttons used by other programs" (Settings > Devices).
public sealed class ReservedInputRow
{
    public required ReservedInput Item { get; init; }

    public string DeviceText { get; init; } = string.Empty;

    // The key cap ("BTN 17") and the words ("Button 17").
    public string Label { get; init; } = string.Empty;

    public string InputText { get; init; } = string.Empty;

    // "OpenKneeboard: Next page"
    public string ProgramText => Item.Action.Length > 0 ? Item.ProgramName + ": " + Item.Action : Item.ProgramName;

    // "Also pass it on to the virtual joystick": only where a game uses one.
    public bool ShowForward { get; init; }

    public string WhereText => T("{0} on {1}", InputText, DeviceText);

    // The binds and modifiers of the open profile on it ("" = none).
    public string UsedByText { get; init; } = string.Empty;

    public bool IsUsed => UsedByText.Length > 0;

    public bool NotConnected { get; init; }

    // The open profile binds it for that program: opening that bind frees the button, removing the line would not.
    public bool HasOwner => Item.Owner.Length > 0;

    public string OwnerText => HasOwner ? T("From the bind '{0}' in your profile", Item.Owner) : string.Empty;

    public string OpenOwnerText => T("Open the {0} bind", Item.ProgramInText);
}

// Buttons other programs listen to (docs/reserved-inputs.md): OpenKneeboard, VoiceAttack or any other program. The user
// marks them on the Layout page (the selected input's panel, a table row's right-click menu) or in Settings > Devices, where
// all of them are listed. Auto Assign and the Setup wizard leave them free (the engine), the pages mark them, a bind by hand
// only gets a hint, and the check warns (CheckCards.cs). The list belongs to this PC, not to the profile.
public sealed partial class MainWindowViewModel
{
    private IReadOnlyList<ReservedInput> reservedInputs = [];
    // What the open profile binds for other programs (read with its binds): reserved without being on the PC's list.
    private IReadOnlyList<ReservedInput> profileReserved = [];
    private CancellationTokenSource? reserveRecordCts;

    public ObservableCollection<ReservedInputRow> ReservedInputRows { get; } = [];

    public bool HasReservedInputs => ReservedInputRows.Count > 0;

    // The quick choices of the program box; any other name can be typed.
    public IReadOnlyList<string> ReserveProgramChoices => ["OpenKneeboard", "VoiceAttack", T("Other program")];

    // ---- reading ----

    // The list again (at start, after a change, after a device was replaced, with the profile's binds, after an export or
    // import, which may write the list); every page marks its inputs again.
    internal void ReloadReservedInputs()
    {
        reservedInputs = JoinedReservedInputs();
        RebuildReservedInputRows();
        RebuildReserveDeviceChoices();
        RefreshReservedMarks();
    }

    private IReadOnlyList<ReservedInput> JoinedReservedInputs() => ReservedInputs.Join(ReservedInputs.Read(), HasProfile ? profileReserved : [], SameDevice);

    // With the profile's binds (every refresh): the marks only when something is reserved otherwise than before.
    private void ReloadReservedWithBinds(IReadOnlyList<ReservedInput> ofProfile)
    {
        profileReserved = ofProfile;
        if (JoinedReservedInputs().SequenceEqual(reservedInputs))
            RebuildReservedInputRows();
        else
            ReloadReservedInputs();
    }

    private void RebuildReservedInputRows()
    {
        List<ReservedInputRow> rows = reservedInputs.Select(item =>
        {
            List<string> used = AllBoundInputs().Where(b => b.HasBind && SameInput(b.Input, item.Input) && ReservedFor(b.Device, b.Input) == item).Select(b => b.RelationName)
                .Where(n => !string.Equals(n, item.Owner, StringComparison.OrdinalIgnoreCase))
                .Concat(ModifierItems.Where(m => SameInput(m.PrimaryInput, item.Input) && ReservedFor(m.PrimaryDevice, m.PrimaryInput) == item).Select(m => T("modifier {0}", m.Name)))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return new ReservedInputRow
            {
                Item = item,
                DeviceText = DeviceLabelForStatus(item.Device),
                Label = DeviceMarkerText.ShortLabel(item.Input),
                InputText = ReadableNames.Input(item.Input),
                UsedByText = used.Count == 0 ? string.Empty : T("Your profile uses it: {0}", string.Join(", ", used)),
                ShowForward = item.Forward || (HasVirtualJoystickGames && !item.Device.StartsWith("vJoy", StringComparison.OrdinalIgnoreCase)),
                NotConnected = DeviceCards.Count > 0 && !DeviceCards.Any(c => c.Connected && SameDevice(c.Device, item.Device))
            };
        }).ToList();
        if (rows.Count == ReservedInputRows.Count && rows.Zip(ReservedInputRows).All(p => p.First.Item == p.Second.Item && p.First.DeviceText == p.Second.DeviceText &&
                p.First.UsedByText == p.Second.UsedByText && p.First.NotConnected == p.Second.NotConnected && p.First.ShowForward == p.Second.ShowForward))
            return;
        ReservedInputRows.Clear();
        foreach (ReservedInputRow row in rows)
            ReservedInputRows.Add(row);
        OnPropertyChanged(nameof(HasReservedInputs));
    }

    private static bool SameInput(string? a, string? b) => string.Equals((a ?? string.Empty).Trim(), (b ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase);

    // The reservation of an input, or null. A device that got a new ID (another USB port) is found by its name while the
    // remembered one is not connected and only one of that name is (as the engine finds it).
    internal ReservedInput? ReservedFor(string? device, string? input)
    {
        if (reservedInputs.Count == 0 || string.IsNullOrWhiteSpace(device) || string.IsNullOrWhiteSpace(input))
            return null;
        string token = input[(input.LastIndexOf('+') + 1)..].Trim();
        ReservedInput? own = reservedInputs.FirstOrDefault(r => SameInput(r.Input, token) && SameDevice(r.Device, device));
        if (own != null)
            return own;
        string name = DeviceProbe.RemoveGuid(device);
        ReservedInput? byName = reservedInputs.FirstOrDefault(r => SameInput(r.Input, token) && string.Equals(DeviceProbe.RemoveGuid(r.Device), name, StringComparison.OrdinalIgnoreCase));
        if (byName == null)
            return null;
        List<string> connected = DeviceCards.Where(c => c.Connected && string.Equals(DeviceProbe.RemoveGuid(c.Device), name, StringComparison.OrdinalIgnoreCase)).Select(c => c.Device).ToList();
        return connected.All(c => SameDevice(c, device)) ? byName : null;
    }

    // "reserved for OpenKneeboard" for the lists and the picture; "" when the input is not reserved.
    internal string ReservedMark(string? device, string? input) =>
        ReservedFor(device, input) is { } item ? T("reserved for {0}", item.ProgramInText) : string.Empty;

    // The hint after a bind by hand ("" when nothing is reserved): never a question, never a refusal.
    internal string ReservedHint(string? device, string? input) =>
        ReservedFor(device, input) is { } item ? T("Note: {0} is reserved for {1}, so that program reacts to it too.", ReadableNames.Input(item.Input), item.ProgramInText) : string.Empty;

    internal string WithReservedHint(string text, string? device, string? input)
    {
        string hint = ReservedHint(device, input);
        return hint.Length == 0 ? text : text + " " + hint;
    }

    // " Note: ..." after "Bound Gear to ..." when that input is reserved.
    private string ReservedBindHint(string relation) =>
        allBinds.FirstOrDefault(b => string.Equals(b.RelationName, relation, StringComparison.OrdinalIgnoreCase)) is { HasBind: true } bind ? WithReservedHint(string.Empty, bind.Device, bind.Input) : string.Empty;

    // ---- the marks on the Layout page and in the bind picker ----

    private void RefreshReservedMarks()
    {
        string device = ResolveLayoutEditorContextDevice();
        foreach (LayoutEditorMarkerItem marker in LayoutEditorMarkers)
            marker.Reserved = ReservedMark(device, marker.Token);
        deviceReference?.ApplyReserved();
        layoutCallouts?.RefreshReserved();
        NotifyWorkspaceReserved();
        OnPropertyChanged(nameof(BindInputReservedText));
        OnPropertyChanged(nameof(HasBindInputReserved));
        RefreshModifierValidationState();
    }

    private void NotifyWorkspaceReserved()
    {
        OnPropertyChanged(nameof(WorkspaceReservedText));
        OnPropertyChanged(nameof(WorkspaceIsReserved));
        OnPropertyChanged(nameof(WorkspaceReservedByBind));
        OnPropertyChanged(nameof(WorkspaceReservedByList));
        OnPropertyChanged(nameof(WorkspaceReservedOwnerText));
        OnPropertyChanged(nameof(WorkspaceOpenOwnerText));
        OnPropertyChanged(nameof(CanReserveWorkspaceInput));
        OnPropertyChanged(nameof(ShowWorkspaceReserveButton));
    }

    // Under "Pick the input by hand": the picked input is one another program uses.
    public string BindInputReservedText => ReservedHint(BindDeviceInput, BindInputValue);

    public bool HasBindInputReserved => BindInputReservedText.Length > 0;

    // ---- the selected input's panel on the Layout page ----

    private (string Device, string Input) WorkspaceReserveTarget()
    {
        string input = LayoutShowsLayoutFile ? SelectedLayoutEditorMarker?.Token ?? string.Empty : SelectedReferenceRow is { HasInput: true } row ? row.Input : string.Empty;
        string device = LayoutShowsLayoutFile ? ResolveLayoutEditorContextDevice() : deviceReference?.DeviceName ?? string.Empty;
        if (device.Length == 0)
            device = ResolveLayoutEditorContextDevice();
        input = input[(input.LastIndexOf('+') + 1)..].Trim();
        return input.StartsWith("JOY_", StringComparison.OrdinalIgnoreCase) && !string.Equals(device, KeyboardDevice, StringComparison.OrdinalIgnoreCase) ? (device, input) : (device, string.Empty);
    }

    private ReservedInput? WorkspaceReservation => WorkspaceReserveTarget() is var (device, input) ? ReservedFor(device, input) : null;

    public string WorkspaceReservedText => WorkspaceReservation is { } item ? T("Reserved for {0}", item.ProgramInText) : string.Empty;

    // Reserved by a bind of the profile itself: opened instead of removed.
    public bool WorkspaceReservedByBind => WorkspaceReservation is { Owner.Length: > 0 };

    public bool WorkspaceReservedByList => WorkspaceReservation is { Owner.Length: 0 };

    public string WorkspaceReservedOwnerText => WorkspaceReservation is { Owner.Length: > 0 } item ? T("From the bind '{0}' in your profile", item.Owner) : string.Empty;

    public string WorkspaceOpenOwnerText => WorkspaceReservation is { Owner.Length: > 0 } item ? T("Open the {0} bind", item.ProgramInText) : string.Empty;

    [RelayCommand]
    private Task OpenWorkspaceReservedBindAsync() => OpenReservedBindAsync(WorkspaceReservation);

    [RelayCommand]
    private Task OpenReservedRowBindAsync(ReservedInputRow? row) => OpenReservedBindAsync(row?.Item);

    // The relation that gives the button to the other program, on the Relations page.
    private Task OpenReservedBindAsync(ReservedInput? item) =>
        item is { Owner.Length: > 0 } ? OpenCheckRelationAsync(item.Owner, item.Program, [], []) : Task.CompletedTask;

    public bool WorkspaceIsReserved => WorkspaceReservation != null;

    public bool CanReserveWorkspaceInput => WorkspaceReserveTarget() is { Device.Length: > 0, Input.Length: > 0 };

    public bool ShowWorkspaceReserveButton => CanReserveWorkspaceInput && !WorkspaceIsReserved && !WorkspaceReserveOpen;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowWorkspaceReserveButton))]
    private bool workspaceReserveOpen;

    [ObservableProperty]
    private string workspaceReserveProgram = "OpenKneeboard";

    // "Reserve for another program...", "Change": the program box opens under the button.
    [RelayCommand]
    internal void OpenWorkspaceReserve()
    {
        if (!CanReserveWorkspaceInput)
        {
            StatusText = T("Click an input on the picture first.");
            return;
        }
        if (WorkspaceReservation is { } item)
            WorkspaceReserveProgram = item.ProgramName;
        WorkspaceReserveOpen = true;
    }

    [RelayCommand]
    private void CloseWorkspaceReserve() => WorkspaceReserveOpen = false;

    [RelayCommand]
    private async Task SaveWorkspaceReserveAsync()
    {
        (string device, string input) = WorkspaceReserveTarget();
        if (device.Length == 0 || input.Length == 0)
            return;
        // (a renamed one stays with the device it was made for)
        if (await ReserveInputAsync(WorkspaceReservation?.Device ?? device, input, WorkspaceReserveProgram))
            WorkspaceReserveOpen = false;
    }

    [RelayCommand]
    private async Task RemoveWorkspaceReserveAsync()
    {
        if (WorkspaceReservation is { } item)
            await RemoveReservedAsync(item);
    }

    // ---- the list in Settings > Devices ----

    public ObservableCollection<BindDeviceChoice> ReserveDeviceChoices { get; } = [];

    public ObservableCollection<string> ReserveInputChoices { get; } = [];

    [ObservableProperty]
    private BindDeviceChoice? selectedReserveDevice;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSaveReservedInput), nameof(ReserveSaveText))]
    private string? reserveInput = string.Empty;

    [ObservableProperty]
    private string reserveProgram = "OpenKneeboard";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasReserveStatus))]
    private string reserveStatus = string.Empty;

    [ObservableProperty]
    private bool isRecordingReserve;

    public bool HasReserveStatus => ReserveStatus.Length > 0;

    public bool CanSaveReservedInput => SelectedReserveDevice != null && !string.IsNullOrWhiteSpace(ReserveInput);

    // The picked input is on the list already: saving changes its program.
    public string ReserveSaveText => CanSaveReservedInput && ReservedFor(SelectedReserveDevice!.Device, ReserveInput) != null ? T("Change the program") : T("Reserve it");

    private void RebuildReserveDeviceChoices()
    {
        List<BindDeviceInputs> known = BindPickDevices();
        // (devices of the list that are neither connected nor in the profile stay pickable)
        foreach (string device in reservedInputs.Select(r => r.Device).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!known.Any(d => SameDevice(d.Device, device)))
                known.Add(new BindDeviceInputs { Device = device, Name = DeviceProbe.RemoveGuid(device) });
        }
        List<BindDeviceChoice> choices = BuildBindDeviceChoices(known, axis: false, null).Concat(BuildBindDeviceChoices(known, axis: true, null)).Where(c => !c.IsKeyboard)
            .DistinctBy(c => c.Device, StringComparer.OrdinalIgnoreCase).OrderBy(c => c.Label, StringComparer.OrdinalIgnoreCase).ToList();
        if (choices.Select(c => c.Device + "\n" + c.Label).SequenceEqual(ReserveDeviceChoices.Select(c => c.Device + "\n" + c.Label)))
            return;
        string picked = SelectedReserveDevice?.Device ?? string.Empty;
        string? input = ReserveInput;
        ReserveDeviceChoices.Clear();
        foreach (BindDeviceChoice choice in choices)
            ReserveDeviceChoices.Add(choice);
        SelectedReserveDevice = ReserveDeviceChoices.FirstOrDefault(c => SameDevice(c.Device, picked));
        if (SelectedReserveDevice != null)
            ReserveInput = input;
    }

    partial void OnSelectedReserveDeviceChanged(BindDeviceChoice? value)
    {
        ReserveInputChoices.Clear();
        if (value != null)
        {
            BindDeviceInputs? info = BindPickDevices().FirstOrDefault(d => SameDevice(d.Device, value.Device));
            foreach (string input in BuildBindInputChoices(info, false, axis: false, []).Concat(BuildBindInputChoices(info, false, axis: true, [])))
                ReserveInputChoices.Add(input);
        }
        ReserveInput = string.Empty;
        OnPropertyChanged(nameof(CanSaveReservedInput));
        OnPropertyChanged(nameof(ReserveSaveText));
    }

    // Press the button instead of picking it (the capture of the Binds page; an axis is picked from the list).
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task RecordReservedInputAsync()
    {
        if (IsRecordingReserve)
        {
            reserveRecordCts?.Cancel();
            return;
        }
        if (IsRecordingInput)
        {
            ReserveStatus = T("Input recording is already running.");
            return;
        }
        reserveRecordCts = new CancellationTokenSource();
        IsRecordingReserve = true;
        try
        {
            ReserveStatus = T("Press the button on your device...");
            JoystickCaptureService.CaptureResult? capture = await joystickCaptureService.CaptureNextAsync(new JoystickCaptureService.CaptureOptions
            {
                AxisMode = false,
                TimeoutMs = ParseOrDefault(RecordTimeoutMs, 6000, 500, 120000),
                WarmupMs = ParseOrDefault(RecordWarmupMs, 300, 0, 5000),
                RecordReleaseOfHeldButtons = RecordReleaseOfHeldButtons
            }, reserveRecordCts.Token);
            if (capture == null)
            {
                ReserveStatus = T("No button was pressed.");
                return;
            }
            PickReserve(capture.Device, capture.Input);
            ReserveStatus = T("{0} on {1}: pick the program and press Reserve it.", ReadableNames.Input(capture.Input), DeviceLabelForStatus(capture.Device));
        }
        catch (OperationCanceledException)
        {
            ReserveStatus = string.Empty;
        }
        finally
        {
            IsRecordingReserve = false;
            reserveRecordCts?.Dispose();
            reserveRecordCts = null;
        }
    }

    private void PickReserve(string device, string input)
    {
        BindDeviceChoice? choice = ReserveDeviceChoices.FirstOrDefault(c => SameDevice(c.Device, device));
        if (choice == null)
        {
            choice = new BindDeviceChoice(device, DeviceLabelForStatus(device));
            ReserveDeviceChoices.Add(choice);
        }
        SelectedReserveDevice = choice;
        if (!ReserveInputChoices.Contains(input, StringComparer.OrdinalIgnoreCase))
            ReserveInputChoices.Add(input);
        ReserveInput = input;
    }

    [RelayCommand]
    private async Task SaveReservedInputAsync()
    {
        if (!CanSaveReservedInput)
        {
            ReserveStatus = T("Pick the device and the button first.");
            return;
        }
        if (await ReserveInputAsync(SelectedReserveDevice!.Device, ReserveInput!.Trim(), ReserveProgram))
            ReserveInput = string.Empty;
        ReserveStatus = StatusText;
    }

    // "Change": the line goes into the boxes below, where its program can be named anew.
    [RelayCommand]
    private void EditReservedInput(ReservedInputRow? row)
    {
        if (row == null)
            return;
        PickReserve(row.Item.Device, row.Item.Input);
        ReserveProgram = row.Item.ProgramName;
        ReserveStatus = T("Name the program for {0} and press Change the program.", row.InputText);
    }

    [RelayCommand]
    private async Task RemoveReservedInputAsync(ReservedInputRow? row)
    {
        if (row != null && await RemoveReservedAsync(row.Item))
            ReserveStatus = StatusText;
    }

    // ---- writing (the engine) ----

    internal async Task<bool> ReserveInputAsync(string device, string input, string? program)
    {
        string name = ReservedInputs.StoredProgram(program);
        EngineCommandResult? result = await RunEngineAsync(["devices", "reserve", "set", device, input, "--program", name], includeProfile: false, mutatesProfile: false,
            busyLabel: N("Saving the reserved button..."), forceText: false);
        if (result?.ExitCode != 0)
            return false;
        await AfterReservedChangedAsync();
        ReservedInput shown = ReservedFor(device, input) ?? new ReservedInput(device, input, name);
        StatusText = T("{0} on {1} is reserved for {2} now. JoyPro puts nothing on it by itself.", ReadableNames.Input(input), DeviceLabelForStatus(device), shown.ProgramInText);
        return true;
    }

    private async Task<bool> RemoveReservedAsync(ReservedInput item)
    {
        string input = ReadableNames.Input(item.Input), device = DeviceLabelForStatus(item.Device);
        if (!await ConfirmDeleteAsync(T("Remove the reservation of {0} on {1}?", input, device),
                T("JoyPro may use this button for your binds again. Nothing changes in {0} or in your binds.", item.ProgramInText), "Remove"))
            return false;
        EngineCommandResult? result = await RunEngineAsync(["devices", "reserve", "remove", item.Device, item.Input], includeProfile: false, mutatesProfile: false,
            busyLabel: N("Removing the reservation..."), forceText: false);
        if (result?.ExitCode != 0)
            return false;
        await AfterReservedChangedAsync();
        StatusText = T("{0} on {1} is not reserved any more.", input, device);
        return true;
    }

    // The marks at once; a check that ran shows the change too.
    private async Task AfterReservedChangedAsync()
    {
        ReloadReservedInputs();
        if (checkHasRun && HasProfile)
            await ValidateProfileAsync();
    }
}
