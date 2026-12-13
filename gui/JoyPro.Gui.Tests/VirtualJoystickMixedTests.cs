using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using JoyPro.Gui.Models;
using JoyPro.Gui.ViewModels;
using Xunit;

namespace JoyPro.Gui.Tests;

// Native + functions (mode "mixed", docs/virtual-joystick.md "Native + functions") and the vJoy device range on the
// Virtual Joystick page, against the fake engine: the switch, what the page says, that a mixed game never brings
// HidHide (no prompt, never its program on the list) and that the range is saved, read back and clamped. The engine's
// side (export equal to native, forwarder, HidHide lists, the double input) is checked by
// engine\tests\smoke\vjoymixed.ps1.
public sealed partial class VirtualJoystickTests
{
    [Fact]
    public void MixedMode_IsBetweenNativeAndVJoyOnTheSwitch()
    {
        Assert.Equal(["Native (real devices)", "Native + functions", "vJoy (DirectInput)", "Xbox pad (XInput)"], VirtualJoystickGameItem.ModeNames);
        string? changed = null;
        VirtualJoystickGameItem item = new("DCS", "DCS World", 3, VirtualJoystickGameItem.ModeMixed, [@"D:\DCS World\bin\DCS.exe"], (_, mode) => changed = mode);
        Assert.Equal(1, item.ModeIndex);
        Assert.True(item.IsMixed && item.IsVirtual && item.UsesVJoy && !item.IsXbox);
        Assert.Contains("Nothing is hidden", item.ExesText);
        Assert.DoesNotContain("DCS.exe", item.ExesText);
        Assert.Null(changed); // the engine's answer sets it quietly

        item.ModeIndex = VirtualJoystickGameItem.IndexOf(VirtualJoystickGameItem.ModeVJoy);
        Assert.Equal(VirtualJoystickGameItem.ModeVJoy, changed);
        Assert.Contains("DCS.exe", item.ExesText);
        item.ModeIndex = VirtualJoystickGameItem.IndexOf(VirtualJoystickGameItem.ModeNative);
        Assert.Equal(VirtualJoystickGameItem.ModeNative, changed);
        Assert.False(item.IsVirtual);
    }

    [Fact]
    public async Task MixedMode_SwitchRunsTheEngineAndSurvivesARestart()
    {
        (MainWindowViewModel vm, VJoyFakeEngine engine, _) = await CreateVmAsync();
        VirtualJoystickGameItem il2 = vm.VirtualJoystickGames.Single(g => g.Id == "IL2Game");

        il2.ModeIndex = VirtualJoystickGameItem.IndexOf(VirtualJoystickGameItem.ModeMixed);
        await WaitUntilAsync(() => engine.Calls.Any(c => Seq(c, "vjoy", "mode", "IL2Game", "mixed")));
        await WaitUntilAsync(() => !vm.IsBusy);

        Assert.Contains("keeps your real devices", vm.VirtualJoystickMessage);
        Assert.Contains(engine.Calls, c => Seq(c, "vjoy", "mode", "IL2Game", "mixed") && c.Contains("--profile"));
        Assert.True(vm.VirtualJoystickGames.Single(g => g.Id == "IL2Game").IsMixed);
        // The function game picker takes it like a vJoy game.
        Assert.Contains(vm.VirtualFunctionGames, g => g.Id == "IL2Game");

        // A new start of JoyPro reads the mode back from the profile (the engine's status).
        (MainWindowViewModel again, _, _) = await CreateVmAsync(engine);
        VirtualJoystickGameItem reloaded = again.VirtualJoystickGames.Single(g => g.Id == "IL2Game");
        Assert.Equal(VirtualJoystickGameItem.ModeMixed, reloaded.Mode);
        Assert.Equal(1, reloaded.ModeIndex);
    }

