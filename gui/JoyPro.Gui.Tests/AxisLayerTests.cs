using System;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using JoyPro.Gui.Models;
using JoyPro.Gui.ViewModels;
using Xunit;

namespace JoyPro.Gui.Tests;

// 2.7.10: the device axis curve (the layer under the relation curve), "Follow the curve of" (GitHub #15) and the curve
// boxes that stay while the user types (GitHub #13), against the fake engine of AxisTuningTests.
[SupportedOSPlatform("windows")]
public sealed class AxisLayerTests
{
    private const string DeviceCurve = "inv=0;sl=0;dz=0.08;sx=1;sy=1;cv=0.2";
    private const string Straight = "inv=0;sl=0;dz=0;sx=1;sy=1;cv=0";

    private static AxisTuningScopeItem Row(MainWindowViewModel vm, string scope) => vm.AxisTuningScopes.Single(s => s.Scope == scope);

    private static AxisTuningFakeEngine Inheriting()
    {
        AxisTuningFakeEngine fake = new() { RelationSource = "device", RelationCurve = DeviceCurve };
        fake.Scopes["base"] = Straight;
        fake.Scopes["device"] = DeviceCurve;
        return fake;
    }

    [Fact]
    public async Task Rows_DeviceAxisCurveFirst_RelationCurveSecond()
    {
        MainWindowViewModel vm = await AxisTuningTests.CreateLoadedVmAsync(new AxisTuningFakeEngine { RelationSource = "base" });

        Assert.Equal(["device", "base"], vm.AxisTuningScopes.Take(2).Select(s => s.Scope).ToArray());
        Assert.Equal("Device axis curve", Row(vm, "device").Label);
        Assert.Equal("Relation curve", Row(vm, "base").Label);
        Assert.True(Row(vm, "device").IsDevice);
        // No device axis curve yet: a straight line, the relation curve is its own.
        Assert.False(Row(vm, "device").IsOwn);
        Assert.Equal("none: a straight line", Row(vm, "device").UsesText);
        Assert.True(Row(vm, "base").IsOwn);
        Assert.Equal("for all without their own curve", Row(vm, "base").UsesText);
        Assert.Equal("inherits from Relation curve", Row(vm, "plane:DCS:A-10C").UsesText);

        // The device row: dead zone, saturation and curve only (invert and slider stay per relation).
        await AxisTuningTests.SelectScopeAsync(vm, "device");
        Assert.DoesNotContain(vm.AxisTuningEditors, e => e.Key is "invert" or "slider");
        Assert.Contains(vm.AxisTuningEditors, e => e.Key == "deadzone");
        Assert.Equal("Save as device axis curve", vm.AxisTuningSaveText);
        Assert.Equal("Shown: JOY_Y · Test Stick has no device axis curve yet; a straight line to start from.", vm.AxisTuningStatus);
    }

    [Fact]
    public async Task RelationCurve_InheritsTheDeviceAxisCurve_AndSaysSo()
    {
        AxisTuningFakeEngine fake = Inheriting();
        MainWindowViewModel vm = await AxisTuningTests.CreateLoadedVmAsync(fake);

        Assert.True(Row(vm, "device").IsOwn);
        Assert.Equal("set by you", Row(vm, "device").ChipText);
        Assert.Equal("for every relation on JOY_Y · Test Stick without a relation curve of its own", Row(vm, "device").UsesText);
        Assert.False(Row(vm, "base").IsOwn);
        Assert.Equal("inherited", Row(vm, "base").StatusKind);
        Assert.Equal("inherits from Device axis curve", Row(vm, "base").UsesText);

        await AxisTuningTests.SelectScopeAsync(vm, "base");
        Assert.Equal("Shown: the relation curve, inherited from the device axis curve.", vm.AxisTuningStatus);
        // What the relation curve shows is the device axis curve it inherits.
        Assert.Equal(0.08, vm.AxisTuningEditors.Single(e => e.Key == "deadzone").Value, 6);

        await AxisTuningTests.SelectScopeAsync(vm, "device");
        Assert.Equal("Shown: the device axis curve of JOY_Y · Test Stick.", vm.AxisTuningStatus);
        Assert.Equal("Remove the device axis curve", vm.AxisTuningClearText);
    }

    [Fact]
    public async Task DeviceAxisCurve_SurvivesARestart()
    {
        // The curve lives in the profile (the engine): a new window shows the same layers.
        AxisTuningFakeEngine fake = Inheriting();
        MainWindowViewModel first = await AxisTuningTests.CreateLoadedVmAsync(fake);
        Assert.Equal("inherits from Device axis curve", Row(first, "base").UsesText);

        MainWindowViewModel again = await AxisTuningTests.CreateLoadedVmAsync(fake);
        Assert.True(Row(again, "device").IsOwn);
        Assert.Equal("inherits from Device axis curve", Row(again, "base").UsesText);
        Assert.Contains(fake.Calls, c => AxisTuningTests.Seq(c, "binds", "tuning", "show", "Pitch"));
    }

