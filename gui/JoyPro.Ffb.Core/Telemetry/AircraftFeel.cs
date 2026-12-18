using System.Text;

namespace JoyPro.Ffb.Core.Telemetry;

/// <summary>How an aircraft's stick feels: what the pilot's hand is connected to.</summary>
public enum ControlFeel
{
    /// <summary>Cables and rods: the air pushes back on the stick, light when slow, heavy when fast.</summary>
    Cable = 1,

    /// <summary>Hydraulic actuators with an artificial feel spring that stiffens moderately with airspeed.</summary>
    Hydraulic = 2,

    /// <summary>Fly-by-wire: the same spring at every speed.</summary>
    FlyByWire = 3,

    /// <summary>A helicopter's cyclic: a weak spring around the trimmed position, no stiffening.</summary>
    Helicopter = 4
}

public enum EngineKind
{
    Unknown,
    None,
    Piston,
    Turboprop,
    Jet,
    Helicopter
}

/// <summary>What the force feedback needs to know about an aircraft. 0 = unknown (the game or a default fills it).</summary>
/// <param name="Vne">Never-exceed speed, indicated, m/s.</param>
/// <param name="StallAoa">Angle of attack of the stall, degrees.</param>
/// <param name="MachOnset">Where compressibility buffet starts (aircraft that are not made for supersonic flight).</param>
/// <param name="Supersonic">Passes Mach 1 in normal flight: only a light tremble around Mach 1.</param>
/// <param name="RotorRpm">Main rotor RPM in flight.</param>
/// <param name="Blades">Main rotor blades.</param>
/// <param name="Shaker">Has a stick shaker.</param>
public sealed record AircraftFeel(
    ControlFeel Feel,
    double Vne = 0,
    double StallAoa = 0,
    double MachOnset = 0,
    bool Supersonic = false,
    EngineKind Engine = EngineKind.Unknown,
    double RotorRpm = 0,
    int Blades = 0,
    bool Shaker = false);

/// <summary>Known aircraft by the names the games use (DCS type names, IL-2 and War Thunder names, MSFS titles, X-Plane
/// names). Rounded public figures: they shape vibrations and spring stiffness, nothing else.</summary>
/// <remarks>A name is compared without spaces, dashes and case ("F-16C_50" -> "f16c50"); the longest matching entry wins.
/// An aircraft that is not listed gets a class from what its game tells (engine type, rotor, weight) and else from the
/// game's default; the user can set the class per aircraft.</remarks>
public static class AircraftFeelCatalogue
{
    private const double Kt = 0.514444;

    private static readonly List<(string Pattern, AircraftFeel Feel)> Entries = Build();

    public static int Count => Entries.Count;

    /// <summary>"F-16C_50" -> "f16c50", "Bf 109 G-6" -> "bf109g6".</summary>
    public static string Normalise(string? name)
    {
        var sb = new StringBuilder();
        foreach (var c in name ?? "")
        {
            if (char.IsLetterOrDigit(c))
                sb.Append(char.ToLowerInvariant(c));
        }

        return sb.ToString();
    }

    // Only asked for aircraft that are helicopters already, so short names are safe here.
    private static readonly string[] Skids =
    [
        "uh1", "ah1", "huey", "oh58", "kiowa", "oh6", "mh6", "ah6", "littlebird", "bell47", "bell206", "jetranger", "bell407", "bell505",
        "sa342", "gazelle", "alouette", "lama", "as350", "ecureuil", "h125", "h130", "ec130", "ec135", "h135", "ec145", "h145", "bo105", "bk117",
        "r22", "r44", "r66", "robinson", "cabri", "md500", "md520", "schweizer", "hughes", "cicare"
    ];

    /// <summary>A helicopter that stands on skids instead of wheels.</summary>
    public static bool HasSkids(string? helicopter)
    {
        var name = Normalise(helicopter);
        foreach (var known in Skids)
        {
            // "ah6" is the Little Bird, "ah64" the Apache on wheels: a number has to end where it ends.
            var at = name.IndexOf(known, StringComparison.Ordinal);
            var end = at + known.Length;
            if (at >= 0 && !(char.IsAsciiDigit(known[^1]) && end < name.Length && char.IsAsciiDigit(name[end])))
                return true;
        }

        return false;
    }

