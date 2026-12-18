using Avalonia.Controls;

namespace JoyPro.Gui.Views;

// The Reports page (ReportsView.axaml; its view model is the main window's, MainWindowViewModel.Reports.cs).
public partial class ReportsView : UserControl
{
    public ReportsView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is ViewModels.MainWindowViewModel vm)
            {
                vm.ProblemDescriptionFocusRequested -= FocusDescription;
                vm.ProblemDescriptionFocusRequested += FocusDescription;
            }
        };
    }

    private void FocusDescription()
    {
        ReportDescriptionBox.Focus();
        ReportDescriptionBox.CaretIndex = ReportDescriptionBox.Text?.Length ?? 0;
    }
}
