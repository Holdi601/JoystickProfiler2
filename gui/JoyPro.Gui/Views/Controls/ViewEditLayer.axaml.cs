using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using JoyPro.Gui.Models;
using JoyPro.Gui.ViewModels;

namespace JoyPro.Gui.Views.Controls;

// "Change my view" (Settings > My view): lies over the window like the help mode. A click picks the part under it, a drag
// puts it beside another part (the page buttons, tabs and sections open when the part is held over them, and a long page
// scrolls at its edges), the corner handle resizes it, and the bar hides it, puts it back or picks the group around it.
// The changes themselves are the view model's (MainWindowViewModel.MyView.cs); ViewArranger puts them on the window.
public partial class ViewEditLayer : UserControl
{
    private const double DragStart = 6;
    private const double EdgeOfGroup = 5;
    private const int OpenAfterMs = 700;

    private Control? content;
    private ViewArranger? arranger;
    private MainWindowViewModel? vm;

    private Control? chosen;
    private Control? hover;

    private Point? press;
    private Control? pressed;
    private bool pressWasChosen;
    private bool dragging;
    private Point pointer;
    private (Control Target, ViewSide Side)? drop;

    private bool sizing;
    private Point sizeStart;
    private Size sizeFrom;

    private readonly DispatcherTimer dragTimer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private Control? heldOver;
    private long heldSince;
    private bool placePending;
    private string placed = string.Empty;

    public ViewEditLayer()
    {
        InitializeComponent();
        EditCatcher.PointerPressed += CatcherPressed;
        EditCatcher.PointerMoved += CatcherMoved;
        EditCatcher.PointerReleased += CatcherReleased;
        EditCatcher.PointerCaptureLost += (_, _) => StopDrag();
        EditCatcher.PointerExited += (_, _) => SetHover(null);
        EditCatcher.PointerWheelChanged += (_, e) =>
        {
            if (ScrollerAt(HitUnder(e.GetPosition(this))) is { } viewer)
                ScrollBy(viewer, -e.Delta.Y * 60);
            e.Handled = true;
        };
        SizeHandle.PointerPressed += SizePressed;
        SizeHandle.PointerMoved += SizeMoved;
        SizeHandle.PointerReleased += SizeReleased;
        SizeHandle.PointerCaptureLost += (_, _) => StopSizing();
        dragTimer.Tick += (_, _) => DragTick();
        SizeChanged += (_, _) => RequestPlace();
    }

    public Control? Chosen => chosen;

    internal Control? ContentForTests => content;

    // The marks of a drag, as while the mouse holds a part (pictures for the tests and the website).
    internal void ShowDragForTests(Control part, Control target, ViewSide side)
    {
        chosen = pressed = part;
        dragging = true;
        drop = (target, side);
        pointer = default;
        Place();
    }

    private bool IsOn => vm?.IsViewEditing == true;

    public void Attach(Control windowContent, ViewArranger viewArranger, MainWindowViewModel model)
    {
        Detach();
        content = windowContent;
        arranger = viewArranger;
        vm = model;
        vm.PropertyChanged += ModelChanged;
        content.LayoutUpdated += ContentLayoutUpdated;
    }

    public void Detach()
    {
        StopDrag();
        if (vm != null)
            vm.PropertyChanged -= ModelChanged;
        if (content != null)
            content.LayoutUpdated -= ContentLayoutUpdated;
        vm = null;
    }

