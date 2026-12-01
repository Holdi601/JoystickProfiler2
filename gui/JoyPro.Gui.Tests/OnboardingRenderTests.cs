using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.VisualTree;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using JoyPro.Gui.ViewModels;
using JoyPro.Gui.Views;
using JoyPro.Setup;
using Xunit;

namespace JoyPro.Gui.Tests;

// The new user's screens (docs/ui/first-start.md), laid out offscreen in Light and Dark at 1280x800 and 2267x1250: the
// Start page without a profile (its three big choices on top, visible without scrolling), the welcome with its three
// answers and the command lists' progress, the new-profile prompt, the setup's first step (where to save, the binds
// question), the quick path's first card and the setup's last screen. Pictures only with JOYPRO_ONBOARDING_RENDER_OUT.
[SupportedOSPlatform("windows")]
public sealed class OnboardingRenderTests
{
    private static readonly (int Width, int Height)[] Sizes = [(1280, 800), (2267, 1250)];

    [Fact]
    public void StartPage_WithoutProfile_ShowsThreeBigChoicesOnTop()
    {
        string? outDir = Environment.GetEnvironmentVariable("JOYPRO_ONBOARDING_RENDER_OUT");
        AvaloniaRenderThread.Run(() =>
        {
            try
            {
                foreach (ThemeVariant variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
                {
                    foreach ((int width, int height) in Sizes)
                    {
                        MainWindowViewModel vm = new(new UiDesignRenderTests.DesignFakeEngine { Empty = true }, new AxisTuningFakeCapture(), loadPersistedUiSettings: false)
                        {
                            EnginePath = typeof(MainWindowViewModel).Assembly.Location
                        };
                        AvaloniaRenderThread.Wait(vm.RefreshGameCardsCommand.ExecuteAsync(null));
                        vm.CurrentStage = UiStage.Start;
                        vm.ApplyAutoSetupStatus([new AutoSetupGameItem("DCS", "DCS World", "game", 120, 0)]);
                        vm.IsUpdatingCommandLists = true;
                        vm.CommandListUpdateText = "Reading the controls of DCS World (1 of 2)...";
                        vm.CommandListUpdatePercent = 35;
                        string tag = width + "-" + (variant == ThemeVariant.Light ? "light" : "dark");
                        using (HiddenWindow main = NavPagesTests.Show(vm, variant, width, height))
                        {
                            main.Settle();
                            Control choice = Named(main, "NoProfileChoice");
                            Assert.True(choice.IsEffectivelyVisible);
                            foreach (string name in new[] { "NoProfileOpenButton", "NoProfileNewButton", "NoProfileLayOutButton" })
                            {
                                Control card = Named(main, name);
                                Assert.True(card.IsEffectivelyVisible, name);
                                Point? top = card.TranslatePoint(new Point(0, card.Bounds.Height), main.Page);
                                Assert.True(top is { } p && p.Y < height, name + " is below the fold");
                                Assert.True(card.Bounds.Height >= 140, name + " is not big");
                            }
                            // One way in: no setup card or small setup button next to the big choices.
                            Assert.False(Named(main, "AutoSetupCard").IsEffectivelyVisible);
                            Assert.True(Named(main, "CommandListUpdateArea").IsEffectivelyVisible);
                            if (outDir != null)
                            {
                                Directory.CreateDirectory(outDir);
                                NavPagesTests.Save(main, Path.Combine(outDir, "start-noprofile-" + tag + ".png"));
                            }
                        }
                        vm.DevicesForWelcome = () => (true, false);
                        vm.InstalledGamesForWelcome = () => ["DCS", "EliteDangerous"];
                        vm.GamesWithoutBindsForWelcome = () => ["EliteDangerous"];
                        vm.OpenWelcome();
                        using (HiddenWindow main = NavPagesTests.Show(vm, variant, width, height))
                        {
                            main.Settle();
                            Assert.Equal(3, vm.WelcomeOptions.Count);
                            Assert.True(Named(main, "WelcomeCommandListUpdate").IsEffectivelyVisible);
                            if (outDir != null)
                                NavPagesTests.Save(main, Path.Combine(outDir, "welcome-" + tag + ".png"));
                        }
                        vm.SkipWelcomeCommand.Execute(null);
                        vm.OpenProfilePrompt();
                        using (HiddenWindow main = NavPagesTests.Show(vm, variant, width, height))
                        {
                            main.Settle();
                            Assert.True(Named(main, "ProfilePromptCard").IsEffectivelyVisible);
                            if (outDir != null)
                                NavPagesTests.Save(main, Path.Combine(outDir, "profile-prompt-" + tag + ".png"));
                        }
                        vm.StopGameConfigWatcher();
                    }
                }
            }
            finally
            {
                Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
            }
        });
    }

    [Fact]
    public void SetupWizard_StartAndEnd_Render()
    {
        string? outDir = Environment.GetEnvironmentVariable("JOYPRO_ONBOARDING_RENDER_OUT");
        string work = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "onboarding-render-" + Guid.NewGuid().ToString("N")[..8]);
        AvaloniaRenderThread.Run(() =>
        {
            try
            {
                foreach (ThemeVariant variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
                {
                    foreach ((int width, int height) in Sizes)
                    {
                        string tag = width + "-" + (variant == ThemeVariant.Light ? "light" : "dark");
                        // 1 games: where to save, DCS with binds of its own.
                        SetupWizardViewModel full = Wizard(work);
                        Shot(full, variant, width, height, outDir, "wizard-start-" + tag + ".png", "GamesStepProfileTarget");
                        // The quick path's first card.
                        SetupWizardViewModel quick = Wizard(work);
                        quick.QuickMode = true;
                        quick.QuickAsksStart = true;
                        quick.QuickSummary = "Two questions first. Then JoyPro does the rest by itself.";
                        Shot(quick, variant, width, height, outDir, "wizard-quickstart-" + tag + ".png", "QuickStartPanel");
                        // The last screen.
                        SetupWizardViewModel end = Wizard(work);
                        end.Games.Single(g => g.GameId == "DCS").Imported = true;
                        end.ProfilePathSource = () => @"C:\Users\Pilot\Documents\JoyPro2\profiles\My profile.pr0file";
                        end.LoadPlan(new SetupPlan());
                        end.CurrentStep = 4;
                        end.Applied = true;
                        end.WriteGames.Single(g => g.GameId == "EliteDangerous").Result = "Written to Elite Dangerous. JoyPro kept a backup of the old files: the game's card on the Start page > Undo export puts them back.";
                        end.PicturesResult = @"Saved: 9 pictures in C:\Users\Pilot\Documents\JoyPro2\profiles\My profile - pictures.";
                        Assert.True(end.ShowsFinishPanel);
                        Shot(end, variant, width, height, outDir, "wizard-end-" + tag + ".png", "FinishPanel");
                    }
                }
            }
            finally
            {
                Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
            }
        });
    }

    private static SetupWizardViewModel Wizard(string work)
    {
        SetupWizardViewModel vm = new((_, _, _, _, _) => Task.FromResult<EngineCommandResult?>(new EngineCommandResult { ExitCode = 1, StandardOutput = string.Empty, StandardError = string.Empty }),
            [new SetupGameChoice("DCS", "DCS World", true), new SetupGameChoice("EliteDangerous", "Elite Dangerous", true), new SetupGameChoice("IL2Game", "IL-2 Sturmovik: Great Battles", false)],
            workFolder: work);
        vm.UseNoProfile(@"C:\Users\Pilot\Documents\JoyPro2\profiles\My profile.pr0file");
        // Binds of the user's own in several games: DCS per aircraft (the per-aircraft answers), Elite and IL-2 as a whole.
        SetupGameChoice dcs = vm.Games.Single(g => g.GameId == "DCS");
        dcs.OwnBinds = 42;
        dcs.SetAircraftBinds([("F-16C_50", "F-16C Block 50/52", 21), ("A-10C_2", "A-10C II", 12), ("Mi-24P", "Mi-24P", 8), ("FA-18C_hornet", "F/A-18C", 1)]);
        dcs.AircraftBinds[1].Choice = dcs.AircraftBinds[1].ChoiceList.Single(c => c.Id == SetupGameChoice.Own);
        dcs.AircraftBinds[2].Choice = dcs.AircraftBinds[2].ChoiceList.Single(c => c.Id == SetupGameChoice.Ignore);
        vm.Games.Single(g => g.GameId == "EliteDangerous").OwnBinds = 17;
        SetupGameChoice il2 = vm.Games.Single(g => g.GameId == "IL2Game");
        il2.IsChosen = true;
        il2.OwnBinds = 1;
        return vm;
    }

    private static void Shot(SetupWizardViewModel vm, ThemeVariant variant, int width, int height, string? outDir, string file, string mustShow)
    {
        Application.Current!.RequestedThemeVariant = variant;
        AvaloniaRenderThread.Pump();
        using HiddenWindow window = HiddenWindow.Create(new SetupWizardWindow { DataContext = vm, RequestedThemeVariant = variant }, new Size(width, height));
        window.Settle();
        // The per-aircraft answers open (closed at first; the render shows them).
        foreach (Expander expander in window.Page.GetVisualDescendants().OfType<Expander>().Where(e => e.Name == "AircraftBindsExpander" && e.IsEffectivelyVisible))
            expander.IsExpanded = true;
        window.Settle();
        Control shown = window.Page.GetVisualDescendants().OfType<Control>().First(c => c.Name == mustShow);
        Assert.True(shown.IsEffectivelyVisible, mustShow);
        if (outDir == null)
            return;
        Directory.CreateDirectory(outDir);
        using RenderTargetBitmap bitmap = window.Render();
        bitmap.Save(Path.Combine(outDir, file));
    }

    private static Control Named(HiddenWindow window, string name) =>
        window.Page.GetVisualDescendants().OfType<Control>().First(c => c.Name == name);
}
