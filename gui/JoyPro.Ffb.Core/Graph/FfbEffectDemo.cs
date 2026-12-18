using JoyPro.Ffb.Core.Output;
using JoyPro.Ffb.Core.Runtime;
using JoyPro.Ffb.Core.Telemetry;

namespace JoyPro.Ffb.Core.Graph;

/// <summary>Something that plays on the stick without a game: one effect, or a recorded flight.</summary>
public interface IFfbPlay : IDisposable
{
    /// <summary>The next 20 ms; an error of the device is thrown here.</summary>
    void Tick();

    /// <summary>Nothing more comes.</summary>
    bool Ended { get; }
}

/// <summary>Plays one effect without a game: pretended flight values go through the built-in graph, the mixer and the
/// user's strength and force cap, so the hand feels what it will feel in flight.</summary>
public sealed class FfbEffectDemo : IFfbPlay
{
    /// <summary>One round of a demo (a level rises and falls, a jolt repeats).</summary>
    public const double RoundSeconds = 3;

    private readonly FrameTelemetrySource _source;
    private readonly FfbRuntime _runtime;
    private readonly IFfbClock _clock;
    private readonly double _start;

    public FfbEffectDemo(string effect, double strength, FfbDeviceSettings device, IFfbBackend backend, IFfbClock clock, Input.IFfbInputs? inputs = null)
    {
        var info = FfbEffectNames.Find(effect) ?? throw new FormatException("unknown effect: " + effect);
        Effect = info.Name;
        _clock = clock;
        _start = clock.Now;
        _source = new FrameTelemetrySource("Effect demo", AircraftTelemetry.Descriptors, clock);
        _runtime = new FfbRuntime(backend, clock, new FfbRuntimeOptions { TickRateHz = 50, EffectDurationSeconds = 0.3, SoftStartSeconds = 0.4 })
        {
            Source = _source, Inputs = inputs, DeviceSettingsOverride = device, EffectScales = Solo(info.Name, strength),
            Centring = new FfbCentring(FfbCentringMode.Ensure, 0.15)
        };
        _runtime.LoadGraph(FfbPresets.Flight());
        _runtime.Enabled = true;
    }

    public string Effect { get; }

    public bool Ended => false;

    public FfbRuntime Runtime => _runtime;

    /// <summary>The next 20 ms. An error of the device stops the demo and is thrown here.</summary>
    public void Tick()
    {
        var now = _clock.Now;
        _source.Publish(new TelemetryFrame(now, Values(Effect, now - _start)));
        _runtime.Tick();
        if (_runtime.State == FfbRuntimeState.Faulted)
            throw new InvalidOperationException(_runtime.LastError?.Message ?? "the device refused the effect");
        if (_runtime.State == FfbRuntimeState.SafetyStop)
            throw new InvalidOperationException("safety stop: the stick was swinging by itself");
    }

    public void Dispose() => _runtime.Enabled = false;

    /// <summary>Only this effect, with a light centring spring so the stick stays in the middle.</summary>
    public static Dictionary<string, double> Solo(string effect, double strength)
    {
        var scales = FfbEffectNames.Catalogue.ToDictionary(e => e.Name, _ => 0.0, StringComparer.OrdinalIgnoreCase);
        (scales[FfbEffectNames.SpringPitch], scales[FfbEffectNames.SpringRoll]) = (1, 1);
        if (FfbEffectNames.Find(effect) is { Adjustment: true })
            scales[FfbEffectNames.Spring] = 1;
        scales[effect] = Math.Clamp(strength, 0, 2);
        return scales;
    }

