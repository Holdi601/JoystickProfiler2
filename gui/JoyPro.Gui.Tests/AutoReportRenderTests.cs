using System;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.VisualTree;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using JoyPro.Gui.ViewModels;
using Xunit;

namespace JoyPro.Gui.Tests;

// Automatic problem reports laid out offscreen in Light and Dark (docs/logging.md "Automatic problem reports"): the
// welcome's question, the Start page's question for users who answered the welcome before, Settings > Privacy's switch
// and Settings > Report a problem with two waiting reports. The layout checks always run; pictures only with
// JOYPRO_AUTOREPORT_RENDER_OUT=<folder>.
[Collection("ProcessEnvironment")]
[SupportedOSPlatform("windows")]
public sealed class AutoReportRenderTests
{
    [Fact]
    public void ConsentQuestionAndSettings_Render()
    {
        string? outDir = Environment.GetEnvironmentVariable("JOYPRO_AUTOREPORT_RENDER_OUT");
        string work = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "autoreport-render-" + Guid.NewGuid().ToString("N"));
        string? previousData = Environment.GetEnvironmentVariable("JOYPRO_DATA_DIR");
        Environment.SetEnvironmentVariable("JOYPRO_DATA_DIR", Path.Combine(work, "data"));
        AutoReportSender.RelayUrlOverride = "https://relay.example.com/report";
        AutoReports.ForgetSession();
        try
        {
            WrongDetection.Queue(new WrongDetectionReport { AppVersion = "2.7.7", VidPid = "4098:BEF1", HidName = "Rudder Pedals", PickedId = "winwing-orion-metal-rudder-pedals", PickedName = "WINWING Orion Metal Rudder Pedals", Where = "layout" });
            AutoReports.QueueCrash(new InvalidOperationException("example"), "UI thread");
            if (outDir != null)
                Directory.CreateDirectory(outDir);
            AvaloniaRenderThread.Run(() =>
            {
                try
                {
                    foreach (ThemeVariant variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
                    {
                        string theme = variant == ThemeVariant.Light ? "light" : "dark";
                        MainWindowViewModel vm = new(new UiDesignRenderTests.DesignFakeEngine { Empty = true }, new AxisTuningFakeCapture(), loadPersistedUiSettings: false)
                        {
                            EnginePath = typeof(MainWindowViewModel).Assembly.Location
                        };
                        AvaloniaRenderThread.Wait(vm.RefreshGameCardsCommand.ExecuteAsync(null));
                        vm.DevicesForWelcome = () => (true, false);
                        vm.InstalledGamesForWelcome = () => ["DCS"];
                        vm.GamesWithoutBindsForWelcome = () => [];

                        // the welcome of a new user, with the question
                        vm.OpenWelcome();
                        Assert.True(vm.WelcomeAsksReports);
                        foreach ((int width, int height) in new[] { (1280, 800), (1280, 1000) })
                        {
                            using HiddenWindow main = NavPagesTests.Show(vm, variant, width, height);
                            main.Settle();
                            Control question = Named(main, "WelcomeReportQuestion");
                            Assert.True(question.IsEffectivelyVisible);
                            AssertButtonsReadable(main, "WelcomeReportsYesButton", "WelcomeReportsNoButton");
                            if (outDir != null)
                                NavPagesTests.Save(main, Path.Combine(outDir, "welcome-reports-" + width + "x" + height + "-" + theme + ".png"));
                        }
                        vm.SkipWelcomeCommand.Execute(null);

                        // the Start page's question (a user who answered the welcome before 2.7.7)
                        vm.CurrentStage = UiStage.Start;
                        vm.NeedsReportConsent = true;
                        using (HiddenWindow main = NavPagesTests.Show(vm, variant, 1280, 800))
                        {
                            main.Settle();
                            Assert.True(Named(main, "ReportConsentCallout").IsEffectivelyVisible);
                            AssertButtonsReadable(main, "ReportConsentYesButton", "ReportConsentNoButton");
                            if (outDir != null)
                                NavPagesTests.Save(main, Path.Combine(outDir, "start-reports-question-" + theme + ".png"));
                        }
                        vm.NeedsReportConsent = false;

                        // Settings > Privacy and Settings > Report a problem (only that section open each time)
                        vm.RefreshPendingReports();
                        Assert.Equal(2, vm.PendingReports.Count);
                        foreach (string section in new[] { "privacy", "report" })
                        {
                            foreach (SettingsSectionItem item in vm.SettingsSections)
                                item.IsExpanded = item.Id == section;
                            vm.CurrentStage = UiStage.Settings;
                            using HiddenWindow main = NavPagesTests.Show(vm, variant, 1280, 2400);
                            main.Settle();
                            Control box = Named(main, section == "privacy" ? "PrivacyAutoReportsBox" : "AutoReportsPanel");
                            Assert.True(box.IsEffectivelyVisible, section);
                            if (section == "report")
                                AssertButtonsReadable(main, "SendReportsNowButton");
                            if (outDir != null)
                                NavPagesTests.Save(main, Path.Combine(outDir, "settings-" + section + "-reports-" + theme + ".png"));
                        }
                        vm.StopGameConfigWatcher();
                    }
                }
                finally
                {
                    Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
                }
            });
        }
        finally
        {
            AutoReportSender.RelayUrlOverride = null;
            AutoReports.ForgetSession();
            Environment.SetEnvironmentVariable("JOYPRO_DATA_DIR", previousData);
            try
            {
                Directory.Delete(work, true);
            }
            catch (IOException)
            {
            }
        }
    }

    // A button shows its whole text (not cut) and is at least as tall as a line of text.
    private static void AssertButtonsReadable(HiddenWindow main, params string[] names)
    {
        foreach (string name in names)
        {
            Control control = Named(main, name);
            Assert.True(control.IsEffectivelyVisible, name);
            Assert.True(control.Bounds.Height >= 20, name + " is too flat: " + control.Bounds.Height);
            if (control is ContentControl { Presenter: { } presenter } && presenter.Child is { } child)
                Assert.True(child.DesiredSize.Width <= presenter.Bounds.Width + 1, name + " cuts its text");
        }
    }

    private static Control Named(HiddenWindow window, string name) =>
        window.Page.GetVisualDescendants().OfType<Control>().First(c => c.Name == name);
}
