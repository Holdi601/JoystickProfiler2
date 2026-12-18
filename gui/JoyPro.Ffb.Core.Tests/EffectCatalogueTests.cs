using JoyPro.Ffb.Core.Graph;
using JoyPro.Ffb.Core.Host;
using JoyPro.Ffb.Core.Input;
using JoyPro.Ffb.Core.Output;
using JoyPro.Ffb.Core.Runtime;
using JoyPro.Ffb.Core.Telemetry;
using Xunit;

namespace JoyPro.Ffb.Core.Tests;

/// <summary>The effect list, the built-in graph's effects, and what keeps the forces in check.</summary>
public class EffectCatalogueTests
{
    private static readonly FfbDeviceSettings Full = new(1, 1);

    public static TheoryData<string> Effects() => [.. FfbEffectNames.Catalogue.Select(e => e.Name)];

    private static List<FfbEffectCommand> Play(string effect, double strength, FfbDeviceSettings? device = null, double seconds = FfbEffectDemo.RoundSeconds)
    {
        var clock = new ManualClock();
        var backend = new MockFfbBackend();
        var all = new List<FfbEffectCommand>();
        using var demo = new FfbEffectDemo(effect, strength, device ?? Full, backend, clock);
        for (var i = 0; i < seconds * 50; i++)
        {
            demo.Tick();
            all.AddRange(backend.LastCommands);
            clock.Advance(0.02);
        }

        return all;
    }

    [Theory]
    [MemberData(nameof(Effects))]
    public void EveryEffect_PlaysAlone_AndIsSilentWhenOff(string effect)
    {
        var info = FfbEffectNames.Find(effect)!;
        Assert.NotEmpty(info.Description);
        var own = info.Adjustment ? FfbEffectNames.Spring : effect;
        var played = Play(effect, 1);
        Assert.Contains(played, c => c.Tag == own && c.PeakForce > 0.005);
        Assert.DoesNotContain(played, c => c.Tag != own && c.Tag != FfbCentring.Tag);
        if (!info.Adjustment)
            Assert.DoesNotContain(Play(effect, 0), c => c.Tag == effect);
    }

    [Fact]
    public void Adjustments_ChangeTheCentringSpring()
    {
        double Stiffness(string effect, double strength, FfbAxis axis) =>
            Play(effect, strength).Where(c => c.Tag == FfbEffectNames.Spring && c.Axis == axis).Select(c => c.Coefficient).DefaultIfEmpty(0).Max();
        Assert.Equal(2, Stiffness(FfbEffectNames.SpringPitch, 1, FfbAxis.Y) / Stiffness(FfbEffectNames.SpringPitch, 0.5, FfbAxis.Y), 6);
        Assert.Equal(Stiffness(FfbEffectNames.SpringPitch, 1, FfbAxis.X), Stiffness(FfbEffectNames.SpringPitch, 0.5, FfbAxis.X), 6);
        Assert.True(Stiffness(FfbEffectNames.SpringFloor, 1, FfbAxis.X) > 0.2);
        Assert.True(Stiffness(FfbEffectNames.GSpring, 1, FfbAxis.Y) > 2 * Stiffness(FfbEffectNames.GSpring, 0, FfbAxis.Y));
        Assert.Contains(Play(FfbEffectNames.DeadBand, 1), c => Math.Abs(c.DeadBand - FfbRuntime.DeadBandAtFull) < 1e-9);
        Assert.True(Play(FfbEffectNames.Trim, 1).Max(c => Math.Abs(c.Centre)) > 0.2);
        Assert.Equal(0, Play(FfbEffectNames.Trim, 0).Max(c => Math.Abs(c.Centre)), 9);
        Assert.True(Play(FfbEffectNames.Autopilot, 1).Where(c => c.Axis == FfbAxis.X).Max(c => Math.Abs(c.Centre)) > 0.3);
    }