    [Fact]
    public async Task MixedOnly_StartForwardsTheFunctionsWithoutHidHide()
    {
        VJoyFakeEngine engine = new(folder);
        engine.Modes["DCS"] = "mixed";
        (MainWindowViewModel vm, _, FakeFfbLauncher launcher) = await CreateVmAsync(engine);
        Assert.True(vm.HasVirtualJoystickGames);
        Assert.False(vm.VirtualJoystickPadOnly);

        await vm.StartVirtualJoystickCommand.ExecuteAsync(null);

        Assert.Single(launcher.Started);
        Assert.Contains(engine.Calls, c => Seq(c, "vjoy", "forwarder-config"));
        Assert.DoesNotContain(engine.Calls, c => c.Contains("apply-hidhide"));
        Assert.False(engine.Cli.ReadState().CloakOn);
        await vm.StopVirtualJoystickCommand.ExecuteAsync(null);
        Assert.DoesNotContain(engine.Calls, c => c.Contains("restore-hidhide"));
    }

    // Auto start by the mixed game while another game is virtual: HidHide runs for the virtual game, but the started
    // program (the mixed game's) never goes on its list; only that game's functions are forwarded.
    [Fact]
    public async Task AutoStart_ByAMixedGame_NeverPutsItsProgramOnHidHidesList()
    {
        VJoyFakeEngine engine = new(folder);
        engine.Modes["DCS"] = "mixed";
        engine.Modes["IL2Game"] = "virtual";
        (MainWindowViewModel vm, _, FakeFfbLauncher launcher) = await CreateVmAsync(engine);
        vm.VirtualJoystickAutoStart = true;
        vm.VirtualJoystickFindGame = names => names.Contains("DCS") ? 4242 : null;
        vm.VirtualJoystickProcessPath = _ => @"D:\DCS World\bin-mt\DCS.exe";

        await vm.CheckVirtualJoystickGamesOnceAsync();

        Assert.Single(launcher.Started);
        IReadOnlyList<string> apply = engine.Calls.Single(c => c.Contains("apply-hidhide"));
        Assert.DoesNotContain("--exe", apply);
        Assert.DoesNotContain(@"D:\DCS World\bin-mt\DCS.exe", apply);
        Assert.Contains(engine.Calls, c => Seq(c, "vjoy", "forwarder-config") && Seq(c, "--game", "DCS"));
        await vm.StopVirtualJoystickCommand.ExecuteAsync(null);
        vm.VirtualJoystickAutoStart = false;
    }

    // The double input of a mixed game shows under its line on the Games card (the engine's LimitWarnings).
    [Fact]
    public async Task MixedGame_DoubleInputShowsUnderTheGame()
    {
        VJoyFakeEngine engine = new(folder);
        engine.Modes["DCS"] = "mixed";
        engine.LimitWarnings["DCS"] = ["VKB Stick JOY_BTN5 is bound in DCS World (Gear) and also feeds Gear cycle: the game gets both. Unbind it in the game (Binds page), give the function another input, or switch DCS World to vJoy."];
        (MainWindowViewModel vm, _, _) = await CreateVmAsync(engine);

        VirtualJoystickGameItem dcs = vm.VirtualJoystickGames.Single(g => g.Id == "DCS");
        Assert.True(dcs.HasLimitWarnings);
        Assert.Contains("the game gets both", dcs.LimitWarningsText);
    }

    [Fact]
    public async Task DeviceRange_IsReadSavedClampedAndSurvivesARestart()
    {
        VJoyFakeEngine engine = new(folder) { FirstDevice = 2, LastDevice = 5 };
        (MainWindowViewModel vm, _, _) = await CreateVmAsync(engine);
        vm.VirtualJoystickRangeSaveDelay = TimeSpan.FromMilliseconds(20);
        Assert.Equal(2m, vm.VirtualJoystickFirstDevice);
        Assert.Equal(5m, vm.VirtualJoystickLastDevice);
        Assert.True(vm.VirtualJoystickFirstDeviceEditable);
        Assert.Equal(string.Empty, vm.VirtualJoystickDeviceRangeNote);
        Assert.DoesNotContain(engine.Calls, c => Seq(c, "vjoy", "settings")); // reading saves nothing

        vm.VirtualJoystickLastDevice = 8;
        await vm.VirtualJoystickRangeSave!;
        Assert.Contains(engine.Calls, c => Seq(c, "vjoy", "settings", "--first-device", "2", "--last-device", "8") && c.Contains("--profile"));

        // Above the last: the last follows; outside 1-16: clamped.
        vm.VirtualJoystickFirstDevice = 12;
        await vm.VirtualJoystickRangeSave!;
        Assert.Equal(12m, vm.VirtualJoystickLastDevice);
        vm.VirtualJoystickFirstDevice = 40;
        Assert.Equal(16m, vm.VirtualJoystickFirstDevice);
        vm.VirtualJoystickLastDevice = 3;
        Assert.Equal(16m, vm.VirtualJoystickLastDevice);
        vm.VirtualJoystickFirstDevice = 0;
        Assert.Equal(1m, vm.VirtualJoystickFirstDevice);
        vm.VirtualJoystickLastDevice = 4;
        await vm.VirtualJoystickRangeSave!;
        Assert.Equal((1, 4), (engine.FirstDevice, engine.LastDevice));

        // A new start reads it back.
        (MainWindowViewModel again, _, _) = await CreateVmAsync(engine);
        Assert.Equal(1m, again.VirtualJoystickFirstDevice);
        Assert.Equal(4m, again.VirtualJoystickLastDevice);
    }

