namespace JoyPro.Ffb.Core.Telemetry;

/// <summary>What a game itself says about the current aircraft (MSFS and X-Plane do; 0 / Unknown = it does not).</summary>
internal sealed class AircraftFacts
{
    /// <summary>Never-exceed speed, indicated, m/s.</summary>
    public double Vne;

    public double StallAoa;
    public double WeightKg;
    public EngineKind Engine;
    public double RotorRpm;
    public int Blades;

    /// <summary>How rough the ground is: 1 = runway, 2 = field.</summary>
    public double Roughness = 1;

    /// <summary>The game's own bump intensity (BMS), or negative.</summary>
    public double Bump = -1;

    public bool OverspeedWarning;

    /// <summary>The highest hydraulic pressure seen with this aircraft (its unit differs per aircraft).</summary>
    public double FullPressure;

    /// <summary>Pause, menu, slew, fast forward: only steady forces.</summary>
    public bool Calm;
}

/// <summary>The second half of the normalised model: control feel, buffets, turbulence, ground, engine and rotor, computed
/// from the basic values over time. Everything here is JoyPro's own modelling; a value that cannot be computed from
/// what the game sends stays 0.</summary>
public sealed partial class AircraftTelemetryDeriver
{
    /// <summary>Bombs and rockets released so far, for games that count them (IL-2). Taken out again after use.</summary>
    private const string ReleasedKey = "ac.~released";

    private const double Gravity = 9.80665;
    private const double Kt = 0.514444;
    private const double FeetPerMinute = 0.00508;

    /// <summary>The stall angle used when nobody knows it (the buffet then runs from 10 to 20 degrees).</summary>
    public const double DefaultStallAoa = 20;

    /// <summary>The airspeed at which hydraulic controls reach their full stiffness, m/s.</summary>
    public const double StiffeningSpeed = 250;

    private readonly AircraftFacts _facts = new();
    private Dynamics _dynamics = new();
    private string? _aircraft;
    private AircraftFeel? _listed;
    private ControlFeel? _feelOverride;

    /// <summary>The aircraft's name (looked up in <see cref="AircraftFeelCatalogue"/>).</summary>
    public string? Aircraft
    {
        get => _aircraft;
        set
        {
            lock (_gate)
            {
                if (_aircraft == value)
                    return;
                _aircraft = value;
                _listed = AircraftFeelCatalogue.Find(value);
                _facts.FullPressure = 0;
            }
        }
    }

    /// <summary>The user's choice of the control feel for this aircraft (null = automatic).</summary>
    public ControlFeel? FeelOverride
    {
        get => _feelOverride;
        set
        {
            lock (_gate)
                _feelOverride = value;
        }
    }

    /// <summary>The list's entry for the current aircraft, or null.</summary>
    public AircraftFeel? Listed => _listed;

    private AircraftTelemetryDeriver(string game, Func<AircraftFacts, Action<IReadOnlyDictionary<string, double>, IDictionary<string, double>>> map)
    {
        Game = game;
        _map = map(_facts);
    }

    // ------------------------------------------------------------------ state over time

    private sealed class Dynamics
    {
        public double? LastTime;
        public double AirTime;
        public double LastAirTime;
        public bool WasOnGround;
        public bool GroundKnown;
        public double LastSink;
        public readonly Filter GustPitch = new(0.3);
        public readonly Filter GustRoll = new(0.3);
        public double? LastSpeed;
        public double Accel;
        public double? LastCollective;
        public double CollectiveRate;
        public double? LastGear;
        public bool GearWasMoving;
        public bool FlapsWereMoving;
        public double? LastStores;
        public double? LastReleased;
        public Pulse Touchdown;
        public Pulse GearLock;
        public Pulse FlapStep;
        public Pulse Store;
        public double MilitaryFlow;
        public double GuidePitch;
        public double GuideRoll;
    }

    /// <summary>Two high passes in a row: only quick changes come through, neither a steady value nor a steady ramp (a
    /// pilot pulling G) does.</summary>
    private sealed class Filter(double tau)
    {
        private bool _primed;
        private double _slow1;
        private double _slow2;

