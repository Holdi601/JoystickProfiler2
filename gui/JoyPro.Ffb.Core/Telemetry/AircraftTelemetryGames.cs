using System.Globalization;

namespace JoyPro.Ffb.Core.Telemetry;

/// <summary>The normalised model for Falcon BMS, Microsoft Flight Simulator, X-Plane and Elite Dangerous (DCS, IL-2 and
/// War Thunder: AircraftTelemetry.cs).</summary>
public sealed partial class AircraftTelemetryDeriver
{
    /// <summary>The deriver of a game (ids of <see cref="Host.TelemetryGame"/>).</summary>
    public static AircraftTelemetryDeriver For(string gameId) => gameId switch
    {
        Host.TelemetryGame.Dcs => ForDcs(),
        Host.TelemetryGame.WarThunder => ForWarThunder(),
        Host.TelemetryGame.Il2 or Host.TelemetryGame.Il2Korea => ForIl2(),
        Host.TelemetryGame.Bms => ForBms(),
        Host.TelemetryGame.Msfs2024 or Host.TelemetryGame.Msfs2020 => ForMsfs(),
        Host.TelemetryGame.XPlane12 or Host.TelemetryGame.XPlane11 => ForXPlane(),
        Host.TelemetryGame.Elite => ForElite(),
        _ => throw new ArgumentException("No force feedback model for '" + gameId + "'.", nameof(gameId))
    };

    private static string Nth(string key, int n) => key + "_" + n.ToString(CultureInfo.InvariantCulture);

    /// <summary>Falcon BMS: the shared memory (<see cref="Bms.BmsTelemetrySource"/>).</summary>
    public static AircraftTelemetryDeriver ForBms() => new("Falcon BMS", facts => (raw, ac) =>
    {
        Copy(raw, ac, "bms.air.kias", AircraftTelemetry.Ias, Kt);
        Copy(raw, ac, "bms.air.vt", AircraftTelemetry.Tas, 0.3048);
        Copy(raw, ac, "bms.air.mach", AircraftTelemetry.Mach);
        Copy(raw, ac, "bms.air.alpha", AircraftTelemetry.Aoa);
        Copy(raw, ac, "bms.air.beta", AircraftTelemetry.Aos);
        Copy(raw, ac, "bms.air.gs", AircraftTelemetry.G);
        Copy(raw, ac, "bms.vel.down", AircraftTelemetry.VerticalSpeed, -0.3048);
        Copy(raw, ac, "bms.pos.z", AircraftTelemetry.Altitude, -0.3048);
        Copy(raw, ac, "bms.gear.pos", AircraftTelemetry.Gear);
        Copy(raw, ac, "bms.gear.speedbrake", AircraftTelemetry.SpeedBrake);
        Copy(raw, ac, "bms.eng.rpm", AircraftTelemetry.Rpm, 0.01);
        // The F-16's trims move the flight controls, not the stick: "trim" is off for BMS unless the user wants it.
        Copy(raw, ac, "bms.trim.pitch", AircraftTelemetry.TrimPitch, 2);
        Copy(raw, ac, "bms.trim.roll", AircraftTelemetry.TrimRoll, 2);
        Copy(raw, ac, "bms.trim.yaw", AircraftTelemetry.TrimYaw, 2);
        Copy(raw, ac, "bms.light.autopilot_on", AircraftTelemetry.ApOn);
        if (raw.TryGetValue("bms.surf.tef", out var tef))
            ac[AircraftTelemetry.Flaps] = Math.Clamp(tef / 20, 0, 1);
        if (raw.TryGetValue("bms.light3.on_ground", out var wow) | raw.TryGetValue("bms.light.on_ground", out var ground))
            ac[AircraftTelemetry.OnGround] = wow > 0.5 || ground > 0.5 ? 1 : 0;
        if (raw.TryGetValue("bms.vel.north", out var north) && raw.TryGetValue("bms.vel.east", out var east))
            ac[AircraftTelemetry.GroundSpeed] = Math.Sqrt(north * north + east * east) * 0.3048;
        facts.Bump = raw.TryGetValue("bms.gear.bump", out var bump) ? bump : -1;
        // The nozzle opens again above military power: afterburner.
        var rpm = raw.GetValueOrDefault("bms.eng.rpm");
        ac[AircraftTelemetry.Afterburner] = rpm > 92 ? Ramp(raw.GetValueOrDefault("bms.eng.nozzle"), 25, 90) : 0;
        if (raw.TryGetValue("bms.hyd.pressure_a", out var a) && raw.TryGetValue("bms.hyd.pressure_b", out var b))
            ac[AircraftTelemetry.Hydraulics] = rpm > 60 && a < 1000 && b < 1000 ? 1 : 0;
    });

