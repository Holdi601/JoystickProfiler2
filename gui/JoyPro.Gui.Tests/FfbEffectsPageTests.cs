using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using JoyPro.Ffb.Core.Graph;
using JoyPro.Ffb.Core.Host;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using JoyPro.Gui.ViewModels;
using Xunit;
using static JoyPro.Gui.Tests.AxisTuningTests;

namespace JoyPro.Gui.Tests;

// The effect list of the Force Feedback page (headings, per aircraft, Try, Reset), the protective settings and the
// buttons for the running forces; fake engine and fake JoyPro.Ffb as in FfbTelemetryTests.
[SupportedOSPlatform("windows")]
public sealed class FfbEffectsPageTests
{
    private const string DeviceGuid = "{11111111-2222-3333-4444-555555555555}";

    [Fact]
    public async Task EffectList_ShowsEveryEffectUnderItsHeading_WithTheRecommendation()
    {
        (MainWindowViewModel vm, _, _) = await LoadAsync();
        Assert.Equal(FfbEffectNames.Catalogue.Select(e => e.Group).Distinct(), vm.FfbEffectGroups.Select(g => g.Id));
        Assert.Equal(FfbEffectNames.Catalogue.Count, vm.FfbEffectGroups.Sum(g => g.Effects.Count));
        Assert.All(vm.FfbEffectGroups.SelectMany(g => g.Effects), e => Assert.NotEmpty(e.Description));
        Assert.False(Effect(vm, "inertia").Enabled);      // off unless the user wants it
        Assert.True(Effect(vm, "runway").Enabled);
        Assert.False(Effect(vm, "trim").Enabled);
        Assert.True(Effect(vm, "buffet").IsOwn);          // changed in the settings file
        Assert.False(Effect(vm, "runway").IsOwn);

        vm.SelectedFfbTelemetryGame = Game(vm, "WarThunder");
        Assert.True(Effect(vm, "trim").Enabled);
    }

    [Fact]
    public async Task EveryTelemetryGame_IsOffered_AndOnlyDcsAndIl2NeedASetup()
    {
        (MainWindowViewModel vm, _, _) = await LoadAsync();
        Assert.Equal(TelemetryGame.All.Select(g => g.Id), vm.FfbTelemetryGames.Select(g => g.Id));
        Assert.Equal(["DCS", "IL2Game", "IL2Korea"], vm.FfbTelemetryGames.Where(g => g.SetupNeeded).Select(g => g.Id));
    }

    [Fact]
    public async Task AnAircraft_HasEffectsOfItsOwn_AndResetGoesBackToTheGame()
    {
        (MainWindowViewModel vm, FfbTelemetryFakeEngine engine, _) = await LoadAsync();
        Assert.Equal(["", "F-16C_50"], vm.FfbEffectTargets.Select(t => t.Plane));
        vm.SelectedFfbEffectTarget = vm.FfbEffectTargets[1];
        FfbTelemetryEffectItem guns = Effect(vm, "guns");
        Assert.Equal(50, guns.Strength);                  // the game's setting until it is changed here
        Assert.False(guns.IsOwn);
        engine.Calls.Clear();

        guns.Strength = 150;
        Assert.True(guns.IsOwn);
        await vm.FlushFfbTelemetrySettingsAsync();
        Assert.Contains(engine.Calls, c => Seq(c, "config", "set", "--game", "DCS", "--plane", "F-16C_50", "--effect", "guns", "--param", "strength=1.5"));
        vm.SelectedFfbEffectTarget = vm.FfbEffectTargets[0];
        Assert.Equal(50, Effect(vm, "guns").Strength);    // the game's list is untouched
        vm.SelectedFfbEffectTarget = vm.FfbEffectTargets[1];
        Assert.Equal(150, Effect(vm, "guns").Strength);

        await vm.ResetFfbEffectCommand.ExecuteAsync(Effect(vm, "guns"));
        Assert.Contains(engine.Calls, c => Seq(c, "config", "clear", "--game", "DCS", "--plane", "F-16C_50", "--effect", "guns"));
        Assert.Equal(50, Effect(vm, "guns").Strength);
        Assert.False(Effect(vm, "guns").IsOwn);
    }