    /// <summary>The entry for an aircraft name, or null.</summary>
    public static AircraftFeel? Find(string? aircraft)
    {
        var name = Normalise(aircraft);
        if (name.Length == 0)
            return null;
        var starts = WordStarts(aircraft!, name.Length);
        AircraftFeel? best = null;
        var length = 0;
        foreach (var (pattern, feel) in Entries)
        {
            if (pattern.Length <= length)
                continue;
            // Short patterns ("f4", "777") only where a word starts: "Bf 109F-4" is no F-4; longer ones anywhere, so
            // "Asobo Cessna 172 Skyhawk" is found.
            var hit = pattern.Length < 4 ? AtWord(name, starts, pattern) : name.Contains(pattern, StringComparison.Ordinal);
            if (!hit)
                continue;
            best = feel;
            length = pattern.Length;
        }

        return best;
    }

    // Per character of the normalised name: 1 = a word starts here (start, after a space, '_', '/', '('),
    // 2 = after any other separator ("777-200": the 2).
    private static byte[] WordStarts(string original, int length)
    {
        var marks = new byte[length + 1];
        marks[length] = 2;
        byte next = 1;
        var i = 0;
        foreach (var c in original)
        {
            if (char.IsLetterOrDigit(c))
            {
                marks[i++] = next;
                next = 0;
            }
            else
            {
                next = c is ' ' or '_' or '/' or '(' or '\t' ? (byte)1 : Math.Max(next, (byte)2);
            }
        }

        return marks;
    }

    // At a word start, and not cut inside a number: "f4" matches "F-4E" but not "F-45".
    private static bool AtWord(string name, byte[] starts, string pattern)
    {
        for (var at = name.IndexOf(pattern, StringComparison.Ordinal); at >= 0; at = name.IndexOf(pattern, at + 1, StringComparison.Ordinal))
        {
            var end = at + pattern.Length;
            if (starts[at] == 1 && (end == name.Length || starts[end] != 0 || !char.IsDigit(name[end])))
                return true;
        }

        return false;
    }

