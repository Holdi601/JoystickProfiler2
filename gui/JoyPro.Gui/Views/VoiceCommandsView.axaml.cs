using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using JoyPro.Gui.ViewModels;

namespace JoyPro.Gui.Views;

// The Voice commands page (VoiceCommandsView.axaml; its view model is the main window's, MainWindowViewModel.VoiceCommands.cs).
public partial class VoiceCommandsView : UserControl
{
    public VoiceCommandsView() => InitializeComponent();

    private async void ChooseFileClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage)
            return;
        IReadOnlyList<IStorageFile> files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = T("The commands of VoiceAttack"),
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("VoiceAttack (*.vap, *.dat)") { Patterns = ["*.vap", "*.dat"] }, FilePickerFileTypes.All]
        });
        string? path = files.FirstOrDefault()?.TryGetLocalPath();
        if (path != null)
            await vm.ReadVoiceBackFromAsync(path);
    }
}
