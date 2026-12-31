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
    //            order. One command per function and aircraft, the row's hotas / frequency / control copied. Every
    //            catalogued aircraft that has the title votes, also those that do not use it for that function: a title
    //            most of them have for something else ("Aircraft Bank Left" beside a real trim switch, "Auto Start") is
    //            no match, and the function map does not bring it back (NotThatFunction). A match is sure when three
    //            quarters of them, at least two or one related aircraft (a variant, the same maker: it shares a fifth of the
    //            less common titles), agree and it is the function's only command; every other one, and every
    //            function map match of such an aircraft, is to check (ToCheck): offered, never applied without a look.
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
        // Of the catalogued aircraft that have the title at all: the share that uses it for the function.
        private const double TwinShare = 0.5;
        private const double SureShare = 0.75;
        private const int SureAircraft = 2;
        private const double RelatedShare = 0.2;
        // A title this many aircraft have (a kneeboard, a view) says nothing about a relation between two of them.
        private const int CommonTitle = 12;
        // Aircraft with fewer catalog rows do not say what a title is not used for.
        private const int MinVoterRows = 40;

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
        // "plane|action" matched by its title only, not surely; every title match; the aircraft the catalog does not know; "plane|action|slot"
        // the other aircraft with the title do not use it for.
        private static readonly HashSet<string> unsure = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> twins = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> newPlanes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> notThat = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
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
                unsure.Clear();
                twins.Clear();
                newPlanes.Clear();
                notThat.Clear();
            }
        }

        // The match of this command is a guess by its title: offered to check, not applied by the automatic expand.
        internal static bool ToCheck(string game, string plane, string action)
        {
            if (GameKey(game) != "DCS")
                return false;
            lock (Sync)
                return unsure.Contains(plane + "|" + action);
        }

        // An aircraft the function catalog does not know: what a suggestion finds for it is to check as well.
        internal static bool NewAircraft(string game, string plane)
        {
            if (GameKey(game) != "DCS")
                return false;
            lock (Sync)
                return newPlanes.Contains(plane);
        }

        // Most aircraft with this command's title use it for something else than the function.
        internal static bool NotThatFunction(string game, string plane, string action, string slot)
        {
            if (GameKey(game) != "DCS")
                return false;
            lock (Sync)
                return notThat.Contains(plane + "|" + action + "|" + slot);
        }

        // A function map match of an aircraft the catalog does not know is to check.
        internal static void NoteMapRow(string game, string plane, string action)
        {
            if (GameKey(game) != "DCS")
                return;
            lock (Sync)
            {
                if (newPlanes.Contains(plane) && !twins.Contains(plane + "|" + action))
                    unsure.Add(plane + "|" + action);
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
            List<EngineRelationSuggest.Command> commands = EngineRelationSuggest.Index(warnings ?? new List<string>()).Where(c => c == null || !Games.GameRegistry.IsCompanion(c.Game)).ToList();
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
            // Who has a title at all (the aircraft the catalog knows well).
            foreach (KeyValuePair<string, List<EngineRelationSuggest.Command>> plane in byPlane.Where(p => p.Key.StartsWith("DCS|", StringComparison.OrdinalIgnoreCase)))
            {
                string name = plane.Key.Substring(4);
                int rowsLive;
                if (!LooksLikeAircraft(name, plane.Value.Count) || !live.TryGetValue(plane.Key, out rowsLive) || rowsLive < MinVoterRows)
                    continue;
                foreach (EngineRelationSuggest.Command command in plane.Value)
                {
                    titleVotes.Have(TitleKey(command), name);
                    wordVotes.Have(WordsKey(command), name);
                }
            }
            unsure.Clear();
            twins.Clear();
            newPlanes.Clear();
            notThat.Clear();
            foreach (KeyValuePair<string, List<EngineRelationSuggest.Command>> plane in byPlane.Where(p => p.Key.StartsWith("DCS|", StringComparison.OrdinalIgnoreCase)).OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
            {
                string name = plane.Key.Substring(4);
                int all, alive;
                total.TryGetValue(plane.Key, out all);
                live.TryGetValue(plane.Key, out alive);
                // Known aircraft keep their catalog (manual-checked); only one it does not know, or whose rows are mostly gone.
                if (!LooksLikeAircraft(name, plane.Value.Count) || (all > 0 && alive * 2 >= all))
                    continue;
                newPlanes.Add(name);
                Dictionary<string, double> related = titleVotes.Related(plane.Value.Select(TitleKey), name, CommonTitle);
                Dictionary<string, List<string>> slotActions = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                // The functions the aircraft has from its own rows stay as they are.
                HashSet<string> ownSlots = covered.ContainsKey(plane.Key) ? new HashSet<string>(covered[plane.Key], StringComparer.OrdinalIgnoreCase) : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                HashSet<string> taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (bool words in new[] { false, true })
                {
                    foreach (EngineRelationSuggest.Command command in plane.Value.OrderBy(c => c.Title, StringComparer.OrdinalIgnoreCase).ThenBy(c => c.Id, StringComparer.Ordinal))
                    {
                        if (Contains(usedIds, plane.Key, command.Id) || taken.Contains(command.Id))
                            continue;
                        Vote vote = words ? wordVotes : titleVotes;
                        string voteKey = words ? WordsKey(command) : TitleKey(command);
                        List<KeyValuePair<string, CatalogRow>> slots = vote.Slots(voteKey, name, TwinAgreement);
                        bool any = false;
                        foreach (KeyValuePair<string, CatalogRow> slot in slots)
                        {
                            bool? axis = slotAxis(slot.Key);
                            if (!axis.HasValue || axis.Value != command.IsAxis || ownSlots.Contains(slot.Key))
                                continue;
                            int voters;
                            double share = vote.Share(voteKey, slot.Key, name, out voters);
                            if (share < TwinShare)
                            {
                                notThat.Add(name + "|" + command.Id + "|" + slot.Key);
                                continue;
                            }
                            any = true;
                            twins.Add(name + "|" + command.Id);
                            double kin;
                            if (share < SureShare || (voters < SureAircraft && !(related.TryGetValue(slot.Value.Plane, out kin) && kin >= RelatedShare)))
                                unsure.Add(name + "|" + command.Id);
                            List<string> actions;
                            if (!slotActions.TryGetValue(slot.Key, out actions))
                                slotActions[slot.Key] = actions = new List<string>();
                            actions.Add(command.Id);
                            result.Add(new Derived
                            {
                                Game = "DCS", Plane = name, Slot = slot.Key, Action = command.Id, Status = TwinStatus, FromPlane = slot.Value.Plane, FromAction = slot.Value.Action
                            });
                        }
                        if (any)
                            taken.Add(command.Id);
                    }
                }
                // Several commands for one function: which one is the user's call.
                foreach (List<string> actions in slotActions.Values.Where(a => a.Count > 1))
                    unsure.UnionWith(actions.Select(a => name + "|" + a));
            }
            return result;
        }

        // Title -> the aircraft that have it and, per function, the aircraft that put it there (with the first row).
        private sealed class Vote
        {
            private readonly Dictionary<string, HashSet<string>> planes = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            private readonly Dictionary<string, HashSet<string>> having = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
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

            public void Have(string key, string plane)
            {
                HashSet<string> set;
                if (!having.TryGetValue(key, out set))
                    having[key] = set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                set.Add(plane);
            }

            // Per aircraft the catalog knows: the share of these titles it has too, the common ones left out.
            public Dictionary<string, double> Related(IEnumerable<string> keys, string except, int common)
            {
                Dictionary<string, int> shared = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                int all = 0;
                foreach (string key in keys.Distinct(StringComparer.Ordinal))
                {
                    HashSet<string> set;
                    List<string> who = having.TryGetValue(key, out set) ? set.Where(p => !string.Equals(p, except, StringComparison.OrdinalIgnoreCase)).ToList() : new List<string>();
                    if (who.Count > common)
                        continue;
                    all++;
                    foreach (string plane in who)
                        shared[plane] = (shared.ContainsKey(plane) ? shared[plane] : 0) + 1;
                }
                return shared.ToDictionary(p => p.Key, p => (double)p.Value / all, StringComparer.OrdinalIgnoreCase);
            }

            // The share of the other aircraft with the title that use it for the function, and how many do.
            public double Share(string key, string slot, string except, out int voters)
            {
                voters = PerSlotPlanes(key, slot).Count(p => !string.Equals(p, except, StringComparison.OrdinalIgnoreCase));
                HashSet<string> all;
                int have = having.TryGetValue(key, out all) ? all.Union(planes[key], StringComparer.OrdinalIgnoreCase).Count(p => !string.Equals(p, except, StringComparison.OrdinalIgnoreCase)) : 0;
                return have == 0 ? 1 : (double)voters / have;
            }

            private IEnumerable<string> PerSlotPlanes(string key, string slot)
            {
                Dictionary<string, KeyValuePair<HashSet<string>, CatalogRow>> perSlot;
                KeyValuePair<HashSet<string>, CatalogRow> entry;
                return slots.TryGetValue(key, out perSlot) && perSlot.TryGetValue(slot, out entry) ? entry.Key : new HashSet<string>();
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