    /// <summary>Microsoft Flight Simulator 2020 / 2024 through SimConnect (<see cref="Msfs.MsfsTelemetrySource"/>).</summary>
    public static AircraftTelemetryDeriver ForMsfs() => new("Microsoft Flight Simulator", facts => (raw, ac) =>
    {
        Copy(raw, ac, "msfs.airspeed_indicated", AircraftTelemetry.Ias, Kt);
        Copy(raw, ac, "msfs.airspeed_true", AircraftTelemetry.Tas, Kt);
        Copy(raw, ac, "msfs.airspeed_mach", AircraftTelemetry.Mach);
        Copy(raw, ac, "msfs.incidence_alpha", AircraftTelemetry.Aoa);
        Copy(raw, ac, "msfs.incidence_beta", AircraftTelemetry.Aos);
        Copy(raw, ac, "msfs.g_force", AircraftTelemetry.G);
        Copy(raw, ac, "msfs.acceleration_body_x", AircraftTelemetry.SideG, 0.3048 / Gravity);
        Copy(raw, ac, "msfs.vertical_speed", AircraftTelemetry.VerticalSpeed, FeetPerMinute);
        Copy(raw, ac, "msfs.plane_alt_above_ground", AircraftTelemetry.Agl, 0.3048);
        Copy(raw, ac, "msfs.plane_altitude", AircraftTelemetry.Altitude, 0.3048);
        Copy(raw, ac, "msfs.gear_total_pct_extended", AircraftTelemetry.Gear, 0.01);
        Copy(raw, ac, "msfs.trailing_edge_flaps_left_percent", AircraftTelemetry.Flaps, 0.01);
        Copy(raw, ac, "msfs.spoilers_left_position", AircraftTelemetry.SpeedBrake, 0.01);
        Copy(raw, ac, "msfs.sim_on_ground", AircraftTelemetry.OnGround);
        Copy(raw, ac, "msfs.ground_velocity", AircraftTelemetry.GroundSpeed, Kt);
        Copy(raw, ac, "msfs.stall_warning", AircraftTelemetry.StallWarning);
        Copy(raw, ac, "msfs.elevator_trim_pct", AircraftTelemetry.TrimPitch);
        Copy(raw, ac, "msfs.aileron_trim_pct", AircraftTelemetry.TrimRoll);
        Copy(raw, ac, "msfs.rudder_trim_pct", AircraftTelemetry.TrimYaw);
        // SimConnect's body axes: x to the right, z forward; a positive turn about x puts the nose down, about z rolls left.
        Copy(raw, ac, "msfs.rotation_velocity_body_x", AircraftTelemetry.PitchRate, -1);
        Copy(raw, ac, "msfs.rotation_velocity_body_z", AircraftTelemetry.RollRate, -1);
        Copy(raw, ac, "msfs.velocity_body_z", AircraftTelemetry.SpeedForward, 0.3048);
        Copy(raw, ac, "msfs.velocity_body_x", AircraftTelemetry.SpeedRight, 0.3048);
        Copy(raw, ac, "msfs.simulation_rate", AircraftTelemetry.SimRate);
        Copy(raw, ac, "msfs.autopilot_master", AircraftTelemetry.ApOn);
        Copy(raw, ac, "msfs.elevator_position", AircraftTelemetry.ApPitch);
        Copy(raw, ac, "msfs.aileron_position", AircraftTelemetry.ApRoll);
        Copy(raw, ac, "msfs.collective_position", AircraftTelemetry.Collective);
        ac[AircraftTelemetry.Brake] = Math.Max(raw.GetValueOrDefault("msfs.brake_left_position"), raw.GetValueOrDefault("msfs.brake_right_position"));

        facts.Engine = !raw.TryGetValue("msfs.engine_type", out var engine) ? EngineKind.Unknown : (int)Math.Round(engine) switch
        {
            0 => EngineKind.Piston,
            1 => EngineKind.Jet,
            2 => EngineKind.None,
            3 => EngineKind.Helicopter,
            5 => EngineKind.Turboprop,
            _ => EngineKind.Unknown
        };
        var rotor = raw.GetValueOrDefault("msfs.rotor_rpm_1");
        facts.RotorRpm = rotor > 60 ? rotor : 0;
        facts.WeightKg = raw.GetValueOrDefault("msfs.total_weight") * 0.45359237;
        facts.StallAoa = Math.Abs(raw.GetValueOrDefault("msfs.stall_alpha")) is var alpha and > 5 and < 45 ? alpha : 0;
        var limit = raw.GetValueOrDefault("msfs.airspeed_barber_pole");
        var cruise = raw.GetValueOrDefault("msfs.design_speed_vc");
        facts.Vne = (limit > 30 ? limit : cruise > 30 ? cruise * 1.3 : 0) * Kt;
        facts.OverspeedWarning = raw.GetValueOrDefault("msfs.overspeed_warning") > 0.5;
        facts.Roughness = raw.TryGetValue("msfs.surface_type", out var surface) ? MsfsRoughness((int)surface) : 1;
        // Camera states of the menus, the hangar and loading; slew moves the aircraft without flying it.
        var camera = (int)raw.GetValueOrDefault("msfs.camera_state");
        facts.Calm = camera is >= 11 and <= 17 or 21 or 32 or 35 || raw.GetValueOrDefault("msfs.is_slew_active") > 0.5;

        double rpm = 0, burner = 0, reverse = 0;
        for (var n = 1; n <= 4; n++)
        {
            rpm = Math.Max(rpm, facts.Engine is EngineKind.Piston
                ? raw.GetValueOrDefault(Nth("msfs.general_eng_rpm", n)) / 2700
                : raw.GetValueOrDefault(Nth("msfs.turb_eng_n1", n)) / 100);
            burner = Math.Max(burner, raw.GetValueOrDefault(Nth("msfs.turb_eng_afterburner", n)));
            reverse = Math.Max(reverse, raw.GetValueOrDefault(Nth("msfs.turb_eng_reverse_nozzle_percent", n)) / 100);
        }

        ac[AircraftTelemetry.Rpm] = Math.Clamp(rpm, 0, 1.1);
        ac[AircraftTelemetry.Afterburner] = Math.Clamp(burner, 0, 1);
        ac[AircraftTelemetry.Reverse] = Math.Clamp(reverse, 0, 1);
    });

