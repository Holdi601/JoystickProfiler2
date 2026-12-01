using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using JoyPro.Gui.Models;
using JoyPro.Gui.ViewModels;
using JoyPro.Gui.Views;
using Xunit;

namespace JoyPro.Gui.Tests;

// The lay-it-out wizard walked as a new user (docs/setup-wizard.md): a fresh data folder, the write sandbox, the fake
// device set of engine\tests\fixtures\setupwizard\devices.tsv, DCS with several modules (F-16C, Mi-24P, A-10C II) and
// Elite Dangerous picked. Every step rendered offscreen at 1280x800 and 2267x1250, light and dark. Opt-in:
//   set JOYPRO_WIZARD_WALK_OUT=<folder> & dotnet test gui/JoyPro.Gui.Tests --filter SetupWizardWalkRenderTests
// JOYPRO_WIZARD_WALK_ENGINE=<engine.exe> runs another engine (a release-like copy without game databases).
[SupportedOSPlatform("windows")]
public sealed class SetupWizardWalkRenderTests
{
    [Fact]
    public void WalkTheWizardAsANewUser()
    {
        string? outDir = Environment.GetEnvironmentVariable("JOYPRO_WIZARD_WALK_OUT");
        if (string.IsNullOrWhiteSpace(outDir))
            return;
        string engine = Environment.GetEnvironmentVariable("JOYPRO_WIZARD_WALK_ENGINE") is { Length: > 0 } other ? other
            : FindRepoFile(Path.Combine("engine", "bin", "x64", TestEngine.Configuration, "engine.exe")) ?? throw new InvalidOperationException("Build the engine first.");
        string devices = FindRepoFile(Path.Combine("engine", "tests", "fixtures", "setupwizard", "devices.tsv")) ?? throw new InvalidOperationException("Fixture missing.");
        Directory.CreateDirectory(outDir);
        string run = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "wizard-walk-" + Guid.NewGuid().ToString("N"));
        SandboxEngine real = new(engine, devices, Path.Combine(run, "sandbox"), Path.Combine(run, "data"));
        try
        {
            AvaloniaRenderThread.Run(() =>
            {
                SetupWizardViewModel vm = new(real.RunAsync, [new SetupGameChoice("DCS", "DCS World", true), new SetupGameChoice("EliteDangerous", "Elite Dangerous", true),
                    new SetupGameChoice("IL2Game", "IL-2 Sturmovik: Great Battles", false)], workFolder: Path.Combine(run, "work"));
                RenderAll(vm, outDir, "1-games");

                Wait(vm.NextCommand.ExecuteAsync(null));
                Assert.True(vm.IsDevicesStep, vm.Status);
                RenderAll(vm, outDir, "2-devices");

                Wait(vm.NextCommand.ExecuteAsync(null));
                Assert.True(vm.IsPrioritiesStep, vm.Status);
                vm.AddPriority("F-16C_50");
                vm.AddPriority("Mi-24P_pilot");
                vm.AddPriority("A-10C II", equalToLast: true);
                vm.AddPriority("EliteDangerous");
                RenderAll(vm, outDir, "3-priorities");
                // The rest of DCS as a whole (the F-16, the Mi-24P pilot and the A-10C II keep their rows), DCS and the
                // Mi-24P open.
                GameTreeNode dcs = vm.PriorityTree.Roots.Single(r => r.Game == "DCS");
                dcs.IsChecked = true;
                dcs.IsExpanded = true;
                vm.PriorityTree.AllNodes().Single(n => n.Key == "Mi-24P" && n.HasChildren).IsExpanded = true;
                Assert.StartsWith("F-16C_50>Mi-24P_pilot|A-10C II>EliteDangerous>", vm.PriorityArgument(), StringComparison.Ordinal);
                Assert.DoesNotContain("AI_Menu", vm.PriorityArgument(), StringComparison.Ordinal);
                RenderAll(vm, outDir, "3-priorities-tree");
                WalkHook?.Invoke(vm, outDir);

                Wait(vm.NextCommand.ExecuteAsync(null));
                Assert.True(vm.HasPlan, vm.Status);
                Assert.Contains(vm.CoverageTree.Roots, r => r.Game == "EliteDangerous");
                RenderAll(vm, outDir, "4-plan");
                // "Cover more": what 0 to 3 modifiers would cover (the engine's setup coverage, else a plan per number).
                Wait(vm.CompareCoverageCommand.ExecuteAsync(null));
                RenderAll(vm, outDir, "4-plan-cover-more");
                File.WriteAllLines(Path.Combine(outDir, "walk-coverage.txt"), vm.CoverageChoices.Select(c => c.Title + ": " + c.Text));
                File.Copy(vm.PlanFile, Path.Combine(outDir, "walk-plan.json"), true);

                Wait(vm.NextCommand.ExecuteAsync(null));
                Assert.True(vm.IsReviewStep);
                Wait(vm.RefreshSheetAsync());
                RenderAll(vm, outDir, "5-review");
                // The drawing larger to read its labels (+ / Ctrl + mouse wheel), then back to fit.
                vm.SheetZoom = 2.25;
                RenderAll(vm, outDir, "5-review-zoom");
                vm.SheetZoom = 1;
                // The original picture of the shown device: the stand-in "photo" is drawn per address and names the model the
                // address belongs to, so the render proves the review shows that device's own photo (never another one).
                if (vm.SelectedDevicePicture is { CanDownload: true } picture)
                {
                    List<string> asked = [];
                    vm.DownloadPicture = (url, progress) =>
                    {
                        asked.Add(url);
                        Directory.CreateDirectory(run);
                        string file = Path.Combine(run, "photo-" + Guid.NewGuid().ToString("N") + ".png");
                        PhotoStandIn(picture.Name + "\n" + picture.ModelId + "\n" + url, file);
                        progress?.Report(1);
                        return Task.FromResult(new JoyPro.Gui.Services.DeviceImageCache.DownloadResult(file, string.Empty));
                    };
                    Wait(picture.DownloadCommand!.ExecuteAsync(null));
                    Assert.True(picture.HasPicture, picture.Status);
                    Assert.All(asked, url => Assert.Contains(picture.Photos, p => p.Url == url));
                    RenderAll(vm, outDir, "5-review-picture");
                    picture.ShowsPicture = false;
                }
                vm.SelectedReviewAircraft = vm.ReviewAircraft.FirstOrDefault(a => a.Id.Length == 0) ?? vm.SelectedReviewAircraft;
                Wait(vm.RefreshSheetAsync());
                RenderAll(vm, outDir, "5-review-all");
                File.WriteAllLines(Path.Combine(outDir, "walk-notes.txt"), vm.PlanNotes.Concat(["--- status: " + vm.Status]));
                File.WriteAllLines(Path.Combine(outDir, "walk-general-notes.txt"), vm.GeneralNotes);
            });
        }
        finally
        {
            try
            {
                Directory.Delete(run, true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    // Extra steps of a later test on the same walk (set by the test that needs them).
    internal static Action<SetupWizardViewModel, string>? WalkHook;

    internal static void RenderAll(SetupWizardViewModel vm, string outDir, string name)
    {
        foreach ((string theme, ThemeVariant variant) in new[] { ("dark", ThemeVariant.Dark), ("light", ThemeVariant.Light) })
        {
            Application.Current!.RequestedThemeVariant = variant;
            foreach (Size size in new[] { new Size(1280, 800), new Size(2267, 1250) })
                Render(vm, Path.Combine(outDir, "walk-" + name + "-" + theme + "-" + (int)size.Width + ".png"), size, variant == ThemeVariant.Dark);
        }
        Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
    }

    internal static void Render(SetupWizardViewModel vm, string file, Size size, bool dark)
    {
        SetupWizardWindow window = new() { DataContext = vm, Width = size.Width, Height = size.Height };
        Control content = (Control)window.Content!;
        // The window's background in the theme of the render (text on a clear background reads blurred).
        if (content is Panel panel)
            panel.Background = window.TryFindResource("JP.PageBackgroundBrush", variantOf(dark), out object? brush) && brush is IBrush own
                ? own
                : new SolidColorBrush(Color.Parse(dark ? "#202020" : "#F3F3F3"));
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
        using RenderTargetBitmap page = new(new PixelSize((int)size.Width, (int)size.Height));
        page.Render(content);
        using RenderTargetBitmap bitmap = new(new PixelSize((int)size.Width, (int)size.Height));
        using (DrawingContext context = bitmap.CreateDrawingContext())
        {
            context.FillRectangle(new SolidColorBrush(Color.Parse(dark ? "#202020" : "#F7F7F7")), new Rect(size));
            context.DrawImage(page, new Rect(size), new Rect(size));
        }
        bitmap.Save(file);
        window.Close();
    }

    // A photo-like picture with the model's name and the photo address on it (the walk downloads nothing).
    private static void PhotoStandIn(string text, string file)
    {
        Size size = new(900, 700);
        Border card = new()
        {
            Width = size.Width, Height = size.Height, Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops = [new GradientStop(Color.Parse("#D9DDE3"), 0), new GradientStop(Color.Parse("#7D8794"), 1)]
            },
            Child = new TextBlock { Text = "PHOTO STAND-IN\n" + text, FontSize = 30, Foreground = Brushes.Black, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(40), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center }
        };
        card.Measure(size);
        card.Arrange(new Rect(size));
        using RenderTargetBitmap bitmap = new(new PixelSize((int)size.Width, (int)size.Height));
        bitmap.Render(card);
        bitmap.Save(file);
    }

    private static ThemeVariant variantOf(bool dark) => dark ? ThemeVariant.Dark : ThemeVariant.Light;

    private static void Wait(Task task)
    {
        if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
            AvaloniaRenderThread.Wait(task);
        else
            task.GetAwaiter().GetResult();
    }

    internal static string? FindRepoFile(string relative)
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, relative);
            if (File.Exists(candidate))
                return candidate;
        }
        return null;
    }

    // The engine as the GUI runs it, in the write sandbox with a fresh data folder and the fixture's fake devices.
    internal sealed class SandboxEngine(string exe, string devices, string sandbox, string data)
    {
        public async Task<EngineCommandResult?> RunAsync(IReadOnlyList<string> args, bool includeProfile, bool mutatesProfile, string label, bool quiet)
        {
            Directory.CreateDirectory(sandbox);
            Directory.CreateDirectory(data);
            ProcessStartInfo info = new(exe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            info.ArgumentList.Add("--status");
            info.ArgumentList.Add("false");
            foreach (string arg in args)
                info.ArgumentList.Add(arg);
            info.Environment["JOYPRO_FAKE_DEVICES"] = devices;
            info.Environment["JOYPRO_NO_INTERNET_PICTURES"] = "1";
            info.Environment["JOYPRO_TEST_SANDBOX"] = sandbox;
            info.Environment["JOYPRO_DATA_DIR"] = data;
            info.Environment["JOYPRO_TEST_IGNORE_RUNNING_GAMES"] = "1";
            info.Environment["JOYPRO_INSTALL_DETECTION"] = "off";
            using Process process = Process.Start(info)!;
            Task<string> output = process.StandardOutput.ReadToEndAsync();
            Task<string> error = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            return new EngineCommandResult { ExitCode = process.ExitCode, StandardOutput = await output, StandardError = await error, Arguments = args.ToArray() };
        }
    }
}