    [Fact]
    public void Defaults_TrimFollowsOnlyInWarThunder_AndTheUsersChoiceWins()
    {
        var config = new TelemetryFfbConfig();
        Assert.Equal(1, config.EffectScales(TelemetryGame.WarThunder, null)[FfbEffectNames.Trim]);
        Assert.Equal(0, config.EffectScales(TelemetryGame.Msfs2024, null)[FfbEffectNames.Trim]);
        Assert.Equal(0, config.EffectScales(TelemetryGame.Dcs, null)[FfbEffectNames.EndStop]);
        var game = config.Games[TelemetryGame.Dcs] = new GameFfbSettings();
        game.Effects[FfbEffectNames.EndStop] = new EffectSetting { Strength = 0.7 };
        game.Aircraft["UH-1H"] = new AircraftFfbSettings { Feel = "helicopter" };
        Assert.Equal(0.7, config.EffectScales(TelemetryGame.Dcs, null)[FfbEffectNames.EndStop]);
        Assert.Equal(ControlFeel.Helicopter, config.FeelFor(TelemetryGame.Dcs, "UH-1H"));
        Assert.Null(config.FeelFor(TelemetryGame.Dcs, "F-16C_50"));
    }

    [Fact]
    public void Config_KeepsTheNewSettings()
    {
        var config = new TelemetryFfbConfig { MaxVibration = 0.3, SoftStartSeconds = 2, SafetyStop = false, PauseDevice = "Stick {x}", PauseButton = "JOY_BTN5" };
        const string device = "{01234567-89AB-CDEF-0123-456789ABCDEF}";
        config.Devices[device] = new DeviceFfbSettings { InvertY = true, SwapAxes = true, MinForce = 0.08 };
        config.Games[TelemetryGame.Elite] = new GameFfbSettings();
        config.Games[TelemetryGame.Elite].Aircraft["Cobra"] = new AircraftFfbSettings { Feel = "cable" };
        var back = TelemetryFfbConfig.Parse(config.ToJson());
        Assert.Equal(config.ToJson(), back.ToJson());
        Assert.True(back.DeviceFor(device).SwapAxes);
        Assert.Equal(0.08, back.DeviceFor(device).MinForce, 9);
        Assert.Equal((0.3, 2, false, "JOY_BTN5"), (back.MaxVibration, back.SoftStartSeconds, back.SafetyStop, back.PauseButton));
        // A file of an older version: the defaults.
        var old = TelemetryFfbConfig.Parse("{\"enabled\":true}");
        Assert.Equal((1, TelemetryFfbConfig.DefaultSoftStart, true, ""), (old.MaxVibration, old.SoftStartSeconds, old.SafetyStop, old.PauseButton));
    }

    [Fact]
    public void EverythingAtOnce_StaysWithinTheCap_WithAtMostFiveVibrationsPerAxis()
    {
        var values = new Dictionary<string, double>();
        foreach (var descriptor in AircraftTelemetry.Descriptors)
            values[descriptor.Key] = descriptor.Max;
        values[AircraftTelemetry.Calm] = 0;
        var rig = new Rig(values, new FfbDeviceSettings(1, 0.6)) { Scales = FfbEffectNames.Catalogue.ToDictionary(e => e.Name, _ => 2.0) };
        var most = 0.0;
        for (var i = 0; i < 100; i++)
        {
            rig.Tick();
            foreach (var axis in rig.Backend.LastCommands.GroupBy(c => c.Axis))
            {
                most = Math.Max(most, axis.Sum(c => c.PeakForce));
                Assert.InRange(axis.Count(c => c.Type == FfbEffectType.Periodic), 0, 5);
            }
        }

        Assert.InRange(most, 0.5, 0.6 + 1e-9);
    }

