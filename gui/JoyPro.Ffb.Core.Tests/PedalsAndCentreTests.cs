using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using JoyPro.Ffb.Core.Graph;
using JoyPro.Ffb.Core.Host;
using JoyPro.Ffb.Core.Output;
using JoyPro.Ffb.Core.Runtime;
using JoyPro.Ffb.Core.Telemetry;
using Xunit;

namespace JoyPro.Ffb.Core.Tests;

/// <summary>Force feedback pedals beside the stick, and what the virtual joystick is told about the stick's centre.</summary>
public class PedalsAndCentreTests
{
    private static readonly Guid Device = Guid.Parse("0f5c1d2e-0001-4000-8000-000000000001");

    // Blocks of their own: never the ones of a JoyPro that runs on this PC.
    public PedalsAndCentreTests() => Environment.SetEnvironmentVariable(StickCentreShare.PrefixVariable, "JoyPro2.Test." + Environment.ProcessId);

    [Fact]
    public void Correct_HandsOffIsNeutral_AndAPushStaysAPush()
    {
        Assert.Equal(0, StickCentreShare.Correct(0.3, 0.3, 0), 9);
        Assert.Equal(0.2, StickCentreShare.Correct(0.5, 0.3, 0), 9);
        Assert.Equal(-0.6, StickCentreShare.Correct(-0.3, 0.3, 0), 9);
        Assert.Equal(0, StickCentreShare.Correct(0.34, 0.3, 0.05), 9);
        Assert.Equal(0.15 / 0.95, StickCentreShare.Correct(0.5, 0.3, 0.05), 9);
        Assert.Equal(-1, StickCentreShare.Correct(-1, 0.4, 0), 9);
    }

    [Fact]
    public void Share_IsReadBack_EndsByItself_AndIsCleared()
    {
        using var writer = new StickCentreShare("RoundTrip");
        using var reader = new StickCentreShare("RoundTrip");
        Assert.False(reader.Open());
        Assert.False(reader.TryRead(out _, out _, out _, out _));
        writer.Write(Device, 0.25, -0.5, 0.05, 60);
        Assert.True(reader.Open());
        Assert.True(reader.TryRead(out var device, out var x, out var y, out var hold));
        Assert.Equal((Device, 0.25, -0.5, 0.05), (device, x, y, hold));
        writer.Write(Device, 0.25, -0.5, 0.05, -1);
        Assert.False(reader.TryRead(out _, out _, out _, out _));
        writer.Write(Device, 0.1, 0, 0, 60);
        Assert.True(reader.TryRead(out _, out x, out _, out _));
        Assert.Equal(0.1, x);
        writer.Clear();
        Assert.False(reader.TryRead(out _, out _, out _, out _));
    }

    private static (FfbRuntime Runtime, FrameTelemetrySource Source, ManualClock Clock, MockFfbBackend Backend) Rig(FfbGraph graph, Dictionary<string, double> scales, bool oneAxis = false)
    {
        var clock = new ManualClock();
        var backend = new MockFfbBackend();
        var source = new FrameTelemetrySource("test", [], clock);
        var runtime = new FfbRuntime(backend, clock, new FfbRuntimeOptions { DefaultDevice = new FfbDeviceSettings(1, 1), OneAxis = oneAxis }) { Source = source, EffectScales = scales };
        runtime.LoadGraph(graph);
        runtime.Enabled = true;
        return (runtime, source, clock, backend);
    }

    private static Dictionary<string, double> Scales(params (string Name, double Strength)[] own)
    {
        var scales = FfbEffectNames.Catalogue.ToDictionary(e => e.Name, _ => 1.0);
        scales[FfbEffectNames.Trim] = scales[FfbEffectNames.Autopilot] = 0;
        foreach (var (name, strength) in own)
            scales[name] = strength;
        return scales;
    }

    private static readonly Dictionary<string, double> Trimmed = new()
    {
        [AircraftTelemetry.Feel] = 0.6, [AircraftTelemetry.TrimPitch] = 0.4, [AircraftTelemetry.TrimRoll] = -0.2,
        [AircraftTelemetry.TrimYaw] = 0.6, [AircraftTelemetry.ApOn] = 1, [AircraftTelemetry.ApPitch] = 0.1, [AircraftTelemetry.ApRoll] = 0.3
    };

