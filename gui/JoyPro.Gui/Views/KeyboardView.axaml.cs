using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using JoyPro.Gui.ViewModels;

namespace JoyPro.Gui.Views;

// The keyboard and the mouse of the Layout page (ViewModels/KeyboardViewModel.cs).
public partial class KeyboardView : UserControl
{
    public KeyboardView()
    {
        InitializeComponent();
        SizeChanged += (_, _) => FitHeight();
        KeyboardKeyPanel.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty)
                FitHeight();
        };
    }

    // In a low window the keyboard keeps the room: a lower panel, and no legend while a key is picked.
    private void FitHeight()
    {
        bool low = Bounds.Height is > 0 and < 600;
        KeyboardKeyPanel.Height = !low ? 216 : Bounds.Height < 420 ? 160 : 178;
        KeyboardLegend.IsVisible = !(low && KeyboardKeyPanel.IsVisible);
    }

    private async void SavePictureClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || TopLevel.GetTopLevel(this) is not { } top)
            return;
        IStorageFile? file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = T("Save picture"),
            SuggestedFileName = vm.KeyboardPictureHeading().Replace(" · ", " - ").Replace(':', ' ').Replace('/', '-'),
            DefaultExtension = "png",
            FileTypeChoices = [FilePickerFileTypes.ImagePng]
        });
        string? path = file?.TryGetLocalPath();
        if (path != null)
            vm.SaveKeyboardPicture(path, ActualThemeVariant == ThemeVariant.Dark);
    }
}
