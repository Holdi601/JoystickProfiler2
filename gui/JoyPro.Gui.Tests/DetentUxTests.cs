using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;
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
using Xunit;

namespace JoyPro.Gui.Tests;

// 2.7.5 tester report on the axis response and detent mode ("it's really difficult to tell if something is set from
// default or not, there is no clear 'mash it now' button to apply the detent, it's more a kind of a trip"; earlier
// "where's the save button?"), with the real engine on the tester's case rebuilt from nothing: a two-lever throttle, one
// relation per lever with the F-5E, detent mode on, both levers calibrated. Every row says what it gets and where from;
// the relation has one summary line; Save and the clear button never sit greyed without a reason and a way out; detent
// mode is a short flow with one result line ("Active: ..."), "Hand them to detent mode" and "Same for <other lever>".
[Collection("ProcessEnvironment")]
[SupportedOSPlatform("windows")]
public sealed class DetentUxTests
{
    internal const string Left = "THROTTLE - THRUST LEFT AXIS - F-5E";
    internal const string Right = "THROTTLE - THRUST RIGHT AXIS - F-5E";
    internal const string Device = "VPC Throttle {00000000-0000-0000-0000-0000000000e2}";
    private const string F5 = "plane:DCS:F-5E-3";

    private static AxisTuningScopeItem Row(MainWindowViewModel vm, string scope) => vm.AxisTuningScopes.Single(s => s.Scope == scope);

