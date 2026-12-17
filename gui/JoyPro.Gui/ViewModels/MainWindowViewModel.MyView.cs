using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using JoyPro.Gui.Views.Controls;

namespace JoyPro.Gui.ViewModels;

// Settings > My view (website/content/gui/settings.md "My view"): the user builds JoyPro's window as he likes it. "Change
// my view" (Views/Controls/ViewEditLayer.axaml) hides, moves and resizes single parts of the pages; this keeps the list
// of changes (ui-settings.json, MyView), undo and redo, and the view as a file to share (ViewTemplate). The window puts
// the changes on (Views/Controls/ViewArranger.cs). Nothing is taken away for good: every change has "Put it back", and the
// view before an import or a reset can be brought back, also after a restart.
public sealed partial class MainWindowViewModel
{
    public const string MyViewSectionId = "myview";
    private const int MaxViewUndo = 200;

    private List<ViewChange> viewChanges = [];
    private ViewTemplate? previousView;
    // The last imported view as it was put on (its file text): while it is on and nothing was changed on it, another import does not
    // count it as the user's own view, so several views can be tried and the own one stays to go back to.
    private string? importedView;
    private readonly List<List<ViewChange>> viewUndo = [];
    private readonly List<List<ViewChange>> viewRedo = [];
    private HashSet<ViewChange> missingViewChanges = [];

    public IReadOnlyList<ViewChange> ViewChanges => viewChanges;

    // The window puts the changes on again.
    public event EventHandler? ViewChangesChanged;

    // "Change my view" is on: clicks pick parts of the window instead of running them.
    [ObservableProperty]
    private bool isViewEditing;

    public ObservableCollection<ViewChangeItem> ViewChangeItems { get; } = [];

    public bool HasViewChanges => viewChanges.Count > 0;

    public bool CanUndoViewChange => viewUndo.Count > 0;

    public bool CanRedoViewChange => viewRedo.Count > 0;

    public bool HasPreviousView => previousView != null;

    public string MyViewSummary => viewChanges.Count == 0
        ? T("JoyPro's own view")
        : T("Hidden: {0}, moved: {1}, resized: {2}", CountOf(ViewChangeKind.Hide), CountOf(ViewChangeKind.Move), CountOf(ViewChangeKind.Size));

    private int CountOf(ViewChangeKind kind) => viewChanges.Count(c => c.Kind == kind);

