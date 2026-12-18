using JoyPro.Ffb.Core.Output;
using JoyPro.Ffb.Core.Telemetry;

namespace JoyPro.Ffb.Core.Graph;

/// <summary>Built-in graphs ("presets"): what the stick does out of the box in every supported game.</summary>
/// <remarks>
/// One flight graph on the normalised keys (<see cref="AircraftTelemetry"/>), so it works in every game; values a game
/// does not send read 0 and their effect stays silent. The levels (how strong is the stall buffet for this aircraft at
/// this angle of attack) are computed in <see cref="AircraftTelemetryDeriver"/>; the graph says what they feel like.
/// Layout: telemetry nodes left, shaping in the middle, effects right, one block per group of
/// <see cref="FfbEffectNames.Catalogue"/>. Slots of the vibrations (the strongest of a slot wins, so a stick never has to
/// play more than five at once): 0 air and rotor limits (sine), 1 airframe and bumps (sine), 2 ground and cockpit shake (triangle),
/// 3 guns (square), 4 engine, rotor and nose wheel shimmy (triangle). Constant forces: 0 G weight, 1 jolts, 2 steady pulls, 3 turbulence. Springs: 0 the centring spring,
/// 1 the centre notch, 2 the end stops. Strengths are modest on purpose: the user's global strength and the force cap
/// apply on top. The design (telemetry -> group/curve -> output with values at 0 % and 100 %) follows the user's Forza
/// haptics app.
/// </remarks>
public static class FfbPresets
{
    public const string FlightName = "Flight (built-in)";