        public double Next(double x, double dt)
        {
            if (!_primed)
            {
                _primed = true;
                _slow1 = x;
                _slow2 = 0;
                return 0;
            }

            var k = 1 - Math.Exp(-dt / tau);
            _slow1 += (x - _slow1) * k;
            var fast = x - _slow1;
            _slow2 += (fast - _slow2) * k;
            return fast - _slow2;
        }
    }

    /// <summary>A short push that fades out.</summary>
    private struct Pulse
    {
        private double _start;
        private double _length;
        private double _strength;

        public void Fire(double t, double strength, double length) => (_start, _strength, _length) = (t, Math.Clamp(strength, 0, 1), length);

        public readonly double At(double t) => _length > 0 && t >= _start && t < _start + _length ? _strength * (1 - (t - _start) / _length) : 0;
    }

    /// <summary>0 below <paramref name="from"/>, 1 above <paramref name="to"/>, a straight line between.</summary>
    private static double Ramp(double x, double from, double to) => Math.Clamp((x - from) / (to - from), 0, 1);

    /// <summary>Rises from a to b, stays, falls from c to d.</summary>
    private static double Window(double x, double a, double b, double c, double d) => Math.Min(Ramp(x, a, b), 1 - Ramp(x, c, d));

    private static double DeadZone(double x, double dead, double full) => Math.Sign(x) * Ramp(Math.Abs(x), dead, full);

    private AircraftFeel Resolve()
    {
        var engine = _listed is { Engine: not EngineKind.Unknown } listed ? listed.Engine : _facts.Engine;
        ControlFeel feel;
        if (_feelOverride is { } chosen)
            feel = chosen;
        else if (_listed is not null)
            feel = _listed.Feel;
        else if (_facts.RotorRpm > 0 || engine == EngineKind.Helicopter)
            feel = ControlFeel.Helicopter;
        else if (Game == "IL-2")
            feel = ControlFeel.Cable;
        else if (Game is "Falcon BMS" or "Elite Dangerous")
            feel = ControlFeel.FlyByWire;
        else if (engine is EngineKind.Piston or EngineKind.Turboprop or EngineKind.None)
            feel = ControlFeel.Cable;
        else if (engine == EngineKind.Jet && _facts.WeightKg is > 0 and < 7500)
            feel = ControlFeel.Cable;
        else
            feel = ControlFeel.Hydraulic;
        if (engine == EngineKind.Unknown)
            engine = feel == ControlFeel.Helicopter ? EngineKind.Helicopter : Game == "IL-2" ? EngineKind.Piston : EngineKind.Jet;

        var heavyJet = engine == EngineKind.Jet && _facts.WeightKg > 7500;
        return new AircraftFeel(
            feel,
            _facts.Vne > 0 ? _facts.Vne : _listed?.Vne ?? 0,
            _facts.StallAoa > 0 ? _facts.StallAoa : _listed?.StallAoa ?? 0,
            _listed?.MachOnset ?? (heavyJet ? 0.84 : 0),
            _listed?.Supersonic ?? false,
            engine,
            _facts.RotorRpm > 0 ? _facts.RotorRpm : _listed?.RotorRpm ?? 0,
            _facts.Blades > 0 ? _facts.Blades : _listed?.Blades ?? 0,
            _listed?.Shaker ?? heavyJet);
    }

