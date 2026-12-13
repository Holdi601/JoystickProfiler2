using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.VisualTree;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using JoyPro.Gui.ViewModels;
using JoyPro.Gui.Views;
using JoyPro.Gui.Views.Controls;
using Xunit;

namespace JoyPro.Gui.Tests;

// The aircraft rows of an action card on the Relations page (Views/Controls/AircraftChoiceRow.cs). A tester's 2.7.9
// screenshot: in a narrow card the aircraft column kept its 140 px and the action's title got three or four letters
// per line ("AN/ ASG -31 Sig ht Mod e"). Now the title gets at least 180 px next to the aircraft, or the full width
// below it. Pictures with JOYPRO_UI_DESIGN_OUT=<folder>: relation-aircraft-rows-<width>-dark.png.
[SupportedOSPlatform("windows")]
public sealed class RelationAircraftRowTests
{
    private const string LongTitle = "AN/ASG-31 Sight Mode Selector - CCW/Left";

    // The panel alone: wide enough three columns (title at least TitleMinWidth), narrower the title below the aircraft
    // on the full width. Never a title column narrower than the minimum.
    [Fact]
    public void Row_GivesTheTitleRoomAtEveryWidth()
    {
        AvaloniaRenderThread.Run(() =>
        {
            foreach (double width in new[] { 200.0, 260, 300, 330, 360, 420, 600 })
            {
                foreach (bool marker in new[] { false, true })
                {
                    (AircraftChoiceRow row, TextBlock title) = MakeRow(marker);
                    row.Measure(new Size(width, double.PositiveInfinity));
                    row.Arrange(new Rect(0, 0, width, row.DesiredSize.Height));
                    double markerSlot = marker ? row.Children[2].DesiredSize.Width + row.ColumnSpacing : 0;
                    bool fits = width >= row.PlaneWidth + row.ColumnSpacing + row.TitleMinWidth + markerSlot;
                    Assert.Equal(!fits, row.IsStacked);
                    if (row.IsStacked)
                    {
                        Assert.Equal(width, title.Bounds.Width, 1);
                        Assert.True(title.Bounds.Top >= row.Children[0].Bounds.Bottom, width + ": the title is not below the aircraft");
                    }
                    else
                    {
                        Assert.True(title.Bounds.Width >= row.TitleMinWidth - 0.5, width + ": the title column is " + title.Bounds.Width + " px");
                        Assert.Equal(row.PlaneWidth + row.ColumnSpacing, title.Bounds.Left, 1);
                    }
                    // Words stay whole: the longest word of the title fits on a line.
                    Assert.True(title.Bounds.Width >= LongestWord(title), width + ": a word of the title does not fit on a line");
                }
            }
        });
    }

    // The Relations page at the window sizes that occur (1200 is the window's minimum; the tester's card was narrower than
    // at 1920): every aircraft row of the open action card gives its title at least 180 px or the full row, and the
    // title takes at most three lines.
    [Fact]
    public async Task RelationsPage_ExpandedActionCard_TitlesReadNormally()
    {
        string? outDir = Environment.GetEnvironmentVariable("JOYPRO_UI_DESIGN_OUT");
        if (!string.IsNullOrWhiteSpace(outDir))
            Directory.CreateDirectory(outDir);
        try
        {
            ManyAircraftFakeEngine fake = new();
            MainWindowViewModel vm = await RelationBuilderTests.CreateVmAsync(fake, "relation-aircraft-rows.pr0file");
            await RelationBuilderTests.OpenAsync(vm, "Flare");
            await RelationBuilderTests.WaitForAsync(() => vm.RelationNodes.Any(n => n.HasAircraft && n.Aircraft!.Items.Count >= 6));
            vm.AircraftCheckDismissed = true;
            RelationNodeItem node = vm.RelationNodes.First(n => n.HasAircraft);
            node.Aircraft!.IsExpanded = true;
            vm.StatusText = "Ready.";
            AvaloniaRenderThread.Run(() =>
            {
                Application.Current!.RequestedThemeVariant = ThemeVariant.Dark;
                foreach ((int width, int height) in new[] { (1200, 1500), (1280, 1500), (1920, 1300) })
                    Check(vm, width, height, outDir, "relation-aircraft-rows-" + width + "-dark.png", 6);
            });
            // The aircraft where the id means something else (the tester's F-5E-3 row) on top: filter "differs".
            node.Aircraft.FilterText = "differs";
            AvaloniaRenderThread.Run(() =>
            {
                foreach ((int width, int height) in new[] { (1200, 1400), (1920, 1080) })
                    Check(vm, width, height, outDir, "relation-aircraft-rows-differs-" + width + "-dark.png", 2);
            });
        }
        finally
        {
            await RelationBuilderTests.SettleAllAsync();
            AvaloniaRenderThread.Run(() => Application.Current!.RequestedThemeVariant = ThemeVariant.Default);
        }
    }

