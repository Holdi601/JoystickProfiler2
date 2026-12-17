using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using JoyPro.Gui.Models;

namespace JoyPro.Gui.Views.Controls;

// What the user put beside a part: the part fills, the others dock at its sides. Gone from the layout while nothing in
// it shows.
public sealed class PlacedGroup : DockPanel
{
    private const double Gap = 8;

    public PlacedGroup()
    {
        LastChildFill = true;
        HorizontalSpacing = Gap;
        VerticalSpacing = Gap;
    }

    protected override void ChildrenChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        base.ChildrenChanged(sender, e);
        foreach (Control old in e.OldItems?.OfType<Control>() ?? [])
            old.PropertyChanged -= OnChildPropertyChanged;
        foreach (Control added in e.NewItems?.OfType<Control>() ?? [])
            added.PropertyChanged += OnChildPropertyChanged;
        Follow();
    }

    private void OnChildPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == IsVisibleProperty)
            Follow();
    }

    private void Follow() => IsVisible = Children.Any(c => c.IsVisible);
}

// Puts the user's own view (hidden, moved and resized parts) onto the window and takes it off again. Every step knows
// how to undo itself, so a changed view is always put on afresh from JoyPro's own layout: nothing adds up, and "put
// back" gives exactly the window JoyPro ships. Values are set above the bound ones (BindingPriority.Animation), so a
// part JoyPro shows or hides by itself stays hidden, and shows by JoyPro's own rules again when it is put back.
public sealed class ViewArranger
{
    private readonly Control content;
    private readonly Stack<Action> undo = new();
    private readonly List<ViewPart> rowParts = [];
    private readonly ConditionalWeakTable<Control, IDisposable> rowValues = new();
    private bool editing;
    private bool listening;

    // Controls whose data this class holds while they stand somewhere else (their own value is still the inherited one).
    private static readonly ConditionalWeakTable<Control, object> Pinned = new();

    public ViewArranger(Control windowContent)
    {
        content = windowContent;
    }

    internal static bool IsPinned(Control control) => Pinned.TryGetValue(control, out _);

    // The changes whose part (or place) this version does not have.
    public IReadOnlyList<ViewChange> Missing { get; private set; } = [];

    private readonly HashSet<Control> hidden = [];
    private HashSet<Control> changed = [];

    public bool IsHidden(Control control) => hidden.Contains(control) || rowValues.TryGetValue(control, out _);

    public bool IsChanged(Control control) => changed.Contains(control);

    // editMode: hidden parts stay visible but pale, so they can be picked and shown again.
    public void Apply(IReadOnlyList<ViewChange> changes, bool editMode)
    {
        // One more change while editing (the usual case): only that one, the rest stands already.
        if (editMode && editing && names != null && applied.Count > 0 && changes.Count == applied.Count + 1 && changes.Take(applied.Count).SequenceEqual(applied) &&
            !changes[^1].Part.IsInRows)
        {
            if (Do(changes[^1], byName!))
                changed.Add(byName![changes[^1].Part.Key]);
            else
                Missing = [.. Missing, changes[^1]];
            applied = changes.ToList();
            return;
        }

        Revert();
        editing = editMode;
        applied = changes.ToList();
        if (editMode)
            ReadNames();
        else
            names = null;
        Missing = [];
        changed = [];
        if (changes.Count == 0)
            return;

        // All parts are looked up in JoyPro's own layout, before anything moves.
        HashSet<string> types = new(changes.SelectMany(c => new[] { c.Part.Type, c.Target?.Type ?? string.Empty }), StringComparer.Ordinal);
        Dictionary<string, List<Control>> candidates = ViewParts.Candidates(content, types);
        Dictionary<string, Control> found = new(StringComparer.Ordinal);
        foreach (ViewPart part in changes.Select(c => c.Part).Concat(changes.Where(c => c.Target != null).Select(c => c.Target!)))
        {
            if (!part.IsInRows && !found.ContainsKey(part.Key) && ViewParts.Find(part, candidates) is { } control)
                found[part.Key] = control;
        }

        List<ViewChange> missing = [];
        foreach (ViewChange change in changes)
        {
            if (change.Part.IsInRows)
            {
                if (change.Kind == ViewChangeKind.Hide)
                    rowParts.Add(change.Part);
                continue;
            }
            if (!Do(change, found))
                missing.Add(change);
        }
        Missing = missing;
        changed = [.. changes.Where(c => found.ContainsKey(c.Part.Key)).Select(c => found[c.Part.Key])];
        HideRows();
    }

