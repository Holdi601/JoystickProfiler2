using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using JoyPro.Setup;

namespace JoyPro.Engine
{
    // (2.7.7) A grip per aircraft in the Setup wizard's plan (EngineAircraftGrips, docs/setup-wizard.md "A grip per
    // aircraft"). Without a grip of its own for any aircraft the plan is made exactly as before. Else the aircraft that fly
    // with the same grips are planned together, each set on its own grip's inputs, and the plans are joined:
    //   - the common set (every aircraft without a grip of its own, the DCS input layers and the other games) first;
    //   - each other set with the common plan's layer relations and modifiers as the user's own (their inputs are taken
    //     in every aircraft of the game), its relations of its own aircraft only;
    //   - a relation of the profile is never joined by an aircraft of another grip (its input is another control there);
    //   - a new relation whose name another relation has already gets its aircraft in the name ("TMS up [F/A-18C]").
    // The plan keeps the grips (SetupPlan.AircraftGrips: the pictures of those aircraft use them) and the answers
    // (SetupPlan.GripAnswers: setup apply keeps them in the profile).
    internal static class EngineSetupPerGrip
    {
        // The name a layer relation gets in the plan of another grip where its input is another control (never joined there).
        private const string OtherGripMark = "on the common grip";

        public static SetupPlan Plan(EngineSetupWizard.DeviceChoices choices, List<SetupDevice> devices, List<SetupInput> inputs, SetupRequest request,
                                     List<string> cockpitFiles, List<string> warnings)
        {
            if (!EngineAircraftGrips.HasPerAircraft(choices.AircraftGrips))
            {
                SetupPlan single = SetupPlanner.Plan(request);
                Keep(single, choices);
                return single;
            }

            // The aircraft of the plan by the grips they fly with ("" = the common grips).
            Dictionary<string, List<SetupCommand>> bySignature = new Dictionary<string, List<SetupCommand>>(StringComparer.Ordinal);
            HashSet<string> layers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (IGrouping<string, SetupCommand> plane in request.Commands.GroupBy(c => c.Game + "|" + c.Aircraft, StringComparer.OrdinalIgnoreCase))
            {
                SetupCommand first = plane.First();
                SetupAircraft known;
                bool layer = request.Aircraft.TryGetValue(first.Aircraft, out known) && known.SharedLayer;
                if (layer)
                    layers.Add(plane.Key);
                string signature = layer ? string.Empty : EngineAircraftGrips.Signature(choices.Grips, choices.AircraftGrips, first.Game, first.Aircraft);
                List<SetupCommand> list;
                if (!bySignature.TryGetValue(signature, out list))
                    bySignature[signature] = list = new List<SetupCommand>();
                list.Add(first);
            }
            if (bySignature.Keys.All(k => k.Length == 0))
            {
                SetupPlan single = SetupPlanner.Plan(request);
                Keep(single, choices);
                return single;
            }

            // The set planned first: the common grips, unless no aircraft flies them (only the layers would: a base without
            // its grip). Then the set of the first aircraft of the priorities leads and takes the layers, so that
            // "<base>@<aircraft>=<grip>" for every aircraft plans exactly like "<base>=<grip>" (one shared model per grip).
            Func<SetupCommand, bool> isLayer = c => layers.Contains(c.Game + "|" + c.Aircraft);
            List<SetupCommand> common;
            bySignature.TryGetValue(string.Empty, out common);
            string leadKey = string.Empty;
            if (common == null || common.All(isLayer))
            {
                leadKey = LeadSignature(request, bySignature, isLayer);
                if (common != null)
                {
                    bySignature[leadKey].AddRange(common);
                    bySignature.Remove(string.Empty);
                }
            }
            common = bySignature.TryGetValue(leadKey, out common) ? common : new List<SetupCommand>();
            List<SetupDevice> commonDevices = devices;
            List<SetupInput> commonInputs = inputs;
            SetupCommand leadFirst = common.FirstOrDefault(c => !isLayer(c));
            List<SetupInput> leadInputs = null;
            List<SetupDevice> leadDevices = null;
            if (leadKey.Length > 0 && leadFirst != null)
            {
                leadDevices = OwnDevices(choices.ForAircraft(leadFirst.Game, leadFirst.Aircraft), devices, warnings, out leadInputs);
                commonDevices = leadDevices;
                commonInputs = leadInputs;
            }

            // 1. The common (or leading) set: its aircraft, the layers and the games without a grip of their own.
            SetupOptions commonOptions = Copy(request.Options);
            if (bySignature.Count > 1)
            {
                commonOptions.Games = request.Options.Games.Where(g => common.Any(c => string.Equals(c.Game, g, StringComparison.OrdinalIgnoreCase))).ToList();
                commonOptions.OnlyAircraft = common.Where(c => EngineAutoGroup.IsDcs(c.Game)).Select(c => c.Aircraft).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            }
            SetupPlan plan;
            SetupRequest commonRequest;
            if (commonOptions.Games.Count > 0)
            {
                // (a DCS without one aircraft of the common grips plans its layers alone: an empty list would mean every aircraft)
                if (bySignature.Count > 1 && commonOptions.Games.Any(EngineAutoGroup.IsDcs) && commonOptions.OnlyAircraft.Count == 0)
                    commonOptions.OnlyAircraft.Add("Default");
                commonRequest = leadDevices == null && bySignature.Count == 1 ? request : EngineSetupWizard.Request(commonDevices, commonInputs, commonOptions, cockpitFiles, warnings);
                plan = SetupPlanner.Plan(commonRequest);
            }
            else
            {
                commonRequest = request;
                plan = new SetupPlan { Devices = commonDevices, Inputs = commonInputs, Games = request.Options.Games.ToList(), Priorities = request.Options.Priorities.Select(t => t.ToList()).ToList() };
            }
            plan.OnlyAircraft = (request.Options.OnlyAircraft ?? new List<string>()).ToList();
            plan.Games = request.Options.Games.ToList();
            if (leadDevices != null)
                AddGripEntries(plan, choices, leadFirst, leadDevices, leadInputs, common.Where(c => !isLayer(c)).Select(c => c.Aircraft));

            HashSet<string> taken = new HashSet<string>(plan.Relations.Select(r => r.Name).Concat(InternalDataManagement.AllRelations.Keys), StringComparer.OrdinalIgnoreCase);

            // 2. Each other set on its own grips.
            foreach (KeyValuePair<string, List<SetupCommand>> set in bySignature.Where(s => s.Key.Length > 0 && s.Key != leadKey).OrderBy(s => s.Key, StringComparer.Ordinal))
            {
                SetupCommand first = set.Value[0];
                List<string> ownWarnings = new List<string>();
                List<SetupInput> ownInputs;
                List<SetupDevice> ownDevices = OwnDevices(choices.ForAircraft(first.Game, first.Aircraft), devices, ownWarnings, out ownInputs);
                HashSet<string> keys = new HashSet<string>(set.Value.Select(c => c.Aircraft), StringComparer.OrdinalIgnoreCase);
                SetupOptions options = Copy(request.Options);
                options.Games = set.Value.Select(c => c.Game).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                options.OnlyAircraft = set.Value.Where(c => EngineAutoGroup.IsDcs(c.Game)).Select(c => c.Aircraft).ToList();
                SetupRequest ownRequest = EngineSetupWizard.Request(ownDevices, ownInputs, options, cockpitFiles, ownWarnings);
                Func<SetupNode, bool> inSet = n => keys.Contains(n.Aircraft);
                Func<SetupNode, bool> onLayer = n =>
                {
                    SetupAircraft known;
                    return ownRequest.Aircraft.TryGetValue(n.Aircraft, out known) && known.SharedLayer;
                };
                // A relation of the profile is never joined by an aircraft of another grip: only the ones of these aircraft
                // and of the layers (their inputs are taken in every aircraft) stay the user's own here.
                ownRequest.Existing.RemoveAll(e => e.Nodes.Count > 0 && !e.Nodes.Any(n => inSet(n) || onLayer(n)));
                // The common plan's layer relations and modifiers are the user's own here: their inputs are taken. A layer
                // relation is joined (by its name or function) only where its input is the same control on this set's grip,
                // never by the button number on another grip (the F-16 grip's trigger second stage is the paddle on the
                // F/A-18 grip): there it only keeps its input taken.
                Func<List<SetupInput>, string, string, string> controlOf = (list, device, input) =>
                    list.Where(i => i.Device == device && string.Equals(i.Input, input, StringComparison.OrdinalIgnoreCase)).Select(i => i.Control).FirstOrDefault();
                foreach (SetupPlanRelation layer in plan.Placed.Where(r => !r.Kept && r.Nodes.Any(onLayer)))
                {
                    bool sameControl = layer.Device.Length == 0 || string.Equals(controlOf(commonInputs, layer.Device, layer.Input), controlOf(ownInputs, layer.Device, layer.Input), StringComparison.Ordinal);
                    ownRequest.Existing.Add(new SetupExistingRelation
                    {
                        Name = sameControl ? layer.Name : layer.Name + " (" + OtherGripMark + ")", IsAxis = layer.IsAxis, Function = sameControl ? layer.Function : string.Empty,
                        Nodes = layer.Nodes.ToList(),
                        Device = layer.Device, Input = layer.Input, Modifier = layer.Modifier, OnSetup = true
                    });
                }
                foreach (SetupPlanModifier modifier in plan.Modifiers.Where(m => !m.Existing && !m.Switch))
                {
                    if (!ownRequest.ExistingModifiers.Any(m => m.Name == modifier.Name))
                        ownRequest.ExistingModifiers.Add(new SetupModifierChoice { Name = modifier.Name, Device = modifier.Device, Input = modifier.Input, Uses = 1 });
                }
                SetupPlan ownPlan = SetupPlanner.Plan(ownRequest);
                Join(plan, ownPlan, ownRequest, keys, taken);

                // The grips these aircraft fly with, for the pictures and tables.
                AddGripEntries(plan, choices, first, ownDevices, ownInputs, keys);
                warnings.AddRange(ownWarnings.Where(w => !warnings.Contains(w)));
            }
            // An aircraft without a grip answer on a base whose grip is known only per aircraft flies the grip known there
            // (EngineAircraftGrips.Assumed): said, never a bare base in silence.
            foreach (SetupCommand plane in bySignature.Values.SelectMany(v => v).Where(c => !isLayer(c)))
            {
                foreach (string note in EngineAircraftGrips.AssumedNotes(choices.Grips, choices.AircraftGrips, plane.Game, plane.Aircraft, AircraftGrouping.DisplayName(plane.Game, plane.Aircraft)))
                {
                    if (!plan.Warnings.Contains(note))
                        plan.Warnings.Add(note);
                }
            }
            Keep(plan, choices);
            return plan;
        }

