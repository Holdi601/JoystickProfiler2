using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using JoyPro.DeviceReference;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using JoyPro.Gui.ViewModels;
using JoyPro.Gui.Views;
using SkiaSharp;
using Xunit;

namespace JoyPro.Gui.Tests;

// The picture bar (DevicePictureBar) in every place of the main window that shows a device, and in the layout window,
// rendered offscreen at 1280x800 and 2267x1250, light and dark: the Layout page, Bind on the picture, the Start page's
// device cards, Settings > Devices, the HUD designer (a device widget selected) and "Where is what?". Each place first
// as a new user sees it, then with an own picture of the Warthog stick picked. Opt-in (needs the whole application,
// run alone):
//   set JOYPRO_PICTURE_BAR_OUT=<folder> & dotnet test gui/JoyPro.Gui.Tests --filter DevicePictureBarRenderTests
// Files: picture-bar-<place>-<state>-<width>-<theme>.png.
[SupportedOSPlatform("windows")]
public sealed class DevicePictureBarRenderTests
{
    private const string Stick = AxisTuningTests.Stick;

    [Fact]
    public void RenderEveryPlace()
    {
        string? outDir = Environment.GetEnvironmentVariable("JOYPRO_PICTURE_BAR_OUT");
        if (string.IsNullOrWhiteSpace(outDir))
            return;
        Directory.CreateDirectory(outDir);
        string work = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "picture-bar-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        string? previousData = Environment.GetEnvironmentVariable("JOYPRO_DATA_DIR");
        Environment.SetEnvironmentVariable("JOYPRO_DATA_DIR", Path.Combine(work, "data"));
        DeviceReferenceService.CatalogFolderOverride = () => DeviceReferenceTests.ShippedCatalog;
        DeviceReferenceService.Reload();
        try
        {
            AvaloniaRenderThread.Run(() =>
            {
                string picture = LayoutRedesignRenderTests.ResolvePicture(work);
                LayoutRedesignRenderTests.LayoutFakeEngine fake = new(picture, work);
                MainWindowViewModel vm = AvaloniaRenderThread.Wait(LayoutRedesignRenderTests.CreateLoadedVmAsync(fake, work));
                LayoutWindowViewModel window = new(LayoutWindowRun(work), null, id => id, new LayoutWindowSettings { Game = "DCS", Aircraft = "F-16C_50" }, () => { }, false,
                    post: a => a(), workFolder: Path.Combine(work, "layout-window"));
                AvaloniaRenderThread.Wait(window.LoadAsync());
                for (int i = 0; i < 100 && window.IsWorking; i++)
                    AvaloniaRenderThread.Pump();
                try
                {
                    foreach (string state in new[] { "new", "own" })
                    {
                        if (state == "own")
                        {
                            AvaloniaRenderThread.Wait(LayoutRedesignRenderTests.LayoutPages.ShowAsync(vm, "view"));
                            DevicePictureItem bar = vm.LayoutDevicePicture ?? throw new InvalidOperationException("No picture bar on the Layout page.");
                            Assert.True(DevicePictures.UseOwnPicture(bar, OwnPhoto(Path.Combine(work, "my warthog.jpg"))), bar.Status);
                            AvaloniaRenderThread.Wait(vm.DevicePictureRefreshTask);
                            foreach (LayoutWindowDevice device in window.Devices)
                            {
                                if (device.PictureChoice != null)
                                    DevicePictures.Refresh(device.PictureChoice);
                            }
                        }
                        foreach ((string theme, ThemeVariant variant) in new[] { ("dark", ThemeVariant.Dark), ("light", ThemeVariant.Light) })
                        {
                            Application.Current!.RequestedThemeVariant = variant;
                            foreach ((int width, int height) in new[] { (1280, 800), (2267, 1250) })
                            {
                                foreach (string place in Places.Where(p => p != "layoutwindow"))
                                {
                                    AvaloniaRenderThread.Wait(ShowAsync(vm, place));
                                    AvaloniaRenderThread.Pump();
                                    RenderMain(vm, width, height, Path.Combine(outDir, "picture-bar-" + place + "-" + state + "-" + width + "-" + theme + ".png"));
                                }
                                if (Places.Contains("layoutwindow"))
                                    RenderLayoutWindow(window, width, height, Path.Combine(outDir, "picture-bar-layoutwindow-" + state + "-" + width + "-" + theme + ".png"));
                            }
                        }
                    }
                }
                finally
                {
                    vm.StopGameConfigWatcher();
                    Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
                }
            });
        }
        finally
        {
            Environment.SetEnvironmentVariable("JOYPRO_DATA_DIR", previousData);
            DeviceReferenceService.CatalogFolderOverride = () => null;
            DeviceReferenceService.Reload();
            try
            {
                Directory.Delete(work, true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    // JOYPRO_PICTURE_BAR_PLACES=layout,hud renders only these places.
    private static string[] Places => Environment.GetEnvironmentVariable("JOYPRO_PICTURE_BAR_PLACES") is { Length: > 0 } some
        ? some.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        : ["layout", "visualbind", "start", "devices", "hud", "layoutwindow"];

    private static async Task ShowAsync(MainWindowViewModel vm, string place)
    {
        if (place != "devices")
            vm.SettingsSearchText = string.Empty;
        switch (place)
        {
            case "layout":
                vm.OpenVisualAssignMode = false;
                await LayoutRedesignRenderTests.LayoutPages.ShowAsync(vm, "view");
                break;
            case "visualbind":
                await LayoutRedesignRenderTests.LayoutPages.ShowAsync(vm, "visualbind");
                break;
            case "start":
                vm.OpenVisualAssignMode = false;
                vm.CurrentStage = UiStage.Start;
                break;
            case "devices":
                vm.CurrentStage = UiStage.Settings;
                // Only Settings > Devices, so its cards are on the screen (found by a word of its own).
                foreach (SettingsSectionItem section in vm.SettingsSections)
                    section.IsExpanded = section.Id == "devices";
                vm.SettingsSearchText = "Replace";
                foreach (SettingsSectionItem section in vm.SettingsSections)
                {
                    section.MatchesSearch = section.Id == "devices";
                    section.OpenedBySearch = section.Id == "devices";
                }
                break;
            case "hud":
                vm.CurrentStage = UiStage.Hud;
                if (!vm.HudWidgets.Any(w => w.IsDevice))
                    await vm.LoadHudDevicesCommand.ExecuteAsync(null);
                await vm.HudPicturesTask;
                vm.SelectedHudWidget = vm.HudWidgets.FirstOrDefault(w => w.IsDevice && w.Device?.ModelId == "thrustmaster-warthog-stick") ?? vm.HudWidgets.FirstOrDefault(w => w.IsDevice);
                break;
        }
    }

    // A photo-like stand-in of the user's own picture (dark stick on a light table).
    private static string OwnPhoto(string file)
    {
        using SKBitmap bitmap = new(900, 1200);
        using (SKCanvas canvas = new(bitmap))
        {
            canvas.Clear(new SKColor(214, 206, 192));
            using SKPaint body = new() { Color = new SKColor(38, 40, 44), IsAntialias = true };
            canvas.DrawRoundRect(new SKRect(380, 260, 520, 1000), 60, 60, body);
            canvas.DrawOval(new SKRect(300, 140, 600, 420), body);
            canvas.DrawRoundRect(new SKRect(250, 980, 650, 1120), 30, 30, body);
            using SKPaint red = new() { Color = new SKColor(180, 30, 30), IsAntialias = true };
            canvas.DrawCircle(450, 220, 28, red);
        }
        using SKImage image = SKImage.FromBitmap(bitmap);
        using SKData data = image.Encode(SKEncodedImageFormat.Jpeg, 88);
        File.WriteAllBytes(file, data.ToArray());
        return file;
    }

    // The layout window's engine: the Warthog stick with its model id and a small sheet.
    private static SetupWizardViewModel.EngineRunner LayoutWindowRun(string work)
    {
        CalloutSheet sheet = new() { Width = 900, Height = 600, PictureX = 300, PictureY = 50, PictureWidth = 300, PictureHeight = 500 };
        CalloutTable buttons = new() { Id = "stick.trigger", Title = "Trigger", X = 20, Y = 40, Width = 260, Side = "left" };
        buttons.Rows.Add(new CalloutRow { Input = "JOY_BTN1", Label = "Trigger" });
        buttons.Rows.Add(new CalloutRow { Input = "JOY_BTN2", Label = "Weapon release" });
        sheet.Tables.Add(buttons);
        string sheetFile = Path.Combine(work, "01-stick.sheet.json");
        File.WriteAllText(sheetFile, sheet.ToJson());
        return (args, includeProfile, mutatesProfile, label, quiet) =>
        {
            string output = args.Contains("--live-data")
                ? "{\"Devices\":[{\"Device\":\"" + Stick.Replace("\\", "\\\\") + "\",\"Name\":\"Thrustmaster HOTAS Warthog Joystick\",\"Role\":\"main-stick\",\"Model\":\"thrustmaster-warthog-stick\",\"Picture\":\"\",\"Sheet\":\"" +
                  sheetFile.Replace("\\", "\\\\") + "\",\"Texts\":{\"JOY_BTN1\":[\"Gun\",\"Laser\"],\"JOY_BTN2\":[\"Weapon release\",\"\"]}}]}"
                : "{\"Games\":[{\"Game\":\"DCS\",\"Aircraft\":[\"F-16C_50\"]}]}";
            return Task.FromResult<EngineCommandResult?>(new EngineCommandResult { ExitCode = 0, StandardOutput = output, Arguments = args.ToArray() });
        };
    }

    private static void RenderMain(MainWindowViewModel vm, int width, int height, string file)
    {
        MainWindow main = new() { DataContext = vm, Width = width, Height = height };
        Render(main, (Control)main.Content!, width, height, file);
    }

    private static void RenderLayoutWindow(LayoutWindowViewModel vm, int width, int height, string file)
    {
        LayoutWindow window = new() { DataContext = vm, Width = width, Height = height };
        Render(window, (Control)window.Content!, width, height, file);
    }

    private static void Render(Window window, Control page, int width, int height, string file)
    {
        Size size = new(width, height);
        foreach (ListBox list in Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(window).OfType<ListBox>())
        {
            list.AutoScrollToSelectedItem = false;
            list.ItemsPanel = new Avalonia.Controls.Templates.FuncTemplate<Panel?>(() => new StackPanel());
        }
        RenderPanels.UnvirtualizeItemsControls(window);
        for (int pass = 0; pass < 6; pass++)
        {
            window.Measure(size);
            window.Arrange(new Rect(size));
            page.Measure(size);
            page.Arrange(new Rect(size));
            AvaloniaRenderThread.Pump();
        }
        IBrush background = window.TryFindResource("JP.PageBackgroundBrush", window.ActualThemeVariant, out object? found) && found is IBrush own
            ? own
            : new SolidColorBrush(window.ActualThemeVariant == ThemeVariant.Light ? Color.Parse("#F3F3F3") : Color.Parse("#202020"));
        using RenderTargetBitmap content = new(new PixelSize(width, height));
        content.Render(page);
        using RenderTargetBitmap bitmap = new(new PixelSize(width, height));
        using (DrawingContext context = bitmap.CreateDrawingContext())
        {
            context.FillRectangle(background, new Rect(size));
            context.DrawImage(content, new Rect(size), new Rect(size));
        }
        bitmap.Save(file);
        Assert.True(new FileInfo(file).Length > 1000);
    }
}
