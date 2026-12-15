using System;
using Avalonia.Controls;
using JoyPro.Gui.ViewModels;

namespace JoyPro.Gui.Views;

// Settings > Simpler views (ViewModels/MainWindowViewModel.UiModes.cs): the window's classes "minimalist" and "jp1"
// (Styles/UiModeStyles.axaml) and the relation windows of the JoyPro 1 mode (Views/RelationWindow.axaml).
public partial class MainWindow
{
    private void AttachUiModes(MainWindowViewModel vm)
    {
        vm.UiModesChanged += OnUiModesChanged;
        vm.RelationWindowRequested += OnRelationWindowRequested;
        vm.CheckWindowRequested += OnCheckWindowRequested;
        vm.MainWindowActivateRequested += OnMainWindowActivateRequested;
        ApplyUiModeClasses(vm);
    }

    private void DetachUiModes(MainWindowViewModel vm)
    {
        vm.UiModesChanged -= OnUiModesChanged;
        vm.RelationWindowRequested -= OnRelationWindowRequested;
        vm.CheckWindowRequested -= OnCheckWindowRequested;
        vm.MainWindowActivateRequested -= OnMainWindowActivateRequested;
    }

    private void OnUiModesChanged(object? sender, EventArgs e)
    {
        if (sender is MainWindowViewModel vm)
            ApplyUiModeClasses(vm);
    }

    private void ApplyUiModeClasses(MainWindowViewModel vm)
    {
        // On the window's content (an offscreen render moves the content into its own root, the class goes along).
        PageRoot.Classes.Set("minimalist", vm.MinimalistMode);
        PageRoot.Classes.Set("jp1", vm.RelationWindowsMode);
    }

    // A relation's own window: next to the main window, not owned (several stay open, the main window stays usable).
    // Only while this window is shown (an offscreen render or a test opens none).
    private void OnRelationWindowRequested(object? sender, RelationWindowViewModel relation)
    {
        if (!IsVisible)
            return;
        RelationWindow window = new() { DataContext = relation };
        WindowFit.ToScreen(window, this);
        window.Show();
    }

    // The check in a window of its own (one): shown next to the main window, or brought to the front.
    private CheckWindow? checkWindow;

    private void OnCheckWindowRequested(object? sender, EventArgs e)
    {
        if (!IsVisible || sender is not MainWindowViewModel vm)
            return;
        if (checkWindow != null)
        {
            if (checkWindow.WindowState == WindowState.Minimized)
                checkWindow.WindowState = WindowState.Normal;
            checkWindow.Activate();
            return;
        }
        checkWindow = new CheckWindow { DataContext = vm };
        checkWindow.Closed += (_, _) => checkWindow = null;
        WindowFit.ToScreen(checkWindow, this);
        checkWindow.Show();
    }

    private void OnMainWindowActivateRequested(object? sender, EventArgs e)
    {
        if (!IsVisible)
            return;
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        Activate();
    }
}
