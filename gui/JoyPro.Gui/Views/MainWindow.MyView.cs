using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using JoyPro.Gui.ViewModels;
using JoyPro.Gui.Views.Controls;

namespace JoyPro.Gui.Views;

// Settings > My view: the window puts the user's own view on (ViewArranger) and wires the mode that changes it
// (ViewEditLayer), its keys and the files.
public partial class MainWindow
{
    private static FilePickerFileType ViewFileType => new(T("JoyPro view")) { Patterns = ["*.joypro-view"] };

    private ViewArranger? arranger;

    internal ViewArranger Arranger => arranger ??= new ViewArranger(RootLayoutGrid);

    private void AttachMyView(MainWindowViewModel vm)
    {
        vm.ViewChangesChanged += OnViewChangesChanged;
        ViewEditLayer.Attach(RootLayoutGrid, Arranger, vm);
        OnViewChangesChanged(vm, EventArgs.Empty);
    }

    private void DetachMyView(MainWindowViewModel vm)
    {
        vm.ViewChangesChanged -= OnViewChangesChanged;
        ViewEditLayer.Detach();
        arranger?.Detach();
    }

    private void OnViewChangesChanged(object? sender, EventArgs e)
    {
        if (sender is not MainWindowViewModel vm)
            return;
        Arranger.Apply(vm.ViewChanges, vm.IsViewEditing);
        vm.SetMissingViewChanges(Arranger.Missing);
        ViewEditLayer.ViewApplied();
    }

    // Esc, Delete, Ctrl+Z and Ctrl+Y while the view is changed (before the pages see them).
    private bool HandleViewEditKey(MainWindowViewModel vm, KeyEventArgs e)
    {
        if (!vm.IsViewEditing)
            return false;
        if (e.Key == Key.Escape)
        {
            if (!ViewEditLayer.ClearChoice())
                vm.EndViewEditingCommand.Execute(null);
        }
        else if (e.Key == Key.Delete)
            ViewEditLayer.HideChosen();
        else if (e.Key == Key.Z && e.KeyModifiers == KeyModifiers.Control)
            vm.UndoViewChangeCommand.Execute(null);
        else if (e.Key == Key.Y && e.KeyModifiers == KeyModifiers.Control)
            vm.RedoViewChangeCommand.Execute(null);
        else
            return false;
        e.Handled = true;
        return true;
    }

    private async void ExportViewClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm)
            return;
        IStorageFile? file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = T("Export my view"),
            SuggestedFileName = T("My view"),
            DefaultExtension = "joypro-view",
            FileTypeChoices = [ViewFileType]
        });
        if (file?.TryGetLocalPath() is { } path)
            vm.ExportMyView(path);
    }

    private async void ImportViewClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm)
            return;
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = T("Import a view"),
            AllowMultiple = false,
            FileTypeFilter = [ViewFileType]
        });
        if (files.FirstOrDefault()?.TryGetLocalPath() is { } path)
            vm.ImportMyView(path);
    }
}
