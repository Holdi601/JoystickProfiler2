using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Styling;
using JoyPro.Gui.Models;
using JoyPro.Gui.ViewModels;
using JoyPro.Setup;
using Xunit;
using Xunit.Abstractions;

namespace JoyPro.Gui.Tests;

// "Keep my binds" as a new user meets it (walkthrough 2026-11-29 at main 171ed4e5): a fake DCS whose Saved Games has 11
// binds of the user's own (engine\tests\fixtures\dcs-own-binds: F-16C, F/A-18C and the Mi-24P pilot on the Warthog stick
// and throttle, plus a default the user removed, which is no bind) and the real engine in the write sandbox.
//   - Only the user's own binds come in: exactly 11, none from DCS's default.lua, none on the pedals the user never
//     bound; "N of your binds kept" says 11 (the same number as the first step's question).
//   - Every name a user sees is readable: no "<title>__<device>__<input>__<id>__axis" machine key, no device GUID, no
//     raw aircraft id in the review list, the not-placed reasons or the notes.
//   - The full wizard and the quick path (whose default is "keep" too).
// The walk with pictures (sets a and d of the walkthrough, every screen from the Start page to the printed pictures) is
// opt-in: set JOYPRO_IMPORT_WALK_OUT=<folder>.
[SupportedOSPlatform("windows")]
public sealed class KeepOwnBindsTests(ITestOutputHelper output)
{
    private const string Fixture = "dcs-own-binds";
    private const int UserBinds = 11;

    // The relation names the import gives the user's binds: DCS's own command titles. One relation per button or axis for
    // all its aircraft (2.7.13): the trigger is the F-16's and the Hornet's, pitch and roll the F-16's and the Mi-24P's, so
    // the 11 binds are 8 relations.
    private static readonly string[] OwnNames =
    [
        "Pitch", "Roll", "TRIM Button - NOSE UP", "Countermeasures Management Switch - Fwd",
        "Weapon Release Button", "Gun Trigger - SECOND DETENT (Press to shoot)", "Speed Brake Switch - EXTEND", "Dispense Switch - Aft(FLARE)/Center(OFF)"
    ];

    // A name a person must never read: the import's machine key, a device GUID, a raw input id or a DCS folder id.
    internal static bool LooksInternal(string text) =>
        text.Contains("__", StringComparison.Ordinal) || Regex.IsMatch(text, @"\{?[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-|\ba5a5a5a5\b|JOY_(BTN|[XYZ]\b|R[XYZ]\b)|_AI_Menu\b|\bF-16C_50\b|\bFA-18C_hornet\b");

    [Fact]
    public async Task FullWizard_KeepsExactlyTheUsersOwnBinds_WithReadableNames()
    {
        using OnboardingFlowTests.NewUserWorld world = OnboardingFlowTests.NewUserWorld.Create(dcsFixture: Fixture);
        Assert.False(world.Missing, "Build the engine first (engine/bin/x64/" + TestEngine.Configuration + "/engine.exe).");
        MainWindowViewModel vm = world.NewVm();
        await vm.RefreshGameCardsCommand.ExecuteAsync(null);
        SetupWizardViewModel wizard = vm.CreateSetupWizard(["DCS", "EliteDangerous"]);
        await wizard.LookAtGameBindsAsync();
        SetupGameChoice dcs = wizard.Games.Single(g => g.GameId == "DCS");
        Assert.Equal(UserBinds, dcs.OwnBinds);
        Assert.True(dcs.KeepsBinds, "keeping them is the default");
        Assert.Equal(["F-16C Block 50/52:5", "F/A-18C Hornet Lot 20:4", "Mi-24P:2"],
            dcs.AircraftBinds.Select(a => a.Name + ":" + a.Binds).OrderBy(s => s, StringComparer.Ordinal).ToArray());

        await wizard.NextCommand.ExecuteAsync(null);
        Assert.True(wizard.IsDevicesStep, wizard.Status);
        Assert.True(dcs.Imported, wizard.Status);
        Assert.Contains(world.Engine.Calls, c => OnboardingFlowTests.Seq(c, "dcs", "import") && !c.Contains("--include-defaults"));
        AssertOnlyOwnRelations(vm);
        Assert.Equal(string.Empty, vm.DuplicateImportNotice);

        await wizard.NextCommand.ExecuteAsync(null);
        await wizard.NextCommand.ExecuteAsync(null);
        await wizard.NextCommand.ExecuteAsync(null);
        Assert.True(wizard.IsReviewStep, wizard.Status);
        AssertPlanKeepsOwnBinds(wizard);
        AssertReviewIsReadable(wizard);

        await wizard.ApplyCommand.ExecuteAsync(null);
        Assert.True(wizard.Applied, wizard.Status);
        wizard.FinishCommand.Execute(null);
        // The Start page says at once what the wizard did: both games are done, none is "nothing assigned", and the card
        // does not offer to fill the gaps of the games just laid out (walkthrough 2026-11-30).
        Assert.Empty(vm.AutoSetupNewGames);
        Assert.Empty(vm.AutoSetupOwnGames);
        Assert.Empty(vm.AutoSetupProfileGames);
        Assert.False(vm.ShowAutoSetupCard);
        Assert.True(vm.ShowsSetupWizardButton);
        Assert.Equal(string.Empty, vm.DuplicateImportNotice);
    }