    private static void Check(MainWindowViewModel vm, int width, int height, string? outDir, string file, int minRows)
    {
        AvaloniaRenderThread.Pump();
        MainWindow main = new() { DataContext = vm, Width = width, Height = height };
        try
        {
            Size size = new(width, height);
            Control page = (Control)main.Content!;
            for (int pass = 0; pass < 6; pass++)
            {
                main.Measure(size);
                main.Arrange(new Rect(size));
                page.Measure(size);
                page.Arrange(new Rect(size));
                AvaloniaRenderThread.Pump();
            }
            ListBox list = page.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "RelationNodeList");
            List<AircraftChoiceRow> rows = list.GetVisualDescendants().OfType<AircraftChoiceRow>().Where(r => r.IsEffectivelyVisible && r.Bounds.Width > 0).ToList();
            Assert.True(rows.Count >= minRows, width + ": only " + rows.Count + " aircraft rows are shown");
            foreach (AircraftChoiceRow row in rows)
            {
                TextBlock plane = (TextBlock)row.Children[0];
                TextBlock title = (TextBlock)row.Children[1];
                string what = width + " px, " + plane.Text + ": ";
                Assert.True(title.Bounds.Width >= Math.Min(row.TitleMinWidth, row.Bounds.Width) - 0.5,
                    what + "the title column is only " + title.Bounds.Width + " px wide (row " + row.Bounds.Width + " px)");
                Assert.True(title.Bounds.Width >= LongestWord(title), what + "a word of '" + title.Text + "' does not fit on a line");
                double line = title.FontSize * 1.6;
                Assert.True(title.Bounds.Height <= 3 * line, what + "the title takes more than three lines (" + title.Bounds.Height + " px)");
            }
            if (!string.IsNullOrWhiteSpace(outDir))
            {
                IBrush background = main.TryFindResource("JP.PageBackgroundBrush", main.ActualThemeVariant, out object? found) && found is IBrush own
                    ? own
                    : new SolidColorBrush(Color.Parse("#202020"));
                using RenderTargetBitmap content = new(new PixelSize(width, height));
                content.Render(page);
                using RenderTargetBitmap bitmap = new(new PixelSize(width, height));
                using (DrawingContext context = bitmap.CreateDrawingContext())
                {
                    context.FillRectangle(background, new Rect(size));
                    context.DrawImage(content, new Rect(size), new Rect(size));
                }
                bitmap.Save(Path.Combine(outDir, file));
            }
        }
        finally
        {
            main.DataContext = null;
            AvaloniaRenderThread.Pump();
        }
    }

    private static (AircraftChoiceRow Row, TextBlock Title) MakeRow(bool marker)
    {
        TextBlock title = new()
        {
            Text = LongTitle + " · UFC + HUD",
            TextWrapping = TextWrapping.Wrap,
            MaxLines = 3,
            TextTrimming = TextTrimming.WordEllipsis,
            FontSize = 12
        };
        AircraftChoiceRow row = new();
        row.Children.Add(new TextBlock { Text = "F-5E-3", FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        row.Children.Add(title);
        row.Children.Add(new Border { Padding = new Thickness(6, 1), Child = new TextBlock { Text = "differs" }, IsVisible = marker });
        return (row, title);
    }

    // The width of the title's longest word: a column narrower than that breaks words apart.
    private static double LongestWord(TextBlock title)
    {
        double longest = 0;
        foreach (string word in (title.Text ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            TextBlock probe = new() { Text = word, FontSize = title.FontSize, FontWeight = title.FontWeight, FontFamily = title.FontFamily };
            probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            longest = Math.Max(longest, probe.DesiredSize.Width);
        }
        return longest - 0.5;
    }
}

// "Flare" with one DCS action that exists in eight aircraft, some with long titles of their own (the tester's F-5E-3
// "AN/ASG-31 Sight Mode Selector - CCW/Left"); everything else as PerAircraftFakeEngine.
[SupportedOSPlatform("windows")]
internal sealed class ManyAircraftFakeEngine : IEngineCliClient
{
    private readonly PerAircraftFakeEngine inner = new();

    private static string Plane(string plane, string title, string category, string state, string match) =>
        "{\"Plane\":\"" + plane + "\",\"Title\":\"" + title + "\",\"Category\":\"" + category + "\",\"State\":\"" + state + "\",\"Match\":\"" + match + "\",\"Note\":\"\"}";

    public Task<EngineCommandResult> RunAsync(string engineExePath, IReadOnlyList<string> arguments, CancellationToken cancellationToken = default)
    {
        if (!AxisTuningTests.Seq(arguments, "relations", "aircraft") || arguments.Contains("set"))
            return inner.RunAsync(engineExePath, arguments, cancellationToken);
        const string same = "Countermeasures Management Switch - Fwd";
        string[] planes =
        [
            Plane("F-16C_50", same, "Stick", "on", "same"),
            Plane("F-14", same, "Stick", "on", "same"),
            Plane("FA-18C_hornet", same, "Stick", "on", "same"),
            Plane("AV-8B N/A", same, "HOTAS", "absent", "same"),
            Plane("M-2000C", "Countermeasures Management Switch - Forward (Program 1-6, hold for continuous dispense)", "Throttle Grip", "on", "near"),
            Plane("F-5E-3", "AN/ASG-31 Sight Mode Selector - CCW/Left", "UFC + HUD", "on", "differs"),
            Plane("F-15E", "Canopy Open", "Cockpit", "on", "differs"),
            Plane("JF-17", "CMS Dispense Program Select - Up", "HOTAS", "absent", "same")
        ];
        string json = "{\"Relation\":\"Flare\",\"Nodes\":[{\"Relation\":\"Flare\",\"Game\":\"DCS\",\"Id\":\"d3014pnil\",\"Title\":\"" + same + "\",\"Category\":\"Stick\"," +
                      "\"Active\":6,\"Available\":8,\"Differs\":2,\"Excluded\":0,\"Mixed\":true,\"Badge\":\"6 of 8 aircraft\",\"Aircraft\":[" + string.Join(",", planes) + "]}]}";
        return Task.FromResult(new EngineCommandResult
        {
            ExitCode = 0,
            Duration = TimeSpan.FromMilliseconds(1),
            StandardOutput = json,
            StandardError = string.Empty,
            Arguments = arguments.ToArray()
        });
    }
}
