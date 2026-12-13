using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using JoyPro.Gui.Models;


namespace JoyPro.Gui.ViewModels;

public sealed partial class MainWindowViewModel
{
    // Frees the physical input of the selected bind in every relation that uses it (engine binds unbind).
    [RelayCommand]
    private async Task UnbindSelectedInputAsync()
    {
        if (SelectedBind == null || !SelectedBind.HasBind || string.IsNullOrWhiteSpace(SelectedBind.Input))
        {
            StatusText = T("Select a bind that has an input first.");
            return;
        }

        UnbindTarget = string.Empty;
        UnbindDevice = SelectedBind.Device;
        UnbindInput = SelectedBind.Input;
        UnbindGame = string.Empty;
        UnbindAll = true;
        await UnbindInputAsync();
    }

    // "JOY_BTN5 on Warthog Stick" of a relation's bind, or "(none)" (the questions before Clear / Unbind name it).
    internal string BoundInputText(string relation)
    {
        BindListItem? row = Binds.FirstOrDefault(b => string.Equals(b.RelationName, relation, StringComparison.OrdinalIgnoreCase));
        if (row == null || !row.HasInput)
            return T("(none)");
        return row.Device.Length > 0 ? T("{0} on {1}", row.InputLabel, DeviceLabelForStatus(row.Device)) : row.InputLabel;
    }

    // The input the Unbind form (or "Unbind selected input") frees, for its question.
    private string UnbindQuestionText(string target)
    {
        string input = string.IsNullOrWhiteSpace(UnbindInput) ? target : DisplayText.Input(UnbindInput.Trim());
        return string.IsNullOrWhiteSpace(UnbindDevice) ? input : T("{0} on {1}", input, DeviceLabelForStatus(UnbindDevice));
    }

    // Which relations lose their bind: the rows of the binds list on that input (all of them with "--all").
    private string UnbindMessage()
    {
        List<string> relations = string.IsNullOrWhiteSpace(UnbindInput) ? [] : Binds
            .Where(b => b.HasBind && string.Equals(b.Input, UnbindInput.Trim(), StringComparison.OrdinalIgnoreCase) &&
                        (string.IsNullOrWhiteSpace(UnbindDevice) || string.Equals(b.Device, UnbindDevice.Trim(), StringComparison.OrdinalIgnoreCase)))
            .Select(b => b.RelationName).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        string who = relations.Count == 0 ? string.Empty
            : relations.Count <= 5 ? T("It comes off: {0}.", string.Join(", ", relations))
            : T("It comes off {0} relations: {1} ...", relations.Count, string.Join(", ", relations.Take(5)));
        return (who.Length > 0 ? who + " " : string.Empty) + T("The relations stay; only the bind goes. Ctrl+Z undoes it.");
    }
}