    [Fact]
    public async Task QuickPath_KeepsExactlyTheUsersOwnBinds_AndAsksAircraftInATree()
    {
        using OnboardingFlowTests.NewUserWorld world = OnboardingFlowTests.NewUserWorld.Create(dcsFixture: Fixture);
        Assert.False(world.Missing, "Build the engine first.");
        MainWindowViewModel vm = world.NewVm();
        await vm.RefreshGameCardsCommand.ExecuteAsync(null);
        await vm.StartQuickSetupAsync();
        SetupWizardViewModel wizard = vm.SetupWizard!;
        await QuickFlow.ToReviewAsync(wizard);
        Assert.True(wizard.QuickAsksStart, wizard.QuickSummary);
        SetupGameChoice dcs = wizard.GamesWithBindsQuestion.Single();
        Assert.True(dcs.KeepsBinds, "the quick path keeps the user's binds by default");
        wizard.ProfileTarget = "Quick keep";
        await wizard.QuickStartNextCommand.ExecuteAsync(null);
        await QuickFlow.ToReviewAsync(wizard);
        Assert.True(dcs.Imported, wizard.Status);
        AssertOnlyOwnRelations(vm);
        await QuickFlow.ToReviewAsync(wizard);
        Assert.True(wizard.IsReviewStep, wizard.Status + " / " + wizard.QuickSummary);
        AssertPlanKeepsOwnBinds(wizard);
        AssertReviewIsReadable(wizard);
        await wizard.ApplyCommand.ExecuteAsync(null);
        Assert.True(wizard.Applied, wizard.Status);
        // The Done screen says what was done, not what to do before it.
        Assert.DoesNotContain("Look at the list", wizard.QuickSummary);
        Assert.DoesNotContain("press the blue button", wizard.QuickSummary);
    }

    // The relations after "Keep my binds": exactly the user's 11 binds (8 buttons and axes), by DCS's command titles, none on the pedals.
    private void AssertOnlyOwnRelations(MainWindowViewModel vm)
    {
        List<RelationListItem> relations = vm.AllRelationsForTests().ToList();
        output.WriteLine(string.Join(Environment.NewLine, relations.Select(r => r.Name + " | " + r.BindLabel)));
        Assert.Equal(OwnNames.Length, relations.Count(r => r.IsBound));
        Assert.DoesNotContain(relations, r => r.IsBound && r.BindDeviceFull.Contains("Rudder", StringComparison.OrdinalIgnoreCase));
        Assert.All(relations, r => Assert.False(LooksInternal(r.Name), r.Name));
        Assert.Equal(OwnNames.OrderBy(n => n, StringComparer.Ordinal), relations.Select(r => r.Name).OrderBy(n => n, StringComparer.Ordinal));
    }

