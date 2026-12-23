using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using JoyPro.Gui.Services;
using JoyPro.Gui.ViewModels;
using Xunit;

namespace JoyPro.Gui.Tests;

// Settings > Game controllers (MainWindowViewModel.PadLayout.cs, docs/gamepad-layout.md): controller style by default,
// classic survives a restart (ui-settings.json "padLayout") and gives setup plan / setup aircraft / relations
// auto-assign --pad-layout classic; other commands never get it. Uses the test run's own settings folder in the
// "TrayMode" collection that owns it.
[SupportedOSPlatform("windows")]
[Collection("TrayMode")]
public sealed class PadLayoutSettingTests : IDisposable
{
    private readonly string uiSettings = Path.Combine(AppInfo.SettingsFolder, "ui-settings.json");

    public PadLayoutSettingTests()
    {
        Directory.CreateDirectory(AppInfo.SettingsFolder);
        File.Delete(uiSettings);
    }

    public void Dispose() => File.Delete(uiSettings);

    private static MainWindowViewModel Vm(NoviceGuiTests.NoviceFakeEngine engine, bool persist) =>
        new(engine, new AxisTuningFakeCapture(), loadPersistedUiSettings: persist) { EnginePath = typeof(MainWindowViewModel).Assembly.Location };

    [Theory]
    [InlineData(new[] { "setup", "plan", "--games", "DCS" }, true)]
    [InlineData(new[] { "setup", "aircraft", "--games", "DCS" }, true)]
    [InlineData(new[] { "relations", "auto-assign" }, true)]
    [InlineData(new[] { "--profile", "p.pr0file", "relations", "auto-assign" }, true)]
    [InlineData(new[] { "setup", "apply", "--plan", "x.json" }, false)]
    [InlineData(new[] { "setup", "games" }, false)]
    [InlineData(new[] { "relations", "auto-group" }, false)]
    [InlineData(new[] { "dcs", "export" }, false)]
    public void UsesPadLayout_OnlyTheCommandsThatLayOutAController(string[] command, bool expected) =>
        Assert.Equal(expected, MainWindowViewModel.UsesPadLayout(command));

    [Fact]
    public void AddPadLayoutArguments_OnlyClassicIsPassed_AndNeverTwice()
    {
        List<string> args = [];
        MainWindowViewModel.AddPadLayoutArguments(args, ["setup", "plan"], classic: false);
        Assert.Empty(args);
        MainWindowViewModel.AddPadLayoutArguments(args, ["setup", "plan"], classic: true);
        Assert.Equal(["--pad-layout", "classic"], args);
        args.Clear();
        MainWindowViewModel.AddPadLayoutArguments(args, ["setup", "plan", "--pad-layout", "controller"], classic: true);
        Assert.Empty(args);
    }

    [Fact]
    public void ClassicLayout_ComesBackAfterARestart_DefaultIsControllerStyle()
    {
        MainWindowViewModel first = Vm(new NoviceGuiTests.NoviceFakeEngine(), persist: true);
        Assert.False(first.UseClassicPadLayout);
        Assert.True(first.PadLayoutControllerStyle);

        first.PadLayoutClassic = true;
        Assert.True(first.UseClassicPadLayout);
        Assert.False(first.PadLayoutControllerStyle);
        Assert.Contains("\"classic\"", File.ReadAllText(uiSettings), StringComparison.Ordinal);

        MainWindowViewModel second = Vm(new NoviceGuiTests.NoviceFakeEngine(), persist: true);
        Assert.True(second.UseClassicPadLayout);

        second.PadLayoutControllerStyle = true;
        MainWindowViewModel third = Vm(new NoviceGuiTests.NoviceFakeEngine(), persist: true);
        Assert.False(third.UseClassicPadLayout);
    }

    [Fact]
    public async Task SetupPlan_GetsClassicOnlyWhenChosen()
    {
        NoviceGuiTests.NoviceFakeEngine engine = new();
        MainWindowViewModel vm = Vm(engine, persist: false);

        await vm.RunSetupWizardEngineForTestsAsync(["setup", "plan", "--games", "DCS"]);
        IReadOnlyList<string> controller = engine.Calls.Last(c => c.Contains("plan"));
        Assert.DoesNotContain("--pad-layout", controller);

        vm.UseClassicPadLayout = true;
        await vm.RunSetupWizardEngineForTestsAsync(["setup", "plan", "--games", "DCS"]);
        IReadOnlyList<string> classic = engine.Calls.Last(c => c.Contains("plan"));
        int at = classic.ToList().IndexOf("--pad-layout");
        Assert.True(at > classic.ToList().IndexOf("plan"), string.Join(" ", classic));
        Assert.Equal("classic", classic[at + 1]);

        await vm.RunSetupWizardEngineForTestsAsync(["setup", "games"]);
        Assert.DoesNotContain("--pad-layout", engine.Calls.Last(c => c.Contains("games")));
    }

    [Fact]
    public void SetupWizard_TuuvasCredit_FollowsTheSetting()
    {
        MainWindowViewModel vm = Vm(new NoviceGuiTests.NoviceFakeEngine(), persist: false);
        SetupWizardViewModel wizard = vm.CreateSetupWizard();
        Assert.True(wizard.ControllerStylePads);
        // No plan yet: no credit.
        Assert.False(wizard.ShowsTuuvasCredit);

        // Classic: a new wizard does not name him.
        vm.UseClassicPadLayout = true;
        Assert.False(vm.CreateSetupWizard().ControllerStylePads);
        wizard.SetControllerStylePads(false);
        Assert.False(wizard.ShowsTuuvasCredit);
    }
}
