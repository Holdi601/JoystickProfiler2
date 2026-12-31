using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;

namespace JoyPro.Gui.ViewModels;

// One button found in OpenKneeboard's or VoiceAttack's file: ticked = it goes on the list when the user confirms.
public sealed partial class ReservedImportRow : ObservableObject
{
    public string Key { get; init; } = string.Empty;

    public string Label { get; init; } = string.Empty;

    public string WhereText { get; init; } = string.Empty;

    public string ActionText { get; init; } = string.Empty;

    // Why it cannot be ticked ("" = it can).
    public string ReasonText { get; init; } = string.Empty;

    public bool CanTake { get; init; }

    public bool HasReason => ReasonText.Length > 0;

    public bool HasAction => ActionText.Length > 0;

    [ObservableProperty]
    private bool isChosen;
}

// A joystick number of VoiceAttack whose device only the user knows.
public sealed partial class ReservedImportJoystick : ObservableObject
{
    public int Number { get; init; }

    public string Title { get; init; } = string.Empty;

    public IReadOnlyList<BindDeviceChoice> Choices { get; init; } = [];

    [ObservableProperty]
    private BindDeviceChoice? selected;
}

// "Read from OpenKneeboard" / "Read from VoiceAttack" in Settings > Devices (docs/reserved-inputs.md): the engine reads the
// program's own file, this list shows what it found, and only what the user leaves ticked and confirms is reserved. The
// other program's file is never written; reading again never removes a reservation.
public sealed partial class MainWindowViewModel
{
    // (one call of the engine names at most this many buttons)
    private const int ReservedImportBatch = 80;
    private string reservedImportFile = string.Empty;
    private bool applyingReservedImport;

    public ObservableCollection<ReservedImportRow> ReservedImportRows { get; } = [];