    // The plan keeps the 11 binds and counts them like the first step does; nothing kept sits on a device the user did
    // not bind; the pedals get the rudder and the toe brakes.
    private static void AssertPlanKeepsOwnBinds(SetupWizardViewModel wizard)
    {
        SetupPlan plan = wizard.Plan!;
        List<SetupPlanRelation> kept = plan.Relations.Where(r => r.Kept).ToList();
        Assert.Equal(UserBinds, SetupWizardViewModel.KeptBindCount(plan));
        Assert.Equal(OwnNames.Length, kept.Count);
        Assert.All(kept, r => Assert.DoesNotContain("Rudder", r.Device, StringComparison.OrdinalIgnoreCase));
        if (!wizard.QuickMode)
            Assert.Contains("11 of your binds kept", wizard.PlanHeadline);
        SetupDevice pedals = plan.Devices.Single(d => d.Role == SetupRoles.Pedals);
        List<string> onPedals = plan.Relations.Where(r => r.Device == pedals.Device && r.Input.Length > 0).Select(r => r.Function).Distinct().ToList();
        Assert.Contains("rudder", onPedals);
        Assert.DoesNotContain(onPedals, f => f is "pitch" or "roll" || f.StartsWith("throttle", StringComparison.Ordinal));
    }

    // Every device's review list, the not-placed list and the notes: names a person reads.
    private static void AssertReviewIsReadable(SetupWizardViewModel wizard)
    {
        foreach (SetupRoleOption device in wizard.ReviewDevices.ToList())
        {
            wizard.SelectedReviewDevice = device;
            Assert.All(wizard.ReviewRows, row => Assert.False(LooksInternal(row.Name), device.Title + ": " + row.Name));
        }
        Assert.All(wizard.NotPlaced, row => Assert.False(LooksInternal(row.Name) || LooksInternal(row.Reason), row.Name + ": " + row.Reason));
        Assert.All(wizard.GeneralNotes, note => Assert.False(LooksInternal(note), note));
        Assert.DoesNotContain(wizard.Plan!.Notes, note => note.Contains("_AI_Menu", StringComparison.Ordinal));
    }

    // ---- the walk with pictures (opt-in) ----

