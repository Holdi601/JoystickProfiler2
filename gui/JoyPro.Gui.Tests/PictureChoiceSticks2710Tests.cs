using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using JoyPro.Gui.Views.Controls;
using Xunit;

namespace JoyPro.Gui.Tests;

// (2.7.10, GitHub #12) "Images selected for layouts do not stick": the log of the report shows every maker's photo the
// tester picked on the Layout page turned back into "drawing" the moment he went on to the next device ("Picture of
// mfg-crosswind-v2: photo", 4 s later "...: drawing" with no pick of his). The picture bar (DevicePictureBar) is one
// control whose DataContext follows the shown device; when it switched to a device showing the drawing, the "JoyPro's
// drawing" radio button was checked first, the radio group unchecked "Original picture", and that unchecking was written
// back into the PREVIOUS device's item (ShowsPicture = false = choose the drawing), which kept "drawing" for its model.
// After a restart every model then showed JoyPro's drawing. A picture bar must only ever keep what the user checks.
[SupportedOSPlatform("windows")]
[Collection("ProcessEnvironment")]
public sealed class PictureChoiceSticks2710Tests : IDisposable
{
    private readonly string temp = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "picture-sticks-" + Guid.NewGuid().ToString("N"));
    private readonly string? previousData = Environment.GetEnvironmentVariable("JOYPRO_DATA_DIR");

    public PictureChoiceSticks2710Tests()
    {
        Directory.CreateDirectory(temp);
        Environment.SetEnvironmentVariable("JOYPRO_DATA_DIR", Path.Combine(temp, "data"));
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("JOYPRO_DATA_DIR", previousData);
        try
        {
            Directory.Delete(temp, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private sealed class Holder : INotifyPropertyChanged
    {
        private DevicePictureItem? item;

        public DevicePictureItem? Item
        {
            get => item;
            set
            {
                item = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Item)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    private static WriteableBitmap Photo() => new(new PixelSize(8, 8), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);

    // The tester's walk through his devices: the pedals' photo, the throttle's photo, the MFD's own picture, each picked
    // while it is shown, then the next device; the bar is bound like the Layout page's (DataContext="{Binding ...}").
    [Fact]
    public void PickedPictures_StayPicked_WhenTheBarGoesOnToTheNextDevice_AndAfterARestart()
    {
        AvaloniaRenderThread.Run(() =>
        {
            DevicePictureItem pedals = new("MFG Crosswind V2_3 {071D3320-0D8D-11f1-8001-444553540000}", "MFG Crosswind V2/3", "mfg-crosswind-v2", []) { Picture = Photo() };
            DevicePictureItem throttle = new("VPC MongoosT-50CM3 {072C2740-0D8D-11f1-8021-444553540000}", "VPC MongoosT-50CM3", "virpil-mongoost-50cm3-throttle", []) { Picture = Photo() };
            DevicePictureItem mfd = new("WINCTRL CarrierAce MFD C {072C0030-0D8D-11f1-8020-444553540000}", "WINCTRL CarrierAce MFD C", "winwing-mfd1", []) { Picture = Photo(), OwnPicture = Photo() };
            DevicePictureItem panel = new("WINCTRL F18 TAKEOFF PANEL {072C4E50-0D8D-11f1-8024-444553540000}", "WINCTRL F18 TAKEOFF PANEL", "winwing-f18-takeoff-panel", []) { Picture = Photo() };
            Holder holder = new();
            DevicePictureBar bar = new();
            bar.Bind(Control.DataContextProperty, new Binding(nameof(Holder.Item)));
            using HiddenWindow window = HiddenWindow.Create(new Window { DataContext = holder, Content = new Border { Child = bar } }, new Size(900, 200));

            holder.Item = pedals;
            window.Settle();
            pedals.ShowsPicture = true;
            holder.Item = throttle;
            window.Settle();
            throttle.ShowsPicture = true;
            holder.Item = mfd;
            window.Settle();
            mfd.ShowsOwn = true;
            // The panel shows JoyPro's drawing: the bar's drawing button is checked for it, nobody else's.
            holder.Item = panel;
            window.Settle();
            holder.Item = pedals;
            window.Settle();
            holder.Item = panel;
            window.Settle();

            Assert.Equal(DevicePictureChoice.Photo, DevicePictureChoice.ModeOf("mfg-crosswind-v2", pedals.Device));
            Assert.Equal(DevicePictureChoice.Photo, DevicePictureChoice.ModeOf("virpil-mongoost-50cm3-throttle", throttle.Device));
            Assert.Equal(DevicePictureChoice.Own, DevicePictureChoice.ModeOf("winwing-mfd1", mfd.Device));
            Assert.Equal(string.Empty, DevicePictureChoice.ModeOf("winwing-f18-takeoff-panel", panel.Device));
            Assert.Equal(DevicePictureChoice.Photo, pedals.Mode);
            Assert.Equal(DevicePictureChoice.Photo, throttle.Mode);
            Assert.Equal(DevicePictureChoice.Own, mfd.Mode);

            // The user's own switch back to the drawing is still kept.
            holder.Item = throttle;
            window.Settle();
            throttle.ShowsDrawing = true;
            holder.Item = pedals;
            window.Settle();
            Assert.Equal(DevicePictureChoice.Drawing, DevicePictureChoice.ModeOf("virpil-mongoost-50cm3-throttle", throttle.Device));
            Assert.Equal(DevicePictureChoice.Photo, DevicePictureChoice.ModeOf("mfg-crosswind-v2", pedals.Device));
        });
        // A restart reads the same file.
        Assert.Contains("\"mfg-crosswind-v2\": \"photo\"", File.ReadAllText(DevicePictureChoice.File()), StringComparison.Ordinal);
    }
}
