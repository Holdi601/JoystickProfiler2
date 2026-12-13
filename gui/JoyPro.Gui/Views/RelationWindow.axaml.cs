using System;
using Avalonia.Controls;
using Avalonia.Threading;
using JoyPro.Gui.ViewModels;

namespace JoyPro.Gui.Views;

// A relation's own window (JoyPro 1 relation windows, ViewModels/RelationWindowViewModel.cs). Not owned by the main
// window: several can be open next to it and the main window stays usable. The view model closes it (relation deleted,
// profile closed) or brings it to the front (the same relation opened again).
public partial class RelationWindow : Window
{
    private RelationWindowViewModel? model;

    public RelationWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach(DataContext as RelationWindowViewModel);
        Closed += (_, _) =>
        {
            RelationWindowViewModel? closing = model;
            Attach(null);
            closing?.OnWindowClosed();
        };
    }

    private void Attach(RelationWindowViewModel? next)
    {
        if (model != null)
        {
            model.CloseRequested -= OnCloseRequested;
            model.ActivateRequested -= OnActivateRequested;
            model.SearchFocusRequested -= OnSearchFocusRequested;
            model.Owner.UiModesChanged -= OnUiModesChanged;
        }
        model = next;
        if (model != null)
        {
            model.CloseRequested += OnCloseRequested;
            model.ActivateRequested += OnActivateRequested;
            model.SearchFocusRequested += OnSearchFocusRequested;
            model.Owner.UiModesChanged += OnUiModesChanged;
            OnUiModesChanged(null, EventArgs.Empty);
        }
    }

    // Minimalist mode: the same class as the main window (Styles/UiModeStyles.axaml).
    private void OnUiModesChanged(object? sender, EventArgs e)
    {
        if (model == null)
            return;
        RelationWindowGrid.Classes.Set("minimalist", model.Owner.MinimalistMode);
        model.Minimalist = model.Owner.MinimalistMode;
    }

    private void OnCloseRequested(object? sender, EventArgs e) => Dispatcher.UIThread.Post(Close);

    private void OnActivateRequested(object? sender, EventArgs e)
    {
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        if (IsVisible)
            Activate();
    }

    private void OnSearchFocusRequested(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(() => RelationSearchBox.Focus(), DispatcherPriority.Loaded);

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        RelationSearchBox.KeyDown += (_, args) =>
        {
            if (args.Key == Avalonia.Input.Key.Enter && model != null)
            {
                args.Handled = true;
                model.SearchCommand.Execute(null);
            }
        };
    }
}
