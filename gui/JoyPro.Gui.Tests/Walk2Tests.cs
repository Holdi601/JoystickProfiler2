using System;
using System.Collections.Generic;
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
using JoyPro.Gui.Models;
using JoyPro.Gui.ViewModels;
using JoyPro.Gui.Views;
using JoyPro.Setup;
using Xunit;

namespace JoyPro.Gui.Tests;

// Independent tester walk (opt-in JOYPRO_WALK2_OUT, JOYPRO_WALK2_SETS=a,b,c,d,e,q), kept as a regression test of the second
// new-user walkthrough (2026-11-30): per-aircraft views show only that aircraft's relations, a kept bind does not push the
// picked aircraft off the labelled hardware, a kept member of a directional set gets its whole set, more modifiers never
// cover less, CMS left / right for the F-16 and the A-10C II.
[SupportedOSPlatform("windows")]
public sealed class Walk2Tests
{
    private const string Fixture = "dcs-own-binds";
    private const string WStick = "Joystick - HOTAS Warthog {a5a5a5a5-0000-0000-0000-000000000005}";
    private const string WThr = "Throttle - HOTAS Warthog {a5a5a5a5-0000-0000-0000-000000000006}";

    [Fact]
    public void Walk2_AllSets()
    {
        string? outDir = Environment.GetEnvironmentVariable("JOYPRO_WALK2_OUT");
        if (string.IsNullOrWhiteSpace(outDir))
            return;
        Directory.CreateDirectory(outDir);
        string sets = Environment.GetEnvironmentVariable("JOYPRO_WALK2_SETS") ?? "a,b,c,d,e,q";
        string tmp = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "walk2-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tmp);
        string fx = SetupWizardWalkRenderTests.FindRepoFile(Path.Combine("engine", "tests", "fixtures", "setupwizard", "vkb-virpil-icp-mfd.tsv"))!;
        string header = File.ReadAllLines(fx)[0];
        string setB = Path.Combine(tmp, "set-b.tsv");
        File.WriteAllLines(setB, [header,
            "R-VPC Stick WarBRD-D {5e7b0c10-0000-0000-0000-0000000000b1}\t3344\t43F5\tR-VPC Stick WarBRD-D\tX,Y,Z,RX,RY,SLIDER1\t33\t0",
            File.ReadAllLines(fx).First(l => l.StartsWith("LEFT VPC", StringComparison.Ordinal))]);
        string setD = Path.Combine(tmp, "set-d.tsv");
        File.WriteAllLines(setD, File.ReadAllLines(fx).Where(l => l.StartsWith('#') || l.StartsWith("VKB", StringComparison.Ordinal) || l.StartsWith("LEFT VPC", StringComparison.Ordinal) || l.StartsWith("WINWING ICP", StringComparison.Ordinal)));
        Dictionary<string, string> renB = new() { [WStick] = "R-VPC Stick WarBRD-D {5e7b0c10-0000-0000-0000-0000000000b1}", [WThr] = "LEFT VPC Throttle MT-50 CM {5e7b0c10-0000-0000-0000-000000000004}" };
        Dictionary<string, string> renC = new() { [WStick] = "Logitech Extreme 3D Pro {a5a5a5a5-0000-0000-0000-000000000001}" };
        Dictionary<string, string> renD = new() { [WStick] = "VKB-Sim Gunfighter Modern Combat Pro Twist {5e7b0c10-0000-0000-0000-000000000001}", [WThr] = "LEFT VPC Throttle MT-50 CM {5e7b0c10-0000-0000-0000-000000000004}" };
        List<string> failures = [];
        foreach (string set in sets.Split(','))
        {
            StringBuilder log = new();
            Failures = failures;
            try
            {
                switch (set)
                {
                    case "a": Walk("a", "stick-throttle-pedals.tsv", null, outDir, log, propose: false); break;
                    case "b": Walk("b", setB, renB, outDir, log, propose: false); break;
                    case "c": Walk("c", "stick-only.tsv", renC, outDir, log, propose: false); break;
                    case "d": Walk("d", setD, renD, outDir, log, propose: false); break;
                    case "e": Walk("e", "stick-throttle-pedals.tsv", null, outDir, log, propose: true); break;
                    case "q": Quick("q", "stick-throttle-pedals.tsv", outDir, log); break;
                }
            }
            catch (Exception ex)
            {
                log.AppendLine("EXCEPTION: " + ex);
                failures.Add(set + ": " + ex.Message);
            }
            File.WriteAllText(Path.Combine(outDir, "log-" + set + ".txt"), log.ToString());
        }
        File.WriteAllLines(Path.Combine(outDir, "failures.txt"), failures);
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    private static List<string>? Failures;

    private static void Check(bool ok, string set, string what)
    {
        if (!ok)
            lock (Failures!)
                Failures.Add(set + ": " + what);
    }

    // (owner 2026-11-30) A reason never shows an internal id: a set key (WEAPON_SELECT), a slot or an aircraft id (FA-18C_hornet).
    private static void CheckReasons(string set, SetupWizardViewModel wizard)
    {
        foreach (SetupNotPlacedRow row in wizard.NotPlaced)
        {
            System.Text.RegularExpressions.Match id = System.Text.RegularExpressions.Regex.Match(row.Reason, @"[A-Za-z0-9-]+_[A-Za-z0-9_]+");
            Check(!id.Success, set, "not-placed reason shows the id " + id.Value + ": " + row.Reason);
        }
    }

    private static bool Placed(SetupPlan plan, string aircraft, string function, Func<SetupPlanRelation, bool>? where = null) =>
        plan.Relations.Any(r => !r.Removed && r.Device.Length > 0 && r.Input.Length > 0 && r.Aircraft.Contains(aircraft, StringComparer.OrdinalIgnoreCase) &&
                                string.Equals(r.Function, function, StringComparison.OrdinalIgnoreCase) && (where == null || where(r)));

    private static string LabelOf(SetupPlan plan, SetupPlanRelation r) =>
        plan.Inputs.FirstOrDefault(i => i.Device == r.Device && string.Equals(i.Input, r.Input, StringComparison.OrdinalIgnoreCase))?.Label ?? string.Empty;

    // Items 2-4 of the walkthrough on a plan: the labelled speed brake switch, the trim set around a kept trim, CMS left / right.
    private static void CheckPlan(string set, SetupPlan plan)
    {
        if (set is "a" or "e" or "q")
        {
            foreach (string function in new[] { "airbakeextend", "airbrakeretract" })
                Check(Placed(plan, "A-10C II", function, r => r.Modifier.Length == 0 && LabelOf(plan, r).Contains("SPEED BRAKE", StringComparison.OrdinalIgnoreCase)), set, "A-10C II " + function + " not on the SPEED BRAKE switch");
        }
        if (set is "a" or "b" or "d")
        {
            foreach (string plane in new[] { "F-16C_50", "A-10C II" })
            {
                foreach (string function in new[] { "cms_left", "cms_right" })
                    Check(Placed(plan, plane, function), set, plane + " " + function + " not placed");
            }
        }
        if (set == "c" && plan.Relations.Any(r => r.Kept && r.Function == "trimnoseup" && r.Aircraft.Contains("F-16C_50")))
        {
            foreach (string function in new[] { "trim_nosedown", "trimleft", "trimright" })
                Check(Placed(plan, "F-16C_50", function), set, "F-16 " + function + " missing next to the kept trim nose up");
        }
        if (set == "c")
            CheckStickOnly(set, plan);
        // (a kept bind joined by other aircraft takes the readable function name, not one aircraft's command title)
        foreach (SetupPlanRelation kept in plan.Relations.Where(r => r.Kept && r.KeptName.Length > 0))
            Check(!string.Equals(kept.Name, kept.KeptName, StringComparison.Ordinal), set, "joined kept relation still named " + kept.Name);
    }

    // (fix 2.7.6, walkthrough 3) One Extreme 3D Pro, the user's own binds partly on a Warthog throttle that is not connected.
    private static void CheckStickOnly(string set, SetupPlan plan)
    {
        HashSet<string> connected = plan.Devices.Where(d => d.Connected).Select(d => d.Device).ToHashSet(StringComparer.Ordinal);
        string[] survival = ["launchweapon", "cms_fwd_start_program_or_just_flare", "cms_aft_panic_or_just_chaff"];
        string[] trim = ["trimnoseup", "trim_nosedown", "trimleft", "trimright"];
        foreach (string plane in new[] { "F-16C_50", "A-10C II", "FA-18C_hornet", "Mi-24P_pilot" })
        {
            bool Has(string f) => plan.Relations.Any(r => !r.Removed && string.Equals(r.Function, f, StringComparison.OrdinalIgnoreCase) && r.Aircraft.Contains(plane, StringComparer.OrdinalIgnoreCase)) ||
                                  plan.NotPlaced.Any(n => string.Equals(n.Function, f, StringComparison.OrdinalIgnoreCase) && n.Aircraft.Contains(plane, StringComparer.OrdinalIgnoreCase));
            bool On(string f) => Placed(plan, plane, f, r => connected.Contains(r.Device));
            // (item 1) gun, release and countermeasures on connected hardware: a kept bind on the missing throttle places nothing
            Check(On("trigger2ndstage") || On("trigger1ststage"), set, plane + " has no gun on connected hardware");
            foreach (string f in survival.Where(Has))
                Check(On(f), set, plane + " " + f + " not on connected hardware");
            // (item 2) trim before looking around on the only hat
            if (trim.All(Has))
                foreach (string f in trim)
                    Check(On(f), set, plane + " " + f + " not placed (trim outranks the views on the only hat)");
            // (item 3) one input per game command: anti-skid on / off on one toggle command is not placed twice
            foreach (IGrouping<string, SetupPlanRelation> same in plan.Relations.Where(r => !r.Removed && r.Input.Length > 0 && r.Aircraft.Contains(plane, StringComparer.OrdinalIgnoreCase))
                         .SelectMany(r => r.Nodes.Where(n => string.Equals(n.Aircraft, plane, StringComparison.OrdinalIgnoreCase)).Select(n => (Key: n.Action, Rel: r)))
                         .GroupBy(x => x.Key, x => x.Rel, StringComparer.OrdinalIgnoreCase).Where(g => g.Select(r => r.Input + "|" + r.Modifier).Distinct().Count() > 1))
                Check(same.Any(r => r.Kept), set, plane + " command " + same.Key + " on two inputs: " + string.Join(", ", same.Select(r => r.Name + "@" + r.Input + r.Modifier)));
        }
        // (item 3) parking brake / anti-skid take no unshifted stick button while a survival function is unplaced
        bool survivalMissing = plan.NotPlaced.Any(n => survival.Contains(n.Function, StringComparer.OrdinalIgnoreCase) &&
                                                       n.Aircraft.Any(a => a is "F-16C_50" or "A-10C II" or "FA-18C_hornet" or "Mi-24P_pilot"));
        if (survivalMissing)
            foreach (SetupPlanRelation low in plan.Relations.Where(r => !r.Kept && r.Input.Length > 0 && r.Modifier.Length == 0 && System.Text.RegularExpressions.Regex.IsMatch(r.Function, "^(parkbreak|antiskid)")))
                Check(false, set, low.Name + " takes " + low.Input + " while a survival function is unplaced");
    }

    private static void Walk(string set, string devices, IReadOnlyDictionary<string, string>? rename, string outDir, StringBuilder log, bool propose)
    {
        using OnboardingFlowTests.NewUserWorld world = OnboardingFlowTests.NewUserWorld.Create(devices, Fixture, rename);
        Assert.False(world.Missing, "Build the engine first.");
        AvaloniaRenderThread.Run(() =>
        {
            try
            {
                MainWindowViewModel vm = world.NewVm();
                Wait(vm.RefreshGameCardsCommand.ExecuteAsync(null));
                vm.CurrentStage = UiStage.Start;
                Main(vm, outDir, set + "-01-start-noprofile", log);
                vm.DevicesForWelcome = () => (true, false);
                vm.OpenWelcome();
                Main(vm, outDir, set + "-02-welcome", log);
                log.AppendLine("Welcome: " + string.Join(" | ", vm.WelcomeOptions.Select(o => o.Title + (o.IsSelected ? "[sel]" : string.Empty))));
                vm.SkipWelcomeCommand.Execute(null);
                Wait(vm.CheckDbUpdatesCommand.ExecuteAsync(null));
                log.AppendLine("DB notices 1: " + string.Join(" || ", vm.DbUpdateMessages));
                Wait(vm.CheckDbUpdatesCommand.ExecuteAsync(null));
                log.AppendLine("DB notices 2: " + string.Join(" || ", vm.DbUpdateMessages));
                Main(vm, outDir, set + "-03-start-after-dbcheck", log);

                SetupWizardViewModel wizard = vm.CreateSetupWizard(["DCS", "EliteDangerous"]);
                Wait(wizard.LookAtGameBindsAsync());
                SetupGameChoice dcs = wizard.Games.Single(g => g.GameId == "DCS");
                if (propose)
                    dcs.BindsChoice = SetupGameChoice.Own;
                log.AppendLine("DCS own binds: " + dcs.OwnBinds + " choice=" + dcs.BindsChoice + " per-aircraft=" + string.Join(",", dcs.AircraftBinds.Select(a => a.Name + ":" + a.Binds)) + " ask=" + wizard.AsksProfileTarget + " target=" + wizard.ProfileTarget);
                R(wizard, outDir, set + "-04-games", log);
                Wait(wizard.NextCommand.ExecuteAsync(null));
                log.AppendLine("After games: devices=" + wizard.IsDevicesStep + " status=" + wizard.Status);
                List<RelationListItem> rels = vm.AllRelationsForTests().ToList();
                log.AppendLine("Relations after games step: " + rels.Count + " bound=" + rels.Count(r => r.IsBound) + " -> " + string.Join(" | ", rels.Select(r => r.Name + " @ " + r.BindLabel)));
                foreach (SetupDeviceItem d in wizard.Devices)
                    log.AppendLine("Device " + d.Name + " | " + d.Details + " | role=" + d.SelectedRole?.Title + " | grips=" + d.HasGrips + " grip=" + d.SelectedGrip?.Title + " | picture=" + (d.Picture == null ? "none" : d.Picture.Name + " canDl=" + d.Picture.CanDownload + " has=" + d.Picture.HasPicture));
                R(wizard, outDir, set + "-05-devices", log);
                Wait(wizard.NextCommand.ExecuteAsync(null));
                log.AppendLine("Priorities step=" + wizard.IsPrioritiesStep);
                foreach (GameTreeNode root in wizard.PriorityTree.Roots)
                    log.AppendLine("Tree " + root.Title + " [" + root.Key + "] children=" + root.Children.Count + ": " + string.Join(", ", root.Children.Select(c => c.Title + "[" + c.Key + "]" + (c.HasChildren ? "{" + string.Join("/", c.Children.Select(x => x.Title)) + "}" : ""))));
                string a10 = wizard.PriorityTree.AllNodes().FirstOrDefault(n => n.Title.Contains("A-10C II", StringComparison.Ordinal))?.Key ?? "A-10C_2";
                wizard.AddPriority("F-16C_50");
                wizard.AddPriority(a10, equalToLast: true);
                wizard.AddPriority("FA-18C_hornet");
                wizard.AddPriority("Mi-24P_pilot");
                wizard.AddPriority("EliteDangerous");
                log.AppendLine("Priority argument: " + wizard.PriorityArgument());
                R(wizard, outDir, set + "-06-priorities", log);
                Wait(wizard.NextCommand.ExecuteAsync(null));
                log.AppendLine("HasPlan=" + wizard.HasPlan + " status=" + wizard.Status);
                if (!wizard.HasPlan)
                    return;
                File.Copy(wizard.PlanFile, Path.Combine(outDir, "plan-" + set + "-0.json"), true);
                DumpWorld(world, outDir, set);
                SetupPlan first = wizard.Plan!;
                CheckPlan(set, first);
                log.AppendLine("Plan headline: " + wizard.PlanHeadline);
                log.AppendLine("Plan modifiers: " + string.Join(" | ", wizard.Plan!.Modifiers.Select(m => m.Name + "@" + m.Device + ":" + m.Input)));
                foreach (GameTreeNode n in wizard.CoverageTree.AllNodes())
                    log.AppendLine("Coverage " + n.Title + " " + n.Badge);
                log.AppendLine("PlanNotes: " + string.Join(" || ", wizard.PlanNotes));
                R(wizard, outDir, set + "-07-plan", log);
                Wait(wizard.CompareCoverageCommand.ExecuteAsync(null));
                for (int i = 0; i < 200 && wizard.CoverageChoices.Count == 0; i++)
                    AvaloniaRenderThread.Pump();
                log.AppendLine("Cover more: " + string.Join(" | ", wizard.CoverageChoices.Select(c => c.Title + " = " + c.Text + " planWith=" + c.PlanWith + (c.IsCurrent ? "[now]" : ""))) + " verdict=" + wizard.CoverageVerdict);
                R(wizard, outDir, set + "-08-cover-more", log);
                SetupCoverageChoice? two = wizard.CoverageChoices.FirstOrDefault(c => c.Count == 2 && !c.IsCurrent) ?? wizard.CoverageChoices.FirstOrDefault(c => !c.IsCurrent);
                if (two != null)
                {
                    log.AppendLine("Use choice " + two.Count + " (predicted " + two.Text + ")");
                    Wait(two.UseCommand!.ExecuteAsync(null));
                    for (int i = 0; i < 200 && wizard.CoverageChoices.Count == 0; i++)
                        AvaloniaRenderThread.Pump();
                    File.Copy(wizard.PlanFile, Path.Combine(outDir, "plan-" + set + "-1.json"), true);
                    // (item 4) more modifiers never cover less for a picked aircraft
                    if (wizard.Plan!.Modifiers.Count >= first.Modifiers.Count)
                    {
                        foreach (SetupQuality q in first.Quality.Where(q => q.Tier >= 0))
                        {
                            SetupQuality? now = wizard.Plan.Quality.FirstOrDefault(x => x.Aircraft == q.Aircraft);
                            Check(now != null && now.EssentialPlaced >= q.EssentialPlaced && now.Placed >= q.Placed, set,
                                  "more modifiers cover less for " + q.Aircraft + ": essentials " + q.EssentialPlaced + "->" + now?.EssentialPlaced + ", placed " + q.Placed + "->" + now?.Placed);
                        }
                    }
                    CheckPlan(set, wizard.Plan);
                    // (item 4 of walkthrough 3) "the plan now" follows the plan in use at once
                    int usedNow = wizard.Plan!.Modifiers.Count(m => !m.Switch);
                    Check(wizard.CoverageChoices.Count(c => c.IsCurrent) == 1 && wizard.CoverageChoices.All(c => c.IsCurrent == (c.Count == usedNow)), set,
                          "cover more: 'the plan now' is not on the plan in use (" + usedNow + " modifiers): " + string.Join(" | ", wizard.CoverageChoices.Select(c => c.Count + (c.IsCurrent ? "[now]" : ""))));
                    log.AppendLine("After use: headline=" + wizard.PlanHeadline + " modifiers=" + string.Join(" | ", wizard.Plan!.Modifiers.Select(m => m.Name + "@" + m.Input)));
                    log.AppendLine("After use cover: " + string.Join(" | ", wizard.CoverageChoices.Select(c => c.Title + " = " + c.Text + (c.IsCurrent ? "[now]" : ""))));
                    foreach (GameTreeNode n in wizard.CoverageTree.AllNodes())
                        log.AppendLine("Coverage2 " + n.Title + " " + n.Badge);
                    log.AppendLine("PlanNotes2: " + string.Join(" || ", wizard.PlanNotes));
                    R(wizard, outDir, set + "-09-plan-after-use", log);
                }
                Wait(wizard.NextCommand.ExecuteAsync(null));
                log.AppendLine("Review step=" + wizard.IsReviewStep);
                Wait(wizard.RefreshSheetAsync());
                R(wizard, outDir, set + "-10-review", log);
                log.AppendLine("Review aircraft: " + string.Join(" | ", wizard.ReviewAircraft.Select(a => a.Title + "[" + a.Id + "]")));
                foreach (SetupRoleOption aircraft in wizard.ReviewAircraft.ToList())
                {
                    wizard.SelectedReviewAircraft = aircraft;
                    foreach (SetupRoleOption device in wizard.ReviewDevices.ToList())
                    {
                        wizard.SelectedReviewDevice = device;
                        log.AppendLine("Review [" + aircraft.Title + "] " + device.Title + ": " + string.Join(" | ", wizard.ReviewRows.Select(r => r.Input + "=" + r.Name)));
                        // (item 1) one aircraft's review shows only relations with a node of that aircraft, each function once per input
                        if (aircraft.Id.Length > 0 && !aircraft.Id.StartsWith("pick:", StringComparison.Ordinal))
                        {
                            foreach (SetupReviewRow row in wizard.ReviewRows.Where(r => !r.Relation.Aircraft.Contains(aircraft.Id, StringComparer.OrdinalIgnoreCase)))
                                Check(false, set, "review of " + aircraft.Id + " shows " + row.Name + " (no node of it)");
                            foreach (IGrouping<string, SetupReviewRow> twice in wizard.ReviewRows.GroupBy(r => r.Relation.Input + "|" + r.Relation.Modifier + "|" + r.Name).Where(g => g.Count() > 1))
                                Check(false, set, "review of " + aircraft.Id + " shows " + twice.First().Name + " twice on one input");
                        }
                    }
                }
                wizard.SelectedReviewAircraft = wizard.ReviewAircraft.FirstOrDefault(a => a.Title.Contains("F-16", StringComparison.Ordinal)) ?? wizard.SelectedReviewAircraft;
                int k = 0;
                foreach (SetupRoleOption device in wizard.ReviewDevices.ToList())
                {
                    wizard.SelectedReviewDevice = device;
                    Wait(wizard.RefreshSheetAsync());
                    log.AppendLine("Review picture for " + device.Title + ": " + (wizard.SelectedDevicePicture == null ? "none" : "canDl=" + wizard.SelectedDevicePicture.CanDownload + " photos=" + wizard.SelectedDevicePicture.Photos.Count));
                    R(wizard, outDir, set + "-11-review-F16-dev" + (++k), log);
                }
                log.AppendLine("Not placed (" + wizard.NotPlaced.Count + "): " + string.Join(" | ", wizard.NotPlaced.Select(r => r.Name + ": " + r.Reason)));
                CheckReasons(set, wizard);
                log.AppendLine("General notes: " + string.Join(" || ", wizard.GeneralNotes));
                Wait(wizard.ApplyCommand.ExecuteAsync(null));
                log.AppendLine("Applied=" + wizard.Applied + " status=" + wizard.Status + " saved=" + wizard.ProfileSavedText);
                R(wizard, outDir, set + "-12-finish", log);
                foreach (string format in new[] { "png", "pdf" })
                {
                    Wait(wizard.MakePicturesCommand.ExecuteAsync(format));
                    log.AppendLine("Pictures " + format + ": " + wizard.PicturesFolder + " -> " + (Directory.Exists(wizard.PicturesFolder) ? string.Join(", ", Directory.GetFiles(wizard.PicturesFolder, "*", SearchOption.AllDirectories).Select(Path.GetFileName)) : "missing"));
                    if (Directory.Exists(wizard.PicturesFolder))
                    {
                        string dest = Path.Combine(outDir, set + "-pictures-" + format);
                        Directory.CreateDirectory(dest);
                        foreach (string f in Directory.GetFiles(wizard.PicturesFolder, "*." + format, SearchOption.AllDirectories).Take(12))
                            File.Copy(f, Path.Combine(dest, Path.GetFileName(f)), true);
                    }
                }
                // Layout window over the profile.
                wizard.ShowLayoutPreviewCommand.Execute(null);
                if (vm.LayoutWindow is { } lw)
                {
                    Wait(lw.LoadAsync());
                    for (int i = 0; i < 200 && lw.IsWorking; i++)
                        AvaloniaRenderThread.Pump();
                    RenderWindow(new LayoutWindow { DataContext = lw, Width = 1280, Height = 800 }, Path.Combine(outDir, set + "-13-layoutwindow-light.png"), log, set + "-13-layoutwindow");
                }
                wizard.FinishCommand.Execute(null);
                Main(vm, outDir, set + "-14-start-after", log);
                log.AppendLine("Start after: new=" + string.Join(",", vm.AutoSetupNewGames.Select(g => g.GameId)) + " own=" + string.Join(",", vm.AutoSetupOwnGames.Select(g => g.GameId)) +
                               " profile=" + string.Join(",", vm.AutoSetupProfileGames.Select(g => g.GameId)) + " duplicates='" + vm.DuplicateImportNotice + "' status='" + vm.StatusText + "' hasProfile=" + vm.HasProfile + " noProfileChoice=" + vm.ShowsNoProfileChoice);
                vm.CurrentStage = UiStage.Relations;
                Main(vm, outDir, set + "-15-relations-after", log);
                List<RelationListItem> after = vm.AllRelationsForTests().ToList();
                log.AppendLine("Relations after apply: " + after.Count + " -> " + string.Join(" | ", after.Select(r => r.Name + " @ " + r.BindLabel)));
                vm.StopGameConfigWatcher();
            }
            finally
            {
                Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
            }
        });
    }

    private static void Quick(string set, string devices, string outDir, StringBuilder log)
    {
        using OnboardingFlowTests.NewUserWorld world = OnboardingFlowTests.NewUserWorld.Create(devices, Fixture);
        AvaloniaRenderThread.Run(() =>
        {
            try
            {
                MainWindowViewModel vm = world.NewVm();
                Wait(vm.RefreshGameCardsCommand.ExecuteAsync(null));
                Wait(vm.StartQuickSetupAsync());
                SetupWizardViewModel wizard = vm.SetupWizard!;
                QuickFlow.ToReview(wizard);
                log.AppendLine("Quick start asks=" + wizard.QuickAsksStart + " summary=" + wizard.QuickSummary + " target=" + wizard.ProfileTarget + " games-with-binds=" + string.Join(",", wizard.GamesWithBindsQuestion.Select(g => g.GameId + ":" + g.OwnBinds + ":" + g.BindsChoice)));
                R(wizard, outDir, set + "-51-quick-start", log);
                wizard.ProfileTarget = "Quick pilot";
                Wait(wizard.QuickStartNextCommand.ExecuteAsync(null));
                QuickFlow.ToReview(wizard);
                log.AppendLine("Quick review=" + wizard.IsReviewStep + " status=" + wizard.Status + " summary=" + wizard.QuickSummary);
                if (wizard.Plan != null)
                {
                    CheckPlan(set, wizard.Plan);
                    File.Copy(wizard.PlanFile, Path.Combine(outDir, "plan-" + set + ".json"), true);
                    log.AppendLine("Quick kept=" + SetupWizardViewModel.KeptBindCount(wizard.Plan));
                }
                log.AppendLine("Quick lines: " + string.Join(" || ", wizard.QuickLines));
                log.AppendLine("Quick warnings: " + string.Join(" || ", wizard.QuickWarnings));
                log.AppendLine("Quick notes: " + string.Join(" || ", wizard.QuickNotes));
                log.AppendLine("Quick not placed (" + wizard.NotPlaced.Count + "): " + string.Join(" | ", wizard.NotPlaced.Select(r => r.Name + ": " + r.Reason)));
                CheckReasons(set, wizard);
                R(wizard, outDir, set + "-53-quick-review", log);
                Wait(wizard.ApplyCommand.ExecuteAsync(null));
                log.AppendLine("Quick applied=" + wizard.Applied + " summary=" + wizard.QuickSummary + " status=" + wizard.Status);
                R(wizard, outDir, set + "-54-quick-done", log);
                wizard.FinishCommand.Execute(null);
                Main(vm, outDir, set + "-55-start-after", log);
                log.AppendLine("Quick start after: hasProfile=" + vm.HasProfile + " profile=" + string.Join(",", vm.AutoSetupProfileGames.Select(g => g.GameId)) + " new=" + string.Join(",", vm.AutoSetupNewGames.Select(g => g.GameId)) + " status=" + vm.StatusText);
                vm.StopGameConfigWatcher();
            }
            finally
            {
                Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
            }
        });
    }

    // The wizard at 1280x800 light (+ the texts on screen into the log).
    private static void R(SetupWizardViewModel vm, string outDir, string name, StringBuilder log)
    {
        Application.Current!.RequestedThemeVariant = ThemeVariant.Light;
        RenderWindow(new SetupWizardWindow { DataContext = vm, Width = 1280, Height = 800 }, Path.Combine(outDir, name + "-light.png"), log, name);
        Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
    }

    private static void RenderWindow(Window window, string file, StringBuilder log, string name)
    {
        Size size = new(1280, 800);
        Control content = (Control)window.Content!;
        if (content is Panel panel)
            panel.Background = new SolidColorBrush(Color.Parse("#F3F3F3"));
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
            content.Measure(size);
            content.Arrange(new Rect(size));
            AvaloniaRenderThread.Pump();
            RenderPanels.UnvirtualizeItemsControls(window);
        }
        using RenderTargetBitmap page = new(new PixelSize(1280, 800));
        page.Render(content);
        using RenderTargetBitmap bitmap = new(new PixelSize(1280, 800));
        using (DrawingContext context = bitmap.CreateDrawingContext())
        {
            context.FillRectangle(new SolidColorBrush(Color.Parse("#F7F7F7")), new Rect(size));
            context.DrawImage(page, new Rect(size), new Rect(size));
        }
        bitmap.Save(file);
        Texts(content, log, name);
        window.Close();
    }

