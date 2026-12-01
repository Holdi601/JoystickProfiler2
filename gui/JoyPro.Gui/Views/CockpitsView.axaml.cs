using System;
using Avalonia;
using Avalonia.Controls;
using JoyPro.Gui.ViewModels;

namespace JoyPro.Gui.Views;

// The Cockpits page; its data context is the cockpit reference's view model (CockpitsViewModel, docs/cockpits.md).
// The manual page view's links (an overview area to its panel), tooltips (the JoyPro function of a cell) and callout
// clicks (the cockpit guide's control) go to it. The guide sits next to the page on a wide window and above it on a
// narrow one.
public partial class CockpitsView : UserControl
{
    // Below this width of the page column the guide goes above the page.
    public const double StackBelow = 1150;

    public CockpitsView()
    {
        InitializeComponent();
        PageView.LinkClicked += (_, link) => (DataContext as CockpitsViewModel)?.OpenPage(link);
        PageView.TagClicked += (_, tag) => (DataContext as CockpitsViewModel)?.SelectTag(tag);
        PageView.TagText = tag => (DataContext as CockpitsViewModel)?.TagText(tag);
        PageView.Dark = CockpitsViewModel.ThemeIsDark;
        ActualThemeVariantChanged += (_, _) =>
        {
            PageView.Dark = CockpitsViewModel.ThemeIsDark;
            PageView.InvalidateVisual();
        };
        GuideList.LayoutUpdated += (_, _) =>
        {
            // A row to show once the list has its size (a callout was clicked, or the page opened with a row picked).
            if (pendingReveal != null && GuideList.Bounds.Height > 0)
            {
                CockpitGuideRow row = pendingReveal;
                pendingReveal = null;
                GuideList.ScrollIntoView(row);
            }
        };
        // (2.7.6) The view listens to its view model only while it shows it: the view model outlives a closed window
        // (the tray), and its event kept every page that ever showed it alive (the GUI tests' host grew by GBs).
        DataContextChanged += (_, _) => Listen(VisualRoot != null ? DataContext as CockpitsViewModel : null);
        AttachedToVisualTree += (_, _) => Listen(DataContext as CockpitsViewModel);
        DetachedFromVisualTree += (_, _) => Listen(null);
    }

    private CockpitsViewModel? listened;

    private void Listen(CockpitsViewModel? vm)
    {
        if (ReferenceEquals(vm, listened))
            return;
        if (listened != null)
            listened.GuideRowRevealRequested -= Reveal;
        listened = vm;
        if (vm != null)
        {
            vm.GuideRowRevealRequested += Reveal;
            Reveal(vm, vm.SelectedGuideRow);
        }
    }

    private CockpitGuideRow? pendingReveal;

    private void Reveal(object? sender, CockpitGuideRow? row)
    {
        if (row == null)
            return;
        pendingReveal = row;
        GuideList.InvalidateArrange();
    }

    // The guide next to or above the page by the width the page column gets (the picker takes about 345 px). Decided
    // when the view is measured, so the page is measured where it is shown (decided only in the arrange, the page kept
    // the height it measured beside the guide and was drawn over the notes below it, 2.5.1); the arrange checks again.
    protected override Size MeasureOverride(Size availableSize)
    {
        if (!double.IsInfinity(availableSize.Width))
            Arrange(availableSize.Width - 345);
        return base.MeasureOverride(availableSize);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Arrange(finalSize.Width - 345);
        Size size = base.ArrangeOverride(finalSize);
        if (pendingReveal != null && GuideList.Bounds.Height > 0)
        {
            CockpitGuideRow row = pendingReveal;
            pendingReveal = null;
            GuideList.ScrollIntoView(row);
        }
        return size;
    }

    // Side by side (guide 430 px, the page beside it) or stacked (the guide above the page, shorter). Applied once per
    // change: stacked, the old check never matched (one column), so every arrange set the columns and rows again and
    // the page was arranged with the size it measured beside the guide; drawn at the full width it ran over the notes
    // below it (2.5.1).
    private bool? stacked;

    private void Arrange(double width)
    {
        bool stack = width > 0 && width < StackBelow;
        if (stacked == stack)
            return;
        stacked = stack;
        GuideSplit.ColumnDefinitions = stack ? new ColumnDefinitions("*") : new ColumnDefinitions("430,*");
        Grid.SetColumn(PageView, stack ? 0 : 1);
        Grid.SetRow(PageView, stack ? 1 : 0);
        Grid.SetColumn(GuidePane, 0);
        Grid.SetRow(GuidePane, 0);
        GuideList.Height = stack ? 380 : 720;
    }
}