    private void DeriveDynamics(double t, Dictionary<string, double> v)
    {
        double Get(string key) => v.TryGetValue(key, out var value) && double.IsFinite(value) ? value : 0;
        bool Has(string key) => v.ContainsKey(key);

        var s = _dynamics;
        var dt = s.LastTime is { } last ? t - last : 0;
        s.LastTime = t;
        var step = dt is > 0 and < 1;
        var type = Resolve();
        var ias = Get(AircraftTelemetry.Ias);
        var g = Has(AircraftTelemetry.G) ? Get(AircraftTelemetry.G) : 1;
        var sink = -Get(AircraftTelemetry.VerticalSpeed);
        var speed = Math.Abs(Get(AircraftTelemetry.GroundSpeed));
        var grounded = Get(AircraftTelemetry.OnGround) > 0.5;
        var airborne = !grounded;
        var rpm = Get(AircraftTelemetry.Rpm);
        var heli = type.Feel == ControlFeel.Helicopter;

        // ---- control feel
        var limit = type.Vne > 0 ? type.Vne : type.Feel == ControlFeel.Cable ? 200 : StiffeningSpeed;
        var ratio = Math.Clamp(ias / limit, 0, 1.5);
        v[AircraftTelemetry.SpeedRatio] = ratio;
        v[AircraftTelemetry.FeelClass] = (int)type.Feel;
        v[AircraftTelemetry.Cable] = type.Feel == ControlFeel.Cable ? 1 : 0;
        v[AircraftTelemetry.Feel] = type.Feel switch
        {
            // The load on a cable grows with the dynamic pressure (speed squared).
            ControlFeel.Cable => 0.12 + 0.75 * Math.Min(1.1, ratio * ratio),
            ControlFeel.FlyByWire => 0.45,
            ControlFeel.Helicopter => 0.22,
            _ => 0.2 + 0.5 * Ramp(ias, 30, Math.Min(Math.Max(limit, 60), StiffeningSpeed))
        };
        v[AircraftTelemetry.NoAirflow] = type.Feel == ControlFeel.Cable && Has(AircraftTelemetry.Ias) ? 1 - Ramp(ias, 4, 15) : 0;
        if (type.Feel == ControlFeel.Cable || !Has(AircraftTelemetry.Hydraulics))
            v[AircraftTelemetry.Hydraulics] = 0;

        // ---- angle of attack, speed and Mach limits
        var stall = type.StallAoa > 0 ? type.StallAoa : DefaultStallAoa;
        var onset = type.StallAoa > 0 ? 0.7 * stall : 10;
        v[AircraftTelemetry.StallAoa] = stall;
        v[AircraftTelemetry.Buffet] = heli ? 0 : Ramp(Get(AircraftTelemetry.Aoa), onset, stall);
        v[AircraftTelemetry.Shaker] = type.Shaker && airborne && ias > 25 && Get(AircraftTelemetry.StallWarning) > 0.5 ? 1 : 0;
        var over = type.Vne > 0 && !heli ? Ramp(ias / type.Vne, 0.98, 1.08) : 0;
        v[AircraftTelemetry.Overspeed] = airborne ? Math.Max(over, _facts.OverspeedWarning ? 0.5 : 0) : 0;
        var mach = Get(AircraftTelemetry.Mach);
        v[AircraftTelemetry.MachBuffet] = !airborne || mach <= 0 || heli ? 0
            : type.Supersonic ? 0.35 * Window(mach, 0.94, 0.98, 1.01, 1.06)
            : type.MachOnset > 0 ? Ramp(mach, type.MachOnset, type.MachOnset + 0.07) : 0;
        v[AircraftTelemetry.Skid] = airborne && !heli ? Ramp(Math.Abs(Get(AircraftTelemetry.Aos)), 8, 20) * Ramp(ias, 20, 40) : 0;

        // ---- turbulence: quick changes of the G load, less of them while the pilot pulls or pushes hard
        double gustPitch = 0, gustRoll = 0;
        if (step)
        {
            gustPitch = s.GustPitch.Next(g, dt);
            gustRoll = s.GustRoll.Next(Get(AircraftTelemetry.SideG), dt);
        }

        s.AirTime = airborne ? s.AirTime + (step ? dt : 0) : 0;
        var quiet = s.AirTime > 1 ? 1 - Ramp(Math.Abs(Get(AircraftTelemetry.PitchRate)), 4, 14) : 0;
        v[AircraftTelemetry.GustPitch] = quiet * DeadZone(gustPitch, 0.06, 0.6);
        v[AircraftTelemetry.GustRoll] = quiet * DeadZone(gustRoll, 0.04, 0.4);

        // ---- along the flight path: catapult, arresting wire, hard braking
        if (step)
        {
            if (s.LastSpeed is { } before && Math.Abs(speed - before) / dt < 100)
                s.Accel += ((speed - before) / dt / Gravity - s.Accel) * (1 - Math.Exp(-dt / 0.15));
            s.LastSpeed = speed;
        }

        v[AircraftTelemetry.Accel] = grounded || s.AirTime < 2 ? s.Accel : 0;

        // ---- airframe
        var gear = Math.Clamp(Get(AircraftTelemetry.Gear), 0, 1);
        var flaps = Math.Clamp(Get(AircraftTelemetry.Flaps), 0, 1);
        var brakes = Math.Clamp(Get(AircraftTelemetry.SpeedBrake), 0, 1);
        var flying = airborne && !heli;
        v[AircraftTelemetry.GearBuffet] = flying ? gear * Ramp(ratio, 0.2, 0.65) : 0;
        v[AircraftTelemetry.FlapBuffet] = flying ? flaps * Ramp(ratio, 0.25, 0.7) : 0;
        v[AircraftTelemetry.Drag] = flying ? Math.Clamp((0.5 * gear + 0.4 * flaps + 0.6 * brakes) * Ramp(ratio, 0.1, 0.6), 0, 1) : 0;
        if (Has(AircraftTelemetry.Gear))
        {
            // Locked: it was moving and has just reached one of its ends.
            if (s.LastGear is { } was && s.GearWasMoving && ((gear >= 0.985 && was < 0.985) || (gear <= 0.015 && was > 0.015)))
                s.GearLock.Fire(t, 1, 0.15);
            s.LastGear = gear;
            s.GearWasMoving = Get(AircraftTelemetry.GearMoving) > 0.5;
        }

        var flapsMoving = Get(AircraftTelemetry.FlapsMoving) > 0.5;
        if (flapsMoving && !s.FlapsWereMoving)
            s.FlapStep.Fire(t, 1, 0.12);
        s.FlapsWereMoving = flapsMoving;
        v[AircraftTelemetry.GearLock] = s.GearLock.At(t);
        v[AircraftTelemetry.FlapStep] = s.FlapStep.At(t);

        // ---- ground
        if (Has(AircraftTelemetry.OnGround))
        {
            if (grounded && s.GroundKnown && !s.WasOnGround && s.LastAirTime > 1)
                s.Touchdown.Fire(t, 0.25 + 0.75 * Ramp(s.LastSink, 0.3, 4), 0.3);
            s.WasOnGround = grounded;
            s.GroundKnown = true;
        }

        if (airborne)
        {
            s.LastSink = sink;
            s.LastAirTime = s.AirTime;
        }

        v[AircraftTelemetry.Touchdown] = s.Touchdown.At(t);
        var roll = grounded ? speed : 0;
        v[AircraftTelemetry.SkidScrape] = grounded && heli && roll > 0.3 && AircraftFeelCatalogue.HasSkids(Aircraft) ? Ramp(roll, 0, 4) : 0;
        v[AircraftTelemetry.RunwayLevel] = grounded ? Math.Clamp((heli && roll > 0.5 ? 0.25 : 0) + Ramp(roll, 1, 60) * _facts.Roughness, 0, 1) : 0;
        v[AircraftTelemetry.Bumps] = !grounded ? 0
            : _facts.Bump >= 0 ? Math.Clamp(_facts.Bump, 0, 1)
            : Window(roll, 0.8, 3, 12, 22) * Math.Min(1, 0.5 * _facts.Roughness);
        v[AircraftTelemetry.BumpRate] = grounded ? Math.Clamp(roll / 3, 1, 8) : 0;
        v[AircraftTelemetry.Shimmy] = grounded && type.Feel == ControlFeel.Cable ? Window(roll, 16, 24, 34, 42) : 0;
        v[AircraftTelemetry.BrakeShudder] = grounded ? Math.Clamp(Get(AircraftTelemetry.Brake), 0, 1) * Ramp(roll, 3, 25) : 0;

        // ---- engine
        var running = rpm > 0.05;
        if (!Has(AircraftTelemetry.EngineVibration))
        {
            double level = 0, rate = 0;
            if (running)
            {
                (level, rate) = type.Engine switch
                {
                    // Rough while it starts and at idle, then once per crank turn.
                    EngineKind.Piston => (0.35 + 0.3 * rpm + 0.35 * (1 - Ramp(rpm, 0.1, 0.35)), 45 * rpm),
                    EngineKind.Turboprop => (0.3 + 0.2 * rpm, 28.0),
                    EngineKind.Jet => (0.15 + 0.2 * rpm, 14 + 24 * rpm),
                    _ => (0.0, 0.0)
                };
            }

            var through = type.Feel switch { ControlFeel.Cable => 1, ControlFeel.Hydraulic => 0.6, _ => 0.3 };
            v[AircraftTelemetry.EngineVibration] = Math.Clamp(level * through, 0, 1);
            v[AircraftTelemetry.EngineRate] = running ? Math.Clamp(rate, 5, 60) : 0;
        }

        // A game that does not say when the afterburner burns (DCS): the fuel flow at full RPM jumps to twice and more of
        // what the engine burns at military power. Military power = the lowest flow at full RPM; it follows a slow climb or
        // descent but not the jump.
        if (!Has(AircraftTelemetry.Afterburner) && Has(AircraftTelemetry.FuelFlow) && type.Engine == EngineKind.Jet && (_listed?.Supersonic ?? true))
        {
            var flow = Get(AircraftTelemetry.FuelFlow);
            var burner = 0.0;
            if (rpm >= 0.95 && flow > 0.01)
            {
                if (s.MilitaryFlow <= 0 || flow < s.MilitaryFlow)
                    s.MilitaryFlow = flow;
                else if (step && flow < 1.3 * s.MilitaryFlow)
                    s.MilitaryFlow += (flow - s.MilitaryFlow) * (1 - Math.Exp(-dt / 20));
                burner = Ramp(flow / s.MilitaryFlow, 1.45, 2);
            }

            v[AircraftTelemetry.Afterburner] = burner;
        }

        var propeller = type.Engine is EngineKind.Piston or EngineKind.Turboprop && type.Feel == ControlFeel.Cable;
        v[AircraftTelemetry.PropWash] = propeller && running ? Ramp(rpm, 0.5, 1) * (1 - Ramp(ias, 12, 35)) : 0;

        // ---- weapons: stores counted down (DCS) or releases counted up (IL-2)
        if (v.TryGetValue(AircraftTelemetry.StoresLeft, out var stores))
        {
            if (s.LastStores is { } had && had - stores is > 0 and <= 4)
                s.Store.Fire(t, 0.5 + 0.15 * (had - stores), 0.2);
            s.LastStores = stores;
        }

        if (v.Remove(ReleasedKey, out var released))
        {
            if (s.LastReleased is { } before && released - before is > 0 and <= 10)
                s.Store.Fire(t, 0.5 + 0.1 * (released - before), 0.2);
            s.LastReleased = released;
        }

        v[AircraftTelemetry.StoreRelease] = s.Store.At(t);

        // ---- helicopter
        DeriveRotor(dt, step, v, type, heli, airborne, ias, sink, g, rpm);

        if (!Has(AircraftTelemetry.ApOn))
            v[AircraftTelemetry.ApOn] = 0;
        v[AircraftTelemetry.Calm] = _facts.Calm || Get(AircraftTelemetry.SimRate) > 2 ? 1 : 0;
    }

