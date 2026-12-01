using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;

namespace JoyPro.Gui.Views.Controls;

// The picture bar of one device (DevicePictureItem as DataContext): download the original picture, use an own picture,
// switch back to JoyPro's drawing. The file picker is the only thing the view does; the rest is Services/DevicePictures.
public partial class DevicePictureBar : UserControl
{
    public static readonly StyledProperty<bool> ShowNameProperty = AvaloniaProperty.Register<DevicePictureBar, bool>(nameof(ShowName));

    public static readonly StyledProperty<bool> CompactProperty = AvaloniaProperty.Register<DevicePictureBar, bool>(nameof(Compact));

    private static readonly FilePickerFileType OwnPictures = new(T("Pictures")) { Patterns = DevicePictures.OwnPictureExtensions.Select(e => "*" + e).ToArray() };

    public DevicePictureBar()
    {
        InitializeComponent();
    }

    // The device's name in the first line (a list of several devices); off where the page names the device already.
    public bool ShowName
    {
        get => GetValue(ShowNameProperty);
        set => SetValue(ShowNameProperty, value);
    }

    // Without the state line (small places: the device cards, the layout window).
    public bool Compact
    {
        get => GetValue(CompactProperty);
        set => SetValue(CompactProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ShowNameProperty)
            PictureBarName.IsVisible = ShowName;
        else if (change.Property == CompactProperty)
            PictureBarState.IsVisible = !Compact;
    }

    private async void UseOwnPictureClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not DevicePictureItem item || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage)
            return;
        IReadOnlyList<IStorageFile> files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = T("Your photo of {0}", item.Name),
            AllowMultiple = false,
            FileTypeFilter = [OwnPictures]
        });
        string? path = files.FirstOrDefault()?.TryGetLocalPath();
        if (path != null)
            DevicePictures.UseOwnPicture(item, path);
    }
}