    [Fact]
    public async Task DeviceAxisCurveRow_WithoutABoundAxis_CannotBeTicked_AndSaysWhy()
    {
        // Saving it failed with an engine message before: the row is off and says why.
        AxisTuningFakeEngine fake = new() { RelationSource = "base", BoundAxis = false };
        MainWindowViewModel vm = await AxisTuningTests.CreateLoadedVmAsync(fake);
        AxisTuningScopeItem device = Row(vm, "device");
        Assert.False(device.IsAvailable);
        Assert.Equal("not available: no axis is bound to this relation", device.UsesText);
        Assert.Contains("Bind an axis", device.UsesTip);
        device.IsChecked = true;
        Assert.False(device.IsChecked);
        Assert.DoesNotContain(vm.AxisTuningTicked, r => r.IsDevice);
        Assert.True(Row(vm, "base").IsAvailable);

        // With a bound axis the row is back.
        fake.BoundAxis = true;
        MainWindowViewModel again = await AxisTuningTests.CreateLoadedVmAsync(fake);
        Assert.True(Row(again, "device").IsAvailable);
        Row(again, "device").IsChecked = true;
        Assert.True(Row(again, "device").IsChecked);
    }

    [Fact]
    public async Task SaveOnTheDeviceRow_SendsScopeDevice()

    {
        AxisTuningFakeEngine fake = new() { RelationSource = "base" };
        MainWindowViewModel vm = await AxisTuningTests.CreateLoadedVmAsync(fake);
        await AxisTuningTests.SelectScopeAsync(vm, "device");
        vm.AxisTuningEditors.Single(e => e.Key == "deadzone").Text = "6";
        await vm.SaveAxisTuningCommand.ExecuteAsync(null);

        string[] set = fake.Calls.Last(c => AxisTuningTests.Seq(c, "binds", "tuning", "set")).ToArray();
        Assert.True(AxisTuningTests.Seq(set, "--scope", "device"));
        Assert.DoesNotContain("--inverted", set);
    }

    [Fact]
    public async Task FollowTheCurveOf_LinksAndStops()
    {
        AxisTuningFakeEngine fake = new() { RelationSource = "base" };
        fake.OtherAxes.Add(("Thrust Left", "JOY_Z"));
        MainWindowViewModel vm = await AxisTuningTests.CreateLoadedVmAsync(fake);

        Assert.False(vm.IsAxisTuningFollowing);
        Assert.True(vm.IsAxisTuningFollowPickerShown);
        AxisTuningCopyTarget left = vm.AxisTuningFollowTargets.Single(t => t.Relation == "Thrust Left");
        vm.AxisTuningFollowTarget = left;
        Assert.True(vm.CanFollowAxisTuning);
        await vm.FollowAxisTuningCurveCommand.ExecuteAsync(null);
        Assert.Contains(fake.Calls, c => AxisTuningTests.Seq(c, "binds", "tuning", "link", "Pitch", "--to", "Thrust Left"));

        // Shown plainly, removable.
        Assert.True(vm.IsAxisTuningFollowing);
        Assert.False(vm.IsAxisTuningFollowPickerShown);
        Assert.False(vm.IsAxisTuningLinkBroken);
        Assert.StartsWith("Follows the curve of Thrust Left:", vm.AxisTuningFollowText);
        await vm.StopFollowingAxisTuningCurveCommand.ExecuteAsync(null);
        Assert.Contains(fake.Calls, c => AxisTuningTests.Seq(c, "binds", "tuning", "unlink", "Pitch"));
        Assert.False(vm.IsAxisTuningFollowing);
    }

    [Fact]
    public async Task FollowTheCurveOf_MissingLeader_IsAWarning()
    {
        AxisTuningFakeEngine fake = new() { RelationSource = "base", Leader = "Thrust Left", LinkProblem = "'Thrust Left' is not in the profile (removed or renamed)" };
        MainWindowViewModel vm = await AxisTuningTests.CreateLoadedVmAsync(fake);

        Assert.True(vm.IsAxisTuningFollowing);
        Assert.True(vm.IsAxisTuningLinkBroken);
        Assert.Equal("Follows the curve of Thrust Left, but 'Thrust Left' is not in the profile (removed or renamed): it uses its own curves now.", vm.AxisTuningFollowText);
    }