    [Fact]
    public async Task ResetAll_TakesBackOnlyTheChangedOnes()
    {
        (MainWindowViewModel vm, FfbTelemetryFakeEngine engine, _) = await LoadAsync();
        engine.Calls.Clear();
        await vm.ResetFfbEffectsCommand.ExecuteAsync(null);
        Assert.Equal(["buffet", "guns"], engine.Calls.Where(c => c.Contains("clear")).Select(c => c[^1]).Order());
        Assert.True(Effect(vm, "buffet").Enabled);
        Assert.Equal(100, Effect(vm, "guns").Strength);
        Assert.DoesNotContain(vm.FfbEffectGroups.SelectMany(g => g.Effects), e => e.IsOwn);
    }

    [Fact]
    public async Task ControlFeel_OfAnAircraft_IsSaved()
    {
        (MainWindowViewModel vm, FfbTelemetryFakeEngine engine, _) = await LoadAsync();
        FfbTelemetryAircraftItem viper = Assert.Single(Game(vm, "DCS").Aircraft);
        Assert.Equal(string.Empty, viper.Feel?.Value);
        engine.Calls.Clear();
        viper.Feel = vm.FfbFeelOptions.Single(o => o.Value == "flybywire");
        await vm.FlushFfbTelemetrySettingsAsync();
        viper.Feel = vm.FfbFeelOptions[0];
        await vm.FlushFfbTelemetrySettingsAsync();
        Assert.Contains(engine.Calls, c => Seq(c, "--plane", "F-16C_50", "--param", "feel=flybywire"));
        Assert.Contains(engine.Calls, c => Seq(c, "--plane", "F-16C_50", "--param", "feel=auto"));
    }

    [Fact]
    public async Task ProtectiveSettings_AreSaved_GloballyAndForTheDevice()
    {
        (MainWindowViewModel vm, FfbTelemetryFakeEngine engine, _) = await LoadAsync();
        Assert.True(vm.HasFfbTelemetryDevice);
        Assert.Equal(100, vm.FfbTelemetryMaxVibration);
        Assert.True(vm.FfbTelemetrySafetyStop);
        Assert.False(vm.FfbPauseButtonSet);
        engine.Calls.Clear();

        vm.FfbTelemetryMaxVibration = 70;
        vm.FfbTelemetrySoftStart = 2;
        vm.FfbTelemetrySafetyStop = false;
        vm.SetFfbPauseButton("Button Box {x}", "JOY_BTN5");
        vm.FfbTelemetrySwapAxes = true;
        vm.FfbTelemetryMinForce = 8;
        Assert.Contains("JOY_BTN5", vm.FfbPauseButtonText);
        Assert.True(await vm.FlushFfbTelemetrySettingsAsync());
        Assert.Contains(engine.Calls, c => Seq(c, "--param", "max-vibration=0.7", "--param", "soft-start=2", "--param", "safety-stop=false",
            "--param", "pause-device=Button Box {x}", "--param", "pause-button=JOY_BTN5"));
        Assert.Contains(engine.Calls, c => Seq(c, "--device", DeviceGuid, "--param", "swap-axes=true", "--param", "min-force=0.08"));

        vm.ClearFfbPauseButtonCommand.Execute(null);
        Assert.False(vm.FfbPauseButtonSet);
    }

