using System;
using System.Threading.Tasks;
using JoyPro.Gui.ViewModels;

namespace JoyPro.Gui.Services;

// Shows the "Device wrongly detected" window (Views/WrongDetectionWindow) over the active JoyPro window. The main window
// sets the presenter; tests set their own. True = the user picked a device (remembered, report queued).
public static class WrongDetectionDialog
{
    public static Func<WrongDetectionViewModel, Task<bool>>? Presenter { get; set; }

    // (only on the UI thread with a shown window: never from a background run or a test without windows)
    public static Task<bool> AskAsync(WrongDetectionViewModel model) =>
        Presenter != null && Avalonia.Threading.Dispatcher.UIThread.CheckAccess() ? Presenter(model) : Task.FromResult(false);
}
