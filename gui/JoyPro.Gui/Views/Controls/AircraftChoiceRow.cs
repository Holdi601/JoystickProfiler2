using System;
using Avalonia;
using Avalonia.Controls;

namespace JoyPro.Gui.Views.Controls;

// One aircraft row of the aircraft list (AircraftSelectorPanel): the aircraft, the action's title there and a marker
// ("differs", "near" ...). Wide enough: three columns, the aircraft in a fixed column (PlaneWidth) so the titles line up,
// the title takes the rest (at least TitleMinWidth) and wraps at words. Narrower (an action card on the Relations page
// is about 450 px wide at 1920 px, less at 1280 px or with a bigger text size): the aircraft and the marker on the first
// line, the title on the full width below it. Before 2.7.11 the aircraft column kept its 140 px in a narrow card and the
// title was squeezed into a few letters per line ("AN/ ASG -31 Sig ht").
// Children: [0] the aircraft, [1] the title, [2] the marker (optional, may be hidden).
public sealed class AircraftChoiceRow : Panel
{
    public static readonly StyledProperty<double> PlaneWidthProperty =
        AvaloniaProperty.Register<AircraftChoiceRow, double>(nameof(PlaneWidth), 140);

    public static readonly StyledProperty<double> TitleMinWidthProperty =
        AvaloniaProperty.Register<AircraftChoiceRow, double>(nameof(TitleMinWidth), 180);

    public static readonly StyledProperty<double> ColumnSpacingProperty =
        AvaloniaProperty.Register<AircraftChoiceRow, double>(nameof(ColumnSpacing), 8);

    static AircraftChoiceRow()
    {
        AffectsMeasure<AircraftChoiceRow>(PlaneWidthProperty, TitleMinWidthProperty, ColumnSpacingProperty);
    }

    public double PlaneWidth
    {
        get => GetValue(PlaneWidthProperty);
        set => SetValue(PlaneWidthProperty, value);
    }

    public double TitleMinWidth
    {
        get => GetValue(TitleMinWidthProperty);
        set => SetValue(TitleMinWidthProperty, value);
    }

    public double ColumnSpacing
    {
        get => GetValue(ColumnSpacingProperty);
        set => SetValue(ColumnSpacingProperty, value);
    }

    // True while the title is on its own line below the aircraft (read by the layout tests).
    public bool IsStacked { get; private set; }

    private Control? Plane => Children.Count > 0 ? Children[0] : null;

    private Control? Title => Children.Count > 1 ? Children[1] : null;

    private Control? Marker => Children.Count > 2 && Children[2].IsVisible ? Children[2] : null;

    protected override Size MeasureOverride(Size availableSize)
    {
        Control? plane = Plane, title = Title, marker = Marker;
        if (plane == null)
            return default;
        double spacing = ColumnSpacing;
        Size unlimited = new(double.PositiveInfinity, double.PositiveInfinity);
        marker?.Measure(unlimited);
        double markerSlot = marker != null ? marker.DesiredSize.Width + spacing : 0;
        double width = double.IsFinite(availableSize.Width)
            ? availableSize.Width
            : PlaneWidth + spacing + Math.Max(TitleMinWidth, Natural(title)) + markerSlot;
        IsStacked = width < PlaneWidth + spacing + TitleMinWidth + markerSlot;
        if (!IsStacked)
        {
            plane.Measure(new Size(PlaneWidth, double.PositiveInfinity));
            title?.Measure(new Size(Math.Max(0, width - PlaneWidth - spacing - markerSlot), double.PositiveInfinity));
            double h = Math.Max(plane.DesiredSize.Height, Math.Max(title?.DesiredSize.Height ?? 0, marker?.DesiredSize.Height ?? 0));
            return new Size(width, h);
        }
        plane.Measure(new Size(Math.Max(0, width - markerSlot), double.PositiveInfinity));
        title?.Measure(new Size(width, double.PositiveInfinity));
        double first = Math.Max(plane.DesiredSize.Height, marker?.DesiredSize.Height ?? 0);
        double titleHeight = title != null && title.IsVisible ? title.DesiredSize.Height : 0;
        return new Size(width, first + (titleHeight > 0 ? 2 + titleHeight : 0));
    }

    private static double Natural(Control? control)
    {
        if (control == null)
            return 0;
        control.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return control.DesiredSize.Width;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Control? plane = Plane, title = Title, marker = Marker;
        if (plane == null)
            return finalSize;
        double spacing = ColumnSpacing;
        double width = finalSize.Width;
        double markerWidth = marker?.DesiredSize.Width ?? 0;
        double markerSlot = marker != null ? markerWidth + spacing : 0;
        if (!IsStacked)
        {
            double h = finalSize.Height;
            double titleWidth = Math.Max(0, width - PlaneWidth - spacing - markerSlot);
            plane.Arrange(new Rect(0, (h - plane.DesiredSize.Height) / 2, PlaneWidth, plane.DesiredSize.Height));
            if (title != null)
                title.Arrange(new Rect(PlaneWidth + spacing, (h - title.DesiredSize.Height) / 2, titleWidth, title.DesiredSize.Height));
            if (marker != null)
                marker.Arrange(new Rect(width - markerWidth, (h - marker.DesiredSize.Height) / 2, markerWidth, marker.DesiredSize.Height));
            return finalSize;
        }
        double first = Math.Max(plane.DesiredSize.Height, marker?.DesiredSize.Height ?? 0);
        plane.Arrange(new Rect(0, (first - plane.DesiredSize.Height) / 2, Math.Max(0, width - markerSlot), plane.DesiredSize.Height));
        if (marker != null)
            marker.Arrange(new Rect(width - markerWidth, (first - marker.DesiredSize.Height) / 2, markerWidth, marker.DesiredSize.Height));
        if (title != null)
            title.Arrange(new Rect(0, first + 2, width, title.DesiredSize.Height));
        return finalSize;
    }
}
