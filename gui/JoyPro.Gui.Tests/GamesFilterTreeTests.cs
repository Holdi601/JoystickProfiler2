using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;
using JoyPro.Gui.Models;
using JoyPro.Gui.ViewModels;
using Xunit;

namespace JoyPro.Gui.Tests;

// Tester report 2.7.7 (screenshot of the Games drop-down): the aircraft tree listed DB names ("AV8BNA", "F-14BU",
// "AH-64D_BLK_II"), the DCS input layers "CommandMenu" and "Default" as if they were aircraft, and the scroll bar lay
// over the counts on the right.
[Collection("ProcessEnvironment")]
public sealed class GamesFilterTreeTests
{
    private static readonly string[] Planes =
        ["AV8BNA", "F-14BU", "AH-64D_BLK_II_PLT", "AH-64D_BLK_II_CPG", "AJS37", "CommandMenu", "Default", "A-10C_2", "FA-18C_hornet"];

    private static ListFilterViewModel Filter()
    {
        ListFilterViewModel filter = new("relations");
        filter.SetSubjects(
        [
            new FilterSubject("Gear", ["<none>"], Planes.Select(p => "DCS|" + p), string.Empty, false, false, "gear"),
            new FilterSubject("Flaps", ["<none>"], ["DCS|AV8BNA", "DCS|AJS37", "DCS|CommandMenu"], string.Empty, false, false, "flaps")
        ]);
        return filter;
    }

