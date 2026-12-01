using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using JoyPro.Setup;

namespace JoyPro.Gui.Models;

// The GUI's view of the engine's seat grouping (engine/SetupWizard/AircraftGrouping.cs, the one implementation): an
// aircraft with several seats is one entry with its seats as children, the name a person reads for it and for each seat,
// and the menus that are no seat (the AI menu) apart, never shown. Every game / aircraft tree of the GUI uses this.
public static class SeatGroups
{
    // An entry to group: its key, game and the name a person reads (the engine's "Name" of setup aircraft).
    public sealed record Entry(string Key, string Game, string Name = "");

    public sealed class Member
    {
        public string Key { get; init; } = string.Empty;

        // The seat as the engine names it ("Operator"; "Pilot" for the pilot's seat and a plain aircraft).
        public string Title { get; init; } = string.Empty;

        public bool Pseudo { get; init; }

        public bool Pilot { get; init; }
    }

    public sealed class Group
    {
        public string Key { get; init; } = string.Empty;

        public string Game { get; init; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        public List<Member> Members { get; init; } = [];

        public IEnumerable<Member> Visible => Members.Where(m => !m.Pseudo);

        public bool HasSeats => Visible.Count() > 1;
    }

    public static List<Group> GroupAll(IEnumerable<Entry> entries)
    {
        List<Entry> list = entries.Where(e => !string.IsNullOrWhiteSpace(e.Key)).ToList();
        Dictionary<string, string> names = new(StringComparer.OrdinalIgnoreCase);
        foreach (Entry entry in list)
            names.TryAdd(entry.Key, entry.Name ?? string.Empty);
        List<Group> groups = [];
        foreach (AircraftGrouping.Group group in AircraftGrouping.Build(list.Select(e => new KeyValuePair<string, string>(e.Game, e.Key))))
        {
            Group mine = new()
            {
                Key = group.Parent, Game = group.Game,
                Members = group.Seats.Select(s => new Member { Key = s.Key, Title = s.Name, Pseudo = s.Pseudo, Pilot = s.Primary }).ToList()
            };
            string name = names.TryGetValue(group.Primary, out string? own) && own.Length > 0 ? WithoutSeat(own) : group.Parent;
            mine.Name = name;
            groups.Add(mine);
        }
        return groups;
    }

    // Without names (a filter, a list of keys): the key without its seat is the aircraft's name.
    public static List<Group> GroupByKey(IEnumerable<KeyValuePair<string, string>> keysWithGame) =>
        GroupAll(keysWithGame.Select(k => new Entry(k.Key, string.IsNullOrEmpty(k.Value) ? "DCS" : k.Value)));

    public static bool IsPseudoSeat(string key) => AircraftGrouping.IsPseudoSeat(key);

    // A seat that does not fly (operator, gunner, WSO, RIO, the AI menu).
    public static bool IsCrewSeat(string key) => AircraftGrouping.IsNonPilotSeat(key);

    // The pilot's seat of a crew aircraft (Mi-24P_pilot), not a plain aircraft.
    public static bool IsPilotSeat(string key) => AircraftGrouping.SeatOf(key).Primary && !string.Equals(AircraftGrouping.ParentOf(key), key, StringComparison.OrdinalIgnoreCase);

    public static string BaseKey(string key) => AircraftGrouping.ParentOf(key);

    // The seat of a key ("Operator"), empty for a plain aircraft.
    public static string SeatTitle(string key) =>
        string.Equals(AircraftGrouping.ParentOf(key), key, StringComparison.OrdinalIgnoreCase) ? string.Empty : AircraftGrouping.SeatOf(key).Name;

    // "F-15E Strike Eagle (pilot)" -> "F-15E Strike Eagle", "Mi-24P, pilot" -> "Mi-24P".
    public static string WithoutSeat(string name)
    {
        string text = Regex.Replace(name ?? string.Empty, @"\s*\((pilot|front seat)\)\s*$", string.Empty, RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @",\s*pilot\s*$", string.Empty, RegexOptions.IgnoreCase);
        return text.Trim();
    }
}