    [Theory]
    [InlineData(1, 0)]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    [InlineData(0, 0)]
    public void ToldCentre_IsTheSpringsCentre_AndNoForce(double trim, double pilot)
    {
        var (runtime, source, clock, backend) = Rig(FfbPresets.Flight(), Scales((FfbEffectNames.Trim, trim), (FfbEffectNames.Autopilot, pilot)));
        using var share = new StickCentreShare("Told" + trim + pilot);
        using var reader = new StickCentreShare("Told" + trim + pilot);
        (runtime.CentreShare, runtime.CentreDevice) = (share, Device);
        for (var i = 0; i < 100; i++)
        {
            source.Publish(new TelemetryFrame(clock.Now, Trimmed));
            runtime.Tick();
            clock.Advance(0.02);
        }

        Assert.DoesNotContain(backend.LastCommands, c => c.Type == FfbEffectType.GameCentre);
        double Centre(FfbAxis axis) => backend.LastCommands.First(c => c.Type == FfbEffectType.Spring && c.Axis == axis && c.Tag == FfbEffectNames.Spring).Centre;
        Assert.Equal(Centre(FfbAxis.X), runtime.GameCentre.X, 6);
        Assert.Equal(Centre(FfbAxis.Y), runtime.GameCentre.Y, 6);
        Assert.Equal(pilot * 0.05, runtime.GameCentre.Hold, 6);
        if (trim + pilot == 0)
        {
            Assert.Equal((0, 0, 0), runtime.GameCentre);
            Assert.False(reader.Open() && reader.TryRead(out _, out _, out _, out _));
            runtime.Dispose();
            return;
        }

        Assert.True(Math.Abs(runtime.GameCentre.Y) > 0.05);
        Assert.True(reader.Open());
        Assert.True(reader.TryRead(out var device, out var x, out _, out _));
        Assert.Equal((Device, runtime.GameCentre.X), (device, x));
        runtime.Enabled = false;    // forces off: the stick is free, nothing to take out
        Assert.False(reader.TryRead(out _, out _, out _, out _));
        runtime.Dispose();
    }

    [Fact]
    public void WithoutACentringSpring_NothingIsToldToTheVirtualJoystick()
    {
        var (runtime, source, clock, _) = Rig(FfbPresets.Flight(), Scales((FfbEffectNames.Trim, 1), (FfbEffectNames.Spring, 0)));
        source.Publish(new TelemetryFrame(clock.Now, Trimmed));
        runtime.Tick();
        Assert.Equal((0.0, 0.0), (runtime.GameCentre.X, runtime.GameCentre.Y));
        runtime.Dispose();
    }

    [Fact]
    public void Pedals_UseOneAxis_StiffenWithSpeed_AndFollowTheRudderTrim()
    {
        double Stiffness(double feel, out List<FfbEffectCommand> sent, double trim = 0)
        {
            var (runtime, source, clock, output) = Rig(FfbPresets.Pedals(), Scales((FfbEffectNames.Trim, trim), (FfbEffectNames.SpringRoll, 0)), oneAxis: true);
            for (var i = 0; i < 50; i++)
            {
                source.Publish(new TelemetryFrame(clock.Now, new Dictionary<string, double>(Trimmed)
                {
                    [AircraftTelemetry.Feel] = feel, [AircraftTelemetry.RunwayLevel] = 0.8, [AircraftTelemetry.Buffet] = 1
                }));
                runtime.Tick();
                clock.Advance(0.02);
            }

            sent = [.. output.LastCommands];
            runtime.Dispose();
            return sent.Where(c => c.Type == FfbEffectType.Spring && c.Tag == FfbEffectNames.Spring).Max(c => c.Coefficient);
        }

        var clock = new ManualClock();
        var (runtime, source, _, _) = Rig(FfbPresets.Pedals(), Scales((FfbEffectNames.Trim, 1)));
        source.Publish(new TelemetryFrame(clock.Now, Trimmed));
        runtime.Tick();
        Assert.Equal((0.3, 0.0), (Math.Round(runtime.GameCentre.X, 6), runtime.GameCentre.Y));
        runtime.Dispose();

        var slow = Stiffness(0, out _);
        var fast = Stiffness(1, out var last);
        Assert.True(slow > 0.05, "slow " + slow);
        Assert.True(fast > 1.5 * slow, "fast " + fast + ", slow " + slow);
        Assert.Contains(last, c => c.Type == FfbEffectType.Periodic && c.Tag == FfbEffectNames.Runway);
        Assert.Contains(last, c => c.Type == FfbEffectType.Periodic && c.Tag == FfbEffectNames.Buffet);
        Assert.All(last, c => Assert.Equal(FfbAxis.X, c.Axis));
    }