    [Fact]
    public void VibrationCap_LeavesTheSteadyForcesAlone_AndTheMinimumForceLiftsSmallOnes()
    {
        FfbEffectCommand[] commands =
        [
            new("a", FfbAxis.X, FfbEffectType.ConstantForce, Magnitude: -0.2),
            new("a", FfbAxis.X, FfbEffectType.Periodic, Magnitude: 0.4, FrequencyHz: 10),
            new("a", FfbAxis.X, FfbEffectType.Periodic, Magnitude: 0.4, FrequencyHz: 10, Slot: 1),
            new("a", FfbAxis.X, FfbEffectType.Spring, Coefficient: 0.05, Saturation: 0.1)
        ];
        var mixed = FfbMixer.Mix(commands, _ => new FfbDeviceSettings(1, 1, VibrationCap: 0.2), 0.1);
        Assert.Equal(0.2, mixed.Where(c => c.Type == FfbEffectType.Periodic).Sum(c => c.Magnitude), 9);
        Assert.Equal(-0.2, mixed.Single(c => c.Type == FfbEffectType.ConstantForce).Magnitude, 9);
        mixed = FfbMixer.Mix(commands, _ => new FfbDeviceSettings(0.1, 1, MinForce: 0.1), 0.1);
        Assert.Equal(-(0.1 + 0.9 * 0.02), mixed.Single(c => c.Type == FfbEffectType.ConstantForce).Magnitude, 9);
        Assert.Equal(0.005, mixed.Single(c => c.Type == FfbEffectType.Spring).Coefficient, 9);
    }

    [Fact]
    public void Headroom_GivesWayAtOnce_AndComesBackSlowly()
    {
        var headroom = new FfbHeadroom();
        Assert.Equal(0.5, headroom.Next("a", FfbAxis.X, 0.5, 0), 9);
        Assert.Equal(0.65, headroom.Next("a", FfbAxis.X, 1, 0.1), 9);
        Assert.Equal(0.4, headroom.Next("a", FfbAxis.X, 0.4, 0.12), 9);
        Assert.Equal(1, headroom.Next("a", FfbAxis.X, 1, 2), 9);
    }

    [Fact]
    public void EndStop_IsFreeInsideItsDeadBand_AndReachesTheDevice()
    {
        var command = new FfbEffectCommand("mock", FfbAxis.X, FfbEffectType.Spring, Coefficient: 1, Saturation: 0.5, DeadBand: 0.85, DurationSeconds: 1);
        Assert.Equal(0.15, command.PeakForce, 9);
        Assert.Equal(8500, DirectInputLayout.Condition(command, 1).DeadBand);
        var backend = new MockFfbBackend();
        backend.Apply(0, [command]);
        backend.SetStick("mock", FfbAxis.X, 0.8);
        Assert.Equal(0, backend.ForceAt("mock", FfbAxis.X, 0.1), 9);
        backend.SetStick("mock", FfbAxis.X, 1);
        Assert.Equal(-0.15, backend.ForceAt("mock", FfbAxis.X, 0.1), 9);
    }

    // ------------------------------------------------------------------ runtime

    private sealed class Rig
    {
        public readonly ManualClock Clock = new();
        public readonly MockFfbBackend Backend = new();
        public readonly FakeFfbInputs Inputs = new();
        public readonly Dictionary<string, double> Values;
        public readonly FfbRuntime Runtime;
        private readonly FrameTelemetrySource _source;

        public Rig(Dictionary<string, double> values, FfbDeviceSettings? device = null, double softStart = 0)
        {
            Values = values;
            _source = new FrameTelemetrySource("test", [], Clock);
            Runtime = new FfbRuntime(Backend, Clock, new FfbRuntimeOptions { DefaultDevice = device ?? Full, SoftStartSeconds = softStart })
            {
                Source = _source, Inputs = Inputs, Centring = new FfbCentring(FfbCentringMode.Ensure)
            };
            Runtime.LoadGraph(FfbPresets.Flight());
            Runtime.Enabled = true;
        }

        public Dictionary<string, double> Scales { init => Runtime.EffectScales = value; }

        public void Tick(bool telemetry = true)
        {
            if (telemetry)
                _source.Publish(new TelemetryFrame(Clock.Now, Values));
            Runtime.Tick();
            Clock.Advance(0.02);
        }

        public void Stick(double x, double y)
        {
            Inputs.SetStick("", FfbAxis.X, x);
            Inputs.SetStick("", FfbAxis.Y, y);
        }

        public double Strength(string tag) => Backend.LastCommands.Where(c => c.Tag == tag).Select(c => c.PeakForce).DefaultIfEmpty(0).Max();
    }