    private static void Texts(Visual root, StringBuilder log, string name)
    {
        List<string> texts = [];
        foreach (Visual v in root.GetVisualDescendants().Prepend(root))
        {
            string? t = v switch
            {
                TextBlock tb => tb.Text ?? tb.Inlines?.Text,
                TextBox box => box.Text,
                _ => null
            };
            if (!string.IsNullOrWhiteSpace(t) && v.IsEffectivelyVisible)
                texts.Add(t.Replace("\n", " / "));
        }
        List<string> bad = texts.Where(KeepOwnBindsTests.LooksInternal).Distinct().ToList();
        log.AppendLine("[texts " + name + "] " + texts.Count + " texts; internal-looking: " + (bad.Count == 0 ? "none" : string.Join(" ## ", bad)));
        File.AppendAllLines(Path.Combine(Environment.GetEnvironmentVariable("JOYPRO_WALK2_OUT")!, "texts-" + name[..1] + ".txt"), texts.Select(x => name + "\t" + x));
    }

    private static void Main(MainWindowViewModel vm, string outDir, string name, StringBuilder log)
    {
        using HiddenWindow main = NavPagesTests.Show(vm, ThemeVariant.Light, 1280, 800);
        main.Settle();
        NavPagesTests.Save(main, Path.Combine(outDir, name + "-light.png"));
        Texts(main.Page, log, name);
    }