    private static IReadOnlyDictionary<string, string> Names() => new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["AV8BNA"] = "AV-8B N/A",
        ["F-14BU"] = "F-14B(U)",
        ["AH-64D_BLK_II_PLT"] = "AH-64D BLK.II",
        ["AJS37"] = "AJS37",
        ["A-10C_2"] = "A-10C II Tank Killer",
        ["FA-18C_hornet"] = "F/A-18C"
    };

    [Fact]
    public void Aircraft_ShowTheirReadableNames_InputLayersLastAsNoAircraft()
    {
        IReadOnlyDictionary<string, string> before = RelationListItem.AircraftNames;
        try
        {
            RelationListItem.AircraftNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            ListFilterViewModel filter = Filter();
            // The names arrive after the list (engine "media"): the tree follows.
            RelationListItem.AircraftNames = Names();
            filter.RefreshPlaneNames();

            FilterGameItem dcs = Assert.Single(filter.Games);
            List<string> labels = dcs.PlaneGroups.Select(g => g.Label).ToList();
            Assert.Equal(
                ["A-10C II Tank Killer", "AH-64D BLK.II", "AJS37", "AV-8B N/A", "F-14B(U)", "F/A-18C", "Command Menu (not an aircraft)", "Default (not an aircraft)"],
                labels);
            Assert.DoesNotContain(labels, l => l.Contains('_'));
            // The DB name is in the tooltip and found by the filter box.
            FilterOptionItem harrier = dcs.Planes.Single(p => p.Key == "DCS|AV8BNA");
            Assert.Equal("AV-8B N/A (AV8BNA)", harrier.Tooltip);
            dcs.PlaneFilterText = "AV8B";
            Assert.True(harrier.IsVisible);
            dcs.PlaneFilterText = "N/A";
            Assert.True(harrier.IsVisible);
            Assert.False(dcs.Planes.Single(p => p.Key == "DCS|AJS37").IsVisible);
            dcs.PlaneFilterText = string.Empty;

            // The chip under the bar names them the same way.
            dcs.Planes.Single(p => p.Key == "DCS|AV8BNA").IsChecked = true;
            Assert.Contains(filter.ActiveChips, c => c.Label.EndsWith(": AV-8B N/A", StringComparison.Ordinal));
        }
        finally
        {
            RelationListItem.AircraftNames = before;
        }
    }

    // Tester report (screenshot): the AH-64D stood under the A-10C II and the F-14 under the F-100D like their children,
    // because an aircraft with seats had an arrow in front and the others had nothing there.
    [Fact]
    public void Aircraft_StandInOneColumn_SeatsBelowTheirAircraft()
    {
        IReadOnlyDictionary<string, string> before = RelationListItem.AircraftNames;
        try
        {
            RelationListItem.AircraftNames = Names();
            string[] planes = ["A-10C_2", "AH-64D_BLK_II_PLT", "AH-64D_BLK_II_CPG", "AJS37", "F-100D", "F-14", "F-14_RIO", "F-14BU", "F-14BU_RIO"];
            ListFilterViewModel filter = new("relations");
            filter.SetSubjects([new FilterSubject("Gear", ["<none>"], planes.Select(p => "DCS|" + p), string.Empty, false, false, "gear")]);
            FilterGameItem dcs = filter.Games.Single();
            dcs.IsExpanded = true;
            foreach (FilterPlaneGroup group in dcs.PlaneGroups.Where(g => g.HasSeats))
                group.IsExpanded = true;

            AvaloniaRenderThread.Run(() =>
            {
                Window window = new() { Content = new Border { Padding = new Thickness(12), Child = new JoyPro.Gui.Views.Controls.ListFilterGamesPanel() }, DataContext = filter };
                using HiddenWindow host = HiddenWindow.Create(window, new Size(380, 900));
                host.Settle();
                host.Settle();
                string outDir = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "games-filter");
                Directory.CreateDirectory(outDir);
                using (Avalonia.Media.Imaging.RenderTargetBitmap bitmap = host.Render())
                    bitmap.Save(Path.Combine(outDir, "games-filter-tree.png"));

                HashSet<FilterOptionItem> singles = dcs.PlaneGroups.Where(g => g.IsSingle).Select(g => g.Single!).ToHashSet();
                List<(string Label, double X, bool Seat)> rows = [];
                foreach (CheckBox box in host.Page.GetVisualDescendants().OfType<CheckBox>().Where(b => b.IsEffectivelyVisible))
                {
                    double x = box.TranslatePoint(new Point(0, 0), host.Page)!.Value.X;
                    if (box.DataContext is FilterPlaneGroup group)
                        rows.Add((group.Label, x, false));
                    else if (box.DataContext is FilterOptionItem option)
                        rows.Add((option.Label, x, !singles.Contains(option)));
                }
                List<(string Label, double X, bool Seat)> aircraft = rows.Where(r => !r.Seat).ToList();
                Assert.Equal(6, aircraft.Count);
                Assert.All(aircraft, a => Assert.True(Math.Abs(a.X - aircraft[0].X) < 0.5, a.Label + " starts at " + a.X + ", " + aircraft[0].Label + " at " + aircraft[0].X));
                List<(string Label, double X, bool Seat)> seats = rows.Where(r => r.Seat).ToList();
                Assert.NotEmpty(seats);
                Assert.All(seats, s => Assert.True(s.X >= aircraft[0].X + 20, s.Label + " (a seat) starts at " + s.X + ", not right of its aircraft at " + aircraft[0].X));
            });
        }
        finally
        {
            RelationListItem.AircraftNames = before;
        }
    }

    [Fact]
    public void Counts_StayClearOfTheScrollBar()
    {
        IReadOnlyDictionary<string, string> before = RelationListItem.AircraftNames;
        string outDir = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "games-filter");
        Directory.CreateDirectory(outDir);
        try
        {
            RelationListItem.AircraftNames = Names();
            // Enough aircraft for the scroll bar.
            List<string> many = [.. Planes, .. Enumerable.Range(1, 40).Select(i => "Plane_" + i.ToString("D2"))];
            ListFilterViewModel filter = new("relations");
            filter.SetSubjects(Enumerable.Range(0, 400).Select(i =>
                new FilterSubject("R" + i, ["<none>"], many.Where((_, n) => (n + i) % 3 != 0).Select(p => "DCS|" + p), string.Empty, false, false, "r" + i)));
            filter.Games.Single().IsExpanded = true;

            AvaloniaRenderThread.Run(() =>
            {
                Window window = new() { Content = new Border { Padding = new Thickness(12), Child = new JoyPro.Gui.Views.Controls.ListFilterGamesPanel() }, DataContext = filter };
                using HiddenWindow host = HiddenWindow.Create(window, new Size(380, 620));
                host.Settle();
                host.Settle();
                using (Avalonia.Media.Imaging.RenderTargetBitmap bitmap = host.Render())
                    bitmap.Save(Path.Combine(outDir, "games-filter.png"));

                ScrollViewer scroll = host.Page.GetVisualDescendants().OfType<ScrollViewer>().First();
                ScrollBar bar = scroll.GetVisualDescendants().OfType<ScrollBar>().First(b => b.TemplatedParent == scroll && b.Orientation == Avalonia.Layout.Orientation.Vertical);
                Assert.True(bar.IsVisible && bar.Bounds.Width > 0, "the list scrolls");
                Rect barRect = new(bar.TranslatePoint(new Point(0, 0), host.Page)!.Value, bar.Bounds.Size);
                List<TextBlock> counts = host.Page.GetVisualDescendants().OfType<TextBlock>()
                    .Where(t => t.IsEffectivelyVisible && t.Classes.Contains("caption") && int.TryParse(t.Text, out _)).ToList();
                Assert.NotEmpty(counts);
                foreach (TextBlock count in counts)
                {
                    Point? at = count.TranslatePoint(new Point(count.Bounds.Width, 0), host.Page);
                    Assert.True(at.HasValue);
                    Assert.True(at!.Value.X <= barRect.Left, "count " + count.Text + " ends at " + at.Value.X + ", the scroll bar starts at " + barRect.Left);
                }
            });
        }
        finally
        {
            RelationListItem.AircraftNames = before;
        }
    }
}