    private static Dictionary<string, double> Cruise() => new() { [AircraftTelemetry.Feel] = 0.6, [AircraftTelemetry.G] = 9, [AircraftTelemetry.GearBuffet] = 1 };

    [Fact]
    public void SoftStart_GrowsToFull_AndCalmKeepsOnlyTheSpring()
    {
        var rig = new Rig(Cruise(), softStart: 1);
        rig.Tick();
        Assert.Equal(0, rig.Strength(FfbEffectNames.GearBuffet), 6);
        for (var i = 0; i < 25; i++)
            rig.Tick();
        Assert.InRange(rig.Strength(FfbEffectNames.GearBuffet), 0.07, 0.08);
        for (var i = 0; i < 40; i++)
            rig.Tick();
        Assert.Equal(0.15, rig.Strength(FfbEffectNames.GearBuffet), 6);
        var spring = rig.Strength(FfbEffectNames.Spring);

        rig.Values[AircraftTelemetry.Calm] = 1;
        rig.Tick();
        Assert.Equal(0, rig.Strength(FfbEffectNames.GearBuffet), 6);
        Assert.Equal(0, rig.Strength(FfbEffectNames.GForce), 6);
        Assert.Equal(spring, rig.Strength(FfbEffectNames.Spring), 6);
        rig.Values[AircraftTelemetry.Calm] = 0;
        rig.Tick();
        Assert.InRange(rig.Strength(FfbEffectNames.GearBuffet), 0, 0.01);       // begins again softly
        Assert.Equal(spring, rig.Strength(FfbEffectNames.Spring), 6);           // the spring was never gone
    }

    [Fact]
    public void SafetyStop_WhenTheStickSwingsByItself_LatchesUntilRearmed()
    {
        var rig = new Rig(Cruise());
        // A pilot: wide but slow movements never trip it.
        for (var i = 0; i < 300; i++)
        {
            rig.Stick(Math.Sin(i * 0.02 * 2 * Math.PI * 2), 0);
            rig.Tick();
        }

        Assert.Equal(FfbRuntimeState.Active, rig.Runtime.State);
        for (var i = 0; i < 150 && rig.Runtime.State == FfbRuntimeState.Active; i++)
        {
            rig.Stick(0, 0.3 * Math.Sin(i * 0.02 * 2 * Math.PI * 7));
            rig.Tick();
        }

        Assert.Equal(FfbRuntimeState.SafetyStop, rig.Runtime.State);
        Assert.Empty(rig.Backend.LastCommands);
        rig.Stick(0, 0);
        for (var i = 0; i < 100; i++)
            rig.Tick();
        Assert.Equal(FfbRuntimeState.SafetyStop, rig.Runtime.State);
        rig.Runtime.Rearm();
        rig.Tick();
        Assert.Equal(FfbRuntimeState.Active, rig.Runtime.State);
    }

    [Fact]
    public void PauseButton_FreesTheStick_AndTheNextPressBringsTheForcesBack()
    {
        var rig = new Rig(Cruise());
        rig.Runtime.PauseButton = new FfbPauseButton("", Input.FfbInputRef.Parse("JOY_BTN5"));
        rig.Tick();
        rig.Inputs.SetButton("", "JOY_BTN5", true);
        rig.Tick();
        Assert.Equal(FfbRuntimeState.Paused, rig.Runtime.State);
        for (var i = 0; i < 20; i++)
            rig.Tick();                                                          // held: no flicker
        Assert.Equal(FfbRuntimeState.Paused, rig.Runtime.State);
        Assert.Empty(rig.Backend.LastCommands);
        rig.Inputs.SetButton("", "JOY_BTN5", false);
        rig.Tick();
        rig.Inputs.SetButton("", "JOY_BTN5", true);
        rig.Tick();
        Assert.Equal(FfbRuntimeState.Active, rig.Runtime.State);
        Assert.True(rig.Runtime.Paused == false);
    }

    // ------------------------------------------------------------------ the model

    private static Dictionary<string, double> Enrich(AircraftTelemetryDeriver deriver, double t, Dictionary<string, double> raw) =>
        new(deriver.Enrich(new TelemetryFrame(t, raw)).Values);