    public static FfbGraph Flight()
    {
        var graph = new FfbGraph { Name = FlightName };
        double row = 0;
        double Next() => 40 + 120 * row++;

        // A level of the normalised model straight into a vibration; the frequency rises with it, or is a key of its own.
        void Vibration(string title, string effect, string key, int slot, double strength0, double strength1, double hz0, double hz1, string? frequencyKey = null, double upTo = 1)
        {
            var y = Next();
            var level = graph.Add(Tele(title, key, 0, upTo, 40, y));
            var sink = graph.Add(new PeriodicNode
            {
                Title = title, Effect = effect, Slot = slot, X = 1060, Y = y,
                Waveform = slot is 2 or 4 ? FfbWaveform.Triangle : FfbWaveform.Sine,
                Modulation = hz0 == hz1 ? FfbModulation.StrengthOnly : FfbModulation.StrengthAndFrequency,
                MinStrength = strength0, MaxStrength = strength1, MinFrequencyHz = hz0, MaxFrequencyHz = hz1
            });
            graph.Connect(level, "value", sink, "in");
            if (frequencyKey is null)
                return;
            var frequency = graph.Add(new TelemetryNode { Title = title + " (Hz)", Key = frequencyKey, Mode = TelemetryNormalisation.Raw, X = 40, Y = Next() });
            graph.Connect(frequency, "value", sink, "frequency");
        }

        void Push(string title, string effect, string key, int slot, FfbAxis axis, bool negative, double strength0, double strength1, double from = 0, double to = 1, bool bipolar = false)
        {
            var y = Next();
            var level = graph.Add(Tele(title, key, from, to, 40, y));
            if (bipolar)
                level.Mode = TelemetryNormalisation.Signed;
            var sink = graph.Add(new ConstantForceNode
            {
                Title = title, Effect = effect, Slot = slot, X = 1060, Y = y,
                Axis = axis, Negative = negative, Bipolar = bipolar, MinStrength = strength0, MaxStrength = strength1
            });
            graph.Connect(level, "value", sink, "in");
        }

        // ---- air
        // Airborne gate: 0 below 20 m/s, 1 above 35 m/s (the angle of attack means nothing on a parked aircraft).
        var top = Next();
        var airborne = graph.Add(Tele("Airborne (IAS)", AircraftTelemetry.Ias, 20, 35, 40, top));
        var row1 = Next();
        var aoa = graph.Add(Tele("Near the stall angle", AircraftTelemetry.Buffet, 0, 1, 40, row1));
        var aoaCurve = graph.Add(Curve("Buffet onset", 300, row1, 0.45, 0.05, 0.85, 0.6));
        var stall = graph.Add(Tele("Stall warning", AircraftTelemetry.StallWarning, 0, 1, 40, Next()));
        var warned = graph.Add(new ScaleOffsetNode { Title = "Warning only: lighter", Scale = 0.6, X = 300, Y = stall.Y });
        var buffetIn = graph.Add(new GroupNode { Title = "Buffet sources", Mode = CombineMode.Maximum, X = 560, Y = row1 });
        var buffetGate = graph.Add(new MultiplyNode { Title = "Only in the air", X = 800, Y = row1 });
        var buffet = graph.Add(new PeriodicNode
        {
            Title = "Stall buffet", Effect = FfbEffectNames.Buffet, Slot = 0, X = 1060, Y = row1,
            Waveform = FfbWaveform.Sine, Modulation = FfbModulation.StrengthAndFrequency,
            MinStrength = 0.05, MaxStrength = 0.45, MinFrequencyHz = 9, MaxFrequencyHz = 14
        });
        graph.Connect(aoa, "value", aoaCurve, "in");
        graph.Connect(aoaCurve, "out", buffetIn, "in");
        graph.Connect(stall, "value", warned, "in");
        graph.Connect(warned, "out", buffetIn, "in");
        graph.Connect(buffetIn, "out", buffetGate, "a");
        graph.Connect(airborne, "value", buffetGate, "b");
        graph.Connect(buffetGate, "out", buffet, "in");

        Vibration("Stick shaker", FfbEffectNames.Shaker, AircraftTelemetry.Shaker, 0, 0.35, 0.35, 20, 20);
        Vibration("Overspeed", FfbEffectNames.Overspeed, AircraftTelemetry.Overspeed, 0, 0.05, 0.35, 13, 18);
        Vibration("Near the speed of sound", FfbEffectNames.Mach, AircraftTelemetry.MachBuffet, 0, 0.03, 0.25, 16, 20);
        Vibration("Skid", FfbEffectNames.Skid, AircraftTelemetry.Skid, 0, 0.02, 0.18, 8, 10);
        Vibration("Propeller wash", FfbEffectNames.PropWash, AircraftTelemetry.PropWash, 0, 0.02, 0.08, 12, 12);
        Push("Turbulence up / down", FfbEffectNames.Turbulence, AircraftTelemetry.GustPitch, 3, FfbAxis.Y, false, 0, 0.15, -1, 1, bipolar: true);
        Push("Turbulence sideways", FfbEffectNames.Turbulence, AircraftTelemetry.GustRoll, 3, FfbAxis.X, false, 0, 0.15, -1, 1, bipolar: true);

        // ---- helicopter (the limits share the air slot, the rotor the engine's)
        Vibration("Translational lift", FfbEffectNames.Etl, AircraftTelemetry.Etl, 0, 0.03, 0.18, 10, 10);
        Vibration("Vortex ring state", FfbEffectNames.Vrs, AircraftTelemetry.Vrs, 0, 0.05, 0.4, 7, 5);
        Vibration("Retreating blade stall", FfbEffectNames.BladeStall, AircraftTelemetry.BladeStall, 0, 0.05, 0.35, 10, 10, AircraftTelemetry.RotorRate);
        Vibration("Blade slap", FfbEffectNames.BladeSlap, AircraftTelemetry.BladeSlap, 0, 0.02, 0.12, 12, 12, AircraftTelemetry.RotorRate);
        Vibration("Collective bite", FfbEffectNames.Collective, AircraftTelemetry.CollectiveBite, 1, 0.05, 0.2, 12, 12, AircraftTelemetry.RotorRate);
        Vibration("Rotor", FfbEffectNames.Rotor, AircraftTelemetry.Rotor, 4, 0.01, 0.06, 15, 15, AircraftTelemetry.RotorRate);
        Vibration("Slow rotor shake", FfbEffectNames.RotorShake, AircraftTelemetry.RotorShake, 2, 0.01, 0.1, 8, 8, AircraftTelemetry.RotorShakeRate);
        Vibration("Skids scrape", FfbEffectNames.SkidScrape, AircraftTelemetry.SkidScrape, 2, 0.08, 0.3, 14, 22);

        // ---- gear, flaps, brakes
        Vibration("Gear moving", FfbEffectNames.Gear, AircraftTelemetry.GearMoving, 1, 0.15, 0.15, 16, 16);
        Vibration("Flaps moving", FfbEffectNames.Flaps, AircraftTelemetry.FlapsMoving, 1, 0.1, 0.1, 22, 22);
        Vibration("Wheels in the airstream", FfbEffectNames.GearBuffet, AircraftTelemetry.GearBuffet, 1, 0.02, 0.15, 11, 11);
        Vibration("Flaps in the airstream", FfbEffectNames.FlapBuffet, AircraftTelemetry.FlapBuffet, 1, 0.02, 0.1, 14, 14);
        Push("Gear locks", FfbEffectNames.GearLock, AircraftTelemetry.GearLock, 1, FfbAxis.Y, true, 0, 0.14);
        Push("Flap step", FfbEffectNames.FlapStep, AircraftTelemetry.FlapStep, 1, FfbAxis.Y, true, 0, 0.08);
        Push("Drag", FfbEffectNames.Drag, AircraftTelemetry.Drag, 2, FfbAxis.Y, true, 0, 0.12);

        var brakeRow = Next();
        var brake = graph.Add(Tele("Speed brake out", AircraftTelemetry.SpeedBrake, 0, 1, 40, brakeRow));
        var brakeAirspeed = graph.Add(Tele("Airspeed 50..250 m/s", AircraftTelemetry.Ias, 50, 250, 40, Next()));
        var brakeLevel = graph.Add(new MultiplyNode { Title = "Brake x airspeed", X = 560, Y = brakeRow });
        var brakeBuffet = graph.Add(new PeriodicNode
        {
            Title = "Speed brake buffet", Effect = FfbEffectNames.SpeedBrake, Slot = 1, X = 1060, Y = brakeRow,
            Waveform = FfbWaveform.Sine, MinStrength = 0.03, MaxStrength = 0.2, MinFrequencyHz = 12, MaxFrequencyHz = 12
        });
        graph.Connect(brake, "value", brakeLevel, "a");
        graph.Connect(brakeAirspeed, "value", brakeLevel, "b");
        graph.Connect(brakeLevel, "out", brakeBuffet, "in");

        // ---- ground
        Vibration("Runway rumble", FfbEffectNames.Runway, AircraftTelemetry.RunwayLevel, 2, 0.04, 0.22, 8, 24);
        Vibration("Taxi bumps", FfbEffectNames.Bumps, AircraftTelemetry.Bumps, 1, 0.03, 0.2, 3, 3, AircraftTelemetry.BumpRate);
        Vibration("Brake shudder", FfbEffectNames.Brake, AircraftTelemetry.BrakeShudder, 1, 0.02, 0.18, 12, 18);
        Vibration("Nose wheel shimmy", FfbEffectNames.Shimmy, AircraftTelemetry.Shimmy, 4, 0.04, 0.16, 11, 14);
        Push("Touchdown", FfbEffectNames.Touchdown, AircraftTelemetry.Touchdown, 1, FfbAxis.Y, true, 0, 0.4);
        Push("Catapult / hard braking", FfbEffectNames.Accel, AircraftTelemetry.Accel, 2, FfbAxis.Y, false, 0, 0.25, -2, 2, bipolar: true);

        // ---- engine
        Vibration("Engine", FfbEffectNames.Engine, AircraftTelemetry.EngineVibration, 4, 0.005, 0.08, 15, 15, AircraftTelemetry.EngineRate);
        Vibration("Afterburner", FfbEffectNames.Afterburner, AircraftTelemetry.Afterburner, 4, 0.05, 0.12, 22, 30);
        Vibration("Reverse thrust", FfbEffectNames.Reverse, AircraftTelemetry.Reverse, 1, 0.03, 0.15, 14, 20);

        // ---- weapons and damage
        Vibration("Cockpit shake", FfbEffectNames.Shake, AircraftTelemetry.ShakeAmplitude, 2, 0, 0.3, 15, 15, AircraftTelemetry.ShakeFrequency);
        var gunRow = Next();
        var firing = graph.Add(Tele("Guns firing", AircraftTelemetry.Firing, 0, 1, 40, gunRow));
        var guns = graph.Add(new PeriodicNode
        {
            Title = "Gun bursts", Effect = FfbEffectNames.Guns, Slot = 3, X = 1060, Y = gunRow, Axes = FfbAxisSelection.Y,
            Waveform = FfbWaveform.Square, MinStrength = 0.35, MaxStrength = 0.35, MinFrequencyHz = 25, MaxFrequencyHz = 25,
            Pulsed = true, PulseRateHz = 12, DutyCycle = 0.45
        });
        graph.Connect(firing, "value", guns, "in");
        Push("Store released", FfbEffectNames.Stores, AircraftTelemetry.StoreRelease, 1, FfbAxis.Y, false, 0, 0.22);
        Push("Hit jolt", FfbEffectNames.Hits, AircraftTelemetry.Hit, 1, FfbAxis.X, false, 0.3, 0.3);

        // ---- stick feel: weights
        var gRow = Next();
        var g = graph.Add(Tele("G load 1.5..9", AircraftTelemetry.G, 1.5, 9, 40, gRow));
        var gSmooth = graph.Add(new LowPassNode { Title = "Smooth G", TimeConstant = 0.15, X = 300, Y = gRow });
        var weight = graph.Add(new ConstantForceNode
        {
            Title = "G stick weight", Effect = FfbEffectNames.GForce, Slot = 0, X = 1060, Y = gRow,
            Axis = FfbAxis.Y, Negative = true, MinStrength = 0, MaxStrength = 0.35
        });
        graph.Connect(g, "value", gSmooth, "in");
        graph.Connect(gSmooth, "out", weight, "in");
        Push("No airflow: stick drops", FfbEffectNames.StickDrop, AircraftTelemetry.NoAirflow, 0, FfbAxis.Y, true, 0, 0.2);
        Push("Rotor tilts back", FfbEffectNames.FlapBack, AircraftTelemetry.SpeedRatio, 2, FfbAxis.Y, false, 0, 0.2, 0.1, 1);
        // The rotor model runs in helicopters only: without a turning rotor there is nothing to tilt.
        GateLast(graph, AircraftTelemetry.Rotor, 0, 0.5, Next());
        Push("Pitch rate", FfbEffectNames.RateDamping, AircraftTelemetry.PitchRate, 2, FfbAxis.Y, true, 0, 0.2, -40, 40, bipolar: true);
        Push("Roll rate", FfbEffectNames.RateDamping, AircraftTelemetry.RollRate, 2, FfbAxis.X, true, 0, 0.2, -180, 180, bipolar: true);

        // ---- stick feel: damping, friction, inertia
        void Passive(CoefficientSinkNode node, string title, string effect, int slot, FfbNode level, double at0, double at100)
        {
            (node.Title, node.Effect, node.Slot, node.X, node.Y) = (title, effect, slot, 1060, Next());
            (node.MinCoefficient, node.MaxCoefficient) = (at0, at100);
            graph.Add(node);
            graph.Connect(level, "value", node, "in");
        }

        var always = graph.Add(new ConstantNode { Title = "Always", Value = 1, X = 40, Y = Next() });
        var cable = graph.Add(Tele("Cable controls", AircraftTelemetry.Cable, 0, 1, 40, Next()));
        var lost = graph.Add(Tele("Hydraulic pressure lost", AircraftTelemetry.Hydraulics, 0, 1, 40, Next()));
        Passive(new DamperNode(), "Damping", FfbEffectNames.Damper, 0, always, 0.06, 0.06);
        var friction = new FrictionNode { SilenceAtZero = false };
        Passive(friction, "Friction", FfbEffectNames.Friction, 0, cable, 0.02, 0.06);
        Passive(new InertiaNode(), "Stick weight", FfbEffectNames.Inertia, 0, always, 0.2, 0.2);
        Passive(new DamperNode(), "Dead hydraulics: slow", FfbEffectNames.Hydraulics, 1, lost, 0, 0.25);
        Passive(new FrictionNode(), "Dead hydraulics: stiff", FfbEffectNames.Hydraulics, 1, lost, 0, 0.2);

        // ---- the centring spring: never softer than the base, else as stiff as the aircraft's controls are now
        var springRow = Next();
        var baseStiffness = graph.Add(new ConstantNode { Title = "Base stiffness", Value = 0.2, X = 40, Y = springRow });
        var feel = graph.Add(Tele("Control stiffness", AircraftTelemetry.Feel, 0, 1, 40, Next()));
        var held = graph.Add(new GroupNode { Title = "At least the base", Mode = CombineMode.Maximum, X = 300, Y = springRow });
        var gStiff = graph.Add(new MultiplyNode { Title = "G stiffens (if switched on)", X = 300, Y = springRow + 120 });
        var stiffness = graph.Add(new GroupNode { Title = "Stiffness", Mode = CombineMode.SumClamped, X = 560, Y = springRow });
        var springY = graph.Add(new SpringNode
        {
            Title = "Pitch spring", Effect = FfbEffectNames.Spring, X = 1060, Y = springRow, Axes = FfbAxisSelection.Y,
            MinStiffness = 0, MaxStiffness = 0.5, Saturation = 0.5, CentreScale = 1
        });
        var springX = graph.Add(new SpringNode
        {
            Title = "Roll spring", Effect = FfbEffectNames.Spring, X = 1060, Y = springRow + 120, Axes = FfbAxisSelection.X,
            MinStiffness = 0, MaxStiffness = 0.5, Saturation = 0.5, CentreScale = 1
        });
        var gSwitch = graph.Add(Strength("G stiffens: strength", FfbEffectNames.GSpring, Next()));
        graph.Connect(baseStiffness, "value", held, "in");
        graph.Connect(feel, "value", held, "in");
        graph.Connect(held, "out", stiffness, "in");
        graph.Connect(gSmooth, "out", gStiff, "a");
        graph.Connect(gSwitch, "value", gStiff, "b");
        graph.Connect(gStiff, "out", stiffness, "in");
        graph.Connect(stiffness, "out", springY, "in");
        graph.Connect(stiffness, "out", springX, "in");
        var cam = graph.Add(new SpringNode
        {
            Title = "Centre notch", Effect = FfbEffectNames.CentreCam, Slot = 1, X = 1060, Y = springRow + 240,
            MinStiffness = 1, MaxStiffness = 1, Saturation = 0.05
        });
        var stops = graph.Add(new SpringNode
        {
            Title = "End stops", Effect = FfbEffectNames.EndStop, Slot = 2, X = 1060, Y = springRow + 360,
            MinStiffness = 1, MaxStiffness = 1, Saturation = 0.5, DeadBand = 0.85
        });
        graph.Connect(always, "value", cam, "in");
        graph.Connect(always, "value", stops, "in");
        row += 4;

        // ---- the spring's centre = the game's trim (half travel at full trim) + the autopilot + JoyPro's stick trim.
        // Both are off unless their effect is switched on (the strength keys read 0 then).
        var trimOn = graph.Add(Strength("Game trim: strength", FfbEffectNames.Trim, Next()));
        var pilotOn = graph.Add(Strength("Follow the autopilot: strength", FfbEffectNames.Autopilot, Next()));
        var pilotFlies = graph.Add(Tele("Autopilot flies", AircraftTelemetry.ApOn, 0, 1, 40, Next()));
        var pilot = graph.Add(new MultiplyNode { Title = "Follow now", X = 300, Y = pilotFlies.Y });
        graph.Connect(pilotOn, "value", pilot, "a");
        graph.Connect(pilotFlies, "value", pilot, "b");
        AddNode Centre(string axis, string trimKey, string pilotKey)
        {
            var y = Next();
            var trim = graph.Add(Signed("Game " + axis + " trim", trimKey, y));
            var half = graph.Add(new ScaleOffsetNode { Title = "Half travel", Scale = 0.5, X = 300, Y = y });
            var trimmed = graph.Add(new MultiplyNode { Title = "Game trim x strength", X = 560, Y = y });
            var y2 = Next();
            var command = graph.Add(Signed("Autopilot " + axis, pilotKey, y2));
            var smooth = graph.Add(new LowPassNode { Title = "Smooth autopilot", TimeConstant = 0.12, X = 300, Y = y2 });
            var followed = graph.Add(new MultiplyNode { Title = "Autopilot x strength", X = 560, Y = y2 });
            var sum = graph.Add(new AddNode { Title = "Game " + axis + " centre", X = 680, Y = y });
            graph.Connect(trim, "value", half, "in");
            graph.Connect(half, "out", trimmed, "a");
            graph.Connect(trimOn, "value", trimmed, "b");
            graph.Connect(command, "value", smooth, "in");
            graph.Connect(smooth, "out", followed, "a");
            graph.Connect(pilot, "out", followed, "b");
            graph.Connect(trimmed, "out", sum, "a");
            graph.Connect(followed, "out", sum, "b");
            return sum;
        }

        var gamePitch = Centre("pitch", AircraftTelemetry.TrimPitch, AircraftTelemetry.ApPitch);
        var gameRoll = Centre("roll", AircraftTelemetry.TrimRoll, AircraftTelemetry.ApRoll);
        // JoyPro's virtual joystick takes the game's own part of the centre out of what the game gets.
        var told = graph.Add(new GameCentreNode { Title = "For the virtual joystick", X = 1060, Y = gamePitch.Y + 120 });
        graph.Connect(gamePitch, "out", told, "pitch");
        graph.Connect(gameRoll, "out", told, "roll");
        graph.Connect(pilot, "out", told, "hold");
        // The hover guide is no trim of the game: the virtual joystick lets it through, the pilot is meant to follow it.
        var guideOn = graph.Add(Strength("Hover guide: strength", FfbEffectNames.HoverGuide, Next()));
        AddNode Guide(string axis, string key)
        {
            var y = Next();
            var guide = graph.Add(Signed("Hover guide " + axis, key, y));
            var fifth = graph.Add(new ScaleOffsetNode { Title = "A fifth of the travel", Scale = 0.2, X = 300, Y = y });
            var guided = graph.Add(new MultiplyNode { Title = "Hover guide x strength", X = 560, Y = y });
            var sum = graph.Add(new AddNode { Title = "Game " + axis + " centre + hover guide", X = 680, Y = y });
            graph.Connect(guide, "value", fifth, "in");
            graph.Connect(fifth, "out", guided, "a");
            graph.Connect(guideOn, "value", guided, "b");
            graph.Connect(guided, "out", sum, "b");
            return sum;
        }

        var guidePitch = Guide("pitch", AircraftTelemetry.GuidePitch);
        var guideRoll = Guide("roll", AircraftTelemetry.GuideRoll);
        graph.Connect(gamePitch, "out", guidePitch, "a");
        graph.Connect(gameRoll, "out", guideRoll, "a");
        AddStickTrim(graph, guidePitch, guideRoll, springY, springX, 40 + 120 * row);
        return graph;
    }