    /// <summary>How rough MSFS' surface types are: 1 = runway, 2 = field.</summary>
    private static double MsfsRoughness(int surface) => surface switch
    {
        0 or 4 or 9 or 17 or 23 => 1,                // concrete, asphalt, ice, bituminous, tarmac
        10 or 15 or 18 or 19 => 1.2,                 // urban, oil treated, brick, macadam
        2 or 8 or 16 or 20 => 1.4,                   // water, snow, steel mats, planks
        _ => 1.9                                     // grass, dirt, gravel, sand, coral, shale
    };

    /// <summary>X-Plane 11 / 12 over UDP (<see cref="XPlane.XPlaneTelemetrySource"/>).</summary>
    public static AircraftTelemetryDeriver ForXPlane() => new("X-Plane", facts => (raw, ac) =>
    {
        Copy(raw, ac, "xp.ias", AircraftTelemetry.Ias, Kt);
        Copy(raw, ac, "xp.tas", AircraftTelemetry.Tas);
        Copy(raw, ac, "xp.mach", AircraftTelemetry.Mach);
        Copy(raw, ac, "xp.alpha", AircraftTelemetry.Aoa);
        Copy(raw, ac, "xp.beta", AircraftTelemetry.Aos);
        Copy(raw, ac, "xp.g_nrml", AircraftTelemetry.G);
        Copy(raw, ac, "xp.g_side", AircraftTelemetry.SideG);
        Copy(raw, ac, "xp.vs", AircraftTelemetry.VerticalSpeed);
        Copy(raw, ac, "xp.agl", AircraftTelemetry.Agl);
        Copy(raw, ac, "xp.elevation", AircraftTelemetry.Altitude);
        Copy(raw, ac, "xp.flaps", AircraftTelemetry.Flaps);
        Copy(raw, ac, "xp.speedbrake", AircraftTelemetry.SpeedBrake);
        Copy(raw, ac, "xp.on_ground", AircraftTelemetry.OnGround);
        Copy(raw, ac, "xp.gs", AircraftTelemetry.GroundSpeed);
        Copy(raw, ac, "xp.stall_warning", AircraftTelemetry.StallWarning);
        Copy(raw, ac, "xp.elevator_trim", AircraftTelemetry.TrimPitch);
        Copy(raw, ac, "xp.aileron_trim", AircraftTelemetry.TrimRoll);
        Copy(raw, ac, "xp.rudder_trim", AircraftTelemetry.TrimYaw);
        Copy(raw, ac, "xp.p", AircraftTelemetry.RollRate);
        // OpenGL axes: x east, z south; psi clockwise from north.
        if (raw.TryGetValue("xp.vx", out var east) && raw.TryGetValue("xp.vz", out var south) && raw.TryGetValue("xp.psi", out var psi))
        {
            var heading = psi * Math.PI / 180;
            ac[AircraftTelemetry.SpeedForward] = -south * Math.Cos(heading) + east * Math.Sin(heading);
            ac[AircraftTelemetry.SpeedRight] = south * Math.Sin(heading) + east * Math.Cos(heading);
        }
        Copy(raw, ac, "xp.q", AircraftTelemetry.PitchRate);
        Copy(raw, ac, "xp.sim_speed", AircraftTelemetry.SimRate);
        Copy(raw, ac, "xp.ap_servos", AircraftTelemetry.ApOn);
        // The autopilot's share: what reaches the controls minus what the pilot's stick gives.
        if (raw.TryGetValue("xp.total_pitch", out var totalPitch))
            ac[AircraftTelemetry.ApPitch] = Math.Clamp(totalPitch - raw.GetValueOrDefault("xp.yoke_pitch"), -1, 1);
        if (raw.TryGetValue("xp.total_roll", out var totalRoll))
            ac[AircraftTelemetry.ApRoll] = Math.Clamp(totalRoll - raw.GetValueOrDefault("xp.yoke_roll"), -1, 1);
        ac[AircraftTelemetry.Brake] = Math.Max(Math.Max(raw.GetValueOrDefault("xp.brake_left"), raw.GetValueOrDefault("xp.brake_right")), raw.GetValueOrDefault("xp.parking_brake"));

        double gear = 0;
        var gears = 0;
        for (var n = 1; n <= 3; n++)
        {
            if (!raw.TryGetValue(Nth("xp.gear_deploy", n), out var one))
                continue;
            gear += one;
            gears++;
        }

        if (gears > 0)
            ac[AircraftTelemetry.Gear] = gear / gears;

        var heli = raw.GetValueOrDefault("xp.is_helicopter") > 0.5;
        facts.Engine = heli ? EngineKind.Helicopter : !raw.TryGetValue("xp.engine_type", out var engine) ? EngineKind.Unknown : (int)Math.Round(engine) switch
        {
            0 or 1 or 3 => EngineKind.Piston,        // carburettor, injection, electric
            2 or 8 or 9 or 10 => EngineKind.Turboprop,
            >= 4 and <= 7 => EngineKind.Jet,
            _ => EngineKind.Unknown
        };
        if (raw.TryGetValue("xp.engines", out var engines) && engines < 0.5)
            facts.Engine = EngineKind.None;
        facts.RotorRpm = heli ? raw.GetValueOrDefault("xp.prop_rpm_1") : 0;
        facts.Blades = heli ? (int)raw.GetValueOrDefault("xp.blades") : 0;
        facts.WeightKg = raw.GetValueOrDefault("xp.weight_total");
        facts.Vne = raw.GetValueOrDefault("xp.vne") is var vne and > 30 ? vne * Kt : 0;
        facts.StallAoa = raw.GetValueOrDefault("xp.stall_warn_alpha") is var alpha and > 4 and < 45 ? alpha + 3 : 0;
        facts.Roughness = (int)raw.GetValueOrDefault("xp.surface") switch
        {
            4 or 5 or 6 or 7 => 1.9,                 // grass, dirt, gravel, lake bed
            1 or 8 => 1.4,                           // water, snow
            9 or 10 => 1.2,
            _ => 1
        };
        facts.Calm = raw.GetValueOrDefault("xp.paused") > 0.5 || raw.GetValueOrDefault("xp.replay") > 0.5;
        if (heli)
            ac[AircraftTelemetry.Collective] = Math.Clamp(raw.GetValueOrDefault("xp.prop_1"), 0, 1);

        var airborne = raw.GetValueOrDefault("xp.on_ground") < 0.5;
        double rpm = 0, burner = 0, reverse = 0, rounds = 0;
        for (var n = 1; n <= 8; n++)
        {
            rounds += raw.GetValueOrDefault(Nth("xp.rounds", n));
            if (n > 4)
                continue;
            rpm = Math.Max(rpm, facts.Engine is EngineKind.Piston ? raw.GetValueOrDefault(Nth("xp.rpm", n)) / 2700 : raw.GetValueOrDefault(Nth("xp.n1", n)) / 100);
            burner = Math.Max(burner, raw.GetValueOrDefault(Nth("xp.afterburner", n)));
            reverse = Math.Max(reverse, raw.GetValueOrDefault(Nth("xp.reverser", n)));
        }

        ac[AircraftTelemetry.Rpm] = Math.Clamp(rpm, 0, 1.1);
        ac[AircraftTelemetry.Afterburner] = Math.Clamp(burner, 0, 1);
        ac[AircraftTelemetry.Reverse] = Math.Clamp(reverse, 0, 1);
        if (raw.ContainsKey("xp.rounds_1"))
            ac[AircraftTelemetry.Ammo] = rounds;
        // The unit is up to the aircraft's author and many have no hydraulics at all: lost = it was there and is gone.
        if (raw.TryGetValue("xp.hydraulics_1", out var first))
        {
            var pressure = Math.Max(first, raw.GetValueOrDefault("xp.hydraulics_2"));
            facts.FullPressure = Math.Max(facts.FullPressure, pressure);
            ac[AircraftTelemetry.Hydraulics] = facts.FullPressure > 0 && airborne && pressure < 0.1 * facts.FullPressure ? 1 : 0;
        }
    });