    [Fact]
    public void EveryGame_HasAModel_ThatOnlySendsKnownKeys()
    {
        var known = AircraftTelemetry.Descriptors.Select(d => d.Key).ToHashSet();
        Assert.Equal(known.Count, AircraftTelemetry.Descriptors.Count);
        foreach (var game in TelemetryGame.All)
        {
            var values = Enrich(AircraftTelemetryDeriver.For(game.Id), 1, new Dictionary<string, double> { ["x"] = 1 });
            Assert.All(values.Keys.Where(k => k != "x"), k => Assert.Contains(k, known));
            Assert.All(values.Values, v => Assert.True(double.IsFinite(v)));
            Assert.Equal(game.Id, JoyPro.TelemetrySessions.TelemetryRecordingGames.Find(game.Id)?.Id);
        }
    }

    [Theory]
    [InlineData("F-16C_50", ControlFeel.FlyByWire)]
    [InlineData("F-104G", ControlFeel.Hydraulic)]
    [InlineData("P-51D-30-NA", ControlFeel.Cable)]
    [InlineData("Cessna Skyhawk G1000 Asobo", ControlFeel.Cable)]
    [InlineData("UH-1H", ControlFeel.Helicopter)]
    [InlineData("Ka-50_3", ControlFeel.Helicopter)]
    [InlineData("Airbus A320neo V2", ControlFeel.FlyByWire)]
    [InlineData("Boeing 737-800", ControlFeel.Hydraulic)]
    public void AircraftList_KnowsTheControlFeel(string aircraft, ControlFeel feel) => Assert.Equal(feel, AircraftFeelCatalogue.Find(aircraft)?.Feel);

    [Fact]
    public void CableControls_GrowWithTheSquareOfTheSpeed_FlyByWireStaysTheSame_AndTheUserCanChoose()
    {
        double Feel(AircraftTelemetryDeriver d, double ias) => Enrich(d, ias, new Dictionary<string, double> { ["dcs.ias"] = ias })[AircraftTelemetry.Feel];
        var mustang = AircraftTelemetryDeriver.For(TelemetryGame.Dcs);
        mustang.Aircraft = "P-51D-30-NA";
        Assert.True(Feel(mustang, 200) > 2 * Feel(mustang, 80));
        var viper = AircraftTelemetryDeriver.For(TelemetryGame.Dcs);
        viper.Aircraft = "F-16C_50";
        Assert.Equal(Feel(viper, 80), Feel(viper, 250), 9);
        viper.FeelOverride = ControlFeel.Cable;
        Assert.True(Feel(viper, 250) > Feel(viper, 80));
    }

    [Fact]
    public void Landing_ThumpsByTheSinkRate_AndTheGearKnocksWhenItLocks()
    {
        double Thump(double sink)
        {
            var d = AircraftTelemetryDeriver.For(TelemetryGame.Msfs2024);
            for (var i = 0; i < 100; i++)
                Enrich(d, i * 0.02, new Dictionary<string, double> { ["msfs.sim_on_ground"] = 0, ["msfs.airspeed_indicated"] = 70, ["msfs.vertical_speed"] = -sink / 0.00508 });
            return Enrich(d, 2, new Dictionary<string, double> { ["msfs.sim_on_ground"] = 1, ["msfs.airspeed_indicated"] = 70 })[AircraftTelemetry.Touchdown];
        }

        Assert.InRange(Thump(0.4), 0.2, 0.35);
        Assert.True(Thump(4) > 0.9);

        var gear = AircraftTelemetryDeriver.For(TelemetryGame.Dcs);
        var knocks = 0;
        for (var i = 0; i <= 200; i++)
        {
            var values = Enrich(gear, i * 0.02, new Dictionary<string, double> { ["dcs.gear"] = Math.Min(1, i / 100.0) });
            if (values[AircraftTelemetry.GearLock] > 0.99)
                knocks++;
        }

        Assert.Equal(1, knocks);
    }