    [Fact]
    public async Task Host_DrivesThePedalsBesideTheStick_PausesBoth_AndAFaultOfThePedalsLeavesTheStickAlone()
    {
        var config = TelemetryFfbConfig.Parse("""{ "enabled": true, "maxForce": 0.5, "tickRateHz": 50, "timeoutSeconds": 0.5, "softStart": 0, "pedalDevice": "{0F5C1D2E-0001-4000-8000-000000000002}", "pedalStrength": 0.5 }""");
        Assert.Equal(0.5, config.PedalStrength);
        Assert.Equal(config.ToJson(), TelemetryFfbConfig.Parse(config.ToJson()).ToJson());
        var clock = new StopwatchClock();
        var stick = new Output { Clock = clock };
        var pedals = new Output { Clock = clock };
        using var host = new TelemetryFfbHost(config, TelemetryGame.Find("DCS")!, stick, clock, new TelemetryFfbHostOptions
        {
            IgnoreGameProcess = true, PortOverride = 0, RetrySeconds = 30, PedalBackend = pedals, PedalDeviceKey = config.PedalDevice
        });
        host.Start();
        using var udp = new UdpClient();
        var target = new IPEndPoint(IPAddress.Loopback, host.Port);
        async Task Fly(double seconds)
        {
            var watch = Stopwatch.StartNew();
            while (watch.Elapsed.TotalSeconds < seconds)
            {
                var line = Encoding.UTF8.GetBytes(SyntheticFlight.DcsLine(SyntheticFlight.At(4)));
                udp.Send(line, line.Length, target);
                await Task.Delay(20);
            }
        }

        await Fly(1);
        Assert.Equal(TelemetryFfbState.Active, host.Status.State);
        Assert.EndsWith("+ pedals", host.Status.Reason);
        Assert.True(stick.Count > 10 && pedals.Count > 10, stick.Count + "/" + pedals.Count);
        Assert.All(pedals.Last, c => Assert.Equal(FfbAxis.X, c.Axis));

        host.Pause(true);
        await Fly(0.3);
        Assert.Equal((FfbRuntimeState.Paused, FfbRuntimeState.Paused), (host.Runtime!.State, host.Pedals!.State));
        host.Pause(false);
        await Fly(0.3);
        Assert.Equal((FfbRuntimeState.Active, FfbRuntimeState.Active), (host.Runtime!.State, host.Pedals!.State));

        pedals.Fail = true;
        await Fly(0.5);
        Assert.Equal((FfbRuntimeState.Active, FfbRuntimeState.Faulted), (host.Runtime!.State, host.Pedals!.State));
        var before = stick.Count;
        await Fly(0.3);
        Assert.True(stick.Count > before);
        host.Stop();
        Assert.Null(host.Pedals);
    }

    private sealed class Output : IFfbBackend
    {
        private readonly object _gate = new();
        private IReadOnlyList<FfbEffectCommand> _last = [];
        private int _count;

        public IFfbClock? Clock { get; init; }
        public bool Fail { get; set; }
        public int Count { get { lock (_gate) return _count; } }
        public IReadOnlyList<FfbEffectCommand> Last { get { lock (_gate) return _last; } }
        public string Name => "Output";
        public IReadOnlyList<FfbDeviceCapabilities> Devices { get; } =
            [new FfbDeviceCapabilities("dry", "Dry", FfbDeviceCapabilities.BothAxes, FfbDeviceCapabilities.AllEffects, 1000)];

        public void Apply(double time, IReadOnlyList<FfbEffectCommand> commands)
        {
            if (Fail)
                throw new InvalidOperationException("unplugged (test)");
            lock (_gate)
                (_last, _count) = (commands.ToArray(), _count + 1);
        }

        public void StopAll() { }
        public void Dispose() { }
    }
}
