using System;
using System.IO;
using Avalonia;
using Avalonia.Platform.Storage;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using JoyPro.Gui.Models;
using JoyPro.Gui.ViewModels;

namespace JoyPro.Gui.Views;

// The Setup wizard's window (SetupWizardViewModel). The priority list takes drag and drop: an aircraft onto a row (it
// counts the same as the aircraft there) or onto "new row", a row onto another row (it takes its place).
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public partial class SetupWizardWindow : Window
{
    private const string DragFormat = "joypro-setup-priority";
    private object? dragItem;
    private Point dragStart;
    private ulong aircraftPress;

    public SetupWizardWindow()
    {
        InitializeComponent();
        AddHandler(PointerMovedEvent, OnPointerMoved, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(PointerReleasedEvent, (_, _) => dragItem = null, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
        // The review's drawing: Ctrl + mouse wheel zooms, the panel's size and the zoom size the picture.
        SheetScroll.AddHandler(PointerWheelChangedEvent, OnSheetWheel, RoutingStrategies.Tunnel);
        SheetScroll.SizeChanged += (_, _) =>
        {
            if (Wizard?.SheetZoomed == true)
                SizeSheet();
        };
    }

    private void OnSheetWheel(object? sender, PointerWheelEventArgs e)
    {
        if (Wizard is not { } wizard || (e.KeyModifiers & KeyModifiers.Control) == 0 || e.Delta.Y == 0)
            return;
        wizard.SheetZoom = Math.Clamp(wizard.SheetZoom * (e.Delta.Y > 0 ? 1.25 : 0.8), 1, SetupWizardViewModel.MaxSheetZoom);
        e.Handled = true;
    }

    // Zoom 1: the picture fits the panel by layout - no scroll bars, no size of its own, Stretch="Uniform" in the panel's
    // space - so the whole device and its labels are in view whatever the order of the layout passes (fix 2.7.6: the size
    // was set from the scroll viewer's SizeChanged; when that came before the panel had its size, or not at all, the sheet
    // stood at its own 1600 pixels: the stick cut off in the lower right, the zoom bar over a label). Above 1: that size
    // times the zoom inside scroll bars (the middle of what is seen stays in the middle).
    private void SizeSheet()
    {
        double zoom = Wizard?.SheetZoom ?? 1;
        if (zoom <= 1.001)
        {
            SheetScroll.HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled;
            SheetScroll.VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled;
            SheetPicture.Width = double.NaN;
            SheetPicture.Height = double.NaN;
            SheetScroll.Offset = default;
            return;
        }
        Size view = SheetScroll.Bounds.Size;
        if (view.Width <= 8 || view.Height <= 8)
            return;
        Size extent = SheetScroll.Extent;
        Vector offset = SheetScroll.Offset;
        double cx = extent.Width > 0 ? (offset.X + view.Width / 2) / extent.Width : 0.5;
        double cy = extent.Height > 0 ? (offset.Y + view.Height / 2) / extent.Height : 0.5;
        SheetScroll.HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto;
        SheetScroll.VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto;
        SheetPicture.Width = Math.Max(1, view.Width * zoom - 8);
        SheetPicture.Height = Math.Max(1, view.Height * zoom - 8);
        // (after the next layout pass: the extent of the new size)
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            Size grown = SheetScroll.Extent;
            SheetScroll.Offset = new Vector(Math.Max(0, cx * grown.Width - view.Width / 2), Math.Max(0, cy * grown.Height - view.Height / 2));
        }, Avalonia.Threading.DispatcherPriority.Background);
    }

    private void OnWizardPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SetupWizardViewModel.SheetZoom))
            SizeSheet();
    }

    private SetupWizardViewModel? Wizard => DataContext as SetupWizardViewModel;

    private SetupWizardViewModel? observed;

    // The quick path closes the window itself once its work is done ("Write to my game", "Set up the pretend controller").
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (observed != null)
        {
            observed.CloseRequested -= OnCloseRequested;
            observed.PropertyChanged -= OnWizardPropertyChanged;
        }
        observed = Wizard;
        if (observed != null)
        {
            observed.CloseRequested += OnCloseRequested;
            observed.PropertyChanged += OnWizardPropertyChanged;
        }
        SizeSheet();
    }

    private void OnCloseRequested() => Close();

    private void AircraftPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not SetupAircraftItem plane || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;
        dragItem = plane;
        dragStart = e.GetPosition(this);
        aircraftPress = e.Timestamp;
    }

    private void TierPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        // A press on an aircraft chip inside the row drags the aircraft, not the row.
        if (e.Timestamp == aircraftPress || (sender as Control)?.DataContext is not SetupTierItem tier || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;
        dragItem = tier;
        dragStart = e.GetPosition(this);
    }

    private async void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (dragItem == null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;
        Point now = e.GetPosition(this);
        if (Math.Abs(now.X - dragStart.X) + Math.Abs(now.Y - dragStart.Y) < 6)
            return;
        object item = dragItem;
        dragItem = null;
        draggedItem = item;
#pragma warning disable CS0618 // DataObject / DoDragDrop: the Avalonia 11 drag data API
        DataObject data = new();
        data.Set(DragFormat, "1");
        await DragDrop.DoDragDrop(e, data, DragDropEffects.Move);
#pragma warning restore CS0618
        draggedItem = null;
    }

    private object? draggedItem;

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = draggedItem != null && (TargetTier(e.Source) != null || IsNewRowTarget(e.Source)) ? DragDropEffects.Move : DragDropEffects.None;
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        if (Wizard == null || draggedItem == null)
            return;
        SetupTierItem? target = TargetTier(e.Source);
        if (draggedItem is SetupAircraftItem plane && (target != null || IsNewRowTarget(e.Source)))
            Wizard.DropAircraft(plane, target);
        else if (draggedItem is SetupTierItem tier && target != null)
            Wizard.MoveTierTo(tier, target);
        draggedItem = null;
    }

    private static SetupTierItem? TargetTier(object? source)
    {
        for (Visual? visual = source as Visual; visual != null; visual = visual.GetVisualParent())
        {
            if (visual is Control { DataContext: SetupTierItem tier })
                return tier;
        }
        return null;
    }

    private static bool IsNewRowTarget(object? source)
    {
        for (Visual? visual = source as Visual; visual != null; visual = visual.GetVisualParent())
        {
            if (visual is Control { Name: "NewTierDrop" })
                return true;
        }
        return false;
    }

    private void CloseClicked(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    // "Browse..." for where the new profile is saved (no profile open): a Windows save dialog.
    private async void BrowseProfileTargetClicked(object? sender, RoutedEventArgs e)
    {
        if (Wizard is not { } wizard)
            return;
        string? path = await PickProfileFileAsync(T("Where should JoyPro save your profile?"), wizard.ProfileTarget);
        if (!string.IsNullOrWhiteSpace(path))
            wizard.ProfileTarget = path;
    }

    // The last screen's "Save a copy as...".
    private async void SaveCopyClicked(object? sender, RoutedEventArgs e)
    {
        if (Wizard is not { } wizard)
            return;
        string current = wizard.ProfilePathSource?.Invoke() ?? string.Empty;
        string? path = await PickProfileFileAsync(T("Save a copy of your profile"), current.Length > 0 ? Path.Combine(Path.GetDirectoryName(current) ?? string.Empty,
            Path.GetFileNameWithoutExtension(current) + " " + T("copy") + ".pr0file") : current);
        if (!string.IsNullOrWhiteSpace(path))
            await wizard.SaveCopyToAsync(path);
    }

    private async System.Threading.Tasks.Task<string?> PickProfileFileAsync(string title, string suggested)
    {
        IStorageFolder? folder = null;
        string? directory = suggested.Trim().Length > 0 ? Path.GetDirectoryName(suggested.Trim()) : null;
        if (!string.IsNullOrWhiteSpace(directory) && Directory.Exists(directory))
            folder = await StorageProvider.TryGetFolderFromPathAsync(directory);
        IStorageFile? file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = Path.GetFileName(suggested.Trim()),
            SuggestedStartLocation = folder,
            DefaultExtension = "pr0file",
            ShowOverwritePrompt = true,
            FileTypeChoices = [new FilePickerFileType(T("JoyPro profile")) { Patterns = ["*.pr0file"] }]
        });
        return file == null ? null : file.TryGetLocalPath() ?? (file.Path.IsAbsoluteUri ? file.Path.LocalPath : null);
    }
}