    private static readonly string[] RotorKeys =
    [
        AircraftTelemetry.Rotor, AircraftTelemetry.RotorRate, AircraftTelemetry.CollectiveBite, AircraftTelemetry.Etl,
        AircraftTelemetry.Vrs, AircraftTelemetry.BladeStall, AircraftTelemetry.BladeSlap, AircraftTelemetry.RotorShake, AircraftTelemetry.RotorShakeRate,
        AircraftTelemetry.GuidePitch, AircraftTelemetry.GuideRoll
    ];

    private void DeriveRotor(double dt, bool step, Dictionary<string, double> v, AircraftFeel type, bool heli, bool airborne, double ias, double sink, double g, double rpm)
    {
        var s = _dynamics;
        var turning = heli && (_facts.RotorRpm > 0 ? _facts.RotorRpm > 60 : rpm > 0.3 || !v.ContainsKey(AircraftTelemetry.Rpm));
        var collective = Math.Clamp(v.GetValueOrDefault(AircraftTelemetry.Collective), 0, 1);
        if (step && v.ContainsKey(AircraftTelemetry.Collective))
        {
            if (s.LastCollective is { } before)
                s.CollectiveRate += ((collective - before) / dt - s.CollectiveRate) * (1 - Math.Exp(-dt / 0.1));
            s.LastCollective = collective;
        }

        if (!turning)
        {
            foreach (var key in RotorKeys)
                v[key] = 0;
            return;
        }

        var rotorRpm = type.RotorRpm > 0 ? type.RotorRpm : 350;
        var blades = type.Blades > 0 ? type.Blades : 3;
        var high = !v.TryGetValue(AircraftTelemetry.Agl, out var agl) || agl > 8;
        v[AircraftTelemetry.Rotor] = 0.5 + 0.5 * collective;
        v[AircraftTelemetry.RotorRate] = Math.Clamp(rotorRpm / 60 * blades, 3, 40);
        v[AircraftTelemetry.CollectiveBite] = airborne ? Ramp(s.CollectiveRate, 0.25, 1) : 0;
        v[AircraftTelemetry.Etl] = airborne ? Window(ias, 6, 9, 12, 17) : 0;
        v[AircraftTelemetry.Vrs] = airborne && high ? Ramp(sink, 2.5, 6) * (1 - Ramp(ias, 8, 14)) : 0;
        var limit = type.Vne > 0 ? type.Vne : 140 * Kt;
        v[AircraftTelemetry.BladeStall] = airborne ? Math.Max(Ramp(ias / limit, 0.88, 1.05), Ramp(g, 1.8, 2.6) * Ramp(ias / limit, 0.4, 0.8)) : 0;
        v[AircraftTelemetry.RotorShake] = airborne ? 0.2 + 0.8 * Ramp(ias / limit, 0.35, 0.95) : 0;
        v[AircraftTelemetry.RotorShakeRate] = Math.Clamp(rotorRpm / 60 * 2, 3, 20);
        v[AircraftTelemetry.BladeSlap] = airborne ? Window(ias, 15, 22, 42, 52) * Window(sink, 1, 2, 5, 8) : 0;

        // The hover guide: in a hover the stick is led a little against the drift, towards the cyclic position that holds
        // the helicopter still over the ground. It fades out above 8 m/s and near the ground.
        if (v.TryGetValue(AircraftTelemetry.SpeedForward, out var forward) && v.TryGetValue(AircraftTelemetry.SpeedRight, out var right))
        {
            var hover = airborne ? (1 - Ramp(Math.Sqrt(forward * forward + right * right), 6, 10)) * (high || !v.ContainsKey(AircraftTelemetry.Agl) ? 1 : Ramp(agl, 0.5, 2)) : 0;
            var k = step ? 1 - Math.Exp(-dt / 0.4) : 1;
            s.GuidePitch += (Math.Clamp(forward / 4, -1, 1) * hover - s.GuidePitch) * k;
            s.GuideRoll += (-Math.Clamp(right / 4, -1, 1) * hover - s.GuideRoll) * k;
            v[AircraftTelemetry.GuidePitch] = s.GuidePitch;
            v[AircraftTelemetry.GuideRoll] = s.GuideRoll;
        }
    }
}
