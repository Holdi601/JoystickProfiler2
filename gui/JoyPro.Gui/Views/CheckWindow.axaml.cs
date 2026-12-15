using Avalonia.Controls;
using JoyPro.Gui.ViewModels;

namespace JoyPro.Gui.Views;

// The check in a window of its own (ViewModels/MainWindowViewModel.CheckWindow.cs). Not owned by the main window, like
// the relation windows: it can sit on a second monitor while the main window shows the relation a card opens.
public partial class CheckWindow : Window
{
    public CheckWindow()
    {
        InitializeComponent();
        Opened += (_, _) =>
        {
            if (DataContext is MainWindowViewModel vm)
                vm.IsCheckWindowOpen = true;
        };
        Closed += (_, _) =>
        {
            if (DataContext is MainWindowViewModel vm)
                vm.IsCheckWindowOpen = false;
        };
    }
}