    [Fact]
    public async Task Pedals_ArePickedAsASecondDevice_AndSaved()
    {
        (MainWindowViewModel vm, FfbTelemetryFakeEngine engine, _) = await LoadAsync();
        Assert.False(vm.HasFfbPedals);
        Assert.Equal(string.Empty, vm.SelectedFfbPedals?.InstanceGuid);
        const string pedals = "{0F5C1D2E-0001-4000-8000-000000000002}";
        vm.FfbPedalOptions.Add(new FfbTelemetryDeviceOption(pedals, "FFB Pedals", "force axes Rz", true));
        engine.Calls.Clear();
        vm.SelectedFfbPedals = vm.FfbPedalOptions[^1];
        Assert.True(vm.HasFfbPedals);
        Assert.Equal(string.Empty, vm.FfbPedalNote);
        vm.FfbPedalStrength = 60;
        vm.FfbPedalInvert = true;
        Assert.True(await vm.FlushFfbTelemetrySettingsAsync());
        Assert.Contains(engine.Calls, c => Seq(c, "--param", "pedal-device=" + pedals, "--param", "pedal-device-name=FFB Pedals", "--param", "pedal-strength=0.6"));
        Assert.Contains(engine.Calls, c => Seq(c, "--device", pedals, "--param", "invert-x=true"));

        // The stick itself cannot be the pedals too.
        vm.SelectedFfbPedals = vm.FfbPedalOptions.First(o => string.Equals(o.InstanceGuid, DeviceGuid, StringComparison.OrdinalIgnoreCase));
        Assert.NotEmpty(vm.FfbPedalNote);
        vm.SelectedFfbPedals = vm.FfbPedalOptions[0];
        Assert.False(vm.HasFfbPedals);
        Assert.Empty(vm.FfbPedalNote);
    }

    [Fact]
    public async Task WithoutADevice_ItsOwnSettingsAreNotOffered()
    {
        (MainWindowViewModel vm, _, _) = await FfbTelemetryTests.CreateLoadedVmAsync(configure: e => e.Device = string.Empty);
        Assert.False(vm.HasFfbTelemetryDevice);
    }

    [Fact]
    public async Task Try_PlaysOneEffect_WithTheDeviceDirections_AndEndsByItselfOrByStop()
    {
        (MainWindowViewModel vm, _, _) = await LoadAsync();
        List<FakeTry> outputs = [];
        vm.FfbTryOutputFactory = _ => Added(outputs, new FakeTry());

        FfbTelemetryEffectItem guns = Effect(vm, "guns");
        await vm.TryFfbEffectCommand.ExecuteAsync(guns);
        Assert.Equal(["invert 0 1 0", "effect guns 0.5"], outputs[0].Calls);
        Assert.True(guns.IsTrying);
        Assert.True(vm.FfbTryRunning);
        Assert.Contains(guns.Title, vm.FfbTryText);

        outputs[0].Raise(string.Empty, string.Empty);      // the effect ended
        Assert.False(guns.IsTrying);
        Assert.False(vm.FfbTryRunning);

        await vm.TryFfbEffectCommand.ExecuteAsync(guns);
        FfbTelemetryEffectItem runway = Effect(vm, "runway");
        await vm.TryFfbEffectCommand.ExecuteAsync(runway); // another one: the first is gone
        Assert.True(outputs[1].Disposed);
        Assert.False(guns.IsTrying);
        await vm.TryFfbEffectCommand.ExecuteAsync(runway); // the same again: stop
        Assert.False(vm.FfbTryRunning);

        // A late word of an old process changes nothing.
        outputs[0].Raise("brake", string.Empty);
        Assert.Equal(string.Empty, vm.FfbTryingEffect);
    }

    [Fact]
    public async Task TryAll_PlaysTheSwitchedOnOnes_AndFollowsTheProcess()
    {
        (MainWindowViewModel vm, _, _) = await LoadAsync();
        FakeTry output = new();
        vm.FfbTryOutputFactory = _ => output;
        await vm.TryAllFfbEffectsCommand.ExecuteAsync(null);
        string tour = output.Calls[^1];
        Assert.StartsWith("tour ", tour);
        Assert.Contains(" runway", tour);
        Assert.DoesNotContain(" buffet", tour);            // switched off in the settings
        Assert.DoesNotContain(" inertia", tour);           // off by default
        Assert.DoesNotContain(" springpitch", tour);       // no force of its own
        output.Raise("gear", string.Empty);
        Assert.True(Effect(vm, "gear").IsTrying);
        output.Raise(string.Empty, "device busy");
        Assert.False(vm.FfbTryRunning);
        Assert.Contains("device busy", vm.FfbTelemetryMessage);
    }

