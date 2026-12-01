using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace JoyPro.Gui.Views;

// The device card over the Layout page's picture (its name, its pictures, its icon, its alias). (2.7.6: at 1280 x 800 the
// picture area is about 300 pixels high and the full card covered the top of the drawing; the drawing sat small under it.)
// A low picture area shows the card's title row only, with an arrow that opens the rest until another device is shown;
// the tables' sheet then starts right under the title row.
public partial class MainWindow
{
    private const double LowCanvasArea = 460;
    private bool layoutDeviceCardOpened;
    private string? layoutDeviceCardDevice;

    private void InitLayoutDeviceCard()
    {
        LayoutCanvasArea.SizeChanged += (_, _) => UpdateLayoutDeviceCard();
        // (another device: the card starts closed again)
        LayoutDeviceCardTitle.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBlock.TextProperty)
                UpdateLayoutDeviceCard();
        };
    }

    private void UpdateLayoutDeviceCard()
    {
        string? device = LayoutDeviceCardTitle.Text;
        if (device != layoutDeviceCardDevice)
        {
            layoutDeviceCardDevice = device;
            layoutDeviceCardOpened = false;
        }
        double height = LayoutCanvasArea.Bounds.Height;
        bool low = height > 0 && height < LowCanvasArea;
        LayoutDeviceCardMore.IsVisible = low;
        LayoutDeviceCardMore.Tag = this.FindResource(layoutDeviceCardOpened ? "Icon.ChevronUp" : "Icon.ChevronDown");
        LayoutDeviceCardDetails.IsVisible = !low || layoutDeviceCardOpened;
        LayoutCalloutCanvas.TopInset = low && !layoutDeviceCardOpened ? 48 : 104;
    }

    private void LayoutDeviceCardMoreClicked(object? sender, RoutedEventArgs e)
    {
        layoutDeviceCardOpened = !layoutDeviceCardOpened;
        UpdateLayoutDeviceCard();
    }
}
