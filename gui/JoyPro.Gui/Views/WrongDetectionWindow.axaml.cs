using Avalonia.Controls;
using Avalonia.Interactivity;
using JoyPro.Gui.ViewModels;

namespace JoyPro.Gui.Views;

// "Device wrongly detected": closes with true after the pick was remembered and the report queued.
public partial class WrongDetectionWindow : Window
{
    public WrongDetectionWindow()
    {
        InitializeComponent();
    }

    private void ConfirmClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is WrongDetectionViewModel vm && vm.Confirm())
            Close(true);
    }

    private void CancelClicked(object? sender, RoutedEventArgs e) => Close(false);
}