    public ObservableCollection<ReservedImportJoystick> ReservedImportJoysticks { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsReservedImportOpen), nameof(ReservedImportTitle), nameof(ReservedImportFileTip))]
    private string reservedImportProgram = string.Empty;

    [ObservableProperty]
    private string reservedImportPlace = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasReservedImportError))]
    private string reservedImportError = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasReservedImportNotes))]
    private string reservedImportNotes = string.Empty;

    public bool IsReservedImportOpen => ReservedImportProgram.Length > 0;

    public string ReservedImportTitle => T("Buttons found in {0}", ReservedImportProgram);

    public string ReservedImportFileTip => ReservedImportProgram == "VoiceAttack"
        ? T("Read another VoiceAttack.dat, for example a copy")
        : T("Read another DirectInput.json, for example of another OpenKneeboard profile");

    public bool HasReservedImportError => ReservedImportError.Length > 0;

    public bool HasReservedImportNotes => ReservedImportNotes.Length > 0;

    public bool HasReservedImportRows => ReservedImportRows.Count > 0;

    public bool HasReservedImportJoysticks => ReservedImportJoysticks.Count > 0;

    public bool HasReservedImportChoices => ReservedImportRows.Any(r => r.CanTake);

    private int ReservedImportChosen => ReservedImportRows.Count(r => r.CanTake && r.IsChosen);

    public bool CanTakeReservedImport => ReservedImportChosen > 0;

    public string ReservedImportTakeText => Plural("Reserve {0} button", "Reserve {0} buttons", ReservedImportChosen, ReservedImportChosen);

    [RelayCommand]
    private Task ReadReservedFromAsync(string? program) => string.IsNullOrEmpty(program) ? Task.CompletedTask : ReadReservedImportAsync(program, string.Empty);

    internal async Task ReadReservedImportAsync(string program, string file)
    {
        if (program != ReservedImportProgram || file != reservedImportFile)
            ReservedImportJoysticks.Clear();
        reservedImportFile = file;
        EngineCommandResult? result = await RunEngineAsync(ReservedImportArgs(program), includeProfile: false, mutatesProfile: false, busyLabel: T("Reading the buttons of {0}...", program), forceText: false);
        if (result == null)
            return;
        ReservedImportProgram = program;
        ApplyReservedImport(result);
    }

    private List<string> ReservedImportArgs(string program)
    {
        List<string> args = ["devices", "reserve", "import", program.ToLowerInvariant()];
        if (reservedImportFile.Length > 0)
            args.AddRange(["--file", reservedImportFile]);
        foreach (ReservedImportJoystick joystick in ReservedImportJoysticks.Where(j => j.Selected != null))
            args.AddRange(["--joystick", joystick.Number.ToString(System.Globalization.CultureInfo.InvariantCulture) + "=" + joystick.Selected!.Device]);
        return args;
    }

    private void ApplyReservedImport(EngineCommandResult result)
    {
        foreach (ReservedImportRow row in ReservedImportRows)
            row.PropertyChanged -= ReservedImportRowChanged;
        HashSet<string> off = ReservedImportRows.Where(r => r.CanTake && !r.IsChosen).Select(r => r.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        ReservedImportRows.Clear();
        ReservedImportNotes = ReservedImportPlace = string.Empty;
        applyingReservedImport = true;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(ExtractJsonPayload(result.StandardOutput));
            JsonElement root = doc.RootElement;
            ReservedImportError = EngineText.Tr(ReadJsonString(root, "Error"));
            ReservedImportPlace = ReadJsonString(root, "File");
            List<string> notes = ReadStringArray(root, "Warnings").Select(EngineText.Tr).ToList();
            if (root.TryGetProperty("Joysticks", out JsonElement joysticks) && joysticks.ValueKind == JsonValueKind.Array)
                ApplyReservedImportJoysticks(joysticks);
            if (root.TryGetProperty("Items", out JsonElement items) && items.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in items.EnumerateArray())
                {
                    string input = ReadJsonString(item, "Input"), device = ReadJsonString(item, "Device"), name = ReadJsonString(item, "DeviceName");
                    int joystick = ReadJsonInt(item, "Joystick");
                    if (device.Length > 0)
                        name = DeviceLabelForStatus(device);
                    else if (joystick > 0)
                        name = T("Joystick {0}", joystick) + (name.Length > 0 && !name.StartsWith("Joystick ", StringComparison.Ordinal) ? " (" + name + ")" : string.Empty);
                    else if (name.Length == 0)
                        name = T("a device without a name");
                    bool can = ReadJsonBool(item, "CanTake");
                    string key = ReadJsonString(item, "Key");
                    ReservedImportRow row = new()
                    {
                        Key = key,
                        Label = DeviceMarkerText.ShortLabel(input),
                        WhereText = T("{0} on {1}", ReadableNames.Input(input), name),
                        ActionText = ReadJsonString(item, "Action"),
                        ReasonText = EngineText.Tr(ReadJsonString(item, "Reason")),
                        CanTake = can,
                        IsChosen = can && !off.Contains(key)
                    };
                    row.PropertyChanged += ReservedImportRowChanged;
                    ReservedImportRows.Add(row);
                }
            }
            if (ReservedImportError.Length == 0 && ReservedImportRows.Count == 0)
                notes.Insert(0, T("No button is set in {0}.", ReservedImportProgram));
            ReservedImportNotes = string.Join(Environment.NewLine, notes);
        }
        catch (JsonException)
        {
            ReservedImportError = T("The buttons of {0} could not be read: {1}", ReservedImportProgram, EngineText.Tr(FirstLine(result.StandardError)));
        }
        finally
        {
            applyingReservedImport = false;
        }
        NotifyReservedImport();
    }

    // Only the numbers VoiceAttack's own settings do not name are asked.
    private void ApplyReservedImportJoysticks(JsonElement joysticks)
    {
        List<BindDeviceChoice> choices = ReserveDeviceChoices.ToList();
        ReservedImportJoysticks.Clear();
        foreach (JsonElement item in joysticks.EnumerateArray().Where(j => !ReadJsonBool(j, "FromProgram")))
        {
            string device = ReadJsonString(item, "Device");
            int number = ReadJsonInt(item, "Number"), buttons = ReadJsonInt(item, "Buttons");
            if (device.Length > 0 && !choices.Any(c => SameDevice(c.Device, device)))
                choices.Add(new BindDeviceChoice(device, DeviceLabelForStatus(device)));
            ReservedImportJoystick joystick = new()
            {
                Number = number,
                Title = Plural("Joystick {1} ({0} button)", "Joystick {1} ({0} buttons)", buttons, buttons, number),
                Choices = choices,
                Selected = device.Length == 0 ? null : choices.First(c => SameDevice(c.Device, device))
            };
            joystick.PropertyChanged += ReservedImportJoystickChanged;
            ReservedImportJoysticks.Add(joystick);
        }
    }

    // The device is known now: the buttons of that joystick can be ticked.
    private void ReservedImportJoystickChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!applyingReservedImport && e.PropertyName == nameof(ReservedImportJoystick.Selected) && IsReservedImportOpen)
            _ = ReadReservedImportAsync(ReservedImportProgram, reservedImportFile);
    }

    private void ReservedImportRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(CanTakeReservedImport));
        OnPropertyChanged(nameof(ReservedImportTakeText));
    }

    private void NotifyReservedImport()
    {
        OnPropertyChanged(nameof(HasReservedImportRows));
        OnPropertyChanged(nameof(HasReservedImportJoysticks));
        OnPropertyChanged(nameof(HasReservedImportChoices));
        OnPropertyChanged(nameof(CanTakeReservedImport));
        OnPropertyChanged(nameof(ReservedImportTakeText));
    }

    [RelayCommand]
    private void TickReservedImport(string on)
    {
        foreach (ReservedImportRow row in ReservedImportRows.Where(r => r.CanTake))
            row.IsChosen = on == "all";
    }

    [RelayCommand]
    private void CloseReservedImport()
    {
        ReservedImportRows.Clear();
        ReservedImportJoysticks.Clear();
        reservedImportFile = ReservedImportPlace = ReservedImportError = ReservedImportNotes = string.Empty;
        ReservedImportProgram = string.Empty;
        NotifyReservedImport();
    }

    [RelayCommand]
    private async Task TakeReservedImportAsync()
    {
        string program = ReservedImportProgram;
        List<string> keys = ReservedImportRows.Where(r => r.CanTake && r.IsChosen).Select(r => r.Key).ToList();
        int taken = 0;
        foreach (string[] part in keys.Chunk(ReservedImportBatch))
        {
            List<string> args = ReservedImportArgs(program);
            foreach (string key in part)
                args.AddRange(["--take", key]);
            EngineCommandResult? result = await RunEngineAsync(args, includeProfile: false, mutatesProfile: false, busyLabel: N("Saving the reserved buttons..."), forceText: false);
            if (result?.ExitCode != 0)
            {
                ReservedImportError = T("Not saved: {0}", EngineText.Tr(FirstLine(result?.StandardError)));
                break;
            }
            taken += part.Length;
        }
        if (taken > 0)
            await AfterReservedChangedAsync();
        if (taken < keys.Count || taken == 0)
            return;
        CloseReservedImport();
        ReserveStatus = StatusText = Plural("{0} button is reserved for {1} now.", "{0} buttons are reserved for {1} now.", taken, taken, program);
    }

    // ---- the virtual joystick beside other programs (Virtual Joystick page) ----

    public ObservableCollection<VirtualJoystickLeftOutItem> VirtualJoystickLeftOut { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasVirtualJoystickReservedNotes), nameof(ShowVirtualJoystickReserved))]
    private string virtualJoystickReservedNotes = string.Empty;

    public bool HasVirtualJoystickReservedNotes => VirtualJoystickReservedNotes.Length > 0;

    public bool HasVirtualJoystickLeftOut => VirtualJoystickLeftOut.Count > 0;

    public bool ShowVirtualJoystickReserved => HasVirtualJoystickLeftOut || HasVirtualJoystickReservedNotes;

    private void ApplyVirtualJoystickReserved(JsonElement root)
    {
        VirtualJoystickLeftOut.Clear();
        VirtualJoystickReservedNotes = string.Empty;
        if (root.TryGetProperty("ReservedInputs", out JsonElement reserved) && reserved.ValueKind == JsonValueKind.Object)
        {
            if (reserved.TryGetProperty("LeftOut", out JsonElement list) && list.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in list.EnumerateArray())
                {
                    ReservedInput input = new(ReadJsonString(item, "Device"), ReadJsonString(item, "Input"), ReadJsonString(item, "Program"));
                    VirtualJoystickLeftOut.Add(new VirtualJoystickLeftOutItem(input, T("{0} on {1} is reserved for {2}.", ReadableNames.Input(input.Input), DeviceLabelForStatus(input.Device), input.ProgramInText),
                        T("The game does not get: {0}", string.Join(", ", ReadStringArray(item, "Users").Select(EngineText.Tr)))));
                }
            }
            VirtualJoystickReservedNotes = string.Join(Environment.NewLine, ReadStringArray(reserved, "Notes").Select(EngineText.Tr));
        }
        OnPropertyChanged(nameof(HasVirtualJoystickLeftOut));
        OnPropertyChanged(nameof(ShowVirtualJoystickReserved));
    }

    // "Pass it on all the same" / the check box in Settings > Devices: the game gets the input too.
    [RelayCommand]
    private async Task ForwardReservedAsync(VirtualJoystickLeftOutItem? item)
    {
        if (item != null && await SetReservedForwardAsync(ReservedFor(item.Input.Device, item.Input.Input) ?? item.Input, true))
            await RefreshVirtualJoystickAsync();
    }

    [RelayCommand]
    private async Task ToggleReservedForwardAsync(ReservedInputRow? row)
    {
        if (row != null)
            await SetReservedForwardAsync(row.Item, !row.Item.Forward);
        ReserveStatus = StatusText;
    }

    private async Task<bool> SetReservedForwardAsync(ReservedInput item, bool on)
    {
        EngineCommandResult? result = await RunEngineAsync(["devices", "reserve", "set", item.Device, item.Input, "--program", item.Program, "--forward", on ? "on" : "off"], includeProfile: false, mutatesProfile: false,
            busyLabel: N("Saving the reserved button..."), forceText: false);
        if (result?.ExitCode != 0)
            return false;
        await AfterReservedChangedAsync();
        string input = ReadableNames.Input(item.Input), device = DeviceLabelForStatus(item.Device);
        StatusText = on
            ? T("{0} on {1} goes to the virtual joystick too now: the game and {2} both react to it.", input, device, item.ProgramInText)
            : T("{0} on {1} does not go to the virtual joystick any more.", input, device);
        return true;
    }
}

// A physical input the virtual joystick does not pass on, because another program listens to it.
public sealed record VirtualJoystickLeftOutItem(ReservedInput Input, string Text, string UsersText);