    private static List<(string, AircraftFeel)> Build()
    {
        var list = new List<(string, AircraftFeel)>();
        void Add(AircraftFeel feel, params string[] names)
        {
            foreach (var name in names)
                list.Add((Normalise(name), feel));
        }

        AircraftFeel Fighter(ControlFeel feel, double vneKt, double stall) => new(feel, vneKt * Kt, stall, 0, true, EngineKind.Jet);
        AircraftFeel SubsonicJet(ControlFeel feel, double vneKt, double stall, double mach, bool shaker = false) =>
            new(feel, vneKt * Kt, stall, mach, false, EngineKind.Jet, Shaker: shaker);
        AircraftFeel Warbird(double vneKt, double stall, double mach = 0.72) => new(ControlFeel.Cable, vneKt * Kt, stall, mach, false, EngineKind.Piston);
        AircraftFeel Light(double vneKt, double stall = 16) => new(ControlFeel.Cable, vneKt * Kt, stall, 0, false, EngineKind.Piston);
        AircraftFeel Turboprop(double vneKt, double stall = 15, bool shaker = false) =>
            new(ControlFeel.Cable, vneKt * Kt, stall, 0, false, EngineKind.Turboprop, Shaker: shaker);
        AircraftFeel Heli(double vneKt, double rpm, int blades) =>
            new(ControlFeel.Helicopter, vneKt * Kt, 0, 0, false, EngineKind.Helicopter, rpm, blades);

        const ControlFeel Fbw = ControlFeel.FlyByWire;
        const ControlFeel Hyd = ControlFeel.Hydraulic;
        const ControlFeel Cable = ControlFeel.Cable;

        // Fly-by-wire fighters
        Add(Fighter(Fbw, 800, 25), "F-16", "F16A", "F16C");
        Add(Fighter(Fbw, 750, 35), "FA-18", "F-18", "F/A-18");
        Add(Fighter(Fbw, 800, 30), "F-22");
        Add(Fighter(Fbw, 700, 35), "F-35");
        Add(Fighter(Fbw, 800, 29), "M-2000", "Mirage 2000");
        Add(Fighter(Fbw, 750, 29), "Rafale", "Eurofighter", "Typhoon EF", "EF-2000", "Gripen", "JAS39");
        Add(Fighter(Fbw, 750, 27), "JF-17", "J-10");
        Add(Fighter(Fbw, 760, 25), "Su-34", "Su34", "Fullback");
        Add(Fighter(Hyd, 735, 20), "Jaguar", "SEPECAT");
        Add(Fighter(Fbw, 760, 28), "Su-27", "Su-30", "Su-33", "Su-35", "J-11", "J-15", "J-16");

        // Fighters and attack jets with hydraulic controls and artificial feel
        Add(Fighter(Hyd, 800, 30), "F-15");
        Add(Fighter(Hyd, 780, 24), "F-14");
        Add(Fighter(Hyd, 750, 21), "F-4", "F-4E", "F-4B", "F-4J", "F-4C", "Phantom");
        Add(Fighter(Hyd, 710, 22), "F-5", "F-5E", "F-5C", "T-38");
        Add(Fighter(Hyd, 750, 15), "F-104", "Starfighter");
        Add(Fighter(Hyd, 750, 18), "F-105");
        Add(Fighter(Hyd, 700, 18), "F-100");
        Add(Fighter(Hyd, 700, 20), "F-8E", "F-8 Crusader", "F8U");
        Add(Fighter(Hyd, 800, 20), "F-111");
        Add(Fighter(Hyd, 750, 20), "Mirage-F1", "Mirage F1", "Mirage III");
        Add(Fighter(Hyd, 740, 26), "AJS37", "JA37", "Viggen");
        Add(Fighter(Hyd, 750, 28), "MiG-29");
        Add(Fighter(Hyd, 720, 24), "MiG-21", "J-7");
        Add(Fighter(Hyd, 730, 22), "MiG-23", "MiG-27");
        Add(Fighter(Hyd, 800, 20), "MiG-25", "MiG-31");
        Add(Fighter(Hyd, 640, 20), "MiG-19", "J-6");
        Add(Fighter(Hyd, 740, 20), "Su-24", "Su-17", "Su-22", "Tornado");
        Add(SubsonicJet(Hyd, 510, 21, 0.85), "Su-25");
        Add(SubsonicJet(Hyd, 450, 20, 0.75), "A-10");
        Add(SubsonicJet(Hyd, 585, 18, 0.95), "AV8B", "AV-8", "Harrier");
        Add(SubsonicJet(Hyd, 625, 18, 0.95), "A-7", "A-7E");
        Add(SubsonicJet(Hyd, 540, 18, 0.85), "A-6", "A-6E");
        Add(SubsonicJet(Hyd, 600, 17, 0.95), "A-4", "A-4E", "Skyhawk II");
        Add(SubsonicJet(Hyd, 600, 16, 0.95), "F-86", "Sabre", "CL-13");
        Add(SubsonicJet(Hyd, 580, 18, 0.92), "MiG-17");
        Add(SubsonicJet(Cable, 560, 17, 0.88), "MiG-15");
        Add(SubsonicJet(Cable, 505, 16, 0.80), "F-80", "T-33", "P-80");
        Add(SubsonicJet(Hyd, 535, 16, 0.82), "F-84", "F9F", "Meteor");
        Add(SubsonicJet(Cable, 540, 16, 0.82), "Me 262", "He 162", "Ar 234", "Me 163");
        Add(SubsonicJet(Cable, 490, 16, 0.80), "L-39", "L-29");
        Add(SubsonicJet(Hyd, 500, 16, 0.82), "MB-339", "C-101", "Alpha Jet", "Hawk T", "T-45");
        Add(SubsonicJet(Hyd, 510, 16, 0.82), "Yak-130", "M-346");
        Add(SubsonicJet(Hyd, 380, 15, 0.80), "S-3B", "Viking S3");

        // Second World War and Korean War propeller aircraft: cables and rods
        Add(Warbird(440, 18, 0.75), "P-51", "TF-51", "F-51", "Mustang");
        Add(Warbird(435, 19, 0.73), "P-47", "Thunderbolt P47");
        Add(Warbird(390, 18, 0.68), "P-38");
        Add(Warbird(415, 18), "P-40", "P-39", "P-63", "Hurricane", "Typhoon Mk", "Tempest");
        Add(Warbird(405, 18, 0.80), "Spitfire", "Seafire");
        Add(Warbird(400, 18), "Bf 109", "Bf-109", "Me 109");
        Add(Warbird(405, 18), "Fw 190", "Fw-190", "Ta 152");
        Add(Warbird(370, 17), "Bf 110", "Me 410", "Me 210", "Mosquito", "Beaufighter", "A-20", "A-26", "P-61");
        Add(Warbird(400, 18), "Yak-1", "Yak-3", "Yak-7", "Yak-9", "La-5", "La-7", "La-9", "La-11", "LaGG-3", "MiG-3", "I-185");
        Add(Warbird(320, 18), "I-16", "I-15", "I-153", "CR.42", "Gladiator", "MC.200", "MC.202", "MC.205", "G.50", "G.55", "Re.2005");
        Add(Warbird(350, 18), "A6M", "Zero", "Ki-43", "Ki-61", "Ki-84", "N1K", "Ki-44", "J2M");
        Add(Warbird(400, 18), "F4U", "F-4U", "F6F", "F8F", "Corsair", "Hellcat", "Bearcat");
        Add(Warbird(380, 18), "F4F", "Wildcat", "SBD", "TBF", "SB2C", "A-1H", "AD-4", "Skyraider");
        Add(Warbird(325, 17), "Ju 87", "Stuka", "Il-2", "Il-10", "Hs 129", "Pe-2", "Pe-3", "Tu-2");
        Add(Warbird(280, 16), "Ju 88", "Ju 52", "He 111", "Do 17", "Do 217", "B-25", "B-26", "B-17", "B-24", "B-29", "Lancaster", "C-47", "DC-3", "Li-2");
        Add(Light(120, 17), "Po-2", "U-2VS", "Tiger Moth", "Stearman");
        Add(Light(115, 17), "Fokker", "Sopwith", "Albatros", "SPAD", "S.E.5", "Pfalz", "Nieuport", "Halberstadt", "Bristol F2", "Airco");

        // Trainers, aerobatic and touring aircraft
        Add(Light(220, 18), "Yak-52", "Yak-18", "CJ-6", "Yak-50");
        Add(Light(205, 18), "Christen Eagle", "Pitts", "Extra 300", "Extra 330", "CAP 10", "Zlin");
        Add(Light(163), "Cessna 172", "C172", "Skyhawk");
        Add(Light(149), "Cessna 152", "Cessna 150", "C152", "C150");
        Add(Light(175), "Cessna 182", "C182", "Skylane", "Cessna 206", "Cessna 180", "Cessna 185", "Cessna 208 Amphibian");
        Add(Light(160), "PA-28", "Piper Warrior", "Piper Archer", "Cherokee", "Arrow III", "Robin DR400", "DR400", "SR20");
        Add(Light(200), "SR22", "Cirrus SR", "DA40", "DA42", "DA62", "Bonanza", "Baron", "Mooney", "PA-34", "Seneca", "Comanche", "Cessna 310", "Cessna 337", "Cessna 414");
        Add(Light(120, 15), "A5", "Icon");
        Add(Light(75), "JN4", "JN-4", "Jenny");
        Add(Light(158), "DHC-2", "Beaver");
        Add(Light(161), "DV20", "DV 20", "Katana");
        Add(Light(201), "G-21", "Goose");
        Add(Light(153), "NX Cub", "X Cub", "XCub", "Cub");
        Add(Light(110), "Shock Ultra");
        Add(Light(130), "Spirit Of St", "Ryan NYP");
        Add(Light(141), "Virus", "SW121");
        Add(Light(165), "VL-3", "VL3");
        Add(Light(30, 12), "Wright Flyer");
        Add(Light(154), "Archer", "PA-28", "Warrior");
        Add(Light(178), "C185", "Skywagon", "Cessna 185");
        Add(Light(235), "C400", "Corvalis", "TTx");
        Add(Light(100), "CAP4", "CAP-4", "Paulistinha");
        Add(Light(80), "Hawk Arrow", "CGS Hawk");
        Add(Light(230, 15), "Edge 540", "EDGE540", "MXS");
        Add(Light(120), "Optica", "Edgley", "Skyrascal");
        Add(Light(100), "Magni", "M24 Orion");
        Add(Light(260), "T6 Reno", "T-6 Reno");
        // Lighter than air: a rudder and elevator on cables, slow.
        Add(new AircraftFeel(Cable, 60 * Kt, 0, 0, false, EngineKind.Piston), "Blimp", "Skyship", "Zeppelin");
        Add(new AircraftFeel(Cable, 30 * Kt, 0, 0, false, EngineKind.None), "Hot Air Balloon", "Hotairballoon", "Balloon");
        // Electric air taxis and multicopters: the computer flies, the stick asks.
        Add(new AircraftFeel(Fbw, 120 * Kt, 0, 0, false, EngineKind.None), "Jetson", "Joby", "Volocity", "VoloCity", "eVTOL");
        Add(new AircraftFeel(Fbw, 330 * Kt, 13, 0.86, false, EngineKind.Jet), "Beluga");
        Add(Fighter(Hyd, 600, 20), "XB-1", "XB1", "Boom");
        Add(Turboprop(225), "AT802", "AT-802", "Air Tractor");
        Add(Turboprop(200, 15), "CL415", "CL-415", "CL-215", "Canadair", "DHC-515");
        Add(Turboprop(250, 14), "ES30", "ES-30");
        Add(Light(122), "Savage Cub", "J-3 Cub", "Super Cub", "Carbon Cub", "Zenith", "FlightDesign", "Icon A5", "Kitfox");
        Add(new AircraftFeel(Cable, 145 * Kt, 15, 0, false, EngineKind.None), "Glider", "DG-800", "DG1001", "ASK 21", "ASK21", "LS8", "LS4", "Discus", "Ventus", "JS3", "ASG 29", "ASW 20", "Schweizer");
        Add(Turboprop(175), "Cessna 208", "Caravan", "Grand Caravan", "Kodiak", "PC-6", "Porter");
        Add(Turboprop(260), "King Air", "TBM", "PC-12", "PC12", "C90", "B200", "Twin Otter", "DHC-6", "Beech 1900");
        Add(new AircraftFeel(Fbw, 300 * Kt, 14, 0.72, false, EngineKind.Turboprop, Shaker: true), "A400M", "Airbus A400");
        Add(Turboprop(285, 14, true), "ATR 42", "ATR 72", "ATR42", "ATR72", "Dash 8", "DHC-8", "Q400", "Saab 340", "Fokker 50", "C-130", "Hercules");
        Add(Turboprop(300), "T-6A", "Texan II", "PC-21", "PC-9", "PC-7", "Tucano", "OV-10");

        // Airliners and business jets
        Add(SubsonicJet(Fbw, 350, 15, 0.82), "A318", "A319", "A320", "A321", "A20N", "A21N", "A310 FBW");
        Add(SubsonicJet(Fbw, 340, 15, 0.86), "A330", "A340", "A350", "A380", "A339", "A333", "A359", "A35K", "A388", "A220");
        Add(SubsonicJet(Fbw, 330, 15, 0.87, true), "777", "787", "B77W", "B77L", "B772", "B77F", "B788", "B789", "B78X", "Dreamliner");
        Add(SubsonicJet(Hyd, 340, 15, 0.82, true), "737", "B737", "B738", "B739", "B38M", "727", "B727", "717", "MD-80", "MD-82", "MD-83", "DC-9");
        Add(SubsonicJet(Hyd, 365, 15, 0.87, true), "747", "B744", "B748", "757", "767", "B752", "B763", "MD-11", "DC-10", "L-1011", "A300", "A310");
        Add(SubsonicJet(Hyd, 320, 15, 0.82, true), "CRJ", "E170", "E175", "E190", "E195", "ERJ", "Fokker 70", "Fokker 100", "BAe 146", "Avro RJ", "Concordia");
        Add(new AircraftFeel(Hyd, 530 * Kt, 18, 0, true, EngineKind.Jet, Shaker: true), "Concorde");
        Add(SubsonicJet(Cable, 305, 15, 0.75, true), "Citation", "CJ4", "Learjet", "Phenom", "Vision Jet", "SF50", "HondaJet", "Hawker 800");
        Add(SubsonicJet(Hyd, 340, 15, 0.88, true), "Longitude", "Challenger", "Global 6", "Gulfstream", "Falcon 7X", "Falcon 50", "C-17", "B-52", "KC-135");

        // Helicopters
        Add(Heli(124, 324, 2), "UH-1", "Huey", "Bell 205", "Bell 212", "AB-205", "AB-212");
        Add(Heli(190, 311, 2), "AH-1", "Cobra AH", "Bell 209");
        Add(Heli(197, 289, 4), "AH-64", "Apache");
        Add(Heli(125, 395, 4), "OH-58D", "OH58D", "Kiowa");
        Add(Heli(152, 483, 4), "OH-6", "OH6", "MD 500", "MD500", "Hughes 500", "AH-6", "MH-6");
        Add(Heli(170, 225, 3), "CH-47", "Chinook");
        Add(Heli(193, 258, 4), "UH-60", "Black Hawk", "SH-60", "MH-60", "S-70");
        Add(Heli(150, 185, 7), "CH-53", "MH-53");
        Add(Heli(167, 387, 3), "SA342", "Gazelle", "SA 341", "SA341");
        Add(Heli(150, 350, 3), "SA 316", "Alouette", "Lama");
        Add(Heli(135, 192, 5), "Mi-8", "Mi-17", "Mi-14");
        Add(Heli(181, 240, 5), "Mi-24", "Mi-35");
        Add(Heli(160, 242, 5), "Mi-28");
        Add(Heli(190, 270, 3), "Ka-50", "Ka-52", "Ka-29", "Ka-27");
        Add(Heli(155, 390, 3), "AS350", "H125", "Ecureuil", "AS 355");
        Add(Heli(150, 395, 4), "H135", "EC135", "EC 135", "Bo 105", "Bo105");
        Add(Heli(150, 383, 4), "H145", "EC145", "BK117");
        Add(Heli(175, 265, 5), "H160", "AW139", "AW109", "S-76", "S-92", "AS332", "Puma", "NH90", "Lynx", "EH101", "Merlin");
        // Longer than the warbird "Wildcat", so the helicopter wins.
        Add(Heli(175, 330, 4), "Westland Lynx", "Super Lynx", "Lynx AH", "Lynx HMA", "AW159", "Wildcat AH", "Wildcat HMA");
        Add(Heli(170, 350, 4), "Eurocopter Tiger", "Tiger HAP", "Tiger HAD", "Tiger HAC", "Tiger UHT", "Tiger KHT", "Tiger ARH", "EC665", "EC 665", "Tigre HAD");
        Add(Heli(130, 394, 2), "Bell 206", "B206", "JetRanger", "OH-58A", "OH-58C", "LongRanger");
        Add(Heli(140, 413, 4), "Bell 407", "B407", "Bell 429", "Model 407");
        Add(Heli(115, 185, 6), "Aircrane", "S-64", "Skycrane");
        Add(Heli(105, 333, 2), "Bell 47", "OH-13");
        Add(Heli(102, 510, 2), "R22", "Robinson R22");
        Add(Heli(130, 408, 2), "R44", "R66");
        Add(Heli(130, 530, 3), "Cabri", "Guimbal");
        return list;
    }
}
