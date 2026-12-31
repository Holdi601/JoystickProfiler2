using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JoyPro.Engine;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;

namespace JoyPro.Gui.ViewModels;

// Several inputs per relation (docs/multi-bind.md; experimental in 2.6.5, a normal feature since 2.6.6, on in the engine
// by default). The Binds page shows a relation's other inputs (card badge, "More inputs" panel: record or pick another
// input, make one the main input, remove one) and "Copy to another device" puts device A's binds on device B too
// (engine devices copy-to, preview first, one undo step). The other pages look a device's inputs up in every input of a
// relation (BindListItem.AllInputs, AllBoundInputs).
public sealed partial class MainWindowViewModel
{
    // The selected relation's other inputs (input 2..).
    public ObservableCollection<ExtraBindRow> SelectedExtraBinds { get; } = [];

    public bool HasSelectedExtraBinds => SelectedExtraBinds.Count > 0;

    public bool ShowMultiBindPanel => SelectedBind != null;

    // Every bound input of the profile: each relation's main bind and its other inputs (one row each, InputNumber 2..).
    internal IEnumerable<BindListItem> AllBoundInputs() => allBinds.SelectMany(b => b.AllInputs()).Where(b => b.HasBind);

    // Copy to another device: device A (one the profile uses) and device B (any known device).
    public ObservableCollection<BindDeviceChoice> CopyDeviceChoices { get; } = [];

    [ObservableProperty]
    private BindDeviceChoice? copyFromDevice;

    [ObservableProperty]
    private BindDeviceChoice? copyToDevice;

    [ObservableProperty]
    private string copyDevicePreview = string.Empty;

    // The copy expander is open (opened by a preview, so its result shows).
    [ObservableProperty]
    private bool isCopyDeviceOpen;

    // The preview was made for exactly these two devices: Copy applies it.
    private string copyDevicePreviewKey = string.Empty;

    public bool HasCopyDevicePreview => CopyDevicePreview.Length > 0;

    public bool CanApplyCopyDevice => HasCopyDevicePreview && copyDevicePreviewKey == CopyKey();

    // The device lists follow the binds each time the copy opens.
    partial void OnIsCopyDeviceOpenChanged(bool value)
    {
        if (value)
            RebuildCopyDeviceChoices();
    }

    partial void OnCopyFromDeviceChanged(BindDeviceChoice? value) => OnPropertyChanged(nameof(CanApplyCopyDevice));

    partial void OnCopyToDeviceChanged(BindDeviceChoice? value) => OnPropertyChanged(nameof(CanApplyCopyDevice));

    partial void OnCopyDevicePreviewChanged(string value)
    {
        OnPropertyChanged(nameof(HasCopyDevicePreview));
        OnPropertyChanged(nameof(CanApplyCopyDevice));
    }

    private string CopyKey() => (CopyFromDevice?.Device ?? string.Empty) + "\n" + (CopyToDevice?.Device ?? string.Empty);

