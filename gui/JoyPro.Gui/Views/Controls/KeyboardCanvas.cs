using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using JoyPro.DeviceReference;
using JoyPro.Gui.ViewModels;

namespace JoyPro.Gui.Views.Controls;

// The keyboard or the mouse of the Layout page (KeyboardPainter draws it, the same as the engine's cheat sheets). It is
// as wide as its place; where a key would get too small for text, the arrow and number keys go below the letters and the
// page scrolls. A click selects a key, the arrow keys go to the next one, resting on a key tells everything on it.
public sealed class KeyboardCanvas : Control
{
    // The smallest key (pixels) before the blocks go below each other, and the largest.
    private const double SmallKey = 54, LargeKey = 88, LargeNarrowKey = 68, LetterRows = 6.45, SmallestShrunk = 60, Edge = 8;

    public static readonly StyledProperty<KeyboardViewModel?> ModelProperty = AvaloniaProperty.Register<KeyboardCanvas, KeyboardViewModel?>(nameof(Model));

    private readonly Dictionary<(string, double, bool), double> widths = [];
    private string hover = string.Empty;
    private bool narrow;
    private double unit = SmallKey, left = Edge;

    static KeyboardCanvas()
    {
        FocusableProperty.OverrideDefaultValue<KeyboardCanvas>(true);
        ClipToBoundsProperty.OverrideDefaultValue<KeyboardCanvas>(true);
    }

    public KeyboardCanvas() => ActualThemeVariantChanged += (_, _) => InvalidateVisual();

    public KeyboardViewModel? Model
    {
        get => GetValue(ModelProperty);
        set => SetValue(ModelProperty, value);
    }

    internal double Unit => unit;

