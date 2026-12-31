using System;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using JoyPro.DeviceReference;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;

namespace JoyPro.Gui.ViewModels;

// "Device wrongly detected" on the device cards (Start, Settings > Devices) and the Layout page's Model menu
// (Services/WrongDetection.cs): the user picks the real device; JoyPro remembers it and shows the device again.
public sealed partial class MainWindowViewModel
{
    // The question for one device, with what Windows reported (the last "hud devices" answer) and JoyPro's guess.
    internal WrongDetectionViewModel WrongDetectionFor(string device, string guessedId, string guessedName, string where)
    {
        HudDeviceInfo? info = lastHudDevices.FirstOrDefault(d => SameDevice(d.Device, device));
        return new WrongDetectionViewModel(device, info?.VidPid ?? string.Empty, info?.Name ?? string.Empty, info?.Axes.Count ?? 0, info?.Buttons ?? 0, info?.Hats ?? 0,
            info?.Axes, guessedId, guessedName, where);
    }

    [RelayCommand]
    private async Task ReportWrongDeviceCardAsync(DeviceCardItem? card)
    {
        if (card == null || card.Device.Length == 0)
            return;
        WrongDetectionViewModel question = WrongDetectionFor(card.Device, card.ModelId, card.ModelName.Length > 0 ? card.ModelName : card.Model, "device card");
        if (!await WrongDetectionDialog.AskAsync(question))
            return;
        StatusText = question.Reported ? T("JoyPro now treats '{0}' as {1}. A report for the device list is kept.", card.Title, question.Selected?.Name ?? string.Empty)
            : T("Always this grip on the {0}:", card.Title) + " " + (question.Selected?.Name ?? string.Empty);
        await LoadDeviceCardsAsync();
    }

    [RelayCommand]
    private async Task ReportWrongDeviceLayoutAsync(LayoutSuggestionItem? item)
    {
        item ??= SelectedLayoutSuggestion;
        string device = (item?.Device ?? string.Empty).Trim();
        if (device.Length == 0)
            return;
        RefDevice? shown = deviceReference?.Model;
        WrongDetectionViewModel question = WrongDetectionFor(device, shown?.Id ?? string.Empty, shown?.Name ?? string.Empty, "layout page");
        if (!modelChoiceUndo.ContainsKey(device))
            modelChoiceUndo[device] = DeviceReferenceService.ChoiceOf(device);
        if (!await WrongDetectionDialog.AskAsync(question))
            return;
        CanUndoModelChoice = true;
        await ShowDeviceReferenceForAsync(device);
        if (lastHudDevices.Count > 0)
            _ = RebuildDeviceCardsAsync();
        StatusText = question.Reported ? T("JoyPro now treats '{0}' as {1}. A report for the device list is kept.", item?.DisplayName ?? device, question.Selected?.Name ?? string.Empty)
            : T("Always this grip on the {0}:", item?.DisplayName ?? device) + " " + (question.Selected?.Name ?? string.Empty);
    }
}
