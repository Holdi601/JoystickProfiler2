using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using JoyPro.DeviceReference;
using JoyPro.Setup;

namespace JoyPro.Engine
{
    // (2.7.7) Expand to an aircraft flown with another grip on a base (EngineAircraftGrips, docs/relation-builder.md
    // "Another grip"): a relation of the user is bound to a button number of the grip its aircraft fly with. On another
    // grip that number may be another control, or none. So a function moves by its control's role (trigger, pickle, TMS,
    // DMS, CMS, trim hat, NWS, paddle ...), never by the raw button number:
    //   - the same control on the same number: the target joins the relation as before;
    //   - the control on another number of the target's grip: a new relation "<name> [<aircraft>]" on that input, the
    //     same modifier and groups;
    //   - the target's grip lacks the control: "not placed" with the reason ("the grip has no Pinky lever").
    // Without a grip per aircraft nothing here runs: Expand is exactly as before.
    internal sealed class ExpandGripContext
    {
        private readonly EngineSetupWizard.DeviceChoices choices;
        private readonly Dictionary<string, List<SetupInput>> inputs = new Dictionary<string, List<SetupInput>>(StringComparer.Ordinal);
        private readonly Dictionary<string, List<SetupDevice>> devices = new Dictionary<string, List<SetupDevice>>(StringComparer.Ordinal);
        public readonly string TargetGame;
        public readonly string TargetPlane;
        public readonly bool Active;

        private readonly List<string> targets;
        private Dictionary<string, string> functions;
        // The user's relations on another grip than the target's (EngineExpandGrips.SeparateOtherGrips): the planner's
        // relation of the same name is a new relation for the target, never a join into them.
        public readonly HashSet<string> Separated = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public ExpandGripContext(EngineSetupWizard.DeviceChoices choices, List<string> targets)
        {
            this.choices = choices ?? new EngineSetupWizard.DeviceChoices();
            this.targets = targets ?? new List<string>();
            string target = this.targets.FirstOrDefault() ?? string.Empty;
            TargetGame = EngineRelationFill.GameOf(target);
            TargetPlane = EngineRelationFill.PlaneOf(target);
            Active = EngineAircraftGrips.HasPerAircraft(this.choices.AircraftGrips);
        }

        // The function (knowledge map id) of a line's target commands: the planner's catalog of the targets (read once;
        // the plan's own request reads the same part from the cache).
        public string FunctionOf(EngineExpandLine line)
        {
            if (!string.IsNullOrEmpty(line.Function))
                return line.Function;
            if (functions == null)
            {
                functions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (SetupCommand command in EngineSetupWizard.Catalog(CatalogOptions()).Commands.Where(c => !string.Equals(c.Status, "substitute", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(c.Function)))
                {
                    string game = EngineAutoGroup.IsDcs(command.Game) ? "DCS" : command.Game;
                    string key = SetupPlanner.CommandKey(game, command.Action, game == "DCS" ? command.Aircraft : game);
                    if (!functions.ContainsKey(key))
                        functions[key] = command.Function;
                }
            }
            foreach (EngineExpandCommand command in line.Commands)
            {
                string function;
                if (functions.TryGetValue(SetupPlanner.CommandKey(command.Game, command.Id, command.Plane), out function))
                    return function;
            }
            return string.Empty;
        }

        private SetupOptions CatalogOptions()
        {
            return new SetupOptions
            {
                Games = targets.Select(EngineRelationFill.GameOf).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                OnlyAircraft = targets.Where(t => EngineRelationFill.GameOf(t) == "DCS").Select(EngineRelationFill.PlaneOf).ToList()
            };
        }

        // A DCS input layer (Default, ground units ...): it serves every aircraft and has no grip of its own; a relation's
        // grip is the one its aircraft fly with (the planner put the layers on the first aircraft's grip).
        public bool IsLayer(string game, string plane)
        {
            SetupAircraft known;
            return game == "DCS" && EngineSetupWizard.Catalog(CatalogOptions()).Aircraft.TryGetValue(plane ?? string.Empty, out known) && known.SharedLayer;
        }

        // The choices the target is planned with: its own grips.
        public EngineSetupWizard.DeviceChoices TargetChoices()
        {
            return Active ? choices.ForAircraft(TargetGame, TargetPlane) : choices;
        }

        public string Signature(string game, string plane)
        {
            return EngineAircraftGrips.Signature(choices.Grips, choices.AircraftGrips, game, plane);
        }

        // The grip a device is flown with in an aircraft (catalog id; null = none picked).
        public string GripOf(string device, string game, string plane)
        {
            // (an input layer serves every aircraft: the grip the user's aircraft fly, the target not counted)
            if (IsLayer(game, plane))
                return EngineAircraftGrips.SharedGrip(choices.Grips, choices.AircraftGrips, device, new[] { TargetPlane });
            Dictionary<string, string> grips = EngineAircraftGrips.For(choices.Grips, choices.AircraftGrips, game, plane);
            return grips.Where(g => EngineAircraftGrips.SameDevice(g.Key, device)).Select(g => g.Value).LastOrDefault();
        }

        // The setup's devices and inputs for an aircraft's grips (read once per grip set).
        public List<SetupInput> InputsFor(string game, string plane, out List<SetupDevice> found)
        {
            EngineSetupWizard.DeviceChoices own = choices.ForAircraft(game, plane);
            if (IsLayer(game, plane))
            {
                // (an input layer: the grip the user's aircraft fly on each base, GripOf)
                foreach (string device in EngineAircraftGrips.Merged(choices.AircraftGrips).Keys.Select(k => { string d, a; return EngineAircraftGrips.TrySplit(k, out d, out a) ? d : null; })
                             .Where(d => d != null).Distinct(StringComparer.OrdinalIgnoreCase).ToList())
                {
                    string grip = GripOf(device, game, plane);
                    if (grip != null && !own.Grips.Keys.Any(k => EngineAircraftGrips.SameDevice(k, device)))
                        own.Grips[device] = grip;
                }
            }
            string signature = string.Join(";", own.Grips.OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase).Select(g => g.Key + "=" + g.Value));
            List<SetupInput> list;
            if (!inputs.TryGetValue(signature, out list))
            {
                List<SetupDevice> made = EngineSetupWizard.Devices(own, new List<string>(), out list);
                inputs[signature] = list;
                devices[signature] = made;
            }
            found = devices[signature];
            return list;
        }