    internal bool IsNarrow => narrow;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ModelProperty)
        {
            if (change.OldValue is KeyboardViewModel old)
                old.Redraw -= OnRedraw;
            if (change.NewValue is KeyboardViewModel model)
                model.Redraw += OnRedraw;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    // The height of the scrolling place around the drawing while no key is picked (0: unknown): the picked key's panel
    // takes room, but the keys keep their size.
    private double roomHeight;
    private string shownSelection = string.Empty;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (this.FindAncestorOfType<ScrollViewer>() is { } scroll)
        {
            scroll.SizeChanged += OnRoomChanged;
            roomHeight = scroll.Bounds.Height;
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (this.FindAncestorOfType<ScrollViewer>() is { } scroll)
            scroll.SizeChanged -= OnRoomChanged;
    }

    private void OnRoomChanged(object? sender, SizeChangedEventArgs e)
    {
        if (Model?.SelectedKey.Length > 0)
        {
            // The picked key stays in view above its panel.
            Dispatcher.UIThread.Post(ShowSelection, DispatcherPriority.Background);
            return;
        }
        roomHeight = e.NewSize.Height;
        InvalidateMeasure();
    }

    private void OnRedraw(object? sender, EventArgs e)
    {
        InvalidateMeasure();
        InvalidateVisual();
        string selected = Model?.SelectedKey ?? string.Empty;
        if (selected == shownSelection)
            return;
        shownSelection = selected;
        // The panel under the keyboard opens first, then the key comes into view above it.
        if (selected.Length > 0)
            Dispatcher.UIThread.Post(ShowSelection, DispatcherPriority.Background);
    }

    private void ShowSelection()
    {
        if (Model is { } model && model.Drawn(narrow).Board.Part(model.SelectedKey) is { } part)
            this.BringIntoView(RectOf(part).Inflate(12));
    }

    private Rect RectOf(KeyPart part) => new(left + part.X * unit, Edge + part.Y * unit, part.W * unit, (part.HasSecond ? part.Y2 + part.H2 - part.Y : part.H) * unit);

    // Unit and arrangement for a width.
    private void Arrange(double width)
    {
        if (Model == null)
            return;
        double room = Math.Max(200, width - 2 * Edge);
        narrow = false;
        KeyboardBoard board = Model.Drawn(false).Board;
        unit = room / board.Width;
        if (unit < SmallKey && !board.IsMouse)
        {
            KeyboardBoard below = Model.Drawn(true).Board;
            if (below.Width < board.Width)
            {
                narrow = true;
                board = below;
                unit = room / board.Width;
            }
        }
        unit = Math.Min(unit, board.IsMouse ? 74 : narrow ? LargeNarrowKey : LargeKey);
        // Shown whole when a little smaller is enough for it (of the narrow arrangement: the letters).
        double fits = (roomHeight - 2 * Edge - Margin.Top - Margin.Bottom - 1) / (narrow ? LetterRows : board.Height);
        if (roomHeight > 0 && fits < unit && fits >= (board.IsMouse ? 44 : narrow ? 64 : SmallestShrunk))
            unit = fits;
        else if (roomHeight > 0 && board.IsMouse)
            unit = Math.Min(unit, 52);
        left = Math.Max(Edge, (width - board.Width * unit) / 2);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Model == null)
            return default;
        double width = double.IsInfinity(availableSize.Width) ? 1200 : availableSize.Width;
        Arrange(width);
        return new Size(width, Model.Drawn(narrow).Board.Height * unit + 2 * Edge);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Arrange(finalSize.Width);
        return finalSize;
    }

    public override void Render(DrawingContext context)
    {
        if (Model == null)
            return;
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        (KeyboardBoard board, List<KeyCell> cells) = Model.Drawn(narrow);
        new KeyboardPainter(new Surface(context, widths), Palette(), unit, left, Edge) { Selected = Model.SelectedKey, Hover = hover }.Draw(board, cells);
        if (IsFocused && Model.SelectedKey.Length == 0 && board.Parts.Count > 0)
            context.DrawRectangle(null, new Pen(Brush("JP.AccentBrush", 0xFF2563EB)), new Rect(Bounds.Size).Deflate(1), 8, 8);
    }

    // ---- pointer and keys ----

    private KeyPart? PartAt(Point point) => Model?.Drawn(narrow).Board.At((point.X - left) / unit, (point.Y - Edge) / unit);

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        SetHover(PartAt(e.GetPosition(this))?.Id ?? string.Empty);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        SetHover(string.Empty);
    }

    private void SetHover(string key)
    {
        if (hover == key)
            return;
        hover = key;
        Cursor = key.Length > 0 ? new Cursor(StandardCursorType.Hand) : null;
        // A new key closes the tip of the last one; the new one comes after the usual wait.
        ToolTip.SetIsOpen(this, false);
        ToolTip.SetTip(this, key.Length > 0 && Model != null ? new TextBlock { Text = Model.TipOf(key), TextWrapping = TextWrapping.Wrap, MaxWidth = 460 } : null);
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Model == null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;
        Focus();
        if (PartAt(e.GetPosition(this)) is { } part)
            Model.Select(part.Id);
        else
            Model.SelectedKey = string.Empty;
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Model == null || e.KeyModifiers != Avalonia.Input.KeyModifiers.None)
            return;
        if (e.Key == Key.Escape && Model.HasSelection)
        {
            Model.SelectedKey = string.Empty;
            e.Handled = true;
            return;
        }
        (int dx, int dy) = e.Key switch { Key.Left => (-1, 0), Key.Right => (1, 0), Key.Up => (0, -1), Key.Down => (0, 1), _ => (0, 0) };
        if (dx == 0 && dy == 0)
            return;
        e.Handled = true;
        KeyboardBoard board = Model.Drawn(narrow).Board;
        KeyPart? from = board.Part(Model.SelectedKey);
        KeyPart? next = from == null ? board.Parts.FirstOrDefault() : Next(board, from, dx, dy);
        if (next != null)
            Model.SelectedKey = next.Id;
    }

    // The nearest key in a direction; a key in the same row (column) before one beside it.
    internal static KeyPart? Next(KeyboardBoard board, KeyPart from, int dx, int dy)
    {
        double x = from.X + from.W / 2, y = from.Y + from.H / 2;
        return board.Parts.Where(p => p != from)
            .Select(p => (Part: p, Along: dx != 0 ? (p.X + p.W / 2 - x) * dx : (p.Y + p.H / 2 - y) * dy, Aside: dx != 0 ? Math.Abs(p.Y + p.H / 2 - y) : Math.Max(0, Math.Max(p.X - x, x - p.X - p.W))))
            .Where(c => c.Along > 0.4 && c.Aside < (dx != 0 ? 0.6 : 2.5)).OrderBy(c => c.Along + c.Aside * 3).Select(c => c.Part).FirstOrDefault();
    }

    protected override void OnGotFocus(GotFocusEventArgs e)
    {
        base.OnGotFocus(e);
        InvalidateVisual();
    }

    protected override void OnLostFocus(Avalonia.Interactivity.RoutedEventArgs e)
    {
        base.OnLostFocus(e);
        InvalidateVisual();
    }

    // ---- colours: the theme's ----

    private IBrush Brush(string key, uint fallback) =>
        this.TryFindResource(key, ActualThemeVariant, out object? found) && found is IBrush brush ? brush : new SolidColorBrush(Color.FromUInt32(fallback));

    private KeyboardPalette Palette()
    {
        KeyboardPalette palette = KeyboardPalette.Sheet(ActualThemeVariant == ThemeVariant.Dark);
        palette.Key = Of("JP.KeycapBrush", palette.Key);
        palette.KeyBorder = Of("JP.KeycapBorderBrush", palette.KeyBorder);
        palette.Label = Of("JP.KeycapTextBrush", palette.Label);
        palette.Muted = Of("JP.TextMutedBrush", palette.Muted);
        palette.Selected = Of("JP.TextBrush", palette.Selected);
        palette.Hover = Of("JP.AccentTextBrush", palette.Hover);
        return palette;

        uint Of(string key, uint fallback) => Brush(key, fallback) is ISolidColorBrush { Color.A: 255 } solid ? solid.Color.ToUInt32() : fallback;
    }

    // ---- the picture ----

    // The keyboard as it is shown (filters, modifiers) as a PNG, with a heading and the legend.
    public static void SavePicture(KeyboardViewModel model, string path, string heading, bool dark)
    {
        const double size = 92, margin = 36, head = 74, foot = 44;
        (KeyboardBoard board, List<KeyCell> cells) = model.Drawn(false);
        KeyboardPalette palette = KeyboardPalette.Sheet(dark);
        double width = board.Width * size + 2 * margin, height = board.Height * size + head + foot + margin;
        using RenderTargetBitmap bitmap = new(new PixelSize((int)Math.Ceiling(width * 1.5), (int)Math.Ceiling(height * 1.5)), new Vector(144, 144));
        using (DrawingContext context = bitmap.CreateDrawingContext())
        {
            context.FillRectangle(new SolidColorBrush(Color.FromUInt32(dark ? 0xFF0F1829 : 0xFFF4F7FB)), new Rect(0, 0, width, height));
            Surface surface = new(context, []);
            surface.Text(KeyText.Line(heading, width - 2 * margin, 28, true, surface), margin, 22, 28, true, palette.Label);
            new KeyboardPainter(surface, palette, size, margin, head) { MaxText = 17, MinText = 10 }.Draw(board, cells);
            double x = margin, y = head + board.Height * size + 18;
            foreach ((KeyState state, string text) in model.Legend())
            {
                KeyboardPainter.Swatch(surface, palette, state, x, y, 20);
                surface.Text(text, x + 28, y + 1, 15, false, palette.Label);
                x += 28 + surface.Measure(text, 15, false) + 30;
            }
        }
        using FileStream file = File.Create(path);
        bitmap.Save(file);
    }

    // KeyboardPainter's drawing on Avalonia.
    internal sealed class Surface(DrawingContext context, Dictionary<(string, double, bool), double> widths) : IKeyboardSurface
    {
        private static readonly FontFamily Font = SheetStyleLook.SheetFont(null);
        private static readonly Typeface Regular = new(Font, FontStyle.Normal, FontWeight.Normal), Bold = new(Font, FontStyle.Normal, FontWeight.SemiBold);

        private static FormattedText Format(string text, double size, bool bold, IBrush? brush) => new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, bold ? Bold : Regular, size, brush);

        public double Measure(string text, double size, bool bold)
        {
            if (!widths.TryGetValue((text, size, bold), out double width))
            {
                if (widths.Count > 20000)
                    widths.Clear();
                widths[(text, size, bold)] = width = Format(text, size, bold, null).WidthIncludingTrailingWhitespace;
            }
            return width;
        }

        public void Text(string text, double x, double y, double size, bool bold, uint color)
        {
            // Arrows come from another font: every text stands on the line of the sheet's font.
            FormattedText shown = Format(text, size, bold, Solid(color));
            context.DrawText(shown, new Point(x, y + Format("A", size, bold, null).Baseline - shown.Baseline));
        }

        public void Line(double x1, double y1, double x2, double y2, uint color, double thickness) =>
            context.DrawLine(new Pen(Solid(color), thickness, null, PenLineCap.Round), new Point(x1, y1), new Point(x2, y2));

        public void Polygon(double[] points, double[] radii, uint fill, uint stroke, double thickness, bool dashed)
        {
            StreamGeometry geometry = new();
            using (StreamGeometryContext g = geometry.Open())
            {
                int count = points.Length / 2;
                for (int i = 0; i < count; i++)
                {
                    Point p = At(i), from = Toward(p, At(i - 1), radii[i]), to = Toward(p, At(i + 1), radii[i]);
                    if (i == 0)
                        g.BeginFigure(from, true);
                    else
                        g.LineTo(from);
                    // A quarter circle of a right corner.
                    const double k = 0.5523;
                    g.CubicBezierTo(from + (p - from) * k, to + (p - to) * k, to);
                }
                g.EndFigure(true);

                Point At(int i) => new(points[(i + count) % count * 2], points[(i + count) % count * 2 + 1]);
            }
            IPen? pen = thickness > 0 && stroke != 0 ? new Pen(Solid(stroke), thickness, dashed ? new DashStyle([3, 2.2], 0) : null) : null;
            context.DrawGeometry(fill != 0 ? Solid(fill) : null, pen, geometry);
        }

        private static Point Toward(Point p, Point other, double radius)
        {
            Vector way = other - p;
            double length = way.Length;
            return length < 0.01 ? p : p + way * (Math.Min(radius, length / 2) / length);
        }

        private static SolidColorBrush Solid(uint color) => new(Color.FromUInt32(color));
    }
}

// The legend's little key in a state's look.
public sealed class KeyStateSwatch : Control
{
    public static readonly StyledProperty<KeyState> StateProperty = AvaloniaProperty.Register<KeyStateSwatch, KeyState>(nameof(State));

    static KeyStateSwatch() => AffectsRender<KeyStateSwatch>(StateProperty);

    public KeyStateSwatch()
    {
        Width = 18;
        Height = 18;
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    public KeyState State
    {
        get => GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }

    public override void Render(DrawingContext context) =>
        KeyboardPainter.Swatch(new KeyboardCanvas.Surface(context, []), KeyboardPalette.Sheet(ActualThemeVariant == ThemeVariant.Dark), State, 0, 0, Bounds.Width);
}
