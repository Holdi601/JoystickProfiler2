using System;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.VisualTree;
using JoyPro.Gui.ViewModels;
using JoyPro.Gui.Views;
using Xunit;

namespace JoyPro.Gui.Tests;

// 2.7.10: the axis response with the four layers (a device axis curve on the collective's axis, the relation curve that
// inherits it) and "Follow the curve of" (the pedals follow the collective), dark and light; the texts in texts.txt.
// Real engine; only when JOYPRO_AXISLAYER_RENDER_OUT names the folder.
[Collection("ProcessEnvironment")]
[SupportedOSPlatform("windows")]
public sealed class AxisLayersRenderTests
{
    [Fact]
    public void Render()
    {
        string? outDir = Environment.GetEnvironmentVariable("JOYPRO_AXISLAYER_RENDER_OUT");
        if (string.IsNullOrWhiteSpace(outDir) || SameMeaningRealEngineTests.Engine() == null)
            return;
        Directory.CreateDirectory(outDir);
        StringBuilder texts = new();
        AvaloniaRenderThread.Run(() =>
        {
            AxisTuningAppliesToTests.Setup setup = AvaloniaRenderThread.Wait(AxisTuningAppliesToTests.CreateAsync())!;
            try
            {
                string device = AvaloniaRenderThread.Wait(setup.RunAsync("devices", "axis-curve", "set", AxisTuningAppliesToTests.Throttle, "JOY_Z", "--deadzone", "0.06", "--curvature", "0.3", "--text"));
                texts.AppendLine("device set: " + device);
                string link = AvaloniaRenderThread.Wait(setup.RunAsync("binds", "tuning", "link", AxisTuningAppliesToTests.Pedals, "--to", AxisTuningAppliesToTests.Collective, "--text"));
                texts.AppendLine("link: " + link);

                void Shot(MainWindowViewModel vm, string name)
                {
                    AvaloniaRenderThread.Wait(AxisTuningAppliesToTests.SettleAsync(vm));
                    texts.AppendLine("--- " + name);
                    foreach (var row in vm.AxisTuningScopes.Where(r => r.IsShown))
                        texts.AppendLine((row.IsChecked ? "[x] " : "[ ] ") + (row.IsAircraft ? "    " : string.Empty) + row.Label + "  |  " + row.UsesText + "  |  tip: " + row.UsesTip);
                    texts.AppendLine("status: " + vm.AxisTuningStatus);
                    texts.AppendLine("plan: " + vm.AxisTuningSavePlanText);
                    texts.AppendLine("follow: " + vm.AxisTuningFollowText + " | followers: " + vm.AxisTuningFollowersText + " | picker " + vm.IsAxisTuningFollowPickerShown);
                    texts.AppendLine("buttons: " + vm.AxisTuningSaveText + " / " + vm.AxisTuningClearText + " (clear " + vm.CanClearAxisTuning + ")");
                    foreach ((string theme, ThemeVariant variant) in new[] { ("dark", ThemeVariant.Dark), ("light", ThemeVariant.Light) })
                    {
                        Application.Current!.RequestedThemeVariant = variant;
                        RenderSection(vm, 1280, Path.Combine(outDir, name + "-1280-" + theme + ".png"));
                    }
                }

                MainWindowViewModel collective = AvaloniaRenderThread.Wait(setup.OpenAsync());
                collective.SelectedAxisTuningScope = collective.AxisTuningScopes.Single(s => s.Scope == "base");
                Shot(collective, "1-relation-inherits");
                collective.SelectedAxisTuningScope = collective.AxisTuningScopes.Single(s => s.Scope == "device");
                Shot(collective, "2-device-axis-curve");
                MainWindowViewModel pedals = AvaloniaRenderThread.Wait(setup.OpenAsync(AxisTuningAppliesToTests.Pedals));
                Shot(pedals, "3-follows");
            }
            finally
            {
                Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
                AvaloniaRenderThread.Wait(setup.DisposeAsync().AsTask());
                File.WriteAllText(Path.Combine(outDir, "texts.txt"), texts.ToString());
            }
        });
    }

    // The whole window at this width, cut to the axis response section.
    private static void RenderSection(MainWindowViewModel vm, int width, string file)
    {
        const int height = 3400;
        MainWindow main = new() { DataContext = vm, Width = width, Height = height };
        Size size = new(width, height);
        Control page = (Control)main.Content!;
        RenderPanels.UnvirtualizeItemsControls(main);
        for (int pass = 0; pass < 6; pass++)
        {
            main.Measure(size);
            main.Arrange(new Rect(size));
            page.Measure(size);
            page.Arrange(new Rect(size));
            AvaloniaRenderThread.Pump();
        }
        Control panel = page.GetVisualDescendants().OfType<Control>().First(c => c.Name == "AxisResponsePanel");
        Point top = panel.TranslatePoint(new Point(0, 0), page) ?? new Point(0, 0);
        IBrush background = main.TryFindResource("JP.PageBackgroundBrush", main.ActualThemeVariant, out object? own) && own is IBrush brush
            ? brush
            : new SolidColorBrush(main.ActualThemeVariant == ThemeVariant.Light ? Color.Parse("#F3F3F3") : Color.Parse("#202020"));
        using RenderTargetBitmap content = new(new PixelSize(width, height));
        content.Render(page);
        int x = (int)Math.Max(0, top.X - 12);
        int y = (int)Math.Max(0, top.Y - 12);
        PixelSize cut = new((int)Math.Min(width - x, panel.Bounds.Width + 24), (int)Math.Min(height - y, panel.Bounds.Height + 24));
        using RenderTargetBitmap bitmap = new(cut);
        using (DrawingContext context = bitmap.CreateDrawingContext())
        {
            context.FillRectangle(background, new Rect(0, 0, cut.Width, cut.Height));
            context.DrawImage(content, new Rect(x, y, cut.Width, cut.Height), new Rect(0, 0, cut.Width, cut.Height));
        }
        bitmap.Save(file);
        Assert.True(new FileInfo(file).Length > 1000);
    }
}