        // Where the real target aircraft has a function (cockpit database with the HOTAS equivalences, the planner's
        // "real aircraft" positions): a replica grip has it there.
        private CockpitPositionTable cockpits;

        public List<string> RealPositions(string function)
        {
            if (string.IsNullOrEmpty(function))
                return new List<string>();
            if (cockpits == null)
            {
                cockpits = new CockpitPositionTable();
                cockpits.AddCatalog(Program.LoadCockpitCatalog(), @"DB\Cockpits");
                cockpits.AddEquivalenceFile(EngineSetupWizard.FunctionsFolder(), new List<string>());
            }
            List<string> controls;
            return cockpits.TryGet(TargetGame == "DCS" ? TargetPlane : TargetGame, function, out controls) ? controls : new List<string>();
        }

        // The aircraft of a relation (ticked), other than the target.
        public static List<KeyValuePair<string, string>> AircraftOf(Relation relation, string targetGame, string targetPlane)
        {
            List<KeyValuePair<string, string>> found = new List<KeyValuePair<string, string>>();
            foreach (RelationItem node in (relation == null ? null : relation.NODES) ?? new List<RelationItem>())
            {
                if (node == null)
                    continue;
                string game = string.IsNullOrWhiteSpace(node.Game) ? "DCS" : node.Game;
                if (EngineAutoGroup.IsDcs(game))
                {
                    foreach (KeyValuePair<string, bool> plane in node.AIRCRAFT ?? new Dictionary<string, bool>())
                    {
                        if (plane.Value && !(targetGame == "DCS" && string.Equals(plane.Key, targetPlane, StringComparison.OrdinalIgnoreCase)))
                            found.Add(new KeyValuePair<string, string>("DCS", plane.Key));
                    }
                }
                else if (!string.Equals(game, targetGame, StringComparison.OrdinalIgnoreCase))
                {
                    found.Add(new KeyValuePair<string, string>(game, game));
                }
            }
            return found.Distinct().ToList();
        }
    }

    internal static class EngineExpandGrips
    {
        // A control the catalog names (not a generic "base button 25" JoyPro made up for a number the catalog does not list).
        private static readonly Regex Generic = new Regex(@"\.(base\.button\.in\d+|hat\.pov\d+\.\w+|axis\.extra\d+)$|^panel\.button\.in\d+$", RegexOptions.Compiled);

        public static List<SetupInput> Named(IEnumerable<SetupInput> inputs)
        {
            return inputs.Where(i => !string.IsNullOrEmpty(i.Control) && !Generic.IsMatch(i.Control)).ToList();
        }

