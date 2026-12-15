using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace JoyPro.Gui.ViewModels;

// The check in a window of its own (2.7.12, a tester's wish: "Check from the menu bar in a separate window, to resolve
// the results without changing between screens, like the relation windows"). The window shows the same problems panel
// as the Export page (Views/Controls/CheckProblemsPanel.axaml) on this view model, so a fix there is a fix here; the
// main window stays free for the relation a card opens. One window: asked again, it comes to the front.
public partial class MainWindowViewModel
{
    // Settings > Simpler views: the Check button of the bottom bar shows its results in the window (remembered).
    [ObservableProperty]
    private bool checkInOwnWindow;

    // Set by the window (shown / closed): the Export page then says where the results are.
    [ObservableProperty]
    private bool isCheckWindowOpen;

    public event EventHandler? CheckWindowRequested;

    partial void OnCheckInOwnWindowChanged(bool value) => SaveUiSettings();

    // The bottom bar's Check: the check, then (with Check in its own window on) the window.
    [RelayCommand]
    private async Task RunCheckAsync()
    {
        await ValidateProfileAsync();
        if (CheckInOwnWindow)
            CheckWindowRequested?.Invoke(this, EventArgs.Empty);
    }

    // "Own window" next to the check's results: a fresh check, then the window.
    [RelayCommand]
    private async Task OpenCheckWindowAsync()
    {
        await ValidateProfileAsync();
        CheckWindowRequested?.Invoke(this, EventArgs.Empty);
    }
}