        // The devices with the grips of one aircraft; the roles the user gave stay (the same devices, only the grip on a base
        // differs). The same roster as the common devices (EngineSetupWizard.Devices: base and grip merged, the grip's
        // numbering, spare inputs left out), so a grip gives the same inputs whether it is the base's or the aircraft's own.
        private static List<SetupDevice> OwnDevices(EngineSetupWizard.DeviceChoices own, List<SetupDevice> devices, List<string> warnings, out List<SetupInput> inputs)
        {
            List<SetupDevice> ownDevices = EngineSetupWizard.Devices(own, warnings, out inputs);
            foreach (SetupDevice device in ownDevices)
            {
                SetupDevice before = devices.FirstOrDefault(d => d.Device == device.Device);
                if (before != null)
                    device.Role = before.Role;
            }
            return ownDevices;
        }

        // The set of the first aircraft of the priorities (an aircraft, or a game), else the first set.
        private static string LeadSignature(SetupRequest request, Dictionary<string, List<SetupCommand>> bySignature, Func<SetupCommand, bool> isLayer)
        {
            foreach (string key in request.Options.Priorities.SelectMany(t => t))
            {
                foreach (KeyValuePair<string, List<SetupCommand>> set in bySignature.Where(s => s.Key.Length > 0))
                {
                    if (set.Value.Any(c => !isLayer(c) && (string.Equals(c.Aircraft, key, StringComparison.OrdinalIgnoreCase) || string.Equals(c.Game, key, StringComparison.OrdinalIgnoreCase))))
                        return set.Key;
                }
            }
            return bySignature.Keys.Where(k => k.Length > 0).OrderBy(k => k, StringComparer.Ordinal).First();
        }