    private void ModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainWindowViewModel.IsViewEditing))
        {
            StopDrag();
            StopSizing();
            chosen = hover = null;
            RequestPlace();
        }
        else if (e.PropertyName == nameof(MainWindowViewModel.CurrentStage) && IsOn)
        {
            if (!dragging)
                chosen = null;
            hover = null;
            RequestPlace();
        }
    }

    // The view was put on again (a change, undo): the marks follow.
    public void ViewApplied()
    {
        hover = null;
        RequestPlace();
    }

    private void ContentLayoutUpdated(object? sender, EventArgs e)
    {
        if (IsOn && !placePending && Signature() != placed)
            RequestPlace();
    }

    private string Signature() => string.Join("|", Bounds.Size, EditBar.Bounds.Size, chosen == null ? null : RectOf(chosen), hover == null ? null : RectOf(hover));

    // ---- what is under the pointer ----

    private Visual? HitUnder(Point point) =>
        content != null && this.TranslatePoint(point, content) is Point at
            ? content.GetVisualsAt(at, v => v.IsVisible && (v is not InputElement ie || ie.IsHitTestVisible)).FirstOrDefault()
            : null;

    internal List<Control> PartsUnder(Point point) => ViewParts.PartsAt(HitUnder(point));

    // The page button under a point: pages change while the view is edited.
    private Button? PageButtonUnder(Point point) =>
        HitUnder(point)?.GetSelfAndVisualAncestors().OfType<Button>()
            .FirstOrDefault(b => b.Parent is Control { Name: "NavBar" } && b.Name is { } name && name.StartsWith("Nav_", StringComparison.Ordinal) && name != "Nav_check");

    private static ScrollViewer? ScrollerAt(Visual? hit)
    {
        ScrollViewer? viewer = hit?.FindAncestorOfType<ScrollViewer>(includeSelf: true);
        while (viewer != null && viewer.Extent.Height <= viewer.Viewport.Height + 1)
            viewer = viewer.FindAncestorOfType<ScrollViewer>();
        return viewer;
    }

    // ---- choosing ----

    public void Choose(Control? part)
    {
        chosen = part;
        RequestPlace();
    }

    // Esc: the drag, then the choice; false: nothing left, the mode ends.
    public bool ClearChoice()
    {
        if (dragging || sizing)
        {
            StopDrag();
            StopSizing();
            return true;
        }
        if (chosen == null)
            return false;
        Choose(null);
        return true;
    }

    // The part as JoyPro's own layout names it (a moved part is named by the place JoyPro gives it).
    internal ViewPart? PartOf(Control control) => arranger?.NameOf(control);

    public void HideChosen()
    {
        if (chosen != null && vm != null && ViewParts.CanHide(chosen) && PartOf(chosen) is { } part)
            vm.ToggleHiddenPart(part);
    }

    private void HideClicked(object? sender, RoutedEventArgs e) => HideChosen();

    private void PutBackClicked(object? sender, RoutedEventArgs e)
    {
        if (chosen != null && vm != null && PartOf(chosen) is { } part)
            vm.PutPartBack(part);
    }

    internal static Control? LargerThan(Control part) =>
        part.GetVisualAncestors().OfType<Control>().TakeWhile(c => ViewParts.GetArea(c) is not { Length: > 0 }).FirstOrDefault(ViewParts.IsPart);

    private void LargerClicked(object? sender, RoutedEventArgs e)
    {
        if (chosen != null && LargerThan(chosen) is { } larger)
            Choose(larger);
    }

    private void OpenClicked(object? sender, RoutedEventArgs e)
    {
        if (chosen != null)
            Open(chosen, toggle: true);
    }

    private static bool CanOpen(Control control) => control is TabItem or Expander or SettingsSection { Item: not null };

    private static void Open(Control control, bool toggle)
    {
        switch (control)
        {
            case TabItem tab:
                tab.IsSelected = true;
                break;
            case Expander expander:
                expander.IsExpanded = !toggle || !expander.IsExpanded;
                break;
            case SettingsSection { Item: { } item }:
                item.IsExpanded = !toggle || !item.IsExpanded;
                break;
        }
    }

    private static void Run(Button button)
    {
        if (button.Command?.CanExecute(button.CommandParameter) == true)
            button.Command.Execute(button.CommandParameter);
    }

    // ---- moving ----

    private void CatcherPressed(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
        pointer = e.GetPosition(this);
        if (PageButtonUnder(pointer) is { } page)
        {
            Run(page);
            return;
        }
        // The chosen part, or the chosen group around the pointer, stays chosen, so it can be dragged as a whole.
        List<Control> parts = PartsUnder(pointer);
        Control? part = chosen != null && parts.Contains(chosen) ? chosen : parts.FirstOrDefault();
        pressWasChosen = part != null && ReferenceEquals(part, chosen);
        pressed = part;
        press = pointer;
        e.Pointer.Capture(EditCatcher);
        Choose(part);
    }

    private void CatcherMoved(object? sender, PointerEventArgs e)
    {
        pointer = e.GetPosition(this);
        if (press is not Point from)
        {
            SetHover(PageButtonUnder(pointer) == null ? PartsUnder(pointer).FirstOrDefault() : null);
            return;
        }
        if (!dragging)
        {
            // Not movable itself (a row of a list, a tab): nothing else is taken instead, the bar says why.
            if (Math.Abs(pointer.X - from.X) + Math.Abs(pointer.Y - from.Y) < DragStart || pressed == null || !ViewParts.CanMove(pressed))
                return;
            dragging = true;
            hover = null;
            dragTimer.Start();
        }
        UpdateDrop();
    }

    private void CatcherReleased(object? sender, PointerReleasedEventArgs e)
    {
        Control? part = pressed;
        (Control Target, ViewSide Side)? at = dragging ? drop : null;
        bool secondClick = !dragging && pressWasChosen && press != null;
        StopDrag();
        e.Pointer.Capture(null);
        if (part != null && at is { } place)
            Drop(part, place.Target, place.Side);
        else if (secondClick && PartsUnder(pointer).FirstOrDefault() is { } closest && !ReferenceEquals(closest, chosen))
            Choose(closest);
    }

    internal void Drop(Control part, Control target, ViewSide side)
    {
        if (vm == null || !ViewParts.CanMove(part))
            return;
        double? height = KeptHeight(part);
        if (PartOf(part) is { } moved && PartOf(target) is { } beside)
            vm.MovePart(moved, beside, side, height);
        RequestPlace();
    }

    // A list or a page that scrolls has no height of its own: it keeps the one it has.
    private static double? KeptHeight(Control part) =>
        part.Bounds.Height >= 8 && part.GetSelfAndVisualDescendants().OfType<ScrollViewer>().Any(v => v.TemplatedParent is not (TextBox or ComboBox)) ? Math.Round(part.Bounds.Height) : null;

    // Where the dragged part would land: beside the closest part under the pointer, at the side the pointer is nearest to;
    // at the very edge of a group, beside the group.
    internal (Control Target, ViewSide Side)? DropAt(Control part, Point point)
    {
        List<Control> targets = PartsUnder(point).Where(t => !ReferenceEquals(t, part) && !t.GetVisualAncestors().Contains(part) && ViewParts.CanStandBeside(t)).ToList();
        if (targets.Count == 0)
            return null;
        Control target = targets[0];
        foreach (Control group in targets.Skip(1))
        {
            if (RectOf(group) is Rect g && Math.Min(Math.Min(point.X - g.X, g.Right - point.X), Math.Min(point.Y - g.Y, g.Bottom - point.Y)) < EdgeOfGroup)
                target = group;
        }
        if (RectOf(target) is not Rect r)
            return null;
        (double Distance, ViewSide Side)[] sides =
        [
            ((point.X - r.X) / r.Width, ViewSide.Left),
            ((r.Right - point.X) / r.Width, ViewSide.Right),
            ((point.Y - r.Y) / r.Height, ViewSide.Top),
            ((r.Bottom - point.Y) / r.Height, ViewSide.Bottom)
        ];
        return (target, sides.MinBy(s => s.Distance).Side);
    }

    private void UpdateDrop()
    {
        drop = pressed == null || PageButtonUnder(pointer) != null ? null : DropAt(pressed, pointer);
        RequestPlace();
    }

    private void DragTick()
    {
        if (!dragging)
        {
            dragTimer.Stop();
            return;
        }
        Visual? hit = HitUnder(pointer);
        // Held over a page button, a tab or a closed section: it opens.
        Control? door = PageButtonUnder(pointer) ?? hit?.GetSelfAndVisualAncestors().OfType<Control>()
            .FirstOrDefault(c => c is TabItem { IsSelected: false } or Expander { IsExpanded: false } or SettingsSection { IsOpen: false });
        if (!ReferenceEquals(door, heldOver))
        {
            heldOver = door;
            heldSince = Environment.TickCount64;
        }
        else if (door != null && Environment.TickCount64 - heldSince > OpenAfterMs)
        {
            heldOver = null;
            if (door is Button page)
                Run(page);
            else
                Open(door, toggle: false);
        }
        // At the upper and lower edge of a page that scrolls.
        if (ScrollerAt(hit) is { } viewer && RectOf(viewer) is Rect r)
        {
            if (pointer.Y - r.Y < 28)
                ScrollBy(viewer, -14);
            else if (r.Bottom - pointer.Y < 28)
                ScrollBy(viewer, 14);
        }
        UpdateDrop();
    }

    private void StopDrag()
    {
        dragTimer.Stop();
        dragging = false;
        press = null;
        pressed = null;
        drop = null;
        heldOver = null;
        RequestPlace();
    }

    private void SetHover(Control? part)
    {
        if (ReferenceEquals(part, hover))
            return;
        hover = part;
        RequestPlace();
    }

    private void ScrollBy(ScrollViewer viewer, double by)
    {
        viewer.Offset = new Vector(viewer.Offset.X, Math.Clamp(viewer.Offset.Y + by, 0, Math.Max(0, viewer.Extent.Height - viewer.Viewport.Height)));
        RequestPlace();
    }

    // ---- resizing ----

    private void SizePressed(object? sender, PointerPressedEventArgs e)
    {
        if (chosen == null)
            return;
        e.Handled = true;
        sizing = true;
        sizeStart = e.GetPosition(this);
        sizeFrom = chosen.Bounds.Size;
        e.Pointer.Capture(SizeHandle);
    }

    private Size SizeAt(Point point) => new(Math.Max(24, sizeFrom.Width + point.X - sizeStart.X), Math.Max(16, sizeFrom.Height + point.Y - sizeStart.Y));

    private void SizeMoved(object? sender, PointerEventArgs e)
    {
        if (!sizing || chosen == null || RectOf(chosen) is not Rect r)
            return;
        Size size = SizeAt(e.GetPosition(this));
        SetOutline(ChosenOutline, new Rect(r.Position, size), 3);
        Canvas.SetLeft(SizeHandle, r.X + size.Width - 8);
        Canvas.SetTop(SizeHandle, r.Y + size.Height - 8);
    }

    private void SizeReleased(object? sender, PointerReleasedEventArgs e)
    {
        bool done = sizing;
        sizing = false;
        Size size = SizeAt(e.GetPosition(this));
        e.Pointer.Capture(null);
        if (done && chosen != null)
            ResizeTo(chosen, size, sizeFrom);
        RequestPlace();
    }

    // Only the direction that changed is kept, so a part made wider still grows in height with its text.
    internal void ResizeTo(Control part, Size size, Size from)
    {
        if (vm == null || PartOf(part) is not { IsInRows: false } named)
            return;
        ViewChange? before = vm.ViewChanges.FirstOrDefault(c => c.Kind == ViewChangeKind.Size && c.Part.Key == named.Key);
        double? width = Math.Abs(size.Width - from.Width) >= 3 ? Math.Round(size.Width) : before?.Width;
        double? height = Math.Abs(size.Height - from.Height) >= 3 ? Math.Round(size.Height) : before?.Height;
        if (width != before?.Width || height != before?.Height)
            vm.ResizePart(named, width, height);
    }

    private void StopSizing()
    {
        if (!sizing)
            return;
        sizing = false;
        RequestPlace();
    }

    // ---- the marks and the bar ----

    private void RequestPlace()
    {
        if (placePending || !IsOn)
            return;
        placePending = true;
        Dispatcher.UIThread.Post(() =>
        {
            placePending = false;
            Place();
        }, DispatcherPriority.Render);
    }

    public void Place()
    {
        if (vm == null || !IsOn || sizing)
            return;
        if (chosen != null && !dragging && (chosen.GetVisualRoot() == null || !chosen.IsEffectivelyVisible))
            chosen = null;
        Rect? at = chosen == null ? null : RectOf(chosen);
        SetOutline(HoverOutline, dragging || hover == null || ReferenceEquals(hover, chosen) ? null : RectOf(hover), 3);
        SetOutline(ChosenOutline, at, 3);
        ViewPart? part = chosen == null ? null : ViewParts.Describe(chosen);

        SizeHandle.IsVisible = part is { IsInRows: false } && at != null && !dragging && chosen is not (TabItem or SettingsSection) && !ViewParts.HoldsKeptParts(chosen!);
        if (at is Rect s)
        {
            Canvas.SetLeft(SizeHandle, s.Right - 8);
            Canvas.SetTop(SizeHandle, s.Bottom - 8);
        }
        PlaceDrop();
        PlaceBar(at, part);
        placed = Signature();
    }

    private void PlaceDrop()
    {
        DragTag.IsVisible = dragging;
        Rect? target = dragging && drop is { } d ? RectOf(d.Target) : null;
        SetOutline(DropTargetOutline, target, 2);
        DropLine.IsVisible = target != null;
        if (pointer == default && target is Rect shown)
            pointer = shown.Center;
        if (dragging && pressed != null)
        {
            DragTagText.Text = ViewParts.Describe(pressed) is { } part ? ViewParts.TitleOf(part) : string.Empty;
            Canvas.SetLeft(DragTag, Math.Min(pointer.X + 14, Math.Max(0, Bounds.Width - 240)));
            Canvas.SetTop(DragTag, Math.Min(pointer.Y + 16, Math.Max(0, Bounds.Height - 40)));
        }
        if (target is not Rect r || drop is not { } at)
            return;
        const double thick = 6;
        Rect line = at.Side switch
        {
            ViewSide.Left => new Rect(r.X - thick, r.Y, thick, r.Height),
            ViewSide.Right => new Rect(r.Right, r.Y, thick, r.Height),
            ViewSide.Top => new Rect(r.X, r.Y - thick, r.Width, thick),
            _ => new Rect(r.X, r.Bottom, r.Width, thick)
        };
        SetOutline(DropLine, line, 0);
    }

    private void PlaceBar(Rect? at, ViewPart? part)
    {
        EditBar.Opacity = dragging ? 0.25 : 1;
        EditBar.IsHitTestVisible = !dragging;
        bool hidden = chosen != null && arranger!.IsHidden(chosen);
        bool canHide = chosen != null && ViewParts.CanHide(chosen), canMove = chosen != null && ViewParts.CanMove(chosen);
        EditTitle.Text = part == null ? T("Change my view") : T("Chosen: {0}", ViewParts.TitleOf(part));
        EditHint.Text = (part, canMove, canHide) switch
        {
            (null, _, _) => T("Click a part of the window, then hide it, or drag it to another place. The page buttons at the bottom change the page. Esc ends it."),
            ({ IsInRows: true }, _, true) => T("This part is in every row of a list: hiding it hides it in all rows. It cannot be moved."),
            (_, false, false) => T("This part stays here: JoyPro needs it. Choose another one."),
            (_, true, false) => T("This part can be moved, but not hidden: it shows warnings or brings your view back."),
            (_, false, true) => T("This part can be hidden here. To move it, choose the larger part around it."),
            _ => T("Drag it to another place (hold it over a page button to change the page), or pull the round handle at its corner to resize it.")
        };
        ViewHideButton.IsVisible = !hidden;
        ViewShowButton.IsVisible = hidden;
        ViewHideButton.IsEnabled = ViewShowButton.IsEnabled = canHide;
        ViewLargerButton.IsEnabled = chosen != null && LargerThan(chosen) != null;
        ViewOpenButton.IsVisible = chosen != null && CanOpen(chosen);
        ViewPutBackButton.IsEnabled = chosen != null && (hidden || arranger!.IsChanged(chosen));
        // The bar makes room for the part it is about.
        double bar = Math.Max(90, EditBar.Bounds.Height) + 16;
        bool below = at is Rect r && r.Y < bar && r.Bottom < Bounds.Height - bar - 100;
        EditBar.VerticalAlignment = below ? VerticalAlignment.Bottom : VerticalAlignment.Top;
        EditBar.Margin = below ? new Thickness(12, 0, 12, 100) : new Thickness(12, 6);
    }

    // The part of a control that shows, in this layer's coordinates (the window's UI scale and a picture's own scale count).
    private Rect? RectOf(Control control)
    {
        if (control.GetVisualRoot() == null || !control.IsEffectivelyVisible || control.TranslatePoint(new Point(0, 0), this) is not Point origin ||
            control.TranslatePoint(new Point(control.Bounds.Width, control.Bounds.Height), this) is not Point end)
            return null;
        Rect rect = new Rect(origin, end).Intersect(new Rect(Bounds.Size));
        for (Visual? v = control.GetVisualParent(); v != null && rect.Width >= 1 && rect.Height >= 1; v = v.GetVisualParent())
        {
            if (v is Control { ClipToBounds: true } clip && clip.TranslatePoint(new Point(0, 0), this) is Point at)
                rect = rect.Intersect(new Rect(at, clip.Bounds.Size));
        }
        return rect.Width < 1 || rect.Height < 1 ? null : rect;
    }

    private static void SetOutline(Border outline, Rect? rect, double pad)
    {
        outline.IsVisible = rect != null;
        if (rect is not Rect r)
            return;
        Canvas.SetLeft(outline, r.X - pad);
        Canvas.SetTop(outline, r.Y - pad);
        outline.Width = r.Width + 2 * pad;
        outline.Height = r.Height + 2 * pad;
    }
}
