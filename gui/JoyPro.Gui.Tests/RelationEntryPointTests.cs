using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Styling;
using Avalonia.VisualTree;
using JoyPro.Gui.ViewModels;
using JoyPro.Gui.Views;
using Xunit;

namespace JoyPro.Gui.Tests;

// The Relations page's right side has one entry per panel: the tabs Add actions, Suggested for this relation, Catalog,
// JoyPro assistant. A tester (2.7.9) saw "Suggested for this relation (97)" twice and the catalog three times (the tab,
// "Open catalog" next to the search, "Open catalog" in the empty-search hint), and could not tell "Suggest missing (83)"
// next to the relation's name from the tab "Suggested for this relation". Now each opens from one place, the hint only
// names the tabs, and the header button says what it lists: "Missing games and aircraft (n)".
[SupportedOSPlatform("windows")]
public sealed class RelationEntryPointTests
{
    // In the page's XAML: every command of these entries is bound once.
    [Fact]
    public void MainWindow_BindsEachEntryOnce()
    {
        string xaml = File.ReadAllText(Path.Combine(RepoRoot(), "gui", "JoyPro.Gui", "Views", "MainWindow.axaml"));
        foreach (string command in new[] { "OpenCatalogCommand", "ShowBuilderSuggestedCommand", "SuggestMissingCommand", "ShowBuilderFindCommand", "ShowBuilderAssistantCommand" })
        {
            int count = Regex.Matches(xaml, "Command=\"\\{Binding " + command + "\\}\"").Count;
            Assert.True(count == 1, command + " is bound " + count + " times in MainWindow.axaml");
        }
        Assert.DoesNotContain("'Open catalog'", xaml);
    }

    // The two suggestion entries read differently: the header button names what it lists (no "Suggest"), the tab keeps
    // its name, and their tooltips say how they differ.
    [Fact]
    public async Task SuggestMissing_AndTheSuggestedTab_ReadDifferently()
    {
        try
        {
            BuilderFakeEngine fake = new();
            MainWindowViewModel vm = await RelationBuilderTests.CreateVmAsync(fake, "relation-entry-points-labels.pr0file");
            await RelationBuilderTests.OpenAsync(vm, "Flare");
            Assert.StartsWith("Missing games and aircraft", vm.SuggestMissingLabel);
            Assert.StartsWith("Suggested for this relation", vm.BuilderSuggestedTabLabel);
            Assert.DoesNotContain("Suggest", vm.SuggestMissingLabel, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("tabs Suggested for this relation", vm.BuilderSearchStartText);
            Assert.Contains("Catalog", vm.BuilderSearchStartText);
        }
        finally
        {
            await RelationBuilderTests.SettleAllAsync();
        }
    }

    // The page with an open relation and the empty search box (how an opened relation starts), at 1280 and 1920 and in
    // Minimalist mode: each entry is shown exactly once, and the header button and the tab have different tooltips.
    [Fact]
    public async Task RelationsPage_ShowsEachEntryOnce()
    {
        try
        {
            BuilderFakeEngine fake = new();
            MainWindowViewModel vm = await RelationBuilderTests.CreateVmAsync(fake, "relation-entry-points.pr0file");
            await RelationBuilderTests.OpenAsync(vm, "Flare");
            vm.ShowBuilderFindCommand.Execute(null);
            vm.BuilderSearchText = string.Empty;
            await RelationBuilderTests.SettleAllAsync();
            Assert.True(vm.ShowBuilderSearchStart);
            foreach (bool minimalist in new[] { false, true })
            {
                vm.MinimalistMode = minimalist;
                AvaloniaRenderThread.Run(() =>
                {
                    Application.Current!.RequestedThemeVariant = ThemeVariant.Dark;
                    foreach ((int width, int height) in new[] { (1280, 800), (1920, 1080) })
                        Check(vm, width, height, minimalist);
                });
            }
        }
        finally
        {
            await RelationBuilderTests.SettleAllAsync();
            AvaloniaRenderThread.Run(() => Application.Current!.RequestedThemeVariant = ThemeVariant.Default);
        }
    }

    private static void Check(MainWindowViewModel vm, int width, int height, bool minimalist)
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
            Control relations = page.GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "RelationsPaneGrid");
            List<Button> shown = relations.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Bounds.Width > 0).ToList();
            string where = width + (minimalist ? " minimalist" : string.Empty) + ": ";
            List<Button> Of(ICommand command) => shown.Where(b => ReferenceEquals(b.Command, command)).ToList();
            Assert.True(Of(vm.OpenCatalogCommand).Count == 1, where + "the catalog opens from " + Of(vm.OpenCatalogCommand).Count + " buttons");
            Assert.True(Of(vm.ShowBuilderSuggestedCommand).Count == 1, where + "Suggested for this relation is shown " + Of(vm.ShowBuilderSuggestedCommand).Count + " times");
            Assert.True(Of(vm.ShowBuilderFindCommand).Count == 1, where + "Add actions is shown " + Of(vm.ShowBuilderFindCommand).Count + " times");
            Assert.True(Of(vm.ShowBuilderAssistantCommand).Count == 1, where + "the JoyPro assistant is shown " + Of(vm.ShowBuilderAssistantCommand).Count + " times");
            List<Button> missing = Of(vm.SuggestMissingCommand);
            Assert.True(missing.Count == 1, where + "Missing games and aircraft is shown " + missing.Count + " times");
            Button tab = Of(vm.ShowBuilderSuggestedCommand)[0];
            Assert.IsAssignableFrom<ToggleButton>(tab);
            Assert.Equal(vm.SuggestMissingLabel, missing[0].Content as string);
            string missingTip = ToolTip.GetTip(missing[0]) as string ?? string.Empty;
            string tabTip = ToolTip.GetTip(tab) as string ?? string.Empty;
            Assert.StartsWith("Only what this relation lacks", missingTip);
            Assert.StartsWith("Everything JoyPro suggests", tabTip);
            // No other button of the page says "Open catalog" or repeats the tab's words.
            Assert.DoesNotContain(shown, b => b.Content is string text && text.Contains("Open catalog", StringComparison.Ordinal));
            Assert.Single(shown, b => b.Content is string text && text.StartsWith("Suggested for this relation", StringComparison.Ordinal));
        }
        finally
        {
            main.DataContext = null;
            AvaloniaRenderThread.Pump();
        }
    }

    private static string RepoRoot()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "gui", "JoyPro.Gui")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}
