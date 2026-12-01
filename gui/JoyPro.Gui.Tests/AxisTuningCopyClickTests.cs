using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using JoyPro.Gui.Models;
using JoyPro.Gui.ViewModels;
using JoyPro.Gui.Views;
using Xunit;

namespace JoyPro.Gui.Tests;

// The 2.6.2 tester report "Copy to another axis doesn't work": the Copy button's click closed its flyout before the
// button ran its command; a closed flyout's content has no DataContext, so the command was gone and nothing was sent.
// The other tests call the command directly, so this one presses the real button in the open flyout.
[SupportedOSPlatform("windows")]
public sealed class AxisTuningCopyClickTests
{
    private static void Press(Button button) =>
        typeof(Button).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(button, null);

    [Fact]
    public void CopyButton_InTheOpenFlyout_SendsTheCopy_AndClosesIt()
    {
        AvaloniaRenderThread.Run(() =>
        {
            AxisTuningFakeEngine fake = new();
            fake.OtherAxes.Add(("Roll", "JOY_X"));
            MainWindowViewModel vm = AvaloniaRenderThread.Wait(AxisTuningTests.CreateLoadedVmAsync(fake));
            vm.CurrentStage = UiStage.Binds;
            AvaloniaRenderThread.Wait(AxisTuningTests.SelectScopeAsync(vm, "plane:DCS:F-16C_50"));
            using HiddenWindow main = HiddenWindow.Create(new MainWindow { DataContext = vm }, new Size(1280, 2400));
            main.Settle();

            Button open = main.Page.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "AxisTuningCopyButton");
            Assert.True(open.IsEffectivelyEnabled);
            Press(open);
            main.Settle();
            Flyout flyout = Assert.IsType<Flyout>(open.Flyout);
            Assert.True(flyout.IsOpen, "the flyout did not open");
            Assert.Equal("Roll", vm.AxisTuningCopyTarget?.Relation);

            StackPanel panel = Assert.IsType<StackPanel>(flyout.Content);
            Button copy = panel.Children.OfType<Button>().Single(b => b.Name == "AxisTuningCopyConfirm");
            Assert.True(copy.IsEffectivelyEnabled);

            fake.Calls.Clear();
            Press(copy);
            // (fix 2.7.6, flaky in the whole suite) The command goes through the engine gate and posts its continuations to
            // the dispatcher: pump (with Pump's retry - a raw RunJobs throws "dispatcher processing is suspended" right after
            // another test's dispatcher work) until the copy's engine call and its status are through, at most 10 s.
            Stopwatch watch = Stopwatch.StartNew();
            do
            {
                main.Settle();
                AvaloniaRenderThread.Pump();
            }
            while (watch.ElapsedMilliseconds < 10000 &&
                   !(fake.Calls.ToList().Any(c => AxisTuningTests.Seq(c, "binds", "tuning", "set", "Roll")) && (vm.StatusText ?? string.Empty).Contains("'Roll'")));
            IReadOnlyList<string> set = Assert.Single(fake.Calls.ToList(), c => AxisTuningTests.Seq(c, "binds", "tuning", "set", "Roll"));
            Assert.True(AxisTuningTests.Seq(set, "binds", "tuning", "set", "Roll", "--scope", "plane:DCS:F-16C_50"));
            Assert.False(flyout.IsOpen, "the flyout stayed open");
            Assert.Contains("'Roll'", vm.StatusText);
        });
    }
}