    // The "ExtraBinds" of a bind in the engine's binds list (null or missing: none).
    private static IReadOnlyList<ExtraBindRow> ParseExtraBinds(JsonElement bindEl, string relation, bool isAxis)
    {
        if (!bindEl.TryGetProperty("ExtraBinds", out JsonElement extrasEl) || extrasEl.ValueKind != JsonValueKind.Array)
            return [];
        List<ExtraBindRow> rows = [];
        int number = 2;
        foreach (JsonElement extra in extrasEl.EnumerateArray())
        {
            if (extra.ValueKind != JsonValueKind.Object)
                continue;
            string input = GetJsonString(extra, isAxis ? "JAxis" : "JButton");
            if (string.IsNullOrWhiteSpace(input))
                input = GetJsonString(extra, isAxis ? "JButton" : "JAxis");
            List<string> modifiers = [];
            if (extra.TryGetProperty("AllReformers", out JsonElement reformers) && reformers.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement reformer in reformers.EnumerateArray())
                {
                    string name = ModifierNameFromReformer(reformer.ValueKind == JsonValueKind.String ? reformer.GetString() ?? string.Empty : string.Empty);
                    if (name.Length > 0 && !modifiers.Contains(name, StringComparer.OrdinalIgnoreCase))
                        modifiers.Add(name);
                }
            }
            rows.Add(new ExtraBindRow
            {
                Relation = relation,
                Number = number++,
                Device = GetJsonString(extra, "Joystick").Trim(),
                Input = input.Trim(),
                IsAxis = isAxis,
                Modifiers = modifiers
            });
        }
        return rows;
    }

    // The rows know which of the main input's modifiers they work without.
    private static IReadOnlyList<ExtraBindRow> WithMissingModifiers(IReadOnlyList<ExtraBindRow> rows, IReadOnlyList<string> mainModifiers)
    {
        foreach (ExtraBindRow row in rows)
            row.MissingModifiers = mainModifiers.Where(m => !row.Modifiers.Contains(m, StringComparer.OrdinalIgnoreCase)).ToList();
        return rows;
    }

    // "Modifiers on this bind" of a relation with several inputs: which input the buttons work on (engine binds modifier
    // --bind): 0 = every input, 1 = the main one, 2.. = the others.
    public ObservableCollection<AxisTuningInputChoice> ModifierInputChoices { get; } = [];

    [ObservableProperty]
    private AxisTuningInputChoice? selectedModifierInput;

    public bool HasModifierInputChoices => ModifierInputChoices.Count > 1;

    private void RebuildModifierInputChoices(bool keep = false)
    {
        int? kept = keep ? SelectedModifierInput?.Number : null;
        ModifierInputChoices.Clear();
        if (SelectedBind is { HasExtraBinds: true } bind)
        {
            ModifierInputChoices.Add(new AxisTuningInputChoice(0, T("Every input")));
            ModifierInputChoices.Add(new AxisTuningInputChoice(1, T("Input 1 (main): {0}", bind.BindLabel)));
            foreach (ExtraBindRow extra in bind.ExtraBinds)
                ModifierInputChoices.Add(new AxisTuningInputChoice(extra.Number, extra.NumberText + ": " + extra.Label));
            kept ??= SameModifiersOnEveryInput(bind) ? 0 : 1;
        }
        SelectedModifierInput = ModifierInputChoices.FirstOrDefault(c => c.Number == kept) ?? ModifierInputChoices.FirstOrDefault();
        OnPropertyChanged(nameof(HasModifierInputChoices));
    }

    private static bool SameModifiersOnEveryInput(BindListItem bind) => bind.ExtraBinds.All(e =>
        new HashSet<string>(e.Modifiers, StringComparer.OrdinalIgnoreCase).SetEquals(bind.ModifierList));

    // The input the modifier buttons work on: the picked one for the selected relation; for another relation every input
    // while they all have the same modifiers, else the main one.
    private IEnumerable<string> ModifierBindArgs(string relation)
    {
        int number;
        if (string.Equals(SelectedBind?.RelationName, relation, StringComparison.OrdinalIgnoreCase) && HasModifierInputChoices)
            number = SelectedModifierInput?.Number ?? 1;
        else
            number = allBinds.FirstOrDefault(b => string.Equals(b.RelationName, relation, StringComparison.OrdinalIgnoreCase)) is { HasExtraBinds: true } other && SameModifiersOnEveryInput(other) ? 0 : 1;
        return number == 1 ? [] : ["--bind", number == 0 ? "all" : number.ToString(System.Globalization.CultureInfo.InvariantCulture)];
    }

    private void RefreshExtraBindRows()
    {
        IReadOnlyList<ExtraBindRow> rows = SelectedBind != null ? SelectedBind.ExtraBinds : [];
        static string Shown(ExtraBindRow r) => r.Number + "\n" + r.Label + "\n" + r.MissingModifiersText;
        if (!rows.Select(Shown).SequenceEqual(SelectedExtraBinds.Select(Shown)))
        {
            SelectedExtraBinds.Clear();
            foreach (ExtraBindRow row in rows)
                SelectedExtraBinds.Add(row);
            // The axis-response section's input picker follows (an input added or removed on this relation).
            RebuildAxisTuningInputChoices(keep: true);
            RebuildModifierInputChoices(keep: true);
        }
        OnPropertyChanged(nameof(HasSelectedExtraBinds));
        OnPropertyChanged(nameof(ShowMultiBindPanel));
    }

    // Device A: the devices the binds use; device B: those and every device the picker knows (connected ones too).
    private void RebuildCopyDeviceChoices()
    {
        string from = CopyFromDevice?.Device ?? string.Empty;
        string to = CopyToDevice?.Device ?? string.Empty;
        List<BindDeviceChoice> choices = [];
        foreach (string device in allBinds.Where(b => b.HasBind).Select(b => b.Device)
                     .Concat(allBinds.SelectMany(b => b.ExtraBinds).Select(e => e.Device))
                     .Concat(BindDeviceChoices.Where(c => !DeviceKinds.IsKeyOrMouse(c.Device)).Select(c => c.Device)))
        {
            if (string.IsNullOrWhiteSpace(device) || device.Equals("<unbound>", StringComparison.OrdinalIgnoreCase) ||
                DeviceKinds.IsKeyOrMouse(device) || choices.Any(c => c.Device.Equals(device, StringComparison.OrdinalIgnoreCase)))
                continue;
            choices.Add(new BindDeviceChoice(device, DisplayText.ShortDevice(device)));
        }
        CopyDeviceChoices.Clear();
        foreach (BindDeviceChoice choice in choices.OrderBy(c => c.Label, StringComparer.CurrentCultureIgnoreCase))
            CopyDeviceChoices.Add(choice);
        CopyFromDevice = CopyDeviceChoices.FirstOrDefault(c => c.Device.Equals(from, StringComparison.OrdinalIgnoreCase));
        CopyToDevice = CopyDeviceChoices.FirstOrDefault(c => c.Device.Equals(to, StringComparison.OrdinalIgnoreCase));
    }

    private string SelectedRelationForExtra() => (SelectedBind?.RelationName ?? SelectedRelation?.Name ?? string.Empty).Trim();

    // binds extra add for the selected relation; true when the engine saved it.
    private async Task<bool> AddExtraBindAsync(string relation, string device, string input, IReadOnlyList<string>? heldKeys = null)
    {
        if (relation.Length == 0 || string.IsNullOrWhiteSpace(device) || string.IsNullOrWhiteSpace(input))
        {
            StatusText = T("Pick a device and an input first.");
            return false;
        }
        List<string> args = ["binds", "extra", "add", relation, "--device", device.Trim(), "--input", input.Trim()];
        // A recorded key or mouse button has the keys held with it, not the main input's modifiers.
        if (heldKeys != null && DeviceKinds.IsKeyOrMouse(device))
        {
            args.AddRange(["--copy-modifiers", "false"]);
            foreach (string key in heldKeys)
                args.AddRange(["--modifier", ModifierOptionFor(key)]);
        }
        EngineCommandResult? result = await RunEngineAsync(args,
            includeProfile: true, mutatesProfile: true, busyLabel: N("Adding another input..."));
        if (result?.ExitCode != 0)
            return false;
        await RefreshBindsAndModifiersAfterChangeAsync();
        // The engine gives it the main input's modifiers: said here, changed under Modifiers on this bind.
        string modifiers = string.Join(" + ", allBinds.FirstOrDefault(b => string.Equals(b.RelationName, relation, StringComparison.OrdinalIgnoreCase))
            ?.ExtraBinds.LastOrDefault(e => string.Equals(e.Device, device.Trim(), StringComparison.OrdinalIgnoreCase) && string.Equals(e.Input, input.Trim(), StringComparison.OrdinalIgnoreCase))?.Modifiers ?? []);
        StatusText = modifiers.Length > 0
            ? T("Added another input to '{0}', with {1} as on the main input.", relation, modifiers)
            : T("Added another input to '{0}'.", relation);
        StatusText = WithReservedHint(StatusText, device, input);
        return true;
    }

    // Record another input: the next button or axis becomes one more input of the selected relation.
    [RelayCommand]
    private async Task RecordExtraInputAsync()
    {
        string relation = SelectedRelationForExtra();
        if (relation.Length == 0)
            return;
        if (IsRecordingInput)
        {
            StatusText = T("Input recording is already running.");
            return;
        }
        JoystickCaptureService.CaptureOptions options = new()
        {
            AxisMode = IsSelectedTargetAxisMode(),
            IgnoreAxesOf = AxisIgnorePredicate(),
            TimeoutMs = ParseOrDefault(RecordTimeoutMs, 6000, 500, 120000),
            WarmupMs = ParseOrDefault(RecordWarmupMs, 300, 0, 5000),
            AxisThresholdPercent = ParseOrDefault(RecordAxisThresholdPercent, 30, 1, 100),
            RecordReleaseOfHeldButtons = RecordReleaseOfHeldButtons,
            IncludeKeyboard = RecordKeysAndMouse, KeysByPlace = true, IncludeMouse = RecordKeysAndMouse, KeyCombinations = true,
            KeysCount = RecordedKeysCount, MouseCounts = RecordedMouseCounts
        };
        recordInputCts?.Dispose();
        recordInputCts = new CancellationTokenSource();
        try
        {
            IsRecordingInput = true;
            BeginKeyRecording(options.AxisMode, RecordKeysAndMouse, RecordKeysAndMouse);
            RecordStatusText = T("Recording another input... press the next control.");
            JoystickCaptureService.CaptureResult? capture = await joystickCaptureService.CaptureNextAsync(options, recordInputCts.Token);
            if (capture == null)
            {
                RecordStatusText = T("Record timed out.");
                return;
            }
            if (await AddExtraBindAsync(relation, capture.Device, capture.Input, capture.Modifiers))
                RecordStatusText = StatusText;
        }
        catch (OperationCanceledException)
        {
            RecordStatusText = T("Recording canceled.");
        }
        finally
        {
            IsRecordingInput = false;
            EndKeyRecording();
            recordInputCts?.Dispose();
            recordInputCts = null;
        }
    }

    // The device and input picked by hand (the picker above) as another input.
    [RelayCommand]
    private async Task AddPickedExtraInputAsync()
    {
        string relation = SelectedRelationForExtra();
        if (relation.Length == 0)
            return;
        await AddExtraBindAsync(relation, BindDeviceInput, BindInputValue);
    }

    [RelayCommand]
    private async Task RemoveExtraBindAsync(ExtraBindRow? row)
    {
        if (row == null)
            return;
        if (!await ConfirmDeleteAsync(T("Remove input {0} ({1}) from '{2}'?", row.Number, row.Label, row.Relation),
                T("Only this extra input goes; the relation keeps its other inputs. Ctrl+Z undoes it."), "Remove"))
            return;
        EngineCommandResult? result = await RunEngineAsync(["binds", "extra", "remove",
 row.Relation, row.Number.ToString(System.Globalization.CultureInfo.InvariantCulture)],
            includeProfile: true, mutatesProfile: true, busyLabel: N("Removing an input..."));
        if (result?.ExitCode != 0)
            return;
        await RefreshBindsAndModifiersAfterChangeAsync();
        StatusText = T("Removed input {0} of '{1}'.", row.Number, row.Relation);
    }

    // The input gets the main input's modifiers (an input added before 2.7.16 had none).
    [RelayCommand]
    private async Task TakeMainModifiersAsync(ExtraBindRow? row)
    {
        if (row == null || !await GiveMainModifiersAsync(row))
            return;
        await RefreshBindsAndModifiersAfterChangeAsync();
        StatusText = T("Input {0} of '{1}' has the main input's modifiers now. Ctrl+Z undoes it.", row.Number, row.Relation);
    }

    private async Task<bool> GiveMainModifiersAsync(ExtraBindRow row)
    {
        EngineCommandResult? result = await RunEngineAsync(
            ["binds", "extra", "set", row.Relation, row.Number.ToString(System.Globalization.CultureInfo.InvariantCulture), "--copy-modifiers", "true"],
            includeProfile: true, mutatesProfile: true, busyLabel: N("Adding modifier..."));
        return result?.ExitCode == 0;
    }

    [RelayCommand]
    private async Task MakeExtraBindMainAsync(ExtraBindRow? row)
    {
        if (row == null)
            return;
        EngineCommandResult? result = await RunEngineAsync(["binds", "extra", "move", row.Relation, row.Number.ToString(System.Globalization.CultureInfo.InvariantCulture), "--to", "1"],
            includeProfile: true, mutatesProfile: true, busyLabel: N("Changing the main input..."));
        if (result?.ExitCode != 0)
            return;
        await RefreshBindsAndModifiersAfterChangeAsync();
        await ShowBindAsync(row.Relation);
        StatusText = T("Input {0} of '{1}' is the main input now.", row.Number, row.Relation);
    }

    [RelayCommand]
    private void RefreshCopyDevices() => RebuildCopyDeviceChoices();

    // Preview: what would be copied (engine devices copy-to --dry-run); nothing changes.
    [RelayCommand]
    private async Task PreviewCopyToDeviceAsync()
    {
        if (CopyFromDevice == null || CopyToDevice == null)
        {
            StatusText = T("Pick both devices first.");
            return;
        }
        EngineCommandResult? result = await RunEngineAsync(["devices", "copy-to", CopyFromDevice.Device, CopyToDevice.Device, "--dry-run"],
            includeProfile: true, mutatesProfile: false, busyLabel: N("Comparing the two devices..."), forceText: true);
        if (result?.ExitCode != 0)
        {
            CopyDevicePreview = string.Empty;
            return;
        }
        copyDevicePreviewKey = CopyKey();
        IsCopyDeviceOpen = true;
        CopyDevicePreview = JoyPro.Gui.Localization.Loc.TranslateLines((result.StandardOutput ?? string.Empty).Trim());
    }

    // Copy: one engine call, one profile version (Ctrl+Z undoes it).
    [RelayCommand]
    private async Task ApplyCopyToDeviceAsync()
    {
        if (!CanApplyCopyDevice || CopyFromDevice == null || CopyToDevice == null)
            return;
        string from = CopyFromDevice.Device, to = CopyToDevice.Device;
        EngineCommandResult? result = await RunEngineAsync(["devices", "copy-to", from, to],
            includeProfile: true, mutatesProfile: true, busyLabel: N("Copying binds to another device..."), historyNote: N("Copy to another device"));
        if (result?.ExitCode != 0)
            return;
        CopyDevicePreview = string.Empty;
        copyDevicePreviewKey = string.Empty;
        await RefreshBindsAndModifiersAfterChangeAsync();
        StatusText = T("Copied the binds of {0} to {1}. Ctrl+Z undoes it.", DisplayText.ShortDevice(from), DisplayText.ShortDevice(to));
    }
}
