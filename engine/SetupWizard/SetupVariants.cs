#if NET
#nullable disable
#endif
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using JoyPro.DeviceReference;

namespace JoyPro.Setup
{
    // A function that can be mapped several ways (DB\Functions\function-variants.json, tools/function_variants.py).
    public sealed class SetupVariantFamily
    {
        public string Id = string.Empty;
        public string Name = string.Empty;
        public int Rank = 50;                                   // lower = more important (gear 1, flaps 2, speed brake 3)
        public List<string> Toggle = new List<string>();        // one input
        public List<string> Separate = new List<string>();      // two inputs (up / down, extend / retract, on / off)
        public List<string> Cycle = new List<string>();         // next / previous
        public List<string> Positions = new List<string>();     // one input per position of a selector

        public IEnumerable<string> All { get { return Toggle.Concat(Separate).Concat(Cycle).Concat(Positions).Distinct(StringComparer.OrdinalIgnoreCase); } }
    }

    public sealed class SetupVariantTable
    {
        public List<SetupVariantFamily> Families = new List<SetupVariantFamily>();
        public Dictionary<string, string> Aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, SetupVariantFamily> BySlot = new Dictionary<string, SetupVariantFamily>(StringComparer.OrdinalIgnoreCase);

        public static SetupVariantTable Load(string folder, List<string> warnings)
        {
            SetupVariantTable table = new SetupVariantTable();
            string file = Path.Combine(folder ?? string.Empty, "function-variants.json");
            if (!File.Exists(file))
                return table;
            try
            {
                IDictionary<string, object> root = MiniJson.Parse(File.ReadAllText(file, Encoding.UTF8)) as IDictionary<string, object>;
                object value;
                if (root != null && root.TryGetValue("aliases", out value) && value is IDictionary<string, object>)
                {
                    foreach (KeyValuePair<string, object> alias in (IDictionary<string, object>)value)
                        table.Aliases[alias.Key] = Convert.ToString(alias.Value, CultureInfo.InvariantCulture);
                }
                if (root != null && root.TryGetValue("families", out value) && value is List<object>)
                {
                    foreach (IDictionary<string, object> item in ((List<object>)value).OfType<IDictionary<string, object>>())
                    {
                        SetupVariantFamily family = new SetupVariantFamily
                        {
                            Id = Text(item, "id"),
                            Name = Text(item, "name"),
                            Toggle = List(item, "toggle"),
                            Separate = List(item, "separate"),
                            Cycle = List(item, "cycle"),
                            Positions = List(item, "positions")
                        };
                        int rank;
                        if (int.TryParse(Text(item, "rank"), NumberStyles.Integer, CultureInfo.InvariantCulture, out rank))
                            family.Rank = rank;
                        if (family.Id.Length == 0)
                            continue;
                        table.Families.Add(family);
                        foreach (string slot in family.All)
                        {
                            if (!table.BySlot.ContainsKey(slot))
                                table.BySlot[slot] = family;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                if (warnings != null)
                    warnings.Add("function-variants.json could not be read: " + global::JoyPro.Logging.JoyProLocations.ErrorText(ex));
            }
            return table;
        }

        private static string Text(IDictionary<string, object> item, string key)
        {
            object value;
            return item != null && item.TryGetValue(key, out value) && value != null ? Convert.ToString(value, CultureInfo.InvariantCulture).Trim() : string.Empty;
        }

        private static List<string> List(IDictionary<string, object> item, string key)
        {
            object value;
            return item != null && item.TryGetValue(key, out value) && value is List<object>
                ? ((List<object>)value).Select(v => Convert.ToString(v, CultureInfo.InvariantCulture)).Where(v => !string.IsNullOrWhiteSpace(v)).ToList()
                : new List<string>();
        }
    }

    // One way per function and the wheel brakes fitted to the hardware (owner list 2026-11-28, items 13 and 17; the input
    // economy rule: every input must earn its place). Runs once per plan on the catalog's commands, before the demands:
    // - aliases: a second slot of the same function (the A-10C's "TDC Vertical_inv", the F-16's inverted toe brakes) is
    //   that function, so both aircraft share one relation and one input;
    // - wheel brakes: two brake axes (toe brakes) -> left and right; one brake axis (a stick's brake lever) -> ONE "Wheel
    //   brake" relation that brakes both wheels (each aircraft's both-brakes axis, else its left and right axis together);
    //   none -> the "Wheel brake" button. Aircraft that steer on the ground by braking one wheel (taildraggers without
    //   nosewheel steering: P-51D, Bf 109, Fw 190 ...) also get left / right brake buttons when there is room;
    // - families (gear, flaps, speed brake, master arm, master mode ...): exactly one form per aircraft. Short of inputs:
    //   the single-input form (toggle, else the cycle), never separate extend / retract or one button per position;
    //   separate buttons only when the essentials and the important functions fit with room to spare, on a labelled
    //   panel switch or a latched two-way switch (a pair fits one switch), or when the user asks (--action-style).
    public static class SetupVariants
    {
        private static readonly Regex BrakeAxisControl = new Regex(@"\.axis\.brake|brake_lever", RegexOptions.Compiled);
        private static readonly Regex DisplayKind = new Regex(@"^(mfd-osb|ufc-key|ns430)$", RegexOptions.Compiled);
        internal const string BothBrakes = "wheelbrakesanalog";
        private static readonly string[] LeftAxis = { "wheelbrakeleftanalog", "wheelbrakeleftanaloginv" };
        private static readonly string[] RightAxis = { "wheelbrakerightanalog", "wheelbrakerightanaloginv" };
        internal const string LeftButton = "wheelbrakeleft_button";
        internal const string RightButton = "wheelbrakeright_button";

        public sealed class Result
        {
            public List<SetupCommand> Commands = new List<SetupCommand>();
            public List<SetupVariantChoice> Choices = new List<SetupVariantChoice>();
            public List<string> Notes = new List<string>();
            public int BrakeAxes;
            public int Supply;
            public int Need;
            public string NeedAircraft = string.Empty;
            public HashSet<string> Differential = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        public static string NormalizeStyle(string style)
        {
            switch ((style ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "toggle":
                case "single":
                case "compact":
                    return "toggle";
                case "separate":
                case "split":
                case "buttons":
                    return "separate";
                default:
                    return "auto";
            }
        }

        public static Result Apply(SetupRequest request, SetupOptions options)
        {
            Result result = new Result();
            HashSet<string> games = new HashSet<string>(options.Games ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
            List<SetupCommand> all = request.Commands ?? new List<SetupCommand>();
            List<SetupCommand> scope = all.Where(c => games.Contains(c.Game)).ToList();
            HashSet<SetupCommand> drop = new HashSet<SetupCommand>();
            Dictionary<SetupCommand, string> rename = new Dictionary<SetupCommand, string>();
            SetupVariantTable table = request.Variants ?? new SetupVariantTable();
            Func<SetupCommand, string> fn = c => rename.ContainsKey(c) ? rename[c] : c.Function;
            Dictionary<string, List<SetupCommand>> byPlane = scope.GroupBy(c => c.Game + "|" + c.Aircraft, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

            // 1. Aliases: the second slot of one function joins the first (or goes where the aircraft has both).
            foreach (List<SetupCommand> mine in byPlane.Values)
            {
                foreach (SetupCommand command in mine)
                {
                    string target;
                    if (!table.Aliases.TryGetValue(command.Function, out target) || target.Length == 0)
                        continue;
                    if (mine.Any(o => o != command && string.Equals(o.Function, target, StringComparison.OrdinalIgnoreCase)))
                        drop.Add(command);
                    else
                        rename[command] = target;
                }
            }

            // 2. Wheel brakes fitted to the hardware.
            HashSet<string> binding = new HashSet<string>(request.Devices.Where(d => SetupRoles.Binds(d.Role)).Select(d => d.Device), StringComparer.Ordinal);
            List<SetupInput> brakeInputs = request.Inputs.Where(i => i.IsAxis && binding.Contains(i.Device) && BrakeAxisControl.IsMatch(i.Control ?? string.Empty)).ToList();
            bool left = brakeInputs.Any(i => i.Control.Contains("brake_left"));
            bool right = brakeInputs.Any(i => i.Control.Contains("brake_right"));
            int axes = left && right ? 2 : brakeInputs.Count > 0 ? 1 : 0;
            result.BrakeAxes = axes;
            EnsureBothBrakesFunction(request);
            int supply = Supply(request, binding);
            Dictionary<string, int> need = Need(request, options, table, byPlane, drop, fn);
            KeyValuePair<string, int> busiest = need.OrderByDescending(p => p.Value).ThenBy(p => p.Key, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
            int room = supply - busiest.Value;
            result.Supply = supply;
            result.Need = busiest.Value;
            result.NeedAircraft = busiest.Key ?? string.Empty;
            string style = NormalizeStyle(options.ActionStyle);

            List<string> diffPlanes = new List<string>();
            foreach (KeyValuePair<string, List<SetupCommand>> plane in byPlane)
            {
                List<SetupCommand> mine = plane.Value.Where(c => !drop.Contains(c)).ToList();
                List<SetupCommand> l = mine.Where(c => LeftAxis.Contains(fn(c))).ToList();
                List<SetupCommand> r = mine.Where(c => RightAxis.Contains(fn(c))).ToList();
                List<SetupCommand> both = mine.Where(c => fn(c) == BothBrakes).ToList();
                List<SetupCommand> buttons = mine.Where(c => fn(c) == LeftButton || fn(c) == RightButton).ToList();
                if (l.Count + r.Count + both.Count + buttons.Count == 0)
                    continue;
                SetupAircraft known;
                request.Aircraft.TryGetValue(plane.Value[0].Aircraft, out known);
                bool fixedWing = known == null || known.Class == SetupClasses.Fixed;
                // (steers on the ground by braking one wheel: a taildragger without nosewheel steering)
                bool differential = fixedWing && !mine.Any(c => c.Function.StartsWith("nosewheel", StringComparison.OrdinalIgnoreCase)) &&
                                    ((l.Count > 0 && r.Count > 0) || buttons.Select(fn).Distinct().Count() == 2);
                if (differential)
                    result.Differential.Add(plane.Value[0].Aircraft);
                if (axes >= 2)
                {
                    // toe brakes: left and right; an aircraft with one brake lever only (Spitfire, Mi-8: one side in the catalog)
                    // or a both-brakes axis only keeps that one
                    if (l.Count > 0 || r.Count > 0)
                        drop.UnionWith(both);
                    drop.UnionWith(buttons);
                }
                else if (axes == 1)
                {
                    // one brake axis: ONE wheel brake relation for both wheels
                    if (both.Count > 0)
                    {
                        drop.UnionWith(l);
                        drop.UnionWith(r);
                    }
                    else
                    {
                        foreach (SetupCommand c in l.Concat(r))
                            rename[c] = BothBrakes;
                    }
                    if (!differential)
                        drop.UnionWith(buttons);
                    else
                        diffPlanes.Add(plane.Key);
                }
                else
                {
                    // no brake axis: the wheel brake button (an axis command could not go anywhere)
                    drop.UnionWith(l);
                    drop.UnionWith(r);
                    drop.UnionWith(both);
                    if (!differential)
                        drop.UnionWith(buttons);
                    else
                        diffPlanes.Add(plane.Key);
                }
            }

            // 3. One form per family.
            // (a DCS input layer - Default, ground_unit - repeats generic gear / flaps / speed brake commands: where the
            // aircraft of the plan have the function themselves, the layer's copy would take inputs from every aircraft)
            foreach (SetupVariantFamily family in table.Families)
            {
                foreach (KeyValuePair<string, List<SetupCommand>> layer in byPlane)
                {
                    SetupAircraft known;
                    if (!request.Aircraft.TryGetValue(layer.Value[0].Aircraft, out known) || !known.SharedLayer)
                        continue;
                    string game = layer.Value[0].Game;
                    bool aircraftHaveIt = byPlane.Any(p => p.Key != layer.Key && string.Equals(p.Value[0].Game, game, StringComparison.OrdinalIgnoreCase) &&
                                                           request.Aircraft.TryGetValue(p.Value[0].Aircraft, out known) && !known.SharedLayer &&
                                                           p.Value.Any(c => !drop.Contains(c) && family.All.Contains(fn(c), StringComparer.OrdinalIgnoreCase)));
                    if (aircraftHaveIt)
                        drop.UnionWith(layer.Value.Where(c => family.All.Contains(fn(c), StringComparer.OrdinalIgnoreCase)));
                }
            }
            int switches = LatchedSwitches(request, binding);
            Dictionary<string, string> choiceOf = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            List<SetupVariantFamily> families = table.Families.OrderBy(f => f.Rank).ThenBy(f => f.Id, StringComparer.Ordinal).ToList();
            // (the taildraggers' left / right brake buttons count as a family of their own: rank right after the brakes)
            bool diffDone = diffPlanes.Count == 0;
            foreach (SetupVariantFamily family in families)
            {
                if (!diffDone && family.Rank > 4)
                {
                    diffDone = true;
                    DecideDifferential(request, result, byPlane, diffPlanes, drop, fn, style, options, ref room);
                }
                List<KeyValuePair<string, List<SetupCommand>>> planes = byPlane
                    .Select(p => new KeyValuePair<string, List<SetupCommand>>(p.Key, p.Value.Where(c => !drop.Contains(c) && family.All.Contains(fn(c), StringComparer.OrdinalIgnoreCase)).ToList()))
                    .Where(p => p.Value.Count > 0).ToList();
                // (a toggle next to one half of a pair - IL-2's "Air brakes: out/in" and "Air brakes: in" - is two forms too)
                // (any two forms, also a single position next to a cycle - Falcon BMS's radar mode step and one mode switch)
                List<KeyValuePair<string, List<SetupCommand>>> several = planes.Where(p => LooseForms(family, p.Value.Select(fn)) >= 2 || Forms(family, p.Value.Select(fn)).Count >= 2 ||
                                                                                          (p.Value.Select(fn).Any(s => family.Toggle.Contains(s, StringComparer.OrdinalIgnoreCase)) &&
                                                                                           p.Value.Select(fn).Any(s => family.Separate.Contains(s, StringComparer.OrdinalIgnoreCase))) ||
                                                                                          (family.Positions.Count > 0 && p.Value.Select(fn).Count(family.Positions.Contains) >= 2 && Forms(family, p.Value.Select(fn)).Count == 1 && Forms(family, p.Value.Select(fn))[0] == "positions")).ToList();
                if (several.Count == 0)
                    continue;
                string asked = AskedStyle(options, family, request);
                string decided;
                string why;
                if (asked != "auto")
                {
                    decided = asked;
                    why = "you asked for " + (asked == "toggle" ? "one input (toggle / cycle)" : "separate buttons");
                }
                else if (LabelledSwitch(request, binding, family))
                {
                    decided = "separate";
                    why = "a switch of your devices is labelled for it";
                }
                else if (switches > 0 && family.Separate.Count > 0 && family.Rank <= 9)
                {
                    decided = "separate";
                    switches--;
                    why = "both positions fit one latched switch of your devices";
                }
                else
                {
                    int cost = family.Positions.Count > 0 ? Math.Max(1, family.Positions.Count - 1) : 1;
                    if (room >= cost)
                    {
                        decided = "separate";
                        room -= cost;
                        why = "there is room (" + supply.ToString(CultureInfo.InvariantCulture) + " buttons for " + busiest.Value.ToString(CultureInfo.InvariantCulture) + " functions)";
                    }
                    else
                    {
                        decided = "toggle";
                        why = "inputs are short (" + supply.ToString(CultureInfo.InvariantCulture) + " buttons for " + busiest.Value.ToString(CultureInfo.InvariantCulture) +
                              " functions" + (result.NeedAircraft.Length > 0 ? " of " + AircraftGrouping.DisplayName("DCS", result.NeedAircraft.Split('|').Last()) : string.Empty) + ")";
                    }
                }
                choiceOf[family.Id] = decided;
                // (the planner's economy pass: aircraft whose separate buttons took an input a more important function of theirs
                // needed take the single-input form; the others keep the decision)
                HashSet<string> tight = null;
                bool perPlane = decided == "separate" && asked == "auto" && options.SingleInputFor != null && options.SingleInputFor.TryGetValue(family.Id, out tight) && tight.Count > 0;
                if (!perPlane)
                    tight = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                Func<KeyValuePair<string, List<SetupCommand>>, string> decidedOf = p => perPlane && tight.Contains(AircraftGrouping.PlaneOf(p.Value[0].Game, p.Value[0].Aircraft)) ? "toggle" : decided;
                // (every aircraft with the function, also those with one form only - the F-16's speed brake has no toggle in
                // DCS: its note names it, so "one toggle button" never stands over an extend / retract pair, fix 2.7.6)
                Dictionary<string, List<string>> haveOf = planes.ToDictionary(p => p.Key, p => p.Value.Select(fn).Distinct(StringComparer.OrdinalIgnoreCase).ToList(), StringComparer.OrdinalIgnoreCase);
                Dictionary<string, List<string>> keepOf = planes.ToDictionary(p => p.Key, p => several.Any(s => s.Key == p.Key) ? Keep(request, family, haveOf[p.Key], decidedOf(p)) : haveOf[p.Key], StringComparer.OrdinalIgnoreCase);
                // (one form per aircraft as the user sees it: its seats and its _easy variant together - the MiG-15bis has a
                // speed brake toggle, its _easy variant only extend / retract; the toggle for one and the pair for the other
                // put "Speed brake retract [MiG-15bis]" alone on a button next to the MiG-15bis' toggle, fix 2.7.6)
                foreach (IGrouping<string, KeyValuePair<string, List<SetupCommand>>> unit in planes.GroupBy(p => p.Value[0].Game + "|" + AircraftGrouping.PlaneOf(p.Value[0].Game, p.Value[0].Aircraft), StringComparer.OrdinalIgnoreCase)
                             .Where(g => g.Count() > 1))
                {
                    if (unit.Select(p => FormOf(family, keepOf[p.Key])).Distinct(StringComparer.Ordinal).Count() < 2)
                        continue;
                    foreach (string candidate in decidedOf(unit.First()) == "separate" ? new[] { "positions", "separate", "toggle", "cycle" } : new[] { "toggle", "cycle", "separate", "positions" })
                    {
                        List<List<string>> slots = unit.Select(p => FormSlots(family, haveOf[p.Key], candidate)).ToList();
                        if (slots.Any(s => s.Count == 0))
                            continue;
                        int i = 0;
                        foreach (KeyValuePair<string, List<SetupCommand>> member in unit)
                            keepOf[member.Key] = slots[i++];
                        break;
                    }
                }
                Dictionary<string, SetupVariantChoice> byForm = new Dictionary<string, SetupVariantChoice>(StringComparer.Ordinal);
                foreach (KeyValuePair<string, List<SetupCommand>> plane in planes)
                {
                    List<string> have = haveOf[plane.Key];
                    List<string> keep = keepOf[plane.Key];
                    string form = FormOf(family, keep);
                    foreach (SetupCommand c in plane.Value.Where(c => !keep.Contains(fn(c), StringComparer.OrdinalIgnoreCase)))
                        drop.Add(c);
                    SetupVariantChoice choice;
                    // (one input wanted, but the game has no one-button command for this aircraft - or for one of its seats /
                    // variants: its pair)
                    // (a separate pair or positions where one input was decided: the aircraft - or one of its seats / variants -
                    // has no one-button command; a toggle or cycle where separate buttons were decided: no full pair)
                    string mineDecided = decidedOf(plane);
                    string reason = mineDecided == "toggle" && (form == "separate" || form == "positions") ? NoOneButton
                                    : mineDecided == "separate" && (form == "toggle" || form == "cycle") ? NoSeparate
                                    : mineDecided != decided ? NoRoomHere
                                    : why;
                    string key = form + "|" + reason;
                    if (!byForm.TryGetValue(key, out choice))
                        byForm[key] = choice = new SetupVariantChoice { Family = family.Id, Name = family.Name, Form = form, Style = asked == "auto" ? "auto: " + mineDecided : asked, Reason = reason };
                    choice.Aircraft.Add(AircraftGrouping.PlaneOf(plane.Value[0].Game, plane.Value[0].Aircraft));
                    choice.Planes.Add(plane.Value[0].Aircraft);
                    foreach (string slot in have.Where(h => !keep.Contains(h, StringComparer.OrdinalIgnoreCase)))
                    {
                        if (!choice.Dropped.Contains(slot, StringComparer.OrdinalIgnoreCase))
                            choice.Dropped.Add(slot);
                    }
                }
                foreach (SetupVariantChoice choice in byForm.Values)
                {
                    choice.Aircraft = choice.Aircraft.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(a => a, StringComparer.OrdinalIgnoreCase).ToList();
                    choice.Planes = choice.Planes.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(a => a, StringComparer.OrdinalIgnoreCase).ToList();
                    // (the main form of the decision; the others - an aircraft without that form - are named in their note)
                    choice.Exception = !Natural(decided, choice.Form);
                    result.Choices.Add(choice);
                }
            }
            if (!diffDone)
                DecideDifferential(request, result, byPlane, diffPlanes, drop, fn, style, options, ref room);

            foreach (SetupCommand command in all)
            {
                if (drop.Contains(command))
                    continue;
                string target;
                if (rename.TryGetValue(command, out target) && !string.Equals(target, command.Function, StringComparison.OrdinalIgnoreCase))
                {
                    result.Commands.Add(new SetupCommand
                    {
                        Function = target, Game = command.Game, Aircraft = command.Aircraft, Action = command.Action, Hotas = command.Hotas,
                        Frequency = command.Frequency, Status = command.Status, Control = command.Control, Title = command.Title
                    });
                }
                else
                {
                    result.Commands.Add(command);
                }
            }
            if (axes == 1)
                result.Notes.Add("One wheel brake on your one brake axis for both wheels (each aircraft's both-brakes command, else its left and right brake together).");
            else if (axes == 0)
                result.Notes.Add("The wheel brake is a button (no toe brakes or brake lever on your devices).");
            // (the notes of a family: its main form where an aircraft left another form out, and every aircraft that has
            // another form named - never "one toggle button" over an F-16's extend / retract pair; a lone command such as
            // the MiG-29's hold-to-extend is all that aircraft has and needs no note)
            result.Notes.AddRange(NotesOf(result.Choices, request, options).Take(16));
            return result;
        }

        internal static List<string> NotesOf(IEnumerable<SetupVariantChoice> choices, SetupRequest request, SetupOptions options)
        {
            Dictionary<string, int> tierOf;
            SetupImportance.Weights(options.Priorities, request.Aircraft.Values, out tierOf);
            List<SetupVariantChoice> list = choices.Where(c => c.Family != "diffbrake").ToList();
            HashSet<string> noted = new HashSet<string>(list.Where(c => c.Dropped.Count > 0).Select(c => c.Family), StringComparer.OrdinalIgnoreCase);
            return list.Where(c => noted.Contains(c.Family) && (c.Exception ? c.Form != "single-position" : c.Dropped.Count > 0)).Select(c => NoteOf(c, tierOf)).ToList();
        }

        internal const string NoOneButton = "the game has no one-button command for it";
        internal const string NoSeparate = "the game has no separate commands for it";
        internal const string NoRoomHere = "separate buttons would have taken an input a more important function needs";

        // The forms a decision stands for: one input (toggle, cycle, the one position kept) or several (a pair, positions).
        internal static bool Natural(string decided, string form)
        {
            if (form == "none")
                return true;
            return decided == "separate" ? form == "separate" || form == "positions" : form == "toggle" || form == "cycle" || form == "single-position";
        }

        // The slots of one form an aircraft has (none when it has not got that form).
        private static List<string> FormSlots(SetupVariantFamily family, List<string> have, string form)
        {
            switch (form)
            {
                case "toggle":
                    return have.Where(s => family.Toggle.Contains(s, StringComparer.OrdinalIgnoreCase)).Take(1).ToList();
                case "cycle":
                    return have.Where(s => family.Cycle.Contains(s, StringComparer.OrdinalIgnoreCase)).ToList();
                case "separate":
                    List<string> pair = have.Where(s => family.Separate.Contains(s, StringComparer.OrdinalIgnoreCase)).ToList();
                    return pair.Count >= 2 ? pair : new List<string>();
                default:
                    List<string> positions = have.Where(s => family.Positions.Contains(s, StringComparer.OrdinalIgnoreCase)).ToList();
                    return positions.Count >= 2 && positions.Any(p => !family.Separate.Contains(p, StringComparer.OrdinalIgnoreCase)) ? positions : new List<string>();
            }
        }

        // The slots a note's form allows (the plan check compares what was placed with it).
        internal static bool FormAllows(SetupVariantFamily family, string form, string slot)
        {
            switch (form)
            {
                case "toggle": return family.Toggle.Contains(slot, StringComparer.OrdinalIgnoreCase);
                case "cycle": return family.Cycle.Contains(slot, StringComparer.OrdinalIgnoreCase);
                case "separate": return family.Separate.Contains(slot, StringComparer.OrdinalIgnoreCase);
                case "none": return false;
                default: return family.Positions.Contains(slot, StringComparer.OrdinalIgnoreCase) || family.Separate.Contains(slot, StringComparer.OrdinalIgnoreCase);
            }
        }

        private static void DecideDifferential(SetupRequest request, Result result, Dictionary<string, List<SetupCommand>> byPlane, List<string> diffPlanes, HashSet<SetupCommand> drop,
            Func<SetupCommand, string> fn, string style, SetupOptions options, ref int room)
        {
            if (diffPlanes.Count == 0)
                return;
            string asked;
            bool wanted;
            if (options.ActionStyleFor != null && (options.ActionStyleFor.TryGetValue("diffbrake", out asked) || options.ActionStyleFor.TryGetValue("wheel_brakes", out asked)))
                wanted = NormalizeStyle(asked) == "separate";
            else if (style == "separate")
                wanted = true;
            else if (style == "toggle")
                wanted = false;
            else
                wanted = room >= 2;
            if (wanted && style == "auto")
                room -= 2;
            SetupVariantChoice choice = new SetupVariantChoice
            {
                Family = "diffbrake",
                Name = "Wheel brake left / right (steering on the ground)",
                Form = wanted ? "separate" : "none",
                Style = style,
                Reason = wanted ? "the aircraft steer on the ground by braking one wheel, and there is room" : "inputs are short (the one wheel brake input brakes both wheels)"
            };
            foreach (string plane in diffPlanes)
            {
                List<SetupCommand> buttons = byPlane[plane].Where(c => !drop.Contains(c) && (fn(c) == LeftButton || fn(c) == RightButton)).ToList();
                if (buttons.Count == 0)
                    continue;
                choice.Aircraft.Add(AircraftGrouping.PlaneOf(buttons[0].Game, buttons[0].Aircraft));
                if (!wanted)
                {
                    drop.UnionWith(buttons);
                    choice.Dropped = new List<string> { LeftButton, RightButton };
                }
            }
            if (choice.Aircraft.Count > 0)
            {
                choice.Aircraft = choice.Aircraft.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(a => a, StringComparer.OrdinalIgnoreCase).ToList();
                result.Choices.Add(choice);
                if (wanted)
                    result.Notes.Add("Wheel brake left / right buttons for " + string.Join(", ", choice.Aircraft.Take(6)) + " (they steer on the ground by braking one wheel).");
            }
        }

        // The form of a set of kept slots.
        private static string FormOf(SetupVariantFamily family, List<string> keep)
        {
            if (keep.Count == 1 && family.Toggle.Contains(keep[0], StringComparer.OrdinalIgnoreCase))
                return "toggle";
            if (keep.Count > 0 && keep.All(k => family.Cycle.Contains(k, StringComparer.OrdinalIgnoreCase)))
                return "cycle";
            if (keep.Count == 1)
                return "single-position";
            if (keep.All(k => family.Separate.Contains(k, StringComparer.OrdinalIgnoreCase)) && keep.Count == 2)
                return "separate";
            return "positions";
        }

        // "Landing gear: one toggle button; inputs are short (16 buttons for 71 functions of F-16C_50)":
        // clauses the app translates one by one (Services/EngineText.cs).
        // An aircraft with another form is named: "Speed brake: separate buttons for F-16C_50, A-10C II +4; the game has no
        // one-button command for it" (the priority list's aircraft first).
        internal static string NoteOf(SetupVariantChoice choice, Dictionary<string, int> tierOf = null)
        {
            if (!choice.Exception || choice.Aircraft.Count == 0)
                return choice.Name + ": " + FormTitle(choice.Form) + "; " + choice.Reason;
            Func<string, int> tier = plane =>
            {
                int best = int.MaxValue, t;
                foreach (string raw in choice.Planes.Where(p => string.Equals(AircraftGrouping.ParentOf(p), plane, StringComparison.OrdinalIgnoreCase) || string.Equals(p, plane, StringComparison.OrdinalIgnoreCase)))
                {
                    if (tierOf != null && tierOf.TryGetValue(raw, out t) && t >= 0)
                        best = Math.Min(best, t);
                }
                return best;
            };
            List<string> planes = choice.Aircraft.OrderBy(tier).ThenBy(a => a, StringComparer.OrdinalIgnoreCase).ToList();
            string names = string.Join(", ", planes.Take(4)) + (planes.Count > 4 ? " +" + (planes.Count - 4).ToString(CultureInfo.InvariantCulture) : string.Empty);
            return choice.Name + ": " + FormTitle(choice.Form) + " for " + names + "; " + choice.Reason;
        }

        internal static string FormTitle(string form)
        {
            switch (form)
            {
                case "toggle": return "one toggle button";
                case "cycle": return "next / previous";
                case "separate": return "separate buttons";
                case "single-position": return "its most important position only";
                case "none": return "left out";
                default: return "one button per position";
            }
        }

        // How many forms an aircraft has at all: a toggle, any half of a pair, a cycle, any position that is no pair half.
        private static int LooseForms(SetupVariantFamily family, IEnumerable<string> slots)
        {
            List<string> have = slots.ToList();
            return (have.Any(s => family.Toggle.Contains(s, StringComparer.OrdinalIgnoreCase)) ? 1 : 0) +
                   (have.Any(s => family.Separate.Contains(s, StringComparer.OrdinalIgnoreCase)) ? 1 : 0) +
                   (have.Any(s => family.Cycle.Contains(s, StringComparer.OrdinalIgnoreCase)) ? 1 : 0) +
                   (have.Any(s => family.Positions.Contains(s, StringComparer.OrdinalIgnoreCase) && !family.Separate.Contains(s, StringComparer.OrdinalIgnoreCase)) ? 1 : 0);
        }

        private static List<string> Forms(SetupVariantFamily family, IEnumerable<string> slots)
        {
            List<string> have = slots.ToList();
            List<string> forms = new List<string>();
            if (have.Any(s => family.Toggle.Contains(s, StringComparer.OrdinalIgnoreCase)))
                forms.Add("toggle");
            if (have.Count(s => family.Separate.Contains(s, StringComparer.OrdinalIgnoreCase)) >= 2)
                forms.Add("separate");
            if (have.Any(s => family.Cycle.Contains(s, StringComparer.OrdinalIgnoreCase)))
                forms.Add("cycle");
            if (have.Count(s => family.Positions.Contains(s, StringComparer.OrdinalIgnoreCase) && !family.Separate.Contains(s, StringComparer.OrdinalIgnoreCase)) >= 1 && have.Count(s => family.Positions.Contains(s, StringComparer.OrdinalIgnoreCase)) >= 2)
                forms.Add("positions");
            return forms;
        }

        // The slots one aircraft keeps for a family. toggle: the toggle, else the cycle, else the pair (one rocker), else the
        // most important position. separate: every position, else the pair, else the toggle / cycle.
        private static List<string> Keep(SetupRequest request, SetupVariantFamily family, List<string> have, string decided)
        {
            List<string> toggle = have.Where(s => family.Toggle.Contains(s, StringComparer.OrdinalIgnoreCase)).Take(1).ToList();
            List<string> cycle = have.Where(s => family.Cycle.Contains(s, StringComparer.OrdinalIgnoreCase)).ToList();
            List<string> pair = have.Where(s => family.Separate.Contains(s, StringComparer.OrdinalIgnoreCase)).ToList();
            List<string> positions = have.Where(s => family.Positions.Contains(s, StringComparer.OrdinalIgnoreCase)).ToList();
            bool positionsForm = positions.Count >= 2 && positions.Any(p => !family.Separate.Contains(p, StringComparer.OrdinalIgnoreCase));
            if (decided == "separate")
            {
                if (positionsForm)
                    return positions;
                if (pair.Count >= 2)
                    return pair;
                if (toggle.Count > 0)
                    return toggle;
                if (cycle.Count > 0)
                    return cycle;
                return positions.Count > 0 ? positions : have;
            }
            if (toggle.Count > 0)
                return toggle;
            if (cycle.Count > 0)
                return cycle;
            if (pair.Count >= 2)
                return pair;
            if (positions.Count > 0)
                return new List<string> { positions.OrderByDescending(p => Weight(request, p)).ThenBy(p => p, StringComparer.Ordinal).First() };
            return have;
        }

        private static double Weight(SetupRequest request, string slot)
        {
            SetupFunction function;
            if (!request.Functions.TryGetValue(slot, out function))
                return 0;
            return SetupImportance.CategoryWeight(SetupImportance.Category(function)) * SetupImportance.FrequencyWeight(function.Frequency);
        }

        private static string AskedStyle(SetupOptions options, SetupVariantFamily family, SetupRequest request)
        {
            string asked;
            if (options.ActionStyleFor != null && options.ActionStyleFor.Count > 0)
            {
                if (options.ActionStyleFor.TryGetValue(family.Id, out asked) || options.ActionStyleFor.TryGetValue(family.Id.Replace("id:", string.Empty), out asked))
                    return NormalizeStyle(asked);
                foreach (string slot in family.All)
                {
                    SetupFunction function;
                    if (options.ActionStyleFor.TryGetValue(slot, out asked) ||
                        (request.Functions.TryGetValue(slot, out function) && function.MapFunction.Length > 0 && options.ActionStyleFor.TryGetValue(function.MapFunction, out asked)))
                        return NormalizeStyle(asked);
                }
            }
            return NormalizeStyle(options.ActionStyle);
        }

        // A switch printed for one of the family's separate positions (WinWing's LDG GEAR, the Warthog's SPEED BRAKE).
        private static bool LabelledSwitch(SetupRequest request, HashSet<string> binding, SetupVariantFamily family)
        {
            List<SetupFunction> functions = family.Separate.Concat(family.Positions).Select(s =>
            {
                SetupFunction f;
                return request.Functions.TryGetValue(s, out f) ? f : null;
            }).Where(f => f != null && f.Labels.Count > 0).ToList();
            if (functions.Count == 0)
                return false;
            return request.Inputs.Any(i => !i.IsAxis && binding.Contains(i.Device) && !string.IsNullOrWhiteSpace(i.Label) &&
                                           string.Equals(i.Type, "latched", StringComparison.OrdinalIgnoreCase) && functions.Any(f => SetupPhases.LabelNames(f, i.Label)));
        }

        // Momentary buttons and hat directions of the binding devices (latched switches and lever detents apart).
        private static int Supply(SetupRequest request, HashSet<string> binding)
        {
            return request.Inputs.Count(i => !i.IsAxis && binding.Contains(i.Device) && !string.Equals(i.Type, "latched", StringComparison.OrdinalIgnoreCase) &&
                                             !string.Equals(i.Type, "detent", StringComparison.OrdinalIgnoreCase) && (i.Control ?? string.Empty).IndexOf(".detent", StringComparison.Ordinal) < 0 &&
                                             !request.Devices.Any(d => d.Device == i.Device && d.Role == SetupRoles.Pedals));
        }

        // Latched two-way switches (each holds an on / off pair).
        private static int LatchedSwitches(SetupRequest request, HashSet<string> binding)
        {
            return request.Inputs.Where(i => !i.IsAxis && binding.Contains(i.Device) && string.Equals(i.Type, "latched", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(i.Label))
                .Select(i => i.Device + "|" + Regex.Replace(i.Control ?? string.Empty, @"\.[^.]+$", string.Empty)).Distinct(StringComparer.Ordinal).Count();
        }

        // Per aircraft: how many button inputs its functions need with every family in its single-input form (functions used
        // at least occasionally; display keys apart).
        private static Dictionary<string, int> Need(SetupRequest request, SetupOptions options, SetupVariantTable table, Dictionary<string, List<SetupCommand>> byPlane,
            HashSet<SetupCommand> drop, Func<SetupCommand, string> fn)
        {
            Dictionary<string, int> need = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, int> tierOf;
            SetupImportance.Weights(options.Priorities, request.Aircraft.Values, out tierOf);
            bool tiers = options.Priorities != null && options.Priorities.Count > 0;
            foreach (KeyValuePair<string, List<SetupCommand>> plane in byPlane)
            {
                SetupAircraft known;
                string key = plane.Value[0].Aircraft;
                if (request.Aircraft.TryGetValue(key, out known) && known.SharedLayer)
                    continue;
                int tier;
                if (tiers && (!tierOf.TryGetValue(key, out tier) || tier > 0))
                    continue;
                HashSet<string> families = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                int count = 0;
                foreach (string slot in plane.Value.Where(c => !drop.Contains(c)).Select(fn).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    SetupFunction function;
                    // (the important ones: used often, or an in-flight essential; an occasional cockpit switch does not make
                    // the inputs short - it gets a button only when one is left anyway)
                    if (slot == LeftButton || slot == RightButton || !request.Functions.TryGetValue(slot, out function) || function.IsAxis || DisplayKind.IsMatch(function.Kind ?? string.Empty) ||
                        (SetupImportance.FrequencyRank(function.Frequency) < 3 && SetupPlanner.EssentialRank(slot) >= 99))
                        continue;
                    SetupVariantFamily family;
                    if (table.BySlot.TryGetValue(slot, out family))
                    {
                        if (families.Add(family.Id))
                            count++;
                        continue;
                    }
                    count++;
                }
                need[plane.Key] = count;
            }
            return need;
        }

        // The synthetic both-brakes axis where the catalog does not list it.
        private static void EnsureBothBrakesFunction(SetupRequest request)
        {
            if (request.Functions.ContainsKey(BothBrakes))
                return;
            SetupFunction left;
            if (!request.Functions.TryGetValue("wheelbrakeleftanalog", out left))
                return;
            SetupFunction both = left.Copy();
            both.Id = BothBrakes;
            both.Name = "Wheel brake";
            both.CatalogName = "Wheel brake (both, axis)";
            both.MapDir = string.Empty;
            both.Prefs = new List<string> { "stick.axis.brake_lever", "pedals.axis.brake_left", "pedals.axis.brake_right" };
            request.Functions[BothBrakes] = both;
        }
    }
}