    public const string PedalsName = "Rudder pedals (built-in)";

    /// <summary>What force feedback rudder pedals do: the spring stiffens with airspeed and follows the rudder trim, and the
    /// feet feel the ground, the brakes, a slip and the airframe. One axis (X, right foot forward = positive). The
    /// effects are the ones of the stick's list, so one switch counts for both.</summary>
    public static FfbGraph Pedals()
    {
        var graph = new FfbGraph { Name = PedalsName };
        double row = 0;
        double Next() => 40 + 120 * row++;
        void Vibration(string title, string effect, string key, int slot, double strength0, double strength1, double hz0, double hz1, string? frequencyKey = null)
        {
            var y = Next();
            var level = graph.Add(Tele(title, key, 0, 1, 40, y));
            var sink = graph.Add(new PeriodicNode
            {
                Title = title, Effect = effect, Slot = slot, X = 1060, Y = y, Axes = FfbAxisSelection.X,
                Waveform = slot is 2 or 4 ? FfbWaveform.Triangle : FfbWaveform.Sine,
                Modulation = hz0 == hz1 ? FfbModulation.StrengthOnly : FfbModulation.StrengthAndFrequency,
                MinStrength = strength0, MaxStrength = strength1, MinFrequencyHz = hz0, MaxFrequencyHz = hz1
            });
            graph.Connect(level, "value", sink, "in");
            if (frequencyKey is null)
                return;
            var frequency = graph.Add(new TelemetryNode { Title = title + " (Hz)", Key = frequencyKey, Mode = TelemetryNormalisation.Raw, X = 40, Y = Next() });
            graph.Connect(frequency, "value", sink, "frequency");
        }

        Vibration("Runway rumble", FfbEffectNames.Runway, AircraftTelemetry.RunwayLevel, 2, 0.05, 0.25, 8, 24);
        Vibration("Taxi bumps", FfbEffectNames.Bumps, AircraftTelemetry.Bumps, 1, 0.04, 0.2, 3, 3, AircraftTelemetry.BumpRate);
        Vibration("Brake shudder", FfbEffectNames.Brake, AircraftTelemetry.BrakeShudder, 1, 0.05, 0.3, 12, 18);
        Vibration("Nose wheel shimmy", FfbEffectNames.Shimmy, AircraftTelemetry.Shimmy, 4, 0.06, 0.3, 11, 14);
        Vibration("Touchdown", FfbEffectNames.Touchdown, AircraftTelemetry.Touchdown, 0, 0, 0.35, 12, 12);
        Vibration("Stall buffet", FfbEffectNames.Buffet, AircraftTelemetry.Buffet, 0, 0.03, 0.3, 9, 14);
        Vibration("Skid", FfbEffectNames.Skid, AircraftTelemetry.Skid, 0, 0.03, 0.25, 8, 10);
        Vibration("Propeller wash", FfbEffectNames.PropWash, AircraftTelemetry.PropWash, 0, 0.02, 0.12, 12, 12);
        Vibration("Overspeed", FfbEffectNames.Overspeed, AircraftTelemetry.Overspeed, 0, 0.03, 0.2, 13, 18);
        Vibration("Vortex ring state", FfbEffectNames.Vrs, AircraftTelemetry.Vrs, 0, 0.04, 0.25, 7, 5);
        Vibration("Gear moving", FfbEffectNames.Gear, AircraftTelemetry.GearMoving, 1, 0.12, 0.12, 16, 16);
        Vibration("Guns", FfbEffectNames.Guns, AircraftTelemetry.Firing, 3, 0.15, 0.15, 12, 12);
        Vibration("Engine", FfbEffectNames.Engine, AircraftTelemetry.EngineVibration, 4, 0.005, 0.08, 15, 15, AircraftTelemetry.EngineRate);
        Vibration("Rotor", FfbEffectNames.Rotor, AircraftTelemetry.Rotor, 4, 0.01, 0.08, 15, 15, AircraftTelemetry.RotorRate);

        var always = graph.Add(new ConstantNode { Title = "Always", Value = 1, X = 40, Y = Next() });
        var cable = graph.Add(Tele("Cable controls", AircraftTelemetry.Cable, 0, 1, 40, Next()));
        var damper = graph.Add(new DamperNode { Title = "Damping", Effect = FfbEffectNames.Damper, Axes = FfbAxisSelection.X, MinCoefficient = 0.1, MaxCoefficient = 0.1, X = 1060, Y = Next() });
        var friction = graph.Add(new FrictionNode { Title = "Friction", Effect = FfbEffectNames.Friction, Axes = FfbAxisSelection.X, SilenceAtZero = false, MinCoefficient = 0.03, MaxCoefficient = 0.1, X = 1060, Y = Next() });
        graph.Connect(always, "value", damper, "in");
        graph.Connect(cable, "value", friction, "in");

        var springRow = Next();
        var baseStiffness = graph.Add(new ConstantNode { Title = "Base stiffness", Value = 0.25, X = 40, Y = springRow });
        var feel = graph.Add(Tele("Control stiffness", AircraftTelemetry.Feel, 0, 1, 40, Next()));
        var held = graph.Add(new GroupNode { Title = "At least the base", Mode = CombineMode.Maximum, X = 300, Y = springRow });
        var spring = graph.Add(new SpringNode
        {
            Title = "Pedal spring", Effect = FfbEffectNames.Spring, X = 1060, Y = springRow, Axes = FfbAxisSelection.X,
            MinStiffness = 0, MaxStiffness = 0.6, Saturation = 0.6, CentreScale = 1
        });
        var stops = graph.Add(new SpringNode
        {
            Title = "End stops", Effect = FfbEffectNames.EndStop, Slot = 2, X = 1060, Y = Next(), Axes = FfbAxisSelection.X,
            MinStiffness = 1, MaxStiffness = 1, Saturation = 0.5, DeadBand = 0.85
        });
        graph.Connect(baseStiffness, "value", held, "in");
        graph.Connect(feel, "value", held, "in");
        graph.Connect(held, "out", spring, "in");
        graph.Connect(always, "value", stops, "in");
        var trim = graph.Add(Signed("Rudder trim", AircraftTelemetry.TrimYaw, Next()));
        var half = graph.Add(new ScaleOffsetNode { Title = "Half travel", Scale = 0.5, X = 300, Y = trim.Y });
        var trimOn = graph.Add(Strength("Game trim: strength", FfbEffectNames.Trim, Next()));
        var trimmed = graph.Add(new MultiplyNode { Title = "Game trim x strength", X = 560, Y = trim.Y });
        var told = graph.Add(new GameCentreNode { Title = "For the virtual joystick", X = 1060, Y = trim.Y });
        graph.Connect(trim, "value", half, "in");
        graph.Connect(half, "out", trimmed, "a");
        graph.Connect(trimOn, "value", trimmed, "b");
        graph.Connect(trimmed, "out", spring, "centre");
        graph.Connect(trimmed, "out", told, "roll");
        return graph;
    }