    [Fact]
    public void Walk_RendersEveryScreen_SetsAAndD()
    {
        string? outDir = Environment.GetEnvironmentVariable("JOYPRO_IMPORT_WALK_OUT");
        if (string.IsNullOrWhiteSpace(outDir))
            return;
        Directory.CreateDirectory(outDir);
        string? fixtures = SetupWizardWalkRenderTests.FindRepoFile(Path.Combine("engine", "tests", "fixtures", "setupwizard", "vkb-virpil-icp-mfd.tsv"));
        Assert.NotNull(fixtures);
        // Set d: VKB stick, VPC throttle and the WinWing ICP (no pedals); the user's binds on the stick and throttle.
        string setD = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "walk-set-d-" + Guid.NewGuid().ToString("N")[..8] + ".tsv");
        Directory.CreateDirectory(Path.GetDirectoryName(setD)!);
        File.WriteAllLines(setD, File.ReadAllLines(fixtures!).Where(l => l.StartsWith('#') || l.StartsWith("VKB", StringComparison.Ordinal) || l.StartsWith("LEFT VPC", StringComparison.Ordinal) || l.StartsWith("WINWING ICP", StringComparison.Ordinal)));
        try
        {
            WalkOne("a", "stick-throttle-pedals.tsv", null, outDir, quick: true);
            WalkOne("d", setD, new Dictionary<string, string>
            {
                ["Joystick - HOTAS Warthog {a5a5a5a5-0000-0000-0000-000000000005}"] = "VKB-Sim Gunfighter Modern Combat Pro Twist {5e7b0c10-0000-0000-0000-000000000001}",
                ["Throttle - HOTAS Warthog {a5a5a5a5-0000-0000-0000-000000000006}"] = "LEFT VPC Throttle MT-50 CM {5e7b0c10-0000-0000-0000-000000000004}"
            }, outDir, quick: false);
        }
        finally
        {
            File.Delete(setD);
        }
    }

    private void WalkOne(string set, string devices, IReadOnlyDictionary<string, string>? rename, string outDir, bool quick)
    {
        StringBuilder log = new();
        using (OnboardingFlowTests.NewUserWorld world = OnboardingFlowTests.NewUserWorld.Create(devices, Fixture, rename))
        {
            Assert.False(world.Missing, "Build the engine first.");
            AvaloniaRenderThread.Run(() =>
            {
                try
                {
                    MainWindowViewModel vm = world.NewVm();
                    Wait(vm.RefreshGameCardsCommand.ExecuteAsync(null));
                    vm.CurrentStage = UiStage.Start;
                    Main(vm, outDir, set, "01-start-noprofile");
                    vm.DevicesForWelcome = () => (true, false);
                    vm.OpenWelcome();
                    Main(vm, outDir, set, "02-welcome");
                    log.AppendLine("Welcome: " + string.Join(" | ", vm.WelcomeOptions.Select(o => o.Title + (o.IsSelected ? "[sel]" : string.Empty))) + " tourLength=" + vm.IsWelcomeTourPicked);
                    vm.SkipWelcomeCommand.Execute(null);
                    // The DB check twice on the fresh data folder (the first used to record a baseline only).
                    Wait(vm.CheckDbUpdatesCommand.ExecuteAsync(null));
                    Wait(vm.CheckDbUpdatesCommand.ExecuteAsync(null));
                    log.AppendLine("DB notices: " + string.Join(" || ", vm.DbUpdateMessages));
                    Main(vm, outDir, set, "03-start-after-dbcheck");

                    SetupWizardViewModel wizard = vm.CreateSetupWizard(["DCS", "EliteDangerous"]);
                    Wait(wizard.LookAtGameBindsAsync());
                    SetupGameChoice dcs = wizard.Games.Single(g => g.GameId == "DCS");
                    log.AppendLine("DCS own binds: " + dcs.OwnBinds + " keep=" + dcs.KeepsBinds + " hint=" + string.Join(",", wizard.Games.Select(g => g.Hint)));
                    SetupWizardWalkRenderTests.RenderAll(wizard, outDir, set + "-04-games");
                    Wait(wizard.NextCommand.ExecuteAsync(null));
                    Assert.True(wizard.IsDevicesStep, wizard.Status);
                    log.AppendLine("Relations after keep: " + vm.AllRelationsForTests().Count + " -> " + string.Join(" | ", vm.AllRelationsForTests().Select(r => r.Name + " @ " + r.BindLabel)));
                    log.AppendLine("Devices: " + string.Join(" | ", wizard.Devices.Select(d => d.Name + " grips=" + d.HasGrips + " grip=" + d.SelectedGrip?.Title + " picture=" + (d.Picture != null))));
                    SetupWizardWalkRenderTests.RenderAll(wizard, outDir, set + "-05-devices");
                    Wait(wizard.NextCommand.ExecuteAsync(null));
                    Assert.True(wizard.IsPrioritiesStep, wizard.Status);
                    wizard.AddPriority("F-16C_50");
                    wizard.AddPriority("FA-18C_hornet", equalToLast: true);
                    wizard.AddPriority("Mi-24P_pilot");
                    wizard.AddPriority("EliteDangerous");
                    SetupWizardWalkRenderTests.RenderAll(wizard, outDir, set + "-06-priorities");
                    Wait(wizard.NextCommand.ExecuteAsync(null));
                    Assert.True(wizard.HasPlan, wizard.Status);
                    log.AppendLine("Plan: " + wizard.PlanHeadline);
                    SetupWizardWalkRenderTests.RenderAll(wizard, outDir, set + "-07-plan");
                    Wait(wizard.NextCommand.ExecuteAsync(null));
                    Assert.True(wizard.IsReviewStep, wizard.Status);
                    Wait(wizard.RefreshSheetAsync());
                    SetupWizardWalkRenderTests.RenderAll(wizard, outDir, set + "-08-review");
                    foreach (SetupRoleOption device in wizard.ReviewDevices.ToList())
                    {
                        wizard.SelectedReviewDevice = device;
                        log.AppendLine("Review " + device.Title + ": " + string.Join(" | ", wizard.ReviewRows.Select(r => r.Input + "=" + r.Name)));
                    }
                    log.AppendLine("Not placed: " + string.Join(" | ", wizard.NotPlaced.Take(30).Select(r => r.Name + ": " + r.Reason)));
                    log.AppendLine("Notes: " + string.Join(" | ", wizard.GeneralNotes));
                    Wait(wizard.ApplyCommand.ExecuteAsync(null));
                    Assert.True(wizard.Applied, wizard.Status);
                    SetupWizardWalkRenderTests.RenderAll(wizard, outDir, set + "-09-finish");
                    Wait(wizard.MakePicturesCommand.ExecuteAsync("png"));
                    foreach (string png in Directory.GetFiles(wizard.PicturesFolder, "*.png", SearchOption.AllDirectories).OrderBy(p => p).Take(4))
                        File.Copy(png, Path.Combine(outDir, set + "-10-picture-" + Path.GetFileName(png)), true);
                    wizard.FinishCommand.Execute(null);
                    Main(vm, outDir, set, "11-start-after");
                    log.AppendLine("Start after: new=" + string.Join(",", vm.AutoSetupNewGames.Select(g => g.GameId)) + " own=" + string.Join(",", vm.AutoSetupOwnGames.Select(g => g.GameId)) +
                                   " profile=" + string.Join(",", vm.AutoSetupProfileGames.Select(g => g.GameId)) + " duplicates='" + vm.DuplicateImportNotice + "' status='" + vm.StatusText + "'");
                    vm.CurrentStage = UiStage.Relations;
                    Main(vm, outDir, set, "12-relations-after");
                    vm.StopGameConfigWatcher();
                }
                finally
                {
                    Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
                }
            });
        }
        if (quick)
            WalkQuick(set, devices, rename, outDir, log);
        File.WriteAllText(Path.Combine(outDir, "log-" + set + ".txt"), log.ToString());
    }

    private static void WalkQuick(string set, string devices, IReadOnlyDictionary<string, string>? rename, string outDir, StringBuilder log)
    {
        using OnboardingFlowTests.NewUserWorld world = OnboardingFlowTests.NewUserWorld.Create(devices, Fixture, rename);
        AvaloniaRenderThread.Run(() =>
        {
            try
            {
                MainWindowViewModel vm = world.NewVm();
                Wait(vm.RefreshGameCardsCommand.ExecuteAsync(null));
                Wait(vm.StartQuickSetupAsync());
                SetupWizardViewModel wizard = vm.SetupWizard!;
                QuickFlow.ToReview(wizard);
                SetupWizardWalkRenderTests.RenderAll(wizard, outDir, set + "-51-quick-start");
                wizard.ProfileTarget = "Quick pilot";
                Wait(wizard.QuickStartNextCommand.ExecuteAsync(null));
                QuickFlow.ToReview(wizard);
                Assert.True(wizard.IsReviewStep, wizard.Status + " / " + wizard.QuickSummary);
                log.AppendLine("Quick: kept=" + SetupWizardViewModel.KeptBindCount(wizard.Plan!) + " summary=" + wizard.QuickSummary);
                SetupWizardWalkRenderTests.RenderAll(wizard, outDir, set + "-53-quick-review");
                Wait(wizard.ApplyCommand.ExecuteAsync(null));
                SetupWizardWalkRenderTests.RenderAll(wizard, outDir, set + "-54-quick-done");
                log.AppendLine("Quick done: " + wizard.QuickSummary + " / " + wizard.Status);
                vm.StopGameConfigWatcher();
            }
            finally
            {
                Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
            }
        });
    }

    // The main window in Light at 1280x800 (the pages a new user sees between the wizard's steps).
    private static void Main(MainWindowViewModel vm, string outDir, string set, string name)
    {
        foreach ((string theme, ThemeVariant variant) in new[] { ("light", ThemeVariant.Light), ("dark", ThemeVariant.Dark) })
        {
            using HiddenWindow main = NavPagesTests.Show(vm, variant, 1280, 800);
            main.Settle();
            NavPagesTests.Save(main, Path.Combine(outDir, set + "-" + name + "-" + theme + ".png"));
        }
    }

    private static void Wait(Task task)
    {
        if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
            AvaloniaRenderThread.Wait(task);
        else
            task.GetAwaiter().GetResult();
    }
}
