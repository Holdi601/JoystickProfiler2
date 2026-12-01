using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using JoyPro.Gui.Models;

namespace JoyPro.Gui.Views.Controls;

// The wizard's review picture (2.7.6): the device fitted into the panel with a numbered round mark on every control
// that has a function; the list beside it carries the same numbers. The marks are drawn at a fixed size on screen (13 px
// numbers), so they stay readable however small the window makes the picture (a whole callout sheet squeezed into a
// 1280 pixel window had 5 px labels). The selected row's mark is larger and ringed. Without spots it shows the picture
// alone (the whole callout sheet), fitted.
public sealed class SpotPicture : Control
{
    public static readonly StyledProperty<IImage?> SourceProperty =
        AvaloniaProperty.Register<SpotPicture, IImage?>(nameof(Source));

    public static readonly StyledProperty<IReadOnlyList<SetupSpot>?> SpotsProperty =
        AvaloniaProperty.Register<SpotPicture, IReadOnlyList<SetupSpot>?>(nameof(Spots));

    // The picture's width / height the spots were measured on (0 = the picture's own).
    public static readonly StyledProperty<double> AspectProperty =
        AvaloniaProperty.Register<SpotPicture, double>(nameof(Aspect));

    public static readonly StyledProperty<int> SelectedNumberProperty =
        AvaloniaProperty.Register<SpotPicture, int>(nameof(SelectedNumber));

    static SpotPicture()
    {
        AffectsRender<SpotPicture>(SourceProperty, SpotsProperty, AspectProperty, SelectedNumberProperty);
    }

    public IImage? Source
    {
        get => GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    public IReadOnlyList<SetupSpot>? Spots
    {
        get => GetValue(SpotsProperty);
        set => SetValue(SpotsProperty, value);
    }

    public double Aspect
    {
        get => GetValue(AspectProperty);
        set => SetValue(AspectProperty, value);
    }

    public int SelectedNumber
    {
        get => GetValue(SelectedNumberProperty);
        set => SetValue(SelectedNumberProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        Rect bounds = new(Bounds.Size);
        if (Source is not { } image || image.Size.Width <= 0 || image.Size.Height <= 0 || bounds.Width <= 0 || bounds.Height <= 0)
            return;
        double aspect = Aspect > 0 ? Aspect : image.Size.Width / image.Size.Height;
        double width = Math.Min(bounds.Width, bounds.Height * aspect);
        double height = width / aspect;
        Rect target = new((bounds.Width - width) / 2, (bounds.Height - height) / 2, width, height);
        using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality }))
            context.DrawImage(image, new Rect(image.Size), target);
        if (Spots is not { Count: > 0 } spots)
            return;
        IBrush fill = Brush("JP.AccentBrush", Color.Parse("#2F7BEA"));
        IBrush text = Brush("JP.OnAccentTextBrush", Colors.White);
        Pen ring = new(new SolidColorBrush(Color.FromArgb(230, 255, 255, 255)), 1.5);
        Pen selectedRing = new(new SolidColorBrush(Color.Parse("#FFC83D")), 3);
        Typeface face = new(FontFamily.Default, FontStyle.Normal, FontWeight.Bold);
        SetupSpot? selected = null;
        foreach (SetupSpot spot in spots)
        {
            if (spot.Number == SelectedNumber)
            {
                selected = spot;
                continue;
            }
            Mark(context, spot, target, 11, 13, fill, text, ring, face);
        }
        // (the selected one on top of its neighbours)
        if (selected != null)
            Mark(context, selected, target, 15, 15, fill, text, selectedRing, face);
    }

    private static void Mark(DrawingContext context, SetupSpot spot, Rect target, double radius, double fontSize, IBrush fill, IBrush text, IPen ring, Typeface face)
    {
        Point centre = new(target.X + spot.X * target.Width, target.Y + spot.Y * target.Height);
        FormattedText number = new(spot.Number.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, fontSize, text);
        // Two digits get a wider mark.
        double rx = Math.Max(radius, number.Width / 2 + 4);
        context.DrawEllipse(fill, ring, centre, rx, radius);
        context.DrawText(number, new Point(centre.X - number.Width / 2, centre.Y - number.Height / 2));
    }

    private IBrush Brush(string key, Color fallback) =>
        this.TryFindResource(key, ActualThemeVariant, out object? found) && found is IBrush brush ? brush : new SolidColorBrush(fallback);
}