    private bool Do(ViewChange change, Dictionary<string, Control> found) => found.TryGetValue(change.Part.Key, out Control? control) && change.Kind switch
    {
        ViewChangeKind.Hide => Hide(control),
        ViewChangeKind.Size => Resize(control, change.Width, change.Height),
        _ => change.Target != null && found.TryGetValue(change.Target.Key, out Control? target) && Place(control, target, change.Side, change.Height)
    };

    // ---- the names of the parts while the view is edited ----

    private List<ViewChange> applied = [];
    private Dictionary<Control, ViewPart>? names;
    private Dictionary<string, Control>? byName;

    // Every part is named by the place JoyPro gives it: read once in JoyPro's own layout when the mode starts.
    private void ReadNames()
    {
        if (names != null)
            return;
        names = new(ReferenceEqualityComparer.Instance);
        byName = new(StringComparer.Ordinal);
        foreach (Control part in ViewParts.AllParts(content))
        {
            if (ViewParts.Describe(part) is not { } name)
                continue;
            names[part] = name;
            byName.TryAdd(name.Key, part);
        }
    }

    // The name of a part in JoyPro's own layout, also when the user moved it (or what is around it).
    public ViewPart? NameOf(Control control)
    {
        if (names != null && names.TryGetValue(control, out ViewPart? name))
            return name;
        List<ViewChange> on = applied;
        bool edit = editing;
        Revert();
        name = ViewParts.Describe(control);
        Apply(on, edit);
        return name;
    }

    // JoyPro's own layout again.
    public void Revert()
    {
        applied = [];
        while (undo.TryPop(out Action? step))
            step();
        foreach (KeyValuePair<Control, IDisposable> value in rowValues)
            value.Value.Dispose();
        rowValues.Clear();
        hidden.Clear();
        rowParts.Clear();
        Listen(false);
    }

    private void Set<T>(Control control, StyledProperty<T> property, T value)
    {
        if (control.SetValue(property, value, BindingPriority.Animation) is { } set)
            undo.Push(set.Dispose);
    }

    private bool Hide(Control control)
    {
        if (!ViewParts.CanHide(control))
            return false;
        hidden.Add(control);
        if (editing)
        {
            Set(control, Visual.OpacityProperty, 0.3);
            return true;
        }
        // A hidden tab that is open: the first tab that still shows.
        if (control is TabItem { IsSelected: true, Parent: TabControl tabs } && tabs.Items.OfType<TabItem>().FirstOrDefault(t => !ReferenceEquals(t, control) && t.IsVisible) is { } next)
            tabs.SelectedItem = next;
        Set(control, Visual.IsVisibleProperty, false);
        return true;
    }

    private bool Resize(Control control, double? width, double? height)
    {
        if (ViewParts.HoldsKeptParts(control))
            return false;
        if (width is double w)
        {
            if (control.MinWidth > w)
                Set(control, Layoutable.MinWidthProperty, w);
            if (control.MaxWidth < w)
                Set(control, Layoutable.MaxWidthProperty, w);
            Set(control, Layoutable.WidthProperty, w);
            if (control.HorizontalAlignment == HorizontalAlignment.Stretch)
                Set(control, Layoutable.HorizontalAlignmentProperty, HorizontalAlignment.Left);
        }
        if (height is double h)
        {
            if (control.MinHeight > h)
                Set(control, Layoutable.MinHeightProperty, h);
            if (control.MaxHeight < h)
                Set(control, Layoutable.MaxHeightProperty, h);
            Set(control, Layoutable.HeightProperty, h);
            if (control.VerticalAlignment == VerticalAlignment.Stretch)
                Set(control, Layoutable.VerticalAlignmentProperty, VerticalAlignment.Top);
        }
        return true;
    }