    [Fact]
    public async Task Leader_ShowsItsFollowers_AndCanFollowAnother()
    {
        AxisTuningFakeEngine fake = new() { RelationSource = "base" };
        fake.OtherAxes.Add(("Thrust Left", "JOY_Z"));
        fake.OtherAxes.Add(("Thrust Right", "JOY_RZ"));
        fake.Followers.Add("Thrust Right");
        MainWindowViewModel vm = await AxisTuningTests.CreateLoadedVmAsync(fake);

        Assert.True(vm.HasAxisTuningFollowers);
        Assert.Equal("Followed by Thrust Right: a change saved here changes them too. If you let this relation follow another one, they follow that one too.", vm.AxisTuningFollowersText);
        // Tester report (2.7.13): the picker was gone, with the reason in a line below. Its own follower is not offered.
        Assert.True(vm.IsAxisTuningFollowPickerShown);
        Assert.DoesNotContain(vm.AxisTuningFollowTargets, t => t.Relation == "Thrust Right");
        vm.AxisTuningFollowTarget = vm.AxisTuningFollowTargets.Single(t => t.Relation == "Thrust Left");
        Assert.True(vm.CanFollowAxisTuning);
        await vm.FollowAxisTuningCurveCommand.ExecuteAsync(null);
        Assert.Contains(fake.Calls, c => AxisTuningTests.Seq(c, "binds", "tuning", "link", "Pitch", "--to", "Thrust Left"));
    }

    // Tester report (2.7.11): with a search typed on the Binds page the other lever was not offered, and Follow had the
    // first relation of the list picked. The lists come from every bound axis; Follow picks only the other side.
    [Fact]
    public async Task FollowAndCopyTargets_IgnoreTheBindsSearch()
    {
        AxisTuningFakeEngine fake = new() { RelationSource = "base" };
        fake.OtherAxes.Add(("Aaa Other", "JOY_Z"));
        fake.OtherAxes.Add(("Thrust Left", "JOY_RX"));
        MainWindowViewModel vm = await AxisTuningTests.CreateLoadedVmAsync(fake);

        vm.BindSearchText = "Pitch";
        for (int i = 0; i < 200 && vm.Binds.Any(b => b.RelationName != "Pitch"); i++)
            await Task.Delay(10);
        Assert.DoesNotContain(vm.Binds, b => b.RelationName == "Thrust Left");
        vm.RebuildAxisTuningFollowTargets();
        Assert.Contains(vm.AxisTuningFollowTargets, t => t.Relation == "Thrust Left");
        Assert.Contains(vm.AxisTuningFollowTargets, t => t.Relation == "Aaa Other");
        vm.PrepareAxisTuningCopyCommand.Execute(null);
        Assert.Contains(vm.AxisTuningCopyTargets, t => t.Relation == "Thrust Left");
    }

    [Fact]
    public async Task Follow_NoOtherSide_PicksNothing()
    {
        AxisTuningFakeEngine fake = new() { RelationSource = "base" };
        fake.OtherAxes.Add(("Aaa Other", "JOY_Z"));
        fake.OtherAxes.Add(("Bbb Other", "JOY_RX"));
        MainWindowViewModel vm = await AxisTuningTests.CreateLoadedVmAsync(fake);

        Assert.Equal(2, vm.AxisTuningFollowTargets.Count);
        Assert.Null(vm.AxisTuningFollowTarget);
        Assert.False(vm.CanFollowAxisTuning);
        Assert.Equal("Thrust Left", MainWindowViewModel.BestCopyTarget("Thrust Right", [new("Aaa", "Aaa"), new("Thrust Left", "Thrust Left")], fallbackToFirst: false)?.Relation);
        Assert.Null(MainWindowViewModel.BestCopyTarget("Pitch", [new("Aaa", "Aaa")], fallbackToFirst: false));
    }

    // GitHub #13: the autosave (2 s after the last change) saved while the user typed "0.25": the boxes were made again,
    // the focus went and "0." came back as "0". The boxes stay now; "0.25" and "0,25" both type through (the curvature
    // box shows -100 .. 100, so 0.25 there is 0.0025 in the profile).
    [Theory]
    [InlineData("0.25")]
    [InlineData("0,25")]
    public async Task TypingADecimal_SurvivesTheAutosave(string typed)
    {
        AxisTuningFakeEngine fake = new();
        MainWindowViewModel vm = await AxisTuningTests.CreateLoadedVmAsync(fake);
        await AxisTuningTests.SelectScopeAsync(vm, "base");
        AxisParameterEditor curvature = vm.AxisTuningEditors.Single(e => e.Key == "curvature");
        AxisParameterEditor[] before = vm.AxisTuningEditors.ToArray();

        string partial = string.Empty;
        foreach (char c in typed)
        {
            partial += c;
            curvature.Text = partial;
            // An autosave after every key, the worst case.
            await vm.SaveAxisTuningCommand.ExecuteAsync(null);
            Assert.Equal(before, vm.AxisTuningEditors.ToArray());
            Assert.Equal(partial, curvature.Text);
        }
        Assert.Equal(0.0025, curvature.Value, 9);
        Assert.True(curvature.IsValid);
        string[] last = fake.Calls.Last(c => AxisTuningTests.Seq(c, "binds", "tuning", "set")).ToArray();
        Assert.True(AxisTuningTests.Seq(last, "--curvature", "0.0025"));
    }
}
