using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using JoyPro.Gui.Models;
using JoyPro.Gui.ViewModels;
using JoyPro.Gui.Views;
using JoyPro.Setup;
using Xunit;

namespace JoyPro.Gui.Tests;

// The Setup wizard's plan and review pages for the three planner cases of the owner's list 2026-11-28 (stick + throttle
// + toe-brake pedals; stick + throttle with one brake lever; a small 12-button stick), DCS F-16C + A-10C II + Elite
// Dangerous, with the real engine in a sandbox, rendered offscreen at 1280 x 800 in Light and Dark. Opt-in:
//   set JOYPRO_PLANNER_RENDER_OUT=<folder> & dotnet test gui/JoyPro.Gui.Tests --filter PlannerCasesRenderTests
// Besides the pictures it checks what a newcomer reads: readable names (no catalog ids), no relation twice, the pedals
// used, one wheel brake for one brake lever, a sane not-placed list.
public sealed class PlannerCasesRenderTests
{
    [Fact]
    public void RenderPlannerCases()
    {
        string? outDir = Environment.GetEnvironmentVariable("JOYPRO_PLANNER_RENDER_OUT");
        if (string.IsNullOrWhiteSpace(outDir))
            return;
        string engine = FindRepoFile(Path.Combine("engine", "bin", "x64", TestEngine.Configuration, "engine.exe"))
                        ?? throw new InvalidOperationException("Build the engine first.");
        Directory.CreateDirectory(outDir);
        string sandbox = Path.Combine(outDir, "sandbox");
        Directory.CreateDirectory(sandbox);
        foreach ((string name, string fixture) in new[] { ("a-pedals", "vkb-virpil.tsv"), ("b-brake-lever", "vkb-virpil-nopedals.tsv"), ("c-small-stick", "tflight-hotas4.tsv") })
        {
            string devices = FindRepoFile(Path.Combine("engine", "tests", "fixtures", "setupwizard", fixture)) ?? throw new InvalidOperationException("Fixture missing: " + fixture);
            Runner real = new(engine, devices, sandbox);
            AvaloniaRenderThread.Run(() =>
            {
                SetupWizardViewModel vm = new(real.RunAsync, [new SetupGameChoice("DCS", "DCS World", true), new SetupGameChoice("EliteDangerous", "Elite Dangerous", true)],
                                              workFolder: Path.Combine(outDir, name, "work"));
                Wait(vm.NextCommand.ExecuteAsync(null));
                Wait(vm.NextCommand.ExecuteAsync(null));
                vm.AddPriority("F-16C_50");
                vm.AddPriority("A-10C II", equalToLast: true);
                vm.AddPriority("EliteDangerous", equalToLast: true);
                vm.Modifiers = 0;
                vm.Realism = 50;
                Wait(vm.NextCommand.ExecuteAsync(null));
                Assert.True(vm.HasPlan, vm.Status);
                SetupPlan plan = SetupPlanJson.Read(File.ReadAllText(vm.PlanFile));
                Check(name, plan);
                RenderBoth(vm, Path.Combine(outDir, name + "-plan"));
                Wait(vm.NextCommand.ExecuteAsync(null));
                Assert.True(vm.IsReviewStep);
                vm.SelectedReviewDevice = vm.ReviewDevices.First();
                SetupRoleOption? f16 = vm.ReviewAircraft.FirstOrDefault(a => a.Id == "F-16C_50");
                if (f16 != null)
                    vm.SelectedReviewAircraft = f16;
                Wait(vm.RefreshSheetAsync());
                RenderBoth(vm, Path.Combine(outDir, name + "-review"));
                File.Copy(vm.PlanFile, Path.Combine(outDir, name + "-plan.json"), true);
            });
        }
    }

    // What a newcomer must never read in these plans.
    private static void Check(string name, SetupPlan plan)
    {
        List<string> names = plan.Relations.Where(r => !r.Kept && !r.Existing).Select(r => r.Name).ToList();
        Assert.DoesNotContain(names, n => n.Contains('_') && !n.Contains(' ') || n.Contains("CenterDepress") || n.StartsWith("GearIn", StringComparison.Ordinal) || n.Contains("Inv"));
        Assert.Equal(plan.NotPlaced.Count, plan.NotPlaced.Select(n => SetupPlanner.BareName(n.Relation)).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.DoesNotContain(plan.NotPlaced, n => n.Reason.StartsWith("the aircraft already have it", StringComparison.Ordinal));
        if (name == "a-pedals")
            Assert.Contains(plan.Placed, r => r.Function == "rudder" && plan.Devices.Any(d => d.Device == r.Device && d.Role == SetupRoles.Pedals));
        if (name == "b-brake-lever")
            Assert.Single(plan.Relations.Where(r => r.IsAxis && r.Function.StartsWith("wheelbrake", StringComparison.Ordinal)));
    }

    private static void RenderBoth(SetupWizardViewModel vm, string file)
    {
        foreach ((string theme, ThemeVariant variant) in new[] { ("dark", ThemeVariant.Dark), ("light", ThemeVariant.Light) })
        {
            Application.Current!.RequestedThemeVariant = variant;
            Render(vm, file + "-" + theme + ".png");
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

    // (fix 2.7.6: the walk's render, which paints the window's page background under the content first - rendered on a
    // clear bitmap, dark text of the light theme came out as smeared bold blobs; the app itself always has the background)
    // 1280 x 800 and the large screen (2267 x 1250, "-2267" in the name).
    private static void Render(SetupWizardViewModel vm, string file)
    {
        bool dark = Application.Current!.ActualThemeVariant == ThemeVariant.Dark;
        SetupWizardWalkRenderTests.Render(vm, file, new Size(1280, 800), dark);
        Assert.True(new FileInfo(file).Length > 1000);
        string large = Path.Combine(Path.GetDirectoryName(file)!, Path.GetFileNameWithoutExtension(file) + "-2267.png");
        SetupWizardWalkRenderTests.Render(vm, large, new Size(2267, 1250), dark);
        Assert.True(new FileInfo(large).Length > 1000);
    }

    private static string? FindRepoFile(string relative)
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, relative);
            if (File.Exists(candidate))
                return candidate;
        }
        return null;
    }

    // The engine as the GUI runs it, on the fixture's fake devices, inside a sandbox with its own data folder.
    private sealed class Runner(string exe, string devices, string sandbox)
    {
        public async Task<EngineCommandResult?> RunAsync(IReadOnlyList<string> args, bool includeProfile, bool mutatesProfile, string label, bool quiet)
        {
            ProcessStartInfo info = new(exe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            info.ArgumentList.Add("--status");
            info.ArgumentList.Add("false");
            foreach (string arg in args)
                info.ArgumentList.Add(arg);
            info.Environment["JOYPRO_FAKE_DEVICES"] = devices;
            info.Environment["JOYPRO_NO_INTERNET_PICTURES"] = "1";
            info.Environment["JOYPRO_TEST_SANDBOX"] = sandbox;
            info.Environment["JOYPRO_DATA_DIR"] = Path.Combine(sandbox, "data");
            info.Environment["JOYPRO_TEST_IGNORE_RUNNING_GAMES"] = "1";
            info.Environment["JOYPRO_TEST_ASSUME_INSTALLED"] = "1";
            using Process process = Process.Start(info)!;
            Task<string> output = process.StandardOutput.ReadToEndAsync();
            Task<string> error = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            return new EngineCommandResult { ExitCode = process.ExitCode, StandardOutput = await output, StandardError = await error, Arguments = args.ToArray() };
        }
    }
}