    [Fact]
    public async Task RecordedFlight_PlaysOnTheStick_AndTellsWhereItIs()
    {
        (MainWindowViewModel vm, _, _) = await LoadAsync();
        List<FakeTry> outputs = [];
        vm.FfbTryOutputFactory = _ => Added(outputs, new FakeTry());
        vm.SelectedTelemetrySession = null;
        await vm.PlayTelemetrySessionOnStickCommand.ExecuteAsync(null);
        Assert.Empty(outputs);

        string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "My flight 1.jptel");
        vm.SelectedTelemetrySession = new TelemetrySessionItem(new JoyPro.TelemetrySessions.TelemetrySessionInfo { Path = path });
        await vm.PlayTelemetrySessionOnStickCommand.ExecuteAsync(null);
        Assert.Equal(["invert 0 1 0", "replay " + path], outputs[0].Calls);
        Assert.True(vm.FfbReplayRunning);
        outputs[0].Raise("replay", "65");
        Assert.Contains("1:05", vm.FfbTryText);

        vm.StopFfbTryCommand.Execute(null);
        Assert.True(SpinWait.SpinUntil(() => outputs[0].Disposed, 5000));
        Assert.False(vm.FfbTryRunning);

        await vm.PlayTelemetrySessionOnStickCommand.ExecuteAsync(null);
        outputs[1].Raise(string.Empty, string.Empty);       // its end
        Assert.False(vm.FfbReplayRunning);
        Assert.NotEmpty(vm.TelemetryRecordingMessage);
    }

    [Fact]
    public async Task Try_IsRefusedWhileAGameHasTheStick_AndEndsWhenOneStartsOrThePageIsLeft()
    {
        (MainWindowViewModel vm, _, FakeFfbLauncher launcher) = await LoadAsync();
        List<FakeTry> outputs = [];
        vm.FfbTryOutputFactory = _ => Added(outputs, new FakeTry());
        await vm.TryFfbEffectCommand.ExecuteAsync(Effect(vm, "guns"));
        vm.CurrentStage = UiStage.Start;
        Assert.False(vm.FfbTryRunning);
        vm.CurrentStage = UiStage.FfbTelemetry;
        await vm.TryFfbEffectCommand.ExecuteAsync(Effect(vm, "guns"));
        FfbTelemetryTests.StartProcess(vm, launcher, "DCS");
        Assert.True(outputs[1].Disposed);
        await vm.TryFfbEffectCommand.ExecuteAsync(Effect(vm, "guns"));
        Assert.Equal(2, outputs.Count);
        Assert.Contains("close the game", vm.FfbTelemetryMessage);
    }

    [Fact]
    public async Task RunningForces_PauseResumeAndStartAgainAfterASafetyStop()
    {
        (MainWindowViewModel vm, _, FakeFfbLauncher launcher) = await LoadAsync();
        Assert.False(vm.FfbForcesCanPause);
        FakeFfbHostProcess process = FfbTelemetryTests.StartProcess(vm, launcher, "DCS");
        process.Emit(Status(TelemetryFfbState.Active));
        Assert.True(vm.FfbForcesCanPause);
        vm.PauseFfbForcesCommand.Execute(null);
        process.Emit(Status(TelemetryFfbState.Paused));
        Assert.True(vm.FfbForcesPaused);
        Assert.False(vm.FfbForcesCanPause);
        vm.ResumeFfbForcesCommand.Execute(null);
        process.Emit(Status(TelemetryFfbState.SafetyStop));
        Assert.True(vm.FfbForcesSafetyStopped);
        vm.RearmFfbForcesCommand.Execute(null);
        Assert.Equal([HostProtocol.PauseOn, HostProtocol.PauseOff, HostProtocol.Rearm], process.Sent.Where(s => !s.StartsWith("watch", StringComparison.Ordinal) && s != HostProtocol.Reload));
        process.Exit();
        Assert.False(vm.FfbForcesSafetyStopped);
    }

    [Fact]
    public async Task TestProcess_SpeaksTheEffectCommands_AndTellsWhatPlays()
    {
        FakeFfbLauncher launcher = new();
        using FfbTestProcessOutput output = new(launcher, "x.exe", DeviceGuid, 777);
        List<string> playing = [];
        output.EffectChanged += (name, message) => playing.Add(name + "|" + message);
        Task turned = output.SetInvertAsync(false, true, true, CancellationToken.None);
        FakeFfbHostProcess process = launcher.Started.Single();
        process.Emit("{\"type\":\"ok\"}");
        await turned;
        Task tour = output.TourAsync(["gear", "runway"], CancellationToken.None);
        process.Emit("{\"type\":\"effect\",\"name\":\"gear\"}");    // comes before the answer and is not the answer
        Assert.False(tour.IsCompleted);
        process.Emit("{\"type\":\"ok\"}");
        await tour;
        Task effect = output.EffectAsync("guns", 1.25, CancellationToken.None);
        process.Emit("{\"type\":\"ok\"}");
        await effect;
        process.Emit("{\"type\":\"effect\",\"name\":\"\",\"message\":\"busy\"}");
        Assert.Equal(["invert 0 1 1", "tour gear runway", "effect guns 1.25"], process.Sent);
        Assert.Equal(["gear|", "|busy"], playing);
    }

    private static Task<(MainWindowViewModel Vm, FfbTelemetryFakeEngine Engine, FakeFfbLauncher Launcher)> LoadAsync() => LoadDcsAsync();

    private static async Task<(MainWindowViewModel Vm, FfbTelemetryFakeEngine Engine, FakeFfbLauncher Launcher)> LoadDcsAsync()
    {
        var loaded = await FfbTelemetryTests.CreateLoadedVmAsync(configure: e => e.Device = DeviceGuid);
        loaded.Vm.SelectedFfbTelemetryGame = Game(loaded.Vm, "DCS");
        return loaded;
    }

    private static FfbTelemetryGameItem Game(MainWindowViewModel vm, string id) => vm.FfbTelemetryGames.Single(g => g.Id == id);

    private static FfbTelemetryEffectItem Effect(MainWindowViewModel vm, string name) => vm.FfbEffectGroups.SelectMany(g => g.Effects).Single(e => e.Name == name);

    private static string Status(TelemetryFfbState state) =>
        HostProtocol.StatusLine(new TelemetryFfbStatus(state, state.ToString(), "DCS", "F-16C_50", "Flight (built-in)", 1, "UDP 41992"), "Rhino");

    private static FakeTry Added(List<FakeTry> list, FakeTry output)
    {
        list.Add(output);
        return output;
    }

    private sealed class FakeTry : IFfbEffectTryOutput
    {
        public List<string> Calls { get; } = [];

        public bool Disposed { get; private set; }

        public event Action<string, string>? EffectChanged;

        public void Raise(string name, string message) => EffectChanged?.Invoke(name, message);

        public Task SetInvertAsync(bool invertX, bool invertY, bool swapAxes, CancellationToken token) =>
            Add("invert " + (invertX ? 1 : 0) + " " + (invertY ? 1 : 0) + " " + (swapAxes ? 1 : 0));

        public Task EffectAsync(string name, double strength, CancellationToken token) =>
            Add(FormattableString.Invariant($"effect {name} {strength:0.##}"));

        public Task TourAsync(IReadOnlyList<string> names, CancellationToken token) => Add("tour " + string.Join(" ", names));

        public Task ReplayAsync(string path, CancellationToken token) => Add("replay " + path);

        public void Dispose() => Disposed = true;

        private Task Add(string call)
        {
            Calls.Add(call);
            return Task.CompletedTask;
        }
    }
}
