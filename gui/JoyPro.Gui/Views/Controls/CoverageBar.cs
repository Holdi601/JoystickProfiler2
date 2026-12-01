using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace JoyPro.Gui.Views.Controls;

// A thin bar of a share in % (the plan's coverage tree): the fill in Foreground on a track in Background, drawn
// directly. The theme's ProgressBar kept an empty indicator inside the tree's items (grey on grey in both themes).
public sealed class CoverageBar : Control
{
    public static readonly StyledProperty<double> ValueProperty = AvaloniaProperty.Register<CoverageBar, double>(nameof(Value));

    public static readonly StyledProperty<IBrush?> ForegroundProperty = AvaloniaProperty.Register<CoverageBar, IBrush?>(nameof(Foreground));

    public static readonly StyledProperty<IBrush?> BackgroundProperty = AvaloniaProperty.Register<CoverageBar, IBrush?>(nameof(Background));

    static CoverageBar()
    {
        AffectsRender<CoverageBar>(ValueProperty, ForegroundProperty, BackgroundProperty);
    }

    // 0 to 100.
    public double Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    public IBrush? Background
    {
        get => GetValue(BackgroundProperty);
        set => SetValue(BackgroundProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize) => new(0, Math.Max(MinHeight, double.IsNaN(Height) ? 6 : Height));

    public override void Render(DrawingContext context)
    {
        Rect bounds = new(Bounds.Size);
        if (bounds.Width <= 0 || bounds.Height <= 0)
            return;
        double radius = bounds.Height / 2;
        if (Background != null)
            context.DrawRectangle(Background, null, bounds, radius, radius);
        double share = Math.Clamp(Value, 0, 100) / 100;
        if (share > 0 && Foreground != null)
            context.DrawRectangle(Foreground, null, new Rect(0, 0, Math.Max(bounds.Height, bounds.Width * share), bounds.Height), radius, radius);
    }
}
