using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace JoyPro.Engine
{
    // Aircraft, modules and game versions that come out after this JoyPro (docs/relation-builder.md#new-aircraft). The
    // function catalog (DB\Functions\<Game>.tsv: aircraft, slot, action) knows the commands of its time; a module
    // installed later (its command list built from the game: dcs refresh id) or a game update that renamed its command
    // ids would otherwise reach no function at all. From the game's own list, without AI:
    //   refound  a catalog row whose id is not in the list any more, found again by the title it had
    //            (DB\Functions\catalog-titles.tsv, written by "db catalog-titles"): the same command under its new id,
    //            the row's status kept. Every aircraft and game, only where exactly one command of the list has that
    //            title (and axis or button).
    //   twin     an aircraft the catalog does not know (or whose rows are mostly gone): each command whose title (the
    //            game's tags and fillers removed, EngineIdMeanings.NormTitle) a catalogued aircraft of the same game has
    //            too gets that row's function, when at least 60 % of those rows agree; then the same words in another
    //            order. One command per function and aircraft, the row's hotas / frequency / control copied.
    // The function map's rules (EngineAutoGroup.AddMapRows) fill the functions still open, as for every game without a
    // table. Used by Auto Group (so Fill and Expand find joins), the setup wizard (new relations, important functions)
    // and the aircraft lists (an installed module the catalog does not know is a target).
    internal static class EngineCatalogFallback
    {
        public const string TwinStatus = "twin";
        public const string TitlesFileName = "catalog-titles.tsv";

        // Aircraft with fewer commands are layers and menus (EngineAutoGroup.AddMapRows uses the same bar).
        private const int MinCommands = 300;
        private const double TwinAgreement = 0.6;

        private static readonly string[] NoAircraftMarks = { "Camera", "Menu", "UiLayer", "_UI", "TrackIR", "AimingStation", "VoiceChat", "RadioVoIP", "Personal Weapon", "_easy" };

        internal sealed class CatalogRow
        {
            public string Game = "DCS";
            public string Plane = string.Empty;
            public string Slot = string.Empty;
            public string Action = string.Empty;
            public string Status = string.Empty;
        }

        internal sealed class Derived
        {
            public string Game = "DCS";
            public string Plane = string.Empty;
            public string Slot = string.Empty;
            public string Action = string.Empty;
            public string Status = string.Empty;
            // The catalog row it follows (its aircraft, action): for the aircraft's type and the row's hotas / frequency.
            public string FromPlane = string.Empty;
            public string FromAction = string.Empty;
            public bool Refound;
        }

        private static readonly object Sync = new object();
        private static List<Derived> cache;
        private static string cacheKey = string.Empty;
        private static Dictionary<string, string> titles;
        private static string titlesFile = string.Empty;

        internal static void Reset()
        {
            lock (Sync)
            {
                cache = null;
                cacheKey = string.Empty;
                titles = null;
                titlesFile = string.Empty;
            }
        }

        private static string GameKey(string game)
        {
            return EngineAutoGroup.IsDcs(game) ? "DCS" : game;
        }

        private static string PlaneKey(string game, string plane)
        {
            return GameKey(game) == "DCS" ? plane : GameKey(game);
        }

        // The catalog's action as the game list's id (Star Citizen "map___action" = "map|action") and back.
        private static string ListId(string game, string action)
        {
            return EngineRelationSuggest.NodeId(GameKey(game), action);
        }

        private static string CatalogId(string game, string listId)
        {
            if (string.Equals(GameKey(game), "StarCitizen", StringComparison.OrdinalIgnoreCase))
            {
                int bar = listId.IndexOf('|');
                if (bar > 0)
                    return listId.Substring(0, bar) + "___" + listId.Substring(bar + 1);
            }
            return listId;
        }

        private static string TitleKey(EngineRelationSuggest.Command command)
        {
            return EngineIdMeanings.NormTitle(command.Game, command.Title) + "|" + (command.IsAxis ? "a" : "b");
        }

        private static string WordsKey(EngineRelationSuggest.Command command)
        {
            return string.Join(" ", EngineIdMeanings.NormTitle(command.Game, command.Title).Split(' ').Where(t => t.Length > 0).Distinct(StringComparer.Ordinal).OrderBy(t => t, StringComparer.Ordinal)) +
                   "|" + (command.IsAxis ? "a" : "b");
        }

        private static bool LooksLikeAircraft(string plane, int commands)
        {
            return commands >= MinCommands && !NoAircraftMarks.Any(m => plane.IndexOf(m, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        // "game|plane|action" -> the command's title when the catalog was made (catalog-titles.tsv).
        private static Dictionary<string, string> RecordedTitles(string folder)
        {
            string file = Path.Combine(folder ?? string.Empty, TitlesFileName);
            lock (Sync)
            {
                if (titles != null && string.Equals(titlesFile, file, StringComparison.OrdinalIgnoreCase))
                    return titles;
            }
            Dictionary<string, string> read = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (File.Exists(file))
            {
                foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
                {
                    if (line.Length == 0 || line[0] == '#')
                        continue;
                    string[] parts = line.Split('\t');
                    if (parts.Length >= 4)
                        read[parts[0] + "|" + parts[1] + "|" + parts[2]] = parts[3];
                }
            }
            lock (Sync)
            {
                titles = read;
                titlesFile = file;
            }
            return read;
        }

        // The rows the catalog lacks for the game lists on this PC (see the class comment). slotAxis: whether a slot is
        // an axis (null: unknown slot, no row).
        internal static List<Derived> Rows(string folder, List<CatalogRow> rows, Func<string, bool?> slotAxis, List<string> warnings)
        {
            List<EngineRelationSuggest.Command> commands = EngineRelationSuggest.Index(warnings ?? new List<string>());
            string key = folder + "|" + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(commands).ToString(CultureInfo.InvariantCulture) + "|" + commands.Count.ToString(CultureInfo.InvariantCulture) + "|" +
                         rows.Count.ToString(CultureInfo.InvariantCulture);
            lock (Sync)
            {
                if (cache != null && cacheKey == key)
                    return cache;
            }
            List<Derived> result = Derive(folder, rows, slotAxis, commands);
            lock (Sync)
            {
                cache = result;
                cacheKey = key;
            }
            return result;
        }

        private static List<Derived> Derive(string folder, List<CatalogRow> rows, Func<string, bool?> slotAxis, List<EngineRelationSuggest.Command> commands)
        {
            List<Derived> result = new List<Derived>();
            Dictionary<string, List<EngineRelationSuggest.Command>> byPlane = new Dictionary<string, List<EngineRelationSuggest.Command>>(StringComparer.OrdinalIgnoreCase);
            foreach (EngineRelationSuggest.Command command in commands.Where(c => c != null && !string.IsNullOrEmpty(c.Id) && !c.FromYourFiles))
            {
                string plane = GameKey(command.Game) + "|" + PlaneKey(command.Game, command.Plane);
                List<EngineRelationSuggest.Command> list;
                if (!byPlane.TryGetValue(plane, out list))
                    byPlane[plane] = list = new List<EngineRelationSuggest.Command>();
                list.Add(command);
            }
            Dictionary<string, Dictionary<string, EngineRelationSuggest.Command>> idsOf = byPlane.ToDictionary(p => p.Key,
                p => p.Value.GroupBy(c => c.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal), StringComparer.OrdinalIgnoreCase);
            List<CatalogRow> own = rows.Where(r => r != null && !string.IsNullOrEmpty(r.Slot) && !string.IsNullOrEmpty(r.Action) &&
                                                   !string.Equals(r.Status, "substitute", StringComparison.OrdinalIgnoreCase) && !string.Equals(r.Status, "rejected", StringComparison.OrdinalIgnoreCase) &&
                                                   !string.Equals(r.Status, "map", StringComparison.OrdinalIgnoreCase) && !string.Equals(r.Status, EngineFunctionTable.DerivedStatus, StringComparison.OrdinalIgnoreCase))
                .ToList();
            Dictionary<string, string> recorded = RecordedTitles(folder);

            // The live rows (their command is in the list) and the slots each aircraft has.
            Dictionary<string, HashSet<string>> covered = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, HashSet<string>> usedIds = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, int> total = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, int> live = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            List<CatalogRow> stale = new List<CatalogRow>();
            List<KeyValuePair<CatalogRow, EngineRelationSuggest.Command>> liveRows = new List<KeyValuePair<CatalogRow, EngineRelationSuggest.Command>>();
            foreach (CatalogRow row in own)
            {
                string plane = GameKey(row.Game) + "|" + PlaneKey(row.Game, row.Plane);
                total[plane] = (total.ContainsKey(plane) ? total[plane] : 0) + 1;
                Dictionary<string, EngineRelationSuggest.Command> ids;
                if (!idsOf.TryGetValue(plane, out ids))
                    continue;
                EngineRelationSuggest.Command command;
                if (ids.TryGetValue(ListId(row.Game, row.Action), out command))
                {
                    live[plane] = (live.ContainsKey(plane) ? live[plane] : 0) + 1;
                    Add(covered, plane, row.Slot);
                    Add(usedIds, plane, command.Id);
                    liveRows.Add(new KeyValuePair<CatalogRow, EngineRelationSuggest.Command>(row, command));
                }
                else
                {
                    stale.Add(row);
                }
            }

            // 1. Refound: a catalog row's command under a new id, by the title it had.
            Dictionary<string, Dictionary<string, List<EngineRelationSuggest.Command>>> byTitle = new Dictionary<string, Dictionary<string, List<EngineRelationSuggest.Command>>>(StringComparer.OrdinalIgnoreCase);
            // (one command may be in several rows: the AMPCD button that is also "next waypoint") old id -> new id
            Dictionary<string, string> moved = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, HashSet<string>> liveIds = usedIds.ToDictionary(p => p.Key, p => new HashSet<string>(p.Value, StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
            foreach (CatalogRow row in stale)
            {
                string plane = GameKey(row.Game) + "|" + PlaneKey(row.Game, row.Plane);
                string title;
                if (!recorded.TryGetValue(GameKey(row.Game) + "|" + PlaneKey(row.Game, row.Plane) + "|" + row.Action, out title) || title.Length == 0)
                    continue;
                bool? axis = slotAxis(row.Slot);
                if (!axis.HasValue)
                    continue;
                Dictionary<string, List<EngineRelationSuggest.Command>> titlesOfPlane;
                if (!byTitle.TryGetValue(plane, out titlesOfPlane))
                {
                    titlesOfPlane = new Dictionary<string, List<EngineRelationSuggest.Command>>(StringComparer.Ordinal);
                    foreach (EngineRelationSuggest.Command command in byPlane[plane])
                    {
                        List<EngineRelationSuggest.Command> same;
                        string k = TitleKey(command);
                        if (!titlesOfPlane.TryGetValue(k, out same))
                            titlesOfPlane[k] = same = new List<EngineRelationSuggest.Command>();
                        same.Add(command);
                    }
                    byTitle[plane] = titlesOfPlane;
                }
                string newId;
                if (moved.TryGetValue(plane + "|" + row.Action, out newId))
                {
                    Add(covered, plane, row.Slot);
                    result.Add(new Derived { Game = GameKey(row.Game), Plane = PlaneKey(row.Game, row.Plane), Slot = row.Slot, Action = CatalogId(row.Game, newId), Status = row.Status, FromPlane = row.Plane, FromAction = row.Action, Refound = true });
                    continue;
                }
                List<EngineRelationSuggest.Command> found;
                string wanted = TitleKey(new EngineRelationSuggest.Command { Game = GameKey(row.Game), Title = title, IsAxis = axis.Value });
                if (!titlesOfPlane.TryGetValue(wanted, out found))
                    continue;
                List<EngineRelationSuggest.Command> free = found.Where(c => !Contains(liveIds, plane, c.Id) && !moved.ContainsValue(c.Id)).GroupBy(c => c.Id, StringComparer.Ordinal).Select(g => g.First()).ToList();
                if (free.Count != 1)
                    continue;
                Add(usedIds, plane, free[0].Id);
                moved[plane + "|" + row.Action] = free[0].Id;
                Add(covered, plane, row.Slot);
                live[plane] = (live.ContainsKey(plane) ? live[plane] : 0) + 1;
                result.Add(new Derived
                {
                    Game = GameKey(row.Game), Plane = PlaneKey(row.Game, row.Plane), Slot = row.Slot, Action = CatalogId(row.Game, free[0].Id), Status = row.Status,
                    FromPlane = row.Plane, FromAction = row.Action, Refound = true
                });
            }

            // 2. Twins: the catalogued aircraft's titles -> their functions, per game. A function counts for a title when
            // at least 60 % of the aircraft with that title have it (a command may stand for two functions, e.g. a
            // toggle and its pair).
            Vote titleVotes = new Vote(), wordVotes = new Vote();
            foreach (KeyValuePair<CatalogRow, EngineRelationSuggest.Command> pair in liveRows.Where(p => GameKey(p.Key.Game) == "DCS"))
            {
                titleVotes.Add(TitleKey(pair.Value), pair.Key);
                wordVotes.Add(WordsKey(pair.Value), pair.Key);
            }
            foreach (KeyValuePair<string, List<EngineRelationSuggest.Command>> plane in byPlane.Where(p => p.Key.StartsWith("DCS|", StringComparison.OrdinalIgnoreCase)).OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
            {
                string name = plane.Key.Substring(4);
                int all, alive;
                total.TryGetValue(plane.Key, out all);
                live.TryGetValue(plane.Key, out alive);
                // Known aircraft keep their catalog (manual-checked); only one it does not know, or whose rows are mostly gone.
                if (!LooksLikeAircraft(name, plane.Value.Count) || (all > 0 && alive * 2 >= all))
                    continue;
                // The functions the aircraft has from its own rows stay as they are.
                HashSet<string> ownSlots = covered.ContainsKey(plane.Key) ? new HashSet<string>(covered[plane.Key], StringComparer.OrdinalIgnoreCase) : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                HashSet<string> taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (bool words in new[] { false, true })
                {
                    foreach (EngineRelationSuggest.Command command in plane.Value.OrderBy(c => c.Title, StringComparer.OrdinalIgnoreCase).ThenBy(c => c.Id, StringComparer.Ordinal))
                    {
                        if (Contains(usedIds, plane.Key, command.Id) || taken.Contains(command.Id))
                            continue;
                        List<KeyValuePair<string, CatalogRow>> slots = (words ? wordVotes : titleVotes).Slots(words ? WordsKey(command) : TitleKey(command), name, TwinAgreement);
                        bool any = false;
                        foreach (KeyValuePair<string, CatalogRow> slot in slots)
                        {
                            bool? axis = slotAxis(slot.Key);
                            if (!axis.HasValue || axis.Value != command.IsAxis || ownSlots.Contains(slot.Key))
                                continue;
                            any = true;
                            result.Add(new Derived
                            {
                                Game = "DCS", Plane = name, Slot = slot.Key, Action = command.Id, Status = TwinStatus, FromPlane = slot.Value.Plane, FromAction = slot.Value.Action
                            });
                        }
                        if (any)
                            taken.Add(command.Id);
                    }
                }
            }
            return result;
        }

        // Title -> the aircraft that have it and, per function, the aircraft that put it there (with the first row).
        private sealed class Vote
        {
            private readonly Dictionary<string, HashSet<string>> planes = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            private readonly Dictionary<string, Dictionary<string, KeyValuePair<HashSet<string>, CatalogRow>>> slots = new Dictionary<string, Dictionary<string, KeyValuePair<HashSet<string>, CatalogRow>>>(StringComparer.Ordinal);

            public void Add(string key, CatalogRow row)
            {
                HashSet<string> set;
                if (!planes.TryGetValue(key, out set))
                    planes[key] = set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                set.Add(row.Plane);
                Dictionary<string, KeyValuePair<HashSet<string>, CatalogRow>> perSlot;
                if (!slots.TryGetValue(key, out perSlot))
                    slots[key] = perSlot = new Dictionary<string, KeyValuePair<HashSet<string>, CatalogRow>>(StringComparer.OrdinalIgnoreCase);
                KeyValuePair<HashSet<string>, CatalogRow> entry;
                if (!perSlot.TryGetValue(row.Slot, out entry))
                    perSlot[row.Slot] = entry = new KeyValuePair<HashSet<string>, CatalogRow>(new HashSet<string>(StringComparer.OrdinalIgnoreCase), row);
                entry.Key.Add(row.Plane);
            }

            // The functions at least share of the other aircraft with the title give it.
            public List<KeyValuePair<string, CatalogRow>> Slots(string key, string except, double share)
            {
                HashSet<string> set;
                Dictionary<string, KeyValuePair<HashSet<string>, CatalogRow>> perSlot;
                if (!planes.TryGetValue(key, out set) || !slots.TryGetValue(key, out perSlot))
                    return new List<KeyValuePair<string, CatalogRow>>();
                int all = set.Count(p => !string.Equals(p, except, StringComparison.OrdinalIgnoreCase));
                if (all == 0)
                    return new List<KeyValuePair<string, CatalogRow>>();
                return perSlot.Where(s => s.Value.Key.Count(p => !string.Equals(p, except, StringComparison.OrdinalIgnoreCase)) >= all * share)
                    .OrderBy(s => s.Key, StringComparer.Ordinal)
                    .Select(s => new KeyValuePair<string, CatalogRow>(s.Key, s.Value.Value)).ToList();
            }
        }

        private static void Add(Dictionary<string, HashSet<string>> sets, string key, string value)
        {
            HashSet<string> set;
            if (!sets.TryGetValue(key, out set))
                sets[key] = set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            set.Add(value);
        }

        private static bool Contains(Dictionary<string, HashSet<string>> sets, string key, string value)
        {
            HashSet<string> set;
            return sets.TryGetValue(key, out set) && set.Contains(value);
        }

        // db catalog-titles: the title of every catalog row's command in the game lists on this PC, so a later list with
        // other ids finds the row again (refound). Written into the function catalog folder of the source tree.
        internal static int WriteTitles(string folder, string outFile, List<string> warnings, out int written)
        {
            written = 0;
            List<EngineRelationSuggest.Command> commands = EngineRelationSuggest.Index(warnings);
            Dictionary<string, EngineRelationSuggest.Command> byKey = new Dictionary<string, EngineRelationSuggest.Command>(StringComparer.OrdinalIgnoreCase);
            foreach (EngineRelationSuggest.Command command in commands.Where(c => c != null && !c.FromYourFiles))
            {
                string k = GameKey(command.Game) + "|" + PlaneKey(command.Game, command.Plane) + "|" + command.Id;
                if (!byKey.ContainsKey(k))
                    byKey[k] = command;
            }
            StringBuilder sb = new StringBuilder();
            sb.Append("# game\tplane\taction\ttitle (the command's title when the catalog was made: db catalog-titles; EngineCatalogFallback)\n");
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string file in Directory.GetFiles(folder, "*.tsv").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                string name = Path.GetFileName(file);
                if (name.EndsWith(".rejected.tsv", StringComparison.OrdinalIgnoreCase) || name.Equals("slot_controls.tsv", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("function-names.tsv", StringComparison.OrdinalIgnoreCase) || name.Equals(TitlesFileName, StringComparison.OrdinalIgnoreCase))
                    continue;
                string game = GameKey(Path.GetFileNameWithoutExtension(file));
                foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
                {
                    if (line.Length == 0 || line[0] == '#')
                        continue;
                    string[] parts = line.Split('\t');
                    if (parts.Length < 4 || string.Equals(parts[3], "substitute", StringComparison.OrdinalIgnoreCase))
                        continue;
                    string k = game + "|" + PlaneKey(game, parts[0]) + "|" + parts[2];
                    EngineRelationSuggest.Command command;
                    if (!seen.Add(k) || !byKey.TryGetValue(game + "|" + PlaneKey(game, parts[0]) + "|" + ListId(game, parts[2]), out command) || string.IsNullOrWhiteSpace(command.Title))
                        continue;
                    sb.Append(game).Append('\t').Append(PlaneKey(game, parts[0])).Append('\t').Append(parts[2]).Append('\t').Append(command.Title.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ')).Append('\n');
                    written++;
                }
            }
            File.WriteAllText(outFile, sb.ToString(), new UTF8Encoding(false));
            lock (Sync)
            {
                titles = null;
                titlesFile = string.Empty;
            }
            return 0;
        }
    }
}
