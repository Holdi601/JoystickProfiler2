using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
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

// Automatically expand new aircraft and new commands (docs/relation-builder.md#automatic-expand) with the real engine in
// a sandbox: a fake DCS install (F-16C module) and an F-16C profile by the Setup wizard on the fake pit vkb-virpil.tsv.
// Off (the default): a new module changes nothing. Switched on: what is installed is the start. Then a game update: a
// new module JoyPro has no catalog row of (XF-88, its list from the game, every id new) and new commands of the F-16C.
// The Start page's look (the real detection path) notices it, the automatic expand applies the sure lines on the user's
// devices, leaves the rest in the review plan, the cheat sheet of the new aircraft is drawn into his sheet folder, the
// notice says what was done (Review opens the Expand window with what is open), Undo takes it back. Falcon BMS installed
// later is expanded too. Offscreen pictures of the notice, Settings and the Expand window (Light and Dark) when
// JOYPRO_EXPAND_RENDER_OUT names a folder.
[SupportedOSPlatform("windows")]
[Collection("EngineServer")]
public sealed class AutoExpandRealEngineTests
{
    private const string Stick = "VKB-Sim Gunfighter Modern Combat Pro Twist {5e7b0c10-0000-0000-0000-000000000001}";

    [Fact]
    public void AutoExpandsNewAircraftAndNewCommands_OnlyWhenSwitchedOn()
    {
        string? engine = DuplicateFixture.EnginePath();
        if (engine == null)
            return;
        string root = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "autoexpand-" + Guid.NewGuid().ToString("N"));
        string? render = Environment.GetEnvironmentVariable("JOYPRO_EXPAND_RENDER_OUT");
        string repo = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(engine)!)!)!)!;
        Dictionary<string, string?> previous = new();
        Dictionary<string, string> environment = new(DuplicateFixture.Environment(root))
        {
            ["JOYPRO_FAKE_DEVICES"] = Path.Combine(repo, "tests", "fixtures", "setupwizard", "vkb-virpil.tsv"),
            ["JOYPRO_INSTALL_DETECTION"] = "off",
            ["JOYPRO_DEVICE_KB"] = string.Empty,
            ["JOYPRO_TEST_SANDBOX"] = Path.Combine(root, "sandbox"),
            ["JOYPRO_TEST_IGNORE_RUNNING_GAMES"] = "1"
        };
        try
        {
            foreach (KeyValuePair<string, string> variable in environment)
            {
                previous[variable.Key] = Environment.GetEnvironmentVariable(variable.Key);
                Environment.SetEnvironmentVariable(variable.Key, variable.Value.Length == 0 ? null : variable.Value);
            }
            Directory.CreateDirectory(Path.Combine(root, "sandbox"));
            // The game lists as reading the controls writes them, and a fake DCS install with the F-16C.
            string lists = Path.Combine(root, "data", "GameData", "DB", "DCS");
            Directory.CreateDirectory(lists);
            foreach (string file in Directory.GetFiles(Path.Combine(Path.GetDirectoryName(engine)!, "DB", "DCS")))
                File.Copy(file, Path.Combine(lists, Path.GetFileName(file)));
            string install = Path.Combine(root, "DCS World");
            Directory.CreateDirectory(Path.Combine(install, "bin"));
            File.WriteAllText(Path.Combine(install, "bin", "DCS.exe"), string.Empty);
            Module(install, "F-16C", "F-16C_50", "F-16C Viper");
            Run(engine, ["games", "install", "set", "DCS", install]);
            string profile = Path.Combine(root, "F-16 pilot.pr0file");
            string setupPlan = Path.Combine(root, "f16-setup.json");
            Run(engine, ["profile", "new", profile]);
            Run(engine, ["--profile", profile, "setup", "plan", "--games", "DCS", "--only-aircraft", "F-16C_50", "--priorities", "F-16C_50", "--out-plan", setupPlan]);
            Run(engine, ["--profile", profile, "setup", "apply", "--plan", setupPlan]);
            Run(engine, ["--profile", profile, "relations", "rename", "Weapon release", "Pickle"]);
            string sheets = Path.Combine(root, "sheets");
            Directory.CreateDirectory(sheets);
            string stickLayout = Regex.Match(Run(engine, ["layout", "suggest", "--device", Stick, "--apply", "false", "--text"]), @"Layout: (.+\.layout)").Groups[1].Value.Trim();
            Assert.True(File.Exists(stickLayout), "no layout for the stick: " + stickLayout);
            string known = MainWindowViewModel.AutoExpandKnownFile(profile);
            Assert.StartsWith(Path.Combine(root, "data", "AutoExpand"), known, StringComparison.OrdinalIgnoreCase);

            AvaloniaRenderThread.Run(() =>
            {
                MainWindowViewModel vm = new(new EngineCliClient(), new AxisTuningFakeCapture(), loadPersistedUiSettings: false) { EnginePath = engine, ProfilePath = profile };
                // He makes cheat sheets per aircraft into a folder of his, the stick on its picture.
                vm.LayoutExportPath = sheets;
                vm.LayoutIncludePlanes = true;
                vm.RememberLayoutForTests(Stick, stickLayout);
                List<(string Title, string Text)> toasts = [];
                vm.AutoExpandNoticeRaised += (title, text) => toasts.Add((title, text));
                AvaloniaRenderThread.Wait(vm.RefreshRelationsCommand.ExecuteAsync(null));
                int relationsBefore = vm.Relations.Count;
                Assert.False(vm.AutoExpandNew);

                // Off: a new module (XF-77) changes nothing; the look writes no file.
                ExpandSyntheticAircraft(lists, "XF-77_Seahawk", 7);
                Module(install, "XF-77", "XF-77_Seahawk", "XF-77 Seahawk");
                string hash = Hash(profile);
                AvaloniaRenderThread.Wait(vm.LookForNewExpandTargetsForTestsAsync());
                Assert.False(AvaloniaRenderThread.Wait(vm.AutoExpandTask));
                Assert.Equal(hash, Hash(profile));
                Assert.False(File.Exists(known));
                Assert.False(vm.HasAutoExpandNotice);
                Assert.Empty(toasts);

                // On: what is installed now (the XF-77 too) is the start.
                vm.AutoExpandNew = true;
                AvaloniaRenderThread.Wait(vm.AutoExpandBaselineTask);
                Assert.True(File.Exists(known), "no baseline after switching on");
                AvaloniaRenderThread.Wait(vm.LookForNewExpandTargetsForTestsAsync());
                Assert.False(AvaloniaRenderThread.Wait(vm.AutoExpandTask));
                Assert.Equal(hash, Hash(profile));

                // The update: a new module and twelve new F-16C commands (rows of the F/A-18C under new ids).
                ExpandSyntheticAircraft(lists, "XF-88_Raven", 9);
                Module(install, "XF-88", "XF-88_Raven", "XF-88 Raven");
                AddCommands(Path.Combine(lists, "F-16C_50.html"), Path.Combine(lists, "FA-18C_hornet.html"));
                Dictionary<string, string> bindsBefore = Binds(engine, profile);
                int versions = JoyPro.History.ProfileHistory.Read(profile).Versions.Count;
                string knownStampBefore = File.ReadAllText(known);

                // The Start page's look notices it and only prepares the plan: the profile stays as it is.
                AvaloniaRenderThread.Wait(vm.LookForNewExpandTargetsForTestsAsync());
                Assert.True(AvaloniaRenderThread.Wait(vm.AutoExpandTask), "the automatic expand did not prepare its plan");
                Assert.True(vm.HasAutoExpandNotice);
                Assert.True(vm.AutoExpandInsertable);
                Assert.False(vm.CanUndoAutoExpand);
                AutoExpandNoticeItem raven = Assert.Single(vm.AutoExpandNotices, n => n.Target == "DCS|XF-88_Raven");
                Assert.Matches(@"^XF-88 Raven: \d+ commands ready to place, \d+ to check$", raven.Text);
                AutoExpandNoticeItem viper = Assert.Single(vm.AutoExpandNotices, n => n.Target == "DCS|F-16C_50");
                Assert.Matches(@": \d+ commands? ready to place, \d+ to check$", viper.Text);
                Assert.DoesNotContain(vm.AutoExpandNotices, n => n.Target.Contains("XF-77", StringComparison.Ordinal));
                Assert.Single(toasts);
                Assert.Contains("XF-88 Raven: ", toasts[0].Text, StringComparison.Ordinal);
                Assert.Equal(hash, Hash(profile));
                Assert.Equal(versions, JoyPro.History.ProfileHistory.Read(profile).Versions.Count);
                Assert.Equal(knownStampBefore, File.ReadAllText(known));
                Assert.Equal(bindsBefore, Binds(engine, profile));

                // Insert into profile: the sure lines in one history step, then Undo is offered.
                AvaloniaRenderThread.Wait(vm.InsertAutoExpandCommand.ExecuteAsync(null));
                Assert.False(vm.AutoExpandInsertable);
                Assert.True(vm.CanUndoAutoExpand);
                Assert.NotEqual(hash, Hash(profile));
                Assert.Equal(versions + 1, JoyPro.History.ProfileHistory.Read(profile).Versions.Count);
                raven = Assert.Single(vm.AutoExpandNotices, n => n.Target == "DCS|XF-88_Raven");
                Assert.Matches(@"^XF-88 Raven added: \d+ commands placed, \d+ to check$", raven.Text);
                Assert.Contains("Export page", vm.AutoExpandNoticeStatus, StringComparison.Ordinal);
                // The Start page card no longer offers what was expanded (the XF-77 from before the switch still is).
                Assert.DoesNotContain("XF-88", vm.NewExpandTargetsText, StringComparison.Ordinal);
                int placed = int.Parse(Regex.Match(raven.Text, @"(\d+) commands placed").Groups[1].Value);
                Assert.True(placed >= 60, raven.Text);
                // (one or two history steps: the load's "Updated to the new command lists" may come first)
                Assert.InRange(JoyPro.History.ProfileHistory.Read(profile).Versions.Count, versions + 1, versions + 2);
                Assert.StartsWith("Automatic expand", JoyPro.History.ProfileHistory.Read(profile).UndoSubject!.Description, StringComparison.Ordinal);

                // His relations keep their names and inputs; Pickle got the new aircraft on its own button.
                Dictionary<string, string> bindsAfter = Binds(engine, profile);
                foreach (KeyValuePair<string, string> bind in bindsBefore)
                    Assert.Equal(bind.Value, bindsAfter.GetValueOrDefault(bind.Key));
                Assert.Matches("aircraft=.*XF-88_Raven", Run(engine, ["--profile", profile, "relations", "show", "Pickle", "--text"]));
                Assert.Contains("Inputs that do two things: 0", Run(engine, ["--profile", profile, "relations", "conflicts", "--text"]), StringComparison.Ordinal);
                // What is open waits in the review plan; nothing of it is in the profile.
                Assert.True(File.Exists(raven.ReviewPlan), "no review plan: " + raven.ReviewPlan);
                using (JsonDocument review = JsonDocument.Parse(File.ReadAllText(raven.ReviewPlan)))
                {
                    List<JsonElement> open = review.RootElement.GetProperty("Lines").EnumerateArray().ToList();
                    Assert.NotEmpty(open);
                    foreach (JsonElement line in open)
                    {
                        bool sure = line.GetProperty("Kind").GetString() != "unplaced" && line.GetProperty("Selected").GetBoolean() &&
                                    line.GetProperty("Confidence").GetString() == "high" && string.IsNullOrEmpty(line.GetProperty("Conflict").GetString());
                        Assert.False(sure, "a sure line was left open: " + line.GetProperty("Relation").GetString());
                        if (line.GetProperty("Kind").GetString() == "new")
                            Assert.False(bindsAfter.ContainsKey(line.GetProperty("Relation").GetString()!), "an open new relation was made");
                    }
                }
                // The layouts: the overlay / HUD map has the new aircraft's binds, its cheat sheet is in his folder.
                Assert.True(int.Parse(Regex.Match(Run(engine, ["--profile", profile, "overlay", "map", "--plane", "XF-88_Raven", "--text"]), @"Buttons: (\d+)").Groups[1].Value) >= 20);
                Assert.Contains(Directory.EnumerateFiles(sheets, "*.png", SearchOption.AllDirectories), f => f.Contains("XF-88", StringComparison.Ordinal) && new FileInfo(f).Length > 1000);
                // The relations page follows.
                Assert.True(vm.Relations.Count >= relationsBefore);
                // Nothing in a game folder: the fake install has only what the test put there.
                Assert.Equal(["DCS.exe"], Directory.GetFiles(Path.Combine(install, "bin")).Select(Path.GetFileName).ToArray());

                if (!string.IsNullOrWhiteSpace(render))
                {
                    // The Games section of Settings shows once the install check is done.
                    AvaloniaRenderThread.Wait(vm.RefreshGameInstallsCommand.ExecuteAsync(null));
                    RenderNoticeAndSettings(vm, render);
                }

                // Review: the Expand window with the XF-88 ticked and what is open as its plan.
                bool windowAsked = false;
                vm.ExpandRelationsDialogRequested += () => windowAsked = true;
                AvaloniaRenderThread.Wait(vm.ReviewAutoExpandCommand.ExecuteAsync(raven));
                Assert.True(windowAsked);
                Assert.False(vm.HasAutoExpandNotice);
                Assert.Equal(["DCS:XF-88_Raven"], vm.ExpandTargetTokens());
                Assert.True(vm.HasExpandPlan, vm.ExpandStatus);
                Assert.Equal(raven.ReviewPlan.Length > 0, vm.ExpandCategories.SelectMany(c => c.Lines).Any());
                if (!string.IsNullOrWhiteSpace(render))
                    RenderExpandWindow(vm, render);

                // Undo: the automatic expand's step only (the load's own step stays, one more undo takes it back).
                string beforeUndo = Hash(profile);
                AvaloniaRenderThread.Wait(vm.UndoAutoExpandCommand.ExecuteAsync(null));
                Assert.NotEqual(beforeUndo, Hash(profile));
                Assert.False(vm.CanUndoAutoExpand);
                if (Hash(profile) != hash)
                {
                    Assert.StartsWith("Updated to the new command lists", JoyPro.History.ProfileHistory.Read(profile).UndoSubject!.Description, StringComparison.Ordinal);
                    AvaloniaRenderThread.Wait(vm.UndoLastChangeCommand.ExecuteAsync(null));
                }
                Assert.Equal(hash, Hash(profile));
                Assert.Equal(bindsBefore.Count, Binds(engine, profile).Count);
                // Taken back stays taken back: the next look does not do it again.
                AvaloniaRenderThread.Wait(vm.LookForNewExpandTargetsForTestsAsync());
                Assert.False(AvaloniaRenderThread.Wait(vm.AutoExpandTask));
                Assert.Equal(hash, Hash(profile));

                // Another game: Falcon BMS installed later.
                string bms = Path.Combine(root, "Falcon BMS 4.38");
                Directory.CreateDirectory(Path.Combine(bms, "Bin", "x64"));
                File.WriteAllText(Path.Combine(bms, "Bin", "x64", "Falcon BMS.exe"), string.Empty);
                File.WriteAllText(Path.Combine(bms, "Launcher.exe"), string.Empty);
                Run(engine, ["games", "install", "set", "FalconBMS", bms]);
                toasts.Clear();
                AvaloniaRenderThread.Wait(vm.LookForNewExpandTargetsForTestsAsync());
                Assert.True(AvaloniaRenderThread.Wait(vm.AutoExpandTask), "Falcon BMS was not offered");
                AutoExpandNoticeItem falcon = Assert.Single(vm.AutoExpandNotices);
                Assert.Equal("FalconBMS|FalconBMS", falcon.Target);
                Assert.Matches(@": \d+ commands ready to place, \d+ to check$", falcon.Text);
                Assert.Single(toasts);
                // Prepared only: the profile has nothing of it; the export is the user's, nothing was written into the game.
                Assert.Equal(hash, Hash(profile));
                Assert.DoesNotMatch("FalconBMS", Run(engine, ["--profile", profile, "relations", "show", "Pickle", "--text"]));
                Assert.Equal(2, Directory.GetFiles(bms, "*", SearchOption.AllDirectories).Length);
                // Not now: the notice goes and the same offer does not come again at the next look.
                vm.NotNowAutoExpandCommand.Execute(null);
                Assert.False(vm.HasAutoExpandNotice);
                Assert.False(vm.AutoExpandInsertable);
                toasts.Clear();
                AvaloniaRenderThread.Wait(vm.LookForNewExpandTargetsForTestsAsync());
                Assert.False(AvaloniaRenderThread.Wait(vm.AutoExpandTask), "the same offer came again");
                Assert.False(vm.HasAutoExpandNotice);
                Assert.Empty(toasts);
                Assert.Equal(hash, Hash(profile));

                // Off again: the next update is left alone.
                vm.AutoExpandNew = false;
                string offHash = Hash(profile);
                string knownStamp = File.ReadAllText(known);
                ExpandSyntheticAircraft(lists, "XF-99_Kestrel", 11);
                Module(install, "XF-99", "XF-99_Kestrel", "XF-99 Kestrel");
                AvaloniaRenderThread.Wait(vm.LookForNewExpandTargetsForTestsAsync());
                Assert.False(AvaloniaRenderThread.Wait(vm.AutoExpandTask));
                Assert.Equal(offHash, Hash(profile));
                Assert.Equal(knownStamp, File.ReadAllText(known));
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

    // The switch is one setting (Settings and the Expand window), off on a fresh start, kept over a restart.
    [Fact]
    public void AutoExpandSwitch_IsOffByDefault_AndSurvivesARestart()
    {
        string folder = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "autoexpand-settings-" + Guid.NewGuid().ToString("N"));
        string? previous = Environment.GetEnvironmentVariable("JOYPRO_DATA_DIR");
        Environment.SetEnvironmentVariable("JOYPRO_DATA_DIR", folder);
        try
        {
            Directory.CreateDirectory(AppInfo.SettingsFolder);
            AvaloniaRenderThread.Run(() =>
            {
                MainWindowViewModel first = new(new EngineCliClient(), new AxisTuningFakeCapture(), loadPersistedUiSettings: true);
                Assert.False(first.AutoExpandNew);
                first.AutoExpandNew = true;
                using (JsonDocument saved = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppInfo.SettingsFolder, "ui-settings.json"))))
                    Assert.True(saved.RootElement.GetProperty("autoExpandNew").GetBoolean());
                MainWindowViewModel second = new(new EngineCliClient(), new AxisTuningFakeCapture(), loadPersistedUiSettings: true);
                Assert.True(second.AutoExpandNew);
                second.AutoExpandNew = false;
                MainWindowViewModel third = new(new EngineCliClient(), new AxisTuningFakeCapture(), loadPersistedUiSettings: true);
                Assert.False(third.AutoExpandNew);
            });
        }
        finally
        {
            Environment.SetEnvironmentVariable("JOYPRO_DATA_DIR", previous);
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (Exception)
            {
            }
        }
    }

    // A module folder of the fake DCS install (entry.lua with the input profile name of JoyPro's lists).
    internal static void Module(string install, string folder, string plane, string name)
    {
        string module = Path.Combine(install, "Mods", "aircraft", folder);
        Directory.CreateDirectory(module);
        File.WriteAllText(Path.Combine(module, "entry.lua"),
            "declare_plugin(\"" + folder + "\", {\r\n  displayName = _(\"" + name + "\"),\r\n  InputProfiles = {\r\n    [\"" + plane + "\"] = current_mod_path .. '/Input/" + plane + "',\r\n  },\r\n})\r\n");
    }

    private static void ExpandSyntheticAircraft(string lists, string plane, int seed) =>
        ExpandRelationsRealEngineTests.SyntheticAircraft(Path.Combine(lists, "FA-18C_hornet.html"), Path.Combine(lists, plane + ".html"), seed);

    // Twelve rows of the F/A-18C's list appended to the F-16C's under new ids (an update that gave the F-16C new commands).
    internal static List<string> AddCommands(string target, string source)
    {
        string[] wanted = ["Wheel Brake Left", "Wheel Brake Right", "Launch Bar Control Switch - EXTEND", "Launch Bar Control Switch - RETRACT", "Wing Fold Control Handle - FOLD",
            "Wing Fold Control Handle - SPREAD", "Select Gun", "Select Sidewinder", "Select AMRAAM", "T/O TRIM Button", "Fuel Dump Switch - ON/OFF", "Pilot Salute"];
        Random random = new(5);
        List<string> ids = [];
        System.Text.StringBuilder rows = new();
        foreach (Match m in Regex.Matches(File.ReadAllText(source), @"(\s*<tr>\s*<td>[^<]*</td>\s*<td>([^<]*)</td>\s*<td>[^<]*</td>\s*<td>)([ad][0-9a-z.-]+)(</td>\s*</tr>)"))
        {
            if (!wanted.Contains(m.Groups[2].Value))
                continue;
            string fresh = m.Groups[3].Value.StartsWith('a')
                ? "a" + random.Next(7000, 9999) + "cdnil"
                : "d" + random.Next(70000, 99999) + "pnilunilcd" + random.Next(60, 99) + "vd1vpnilvunil";
            ids.Add(fresh);
            rows.Append(m.Groups[1].Value).Append(fresh).Append(m.Groups[4].Value);
        }
        Assert.Equal(12, ids.Count);
        string text = File.ReadAllText(target);
        int end = text.LastIndexOf("</table>", StringComparison.Ordinal);
        File.WriteAllText(target, text[..end] + rows.ToString().TrimStart('\r', '\n') + "\r\n    " + text[end..]);
        return ids;
    }

    // name -> "device|input|modifiers|groups" of every relation (engine relations export).
    private static Dictionary<string, string> Binds(string engine, string profile)
    {
        string file = Path.Combine(Path.GetDirectoryName(profile)!, "state-" + Guid.NewGuid().ToString("N") + ".json");
        Run(engine, ["--profile", profile, "relations", "export", file]);
        Dictionary<string, string> binds = new(StringComparer.Ordinal);
        using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(file)))
        {
            foreach (JsonElement relation in doc.RootElement.GetProperty("Relations").EnumerateArray())
            {
                string groups = relation.TryGetProperty("Groups", out JsonElement g) && g.ValueKind == JsonValueKind.Array ? string.Join(",", g.EnumerateArray().Select(x => x.GetString())) : string.Empty;
                string bind = "|||";
                if (relation.TryGetProperty("Bind", out JsonElement b) && b.ValueKind == JsonValueKind.Object)
                {
                    string Text(string name) => b.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? string.Empty : string.Empty;
                    string modifiers = b.TryGetProperty("AllReformers", out JsonElement r) && r.ValueKind == JsonValueKind.Array ? string.Join("+", r.EnumerateArray().Select(x => x.GetString())) : string.Empty;
                    bind = Text("Joystick") + "|" + Text("JAxis") + Text("JButton") + "|" + modifiers;
                }
                binds[relation.GetProperty("Name").GetString()!] = bind + "|" + groups;
            }
        }
        File.Delete(file);
        return binds;
    }

    // TEMP trace of the steps (hang hunt).

    private static string Hash(string file) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)));

    private static string Run(string engine, List<string> args)
    {
        List<string> all = ["--status", "false", "--benchmark", "false", "--load-corrections", "false", .. args];
        // (off the render thread's synchronisation context: the test also calls it from inside AvaloniaRenderThread.Run)
        EngineCommandResult result = System.Threading.Tasks.Task.Run(() => new EngineCliClient().RunProcessAsync(engine, all, new EngineRunOptions(), CancellationToken.None)).GetAwaiter().GetResult();
        Assert.True(result.ExitCode == 0, string.Join(" ", args) + ": " + result.StandardError + result.StandardOutput);
        return result.StandardOutput;
    }

    // The notice over the Start page and the switch in Settings, 1280x800 and 2267x1250, Light and Dark.
    private static void RenderNoticeAndSettings(MainWindowViewModel vm, string folder)
    {
        Directory.CreateDirectory(folder);
        foreach ((string theme, ThemeVariant variant) in new[] { ("light", ThemeVariant.Light), ("dark", ThemeVariant.Dark) })
        {
            Application.Current!.RequestedThemeVariant = variant;
            foreach ((int width, int height) in new[] { (1280, 800), (2267, 1250) })
            {
                vm.CurrentStage = UiStage.Start;
                UiDesignRenderTests.RenderWindow(vm, width, height, Path.Combine(folder, "autoexpand-notice-" + width + "-" + theme + ".png"));
            }
            bool notice = vm.HasAutoExpandNotice;
            vm.HasAutoExpandNotice = false;
            vm.CurrentStage = UiStage.Settings;
            vm.SettingsSearchText = "Automatically expand";
            // (twice: the first visit of the page fills its sections after the first frame)
            for (int pass = 0; pass < 2; pass++)
                UiDesignRenderTests.RenderWindow(vm, 1280, 800, Path.Combine(folder, "autoexpand-settings-1280-" + theme + ".png"));
            vm.SettingsSearchText = string.Empty;
            vm.HasAutoExpandNotice = notice;
        }
        vm.CurrentStage = UiStage.Start;
        Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
    }

    private static void RenderExpandWindow(MainWindowViewModel vm, string folder)
    {
        foreach ((string theme, ThemeVariant variant) in new[] { ("light", ThemeVariant.Light), ("dark", ThemeVariant.Dark) })
        {
            Application.Current!.RequestedThemeVariant = variant;
            foreach ((int width, int height) in new[] { (1280, 800), (2267, 1250) })
            {
                using HiddenWindow page = HiddenWindow.Create(new ExpandRelationsWindow { DataContext = vm }, new Size(width, height));
                page.Settle();
                GateRender.Save(page, width, height, 1, Path.Combine(folder, "autoexpand-review-" + width + "-" + theme + ".png"));
            }
        }
        Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
    }
}