    // (opt-in JOYPRO_WALK2_KEEP=1) The temp world and the engine's setup plan call, to run the planner again by hand.
    private static void DumpWorld(OnboardingFlowTests.NewUserWorld world, string outDir, string set)
    {
        if (Environment.GetEnvironmentVariable("JOYPRO_WALK2_KEEP") != "1")
            return;
        string dest = Path.Combine(outDir, "world-" + set);
        foreach (string file in Directory.GetFiles(world.Root, "*", SearchOption.AllDirectories))
        {
            if (file.Contains(Path.DirectorySeparatorChar + "pictures" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || new FileInfo(file).Length > 50_000_000)
                continue;
            string target = Path.Combine(dest, Path.GetRelativePath(world.Root, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, true);
        }
        List<string> lines;
        lock (world.Engine.Calls)
            lines = world.Engine.Calls.Where(c => c.Zip(c.Skip(1)).Any(p => p.First == "setup" && p.Second == "plan")).Select(c => string.Join("\u001f", c)).ToList();
        File.WriteAllLines(Path.Combine(outDir, "calls-" + set + ".txt"), lines.Prepend("ROOT\u001f" + world.Root));
    }

    private static void Wait(Task task)
    {
        if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
            AvaloniaRenderThread.Wait(task);
        else
            task.GetAwaiter().GetResult();
    }
}
