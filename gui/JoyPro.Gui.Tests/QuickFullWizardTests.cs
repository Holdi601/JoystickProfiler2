using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Styling;
using JoyPro.Gui.Models;
using JoyPro.Gui.ViewModels;
using Xunit;

namespace JoyPro.Gui.Tests;

// (2.7.6) "Get me going" is the full wizard, filled in with its usual defaults: its first card (profile, own binds), then
// the devices page, the choices with the aircraft and their priorities, the plan page, the review and the last screen.
// Next, Next, ... = the plan of before; a choice changed there goes to the engine like in the full wizard and is kept.
// Every step is rendered (1280x800, light and dark) when JOYPRO_QUICKPRIO_OUT=<folder> is set.
[SupportedOSPlatform("windows")]
public sealed class QuickFullWizardTests
{
    [Fact]
    public void QuickPath_IsTheFullWizard_DefaultsGiveThePlanOfBefore()
    {
        using OnboardingFlowTests.NewUserWorld world = OnboardingFlowTests.NewUserWorld.Create(dcsFixture: "dcs-own-binds");
        Assert.False(world.Missing, "Build the engine first.");
        AvaloniaRenderThread.Run(() =>
        {
            SetupWizardViewModel wizard = StartQuick(world, world.NewVm());
            Shoot(wizard, "1-devices");
            Wait(wizard.NextCommand.ExecuteAsync(null));
            Assert.True(wizard.ShowsPrioritiesStep, wizard.Status);
            Assert.True(wizard.AsksHeadTracking);
            // Filled in like the old quick question: the aircraft with own binds / on this PC, one row each, and Elite
            // Dangerous (no aircraft list) as a whole, its own row.
            Assert.True(wizard.Tiers.Count >= 2, string.Join(" > ", wizard.Tiers.Select(t => string.Join("|", t.Aircraft.Select(a => a.Key)))));
            Assert.Contains(wizard.Tiers, t => t.Aircraft[0].Key.Contains("EliteDangerous", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(wizard.Tiers, t => t.Aircraft[0].Game == "DCS");
            Assert.Equal((0, true, 50.0, PhaseLayerChoice.Automatic, string.Empty, SetupWizardViewModel.ActionStyleAuto),
                (wizard.Modifiers, wizard.PreferFewer, wizard.Realism, wizard.PhaseLayers, wizard.HeadTrackingAnswer, wizard.ActionStyleSetting));
            Shoot(wizard, "2-choices");
            Wait(wizard.NextCommand.ExecuteAsync(null));
            Assert.True(wizard.ShowsPlanStep, wizard.Status);
            List<string> args = wizard.LastPlanArguments.ToList();
            Assert.Equal(["--modifiers", "0", "--prefer-fewer", "--realism", "0.5", "--phase-layers", PhaseLayerChoice.ToArgument(PhaseLayerChoice.Automatic)], args.Skip(4).Take(7));
            Assert.DoesNotContain("--head-tracking", args);
            Assert.DoesNotContain("--action-style", args);
            Assert.Contains("--priorities", args);
            Shoot(wizard, "3-plan");
            Wait(wizard.NextCommand.ExecuteAsync(null));
            Assert.True(wizard.IsReviewStep && wizard.ShowsReviewPanel, wizard.Status);
            Assert.StartsWith("Write to my game", wizard.ExportText);
            Shoot(wizard, "4-review");
            Wait(wizard.ApplyCommand.ExecuteAsync(null));
            Assert.True(wizard.ShowsFinish, wizard.Status);
            Shoot(wizard, "5-finish");
        });
    }

    [Fact]
    public void QuickPath_ChoicesChanged_PassedLikeTheFullWizard()
    {
        using OnboardingFlowTests.NewUserWorld world = OnboardingFlowTests.NewUserWorld.Create(dcsFixture: "dcs-own-binds");
        Assert.False(world.Missing, "Build the engine first.");
        AvaloniaRenderThread.Run(() =>
        {
            MainWindowViewModel vm = world.NewVm();
            SetupWizardViewModel wizard = StartQuick(world, vm);
            Wait(wizard.NextCommand.ExecuteAsync(null));
            Assert.True(wizard.ShowsPrioritiesStep, wizard.Status);
            wizard.Realism = 100;
            wizard.Modifiers = 2;
            wizard.PreferFewer = false;
            wizard.PhaseLayers = PhaseLayerChoice.Off;
            wizard.HeadTrackingYes = true;
            wizard.ActionStyle = wizard.ActionStyleChoices.Single(c => c.Id == SetupWizardViewModel.ActionStyleSeparate);
            Wait(wizard.NextCommand.ExecuteAsync(null));
            Assert.True(wizard.ShowsPlanStep, wizard.Status);
            List<string> args = wizard.LastPlanArguments.ToList();
            Assert.Equal(["--modifiers", "2", "--use-all-modifiers", "--realism", "1", "--phase-layers", PhaseLayerChoice.ToArgument(PhaseLayerChoice.Off), "--head-tracking", HeadTrackingChoice.Yes],
                args.Skip(4).Take(9));
            Assert.Equal("separate", args[args.IndexOf("--action-style") + 1]);
            // Kept like the full wizard's answers (the main window's saved head-tracking answer follows).
            Assert.Equal(HeadTrackingChoice.Yes, vm.HeadTrackingAnswer);
        });
    }

    private static SetupWizardViewModel StartQuick(OnboardingFlowTests.NewUserWorld world, MainWindowViewModel vm)
    {
        Wait(vm.RefreshGameCardsCommand.ExecuteAsync(null));
        Wait(vm.StartQuickSetupAsync());
        SetupWizardViewModel wizard = vm.SetupWizard!;
        wizard.ProfileTarget = "Quick full";
        Shoot(wizard, "0-start");
        Wait(wizard.QuickStartNextCommand.ExecuteAsync(null));
        Assert.True(wizard.ShowsDevicesStep, wizard.Status + " / " + wizard.QuickSummary);
        Assert.False(wizard.QuickMode);
        Assert.True(wizard.StartedQuick);
        return wizard;
    }

    private static void Shoot(SetupWizardViewModel wizard, string name)
    {
        string outDir = Environment.GetEnvironmentVariable("JOYPRO_QUICKPRIO_OUT") ?? string.Empty;
        if (outDir.Length == 0)
            return;
        Directory.CreateDirectory(outDir);
        foreach ((string theme, ThemeVariant variant) in new[] { ("light", ThemeVariant.Light), ("dark", ThemeVariant.Dark) })
        {
            Application.Current!.RequestedThemeVariant = variant;
            SetupWizardWalkRenderTests.Render(wizard, Path.Combine(outDir, "quick-" + name + "-" + theme + "-1280.png"), new Size(1280, 800), variant == ThemeVariant.Dark);
        }
        Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
    }

    private static void Wait(Task task)
    {
        if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
            AvaloniaRenderThread.Wait(task);
        else
            task.GetAwaiter().GetResult();
    }
}