    // Puts a "times another level" between the last sink and its input.
    private static void GateLast(FfbGraph graph, string key, double from, double to, double y)
    {
        var sink = graph.Nodes.OfType<EffectSinkNode>().Last();
        var wire = graph.Connections.Single(c => c.ToNode == sink.Id && c.ToPort == "in");
        var gate = graph.Add(Tele("Only with a turning rotor", key, from, to, 40, y));
        var times = graph.Add(new MultiplyNode { Title = "And", X = 560, Y = sink.Y });
        var source = graph.Nodes.Single(n => n.Id == wire.FromNode);
        graph.Disconnect(wire);
        graph.Connect(source, wire.FromPort, times, "a");
        graph.Connect(gate, "value", times, "b");
        graph.Connect(times, "out", sink, "in");
    }

    /// <summary>The user's strength of an effect (0 while it is off) as a value in the graph.</summary>
    private static TelemetryNode Strength(string title, string effect, double y) => new()
    {
        Title = title, Key = FfbEffectNames.KeyPrefix + effect, Minimum = 0, Maximum = 2, Mode = TelemetryNormalisation.Raw, X = 40, Y = y
    };

    private static TelemetryNode Signed(string title, string key, double y) => new()
    {
        Title = title, Key = key, Mode = TelemetryNormalisation.Signed, Minimum = -1, Maximum = 1, X = 40, Y = y
    };