    [Fact]
    public void Helicopter_FeelsTranslationalLift_AndTheVortexRing()
    {
        var huey = AircraftTelemetryDeriver.For(TelemetryGame.Dcs);
        huey.Aircraft = "UH-1H";
        Dictionary<string, double> At(double t, double ias, double vs) =>
            Enrich(huey, t, new Dictionary<string, double> { ["dcs.ias"] = ias, ["dcs.vv"] = vs, ["dcs.agl"] = 100, ["dcs.rpm_l"] = 95, ["dcs.in_air"] = 1, ["dcs.g"] = 1 });
        Assert.Equal(0, At(0, 0, 0)[AircraftTelemetry.Etl]);
        Assert.True(At(1, 10, 0)[AircraftTelemetry.Etl] > 0.9);
        Assert.True(At(2, 2, -7)[AircraftTelemetry.Vrs] > 0.9);
        Assert.Equal(0, At(3, 30, -7)[AircraftTelemetry.Vrs]);
        Assert.InRange(At(4, 0, 0)[AircraftTelemetry.RotorRate], 9, 13);       // two blades at 324 rpm
        Assert.InRange(At(5, 40, 0)[AircraftTelemetry.RotorShakeRate], 9, 13);
        Assert.True(At(6, 50, 0)[AircraftTelemetry.RotorShake] > At(7, 15, 0)[AircraftTelemetry.RotorShake]);
    }

    [Fact]
    public void Dcs_AfterburnerIsTheJumpOfTheFuelFlow_AtFullRpm()
    {
        double Burner(string aircraft, params (double Rpm, double Flow)[] steps)
        {
            var d = AircraftTelemetryDeriver.For(TelemetryGame.Dcs);
            d.Aircraft = aircraft;
            var last = 0.0;
            for (var i = 0; i < steps.Length; i++)
            {
                var v = Enrich(d, i * 0.1, new Dictionary<string, double>
                {
                    ["dcs.ias"] = 150, ["dcs.in_air"] = 1, ["dcs.rpm_l"] = steps[i].Rpm, ["dcs.fuel_flow_l"] = steps[i].Flow
                });
                last = v.GetValueOrDefault(AircraftTelemetry.Afterburner);
            }

            return last;
        }

        Assert.Equal(0, Burner("F-16C_50", (80, 0.3), (100, 0.9), (100, 0.92)));          // military power
        Assert.Equal(1, Burner("F-16C_50", (80, 0.3), (100, 0.9), (100, 2.6)));           // lit
        Assert.Equal(0, Burner("F-16C_50", (100, 0.9), (100, 2.6), (85, 0.4)));           // throttle back
        Assert.Equal(1, Burner("F-104G", (100, 1.1), (100, 3.5)));
        Assert.Equal(0, Burner("A-10C_2", (80, 0.3), (100, 0.5), (100, 1.2)));           // no afterburner at all
    }

    [Fact]
    public void Helicopter_HoverGuide_LeadsAgainstTheDrift_AndFadesInForwardFlight()
    {
        var d = AircraftTelemetryDeriver.For(TelemetryGame.Dcs);
        d.Aircraft = "UH-1H";
        Dictionary<string, double> At(double t, double north, double east, double heading) => Enrich(d, t, new Dictionary<string, double>
        {
            ["dcs.ias"] = 3, ["dcs.agl"] = 10, ["dcs.rpm_l"] = 95, ["dcs.in_air"] = 1, ["dcs.g"] = 1, ["dcs.vx"] = north, ["dcs.vz"] = east, ["dcs.heading"] = heading
        });
        Dictionary<string, double> v = [];
        for (var i = 0; i < 50; i++)
            v = At(i * 0.05, 2, 0, Math.PI / 2);         // facing east, drifting north = to the left
        Assert.InRange(v[AircraftTelemetry.SpeedRight], -2.01, -1.99);
        Assert.True(v[AircraftTelemetry.GuideRoll] > 0.4, "roll guide " + v[AircraftTelemetry.GuideRoll]);
        Assert.InRange(v[AircraftTelemetry.GuidePitch], -0.01, 0.01);
        for (var i = 50; i < 100; i++)
            v = At(i * 0.05, 30, 0, 0);
        Assert.InRange(v[AircraftTelemetry.GuidePitch], -0.01, 0.01);
    }

