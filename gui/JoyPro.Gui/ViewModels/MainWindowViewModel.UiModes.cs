using System;
using System.Linq;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using JoyPro.Gui.Models;

namespace JoyPro.Gui.ViewModels;

// Settings > Simpler views (docs: website/content/gui/settings.md "Simpler views"):
// - Minimalist mode: only Relations, Binds, Export and Settings in the bottom bar; the explaining texts (captions, intro
//   cards, hints), the tours and welcome, and the device / cockpit pictures are hidden (Styles/UiModeStyles.axaml hides
//   them through the window's "minimalist" class; the view model's ShowExplanations / ShowDeviceImagery for the rest).
// - JoyPro 1 relation windows: no Relations page; the Binds page makes and deletes relations, and every relation is
//   edited in a window of its own (MainWindowViewModel.RelationWindows.cs). The automatic and assistant tools are hidden.
// Both are off by default and kept in ui-settings.json (MinimalistMode, RelationWindowsMode); both can be on.
public sealed partial class MainWindowViewModel
{
    // The pages Minimalist mode keeps in the bar.
    internal static readonly string[] MinimalistNavPages = ["relations", "binds", "export", "settings"];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowExplanations))]
    [NotifyPropertyChangedFor(nameof(ShowDeviceImagery))]
    [NotifyPropertyChangedFor(nameof(ToursAvailable))]
    [NotifyPropertyChangedFor(nameof(UiModesSummary))]
    private bool minimalistMode;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowAutoTools))]
    [NotifyPropertyChangedFor(nameof(ShowBindSetupButtons))]
    [NotifyPropertyChangedFor(nameof(ToursAvailable))]
    [NotifyPropertyChangedFor(nameof(UiModesSummary))]
    private bool relationWindowsMode;

    // Captions, intro cards and hint lines (bound where a style cannot reach them).
    public bool ShowExplanations => !MinimalistMode;

    // Device pictures, schematic drawings, cockpit pictures.
    public bool ShowDeviceImagery => !MinimalistMode;

    // Auto Group, Auto Assign, the Setup wizard, Lay out with AI, Suggest, Expand: not in the JoyPro 1 mode.
    public bool ShowAutoTools => !RelationWindowsMode;

    // The Binds page's three big setup buttons (Auto Assign, Lay out with AI, the Setup wizard) only while there is
    // something to set up: a new or empty profile, or relations without a button (GitHub #16, 2.7.11: a fully bound
    // profile kept them at the top of the page). The page's More menu always has them (ShowAutoTools).
    public bool ShowBindSetupButtons => ShowAutoTools && (ProfileRelationCount == 0 || ProfileUnboundCount > 0);

    // The tours point at controls these modes hide: no tours, no welcome while one of them is on.
    public bool ToursAvailable => !MinimalistMode && !RelationWindowsMode;

    public string UiModesSummary => (MinimalistMode, RelationWindowsMode) switch
    {
        (true, true) => T("Minimalist, JoyPro 1 relation windows"),
        (true, false) => T("Minimalist"),
        (false, true) => T("JoyPro 1 relation windows"),
        _ => T("Off")
    };

    partial void OnMinimalistModeChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowBuilderSearchHint));
        ApplyUiModes(fromLoad: loadingUiSettings);
        SaveUiSettings();
    }

    partial void OnRelationWindowsModeChanged(bool value)
    {
        if (value)
        {
            // The automatic tools close with their buttons.
            IsAutoAssignPanelOpen = false;
            IsLayoutPanelOpen = false;
            CloseRelationTools();
        }
        OnPropertyChanged(nameof(ShowAutoSetupCard));
        OnPropertyChanged(nameof(ShowsSetupWizardButton));
        OnPropertyChanged(nameof(AutoSetupOnlySecondary));
        if (!loadingUiSettings)
            RebuildNextSteps();
        ApplyUiModes(fromLoad: loadingUiSettings);
        SaveUiSettings();
    }

    // A page the modes leave in the bar (a page the user hid himself stays hidden as well).
    internal bool IsNavPageAllowedByMode(string id)
    {
        if (string.Equals(id, SettingsNavPageId, StringComparison.OrdinalIgnoreCase))
            return true;
        if (RelationWindowsMode && string.Equals(id, "relations", StringComparison.OrdinalIgnoreCase))
            return false;
        return !MinimalistMode || MinimalistNavPages.Contains(id, StringComparer.OrdinalIgnoreCase);
    }

    internal bool IsStageAllowedByMode(UiStage stage) =>
        NavPages.FirstOrDefault(p => p.Stage == stage) is not { } page || IsNavPageAllowedByMode(page.Id);

    // Where JoyPro starts (and goes when the open page leaves the bar): Start, else the first page the modes keep.
    internal UiStage FirstAllowedStage()
    {
        if (IsStageAllowedByMode(UiStage.Start))
            return UiStage.Start;
        foreach (NavPageItem page in NavPages)
        {
            if (page.Stage is UiStage stage && stage != UiStage.Settings && page.IsAvailable && page.IsVisible && IsNavPageAllowedByMode(page.Id))
                return stage;
        }
        return RelationWindowsMode ? UiStage.Binds : UiStage.Relations;
    }

    private void ApplyUiModes(bool fromLoad)
    {
        foreach (NavPageItem page in NavPages)
            page.IsAllowedByMode = IsNavPageAllowedByMode(page.Id);
        UpdateTemporaryNavPages();
        OnPropertyChanged(nameof(NavPagesSummary));
        NavBarChanged?.Invoke(this, EventArgs.Empty);
        if (!ToursAvailable)
        {
            if (ActiveTour != null)
                EndTourForMode();
            if (IsWelcomeOpen)
                IsWelcomeOpen = false;
        }
        UiModesChanged?.Invoke(this, EventArgs.Empty);
        // At the start the page changes once the window is there (the stage's refreshes need it).
        if (fromLoad)
            Dispatcher.UIThread.Post(EnsureStageAllowedByMode);
        else
            EnsureStageAllowedByMode();
    }

    // The window sets its "minimalist" / "jp1" classes (and the relation windows theirs).
    public event EventHandler? UiModesChanged;

    // The open page left the bar (a mode went on): the first page the modes keep. Pages another page opened stay open.
    internal void EnsureStageAllowedByMode()
    {
        if (CurrentStage == UiStage.Start && !IsStageAllowedByMode(UiStage.Start))
            CurrentStage = FirstAllowedStage();
        else if (CurrentStage == UiStage.Relations && RelationWindowsMode)
            CurrentStage = UiStage.Binds;
    }

    // JoyPro 1 relation windows: the Relations page never shows. Whatever opens it (a link, a check, "Open in Relations")
    // gets the Binds page and the relation's own window instead (after the caller picked the relation).
    partial void OnCurrentStageChanged(UiStage oldValue, UiStage newValue)
    {
        if (newValue != UiStage.Relations || !RelationWindowsMode)
        {
            OnListPageEntered(oldValue, newValue);
            return;
        }
        CurrentStage = oldValue == UiStage.Relations ? UiStage.Binds : oldValue;
        Dispatcher.UIThread.Post(() =>
        {
            if (RelationWindowsMode && SelectedRelation != null)
                OpenRelationWindow(SelectedRelation.Name);
        });
    }

    private void EndTourForMode() => FinishTour(completed: false);
}
