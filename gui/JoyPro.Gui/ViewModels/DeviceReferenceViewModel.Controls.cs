using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JoyPro.DeviceReference;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;

namespace JoyPro.Gui.ViewModels;

// A control another input can be put on: one that waits for its input ("COMM 1 channel knob"), or a part as a whole.
public sealed record InputTarget(string Title, string Part, RefControl? Waiting)
{
    public override string ToString() => Title;
}

// The input of the selected legend row on the right control (issue #50): a control of its own, another control, or off its
// control. Saved at once as the user's definition of the device, like a hat's press (MapPress); "Reset to default..."
// brings JoyPro's controls back.
public sealed partial class DeviceReferenceViewModel
{
    public ObservableCollection<InputTarget> InputTargets { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(MoveInputCommand))]
    private InputTarget? selectedInputTarget;

    public bool HasSelectedInputRow => SelectedLegendRow != null && Model != null;

    // "JOY_BTN30 is on control 12".
    public string SelectedInputTitle => SelectedLegendRow is not { } row ? string.Empty
        : row.HasInput ? T("{0} is on control {1}", DeviceMarkerText.ShortLabel(row.Input), row.Badge) : T("{0} is on control {1}", row.Name, row.Badge);

    private void RefreshInputTargets()
    {
        SelectedInputTarget = null;
        InputTargets.Clear();
        if (Model != null && SelectedLegendRow is { HasInput: true } row && ControlOf(row) is { } control)
        {
            foreach (ReferenceMarker marker in Markers.Where(m => !m.Id.StartsWith(BoundPrefix, StringComparison.OrdinalIgnoreCase)))
            {
                List<RefControl> waiting = Model.AllControls.Where(c => c != control && c.Input.Length == 0 && IsOn(c, marker.Id)).ToList();
                foreach (RefControl c in waiting)
                    InputTargets.Add(new InputTarget(marker.Badge + "  " + DeviceVocabulary.Describe(c.Control, c.Label), marker.Id, c));
                if (waiting.Count == 0 && marker != row.Marker)
                    InputTargets.Add(new InputTarget(marker.Badge + "  " + marker.Name, marker.Id, null));
            }
        }
        OnPropertyChanged(nameof(HasSelectedInputRow));
        OnPropertyChanged(nameof(SelectedInputTitle));
        SeparateInputCommand.NotifyCanExecuteChanged();
        ReleaseInputCommand.NotifyCanExecuteChanged();
        MoveInputCommand.NotifyCanExecuteChanged();
    }

    private static bool IsOn(RefControl control, string part) => string.Equals(DeviceVocabulary.ElementOf(control.Control), part, StringComparison.OrdinalIgnoreCase);

    // The definition's entry of a legend row (null: the row is of the base the grip sits on).
    private RefControl? ControlOf(ReferenceLegendRow row)
    {
        if (Model == null)
            return null;
        if (row.HasInput)
            return Model.AllControls.FirstOrDefault(c => string.Equals(c.Input, row.Input, StringComparison.OrdinalIgnoreCase));
        int index = Legend.Where(r => r.Marker == row.Marker && !r.HasInput && r.Control == row.Control).ToList().IndexOf(row);
        return Model.AllControls.Where(c => c.Input.Length == 0 && c.Control == row.Control).Skip(Math.Max(0, index)).FirstOrDefault();
    }

    private bool CanSeparateInput() => SelectedLegendRow is { } row && Legend.Count(r => r.Marker == row.Marker) > 1 && ControlOf(row) != null;

    // The input leaves the control it shares and gets a number of its own.
    [RelayCommand(CanExecute = nameof(CanSeparateInput))]
    private void SeparateInput()
    {
        if (Model == null || SelectedLegendRow is not { } row || ControlOf(row) is not { } control)
            return;
        string name = row.Name;
        bool axis = row.HasInput ? DeviceVocabulary.InputKind(row.Input) == "axis" : control.Type == "analog";
        string family = control.Control.Split('.')[0].ToLowerInvariant();
        string prefix = axis ? "panel.axis." : (family is "stick" or "throttle" ? family : "panel") + ".button.";
        int last = Model.AllControls.Select(c => Regex.Match(c.Control, "^" + Regex.Escape(prefix) + @"(\d+)", RegexOptions.IgnoreCase))
            .Where(m => m.Success).Select(m => int.Parse(m.Groups[1].Value)).DefaultIfEmpty(0).Max();
        control.Control = prefix + (last + 1);
        control.Label = name;
        SaveControls(row.Input, control);
        Status = T("\"{0}\" has a control of its own now. Drag it to its place on the picture.", name);
    }

    private bool CanReleaseInput() => SelectedLegendRow is { HasInput: true } row && ControlOf(row) != null;

    // The control stays, without an input; a control nobody named goes with it.
    [RelayCommand(CanExecute = nameof(CanReleaseInput))]
    private void ReleaseInput()
    {
        if (Model == null || SelectedLegendRow is not { HasInput: true } row || ControlOf(row) is not { } control)
            return;
        string input = row.Input, name = row.Name;
        Release(control);
        ForgetName(input);
        SaveControls(string.Empty, control);
        Status = T("{0} is no longer on \"{1}\".", DeviceMarkerText.ShortLabel(input), name);
    }

    private bool CanMoveInput() => SelectedInputTarget != null && SelectedLegendRow is { HasInput: true };

    // The input goes to another control: to the entry that waits for one, else beside the inputs the part has.
    [RelayCommand(CanExecute = nameof(CanMoveInput))]
    private void MoveInput()
    {
        if (Model == null || SelectedInputTarget is not { } target || SelectedLegendRow is not { HasInput: true } row || ControlOf(row) is not { } control)
            return;
        string input = row.Input;
        RefControl moved = control;
        if (target.Waiting != null)
        {
            Release(control);
            ForgetName(input);
            target.Waiting.Input = input.ToUpperInvariant();
            moved = target.Waiting;
        }
        else
        {
            control.Label = row.Name;
            control.Control = target.Part;
        }
        string title = target.Title;
        SaveControls(input, moved);
        Status = T("{0} is on \"{1}\" now.", DeviceMarkerText.ShortLabel(input), title);
    }

    private void Release(RefControl control)
    {
        if (control.Label.Trim().Length > 0 && !control.Control.StartsWith(BoundPrefix, StringComparison.OrdinalIgnoreCase))
        {
            control.Input = string.Empty;
            return;
        }
        Model!.Controls.Remove(control);
        Model.Axes.Remove(control);
    }

    // The user's name of an input belongs to the control it was on.
    private void ForgetName(string input)
    {
        if (Model == null || !legendTexts.TryGetValue(input, out DeviceReferenceService.LegendText? text) || text.Name.Length == 0)
            return;
        text.Name = string.Empty;
        if (text.Text.Length == 0)
            legendTexts.Remove(input);
        DeviceReferenceService.SaveLegendTexts(Model.Id, legendTexts);
    }

    // Saved as the user's definition, drawn again, and the changed row selected.
    private void SaveControls(string input, RefControl changed)
    {
        SaveOwnDefinition();
        RedrawKeepingPlaced();
        SetBindings(new Dictionary<string, string>(bindings, StringComparer.OrdinalIgnoreCase));
        SelectedLegendRow = (input.Length > 0 ? Legend.FirstOrDefault(r => string.Equals(r.Input, input, StringComparison.OrdinalIgnoreCase)) : null)
                            ?? Legend.FirstOrDefault(r => r.Control == changed.Control);
        RefreshInputTargets();
    }

    private void SaveOwnDefinition()
    {
        if (CurrentDefinition() is not { } definition)
            return;
        try
        {
            DeviceReferenceService.SaveUserDefinition(definition);
        }
        catch (Exception ex)
        {
            Status = T("Could not save your definition: {0}", UiErrors.Text(ex));
        }
    }
}