    /// <summary>The pretended "ac.*" values of an effect <paramref name="t"/> seconds after its start.</summary>
    public static Dictionary<string, double> Values(string effect, double t)
    {
        var phase = t / RoundSeconds - Math.Floor(t / RoundSeconds);
        var level = Math.Clamp(1.5 - Math.Abs(phase - 0.5) * 3, 0, 1);      // up in a third, full for a third, down in a third
        var beat = t - Math.Floor(t);
        var jolt = beat < 0.25 ? 1 - beat / 0.25 : 0;                       // once a second
        var slow = Math.Sin(2 * Math.PI * t / RoundSeconds);
        var values = new Dictionary<string, double>(StringComparer.Ordinal) { [AircraftTelemetry.Feel] = 0.2, [AircraftTelemetry.G] = 1 };
        switch (effect)
        {
            case FfbEffectNames.Spring or FfbEffectNames.SpringPitch or FfbEffectNames.SpringRoll or FfbEffectNames.DeadBand:
                values[AircraftTelemetry.Feel] = 0.7;
                break;
            case FfbEffectNames.SpringFloor:
                values[AircraftTelemetry.Feel] = 0;
                break;
            case FfbEffectNames.Friction:
                values[AircraftTelemetry.Cable] = 1;
                break;
            case FfbEffectNames.RateDamping:
                values[AircraftTelemetry.RollRate] = 180 * slow;
                break;
            case FfbEffectNames.GForce or FfbEffectNames.GSpring:
                values[AircraftTelemetry.G] = 1 + 8 * level;
                break;
            case FfbEffectNames.StickDrop:
                values[AircraftTelemetry.NoAirflow] = level;
                break;
            case FfbEffectNames.Hydraulics:
                values[AircraftTelemetry.Hydraulics] = 1;
                break;
            case FfbEffectNames.Trim:
                values[AircraftTelemetry.TrimPitch] = 0.6 * slow;
                break;
            case FfbEffectNames.Autopilot:
                values[AircraftTelemetry.ApOn] = 1;
                values[AircraftTelemetry.ApRoll] = 0.4 * slow;
                break;
            case FfbEffectNames.Buffet:
                values[AircraftTelemetry.Ias] = 100;
                values[AircraftTelemetry.Buffet] = level;
                break;
            case FfbEffectNames.Shaker:
                values[AircraftTelemetry.Shaker] = phase < 0.6 ? 1 : 0;
                break;
            case FfbEffectNames.Overspeed:
                values[AircraftTelemetry.Overspeed] = level;
                break;
            case FfbEffectNames.Mach:
                values[AircraftTelemetry.MachBuffet] = level;
                break;
            case FfbEffectNames.Turbulence:
                values[AircraftTelemetry.GustPitch] = 0.6 * Math.Sin(9 * t) * Math.Sin(3.1 * t);
                values[AircraftTelemetry.GustRoll] = 0.6 * Math.Sin(7 * t + 1) * Math.Sin(2.3 * t);
                break;
            case FfbEffectNames.Skid:
                values[AircraftTelemetry.Skid] = level;
                break;
            case FfbEffectNames.PropWash:
                values[AircraftTelemetry.PropWash] = level;
                break;
            case FfbEffectNames.Gear:
                values[AircraftTelemetry.GearMoving] = phase < 0.7 ? 1 : 0;
                break;
            case FfbEffectNames.GearLock:
                values[AircraftTelemetry.GearLock] = jolt;
                break;
            case FfbEffectNames.GearBuffet:
                values[AircraftTelemetry.GearBuffet] = level;
                break;
            case FfbEffectNames.Flaps:
                values[AircraftTelemetry.FlapsMoving] = phase < 0.7 ? 1 : 0;
                break;
            case FfbEffectNames.FlapStep:
                values[AircraftTelemetry.FlapStep] = jolt;
                break;
            case FfbEffectNames.FlapBuffet:
                values[AircraftTelemetry.FlapBuffet] = level;
                break;
            case FfbEffectNames.SpeedBrake:
                values[AircraftTelemetry.Ias] = 220;
                values[AircraftTelemetry.SpeedBrake] = level;
                break;
            case FfbEffectNames.Drag:
                values[AircraftTelemetry.Drag] = level;
                break;
            case FfbEffectNames.Runway:
                values[AircraftTelemetry.RunwayLevel] = level;
                break;
            case FfbEffectNames.Bumps:
                values[AircraftTelemetry.Bumps] = 0.8;
                values[AircraftTelemetry.BumpRate] = 1 + 5 * level;
                break;
            case FfbEffectNames.Touchdown:
                values[AircraftTelemetry.Touchdown] = jolt;
                break;
            case FfbEffectNames.Brake:
                values[AircraftTelemetry.BrakeShudder] = level;
                break;
            case FfbEffectNames.Shimmy:
                values[AircraftTelemetry.Shimmy] = level;
                break;
            case FfbEffectNames.Accel:
                values[AircraftTelemetry.Accel] = 2 * slow;
                break;
            case FfbEffectNames.Engine:
                values[AircraftTelemetry.EngineVibration] = 1;
                values[AircraftTelemetry.EngineRate] = 12 + 28 * level;
                break;
            case FfbEffectNames.Afterburner:
                values[AircraftTelemetry.Afterburner] = phase < 0.7 ? 1 : 0;
                break;
            case FfbEffectNames.Reverse:
                values[AircraftTelemetry.Reverse] = level;
                break;
            case FfbEffectNames.Guns:
                values[AircraftTelemetry.Firing] = phase < 0.4 ? 1 : 0;
                break;
            case FfbEffectNames.Stores:
                values[AircraftTelemetry.StoreRelease] = jolt;
                break;
            case FfbEffectNames.Hits:
                values[AircraftTelemetry.Hit] = beat < 0.15 ? 1 : 0;
                break;
            case FfbEffectNames.Shake:
                values[AircraftTelemetry.ShakeAmplitude] = level;
                values[AircraftTelemetry.ShakeFrequency] = 12;
                break;
            case FfbEffectNames.Rotor:
                values[AircraftTelemetry.Rotor] = 1;
                values[AircraftTelemetry.RotorRate] = 11 + 8 * level;
                break;
            case FfbEffectNames.RotorShake:
                values[AircraftTelemetry.RotorShake] = level;
                values[AircraftTelemetry.RotorShakeRate] = 10;
                break;
            case FfbEffectNames.HoverGuide:
                values[AircraftTelemetry.GuidePitch] = slow;
                values[AircraftTelemetry.GuideRoll] = -0.5 * slow;
                break;
            case FfbEffectNames.SkidScrape:
                values[AircraftTelemetry.SkidScrape] = level;
                break;
            case FfbEffectNames.Etl:
                values[AircraftTelemetry.Etl] = level;
                break;
            case FfbEffectNames.Vrs:
                values[AircraftTelemetry.Vrs] = level;
                break;
            case FfbEffectNames.BladeStall:
                values[AircraftTelemetry.BladeStall] = level;
                values[AircraftTelemetry.RotorRate] = 11;
                break;
            case FfbEffectNames.Collective:
                values[AircraftTelemetry.CollectiveBite] = jolt;
                values[AircraftTelemetry.RotorRate] = 11;
                break;
            case FfbEffectNames.BladeSlap:
                values[AircraftTelemetry.BladeSlap] = level;
                values[AircraftTelemetry.RotorRate] = 11;
                break;
            case FfbEffectNames.FlapBack:
                values[AircraftTelemetry.Rotor] = 1;
                values[AircraftTelemetry.SpeedRatio] = level;
                break;
        }

        return values;
    }
}