        // The input of the target's grip at one of the real aircraft's positions of the function (in their order).
        private static SetupInput ByFunction(List<SetupInput> inputs, string device, List<string> positions)
        {
            foreach (string position in positions)
            {
                SetupInput hit = inputs.FirstOrDefault(i => i.Device == device && !i.IsAxis &&
                                                            (i.Hotas != null && i.Hotas.Count > 0 ? i.Hotas : new List<string> { i.Control }).Any(n => SetupPlanner.SamePosition(n, position)));
                if (hit != null)
                    return hit;
            }
            return null;
        }

        private static string DeviceIn(List<SetupDevice> devices, string profileDevice)
        {
            SetupDevice exact = devices.FirstOrDefault(d => string.Equals(d.Device, profileDevice, StringComparison.OrdinalIgnoreCase));
            if (exact != null)
                return exact.Device;
            List<SetupDevice> same = devices.Where(d => EngineAircraftGrips.SameDevice(d.Device, profileDevice) ||
                                                        string.Equals(DeviceProbe.RemoveGuid(d.Device), DeviceProbe.RemoveGuid(profileDevice), StringComparison.OrdinalIgnoreCase)).ToList();
            return same.Count == 1 ? same[0].Device : null;
        }

        // The grip of the user's relation and of the target differ on its device: its join lines move by the control's role.
        // Returns the lines that became new relations (they go into the profile in memory, so the planner leaves their
        // inputs alone).
        public static List<EngineExpandLine> MapByRole(List<EngineExpandLine> lines, ExpandGripContext context, HashSet<string> names, Func<string, string> label)
        {
            List<EngineExpandLine> moved = new List<EngineExpandLine>();
            if (context == null || !context.Active)
                return moved;
            foreach (EngineExpandLine line in lines.Where(l => l.Kind == "join" && l.Bound && l.Device.Length > 0 && l.Input.Length > 0).ToList())
            {
                Relation relation;
                if (!InternalDataManagement.AllRelations.TryGetValue(line.Relation, out relation) || relation == null)
                    continue;
                List<KeyValuePair<string, string>> own = ExpandGripContext.AircraftOf(relation, context.TargetGame, context.TargetPlane);
                if (own.Count == 0)
                    continue;
                List<KeyValuePair<string, string>> flown = own.Where(a => !context.IsLayer(a.Key, a.Value)).ToList();
                if (flown.Count > 0)
                    own = flown;
                string targetGrip = context.GripOf(line.Device, context.TargetGame, context.TargetPlane);
                // (the grip most of its aircraft fly with on that device)
                IGrouping<string, KeyValuePair<string, string>> source = own.GroupBy(a => context.GripOf(line.Device, a.Key, a.Value) ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                    .OrderByDescending(g => g.Count()).First();
                if (string.Equals(source.Key, targetGrip ?? string.Empty, StringComparison.OrdinalIgnoreCase))
                    continue;
                KeyValuePair<string, string> sample = source.First();
                List<SetupDevice> sourceDevices, targetDevices;
                List<SetupInput> sourceInputs = context.InputsFor(sample.Key, sample.Value, out sourceDevices);
                List<SetupInput> targetInputs = context.InputsFor(context.TargetGame, context.TargetPlane, out targetDevices);
                string sourceDevice = DeviceIn(sourceDevices, line.Device);
                string targetDevice = DeviceIn(targetDevices, line.Device);
                if (sourceDevice == null || targetDevice == null)
                    continue;
                string sourceName = SetupRoles.Short(sourceDevices.First(d => d.Device == sourceDevice));
                string targetName = SetupRoles.Short(targetDevices.First(d => d.Device == targetDevice));
                SetupInput from = Named(sourceInputs).FirstOrDefault(i => i.Device == sourceDevice && string.Equals(i.Input, line.Input, StringComparison.OrdinalIgnoreCase));
                string reason = string.Empty;
                // By the control's role (the same control as on the user's grip) where that is also a place the real target
                // aircraft has the function, or the real aircraft's place is unknown on this grip; else by function (where
                // the real target aircraft has it: the F/A-18C's sensor control switch, not the hat the user's F-16 grip
                // calls DMS).
                string roleInput = from == null ? string.Empty : EngineAircraftGrips.InputForRole(Named(targetInputs), targetDevice, from.Control, out reason);
                List<string> positions = line.IsAxis ? new List<string>() : context.RealPositions(context.FunctionOf(line));
                SetupInput byRole = roleInput.Length == 0 ? null : targetInputs.FirstOrDefault(i => i.Device == targetDevice && string.Equals(i.Input, roleInput, StringComparison.OrdinalIgnoreCase));
                bool roleIsReal = byRole != null && positions.Any(p => SetupPlanner.SamePosition(byRole.Control, p));
                SetupInput real = roleIsReal ? null : ByFunction(Named(targetInputs), targetDevice, positions);
                // (docs/reserved-inputs.md: never onto an input another program listens to)
                SetupInput taken = real != null && real.Reserved.Length > 0 ? real : null;
                if (taken != null)
                    real = null;
                if (byRole != null && byRole.Reserved.Length > 0 && !string.Equals(roleInput, line.Input, StringComparison.OrdinalIgnoreCase))
                {
                    taken = byRole;
                    roleInput = string.Empty;
                }
                string input = real != null ? real.Input : roleInput;
                string how = real != null ? "where the real " + label(line.Target) + " has it: the " + DeviceVocabulary.Describe(real.Control, real.Label)
                    : from != null ? "the " + DeviceVocabulary.Describe(from.Control, string.Empty) : string.Empty;
                if (from == null && real == null)
                    reason = "the " + sourceName + " has no known control on " + DeviceVocabulary.InputName(line.Input);
                if (input.Length > 0 && string.Equals(input, line.Input, StringComparison.OrdinalIgnoreCase))
                {
                    line.Why = "the same place on the " + targetName + " (" + how + ")" + (line.Why.Length > 0 ? "; " + line.Why : string.Empty);
                    continue;
                }
                string relationName = line.Relation;
                if (input.Length == 0)
                {
                    // The target's grip lacks the control: "not placed" with the reason.
                    line.Kind = "unplaced";
                    line.Selected = false;
                    line.Bound = false;
                    line.Why = taken != null
                        ? "\"" + relationName + "\" would be on " + DeviceVocabulary.InputName(taken.Input) + " of the " + targetName + ", which is reserved for " + EngineReservedInputs.ForText(taken.Reserved)
                        : from == null
                        ? "\"" + relationName + "\" is on " + DeviceVocabulary.InputName(line.Input) + ", " + reason + "; in " + label(line.Target) + " you fly the " + targetName
                        : "\"" + relationName + "\" is on the " + DeviceVocabulary.Describe(from.Control, from.Label) + " of the " + sourceName + "; the " + targetName +
                          " you fly in " + label(line.Target) + " has no " + DeviceVocabulary.Describe(from.Control, string.Empty);
                    line.Source = "grip";
                    line.Device = line.Input = line.InputText = string.Empty;
                    continue;
                }
                // The control on another number of the target's grip: a new relation there.
                SetupInput to = targetInputs.First(i => i.Device == targetDevice && string.Equals(i.Input, input, StringComparison.OrdinalIgnoreCase));
                string name = relationName + " [" + label(line.Target) + "]";
                string unique = name;
                for (int i = 2; names.Contains(unique); i++)
                    unique = name + " (" + i.ToString(CultureInfo.InvariantCulture) + ")";
                names.Add(unique);
                string oldInput = line.Input;
                line.Kind = "new";
                line.Relation = unique;
                line.Input = input;
                line.Control = to.Control;
                line.Label = to.Label ?? string.Empty;
                line.InputText = EngineRelationExpand.InputText(line.Device, input, line.Label, line.Modifier);
                line.Groups = (relation.Groups ?? new List<string>()).ToList();
                line.Overlap = new List<string> { context.TargetGame == "DCS" ? context.TargetPlane : context.TargetGame };
                line.Targets = new List<string> { line.Target };
                line.Source = "grip";
                line.Why = "your \"" + relationName + "\" moved for the " + targetName + ": " + how + " is " + DeviceVocabulary.InputName(input) +
                           " there (" + DeviceVocabulary.InputName(oldInput) + " on the " + sourceName + ")";
                moved.Add(line);
            }
            return moved;
        }

        // The new relations made by role into the profile in memory (the planner then leaves their inputs alone); the
        // snapshot of the plan takes them back.
        public static void AddInMemory(IEnumerable<EngineExpandLine> lines)
        {
            foreach (EngineExpandLine line in lines.Where(l => l.Kind == "new" && l.Selected))
            {
                if (InternalDataManagement.AllRelations.ContainsKey(line.Relation))
                    continue;
                Relation relation = new Relation { NAME = line.Relation, ISAXIS = line.IsAxis, Groups = line.Groups.ToList() };
                foreach (EngineExpandCommand command in line.Commands)
                {
                    if (command.Game == "DCS")
                        relation.AddNode(command.Id, "DCS", relation.ISAXIS, command.Plane);
                    else
                        relation.AddNode(command.Id, command.Game, relation.ISAXIS);
                }
                Bind bind = new Bind(relation) { Joystick = line.Device };
                if (line.IsAxis)
                    bind.JAxis = line.Input;
                else
                    bind.JButton = line.Input;
                Modifier modifier;
                if (line.Modifier.Length > 0 && InternalDataManagement.AllModifiers.TryGetValue(line.Modifier, out modifier) && modifier != null)
                    bind.AllReformers.Add(modifier.toReformerString());
                InternalDataManagement.AllRelations[line.Relation] = relation;
                InternalDataManagement.AllBinds[line.Relation] = bind;
            }
        }

        // "<target>|<device without GUID>|<INPUT>|<modifier>": one input in one target.
        public static string Claim(string target, string device, string input, string modifier)
        {
            return (target ?? string.Empty) + "|" + DeviceProbe.RemoveGuid(device ?? string.Empty) + "|" + (input ?? string.Empty).Trim().ToUpperInvariant() + "|" + (modifier ?? string.Empty);
        }

        // A new relation made by role must not do a second thing on its input in the target (a relation of the profile
        // that has the target, another line of the plan): unticked with the reason.
        public static void Guard(List<EngineExpandLine> lines, List<EngineExpandLine> moved, Dictionary<string, string> profileClaims, Func<string, string> label)
        {
            Dictionary<string, string> claimed = new Dictionary<string, string>(profileClaims ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase);
            foreach (EngineExpandLine other in lines.Where(o => o.Selected && (o.Kind == "new" || o.Kind == "join") && !moved.Contains(o) && o.Input.Length > 0))
            {
                string key = Claim(other.Target, other.Device, other.Input, other.Modifier);
                if (!claimed.ContainsKey(key))
                    claimed[key] = other.Relation;
            }
            foreach (EngineExpandLine line in moved.Where(l => l.Kind == "new" && l.Selected))
            {
                string key = Claim(line.Target, line.Device, line.Input, line.Modifier);
                string owner;
                if (claimed.TryGetValue(key, out owner) && !string.Equals(owner, line.Relation, StringComparison.OrdinalIgnoreCase))
                {
                    line.Selected = false;
                    line.Conflict = owner;
                    line.Why = "its input already does \"" + owner + "\" in " + label(line.Target) + "; " + line.Why;
                    continue;
                }
                claimed[key] = line.Relation;
            }
        }

        // The user's relations bound on a base whose grip in their aircraft is not the target's: never joined by the target
        // (their button is another control there) and not in the target's way; what they say about his style (the control
        // he uses for a function) still counts, by the control on his grip.
        public static void SeparateOtherGrips(SetupRequest request, ExpandGripContext context, HashSet<string> targets)
        {
            if (context == null || !context.Active)
                return;
            List<SetupExistingRelation> other = new List<SetupExistingRelation>();
            foreach (SetupExistingRelation existing in request.Existing.Where(e => e.Device.Length > 0 && e.Input.Length > 0 && e.Nodes.Count > 0))
            {
                bool target = existing.Nodes.Any(n =>
                {
                    SetupAircraft known;
                    return targets.Contains((EngineAutoGroup.IsDcs(n.Game) ? "DCS" : n.Game) + "|" + n.Aircraft) || (request.Aircraft.TryGetValue(n.Aircraft, out known) && known.SharedLayer);
                });
                if (target)
                    continue;
                string targetGrip = context.GripOf(existing.Device, context.TargetGame, context.TargetPlane) ?? string.Empty;
                SetupNode first = existing.Nodes[0];
                string game = EngineAutoGroup.IsDcs(first.Game) ? "DCS" : first.Game;
                string ownGrip = context.GripOf(existing.Device, game, first.Aircraft) ?? string.Empty;
                if (string.Equals(ownGrip, targetGrip, StringComparison.OrdinalIgnoreCase))
                    continue;
                other.Add(existing);
                if (existing.Function.Length == 0)
                    continue;
                List<SetupDevice> devices;
                List<SetupInput> inputs = context.InputsFor(game, first.Aircraft, out devices);
                string device = DeviceIn(devices, existing.Device);
                SetupInput from = device == null ? null : Named(inputs).FirstOrDefault(i => i.Device == device && string.Equals(i.Input, existing.Input, StringComparison.OrdinalIgnoreCase));
                if (from == null)
                    continue;
                string id = "your-style:" + existing.Function + ":" + from.Control;
                if (request.Options.Rules.Any(r => r.Id == id))
                    continue;
                request.Options.Rules.Add(new SetupRule { Id = id, Functions = "^" + Regex.Escape(existing.Function) + "$", Controls = "^" + Regex.Escape(from.Control) + "$", Bonus = 2.0 });
            }
            request.Existing.RemoveAll(other.Contains);
            foreach (SetupExistingRelation existing in other)
                context.Separated.Add(existing.Name);
        }
    }
}