    // Both levers bound, the tester's default curve (inverted slider, dead zone 4, a user curve); detent mode on with the
    // F-5E's afterburner at 80 % on the levers asked for, each of them calibrated.
    internal static async Task<AxisTuningAppliesToTests.Setup?> CreateAsync(params string[] detentOn)
    {
        string? engine = SameMeaningRealEngineTests.Engine();
        if (engine == null)
            return null;
        string folder = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "detentux-" + Guid.NewGuid().ToString("N"));
        string data = Path.Combine(folder, "data");
        Directory.CreateDirectory(data);
        AxisTuningAppliesToTests.Setup setup = new()
        {
            Engine = engine,
            Folder = folder,
            Profile = Path.Combine(folder, "f5.pr0file"),
            Client = new DataDirEngineClient(data),
            PreviousData = Environment.GetEnvironmentVariable("JOYPRO_DATA_DIR")
        };
        Environment.SetEnvironmentVariable("JOYPRO_DATA_DIR", data);
        foreach ((string relation, string axis) in new[] { (Left, "JOY_RX"), (Right, "JOY_RY") })
        {
            await setup.RunAsync("relations", "add", relation, "--axis", "--node", "DCS:a2005cdnil:F-5E-3", "--device", Device, "--input", axis);
            await setup.RunAsync("binds", "tuning", "set", relation, "--scope", "base", "--inverted", "true", "--slider", "true", "--deadzone", "0.04",
                "--curvature", "0,0.08,0.2,0.32,0.44,0.56,0.68,0.8,0.88,0.94,1");
        }
        foreach (string relation in detentOn)
        {
            await setup.RunAsync("binds", "detent", "set", relation, "--on", "--no-ab", "linear", "--target", "DCS:F-5E-3=ab:0.8");
            await setup.RunAsync("binds", "detent", "calibrate", relation, "--idle", "0.04", "--detent", "0.71", "--full", "0.999", "--cutoff", "0", "--source", "wizard");
        }
        return setup;
    }

    private static async Task<MainWindowViewModel> OpenAsync(AxisTuningAppliesToTests.Setup setup, string relation, bool detent = true)
    {
        MainWindowViewModel vm = await setup.OpenAsync(relation);
        if (detent)
        {
            vm.IsDetentExpanded = true;
            await SettleDetentAsync(vm);
        }
        return vm;
    }

    internal static async Task SettleDetentAsync(MainWindowViewModel vm)
    {
        await Task.Delay(50);
        await SameMeaningRealEngineTests.WaitLongAsync(() => vm.DetentLoaded && !vm.IsBusy);
        await Task.Delay(300);
        await SameMeaningRealEngineTests.WaitLongAsync(() => vm.DetentLoaded && !vm.IsBusy && vm.AxisTuningLoaded);
    }

    [Fact]
    public async Task TheTestersState_SaysWhatAppliesAndWhy_AndOffersTheWayOut()
    {
        await using AxisTuningAppliesToTests.Setup? setup = await CreateAsync(Left, Right);
        if (setup == null)
            return;
        MainWindowViewModel vm = await OpenAsync(setup, Left);
        string f5 = Row(vm, F5).Label;

        // What he saw after "Use the default curve again" for DCS: DCS and the F-5E ticked.
        Assert.Equal(["game:DCS", F5], vm.AxisTuningTicked.Select(t => t.Scope).ToArray());
        Assert.Equal("detent", Row(vm, F5).StatusKind);
        Assert.Equal("detent mode", Row(vm, F5).ChipText);
        Assert.Equal("bends the relation curve", Row(vm, F5).UsesText);
        Assert.Equal("inherited", Row(vm, "game:DCS").StatusKind);
        Assert.False(Row(vm, "game:DCS").HasChip);
        Assert.Equal("inherits from Relation curve", Row(vm, "game:DCS").UsesText);
        Assert.Equal("base", Row(vm, "base").StatusKind);
        Assert.Equal("Now: " + f5 + ": detent mode (bends the relation curve)", vm.AxisTuningSummaryText);

        // No contradiction: no "Save stores it for DCS" next to a greyed Save; one line says why, one click goes on.
        Assert.False(vm.CanSaveAxisTuning);
        Assert.False(vm.CanClearAxisTuning);
        Assert.Equal(string.Empty, vm.AxisTuningSavePlanText);
        Assert.Equal("Shown: the curve detent mode makes for " + f5 + " from the relation curve.", vm.AxisTuningStatus);
        Assert.Equal("Save is off here: detent mode makes this curve from the relation curve for " + f5 + ".", vm.AxisTuningNoticeText);
        Assert.Equal("Edit the relation curve instead", vm.AxisTuningWayOutText);

        // Detent mode at a glance: active for the F-5E, the other lever too.
        Assert.StartsWith("Active on this axis: 1 (F-5E", vm.DetentResultText);
        Assert.True(vm.IsDetentResultOk);
        Assert.False(vm.HasDetentHandButton);
        Assert.False(vm.HasDetentPairButton);
        Assert.Equal(Right + ": detent mode is on there too.", vm.DetentPairNote);
        Assert.StartsWith("Active for F-5E", vm.DetentHeaderSummary);
        Assert.True(vm.DetentHeaderActive);

        // The way out: the default curve ticked, editable and saved (one Ctrl+Z).
        Assert.True(vm.IsAxisTuningWayOutEditDefault);
        vm.EditDefaultCurveInsteadCommand.Execute(null);
        await AxisTuningAppliesToTests.SettleAsync(vm);
        Assert.Equal(["base"], vm.AxisTuningTicked.Select(t => t.Scope).ToArray());
        Assert.True(vm.CanSaveAxisTuning);
        Assert.False(vm.HasAxisTuningNotice);
        Assert.Equal("Save stores it as the relation curve: for every game and aircraft without a curve of its own.", vm.AxisTuningSavePlanText);
        vm.AxisTuningEditors.Single(e => e.Key == "deadzone").Text = "6";
        await Task.Delay(2500);
        int before = setup.Versions;
        await vm.SaveAxisTuningCommand.ExecuteAsync(null);
        await AxisTuningAppliesToTests.SettleAsync(vm);
        Assert.Equal(before + 1, setup.Versions);
        Dictionary<string, string> scopes = await setup.ScopesAsync(Left);
        Assert.Contains("dz=0.06;", scopes["base"]);
        Assert.False(scopes.ContainsKey("game:DCS"));
        // Still bent by detent mode, now from the new default curve.
        Assert.Equal("detent", Row(vm, F5).StatusKind);
    }

    [Fact]
    public async Task AnOwnCurve_BlocksDetentMode_IsSaid_AndHandingItBack_IsOneStep()
    {
        await using AxisTuningAppliesToTests.Setup? setup = await CreateAsync(Left, Right);
        if (setup == null)
            return;
        // A DCS curve saved while detent mode was off (the tester's trip): it wins over detent mode.
        await setup.RunAsync("binds", "tuning", "set", Left, "--scope", "game:DCS", "--deadzone", "0.05", "--slider", "true", "--inverted", "true");
        MainWindowViewModel vm = await OpenAsync(setup, Left);
        string f5 = Row(vm, F5).Label;

        Assert.Equal("blocked", Row(vm, F5).StatusKind);
        Assert.Equal("blocks detent mode", Row(vm, F5).ChipText);
        Assert.Equal("uses DCS, whose own curve wins over detent mode", Row(vm, F5).UsesText);
        Assert.Equal("blocked", Row(vm, "game:DCS").StatusKind);
        Assert.Equal("own curve, wins over detent mode for the aircraft below", Row(vm, "game:DCS").UsesText);
        Assert.Equal("Now: " + f5 + ": uses DCS, whose own curve wins over detent mode", vm.AxisTuningSummaryText);

        // The own curve may be edited and saved; the notice says detent mode is off for it and offers the way back.
        Assert.True(vm.CanSaveAxisTuning);
        Assert.Equal(f5 + ": an own curve wins over detent mode, so detent mode is off for it.", vm.AxisTuningNoticeText);
        Assert.Equal("Hand " + f5 + " to detent mode", vm.AxisTuningWayOutText);
        Assert.Contains("DCS", vm.AxisTuningWayOutTip);

        // The detent section says the same: active for none, blocked one.
        Assert.Equal("Active on this axis: 0 · blocked: 1 (own curve)", vm.DetentResultText);
        Assert.True(vm.IsDetentResultWarn);
        Assert.StartsWith("Hand F-5E", vm.DetentHandText);
        Assert.Equal("On, no aircraft bent yet · blocked: 1 (own curve)", vm.DetentHeaderSummary);

        // One click, one version: DCS's curve goes, detent mode bends the relation curve for the F-5E.
        await Task.Delay(2500);
        int before = setup.Versions;
        await vm.HandDetentAircraftCommand.ExecuteAsync(null);
        await SettleDetentAsync(vm);
        Assert.Equal(before + 1, setup.Versions);
        Assert.False((await setup.ScopesAsync(Left)).ContainsKey("game:DCS"));
        Assert.Equal("detent", Row(vm, F5).StatusKind);
        Assert.StartsWith("Active on this axis: 1 (F-5E", vm.DetentResultText);
        Assert.False(vm.HasDetentHandButton);
        Assert.Contains("Ctrl+Z", vm.StatusText);

        // One Ctrl+Z brings DCS's curve back.
        await vm.UndoLastChangeCommand.ExecuteAsync(null);
        Assert.True((await setup.ScopesAsync(Left)).ContainsKey("game:DCS"));

        // The same from the curve's notice: the way out hands it back as well.
        await vm.ReloadAxisTuningCommand.ExecuteAsync(null);
        await AxisTuningAppliesToTests.SettleAsync(vm);
        Assert.Equal("blocked", Row(vm, F5).StatusKind);
        await Task.Delay(2500);
        before = setup.Versions;
        Assert.True(vm.IsAxisTuningWayOutHand);
        await vm.HandAxisTuningToDetentCommand.ExecuteAsync(null);
        await AxisTuningAppliesToTests.SettleAsync(vm);
        Assert.Equal(before + 1, setup.Versions);
        Assert.False((await setup.ScopesAsync(Left)).ContainsKey("game:DCS"));
        Assert.Equal("detent", Row(vm, F5).StatusKind);
    }

    [Fact]
    public async Task TwoLevers_SameForTheOtherLever_IsOneStep()
    {
        // Only the right lever is in detent mode and calibrated.
        await using AxisTuningAppliesToTests.Setup? setup = await CreateAsync(Right);
        if (setup == null)
            return;
        MainWindowViewModel vm = await OpenAsync(setup, Right);
        Assert.StartsWith("Active on this axis: 1 (F-5E", vm.DetentResultText);
        Assert.Equal("Same for " + Left, vm.DetentPairText);
        Assert.False(vm.HasDetentPairNote);

        await Task.Delay(2500);
        int before = setup.Versions;
        await vm.CopyDetentToPairCommand.ExecuteAsync(null);
        await SameMeaningRealEngineTests.WaitLongAsync(() => !vm.IsBusy);
        Assert.Equal(before + 1, setup.Versions);
        Assert.False(vm.HasDetentPairButton);
        Assert.Equal(Left + ": detent mode is on there too.", vm.DetentPairNote);
        Assert.Contains("Ctrl+Z", vm.StatusText);
        string show = await setup.RunAsync("binds", "detent", "show", Left);
        Assert.True(MainWindowViewModel.DetentWorksIn(show));

        // The left lever: detent mode works there (the right lever's calibration lent until it is calibrated).
        await AxisTuningAppliesToTests.Setup.SelectAsync(vm, Left);
        await SettleDetentAsync(vm);
        Assert.StartsWith("Active on this axis: 1 (F-5E", vm.DetentResultText);
        Assert.Contains("copied from another lever", vm.DetentCalibrationText);
        Assert.Equal(Right + ": detent mode is on there too.", vm.DetentPairNote);
        Assert.Equal("detent", Row(vm, F5).StatusKind);

        // One Ctrl+Z: the left lever without detent mode again.
        await vm.UndoLastChangeCommand.ExecuteAsync(null);
        Assert.False(MainWindowViewModel.DetentWorksIn(await setup.RunAsync("binds", "detent", "show", Left)));
    }

    [Fact]
    public void PairedAxisRelation_OnlyARealLeftRightPair()
    {
        Assert.Equal(Right, MainWindowViewModel.PairedAxisRelation(Left, [Left, Right, "PITCH"]));
        Assert.Equal(Left, MainWindowViewModel.PairedAxisRelation(Right, [Left, Right]));
        Assert.Null(MainWindowViewModel.PairedAxisRelation("THROTTLE", ["THROTTLE", "PITCH"]));
        Assert.Equal("Brake R", MainWindowViewModel.PairedAxisRelation("Brake L", ["Brake L", "Brake R"]));
        Assert.Equal("A, B, C and 2 more", MainWindowViewModel.AxisTuningNames(["A", "B", "C", "D", "E"]));
    }

    // The tester's state, a blocked aircraft and the "Same for" offer, dark and light, at the window's smallest width and
    // 1920, cut to both sections; no overlapping controls or cut-off texts there (gate I10's rules). Real engine; only when
    // JOYPRO_DETENTUX_RENDER_OUT names the folder.
    [Fact]
    public void Render()
    {
        string? outDir = Environment.GetEnvironmentVariable("JOYPRO_DETENTUX_RENDER_OUT");
        if (string.IsNullOrWhiteSpace(outDir) || SameMeaningRealEngineTests.Engine() == null)
            return;
        Directory.CreateDirectory(outDir);
        StringBuilder texts = new();
        List<string> problems = [];
        AvaloniaRenderThread.Run(() =>
        {
            void Case(string name, string[] detentOn, string relation, Action<AxisTuningAppliesToTests.Setup>? prepare = null)
            {
                AxisTuningAppliesToTests.Setup setup = AvaloniaRenderThread.Wait(CreateAsync(detentOn))!;
                try
                {
                    prepare?.Invoke(setup);
                    MainWindowViewModel vm = AvaloniaRenderThread.Wait(OpenAsync(setup, relation));
                    texts.AppendLine("--- " + name);
                    foreach (AxisTuningScopeItem row in vm.AxisTuningScopes.Where(r => r.IsShown))
                        texts.AppendLine((row.IsChecked ? "[x] " : "[ ] ") + row.Label + "  |  " + row.StatusKind + "  |  " + row.ChipText + "  |  " + row.UsesText);
                    texts.AppendLine("summary: " + vm.AxisTuningSummaryText);
                    texts.AppendLine("status: " + vm.AxisTuningStatus);
                    texts.AppendLine("plan: " + vm.AxisTuningSavePlanText);
                    texts.AppendLine("notice: " + vm.AxisTuningNoticeText + " [" + vm.AxisTuningWayOutText + "]");
                    texts.AppendLine("detent header: " + vm.DetentHeaderSummary);
                    texts.AppendLine("detent result: " + vm.DetentResultText + " [" + vm.DetentHandText + "] [" + vm.DetentPairText + "] " + vm.DetentPairNote);
                    foreach (int width in new[] { 1200, 1920 })
                    {
                        foreach ((string theme, ThemeVariant variant) in new[] { ("dark", ThemeVariant.Dark), ("light", ThemeVariant.Light) })
                        {
                            Application.Current!.RequestedThemeVariant = variant;
                            problems.AddRange(RenderSections(vm, width, Path.Combine(outDir, name + "-" + width + "-" + theme + ".png")).Select(p => name + " " + width + " " + theme + ": " + p));
                        }
                    }
                }
                finally
                {
                    AvaloniaRenderThread.Wait(setup.DisposeAsync().AsTask());
                }
            }

            try
            {
                Case("1-tester-state", [Left, Right], Left);
                Case("2-blocked", [Left, Right], Left,
                    s => AvaloniaRenderThread.Wait(s.RunAsync("binds", "tuning", "set", Left, "--scope", "game:DCS", "--deadzone", "0.05", "--slider", "true", "--inverted", "true")));
                Case("3-same-for-other-lever", [Right], Right);
                Case("4-not-calibrated", [], Left, s => AvaloniaRenderThread.Wait(s.RunAsync("binds", "detent", "set", Left, "--on")));
            }
            finally
            {
                Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
                File.WriteAllText(Path.Combine(outDir, "texts.txt"), texts.ToString() + "\nproblems:\n" + string.Join("\n", problems));
            }
        });
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    // The whole window at this width, cut from the axis response to the end of the detent section; the layout problems
    // in that part.
    private static List<string> RenderSections(MainWindowViewModel vm, int width, string file)
    {
        const int height = 4200;
        MainWindow main = new() { DataContext = vm, Width = width, Height = height };
        Size size = new(width, height);
        Control page = (Control)main.Content!;
        RenderPanels.UnvirtualizeItemsControls(main);
        for (int pass = 0; pass < 6; pass++)
        {
            main.Measure(size);
            main.Arrange(new Rect(size));
            page.Measure(size);
            page.Arrange(new Rect(size));
            AvaloniaRenderThread.Pump();
        }
        Control axis = page.GetVisualDescendants().OfType<Control>().First(c => c.Name == "AxisResponsePanel");
        Control detent = page.GetVisualDescendants().OfType<Control>().First(c => c.Name == "DetentModeExpander");
        Point top = axis.TranslatePoint(new Point(0, 0), page) ?? new Point(0, 0);
        Point bottom = detent.TranslatePoint(new Point(0, detent.Bounds.Height), page) ?? new Point(0, height);
        IBrush background = main.TryFindResource("JP.PageBackgroundBrush", main.ActualThemeVariant, out object? own) && own is IBrush brush
            ? brush
            : new SolidColorBrush(main.ActualThemeVariant == ThemeVariant.Light ? Color.Parse("#F3F3F3") : Color.Parse("#202020"));
        using RenderTargetBitmap content = new(new PixelSize(width, height));
        content.Render(page);
        int x = (int)Math.Max(0, top.X - 12);
        int y = (int)Math.Max(0, top.Y - 12);
        PixelSize cut = new((int)Math.Min(width - x, axis.Bounds.Width + 24), (int)Math.Min(height - y, bottom.Y - top.Y + 24));
        using RenderTargetBitmap bitmap = new(cut);
        using (DrawingContext context = bitmap.CreateDrawingContext())
        {
            context.FillRectangle(background, new Rect(0, 0, cut.Width, cut.Height));
            context.DrawImage(content, new Rect(x, y, cut.Width, cut.Height), new Rect(0, 0, cut.Width, cut.Height));
        }
        bitmap.Save(file);
        List<string> problems = [];
        foreach (Control scope in new[] { axis, detent })
        {
            problems.AddRange(LayoutChecks.Overlaps(page, width, height, scope).Select(o => "overlap " + LayoutChecks.Describe(o.A) + " / " + LayoutChecks.Describe(o.B)));
            problems.AddRange(LayoutChecks.ClippedTexts(page, width, height, scope).Select(c => "clipped " + LayoutChecks.Describe(c.Text) + " needs " + (int)c.Need + " got " + (int)c.Got));
            // A control shown as its type name (a TextBlock given to a button template that shows text only).
            problems.AddRange(scope.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && (t.Text ?? string.Empty).StartsWith("Avalonia.", StringComparison.Ordinal))
                .Select(t => "type name shown: " + t.Text));
        }
        return problems;
    }
}
