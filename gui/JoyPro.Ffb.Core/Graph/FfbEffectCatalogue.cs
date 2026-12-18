namespace JoyPro.Ffb.Core.Graph;

/// <summary>One entry of the effect list: what the user switches and sets the strength of.</summary>
/// <param name="Group">The heading it is listed under.</param>
/// <param name="Default">On when the user has not decided (<see cref="FfbEffectNames.IsOnByDefault"/> knows the exceptions per game).</param>
/// <param name="Description">What the hand feels, in one sentence.</param>
/// <param name="Adjustment">It has no force of its own: it changes another effect (the centring spring).</param>
public sealed record FfbEffectInfo(string Name, string Title, string Group, bool Default, string Description, bool Adjustment = false);

/// <summary>The effect names of the built-in graph; the per-game switches and strengths refer to them.</summary>
/// <remarks>The engine CLI (engine/EngineFfbTelemetry.cs) keeps the same list for its validation; a test compares both.</remarks>
public static class FfbEffectNames
{
    // Stick feel
    public const string Spring = "spring";
    public const string SpringPitch = "springpitch";
    public const string SpringRoll = "springroll";
    public const string SpringFloor = "springfloor";
    public const string DeadBand = "deadband";
    public const string CentreCam = "centrecam";
    public const string EndStop = "endstop";
    public const string Damper = "damper";
    public const string Friction = "friction";
    public const string Inertia = "inertia";
    public const string RateDamping = "ratedamping";
    public const string GForce = "gforce";
    public const string GSpring = "gspring";
    public const string StickDrop = "stickdrop";
    public const string Hydraulics = "hydraulics";

    // Trim and autopilot
    public const string Trim = "trim";
    public const string Autopilot = "apfollow";

    // Air
    public const string Buffet = "buffet";
    public const string Shaker = "shaker";
    public const string Overspeed = "overspeed";
    public const string Mach = "mach";
    public const string Turbulence = "turbulence";
    public const string Skid = "skid";
    public const string PropWash = "propwash";

    // Airframe
    public const string Gear = "gear";
    public const string GearLock = "gearlock";
    public const string GearBuffet = "gearbuffet";
    public const string Flaps = "flaps";
    public const string FlapStep = "flapstep";
    public const string FlapBuffet = "flapbuffet";
    public const string SpeedBrake = "speedbrake";
    public const string Drag = "drag";

    // Ground
    public const string Runway = "runway";
    public const string Bumps = "bumps";
    public const string Touchdown = "touchdown";
    public const string Brake = "brake";
    public const string Shimmy = "shimmy";
    public const string Accel = "accel";

    // Engine
    public const string Engine = "engine";
    public const string Afterburner = "afterburner";
    public const string Reverse = "reverse";

    // Weapons and damage
    public const string Guns = "guns";
    public const string Stores = "stores";
    public const string Hits = "hits";
    public const string Shake = "shake";

    // Helicopter
    public const string Rotor = "rotor";
    public const string RotorShake = "rotorshake";
    public const string SkidScrape = "skidscrape";
    public const string HoverGuide = "hoverguide";
    public const string Etl = "etl";
    public const string Vrs = "vrs";
    public const string BladeStall = "bladestall";
    public const string Collective = "collective";
    public const string BladeSlap = "bladeslap";
    public const string FlapBack = "flapback";

    private const string Feel = "Stick feel";
    private const string TrimGroup = "Trim and autopilot";
    private const string Air = "Air";
    private const string Airframe = "Gear, flaps and brakes";
    private const string Ground = "Ground";
    private const string EngineGroup = "Engine";
    private const string Weapons = "Weapons and damage";
    private const string Heli = "Helicopter";