    partial void OnIsViewEditingChanged(bool value)
    {
        if (value)
        {
            IsHelpModeOn = false;
            if (ActiveTour != null)
                FinishTour(completed: false);
        }
        StatusText = value ? T("Change my view: drag a part to another place, or click it and hide it. Esc ends it.") : T("Your view is saved.");
        ViewChangesChanged?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void StartViewEditing() => IsViewEditing = true;

    [RelayCommand]
    private void EndViewEditing() => IsViewEditing = false;

    public bool IsPartHidden(ViewPart part) => viewChanges.Any(c => c.Kind == ViewChangeKind.Hide && c.Part.Key == part.Key);

    // Hides a part, or shows a hidden one again.
    public void ToggleHiddenPart(ViewPart part)
    {
        if (IsPartHidden(part))
        {
            SetViewChanges(viewChanges.Where(c => c.Kind != ViewChangeKind.Hide || c.Part.Key != part.Key));
            StatusText = T("Shown again: {0}", ViewParts.TitleOf(part));
            return;
        }
        SetViewChanges(viewChanges.Append(new ViewChange { Kind = ViewChangeKind.Hide, Part = part }));
        StatusText = T("Hidden: {0}", ViewParts.TitleOf(part));
    }

    // Puts a part beside another one; height: what a list keeps, so it does not grow without end.
    public void MovePart(ViewPart part, ViewPart target, ViewSide side, double? height = null)
    {
        if (part.Key == target.Key)
            return;
        SetViewChanges(viewChanges.Where(c => c.Kind != ViewChangeKind.Move || c.Part.Key != part.Key)
            .Append(new ViewChange { Kind = ViewChangeKind.Move, Part = part, Target = target, Side = side, Height = height }));
        StatusText = T("Moved: {0}", ViewParts.TitleOf(part));
    }

    public void ResizePart(ViewPart part, double? width, double? height)
    {
        SetViewChanges(viewChanges.Where(c => c.Kind != ViewChangeKind.Size || c.Part.Key != part.Key)
            .Append(new ViewChange { Kind = ViewChangeKind.Size, Part = part, Width = width, Height = height }));
        StatusText = T("Resized: {0}", ViewParts.TitleOf(part));
    }

    // Everything the user changed on this part is gone again.
    public void PutPartBack(ViewPart part)
    {
        if (viewChanges.All(c => c.Part.Key != part.Key))
            return;
        SetViewChanges(viewChanges.Where(c => c.Part.Key != part.Key));
        StatusText = T("Back where JoyPro has it: {0}", ViewParts.TitleOf(part));
    }

    [RelayCommand]
    private void RemoveViewChange(ViewChangeItem? item)
    {
        if (item != null)
            SetViewChanges(viewChanges.Where(c => !ReferenceEquals(c, item.Change)));
    }

    [RelayCommand]
    private void UndoViewChange() => StepView(viewUndo, viewRedo);

    [RelayCommand]
    private void RedoViewChange() => StepView(viewRedo, viewUndo);

    private void StepView(List<List<ViewChange>> from, List<List<ViewChange>> to)
    {
        if (from.Count == 0)
            return;
        to.Add(viewChanges);
        viewChanges = from[^1];
        from.RemoveAt(from.Count - 1);
        ViewWasChanged();
    }

    private void SetViewChanges(IEnumerable<ViewChange> changes)
    {
        List<ViewChange> next = changes.ToList();
        if (next.Count > ViewTemplate.MaxChanges)
            return;
        viewUndo.Add(viewChanges);
        if (viewUndo.Count > MaxViewUndo)
            viewUndo.RemoveAt(0);
        viewRedo.Clear();
        viewChanges = next;
        ViewWasChanged();
    }

    private void ViewWasChanged()
    {
        missingViewChanges = [];
        RefreshViewChangeItems();
        SaveUiSettings();
        ViewChangesChanged?.Invoke(this, EventArgs.Empty);
    }

    // The window tells which changes found no place in this version.
    internal void SetMissingViewChanges(IReadOnlyList<ViewChange> missing)
    {
        if (missingViewChanges.SetEquals(missing))
            return;
        missingViewChanges = [.. missing];
        RefreshViewChangeItems();
    }

    private void RefreshViewChangeItems()
    {
        ViewChangeItems.Clear();
        foreach (ViewChange change in viewChanges)
            ViewChangeItems.Add(new ViewChangeItem(change, missingViewChanges.Contains(change)));
        OnPropertyChanged(nameof(HasViewChanges));
        OnPropertyChanged(nameof(CanUndoViewChange));
        OnPropertyChanged(nameof(CanRedoViewChange));
        OnPropertyChanged(nameof(HasPreviousView));
        OnPropertyChanged(nameof(MyViewSummary));
    }

    // ---- the view as a file ----

    internal ViewTemplate CurrentView() => new()
    {
        JoyProVersion = AppInfo.Version,
        MinimalistMode = MinimalistMode,
        RelationWindowsMode = RelationWindowsMode,
        CheckInOwnWindow = CheckInOwnWindow,
        PageOrder = NavPageOrderForSave(),
        HiddenPages = HiddenNavPagesForSave(),
        SettingsOrder = SettingsSectionOrderForSave(),
        Changes = viewChanges.ToList()
    };

    private void UseView(ViewTemplate view, bool imported = false)
    {
        if (!imported || previousView == null || importedView == null || importedView != ViewText())
            previousView = CurrentView();
        ApplyNavPageLayout(view.PageOrder, view.HiddenPages);
        ApplySettingsLayout(view.SettingsOrder, null);
        MinimalistMode = view.MinimalistMode;
        RelationWindowsMode = view.RelationWindowsMode;
        CheckInOwnWindow = view.CheckInOwnWindow;
        viewUndo.Clear();
        viewRedo.Clear();
        viewChanges = view.Changes.ToList();
        if (imported)
            importedView = ViewText();
        ViewWasChanged();
    }

    // Without the version: an update of JoyPro does not make an imported view the user's own.
    private string ViewText()
    {
        ViewTemplate view = CurrentView();
        view.JoyProVersion = string.Empty;
        return view.ToJson();
    }

    public bool ExportMyView(string path)
    {
        try
        {
            File.WriteAllText(path, CurrentView().ToJson(), new UTF8Encoding(false));
            StatusText = T("Your view is saved as {0}. Anyone can import it in Settings > My view.", Path.GetFileName(path));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            StatusText = T("The view could not be saved: {0}", ex.Message);
            return false;
        }
    }

    public bool ImportMyView(string path)
    {
        try
        {
            if (new FileInfo(path).Length > ViewTemplate.MaxFileBytes)
                throw new InvalidDataException(T("This file is not a JoyPro view."));
            UseView(ViewTemplate.Parse(File.ReadAllText(path)), imported: true);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            StatusText = T("The view could not be imported: {0}", ex.Message);
            return false;
        }
        StatusText = missingViewChanges.Count == 0
            ? T("The view of {0} is on. \"Back to my earlier view\" brings yours back.", Path.GetFileName(path))
            : T("The view of {0} is on; parts this version does not have: {1}. \"Back to my earlier view\" brings yours back.", Path.GetFileName(path), missingViewChanges.Count);
        return true;
    }

    // The view before the last import or reset; pressed again it swaps back.
    [RelayCommand]
    private void RestorePreviousView()
    {
        if (previousView is not { } view)
            return;
        UseView(view);
        StatusText = T("Your earlier view is back.");
    }

    [RelayCommand]
    private async Task ResetMyViewAsync()
    {
        if (viewChanges.Count == 0)
            return;
        if (!await ConfirmDeleteAsync(T("Put every part back?"), T("Hidden parts show again, and moved and resized parts go back to where JoyPro has them. \"Back to my earlier view\" brings your view back."), N("Put it back")))
            return;
        ViewTemplate view = CurrentView();
        view.Changes = [];
        UseView(view);
        StatusText = T("Every part is back where JoyPro has it.");
    }

    // ---- ui-settings.json ----

    private void LoadMyView(List<ViewChange>? changes, ViewTemplate? previous, string? imported)
    {
        importedView = imported;
        viewChanges = ViewTemplate.CleanChanges(changes);
        previousView = previous;
        if (previousView != null)
            previousView.Changes = ViewTemplate.CleanChanges(previousView.Changes);
        RefreshViewChangeItems();
    }
}

// One line of Settings > My view.
public sealed class ViewChangeItem(ViewChange change, bool isMissing)
{
    public ViewChange Change { get; } = change;

    public bool IsMissing { get; } = isMissing;

    public string Title => ViewParts.TitleOf(Change.Part);

    public string What => Change.Kind switch
    {
        ViewChangeKind.Hide => T("Hidden"),
        ViewChangeKind.Size => T("Resized"),
        _ => T("Moved")
    };

    public string Where => IsMissing
        ? T("{0} (not in this version of JoyPro)", ViewParts.AreaTitle(Change.Part.Area))
        : Change.Kind == ViewChangeKind.Move && Change.Target is { } target && target.Area != Change.Part.Area
            ? T("{0}, now on {1}", ViewParts.AreaTitle(Change.Part.Area), ViewParts.AreaTitle(target.Area))
            : ViewParts.AreaTitle(Change.Part.Area);
}