    [Theory]
    [InlineData("UH-1H", true)]
    [InlineData("SA342L", true)]
    [InlineData("OH-58D(R)", true)]
    [InlineData("AH-64D_BLK_II", false)]
    [InlineData("Mi-8MTV2", false)]
    [InlineData("MH-60S", false)]
    [InlineData("Bell 407GXi", true)]
    public void Skids_ScrapeOnlyOnTheGroundAndInMotion(string aircraft, bool skids)
    {
        var d = AircraftTelemetryDeriver.For(TelemetryGame.Dcs);
        d.Aircraft = aircraft;
        double At(double t, double speed, double inAir) => Enrich(d, t, new Dictionary<string, double>
        {
            ["dcs.ias"] = speed, ["dcs.gs"] = speed, ["dcs.agl"] = inAir > 0 ? 30 : 0, ["dcs.rpm_l"] = 95, ["dcs.in_air"] = inAir, ["dcs.g"] = 1
        }).GetValueOrDefault(AircraftTelemetry.SkidScrape);
        Assert.Equal(0, At(0, 0, 0));
        Assert.Equal(skids, At(1, 4, 0) > 0.5);
        Assert.Equal(0, At(2, 4, 1));
    }

    [Fact]
    public void Turbulence_IsTheGustNotThePilot()
    {
        var d = AircraftTelemetryDeriver.For(TelemetryGame.Msfs2024);
        Dictionary<string, double> At(double t, double g, double rate) => Enrich(d, t, new Dictionary<string, double>
        {
            ["msfs.sim_on_ground"] = 0, ["msfs.airspeed_indicated"] = 200, ["msfs.g_force"] = g, ["msfs.rotation_velocity_body_x"] = -rate
        });
        var t = 0.0;
        for (; t < 2; t += 0.02)
            Assert.Equal(0, At(t, 1, 0)[AircraftTelemetry.GustPitch], 9);
        Assert.NotEqual(0, At(t, 1.5, 0)[AircraftTelemetry.GustPitch]);        // a jump of half a G without a movement
        for (t += 0.02; t < 6; t += 0.02)
            At(t, 1, 0);
        var most = 0.0;
        for (var pull = 0.0; pull < 1; pull += 0.02, t += 0.02)
            most = Math.Max(most, Math.Abs(At(t, 1 + 4 * pull, 20)[AircraftTelemetry.GustPitch]));
        Assert.Equal(0, most, 6);                                              // the pilot pulls
    }

    [Fact]
    public void Elite_RepeatsItsStatus_SoTheGearTakesItsTime()
    {
        var clock = new ManualClock();
        var inner = new FrameTelemetrySource("Elite", [], clock);
        using var beat = new HeartbeatTelemetrySource(inner, clock, start: false) { Enricher = AircraftTelemetryDeriver.For(TelemetryGame.Elite) };
        beat.Beat();
        Assert.Null(beat.Latest);
        inner.Publish(new TelemetryFrame(0, new Dictionary<string, double> { ["ed.flag.gear_down"] = 0, ["ed.flag.shields_up"] = 1 }));
        beat.Beat();
        clock.Advance(0.04);
        inner.Publish(new TelemetryFrame(1, new Dictionary<string, double> { ["ed.flag.gear_down"] = 1, ["ed.flag.shields_up"] = 1 }));
        var moving = 0;
        var knocked = false;
        for (var i = 0; i < 150; i++)
        {
            beat.Beat();
            clock.Advance(0.04);
            beat.TryGet(AircraftTelemetry.GearMoving, out var m);
            beat.TryGet(AircraftTelemetry.GearLock, out var lockNow);
            moving += m > 0.5 ? 1 : 0;
            knocked |= lockNow > 0.5;
        }

        Assert.InRange(moving, 80, 120);                                       // about four seconds
        Assert.True(knocked);
        Assert.False(beat.TryGet(AircraftTelemetryDeriver.ClockKey, out _));
    }
}
