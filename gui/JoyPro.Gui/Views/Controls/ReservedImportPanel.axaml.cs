using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using JoyPro.Gui.ViewModels;

namespace JoyPro.Gui.Views.Controls;

public partial class ReservedImportPanel : UserControl
{
    public ReservedImportPanel() => InitializeComponent();

    private async void ChooseFileClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage)
            return;
        string program = vm.ReservedImportProgram;
        string pattern = program == "VoiceAttack" ? "*.dat" : "*.json";
        IReadOnlyList<IStorageFile> files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = T("The button file of {0}", program),
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(program + " (" + pattern + ")") { Patterns = [pattern] }, FilePickerFileTypes.All]
        });
        string? path = files.FirstOrDefault()?.TryGetLocalPath();
        if (path != null)
            await vm.ReadReservedImportAsync(program, path);
    }
}