    private bool Place(Control part, Control target, ViewSide side, double? height)
    {
        if (ReferenceEquals(part, target) || target.GetLogicalAncestors().Contains(part) || !ViewParts.CanMove(part) || !ViewParts.CanStandBeside(target) ||
            part.Parent is not Panel from)
            return false;

        // The part keeps its data at the new place (and never sees a moment without data: a list would drop its choice).
        Pin(part, from);
        int index = from.Children.IndexOf(part);
        from.Children.RemoveAt(index);
        undo.Push(() => from.Children.Insert(Math.Min(index, from.Children.Count), part));
        if (height is double keep && double.IsNaN(part.Height))
            Set(part, Layoutable.HeightProperty, keep);

        Panel to = (Panel)target.Parent!;
        bool after = side is ViewSide.Right or ViewSide.Bottom;
        bool sideways = side is ViewSide.Left or ViewSide.Right;
        bool inRow = to switch
        {
            StackPanel stack => stack.Orientation == Orientation.Horizontal == sideways,
            WrapPanel wrap => wrap.Orientation == Orientation.Horizontal == sideways,
            _ => false
        };
        int at = to.Children.IndexOf(target);
        if (inRow)
        {
            to.Children.Insert(at + (after ? 1 : 0), part);
            undo.Push(() => to.Children.Remove(part));
            return true;
        }

        // Beside a part of a grid (or across a stack): a group takes the target's place and holds both.
        PlacedGroup group = new();
        List<IDisposable> follows =
        [
            group.Bind(Grid.RowProperty, target.GetObservable(Grid.RowProperty)),
            group.Bind(Grid.ColumnProperty, target.GetObservable(Grid.ColumnProperty)),
            group.Bind(Grid.RowSpanProperty, target.GetObservable(Grid.RowSpanProperty)),
            group.Bind(Grid.ColumnSpanProperty, target.GetObservable(Grid.ColumnSpanProperty)),
            group.Bind(DockPanel.DockProperty, target.GetObservable(DockPanel.DockProperty)),
            group.Bind(Layoutable.HorizontalAlignmentProperty, target.GetObservable(Layoutable.HorizontalAlignmentProperty)),
            group.Bind(Layoutable.VerticalAlignmentProperty, target.GetObservable(Layoutable.VerticalAlignmentProperty)),
            group.Bind(Visual.ZIndexProperty, target.GetObservable(Visual.ZIndexProperty))
        ];
        IDisposable? held = Pin(target, to, keep: false);
        to.Children.RemoveAt(at);
        Set(part, DockPanel.DockProperty, side switch
        {
            ViewSide.Left => Dock.Left,
            ViewSide.Right => Dock.Right,
            ViewSide.Top => Dock.Top,
            _ => Dock.Bottom
        });
        group.Children.Add(part);
        group.Children.Add(target);
        to.Children.Insert(at, group);
        held?.Dispose();
        undo.Push(() =>
        {
            IDisposable? hold = Pin(target, to, keep: false);
            int place = to.Children.IndexOf(group);
            to.Children.RemoveAt(place);
            group.Children.Clear();
            to.Children.Insert(place, target);
            hold?.Dispose();
            foreach (IDisposable follow in follows)
                follow.Dispose();
        });
        return true;
    }

    // Holds the data of a control at what its place gives it. keep: until the view is taken off.
    private IDisposable? Pin(Control control, Panel place, bool keep = true)
    {
        if (control.IsSet(StyledElement.DataContextProperty))
            return null;
        IDisposable binding = control.Bind(StyledElement.DataContextProperty, place.GetObservable(StyledElement.DataContextProperty));
        Pinned.AddOrUpdate(control, binding);
        Release release = new(() =>
        {
            Pinned.Remove(control);
            binding.Dispose();
        });
        if (keep)
            undo.Push(release.Dispose);
        return release;
    }

    private sealed class Release(Action action) : IDisposable
    {
        private Action? action = action;

        public void Dispose()
        {
            action?.Invoke();
            action = null;
        }
    }

    // ---- rows of lists: hidden when they appear ----

    private static event Action<Control>? ControlLoaded;

    static ViewArranger()
    {
        Control.LoadedEvent.AddClassHandler<Control>((control, _) => ControlLoaded?.Invoke(control));
    }

    private void HideRows()
    {
        if (rowParts.Count == 0)
            return;
        Listen(true);
        HashSet<string> types = new(rowParts.Select(p => p.Type), StringComparer.Ordinal);
        foreach (Control control in content.GetVisualDescendants().OfType<Control>().Where(c => types.Contains(c.GetType().Name)).ToList())
            HideInRow(control);
    }

    private void Listen(bool on)
    {
        if (on == listening)
            return;
        listening = on;
        if (on)
            ControlLoaded += HideInRow;
        else
            ControlLoaded -= HideInRow;
    }

    private void HideInRow(Control control)
    {
        string type = control.GetType().Name;
        if (!rowParts.Any(p => string.Equals(p.Type, type, StringComparison.Ordinal) && ViewParts.FitsRow(p, control)) || rowValues.TryGetValue(control, out _))
            return;
        IDisposable? set = editing
            ? control.SetValue(Visual.OpacityProperty, 0.3, BindingPriority.Animation)
            : control.SetValue(Visual.IsVisibleProperty, false, BindingPriority.Animation);
        if (set != null)
            rowValues.Add(control, set);
    }

    // The window closes: no more listening.
    public void Detach() => Listen(false);
}