    /// <summary>The clock the heartbeat of an event-driven source puts into its frames (seconds; see
    /// <see cref="HeartbeatTelemetrySource"/>).</summary>
    public const string ClockKey = "ac.~clock";

    /// <summary>Elite Dangerous: Status.json says what is switched on and the journal what happens
    /// (<see cref="Elite.EliteTelemetrySource"/>). There is no flight data, so the stick gets a steady spring, the landing
    /// gear, hardpoints, landings, the frame shift drive, heat and damage.</summary>
    public static AircraftTelemetryDeriver ForElite()
    {
        var gear = new Travel(4);
        var hardpoints = new Travel(2);
        double? hull = null;
        double? shields = null;
        double hits = 0;
        return new AircraftTelemetryDeriver("Elite Dangerous", _ => (raw, ac) =>
        {
            double Flag(string name) => raw.GetValueOrDefault("ed.flag." + name) > 0.5 ? 1 : 0;
            var now = raw.GetValueOrDefault(ClockKey);
            ac.Remove(ClockKey);
            var parked = Math.Max(Flag("docked"), Flag("landed"));
            ac[AircraftTelemetry.OnGround] = parked;
            ac[AircraftTelemetry.Gear] = gear.Next(Flag("gear_down"), now);
            ac[AircraftTelemetry.Flaps] = hardpoints.Next(Math.Max(Flag("hardpoints"), Flag("cargo_scoop")), now);
            var health = raw.TryGetValue("ed.hull_health", out var h) ? h : hull ?? 1;
            var up = Flag("shields_up");
            if (hull is { } had && health < had - 1e-4)
                hits++;
            if (shields > 0.5 && up < 0.5 && parked < 0.5)
                hits++;
            hull = health;
            shields = up;
            ac[AircraftTelemetry.Hits] = hits;
            double[] shaking =
            [
                Flag("fsd_jump"), 0.7 * Flag("fsd_charging"), 0.8 * Flag("being_interdicted"), 0.5 * Flag("overheating"), 0.15 * Flag("supercruise")
            ];
            var drive = shaking.Max();
            ac[AircraftTelemetry.EngineVibration] = drive;
            ac[AircraftTelemetry.EngineRate] = drive > 0 ? 12 + 20 * drive : 0;
        });
    }

