#if NET
#nullable disable
#endif
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace JoyPro.Setup
{
    // Seat grouping (docs/setup-wizard.md#seats-and-variants): an aircraft with several seats or input variants is ONE
    // entry with its seats as children - the Mi-24P (pilot, operator, aiming station, gunner, AI menu), the AH-64D (PLT,
    // CPG, AI menu), the F-15E / F-4E (pilot, WSO), the F-14 (pilot, RIO), the OH-58D, the SA342, the UH-1H and Mi-8 door
    // gunners, the C-130J loadmaster and the "_easy" game flight model variants. Pseudo seats (the AI menus, the C-130J's
    // UI layer) are no aircraft of their own: they are listed under their aircraft and never shown on their own.
    // One implementation for the engine (setup aircraft / plan JSON: Parent, Seats, Plane) and the GUI's lists.
    public static class AircraftGrouping
    {
        public sealed class Seat
        {
            public string Key = string.Empty;     // the game's aircraft key (Mi-24P_operator)
            public string Name = string.Empty;    // what the seat is ("Operator")
            public bool Primary;                  // the pilot's seat (or the aircraft itself)
            public bool Pseudo;                   // an AI menu or UI layer: no aircraft of its own
            public bool Variant;                  // a variant of the aircraft (the game flight model "_easy")
        }

        public sealed class Group
        {
            public string Parent = string.Empty;  // the folded id (Mi-24P, AH-64D_BLK_II, F-15E)
            public string Game = string.Empty;
            public string Primary = string.Empty; // the key of the pilot's seat (Mi-24P_pilot, AH-64D_BLK_II_PLT)
            public List<Seat> Seats = new List<Seat>();
        }

        // Suffix -> seat name. Longest first (TrackIR_Gunner before Gunner, "Copilot Personal Weapon" before "Copilot").
        private static readonly string[][] Suffixes =
        {
            new[] { "_TrackIR_Gunner", "Gunner (TrackIR)", "variant" },
            new[] { " Copilot Personal Weapon", "Copilot personal weapon", "" },
            new[] { "_AI_Menu", "AI menu", "pseudo" },
            new[] { "_AimingStation", "Aiming station", "" },
            new[] { "_LoadMaster", "Loadmaster", "" },
            new[] { "_operator", "Operator", "" },
            new[] { "_Gunner", "Gunner", "" },
            new[] { " Copilot", "Copilot", "" },
            new[] { " Gunner", "Gunner", "" },
            new[] { " Pilot", "Pilot", "primary" },
            new[] { "_pilot", "Pilot", "primary" },
            new[] { "_easy", "Game flight model", "variant" },
            new[] { "_PLT", "Pilot (PLT)", "primary" },
            new[] { "_CPG", "Copilot / gunner (CPG)", "" },
            new[] { "_WSO", "Weapon systems officer (WSO)", "" },
            new[] { "_RIO", "Radar intercept officer (RIO)", "" },
            new[] { "_GUN", "Gunner", "" },
            new[] { "_UI", "Interface layer", "pseudo" },
        };

        private static readonly Regex DcsLike = new Regex(@"^DCS$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // (walkthrough 2.7.6: the priority tree listed "F-86F Sabre", "P-51D-25/30 Mustang" and "Spitfire LF Mk IX" twice)
        // DCS modules whose input folders are variants of one aircraft the user knows as one: one entry, the variant a child
        // (like the "_easy" game flight model).
        private static readonly Dictionary<string, string> VariantParents = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "F-86F Sabre", "F-86F" }, { "P-51D-30-NA", "P-51D" }, { "SpitfireLFMkIXCW", "SpitfireLFMkIX" }
        };

        // The folded id of an aircraft key: "Mi-24P_operator" -> "Mi-24P", "AH-64D_BLK_II_CPG" -> "AH-64D_BLK_II",
        // "F-16C_50_easy" -> "F-16C_50", "OH-58D Copilot" -> "OH-58D", "UH-1H_TrackIR_Gunner" -> "UH-1H". A key without a seat
        // suffix is its own parent (F-16C_50, StarCitizen).
        public static string ParentOf(string key)
        {
            string text = (key ?? string.Empty).Trim();
            for (int round = 0; round < 2; round++)
            {
                string[] suffix = Suffixes.FirstOrDefault(s => text.Length > s[0].Length && text.EndsWith(s[0], StringComparison.OrdinalIgnoreCase));
                if (suffix == null)
                    break;
                text = text.Substring(0, text.Length - suffix[0].Length).TrimEnd();
            }
            string parent;
            return VariantParents.TryGetValue(text, out parent) ? parent : text;
        }

        // The seat a key stands for ("Operator"; the plain aircraft and the pilot's seat: "Pilot").
        public static Seat SeatOf(string key)
        {
            string text = (key ?? string.Empty).Trim();
            string[] suffix = Suffixes.FirstOrDefault(s => text.Length > s[0].Length && text.EndsWith(s[0], StringComparison.OrdinalIgnoreCase));
            if (suffix == null)
                return VariantParents.ContainsKey(text) ? new Seat { Key = text, Name = text, Variant = true } : new Seat { Key = text, Name = "Pilot", Primary = true };
            return new Seat
            {
                Key = text,
                Name = suffix[1],
                Primary = suffix[2] == "primary",
                Pseudo = suffix[2] == "pseudo",
                Variant = suffix[2] == "variant"
            };
        }

        // An AI menu or UI layer (Mi-24P_AI_Menu, AH-64D_BLK_II_AI_Menu, C-130J_UI): never an aircraft of its own.
        public static bool IsPseudoSeat(string key)
        {
            return SeatOf(key).Pseudo;
        }

        // A seat that does not fly (operator, gunner, WSO, RIO, loadmaster, the AI menu): no pitch / roll of its own is
        // expected there.
        public static bool IsNonPilotSeat(string key)
        {
            Seat seat = SeatOf(key);
            return !seat.Primary && !seat.Variant && !string.Equals(ParentOf(key), key, StringComparison.OrdinalIgnoreCase);
        }

        // The groups of a list of (game, key): one per folded id and game, the pilot's seat first, then the other seats in
        // the order given. The primary key is the pilot's seat, else the plain aircraft, else the first real seat.
        public static List<Group> Build(IEnumerable<KeyValuePair<string, string>> gameAndKey)
        {
            Dictionary<string, Group> groups = new Dictionary<string, Group>(StringComparer.OrdinalIgnoreCase);
            List<Group> order = new List<Group>();
            foreach (KeyValuePair<string, string> item in gameAndKey ?? Enumerable.Empty<KeyValuePair<string, string>>())
            {
                string game = item.Key ?? string.Empty;
                string key = item.Value ?? string.Empty;
                if (key.Length == 0)
                    continue;
                // (games with one configuration for every craft: the game is its only entry)
                bool folds = DcsLike.IsMatch(game);
                string parent = folds ? ParentOf(key) : key;
                string id = game + "|" + parent;
                Group group;
                if (!groups.TryGetValue(id, out group))
                {
                    groups[id] = group = new Group { Parent = parent, Game = game };
                    order.Add(group);
                }
                if (group.Seats.Any(s => string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase)))
                    continue;
                Seat seat = folds ? SeatOf(key) : new Seat { Key = key, Name = "Pilot", Primary = true };
                if (string.Equals(parent, key, StringComparison.OrdinalIgnoreCase))
                    seat.Primary = true;
                group.Seats.Add(seat);
            }
            foreach (Group group in order)
            {
                Seat primary = group.Seats.FirstOrDefault(s => s.Primary && !s.Variant && !s.Pseudo) ??
                               group.Seats.FirstOrDefault(s => !s.Pseudo && !s.Variant) ??
                               group.Seats.FirstOrDefault(s => !s.Pseudo) ?? group.Seats.First();
                group.Primary = primary.Key;
                List<Seat> rest = group.Seats.Where(s => s != primary).ToList();
                group.Seats = new List<Seat> { primary };
                group.Seats.AddRange(rest.Where(s => !s.Pseudo && !s.Variant));
                group.Seats.AddRange(rest.Where(s => s.Variant));
                group.Seats.AddRange(rest.Where(s => s.Pseudo));
            }
            return order;
        }

        // The name a text shows for an aircraft (relation names, labels): the folded id written as the aircraft is called -
        // never DCS's lower-case ids next to the names ("a-10a, A-10C" read as "A-10A, A-10C"; "F-16C_50" as "F-16C").
        private static readonly Dictionary<string, string> Names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "a-10a", "A-10A" }, { "ka-50", "Ka-50" }, { "mi-8mt", "Mi-8MT" }, { "mig-29", "MiG-29" }, { "mig-29c", "MiG-29C" }, { "mig-29g", "MiG-29G" },
            { "su-25", "Su-25" }, { "su-27", "Su-27" }, { "su-33", "Su-33" }, { "F-16C_50", "F-16C" }, { "FA-18C_hornet", "F/A-18C" },
            { "AH-64D_BLK_II", "AH-64D" }, { "AV8BNA", "AV-8B" }, { "MiG-29-Fulcrum", "MiG-29 Fulcrum" }, { "EliteDangerous", "Elite Dangerous" },
            { "StarCitizen", "Star Citizen" }, { "FalconBMS", "Falcon BMS" }, { "IL2Game", "IL-2 Great Battles" }
        };

        public static string DisplayName(string game, string key)
        {
            string plane = PlaneOf(game, key);
            string name;
            if (Names.TryGetValue(plane, out name))
                return name;
            // (DCS's Default input folder is no aircraft: the commands every unit without its own folder gets)
            if (string.Equals(plane, "Default", StringComparison.OrdinalIgnoreCase) && (DcsLike.IsMatch(game ?? string.Empty) || string.IsNullOrEmpty(game)))
                return "DCS general";
            return plane.Replace('_', ' ');
        }

        // The folded id an item of a plan names for a game's aircraft (Plane in the plan JSON).
        public static string PlaneOf(string game, string key)
        {
            return DcsLike.IsMatch(game ?? string.Empty) || string.IsNullOrEmpty(game) ? ParentOf(key) : (key ?? string.Empty);
        }
    }
}
