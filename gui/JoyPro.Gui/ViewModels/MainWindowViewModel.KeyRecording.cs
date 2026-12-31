using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using JoyPro.Engine;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;

namespace JoyPro.Gui.ViewModels;

// Record with the keyboard and the mouse as well as the devices (docs/keyboard-and-mouse.md "Record"): a switch next to
// the Record button, off until the user ticks it. Keys count by their place on the keyboard; typing in a text box and the
// clicks on JoyPro's own buttons never count (the left and right button and the wheel only over the mouse field that shows
// while recording).
public sealed partial class MainWindowViewModel
{
    [ObservableProperty]
    private bool recordKeysAndMouse;

    // The mouse field is under the pointer (set by the window).
    internal bool IsPointerOnRecordPad { get; set; }

    // A recording that takes keys is running: the window keeps them from its buttons and shortcuts.
    [ObservableProperty]
    private bool isRecordingKeys;

    // The recording also takes the mouse: the mouse field shows.
    [ObservableProperty]
    private bool isRecordingMouse;

    partial void OnRecordKeysAndMouseChanged(bool value)
    {
        if (!loadingUiSettings)
            SaveUiSettings();
    }

    // Keys count while JoyPro has the focus and no text box does.
    internal bool RecordedKeysCount() => IsMainWindowActive && !IsTextInputFocused;

    internal bool RecordedMouseCounts(string button) =>
        button is "MOUSE_BTN1" or "MOUSE_BTN2" or "MOUSE_WHEEL_UP" or "MOUSE_WHEEL_DOWN" ? IsPointerOnRecordPad : IsMainWindowActive;

    private void BeginKeyRecording(bool axisMode, bool keys, bool mouse)
    {
        IsPointerOnRecordPad = false;
        IsRecordingKeys = keys && !axisMode;
        IsRecordingMouse = mouse && !axisMode;
    }

    private void EndKeyRecording()
    {
        IsRecordingKeys = false;
        IsRecordingMouse = false;
        IsPointerOnRecordPad = false;
    }

    // A modifier key as the engine's "--modifier" takes it: the one of the profile on that key, else a new one named
    // like the key.
    private string ModifierOptionFor(string key)
    {
        string known = ModifierItems.FirstOrDefault(m => DeviceKinds.IsKeyboard(m.PrimaryDevice) && KeyboardKeyNames.SameKey(m.PrimaryInput, key))?.Name ?? string.Empty;
        return known.Length > 0 ? known : string.Join("\u00A7", key, DeviceKinds.Keyboard, key, "False");
    }

    // The relation's modifiers that are buttons of a device, by name.
    private IEnumerable<string> StickModifiersOf(string relation)
    {
        BindListItem? bind = allBinds.FirstOrDefault(b => string.Equals(b.RelationName, relation, StringComparison.OrdinalIgnoreCase));
        return (bind?.ModifierList ?? []).Where(name =>
            ModifierItems.FirstOrDefault(m => string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase)) is { } item && DeviceKinds.IsJoystick(item.PrimaryDevice));
    }

    // "LCtrl + G", and what the Windows layout prints on the key where that is another character: "Y (\"Z\")".
    internal static string RecordedInputText(string device, string input, IReadOnlyList<string> modifiers)
    {
        string text = string.Join(" + ", modifiers.Append(input));
        string label = DeviceKinds.IsKeyboard(device) && OperatingSystem.IsWindows() ? KeyPlaces.LabelOf(input) : string.Empty;
        return label.Length > 0 && !string.Equals(label, input, StringComparison.OrdinalIgnoreCase) ? text + " (" + T("on your keyboard: {0}", label) + ")" : text;
    }

    // The modifier options of "binds set" for a recorded key or mouse button: the held keys are the whole combination; a
    // modifier that is a button of a stick stays.
    private List<string> RecordedModifierArgs(JoystickCaptureService.CaptureResult capture, string relation)
    {
        if (!DeviceKinds.IsKeyOrMouse(capture.Device))
            return [];
        List<string> args = [];
        foreach (string reformer in StickModifiersOf(relation).Concat(capture.Modifiers.Select(ModifierOptionFor)))
            args.AddRange(["--modifier", reformer]);
        return args.Count > 0 ? args : ["--clear-modifiers"];
    }
}