    /// <summary>Something that is only known as "in" or "out" and takes a while to get there.</summary>
    private sealed class Travel(double seconds)
    {
        private double? _position;
        private double _time;

        public double Next(double target, double now)
        {
            if (_position is not { } at || now < _time)
            {
                _position = target;
                _time = now;
                return target;
            }

            var reach = (now - _time) / seconds;
            _time = now;
            _position = at + Math.Clamp(target - at, -reach, reach);
            return _position.Value;
        }
    }
}

/// <summary>Repeats the latest frame of a source that only speaks when something changes (Elite Dangerous writes its
/// status a few times a minute): the effects need a steady stream to move and to fade.</summary>
/// <remarks>The recorder keeps listening to the original source, so a recording holds only what the game wrote.</remarks>
public sealed class HeartbeatTelemetrySource : FrameTelemetrySource, IDisposable
{
    public const double RateHz = 25;

    private readonly FrameTelemetrySource _inner;
    private readonly Timer _timer;
    private int _busy;
    private bool _disposed;

    public HeartbeatTelemetrySource(FrameTelemetrySource inner, IFfbClock clock, bool start = true) : base(inner.Name, inner.Descriptors, clock)
    {
        _inner = inner;
        _timer = new Timer(_ => Beat(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        if (start)
            Run(true);
    }

    /// <summary>Beats only while the game runs.</summary>
    public void Run(bool on)
    {
        if (_disposed)
            return;
        var period = on ? TimeSpan.FromSeconds(1 / RateHz) : Timeout.InfiniteTimeSpan;
        _timer.Change(period, period);
    }

    /// <summary>One repetition (the timer calls it; tests do too).</summary>
    public void Beat()
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1)
            return;
        try
        {
            if (_inner.Latest is not { } frame)
            {
                if (Latest is not null)
                    Clear();
                return;
            }

            var now = Clock.Now;
            Publish(new TelemetryFrame(now, new Dictionary<string, double>(frame.Values, StringComparer.Ordinal) { [AircraftTelemetryDeriver.ClockKey] = now }));
        }
        finally
        {
            Volatile.Write(ref _busy, 0);
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _timer.Dispose();
    }
}
