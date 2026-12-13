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
        vm.MainWindowActivateRequested += OnMainWindowActivateRequested;
        ApplyUiModeClasses(vm);
    }

    private void DetachUiModes(MainWindowViewModel vm)
    {
        vm.UiModesChanged -= OnUiModesChanged;
        vm.RelationWindowRequested -= OnRelationWindowRequested;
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

    private void OnMainWindowActivateRequested(object? sender, EventArgs e)
    {
        if (!IsVisible)
            return;
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        Activate();
    }
}
