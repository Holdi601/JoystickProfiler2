#if NET
#nullable disable
#endif
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace JoyPro.Setup
{
    // The input economy and sanity check of a plan (owner list 2026-11-28, items 10, 13, 14, 17, 18; docs/auto-setup-eval.md#economy):
    //   a  a function's separate buttons (extend / retract ...) placed while a more important function of that aircraft found no input
    //      and the game has a single-input form (toggle / cycle) for it
    //   b  more than one form of one function placed for one aircraft (toggle + extend + retract)
    //   c  one button per position of a selector placed while inputs are short and the game has a cycle / toggle for it
    //   d  an essential left without an input while a function that is none holds a button of the hands
    //   brakes    left and right wheel brake relations without two brake axes (toe brakes)
    //   pedals    rudder pedals connected but the rudder / toe brakes not on them
    //   unplaced  the not-placed list names what the aircraft already have another way, a DCS input layer only, or a name twice
    //   names     a relation named with the catalog's old spelling (an id or a profile's name) instead of JoyPro's readable name
    //   notes     a plan note on a function's form ("Speed brake: one toggle button") that does not match what was placed for an aircraft
    //   consistency (measure) one function on different inputs for aircraft of one game without a real-position reason
    public sealed class SetupEconomyFinding
    {
        public string Kind = string.Empty;
        public string Plane = string.Empty;
        public string Text = string.Empty;
        public string Family = string.Empty;   // a / b / c: the function family (function-variants.json id)
    }

    public static class SetupEconomy
    {
        public static readonly string[] GateKinds = { "a", "b", "c", "d", "brakes", "pedals", "unplaced", "names", "keys", "knob", "notes" };
        private static readonly Regex HandRole = new Regex("^(main-stick|heli-stick|left-stick|throttle|collective)$", RegexOptions.Compiled);
        private static readonly Regex BrakeAxis = new Regex(@"\.axis\.brake|brake_lever", RegexOptions.Compiled);

        private static string GameOfPlane(SetupPlan plan, string plane)
        {
            SetupQuality quality = plan.Quality.FirstOrDefault(q => string.Equals(q.Aircraft, plane, StringComparison.OrdinalIgnoreCase));
            return quality != null && quality.Game.Length > 0 ? quality.Game : "DCS";
        }

        public static List<SetupEconomyFinding> Check(SetupPlan plan, Dictionary<string, SetupFunction> functions, List<SetupCommand> commands, SetupVariantTable variants, string onlyPlane = null)
        {
            List<SetupEconomyFinding> findings = new List<SetupEconomyFinding>();
            functions = functions ?? new Dictionary<string, SetupFunction>(StringComparer.OrdinalIgnoreCase);
            commands = commands ?? new List<SetupCommand>();
            variants = variants ?? new SetupVariantTable();
            Dictionary<string, SetupDevice> devices = plan.Devices.GroupBy(d => d.Device, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
            List<SetupPlanRelation> placed = plan.Placed.Where(r => !r.Kept).ToList();
            HashSet<string> layers = new HashSet<string>(new[] { "Default", "ground_unit", "NS430", "RadioVoIP", "VoiceChat" }, StringComparer.OrdinalIgnoreCase);
            Func<SetupPlanRelation, SetupFunction> fn = r =>
            {
                SetupFunction f;
                return r.Function.Length > 0 && functions.TryGetValue(r.Function, out f) ? f : null;
            };
            Func<string, string> slotOf = s =>
            {
                string target;
                return variants.Aliases.TryGetValue(s ?? string.Empty, out target) ? target : s ?? string.Empty;
            };
            List<string> planes = placed.SelectMany(r => r.Aircraft).Concat(plan.NotPlaced.SelectMany(n => n.Aircraft))
                .Where(a => !layers.Contains(a) && !AircraftGrouping.IsPseudoSeat(a)).Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(a => onlyPlane == null || string.Equals(a, onlyPlane, StringComparison.OrdinalIgnoreCase)).OrderBy(a => a, StringComparer.OrdinalIgnoreCase).ToList();
            List<SetupInput> binding = plan.Inputs.Where(i => devices.ContainsKey(i.Device) && SetupRoles.Binds(devices[i.Device].Role)).ToList();
            List<SetupInput> brakes = binding.Where(i => i.IsAxis && BrakeAxis.IsMatch(i.Control ?? string.Empty)).ToList();
            int brakeAxes = brakes.Any(i => i.Control.Contains("brake_left")) && brakes.Any(i => i.Control.Contains("brake_right")) ? 2 : brakes.Count > 0 ? 1 : 0;
            SetupDevice pedals = plan.Devices.FirstOrDefault(d => d.Role == SetupRoles.Pedals);
            bool pedalRudder = pedals != null && binding.Any(i => i.Device == pedals.Device && i.IsAxis && (i.Control ?? string.Empty).StartsWith("pedals.axis.rudder", StringComparison.Ordinal));

            foreach (string plane in planes)
            {
                List<SetupPlanRelation> mine = placed.Where(r => r.Aircraft.Contains(plane, StringComparer.OrdinalIgnoreCase)).ToList();
                List<SetupNotPlaced> missing = plan.NotPlaced.Where(n => n.Aircraft.Contains(plane, StringComparer.OrdinalIgnoreCase)).ToList();
                HashSet<string> available = new HashSet<string>(commands.Where(c => string.Equals(c.Aircraft, plane, StringComparison.OrdinalIgnoreCase)).Select(c => slotOf(c.Function)), StringComparer.OrdinalIgnoreCase);
                Action<string, string> report = (kind, text) => findings.Add(new SetupEconomyFinding { Kind = kind, Plane = plane, Text = text });

                // b, a, c: the forms of each family
                foreach (SetupVariantFamily family in variants.Families)
                {
                    List<SetupPlanRelation> members = mine.Where(r => family.All.Contains(slotOf(r.Function), StringComparer.OrdinalIgnoreCase)).ToList();
                    if (members.Count == 0)
                    {
                        // notes: a note that names this aircraft for a form while nothing of the function was placed for it
                        // (walkthrough 2.7.6: "Speed brake for F-16C: separate buttons" with neither extend nor retract placed)
                        // (the user's own binds count as placed)
                        SetupVariantChoice named = plan.Variants.FirstOrDefault(v => string.Equals(v.Family, family.Id, StringComparison.OrdinalIgnoreCase) && v.Planes.Contains(plane, StringComparer.OrdinalIgnoreCase));
                        if (named != null && !plan.Placed.Any(r => r.Kept && r.Aircraft.Contains(plane, StringComparer.OrdinalIgnoreCase) && family.All.Contains(slotOf(r.Function), StringComparer.OrdinalIgnoreCase)))
                            findings.Add(new SetupEconomyFinding { Kind = "notes", Plane = plane, Family = family.Id,
                                                                   Text = family.Name + ": the plan says " + SetupVariants.FormTitle(named.Form) + " for this aircraft but placed none of it" });
                        continue;
                    }
                    List<string> slots = members.Select(r => slotOf(r.Function)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                    bool toggle = slots.Any(s => family.Toggle.Contains(s, StringComparer.OrdinalIgnoreCase));
                    bool cycle = slots.Any(s => family.Cycle.Contains(s, StringComparer.OrdinalIgnoreCase));
                    List<string> multi = slots.Where(s => family.Separate.Contains(s, StringComparer.OrdinalIgnoreCase) || family.Positions.Contains(s, StringComparer.OrdinalIgnoreCase)).ToList();
                    int forms = (toggle ? 1 : 0) + (cycle ? 1 : 0) + (multi.Count > 0 ? 1 : 0);
                    if (forms > 1)
                        report("b", family.Name + ": " + string.Join(" + ", members.Select(r => r.Name).Distinct()));
                    // (one half of a separate pair without the other: a button that does half a job)
                    // (the other half as a relation of the plan: a command the catalog also files elsewhere went there)
                    bool otherHalf = plan.Relations.Any(r => r.Aircraft.Contains(plane, StringComparer.OrdinalIgnoreCase) && family.Separate.Contains(slotOf(r.Function), StringComparer.OrdinalIgnoreCase) && !multi.Contains(slotOf(r.Function), StringComparer.OrdinalIgnoreCase));
                    // (the other half kept as the user's own bind counts as placed)
                    bool otherKept = plan.Placed.Any(r => r.Kept && r.Aircraft.Contains(plane, StringComparer.OrdinalIgnoreCase) && family.Separate.Contains(slotOf(r.Function), StringComparer.OrdinalIgnoreCase));
                    if (family.Positions.Count == 0 && multi.Count == 1 && otherHalf && !otherKept && !toggle && !cycle)
                        report("b", family.Name + ": only " + members.First(r => multi.Contains(slotOf(r.Function), StringComparer.OrdinalIgnoreCase)).Name + " (its other half has no input)");
                    // notes: what the plan's note says for this aircraft ("Speed brake: one toggle button") is what was placed
                    // (fix 2.7.6: the F-16 had no note of its own and got extend + retract under "one toggle button")
                    List<SetupVariantChoice> said = plan.Variants.Where(v => string.Equals(v.Family, family.Id, StringComparison.OrdinalIgnoreCase)).ToList();
                    if (said.Count > 0)
                    {
                        SetupVariantChoice mineSaid = said.FirstOrDefault(v => v.Planes.Contains(plane, StringComparer.OrdinalIgnoreCase)) ??
                                                      (said.Any(v => v.Planes.Count > 0) ? null : said.FirstOrDefault(v => v.Aircraft.Contains(AircraftGrouping.ParentOf(plane), StringComparer.OrdinalIgnoreCase)));
                        SetupVariantChoice main = said.FirstOrDefault(v => !v.Exception);
                        if (mineSaid == null && main != null && slots.Any(s => !SetupVariants.FormAllows(family, main.Form, s)))
                            findings.Add(new SetupEconomyFinding { Kind = "notes", Plane = plane, Family = family.Id,
                                                                   Text = family.Name + ": the plan says " + SetupVariants.FormTitle(main.Form) + " but placed " + string.Join(" + ", members.Select(r => r.Name).Distinct()) + " and no note names this aircraft" });
                        else if (mineSaid != null && slots.Any(s => !SetupVariants.FormAllows(family, mineSaid.Form, s)))
                            findings.Add(new SetupEconomyFinding { Kind = "notes", Plane = plane, Family = family.Id,
                                                                   Text = family.Name + ": the plan says " + SetupVariants.FormTitle(mineSaid.Form) + " for this aircraft but placed " + string.Join(" + ", members.Select(r => r.Name).Distinct()) });
                    }
                    // (the single-input form must be there for the whole aircraft as the user sees it - its seats and _easy
                    // variant too: the MiG-15bis' toggle does not help its _easy variant, both keep the pair, fix 2.7.6)
                    string parent = AircraftGrouping.ParentOf(plane);
                    List<HashSet<string>> unit = commands.Where(c => !string.Equals(c.Aircraft, plane, StringComparison.OrdinalIgnoreCase) && string.Equals(AircraftGrouping.ParentOf(c.Aircraft), parent, StringComparison.OrdinalIgnoreCase) &&
                                                                     family.All.Contains(slotOf(c.Function), StringComparer.OrdinalIgnoreCase))
                        .GroupBy(c => c.Aircraft, StringComparer.OrdinalIgnoreCase).Select(g => new HashSet<string>(g.Select(c => slotOf(c.Function)), StringComparer.OrdinalIgnoreCase)).ToList();
                    Func<HashSet<string>, bool> single = set => set.Any(s => family.Toggle.Contains(s, StringComparer.OrdinalIgnoreCase) || family.Cycle.Contains(s, StringComparer.OrdinalIgnoreCase));
                    bool singleAvailable = single(available) && unit.All(single);
                    // (a pair on the two positions of one latched switch, or on a switch printed for it, costs no button)
                    bool onSwitch = members.Where(r => multi.Contains(slotOf(r.Function), StringComparer.OrdinalIgnoreCase))
                        .All(r => IsLabelled(binding, r) || binding.Any(i => i.Device == r.Device && string.Equals(i.Input, r.Input, StringComparison.OrdinalIgnoreCase) && string.Equals(i.Type, "latched", StringComparison.OrdinalIgnoreCase)));
                    if (multi.Count >= 2 && singleAvailable && !onSwitch)
                    {
                        double least = members.Where(r => multi.Contains(slotOf(r.Function), StringComparer.OrdinalIgnoreCase)).Min(r => r.Importance);
                        // (the camera detent of a trigger has its own control or none: no button would take it)
                        // (a hat set member - trim, TMS - would not take a plain button the extra form holds)
                        bool onHats = members.Where(r => multi.Contains(slotOf(r.Function), StringComparer.OrdinalIgnoreCase)).All(r => (r.Control ?? string.Empty).Contains(".hat."));
                        SetupNotPlaced more = missing.Where(n => n.Importance > least && !IsAxis(functions, n.Function) && n.Function != "trigger1ststage" &&
                                                                 !n.Reason.StartsWith("the aircraft already have it", StringComparison.Ordinal) && (onHats || !NeedsHat(functions, n.Function)))
                            .OrderByDescending(n => n.Importance).FirstOrDefault();
                        if (more != null)
                        {
                            bool selector = multi.Any(s => family.Positions.Contains(s, StringComparer.OrdinalIgnoreCase) && !family.Separate.Contains(s, StringComparer.OrdinalIgnoreCase)) || multi.Count >= 3;
                            findings.Add(new SetupEconomyFinding { Kind = selector ? "c" : "a", Plane = plane, Family = family.Id,
                                                                   Text = family.Name + " on " + multi.Count + " buttons while " + more.Relation + " found no input (the game has a toggle / cycle)" });
                        }
                    }
                }

                // d: an in-flight essential (the eval's essentials: gun, release, countermeasures, brakes, trim, target, look,
                // gear, flaps, speed brake, PTT) without an input while a function that is none holds an unshifted hand
                // button it could use (a set member needs a hat direction; the countermeasures take any grip button)
                // (a hat set member - trim, TMS, snap views - goes with its set on one hat, the set rules judge it; the CMS
                // program select / jammer directions are no dispensing essential)
                // (the eval's essentials: the trim is the pitch / roll trim hat - a rudder trim is no in-flight essential)
                foreach (SetupNotPlaced miss in missing.Where(n => SetupPlanner.EssentialRank(n.Function) < 99 && n.Function != "trigger1ststage" && !IsAxis(functions, n.Function) &&
                                                                  !n.Function.StartsWith("trimrudder", StringComparison.Ordinal) &&
                                                                  !NeedsHat(functions, n.Function) && !(n.Function.StartsWith("cms_", StringComparison.Ordinal) && n.Function != "cms_fwd_start_program_or_just_flare" && n.Function != "cms_aft_panic_or_just_chaff") &&
                                                                  !n.Reason.StartsWith("the aircraft already have it", StringComparison.Ordinal)))
                {
                    SetupFunction missed;
                    bool set = functions.TryGetValue(miss.Function, out missed) && missed.Group.Length > 0 && !miss.Function.StartsWith("cms_", StringComparison.Ordinal);
                    SetupPlanRelation lesser = mine.Where(r => !r.IsAxis && r.Modifier.Length == 0 && devices.ContainsKey(r.Device) && HandRole.IsMatch(devices[r.Device].Role) &&
                                                               (SetupPlanner.IsGrip(r.Control ?? string.Empty) || devices[r.Device].Role == SetupRoles.Throttle || devices[r.Device].Role == SetupRoles.Collective) &&
                                                               !Essential(functions, r) && r.Importance < miss.Importance && !IsLabelled(binding, r) &&
                                                               (!set || (r.Control ?? string.Empty).Contains(".hat.")) && !(r.Control ?? string.Empty).Contains(".trigger.") &&
                                                               !(r.Control ?? string.Empty).Contains("weapon_release") && !(r.Control ?? string.Empty).Contains(".detent"))
                        .OrderBy(r => r.Importance).FirstOrDefault();
                    if (lesser != null)
                        report("d", miss.Relation + " found no input while " + lesser.Name + " holds " + lesser.Control);
                }

                // brakes
                bool leftAxis = plan.Placed.Any(r => r.IsAxis && r.Aircraft.Contains(plane, StringComparer.OrdinalIgnoreCase) && r.Function.StartsWith("wheelbrake", StringComparison.OrdinalIgnoreCase) && !r.Function.Contains("right"));
                bool rightAxis = plan.Placed.Any(r => r.IsAxis && r.Aircraft.Contains(plane, StringComparer.OrdinalIgnoreCase) && r.Function.StartsWith("wheelbrakeright", StringComparison.OrdinalIgnoreCase));
                List<SetupPlanRelation> brakeRelations = plan.Relations.Where(r => r.IsAxis && r.Aircraft.Contains(plane, StringComparer.OrdinalIgnoreCase) && Regex.IsMatch(r.Function ?? string.Empty, "^wheelbrake(left|right)analog")).ToList();
                if (brakeAxes < 2 && brakeRelations.Select(r => r.Function.StartsWith("wheelbrakeleft", StringComparison.OrdinalIgnoreCase)).Distinct().Count() == 2)
                    report("brakes", "left and right wheel brake relations with " + brakeAxes + " brake axis/axes: " + string.Join(", ", brakeRelations.Select(r => r.Name).Distinct()));

                // pedals (the user's own binds count: a kept rudder on the pedals is on the pedals)
                List<SetupPlanRelation> withKept = plan.Placed.Where(r => r.Aircraft.Contains(plane, StringComparer.OrdinalIgnoreCase)).ToList();
                if (pedals != null && pedalRudder && available.Contains("rudder"))
                {
                    SetupPlanRelation rudder = withKept.FirstOrDefault(r => r.Function == "rudder" || r.Function == "space_yaw");
                    if (rudder == null || rudder.Device != pedals.Device)
                        report("pedals", "rudder pedals connected but the rudder is " + (rudder == null ? "not placed" : "on " + rudder.Control));
                }
                if (pedals != null && brakeAxes == 2 && brakes.All(i => i.Device == pedals.Device) && (available.Contains("wheelbrakeleftanalog") || available.Contains("wheelbrakerightanalog")) && !(leftAxis || rightAxis))
                    report("pedals", "toe brakes on the pedals but no wheel brake axis on them");

                // unplaced
                foreach (SetupNotPlaced miss in missing)
                {
                    if (miss.Reason.StartsWith("the aircraft already have it on another input", StringComparison.Ordinal))
                        report("unplaced", miss.Relation + ": listed although the aircraft have it another way (" + miss.Reason + ")");
                }
            }
            if (onlyPlane == null)
            {
                foreach (IGrouping<string, SetupNotPlaced> twice in plan.NotPlaced.GroupBy(n => SetupPlanner.BareName(n.Relation), StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
                    findings.Add(new SetupEconomyFinding { Kind = "unplaced", Text = twice.Key + " listed " + twice.Count() + " times" });
                foreach (SetupNotPlaced miss in plan.NotPlaced.Where(n => n.Aircraft.Count > 0 && n.Aircraft.All(a => layers.Contains(a) || AircraftGrouping.IsPseudoSeat(a))))
                    findings.Add(new SetupEconomyFinding { Kind = "unplaced", Text = miss.Relation + ": only " + string.Join(", ", miss.Aircraft) + " (an input layer or AI menu, no aircraft)" });
                // names
                foreach (SetupPlanRelation relation in plan.Relations.Where(r => !r.Kept && !r.Existing))
                {
                    SetupFunction f = fn(relation);
                    string bare = SetupPlanner.BareName(relation.Name);
                    if (f != null && f.CatalogName.Length > 0 && !string.Equals(f.CatalogName, f.Name, StringComparison.Ordinal) && string.Equals(bare, f.CatalogName, StringComparison.Ordinal))
                        findings.Add(new SetupEconomyFinding { Kind = "names", Text = relation.Name + " (JoyPro's name: " + f.Name + ")" });
                }
                // knob: the two turns of one knob hold two unrelated functions of one aircraft (the kneeboard and the flood lights)
                foreach (IGrouping<string, SetupPlanRelation> knob in placed.Where(r => !r.IsAxis && SetupPlanner.KnobTurn.IsMatch(r.Control ?? string.Empty))
                             .GroupBy(r => r.Device + "|" + Regex.Replace(r.Control, @"\.(cw|ccw)$", string.Empty) + "|" + r.Modifier, StringComparer.Ordinal))
                {
                    List<SetupPlanRelation> cw = knob.Where(r => r.Control.EndsWith(".cw", StringComparison.Ordinal)).ToList();
                    List<SetupPlanRelation> ccw = knob.Where(r => r.Control.EndsWith(".ccw", StringComparison.Ordinal)).ToList();
                    foreach (SetupPlanRelation one in cw)
                        foreach (SetupPlanRelation other in ccw.Where(o => o.Aircraft.Intersect(one.Aircraft, StringComparer.OrdinalIgnoreCase).Any()))
                        {
                            SetupFunction f = fn(one), g = fn(other);
                            bool pair = f != null && g != null && (f.Id == g.Id || (f.PairGroup.Length > 0 && f.PairGroup.Split(':')[0] == g.PairGroup.Split(':')[0]) ||
                                                                   (f.MapFunction.Length > 0 && f.MapFunction == g.MapFunction));
                            if (!pair)
                                findings.Add(new SetupEconomyFinding { Kind = "knob", Text = one.Name + " and " + other.Name + " on one knob (" + knob.Key.Split('|')[1] + ")" });
                        }
                }
                // keys: a cockpit keypad's key on an input that names another key (digits on digits, ENTER on ENT, A on A)
                foreach (SetupPlanRelation key in placed.Where(r => SetupKeyboard.KeyOf(r.Function).Length > 0))
                {
                    string wanted = SetupKeyboard.KeyOf(key.Function);
                    SetupInput input = plan.Inputs.FirstOrDefault(i => i.Device == key.Device && string.Equals(i.Input, key.Input, StringComparison.OrdinalIgnoreCase));
                    string named = KeyNamed(input, key.Control);
                    if (named.Length > 0 && !string.Equals(named, wanted, StringComparison.OrdinalIgnoreCase))
                        findings.Add(new SetupEconomyFinding { Kind = "keys", Text = key.Name + " on " + (input != null && !string.IsNullOrWhiteSpace(input.Label) ? "the key \"" + input.Label + "\"" : key.Control) });
                }
                // consistency (measure)
                foreach (IGrouping<string, SetupPlanRelation> same in placed.Where(r => r.Function.Length > 0).GroupBy(r => (r.IsAxis ? "a|" : "b|") + SetupPlanner.BareName(r.Name) + "|" + GameOf(r), StringComparer.OrdinalIgnoreCase))
                {
                    List<string> inputs = same.Where(r => !(r.RealKnown && r.RealMatch >= 0.5)).Select(r => r.Device + "|" + r.Input + "|" + r.Modifier).Distinct(StringComparer.Ordinal).ToList();
                    if (inputs.Count > 1)
                        findings.Add(new SetupEconomyFinding { Kind = "consistency", Text = SetupPlanner.BareName(same.First().Name) + " on " + inputs.Count + " inputs" });
                }
            }
            // E9 (fix 2.7.6, walkthrough 2) A note on a function's form names only aircraft that got that form placed, its
            // most important position only where the aircraft has several positions, and display names, never ids.
            if (onlyPlane == null)
            {
                foreach (string note in plan.Notes)
                {
                    SetupVariantFamily family = variants.Families.FirstOrDefault(f => note.StartsWith(f.Name + ": ", StringComparison.Ordinal));
                    if (family == null)
                        continue;
                    if (Regex.IsMatch(note, @"of [A-Za-z0-9-]+_[A-Za-z0-9_]+\)"))
                        findings.Add(new SetupEconomyFinding { Kind = "notes", Family = family.Id, Text = "the note names an aircraft by its id: " + note });
                    Match named = Regex.Match(note, @"^[^:]+: [^;]*? for (?<who>[^;]+);");
                    if (!named.Success)
                        continue;
                    foreach (string who in named.Groups["who"].Value.Split(',').Select(w => Regex.Replace(w.Trim(), @"\s*\+\d+$", string.Empty)).Where(w => w.Length > 0))
                    {
                        List<string> keys = planes.Where(a => string.Equals(AircraftGrouping.DisplayName(GameOfPlane(plan, a), a), who, StringComparison.OrdinalIgnoreCase) ||
                                                              string.Equals(AircraftGrouping.ParentOf(a), who, StringComparison.OrdinalIgnoreCase)).ToList();
                        if (keys.Count == 0)
                            continue;
                        if (!plan.Placed.Any(r => r.Aircraft.Any(a => keys.Contains(a, StringComparer.OrdinalIgnoreCase)) && family.All.Contains(slotOf(r.Function), StringComparer.OrdinalIgnoreCase)))
                            findings.Add(new SetupEconomyFinding { Kind = "notes", Plane = keys[0], Family = family.Id, Text = family.Name + ": the note names " + who + " but none of it was placed for it" });
                        else if (note.StartsWith(family.Name + ": " + SetupVariants.FormTitle("single-position"), StringComparison.Ordinal) &&
                                 commands.Where(c => keys.Contains(c.Aircraft, StringComparer.OrdinalIgnoreCase) && family.Positions.Contains(slotOf(c.Function), StringComparer.OrdinalIgnoreCase)).Select(c => slotOf(c.Function)).Distinct(StringComparer.OrdinalIgnoreCase).Count() <= 1)
                            findings.Add(new SetupEconomyFinding { Kind = "notes", Plane = keys[0], Family = family.Id, Text = family.Name + ": \"its most important position only\" for " + who + ", which has no other position" });
                    }
                }
            }
            return findings;
        }

        // The keypad key an input names: its keypad position (panel.key.7, the keyboard's Num7 / A) or the first word of its
        // label ("7 MARK", "ENTR", "CLR"); empty when it names none (an unlabelled button).
        private static string KeyNamed(SetupInput input, string control)
        {
            string alias = SetupKeyboard.Alias(control);
            string position = alias.Length > 0 ? alias : (control ?? string.Empty).StartsWith("panel.key.", StringComparison.Ordinal) ? control : string.Empty;
            if (position.Length > 0)
                return Canonical(position.Substring("panel.key.".Length));
            string label = input == null ? string.Empty : (input.Label ?? string.Empty).Trim();
            Match first = Regex.Match(label, @"^([0-9]|[A-Z]|ENTR?|ENTER|CLR|CLEAR)(\s|/|$)");
            return first.Success ? Canonical(first.Groups[1].Value) : string.Empty;
        }

        private static string Canonical(string key)
        {
            string k = (key ?? string.Empty).ToUpperInvariant();
            return k == "ENT" || k == "ENTR" ? "ENTER" : k == "CLR" ? "CLEAR" : k;
        }

        private static string GameOf(SetupPlanRelation relation)
        {
            return relation.Nodes.Select(n => string.IsNullOrWhiteSpace(n.Game) ? "DCS" : n.Game).FirstOrDefault() ?? "DCS";
        }

        // A member of a hat set (trim, TMS, DMS, slew, snap views): it goes on a hat direction; the countermeasures take any button.
        private static bool NeedsHat(Dictionary<string, SetupFunction> functions, string function)
        {
            SetupFunction f;
            return function != null && functions.TryGetValue(function, out f) && f.Group.Length > 0 && !f.IsAxis && !function.StartsWith("cms_", StringComparison.Ordinal);
        }

        private static bool IsAxis(Dictionary<string, SetupFunction> functions, string function)
        {
            SetupFunction f;
            return function != null && functions.TryGetValue(function, out f) && f.IsAxis;
        }

        private static bool Essential(Dictionary<string, SetupFunction> functions, SetupPlanRelation relation)
        {
            SetupFunction f;
            string frequency = relation.Function.Length > 0 && functions.TryGetValue(relation.Function, out f) ? f.Frequency : "occasional";
            // (flight controls and weapons used often count too: what holds an input for them is no waste)
            return SetupImportance.Essential(relation.Category, frequency) || SetupPlanner.EssentialRank(relation.Function) < 99;
        }

        // A printed label owns its switch: the function there is where it belongs, whatever its rank.
        private static bool IsLabelled(List<SetupInput> inputs, SetupPlanRelation relation)
        {
            return relation.Label.Length > 0 || inputs.Any(i => i.Device == relation.Device && string.Equals(i.Input, relation.Input, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(i.Label) &&
                                                                (i.Control ?? string.Empty).StartsWith("panel", StringComparison.Ordinal));
        }
    }
}