        // The grips the aircraft of one set fly with (SetupPlan.AircraftGrips: their pictures and tables use them).
        private static void AddGripEntries(SetupPlan plan, EngineSetupWizard.DeviceChoices choices, SetupCommand first, List<SetupDevice> ownDevices, List<SetupInput> ownInputs,
                                           IEnumerable<string> aircraft)
        {
            List<string> keys = aircraft.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();
            foreach (KeyValuePair<string, string> grip in EngineAircraftGrips.OwnGrips(choices.Grips, choices.AircraftGrips, first.Game, first.Aircraft))
            {
                SetupDevice device = ownDevices.FirstOrDefault(d => EngineAircraftGrips.SameDevice(grip.Key, d.Device));
                if (device == null)
                    continue;
                plan.AircraftGrips.Add(new SetupAircraftGrip
                {
                    Device = device.Device, Grip = grip.Value, Model = device.Model, Aircraft = keys,
                    Inputs = ownInputs.Where(i => i.Device == device.Device).ToList()
                });
                plan.Notes.Add(string.Join(", ", keys.Select(k => AircraftGrouping.DisplayName(first.Game, k)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(k => k, StringComparer.OrdinalIgnoreCase)) +
                               ": planned with the " + device.Model + " on " + SetupRoles.Short(device) + ".");
            }
        }

        // The grips aircraft fly with that are not the common ones (a plan of the profile's binds, setup preview): one entry
        // per grip set, for the pictures and tables.
        public static void AddAircraftGrips(SetupPlan plan, EngineSetupWizard.DeviceChoices choices, IEnumerable<KeyValuePair<string, string>> aircraft, List<string> warnings)
        {
            if (!EngineAircraftGrips.HasPerAircraft(choices.AircraftGrips))
                return;
            foreach (IGrouping<string, KeyValuePair<string, string>> set in aircraft.Distinct()
                         .GroupBy(a => EngineAircraftGrips.Signature(choices.Grips, choices.AircraftGrips, a.Key, a.Value), StringComparer.Ordinal)
                         .Where(g => g.Key.Length > 0))
            {
                KeyValuePair<string, string> first = set.First();
                List<SetupInput> ownInputs;
                List<SetupDevice> ownDevices = EngineSetupWizard.Devices(choices.ForAircraft(first.Key, first.Value), new List<string>(), out ownInputs);
                foreach (KeyValuePair<string, string> grip in EngineAircraftGrips.OwnGrips(choices.Grips, choices.AircraftGrips, first.Key, first.Value))
                {
                    SetupDevice device = ownDevices.FirstOrDefault(d => EngineAircraftGrips.SameDevice(grip.Key, d.Device));
                    if (device == null)
                        continue;
                    plan.AircraftGrips.Add(new SetupAircraftGrip
                    {
                        Device = device.Device, Grip = grip.Value, Model = device.Model,
                        Aircraft = set.Select(a => a.Value).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(a => a, StringComparer.OrdinalIgnoreCase).ToList(),
                        Inputs = ownInputs.Where(i => i.Device == device.Device).ToList()
                    });
                }
            }
        }

        // The answers the plan was made with: setup apply keeps them in the profile.
        private static void Keep(SetupPlan plan, EngineSetupWizard.DeviceChoices choices)
        {
            foreach (KeyValuePair<string, string> answer in choices.AircraftGrips)
                plan.GripAnswers[answer.Key] = EngineAircraftGrips.AnswerValue(choices.Grips, answer.Key, answer.Value);
        }

        // The other set's plan into the common one: its relations of its own aircraft, its gaps, its quality.
        private static void Join(SetupPlan plan, SetupPlan own, SetupRequest request, HashSet<string> keys, HashSet<string> taken)
        {
            Func<string, bool> mine = a => keys.Contains(a);
            foreach (SetupPlanRelation relation in own.Relations)
            {
                if (relation.Kept)
                {
                    // (a layer relation that only kept its input taken on this grip: the common plan has it)
                    if (relation.Name.EndsWith(" (" + OtherGripMark + ")", StringComparison.Ordinal))
                        continue;
                    // (the user's own relation of these aircraft joined by their commands: the nodes go to the same relation)
                    // (also by the name it was kept by: this set's planner may rename a common layer relation it joins, e.g.
                    // "China hat forward [DCS general]" -> "China hat forward"; a copy of it would put the layer in two relations)
                    SetupPlanRelation same = plan.Relations.FirstOrDefault(r => string.Equals(r.Name, relation.Name, StringComparison.OrdinalIgnoreCase)) ??
                        (relation.KeptName.Length > 0 ? plan.Relations.FirstOrDefault(r => string.Equals(r.Name, relation.KeptName, StringComparison.OrdinalIgnoreCase)) : null);
                    List<SetupNode> added = relation.Nodes.Where(n => mine(n.Aircraft)).ToList();
                    if (same == null)
                    {
                        if (relation.Nodes.Count == 0 || added.Count == relation.Nodes.Count)
                            plan.Relations.Add(relation);
                    }
                    else if (added.Count > 0)
                    {
                        foreach (SetupNode node in added.Where(n => !same.Nodes.Any(o => o.Game == n.Game && o.Action == n.Action && o.Aircraft == n.Aircraft)))
                            same.Nodes.Add(node);
                        same.Items.AddRange(relation.Items.Where(i => mine(i.Seat.Length > 0 ? i.Seat : i.Plane) || keys.Any(k => AircraftGrouping.PlaneOf(i.Game, k) == i.Plane)));
                        same.Aircraft.AddRange(relation.Aircraft.Where(a => mine(a) && !same.Aircraft.Contains(a)));
                    }
                    continue;
                }
                // (the layers' relations were planned by the common set)
                if (relation.Nodes.Count == 0 || !relation.Nodes.All(n => mine(n.Aircraft)))
                    continue;
                // The same function on the same input as a relation of the common grips: one relation (the same button in
                // both; the planner of each grip put it there knowing what the button is on that grip).
                SetupPlanRelation twin = relation.Device.Length == 0 || relation.Removed ? null : plan.Relations.FirstOrDefault(o => !o.Kept && !o.Removed && o.IsAxis == relation.IsAxis &&
                    o.Device == relation.Device && string.Equals(o.Input, relation.Input, StringComparison.OrdinalIgnoreCase) && o.Modifier == relation.Modifier &&
                    o.Function.Length > 0 && o.Function == relation.Function && !o.Aircraft.Any(mine));
                if (twin != null)
                {
                    foreach (SetupNode node in relation.Nodes.Where(n => !twin.Nodes.Any(o => o.Game == n.Game && o.Action == n.Action && o.Aircraft == n.Aircraft)))
                        twin.Nodes.Add(node);
                    foreach (SetupPlanItem item in relation.Items)
                        item.RelationName = twin.Name;
                    twin.Items.AddRange(relation.Items);
                    twin.Aircraft.AddRange(relation.Aircraft.Where(a => !twin.Aircraft.Contains(a, StringComparer.OrdinalIgnoreCase)));
                    twin.Overlap.AddRange(relation.Overlap.Where(a => !twin.Overlap.Contains(a, StringComparer.OrdinalIgnoreCase)));
                    continue;
                }
                string name = relation.Name;
                if (taken.Contains(name))
                {
                    string label = " [" + SetupText.Join(relation.Aircraft.Where(mine).Select(a =>
                    {
                        SetupAircraft known;
                        return AircraftGrouping.DisplayName(request.Aircraft.TryGetValue(a, out known) ? known.Game : "DCS", a);
                    }).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(a => a, StringComparer.OrdinalIgnoreCase), 3) + "]";
                    string bare = Regex.Replace(name, @"\s*\[[^\]]*\]$", string.Empty);
                    name = bare + label;
                    string unique = name;
                    for (int i = 2; taken.Contains(unique); i++)
                        unique = name + " (" + i.ToString(CultureInfo.InvariantCulture) + ")";
                    name = unique;
                    foreach (SetupPlanItem item in relation.Items)
                        item.RelationName = name;
                }
                relation.Name = name;
                taken.Add(name);
                plan.Relations.Add(relation);
            }
            foreach (SetupNotPlaced missing in own.NotPlaced)
            {
                List<SetupPlanItem> items = missing.Items.Where(i => keys.Contains(i.Seat.Length > 0 ? i.Seat : i.Plane) || keys.Any(k => string.Equals(AircraftGrouping.PlaneOf(i.Game, k), i.Plane, StringComparison.OrdinalIgnoreCase))).ToList();
                if (items.Count == 0 && missing.Items.Count > 0)
                    continue;
                if (missing.Items.Count == 0 && !missing.Aircraft.Any(mine))
                    continue;
                missing.Items = items;
                missing.Aircraft = missing.Aircraft.Where(mine).ToList();
                plan.NotPlaced.Add(missing);
            }
            foreach (SetupQuality quality in own.Quality.Where(q => mine(q.Aircraft)))
            {
                plan.Quality.RemoveAll(q => string.Equals(q.Aircraft, quality.Aircraft, StringComparison.OrdinalIgnoreCase) && string.Equals(q.Game, quality.Game, StringComparison.OrdinalIgnoreCase));
                plan.Quality.Add(quality);
            }
            foreach (SetupPlanModifier modifier in own.Modifiers.Where(m => !plan.Modifiers.Any(o => o.Name == m.Name)))
                plan.Modifiers.Add(modifier);
            foreach (SetupVariantChoice variant in own.Variants.Where(v => !plan.Variants.Any(o => o.Family == v.Family && o.Form == v.Form)))
                plan.Variants.Add(variant);
            plan.Notes.AddRange(own.Notes.Where(n => !plan.Notes.Contains(n)));
            plan.Warnings.AddRange(own.Warnings.Where(w => !plan.Warnings.Contains(w)));
        }

        private static SetupOptions Copy(SetupOptions source)
        {
            return new SetupOptions
            {
                Games = source.Games.ToList(),
                Priorities = source.Priorities.Select(t => t.ToList()).ToList(),
                Modifiers = source.Modifiers,
                PreferFewer = source.PreferFewer,
                Realism = source.Realism,
                Seed = source.Seed,
                ReplaceExisting = source.ReplaceExisting,
                ForcedModifierLimit = source.ForcedModifierLimit,
                PhaseLayers = source.PhaseLayers,
                Rules = source.Rules.ToList(),
                ExistingOnly = source.ExistingOnly,
                ReplaceOnly = source.ReplaceOnly == null ? null : new HashSet<string>(source.ReplaceOnly, StringComparer.OrdinalIgnoreCase),
                OnlyAircraft = (source.OnlyAircraft ?? new List<string>()).ToList(),
                HeadTracking = source.HeadTracking,
                ActionStyle = source.ActionStyle,
                ActionStyleFor = new Dictionary<string, string>(source.ActionStyleFor, StringComparer.OrdinalIgnoreCase),
                KeyboardModifier = source.KeyboardModifier
            };
        }
    }
}
