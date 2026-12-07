using Avalonia.Controls;
using Avalonia.Interactivity;
using JoyPro.Gui.ViewModels;

namespace JoyPro.Gui.Views;

// Expand my relations (MainWindowViewModel.ExpandRelations.cs). Nothing changes before Apply; after it the window
// stays open with the export of the target's game.
public partial class ExpandRelationsWindow : Window
{
    public ExpandRelationsWindow()
    {
        InitializeComponent();
    }

    private void CloseClicked(object? sender, RoutedEventArgs e) => Close();

    private async void ApplyClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
            await vm.ApplyExpandPlanAsync();
    }
}