    /// <summary>Titles of the trim button nodes of the built-in graph (the GUI's "assign trim buttons" looks them up).</summary>
    public static class TrimButtons
    {
        public const string Here = "Trim: to stick position";
        public const string Up = "Trim: nose down (hat up)";
        public const string Down = "Trim: nose up (hat down)";
        public const string Left = "Trim: left";
        public const string Right = "Trim: right";
        public const string Reset = "Trim: reset";

        public static IReadOnlyList<(string Title, string Port)> All { get; } =
            [(Here, "here"), (Up, "up"), (Down, "down"), (Left, "left"), (Right, "right"), (Reset, "reset")];
    }

    // The stick trim: six unassigned button nodes (assign them with "press the button now" in the editor) into a Trim
    // node, whose centre is added to the game's trim and goes into the springs' "centre".
    private static void AddStickTrim(FfbGraph graph, FfbNode gamePitch, FfbNode gameRoll, SpringNode springY, SpringNode springX, double top)
    {
        var trim = graph.Add(new TrimNode { Title = "Stick trim", X = 560, Y = top });
        var y = top;
        foreach (var (title, port) in TrimButtons.All)
        {
            var button = graph.Add(new DeviceButtonNode { Title = title, X = 300, Y = y });
            graph.Connect(button, "held", trim, port);
            y += 90;
        }

        var pitchCentre = graph.Add(new AddNode { Title = "Pitch centre (game + stick trim)", X = 800, Y = springY.Y });
        var rollCentre = graph.Add(new AddNode { Title = "Roll centre (game + stick trim)", X = 800, Y = springX.Y });
        graph.Connect(gamePitch, "out", pitchCentre, "a");
        graph.Connect(trim, "y", pitchCentre, "b");
        graph.Connect(gameRoll, "out", rollCentre, "a");
        graph.Connect(trim, "x", rollCentre, "b");
        graph.Connect(pitchCentre, "out", springY, "centre");
        graph.Connect(rollCentre, "out", springX, "centre");
    }

    private static TelemetryNode Tele(string title, string key, double min, double max, double x, double y) => new()
    {
        Title = title,
        Key = key,
        Minimum = min,
        Maximum = max,
        Mode = TelemetryNormalisation.Unsigned,
        X = x,
        Y = y
    };

    /// <summary>A curve through (0,0) and (1,1) with the two inner handles given (ease-in for onsets).</summary>
    private static CurveNode Curve(string title, double x, double y, double outX, double outY, double inX, double inY)
    {
        var node = new CurveNode { Title = title, Symmetric = false, X = x, Y = y };
        node.Curve.Nodes.Clear();
        node.Curve.Nodes.Add(new BezierNode(new CurvePoint(0, 0), new CurvePoint(0, 0), new CurvePoint(outX, outY)));
        node.Curve.Nodes.Add(new BezierNode(new CurvePoint(1, 1), new CurvePoint(inX, inY), new CurvePoint(1, 1)));
        return node;
    }
}