    [Fact]
    public async Task DeviceRange_StartsAtTheTunnelDevice()
    {
        VJoyFakeEngine engine = new(folder) { TunnelDevice = 3, LastDevice = 6 };
        (MainWindowViewModel vm, _, _) = await CreateVmAsync(engine);
        vm.VirtualJoystickRangeSaveDelay = TimeSpan.FromMilliseconds(20);
        Assert.Equal(3m, vm.VirtualJoystickFirstDevice);
        Assert.False(vm.VirtualJoystickFirstDeviceEditable);
        Assert.Contains("vJoy 3", vm.VirtualJoystickDeviceRangeNote);

        vm.VirtualJoystickLastDevice = 9;
        await vm.VirtualJoystickRangeSave!;
        IReadOnlyList<string> save = engine.Calls.Last(c => Seq(c, "vjoy", "settings"));
        Assert.DoesNotContain("--first-device", save);
        Assert.True(Seq(save, "--last-device", "9"));
    }

    // The website's screenshot of the Games card (WebsiteScreenshotTests.VJoyMixedShots): DCS in Native + functions with
    // a double input under it, IL-2 on vJoy.
    internal Task<(MainWindowViewModel Vm, VJoyFakeEngine Engine, FakeFfbLauncher Launcher)> CreateMixedGameVmAsync()
    {
        VJoyFakeEngine engine = new(folder);
        engine.Modes["DCS"] = "mixed";
        engine.LimitWarnings["DCS"] = ["VKB Stick JOY_BTN5 is bound in DCS World (Gear) and also feeds Gear cycle: the game gets both. Unbind it in the game (Binds page), give the function another input, or switch DCS World to vJoy."];
        return CreateVmAsync(engine);
    }

    // The Overview with a game in Native + functions (its double input under it) and the device range in Options,
    // dark and light, to JOYPRO_VJOY_RENDER_OUT (else the temp folder JoyPro2.Gui.Tests, vjoy-renders).
    [Fact]
    public void RenderOverviewWithAMixedGameAndTheDeviceRange()
    {
        string outDir = VirtualFunctionGraphModesGuiTests.RenderFolder;
        Directory.CreateDirectory(outDir);
        AvaloniaRenderThread.Run(() =>
        {
            VJoyFakeEngine engine = new(folder) { LastDevice = 2 };
            engine.Modes["DCS"] = "mixed";
            engine.LimitWarnings["DCS"] = ["VKB Stick JOY_BTN5 is bound in DCS World (Gear) and also feeds Gear cycle: the game gets both. Unbind it in the game (Binds page), give the function another input, or switch DCS World to vJoy."];
            (MainWindowViewModel vm, _, _) = AvaloniaRenderThread.Wait(CreateVmAsync(engine));
            Assert.Equal(2m, vm.VirtualJoystickLastDevice);
            foreach ((string theme, bool light) in new[] { ("dark", false), ("light", true) })
                VirtualFunctionGraphModesGuiTests.RenderPage(vm, 0, Path.Combine(outDir, "vjoy-mixed-overview-1280-" + theme + ".png"), new Size(1280, 2200), light);
        });
        foreach (string file in Directory.GetFiles(outDir, "vjoy-mixed-*.png"))
            Assert.True(new FileInfo(file).Length > 5000, file);
    }
}
