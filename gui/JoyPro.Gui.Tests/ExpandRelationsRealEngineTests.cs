using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading;
using Avalonia;
using Avalonia.Styling;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using JoyPro.Gui.Tests.QualityGate;
using JoyPro.Gui.ViewModels;
using JoyPro.Gui.Views;
using Xunit;

namespace JoyPro.Gui.Tests;

// Expand my relations (docs/relation-builder.md#expand) with the real engine: a profile with the F-16C's relations (the
// Setup wizard on the fake pit tests\fixtures\setupwizard\vkb-virpil.tsv, one relation renamed) expanded to the F/A-18C
// in the window: the target tree, the plan per kind of function, the coverage that follows the ticks, Apply as one
// profile version (the user's names stay), the export offered, Undo. Offscreen pictures of the window (1280x800 and
// 2267x1250, Light and Dark) when JOYPRO_EXPAND_RENDER_OUT names a folder.
[SupportedOSPlatform("windows")]
[Collection("EngineServer")]
public sealed class ExpandRelationsRealEngineTests
{
    [Fact]
    public void ExpandsTheF16ProfileToTheHornet()
    {
        string? engine = DuplicateFixture.EnginePath();
        if (engine == null)
            return;
        string root = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "expand-" + Guid.NewGuid().ToString("N"));
        string? render = Environment.GetEnvironmentVariable("JOYPRO_EXPAND_RENDER_OUT");
        Dictionary<string, string?> previous = new();
        Dictionary<string, string> environment = new(DuplicateFixture.Environment(root))
        {
            ["JOYPRO_FAKE_DEVICES"] = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(engine)!)!)!)!, "tests", "fixtures", "setupwizard", "vkb-virpil.tsv"),
            ["JOYPRO_INSTALL_DETECTION"] = "off",
            ["JOYPRO_DEVICE_KB"] = string.Empty
        };
        try
        {
            Assert.True(File.Exists(environment["JOYPRO_FAKE_DEVICES"]), environment["JOYPRO_FAKE_DEVICES"]);
            foreach (KeyValuePair<string, string> variable in environment)
            {
                previous[variable.Key] = Environment.GetEnvironmentVariable(variable.Key);
                Environment.SetEnvironmentVariable(variable.Key, variable.Value.Length == 0 ? null : variable.Value);
            }
            Directory.CreateDirectory(root);
            string profile = Path.Combine(root, "F-16 pilot.pr0file");
            string setupPlan = Path.Combine(root, "f16-setup.json");
            Run(engine, ["profile", "new", profile]);
            Run(engine, ["--profile", profile, "setup", "plan", "--games", "DCS", "--only-aircraft", "F-16C_50", "--priorities", "F-16C_50", "--out-plan", setupPlan]);
            Run(engine, ["--profile", profile, "setup", "apply", "--plan", setupPlan]);
            Run(engine, ["--profile", profile, "relations", "rename", "Weapon release", "Pickle"]);

            AvaloniaRenderThread.Run(() =>
            {
                MainWindowViewModel vm = new(new EngineCliClient(), new AxisTuningFakeCapture(), loadPersistedUiSettings: false) { EnginePath = engine, ProfilePath = profile };
                AvaloniaRenderThread.Wait(vm.RefreshRelationsCommand.ExecuteAsync(null));
                int relationsBefore = vm.Relations.Count;
                Assert.Contains(vm.Relations, r => r.Name == "Pickle");

                // The window: the target tree, nothing ticked, no plan.
                AvaloniaRenderThread.Wait(vm.OpenExpandRelationsCommand.ExecuteAsync(null));
                Assert.False(vm.HasExpandPlan);
                Assert.False(vm.CanMakeExpandPlan);
                GameTreeNode hornet = vm.ExpandTargetTree.Find("FA-18C_hornet") ?? throw new InvalidOperationException("no F/A-18C in the target tree");
                Assert.Contains("not in your profile", hornet.Subtitle, StringComparison.Ordinal);
                Assert.Contains("in your profile", vm.ExpandTargetTree.Find("F-16C_50")!.Subtitle, StringComparison.Ordinal);
                if (!string.IsNullOrWhiteSpace(render))
                    RenderWindow(vm, render, "targets");
                hornet.IsChecked = true;
                Assert.Equal(["DCS:FA-18C_hornet"], vm.ExpandTargetTokens());
                Assert.True(vm.CanMakeExpandPlan);

                // The plan: joins under the user's names, new relations on inputs, coverage before / after.
                AvaloniaRenderThread.Wait(vm.MakeExpandPlanCommand.ExecuteAsync(null));
                Assert.True(vm.HasExpandPlan, vm.ExpandStatus);
                List<ExpandLineItem> lines = vm.ExpandCategories.SelectMany(c => c.Lines).ToList();
                Assert.Contains(lines, l => l.IsJoin && l.Relation == "Pickle" && l.IsSelected);
                Assert.Contains(lines, l => l.IsNew && l.IsSelected && l.InputText.Length > 0);
                Assert.All(lines.Where(l => l.IsNew), l => Assert.DoesNotContain(vm.Relations, r => r.Name == l.Relation));
                ExpandCoverageItem coverage = Assert.Single(vm.ExpandCoverage);
                Assert.Equal(0, coverage.Before);
                Assert.True(coverage.After * 10 >= coverage.Total * 8, coverage.Text);
                Assert.Equal("Flight controls", vm.ExpandCategories[0].Title);
                int ticked = vm.ExpandTickedCount;

                // Unticking a join of an important function lowers the count (and the coverage when nothing else covers it).
                ExpandLineItem roll = lines.Single(l => l.IsJoin && l.Relation == "Roll");
                int after = coverage.After;
                roll.IsSelected = false;
                Assert.Equal(ticked - 1, vm.ExpandTickedCount);
                Assert.Equal(after - 1, coverage.After);
                roll.IsSelected = true;
                Assert.Equal(after, coverage.After);
                // Only the new relations shown, then all again.
                vm.ExpandShowJoins = false;
                Assert.All(lines.Where(l => l.IsJoin), l => Assert.False(l.IsVisible));
                Assert.False(vm.ListPrefs.ExpandShowJoins);
                vm.ExpandShowJoins = true;
                Assert.True(vm.ListPrefs.ExpandShowJoins);
                if (!string.IsNullOrWhiteSpace(render))
                    RenderWindow(vm, render, "plan");

                // Apply without one new relation: one profile version, his relation names stay.
                ExpandLineItem leftOut = lines.First(l => l.IsNew);
                leftOut.IsSelected = false;
                int created = lines.Count(l => l.IsNew && l.IsSelected);
                int joinsTicked = lines.Where(l => l.IsJoin && l.IsSelected).Select(l => l.Relation).Distinct(StringComparer.OrdinalIgnoreCase).Count();
                // The plan's line follows the ticks: it says what Apply does.
                Assert.Contains(created + " new relation", vm.ExpandSummary, StringComparison.Ordinal);
                Assert.Contains(created + " new relation", vm.ExpandTickedText, StringComparison.Ordinal);
                Assert.Contains("Flight controls", vm.ExpandCategories[0].Header, StringComparison.Ordinal);
                int versions = JoyPro.History.ProfileHistory.Read(profile).Versions.Count;
                Assert.True(AvaloniaRenderThread.Wait(vm.ApplyExpandPlanAsync()), vm.ExpandStatus);
                Assert.True(vm.ExpandApplied);
                Assert.Equal(versions + 1, JoyPro.History.ProfileHistory.Read(profile).Versions.Count);
                Assert.Equal(relationsBefore + created, vm.Relations.Count);
                // Applied = ticked: every ticked join and new relation, nothing else.
                Assert.Equal((joinsTicked, joinsTicked, created, created), vm.ExpandAppliedCounts);
                Assert.Contains(created + " new relation", vm.ExpandAppliedText, StringComparison.Ordinal);
                Assert.Contains(vm.Relations, r => r.Name == "Pickle");
                Assert.DoesNotContain(vm.Relations, r => r.Name == leftOut.Relation);
                // (the export of DCS is offered where DCS can be exported: not in the test's sandbox without a DCS folder)
                Assert.Equal(vm.ExportGames.Any(g => g.GameId == "DCS" && g.CanExport), vm.ExpandExportGames.Any(g => g.GameId == "DCS"));
                Assert.False(vm.CanApplyExpand);
                if (!string.IsNullOrWhiteSpace(render))
                    RenderWindow(vm, render, "applied");

                // The Start page card (a module installed since; the test has no DCS folder, so it is set here).
                if (!string.IsNullOrWhiteSpace(render))
                {
                    vm.NewExpandTargetsText = "Installed, but not in your profile yet: F-4E Phantom II. JoyPro can expand your relations to it: your relations get its commands where they do the same, the rest goes on free inputs in your style. You see the plan first.";
                    vm.SetNewExpandTargets(["DCS|F-4E-45MC"], string.Empty);
                    vm.HasNewExpandTargets = true;
                    vm.CurrentStage = UiStage.Start;
                    foreach ((string theme, ThemeVariant variant) in new[] { ("light", ThemeVariant.Light), ("dark", ThemeVariant.Dark) })
                    {
                        Application.Current!.RequestedThemeVariant = variant;
                        UiDesignRenderTests.RenderWindow(vm, 1280, 1400, Path.Combine(render, "expand-start-card-1280-" + theme + ".png"));
                    }
                    // A module installed after JoyPro last read DCS: the card and the window offer to read its controls.
                    string notRead = "Installed, but JoyPro has not read its controls yet: Mirage 2000-5. Read them, then it is in the list.";
                    vm.SetNewExpandTargets([], notRead);
                    vm.NewExpandTargetsText = notRead;
                    foreach ((string theme, ThemeVariant variant) in new[] { ("light", ThemeVariant.Light), ("dark", ThemeVariant.Dark) })
                    {
                        Application.Current!.RequestedThemeVariant = variant;
                        UiDesignRenderTests.RenderWindow(vm, 1280, 1400, Path.Combine(render, "expand-start-card-notread-1280-" + theme + ".png"));
                    }
                    RenderWindow(vm, render, "notread");
                    vm.SetNewExpandTargets([], string.Empty);
                    Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
                    vm.HasNewExpandTargets = false;
                }

                // Undo takes all of it back.
                AvaloniaRenderThread.Wait(vm.UndoLastChangeCommand.ExecuteAsync(null));
                AvaloniaRenderThread.Wait(vm.RefreshRelationsCommand.ExecuteAsync(null));
                Assert.Equal(relationsBefore, vm.Relations.Count);
            });
        }
        finally
        {
            foreach (KeyValuePair<string, string?> variable in previous)
                Environment.SetEnvironmentVariable(variable.Key, variable.Value);
            EngineServerPool.StopAll();
            try
            {
                if (Directory.Exists(root))
                    Directory.Delete(root, recursive: true);
            }
            catch (Exception)
            {
            }
        }
    }

    // An aircraft newer than JoyPro (owner 2026-12-05): its command list built from the game after this version, no row
    // of the function catalog, every id new (a copy of the F/A-18C's list under a new name with shuffled ids). It is in
    // the target tree, the plan matches by the titles (EngineCatalogFallback) and covers nearly as many important
    // functions as for the F/A-18C itself, Apply does exactly what is ticked and keeps the user's relations.
    [Fact]
    public void ExpandsTheF16ProfileToAnAircraftNewerThanJoyPro()
    {
        string? engine = DuplicateFixture.EnginePath();
        if (engine == null)
            return;
        string root = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "expand-new-" + Guid.NewGuid().ToString("N"));
        Dictionary<string, string?> previous = new();
        Dictionary<string, string> environment = new(DuplicateFixture.Environment(root))
        {
            ["JOYPRO_FAKE_DEVICES"] = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(engine)!)!)!)!, "tests", "fixtures", "setupwizard", "vkb-virpil.tsv"),
            ["JOYPRO_INSTALL_DETECTION"] = "off",
            ["JOYPRO_DEVICE_KB"] = string.Empty
        };
        try
        {
            foreach (KeyValuePair<string, string> variable in environment)
            {
                previous[variable.Key] = Environment.GetEnvironmentVariable(variable.Key);
                Environment.SetEnvironmentVariable(variable.Key, variable.Value.Length == 0 ? null : variable.Value);
            }
            // The game-data copy of the DCS lists (what "Read the controls" writes) with the new aircraft in it.
            string lists = Path.Combine(root, "data", "GameData", "DB", "DCS");
            Directory.CreateDirectory(lists);
            foreach (string file in Directory.GetFiles(Path.Combine(Path.GetDirectoryName(engine)!, "DB", "DCS")))
                File.Copy(file, Path.Combine(lists, Path.GetFileName(file)));
            SyntheticAircraft(Path.Combine(lists, "FA-18C_hornet.html"), Path.Combine(lists, "XF-77_Seahawk.html"), 7);
            string profile = Path.Combine(root, "F-16 pilot.pr0file");
            string setupPlan = Path.Combine(root, "f16-setup.json");
            Run(engine, ["profile", "new", profile]);
            Run(engine, ["--profile", profile, "setup", "plan", "--games", "DCS", "--only-aircraft", "F-16C_50", "--priorities", "F-16C_50", "--out-plan", setupPlan]);
            Run(engine, ["--profile", profile, "setup", "apply", "--plan", setupPlan]);
            Run(engine, ["--profile", profile, "relations", "rename", "Weapon release", "Pickle"]);

            AvaloniaRenderThread.Run(() =>
            {
                MainWindowViewModel vm = new(new EngineCliClient(), new AxisTuningFakeCapture(), loadPersistedUiSettings: false) { EnginePath = engine, ProfilePath = profile };
                AvaloniaRenderThread.Wait(vm.RefreshRelationsCommand.ExecuteAsync(null));
                int relationsBefore = vm.Relations.Count;
                AvaloniaRenderThread.Wait(vm.OpenExpandRelationsCommand.ExecuteAsync(null));
                GameTreeNode hornet = vm.ExpandTargetTree.Find("FA-18C_hornet") ?? throw new InvalidOperationException("no F/A-18C in the target tree");
                GameTreeNode fresh = vm.ExpandTargetTree.Find("XF-77_Seahawk") ?? throw new InvalidOperationException("the new aircraft is not in the target tree");

                // The known aircraft first (the reference), then the new one.
                hornet.IsChecked = true;
                AvaloniaRenderThread.Wait(vm.MakeExpandPlanCommand.ExecuteAsync(null));
                ExpandCoverageItem known = Assert.Single(vm.ExpandCoverage);
                (int After, int Total) reference = (known.After, known.Total);
                hornet.IsChecked = false;
                fresh.IsChecked = true;
                AvaloniaRenderThread.Wait(vm.MakeExpandPlanCommand.ExecuteAsync(null));
                Assert.True(vm.HasExpandPlan, vm.ExpandStatus);
                ExpandCoverageItem coverage = Assert.Single(vm.ExpandCoverage);
                Assert.True(coverage.Total >= reference.Total * 8 / 10, "important functions known for the new aircraft: " + coverage.Total + ", F/A-18C: " + reference.Total);
                Assert.True(coverage.After * reference.Total * 100 >= reference.After * coverage.Total * 90,
                    "new aircraft " + coverage.After + "/" + coverage.Total + " vs F/A-18C " + reference.After + "/" + reference.Total);
                List<ExpandLineItem> lines = vm.ExpandCategories.SelectMany(c => c.Lines).ToList();
                Assert.Contains(lines, l => l.IsJoin && l.Relation == "Pickle" && l.IsSelected);
                Assert.Contains(lines, l => l.IsJoin && l.Relation == "Roll" && l.IsSelected);

                int created = lines.Count(l => l.IsNew && l.IsSelected);
                int joinsTicked = lines.Where(l => l.IsJoin && l.IsSelected).Select(l => l.Relation).Distinct(StringComparer.OrdinalIgnoreCase).Count();
                Assert.True(AvaloniaRenderThread.Wait(vm.ApplyExpandPlanAsync()), vm.ExpandStatus);
                Assert.Equal((joinsTicked, joinsTicked, created, created), vm.ExpandAppliedCounts);
                Assert.Equal(relationsBefore + created, vm.Relations.Count);
                Assert.Contains(vm.Relations, r => r.Name == "Pickle");
            });
        }
        finally
        {
            foreach (KeyValuePair<string, string?> variable in previous)
                Environment.SetEnvironmentVariable(variable.Key, variable.Value);
            EngineServerPool.StopAll();
            try
            {
                if (Directory.Exists(root))
                    Directory.Delete(root, recursive: true);
            }
            catch (Exception)
            {
            }
        }
    }

    // A DCS command list under a new aircraft name: every id replaced by a new one (axis 'a', button 'd' kept), titles
    // and categories as they are (engine/tests/smoke/relationexpand.ps1 does the same).
    internal static void SyntheticAircraft(string source, string target, int seed)
    {
        Random random = new(seed);
        HashSet<string> used = [];
        Dictionary<string, string> moved = new(StringComparer.Ordinal);
        string text = System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(source), @"<td>([ad][0-9a-z-]+)</td>(\s*</tr>)", m =>
        {
            string id = m.Groups[1].Value;
            if (!moved.TryGetValue(id, out string? fresh))
            {
                do
                    fresh = id[0] + random.Next(70000, 99999).ToString(System.Globalization.CultureInfo.InvariantCulture) + "pnilunilcd" + random.Next(60, 99).ToString(System.Globalization.CultureInfo.InvariantCulture) + "vd1vpnilvunil";
                while (!used.Add(fresh));
                moved[id] = fresh;
            }
            return "<td>" + fresh + "</td>" + m.Groups[2].Value;
        });
        File.WriteAllText(target, text);
    }

    // The window's switches and the "Not now" of the Start page card survive a restart (list-preferences.json).
    [Fact]
    public void ExpandChoicesSurviveARestart()
    {
        string file = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "expand-prefs-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            ListPreferences prefs = new() { ExpandAskAi = true, ExpandShowNew = false, ExpandDismissedTargets = ["DCS|F-4E-45MC"] };
            prefs.Save(file);
            ListPreferences again = ListPreferences.Load(file);
            Assert.True(again.ExpandAskAi);
            Assert.False(again.ExpandShowNew);
            Assert.True(again.ExpandShowJoins);
            Assert.True(again.ExpandShowUnplaced);
            Assert.Equal(["DCS|F-4E-45MC"], again.ExpandDismissedTargets);
        }
        finally
        {
            if (File.Exists(file))
                File.Delete(file);
        }
    }

    private static void Run(string engine, List<string> args)
    {
        List<string> all = ["--status", "false", "--benchmark", "false", "--load-corrections", "false", .. args];
        EngineCommandResult result = new EngineCliClient().RunProcessAsync(engine, all, new EngineRunOptions(), CancellationToken.None).GetAwaiter().GetResult();
        Assert.True(result.ExitCode == 0, string.Join(" ", args) + ": " + result.StandardError + result.StandardOutput);
    }

    // The window at 1280x800 and 2267x1250, Light and Dark.
    private static void RenderWindow(MainWindowViewModel vm, string folder, string step)
    {
        Directory.CreateDirectory(folder);
        foreach ((string theme, ThemeVariant variant) in new[] { ("light", ThemeVariant.Light), ("dark", ThemeVariant.Dark) })
        {
            Application.Current!.RequestedThemeVariant = variant;
            foreach ((int width, int height) in new[] { (1280, 800), (2267, 1250) })
            {
                using HiddenWindow page = HiddenWindow.Create(new ExpandRelationsWindow { DataContext = vm }, new Size(width, height));
                page.Settle();
                GateRender.Save(page, width, height, 1, Path.Combine(folder, "expand-" + step + "-" + width + "-" + theme + ".png"));
            }
        }
        Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
    }
}
