using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using JoyPro.Gui.ViewModels;

namespace JoyPro.Gui.Views;

// Yes/no before an action that changes game files or the profile. A dangerous action shows a warning symbol and its
// button is not the default (Enter does not confirm it); Escape or closing the window cancels.
public partial class ConfirmWindow : Window
{
    public ConfirmWindow()
    {
        InitializeComponent();
    }

    private readonly ConfirmRequest? request;

    public ConfirmWindow(ConfirmRequest request) : this()
    {
        this.request = request;
        DontAskAgainBox.IsVisible = request.DontAskKey.Length > 0;
        Title = T("JoyPro2 - {0}", request.Title);
        TitleText.Text = request.Title;
        MessageText.Text = request.Message;
        ConfirmButton.Content = request.ConfirmLabel;
        ConfirmButton.IsDefault = !request.IsDanger;
        if (request.SecondaryLabel.Length > 0)
        {
            // The action stays the accent (and default) button; the other way is a plain one.
            SecondaryButton.Content = request.SecondaryLabel;
            SecondaryButton.IsVisible = true;
            SecondaryButton.Classes.Remove("accent");
            Grid.SetRow(ConfirmButtons, 1);
            Grid.SetColumn(ConfirmButtons, 0);
            Grid.SetColumnSpan(ConfirmButtons, 2);
            Width = 600;
            if (request.SecondaryIsPrimary)
            {
                // The recommended way ("Import first") is the accent and default button and comes first; the action
                // ("Export anyway") is a plain button that Enter does not press.
                SecondaryButton.Classes.Add("accent");
                SecondaryButton.IsDefault = true;
                ConfirmButton.Classes.Remove("accent");
                ConfirmButton.IsDefault = false;
                ConfirmButtons.Children.Move(ConfirmButtons.Children.IndexOf(SecondaryButton), 0);
                if (this.TryFindResource("Icon.Import", out object? import))
                    SecondaryButton.Tag = import;
                if (this.TryFindResource("Icon.Export", out object? export))
                    ConfirmButton.Tag = export;
            }
        }
        if (request.ThirdLabel.Length > 0)
        {
            ThirdButton.Content = request.ThirdLabel;
            ThirdButton.IsVisible = true;
            Grid.SetRow(ConfirmButtons, 1);
            Grid.SetColumn(ConfirmButtons, 0);
            Grid.SetColumnSpan(ConfirmButtons, 2);
            Width = 640;
        }
        if (request.CancelLabel.Length > 0)
            CancelButton.Content = request.CancelLabel;
        // A delete / remove / clear asks with the bin on its button (the x of Cancel only closes the question).
        if (request.IsDelete && this.TryFindResource("Icon.Delete", out object? bin))
        {
            ConfirmButton.Tag = bin;
            ConfirmButton.Classes.Remove("accent");
            ConfirmButton.Classes.Add("danger");
            DontAskAgainBox.IsVisible = false;
        }
        if (request.IsDanger && this.TryFindResource("Icon.Warning", out object? warning) && warning is Geometry geometry)
        {
            QuestionIcon.Data = geometry;
            QuestionIcon.Classes.Remove("info");
            QuestionIcon.Classes.Add("warn");
        }
    }

    private void ConfirmClicked(object? sender, RoutedEventArgs e)
    {
        if (request != null)
            request.DontAskAgain = DontAskAgainBox.IsChecked == true;
        Close(true);
    }

    private void SecondaryClicked(object? sender, RoutedEventArgs e)
    {
        if (request != null)
            request.SecondaryChosen = true;
        Close(true);
    }

    private void ThirdClicked(object? sender, RoutedEventArgs e)
    {
        if (request != null)
            request.ThirdChosen = true;
        Close(true);
    }

    private void CancelClicked(object? sender, RoutedEventArgs e) => Close(false);
}