    /// <summary>Every effect in the order of the list.</summary>
    public static IReadOnlyList<FfbEffectInfo> Catalogue { get; } =
    [
        new(Spring, "Centring spring: airspeed stiffening and trim", Feel, true,
            "The stick returns to its centre; how hard follows the aircraft type and the airspeed."),
        new(SpringPitch, "Spring strength, pitch only", Feel, true,
            "Makes the centring spring lighter or heavier for pulling and pushing only.", Adjustment: true),
        new(SpringRoll, "Spring strength, roll only", Feel, true,
            "Makes the centring spring lighter or heavier for left and right only.", Adjustment: true),
        new(SpringFloor, "Spring never softer than", Feel, false,
            "Keeps a minimum of the centring spring even when the aircraft stands still.", Adjustment: true),
        new(DeadBand, "Loose centre (dead zone of the spring)", Feel, false,
            "A small area around the centre without any force, like worn control cables.", Adjustment: true),
        new(CentreCam, "Centre notch", Feel, false,
            "A small notch you feel when the stick passes the centre, like in fly-by-wire jets."),
        new(EndStop, "Soft end stops", Feel, false,
            "The last part of the travel gets harder before the stick hits its mechanical end."),
        new(Damper, "Damping", Feel, true,
            "Fast stick movements meet more resistance; takes away wobbling."),
        new(Friction, "Friction", Feel, true,
            "The same resistance at any speed, more of it with cable controls."),
        new(Inertia, "Stick weight (inertia)", Feel, false,
            "The stick feels heavier to start and to stop."),
        new(RateDamping, "Resistance while the aircraft rotates", Feel, false,
            "The faster the aircraft rolls or pitches, the more the stick pushes against it."),
        new(GForce, "G-force stick weight", Feel, true,
            "Pulling G makes the stick heavy and pushes it forward."),
        new(GSpring, "G-force stiffens the spring", Feel, false,
            "Pulling G makes the centring spring harder instead of pushing the stick.", Adjustment: true),
        new(StickDrop, "Stick falls forward without airflow", Feel, false,
            "With cable controls the stick falls forward while the aircraft stands still."),
        new(Hydraulics, "Heavy stick without hydraulic pressure", Feel, true,
            "Without hydraulic pressure the stick gets stiff and slow."),

        new(Trim, "The spring centre follows the game's trim", TrimGroup, false,
            "Trimming in the game moves the point the stick returns to. The game should get its input through JoyPro's virtual joystick then, which takes this movement out again; otherwise it trims twice.", Adjustment: true),
        new(Autopilot, "The stick follows the autopilot", TrimGroup, false,
            "The stick moves with the autopilot's commands. Use it together with JoyPro's virtual joystick, which keeps this movement away from the game; your own push still gets through.", Adjustment: true),

        new(Buffet, "Stall / AoA buffet", Air, true,
            "Shaking near the stall, beginning at the angle of attack that fits the aircraft."),
        new(Shaker, "Stick shaker", Air, true,
            "The motor that warns of a stall in airliners and large jets."),
        new(Overspeed, "Overspeed buffet", Air, true,
            "Shaking above the aircraft's speed limit."),
        new(Mach, "Buffet near the speed of sound", Air, true,
            "Shaking when the air over the wing reaches the speed of sound."),
        new(Turbulence, "Turbulence", Air, true,
            "Gusts move the stick a little."),
        new(Skid, "Skid and slip", Air, true,
            "Shaking when the air comes from the side."),
        new(PropWash, "Propeller wash", Air, true,
            "Light shaking at high power and low speed."),

        new(Gear, "Gear moving rumble", Airframe, true,
            "A rumble while the landing gear moves."),
        new(GearLock, "Gear locks in place", Airframe, true,
            "A short knock when the landing gear reaches its end position."),
        new(GearBuffet, "Wheels in the airstream", Airframe, true,
            "Shaking while the landing gear is out, stronger with speed."),
        new(Flaps, "Flaps moving rumble", Airframe, true,
            "A fine vibration while the flaps move."),
        new(FlapStep, "Flaps start to move", Airframe, true,
            "A short knock with each flap step."),
        new(FlapBuffet, "Flaps in the airstream", Airframe, true,
            "Light shaking while the flaps are out, stronger with speed."),
        new(SpeedBrake, "Speed brake buffet", Airframe, true,
            "Shaking while the speed brake is out, stronger with speed."),
        new(Drag, "Pitch pull of gear, flaps and brakes", Airframe, false,
            "Gear, flaps and speed brake pull the stick forward a little."),

        new(Runway, "Runway rumble", Ground, true,
            "Rolling on the ground, stronger with speed and on grass."),
        new(Bumps, "Bumps while taxiing", Ground, true,
            "Single bumps at low speed, their rhythm follows the speed."),
        new(Touchdown, "Touchdown", Ground, true,
            "A thump at the landing, as hard as the landing was."),
        new(Brake, "Brake shudder", Ground, true,
            "Vibration while braking hard on the ground."),
        new(Shimmy, "Nose wheel shimmy", Ground, true,
            "The nose wheel of light aircraft flutters in a certain speed range."),
        new(Accel, "Catapult, arresting wire, hard braking", Ground, true,
            "Strong acceleration pushes the stick back, strong braking pushes it forward."),

        new(Engine, "Engine vibration", EngineGroup, true,
            "The engine's vibration; its frequency follows the RPM."),
        new(Afterburner, "Afterburner", EngineGroup, true,
            "A rumble while the afterburner is lit."),
        new(Reverse, "Reverse thrust", EngineGroup, true,
            "A rumble while the thrust reversers are open."),

        new(Guns, "Gun fire bursts", Weapons, true,
            "Hard pulses while the guns fire."),
        new(Stores, "Bombs, rockets and missiles", Weapons, true,
            "A jolt when something leaves the aircraft."),
        new(Hits, "Hits taken", Weapons, true,
            "A jolt when the aircraft is hit."),
        new(Shake, "Cockpit shake (IL-2)", Weapons, true,
            "The cockpit shake the game itself reports."),

        new(Rotor, "Rotor", Heli, true,
            "The beat of the rotor blades."),
        new(RotorShake, "Slow rotor shake", Heli, true,
            "The cockpit shakes twice per turn of the rotor, more the faster the helicopter flies."),
        new(SkidScrape, "Skids scrape over the ground", Heli, true,
            "A helicopter on skids slides over the ground at the landing or takeoff."),
        new(HoverGuide, "Hover guide for the cyclic", Heli, false,
            "In a hover the stick's centre moves a little against the drift: it leads your hand to the cyclic position that holds the helicopter still. A help for learning to hover.", Adjustment: true),
        new(Etl, "Translational lift", Heli, true,
            "Shaking between hover and forward flight."),
        new(Vrs, "Vortex ring state", Heli, true,
            "Shaking when a slow helicopter sinks into its own downwash."),
        new(BladeStall, "Retreating blade stall", Heli, true,
            "Shaking near the helicopter's speed limit and at high G."),
        new(Collective, "Collective pulled quickly", Heli, true,
            "The blades bite when the collective is pulled fast."),
        new(BladeSlap, "Blade slap", Heli, true,
            "The rotor beats into its own wake in a descent."),
        new(FlapBack, "Stick pushed back with speed", Heli, false,
            "The rotor tilts back with speed; you have to hold the stick forward.")
    ];

    public static IReadOnlyList<(string Name, string Title)> All { get; } = [.. Catalogue.Select(e => (e.Name, e.Title))];

    private static readonly Dictionary<string, FfbEffectInfo> ByName = Catalogue.ToDictionary(e => e.Name, StringComparer.OrdinalIgnoreCase);

    public static FfbEffectInfo? Find(string name) => ByName.GetValueOrDefault(name ?? "");

    /// <summary>Whether an effect plays in a game when the user has not decided. Trim: War Thunder moves the stick's
    /// neutral point itself; in the other games the trim already moves the control surfaces, so a moved stick would
    /// trim twice. An effect this list does not know (a graph of the user's own) is on.</summary>
    public static bool IsOnByDefault(string name, string? game) =>
        name.Equals(Trim, StringComparison.OrdinalIgnoreCase) && game is not null
            ? game.Equals(Host.TelemetryGame.WarThunder, StringComparison.OrdinalIgnoreCase)
            : Find(name)?.Default ?? true;

    /// <summary>Telemetry keys "fx.&lt;effect&gt;" read the user's strength of an effect (0 = off): the graph uses them for
    /// effects that are no force of their own (trim, following the autopilot).</summary>
    public const string KeyPrefix = "fx.";
}
