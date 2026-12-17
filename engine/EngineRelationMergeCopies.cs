using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using JoyPro.Engine.Axis;

namespace JoyPro.Engine
{
    public sealed class EngineMergeCopiesMember
    {
        public string Relation { get; set; } = string.Empty;
        // "game|plane"
        public List<string> Aircraft { get; set; } = new List<string>();
    }

    public sealed class EngineMergeCopiesFamily
    {
        // The relation the copies go into ("<name>", else the lowest "<name>__N").
        public string Relation { get; set; } = string.Empty;
        public List<string> Copies { get; set; } = new List<string>();
        public string Device { get; set; } = string.Empty;
        public string Input { get; set; } = string.Empty;
        public bool IsAxis { get; set; }
        public List<string> Modifiers { get; set; } = new List<string>();
        // Aircraft of the copies ("game|plane"), and those the relation gets that it did not have.
        public List<string> Aircraft { get; set; } = new List<string>();
        public int NewAircraft { get; set; }
        // "copy": an import's "<name>__N"; "same-button": relations an import or take-over made per aircraft on one button.
        public string Reason { get; set; } = "copy";
        // Each relation with the aircraft it is for: the one that stays first, then its copies.
        public List<EngineMergeCopiesMember> Members { get; set; } = new List<EngineMergeCopiesMember>();
    }

    public sealed class EngineMergeCopiesResult
    {
        public bool DryRun { get; set; }
        public bool Applied { get; set; }
        public int Count { get; set; }
        public int CopiesRemoved { get; set; }
        public int RelationsBefore { get; set; }
        public int RelationsAfter { get; set; }
        public int BindsBefore { get; set; }
        public int BindsAfter { get; set; }
        public List<EngineMergeCopiesFamily> Families { get; set; } = new List<EngineMergeCopiesFamily>();
        public List<string> Warnings { get; set; } = new List<string>();
        public List<string> Errors { get; set; } = new List<string>();
    }

    // Relations an import copied ("<name>", "<name>__1", "<name>__2", ...) that have the same bind: the same device,
    // input, axis/button and modifiers. A DCS import of a device Windows had given new IDs over time made one copy per
    // aircraft (fixed in the import); this merges such copies back into one relation: the union of the nodes and
    // aircraft, the groups, and each copy's axis tuning kept as the tuning of its aircraft (BindTuning.PlaneScope).
    // Within a copy family the same device under another instance GUID counts as the same device, unless two or more
    // of those GUIDs are connected at once (real twins); the merged bind is on the connected GUID when one is.
    // Second kind (FindSameButton): a DCS import or a take-over up to 2.7.12 made one relation per aircraft for a button.
    internal static class EngineRelationMergeCopies
    {
        private static readonly HashSet<string> ImportGroups = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "GENERATED", "DCS", "DCS World" };

        internal sealed class Member
        {
            public Relation Relation;
            public Bind Bind;
            public int Order;
        }

        internal sealed class Plan
        {
            public Relation Target;
            public Bind TargetBind;
            public List<Member> Copies = new List<Member>();
            public string Device;
            public EngineMergeCopiesFamily Family;
            public bool SameButton;
            // The target's input the copies are on, when that is one of its extra inputs (null: its main input).
            public Bind OnInput;
        }

        // The copy families to merge (all, or the one of a relation name: "<name>" or one of its copies).
        internal static List<Plan> Find(string onlyName = null)
        {
            Dictionary<string, Relation> relations = InternalDataManagement.AllRelations ?? new Dictionary<string, Relation>();
            Dictionary<string, Bind> binds = InternalDataManagement.AllBinds ?? new Dictionary<string, Bind>();
            string onlyBase = string.IsNullOrWhiteSpace(onlyName) ? null : EngineDcsImport.StripCopySuffix(onlyName);

            // Base name -> members with a bind; only names that have a copy.
            Dictionary<string, List<Member>> byBase = new Dictionary<string, List<Member>>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, Relation> entry in relations)
            {
                Relation relation = entry.Value;
                if (relation == null)
                    continue;
                string name = entry.Key;
                string baseName = EngineDcsImport.StripCopySuffix(name);
                if (onlyBase != null && !string.Equals(baseName, onlyBase, StringComparison.OrdinalIgnoreCase))
                    continue;
                Bind bind;
                if (!binds.TryGetValue(name, out bind) || bind == null)
                    bind = relation.bind;
                if (bind == null || string.IsNullOrWhiteSpace(bind.Joystick) || string.IsNullOrWhiteSpace(relation.ISAXIS ? bind.JAxis : bind.JButton))
                    continue;
                List<Member> list;
                if (!byBase.TryGetValue(baseName, out list))
                    byBase[baseName] = list = new List<Member>();
                list.Add(new Member { Relation = relation, Bind = bind, Order = CopyNumber(name) });
            }

            HashSet<Guid> connected = null;
            List<Plan> plans = new List<Plan>();
            foreach (KeyValuePair<string, List<Member>> family in byBase.OrderBy(f => f.Key, StringComparer.OrdinalIgnoreCase))
            {
                if (family.Value.Count < 2 || !family.Value.Any(m => EngineDcsImport.IsCopyName(m.Relation.NAME)))
                    continue;
                // The same device under several GUIDs in this family: one device unless two or more are connected.
                Dictionary<string, HashSet<Guid>> guidsByName = new Dictionary<string, HashSet<Guid>>(StringComparer.OrdinalIgnoreCase);
                foreach (Member m in family.Value)
                {
                    Guid guid;
                    if (!DcsDeviceNames.TryGetInstanceGuid(m.Bind.Joystick, out guid))
                        continue;
                    string deviceName = DeviceNameOf(m.Bind.Joystick);
                    HashSet<Guid> set;
                    if (!guidsByName.TryGetValue(deviceName, out set))
                        guidsByName[deviceName] = set = new HashSet<Guid>();
                    set.Add(guid);
                }
                HashSet<string> twins = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (KeyValuePair<string, HashSet<Guid>> named in guidsByName.Where(n => n.Value.Count > 1))
                {
                    if (connected == null)
                        connected = ConnectedGuids();
                    if (named.Value.Count(connected.Contains) >= 2)
                        twins.Add(named.Key);
                }

                foreach (IGrouping<string, Member> same in family.Value.GroupBy(m => BindKey(m, twins), StringComparer.Ordinal))
                {
                    List<Member> members = same.OrderBy(m => m.Order).ThenBy(m => m.Relation.NAME, StringComparer.OrdinalIgnoreCase).ToList();
                    if (members.Count < 2)
                        continue;
                    Member target = members[0];
                    Plan plan = new Plan { Target = target.Relation, TargetBind = target.Bind, Copies = members.Skip(1).ToList() };
                    plan.Device = target.Bind.Joystick;
                    if (connected != null && guidsByName.ContainsKey(DeviceNameOf(target.Bind.Joystick)) && !twins.Contains(DeviceNameOf(target.Bind.Joystick)))
                    {
                        // The connected GUID, else the one most of the copies have (the relation's on a tie).
                        Member live = members.FirstOrDefault(m =>
                        {
                            Guid g;
                            return DcsDeviceNames.TryGetInstanceGuid(m.Bind.Joystick, out g) && connected.Contains(g);
                        });
                        plan.Device = live != null
                            ? live.Bind.Joystick
                            : members.GroupBy(m => m.Bind.Joystick, StringComparer.OrdinalIgnoreCase)
                                .OrderByDescending(g => g.Count())
                                .ThenBy(g => string.Equals(g.Key, target.Bind.Joystick, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                                .First().First().Bind.Joystick;
                    }
                    plan.Family = Describe(plan);
                    plans.Add(plan);
                }
            }
            HashSet<string> used = new HashSet<string>(plans.SelectMany(p => p.Copies.Select(c => c.Relation.NAME).Concat(new[] { p.Target.NAME })), StringComparer.OrdinalIgnoreCase);
            plans.AddRange(FindSameButton(relations, binds, used).Where(p => string.IsNullOrWhiteSpace(onlyName) ||
                string.Equals(p.Target.NAME, onlyName.Trim(), StringComparison.OrdinalIgnoreCase) ||
                p.Copies.Any(c => string.Equals(c.Relation.NAME, onlyName.Trim(), StringComparison.OrdinalIgnoreCase))));
            return plans;
        }

        private static readonly System.Text.RegularExpressions.Regex NumberRegex =
            new System.Text.RegularExpressions.Regex(@"^(?<base>.+?) \(\d+\)$", System.Text.RegularExpressions.RegexOptions.Compiled);

        private static string WithoutNumber(string name)
        {
            System.Text.RegularExpressions.Match m = NumberRegex.Match((name ?? string.Empty).Trim());
            return m.Success ? m.Groups["base"].Value : (name ?? string.Empty).Trim();
        }

        // Relations on exactly the same input that an import or a take-over made one per aircraft: numbered ("Trigger",
        // "Trigger (2)") or named after the game's command. A relation the user named is never merged away: users split a
        // button by function on purpose ("A10 - DMS Down" next to "Radar Elevation Down"). It only takes in numbered copies
        // of itself, and the command-named ones when it is the only such relation on the button. Nothing is merged that
        // would give an aircraft a second command in one relation, nor axes with another tuning. A relation with several
        // inputs only takes in what it does on that input already (another aircraft would get its other inputs too). DCS's UI
        // layer is no aircraft: its commands stay in relations of their own.
        private static List<Plan> FindSameButton(Dictionary<string, Relation> relations, Dictionary<string, Bind> binds, HashSet<string> used)
        {
            Dictionary<string, List<Member>> byInput = new Dictionary<string, List<Member>>(StringComparer.Ordinal);
            // Commands JoyPro only knows from the user's own DCS files: their title may be the relation's name an export wrote.
            HashSet<string> fromFiles = new HashSet<string>(DcsFoundCommands.Load().Select(e => (e.Plane ?? string.Empty).Trim() + "|" + (e.Id ?? string.Empty).Trim()), StringComparer.OrdinalIgnoreCase);
            Dictionary<string, List<Plan>> severalInputs = new Dictionary<string, List<Plan>>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, Relation> entry in relations)
            {
                Relation relation = entry.Value;
                Bind bind;
                if (relation == null || used.Contains(entry.Key))
                    continue;
                if (MultiBind.HasExtras(relation))
                {
                    if (!binds.TryGetValue(entry.Key, out bind) || bind == null)
                        bind = relation.bind;
                    foreach (Bind input in MultiBind.ActiveBinds(relation, bind).Where(b => MultiBind.IsBound(relation, b)))
                    {
                        string inputKey = InputKey(relation, input);
                        List<Plan> homesThere;
                        if (!severalInputs.TryGetValue(inputKey, out homesThere))
                            severalInputs[inputKey] = homesThere = new List<Plan>();
                        homesThere.Add(new Plan { Target = relation, TargetBind = bind, Device = bind.Joystick, SameButton = true, OnInput = input });
                    }
                    continue;
                }
                if (!binds.TryGetValue(entry.Key, out bind) || bind == null)
                    bind = relation.bind;
                if (bind == null || string.IsNullOrWhiteSpace(bind.Joystick) || string.IsNullOrWhiteSpace(relation.ISAXIS ? bind.JAxis : bind.JButton) || !ActivePlanes(relation).Any())
                    continue;
                string key = InputKey(relation, bind);
                List<Member> list;
                if (!byInput.TryGetValue(key, out list))
                    byInput[key] = list = new List<Member>();
                list.Add(new Member { Relation = relation, Bind = bind, Order = ActivePlanes(relation).Count() });
            }

            List<Plan> plans = new List<Plan>();
            // Relations with several inputs first: what an import made beside them for an input they have already.
            foreach (KeyValuePair<string, List<Plan>> several in severalInputs.OrderBy(e => e.Key, StringComparer.Ordinal))
            {
                List<Member> members;
                if (!byInput.TryGetValue(several.Key, out members))
                    continue;
                foreach (Member m in members.ToList())
                {
                    Plan home = several.Value.FirstOrDefault(h => (IsImportMade(m, fromFiles) || SameBaseName(h.Target, m.Relation)) && Covers(h, m));
                    if (home == null)
                        continue;
                    home.Copies.Add(m);
                    members.Remove(m);
                }
                foreach (Plan plan in several.Value.Where(h => h.Copies.Count > 0))
                {
                    plan.Family = Describe(plan);
                    plan.Family.Reason = "same-button";
                    plans.Add(plan);
                }
            }
            foreach (List<Member> members in byInput.Values.Where(m => m.Count > 1))
            {
                HashSet<Member> titled = new HashSet<Member>(members.Where(m => IsImportMade(m, fromFiles)));
                // The user's names on this button, without numbers ("Stick Hat Up" for "Stick Hat Up (3)").
                HashSet<string> own = new HashSet<string>(members.Where(m => !titled.Contains(m)).Select(m => WithoutNumber(m.Relation.NAME)), StringComparer.OrdinalIgnoreCase);

                // The aircraft of each name with all its numbers: the name most aircraft have is the one that stays.
                Dictionary<string, int> aircraftOfName = members.GroupBy(m => WithoutNumber(m.Relation.NAME), StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Sum(m => m.Order), StringComparer.OrdinalIgnoreCase);

                // The user's names first, unnumbered before numbered, then the one with the most aircraft: the others go into these.
                List<Plan> homes = new List<Plan>();
                foreach (Member m in members.OrderBy(m => own.Contains(WithoutNumber(m.Relation.NAME)) ? 0 : 1).ThenBy(m => NumberRegex.IsMatch(m.Relation.NAME) ? 1 : 0)
                             .ThenByDescending(m => aircraftOfName[WithoutNumber(m.Relation.NAME)]).ThenByDescending(m => m.Order)
                             .ThenBy(m => m.Relation.NAME, StringComparer.OrdinalIgnoreCase))
                {
                    string name = WithoutNumber(m.Relation.NAME);
                    Plan home = homes
                        .Where(h => !Conflicts(h, m))
                        .Select(h => new { Plan = h, Same = string.Equals(WithoutNumber(h.Target.NAME), name, StringComparison.OrdinalIgnoreCase) })
                        .Where(h => h.Same || (titled.Contains(m) && ((own.Count <= 1 && OnlyUiLayer(h.Plan.Target) == OnlyUiLayer(m.Relation)) || Covers(h.Plan, m))))
                        .OrderByDescending(h => h.Same)
                        .Select(h => h.Plan).FirstOrDefault();
                    if (home == null)
                        homes.Add(new Plan { Target = m.Relation, TargetBind = m.Bind, Device = m.Bind.Joystick, SameButton = true });
                    else
                        home.Copies.Add(m);
                }
                foreach (Plan plan in homes.Where(h => h.Copies.Count > 0))
                {
                    plan.Family = Describe(plan);
                    plan.Family.Reason = "same-button";
                    plans.Add(plan);
                }
            }
            return plans.OrderBy(p => p.Target.NAME, StringComparer.OrdinalIgnoreCase).ToList();
        }

        // Commands of DCS's UI layer ("End mission", "recenter VR Headset") work beside every aircraft's own: never what the
        // button does "in another aircraft".
        private static bool OnlyUiLayer(Relation relation)
        {
            return ActivePlanes(relation).All(p => string.Equals(p.Value, "UiLayer", StringComparison.OrdinalIgnoreCase));
        }

        private static string InputKey(Relation relation, Bind bind)
        {
            return EngineDcsImport.FamilyKey(string.Empty, bind.Joystick, relation.ISAXIS ? bind.JAxis : bind.JButton, relation.ISAXIS, bind.AllReformers) +
                   (relation.ISAXIS ? BindTuning.Base(bind).Format() : bind.doubleTap ? "2x" : string.Empty);
        }

        private static bool SameBaseName(Relation a, Relation b)
        {
            return string.Equals(WithoutNumber(a.NAME), WithoutNumber(b.NAME), StringComparison.OrdinalIgnoreCase);
        }

        // Whether the plan's relation does everything the member does on this input already, for the same aircraft and with
        // the same axis tuning: the member adds nothing and can go.
        private static bool Covers(Plan plan, Member member)
        {
            HashSet<string> there = new HashSet<string>(ActiveCommands(plan.Target).Select(a => a.Key + "|" + a.Value), StringComparer.OrdinalIgnoreCase);
            List<KeyValuePair<string, string>> commands = ActiveCommands(member.Relation).ToList();
            if (commands.Count == 0 || commands.Any(a => !there.Contains(a.Key + "|" + a.Value)))
                return false;
            if (!member.Relation.ISAXIS)
                return true;
            foreach (KeyValuePair<string, string> plane in ActivePlanes(member.Relation))
            {
                AxisTuning mine = BindTuning.ResolveWithoutDetent(member.Bind, plane.Key, plane.Value).Tuning;
                AxisTuning theirs = BindTuning.ResolveWithoutDetent(plan.OnInput ?? plan.TargetBind, plane.Key, plane.Value).Tuning;
                if ((mine == null ? string.Empty : mine.Format()) != (theirs == null ? string.Empty : theirs.Format()))
                    return false;
            }
            return true;
        }

        // A relation an import or a take-over made: named after the game's command (IsCommandTitle), or, when the command
        // list has another title for it (DCS renames commands between versions and modules), one command in an import's
        // group whose name is the title the game's file had for it. A command the list does not have at all says nothing (an
        // export writes the relation's own name for it), so that relation counts as the user's.
        private static bool IsImportMade(Member member, HashSet<string> fromFiles)
        {
            Relation relation = member.Relation;
            if (IsCommandTitle(relation, member.Bind, fromFiles))
                return true;
            List<string> groups = (relation.Groups ?? new List<string>()).Where(g => !string.IsNullOrWhiteSpace(g)).Select(g => g.Trim()).ToList();
            if (groups.Count == 0 || groups.Any(g => !ImportGroups.Contains(g)))
                return false;
            string info = (member.Bind.AdditionalImportInfo ?? string.Empty).Trim();
            List<KeyValuePair<string, string>> commands = ActiveCommands(relation).ToList();
            return info.Length > 0 && string.Equals(EngineOldNames.Title(info), EngineOldNames.WithoutModifiers(WithoutNumber(relation.NAME), member.Bind), StringComparison.OrdinalIgnoreCase) &&
                   commands.All(c => KnownTitle(c.Value, c.Key.Substring(c.Key.IndexOf('|') + 1), fromFiles).Length > 0) &&
                   commands.All(c => c.Key.StartsWith("DCS|", StringComparison.OrdinalIgnoreCase)) &&
                   commands.Select(c => c.Value).Distinct(StringComparer.Ordinal).Count() == 1;
        }

        // A relation as an import or a take-over makes it: DCS commands only, and every one of them has the relation's name as
        // its title (without the number, and without the modifier's name: "Seat Height Down (IGM)"). One the user
        // collected commands of several titles in is their own, also when its name happens to be one of the titles.
        private static bool IsCommandTitle(Relation relation, Bind bind, HashSet<string> fromFiles)
        {
            string name = EngineOldNames.WithoutModifiers(WithoutNumber(relation.NAME), bind);
            bool any = false;
            foreach (RelationItem node in relation.NODES ?? new List<RelationItem>())
            {
                if (node == null || node.AIRCRAFT == null || !node.AIRCRAFT.Any(p => p.Value))
                    continue;
                if (!string.Equals(string.IsNullOrWhiteSpace(node.Game) ? "DCS" : node.Game, "DCS", StringComparison.OrdinalIgnoreCase))
                    return false;
                foreach (string plane in node.AIRCRAFT.Where(p => p.Value).Select(p => p.Key))
                {
                    string title = KnownTitle(node.ID, plane, fromFiles);
                    if (title.Length == 0)
                        continue;
                    if (!string.Equals(title, name, StringComparison.OrdinalIgnoreCase) && !string.Equals(EngineReadableNames.DcsTitle(title), name, StringComparison.OrdinalIgnoreCase))
                        return false;
                    any = true;
                }
            }
            return any;
        }

        // The command list's own title ("" when it has none, or knows the command only from the user's files).
        private static string KnownTitle(string id, string plane, HashSet<string> fromFiles)
        {
            return fromFiles.Contains((plane ?? string.Empty).Trim() + "|" + (id ?? string.Empty).Trim()) ? string.Empty : InternalDataManagement.DcsTitleOrEmpty(id, plane);
        }

        // Whether an aircraft of the member has another command in the plan's relations already.
        private static bool Conflicts(Plan plan, Member member)
        {
            Dictionary<string, HashSet<string>> there = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (Relation relation in new[] { plan.Target }.Concat(plan.Copies.Select(c => c.Relation)))
            {
                foreach (KeyValuePair<string, string> active in ActiveCommands(relation))
                {
                    HashSet<string> ids;
                    if (!there.TryGetValue(active.Key, out ids))
                        there[active.Key] = ids = new HashSet<string>(StringComparer.Ordinal);
                    ids.Add(active.Value);
                }
            }
            return ActiveCommands(member.Relation).Any(a => there.ContainsKey(a.Key) && there[a.Key].Any(id => id != a.Value));
        }

        // "game|aircraft" -> command id.
        private static IEnumerable<KeyValuePair<string, string>> ActiveCommands(Relation relation)
        {
            foreach (RelationItem node in relation.NODES ?? new List<RelationItem>())
            {
                if (node == null || node.AIRCRAFT == null || string.IsNullOrWhiteSpace(node.ID))
                    continue;
                string game = string.IsNullOrWhiteSpace(node.Game) ? "DCS" : node.Game;
                foreach (KeyValuePair<string, bool> plane in node.AIRCRAFT.Where(p => p.Value && !string.IsNullOrWhiteSpace(p.Key)))
                    yield return new KeyValuePair<string, string>(game + "|" + plane.Key.Trim(), node.ID.Trim());
            }
        }

        // "<name>" = 0, "<name>__N" = N.
        private static int CopyNumber(string name)
        {
            if (!EngineDcsImport.IsCopyName(name))
                return 0;
            string tail = name.Substring(name.LastIndexOf("__", StringComparison.Ordinal) + 2);
            int n;
            return int.TryParse(tail, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? n : int.MaxValue;
        }

        private static string DeviceNameOf(string device)
        {
            string value = (device ?? string.Empty).Trim();
            int split = value.LastIndexOf(" {", StringComparison.Ordinal);
            return split > 0 && value.EndsWith("}", StringComparison.Ordinal) ? value.Substring(0, split).Trim() : value;
        }

        private static string BindKey(Member m, HashSet<string> twins)
        {
            string deviceName = DeviceNameOf(m.Bind.Joystick);
            string device = twins.Contains(deviceName) ? m.Bind.Joystick : deviceName;
            return EngineDcsImport.FamilyKey(string.Empty, device, m.Relation.ISAXIS ? m.Bind.JAxis : m.Bind.JButton, m.Relation.ISAXIS, m.Bind.AllReformers);
        }

        private static HashSet<Guid> ConnectedGuids()
        {
            HashSet<Guid> connected = new HashSet<Guid>();
            try
            {
                foreach (JoyPro.Engine.Games.GameDevice device in JoyPro.Engine.Games.GameDeviceDirectory.Discover(new List<string>()).Devices)
                {
                    if (!device.Connected)
                        continue;
                    Guid guid = device.InstanceGuid;
                    if (guid == Guid.Empty)
                        DcsDeviceNames.TryGetInstanceGuid(device.JoyProName, out guid);
                    if (guid != Guid.Empty)
                        connected.Add(guid);
                }
            }
            catch (Exception)
            {
            }
            return connected;
        }

        private static IEnumerable<KeyValuePair<string, string>> ActivePlanes(Relation relation)
        {
            foreach (RelationItem node in relation.NODES ?? new List<RelationItem>())
            {
                if (node == null || node.AIRCRAFT == null)
                    continue;
                string game = string.IsNullOrWhiteSpace(node.Game) ? "DCS" : node.Game;
                foreach (KeyValuePair<string, bool> plane in node.AIRCRAFT)
                {
                    if (plane.Value && !string.IsNullOrWhiteSpace(plane.Key))
                        yield return new KeyValuePair<string, string>(game, plane.Key);
                }
            }
        }

        private static bool HasActive(Relation relation, string id, string game, string plane)
        {
            foreach (RelationItem node in relation.NODES ?? new List<RelationItem>())
            {
                if (node == null || !string.Equals(node.ID, id, StringComparison.Ordinal) ||
                    !string.Equals(string.IsNullOrWhiteSpace(node.Game) ? "DCS" : node.Game, game, StringComparison.OrdinalIgnoreCase))
                    continue;
                bool on;
                return node.AIRCRAFT != null && node.AIRCRAFT.TryGetValue(plane, out on) && on;
            }
            return false;
        }

        private static EngineMergeCopiesFamily Describe(Plan plan)
        {
            HashSet<string> before = new HashSet<string>(ActivePlanes(plan.Target).Select(p => p.Key + "|" + p.Value), StringComparer.OrdinalIgnoreCase);
            HashSet<string> copies = new HashSet<string>(plan.Copies.SelectMany(c => ActivePlanes(c.Relation)).Select(p => p.Key + "|" + p.Value), StringComparer.OrdinalIgnoreCase);
            Bind shown = plan.OnInput ?? plan.TargetBind;
            return new EngineMergeCopiesFamily
            {
                Relation = plan.Target.NAME,
                Copies = plan.Copies.Select(c => c.Relation.NAME).ToList(),
                Device = (plan.OnInput != null ? plan.OnInput.Joystick : plan.Device) ?? string.Empty,
                Input = (plan.Target.ISAXIS ? shown.JAxis : shown.JButton) ?? string.Empty,
                IsAxis = plan.Target.ISAXIS,
                Modifiers = (shown.AllReformers ?? new List<string>())
                    .Select(r => (r ?? string.Empty).Split('§')[0].Trim()).Where(r => r.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                Aircraft = copies.Union(before, StringComparer.OrdinalIgnoreCase).OrderBy(a => a, StringComparer.OrdinalIgnoreCase).ToList(),
                NewAircraft = copies.Count(c => !before.Contains(c)),
                Members = new[] { plan.Target }.Concat(plan.Copies.Select(c => c.Relation)).Select(r => new EngineMergeCopiesMember
                {
                    Relation = r.NAME,
                    Aircraft = ActivePlanes(r).Select(p => p.Key + "|" + p.Value).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(a => a, StringComparer.OrdinalIgnoreCase).ToList()
                }).ToList()
            };
        }

        // After a DCS import: the relations it made for one button go together (JoyPro's own marks in the game's files bring
        // back the names of a profile that had a button split per aircraft, also after a fresh import). Relations the
        // profile had before (merge) are only a home for new ones; their own copies wait for the check's "Merge into one".
        internal static int JoinImported(ICollection<string> before)
        {
            List<Plan> plans = Find().Where(p => p.SameButton).ToList();
            if (before != null && before.Count > 0)
            {
                foreach (Plan plan in plans)
                    plan.Copies.RemoveAll(c => before.Contains(c.Relation.NAME));
                plans = plans.Where(p => p.Copies.Count > 0).ToList();
            }
            return plans.Count == 0 ? 0 : Apply(plans);
        }

        // Merges the copies of the plans into their relations and removes them; returns the copies removed.
        internal static int Apply(List<Plan> plans)
        {
            int removed = 0;
            foreach (Plan plan in plans)
            {
                Relation target = plan.Target;
                Bind targetBind = plan.TargetBind;
                if (!string.Equals(targetBind.Joystick, plan.Device, StringComparison.OrdinalIgnoreCase))
                {
                    string oldName = DeviceNameOf(targetBind.Joystick);
                    targetBind.Joystick = plan.Device;
                    targetBind.JoyBackup = plan.Device;
                    // Modifiers on the same device follow it.
                    if (targetBind.AllReformers != null)
                    {
                        targetBind.AllReformers = targetBind.AllReformers.Select(r =>
                        {
                            string[] parts = (r ?? string.Empty).Split('§');
                            if (parts.Length >= 2 && string.Equals(DeviceNameOf(parts[1]), oldName, StringComparison.OrdinalIgnoreCase))
                                parts[1] = plan.Device;
                            return string.Join("§", parts);
                        }).ToList();
                    }
                }

                foreach (Member copy in plan.Copies)
                {
                    Relation source = copy.Relation;
                    // Axis tuning: an aircraft the relation gets from the copy keeps the copy's tuning when it differs.
                    if (target.ISAXIS)
                    {
                        foreach (RelationItem node in source.NODES ?? new List<RelationItem>())
                        {
                            if (node == null || node.AIRCRAFT == null)
                                continue;
                            string game = string.IsNullOrWhiteSpace(node.Game) ? "DCS" : node.Game;
                            foreach (KeyValuePair<string, bool> plane in node.AIRCRAFT.Where(p => p.Value))
                            {
                                if (HasActive(target, node.ID, game, plane.Key))
                                    continue;
                                AxisTuning mine = BindTuning.ResolveWithoutDetent(copy.Bind, game, plane.Key).Tuning;
                                AxisTuning theirs = BindTuning.ResolveWithoutDetent(targetBind, game, plane.Key).Tuning;
                                if (mine != null && (theirs == null || mine.Format() != theirs.Format()))
                                    BindTuning.Set(targetBind, BindTuning.PlaneScope(game, plane.Key), mine);
                            }
                        }
                    }
                    foreach (RelationItem node in source.NODES ?? new List<RelationItem>())
                    {
                        if (node != null)
                            target.IncludeRelationItem(node.Copy());
                    }
                    if (target.Groups == null)
                        target.Groups = new List<string>();
                    foreach (string group in source.Groups ?? new List<string>())
                    {
                        // The group an import or take-over gives its own relations says nothing about the user's.
                        if (plan.SameButton && ImportGroups.Contains((group ?? string.Empty).Trim()))
                            continue;
                        if (!string.IsNullOrWhiteSpace(group) && !target.Groups.Any(g => string.Equals(g, group, StringComparison.OrdinalIgnoreCase)))
                            target.Groups.Add(group.Trim());
                    }
                    if (string.IsNullOrWhiteSpace(target.Function) && !string.IsNullOrWhiteSpace(source.Function))
                        target.Function = source.Function;
                    if (string.IsNullOrWhiteSpace(targetBind.AdditionalImportInfo) && !string.IsNullOrWhiteSpace(copy.Bind.AdditionalImportInfo))
                        targetBind.AdditionalImportInfo = copy.Bind.AdditionalImportInfo;

                    if (InternalDataManagement.AllRelations.Remove(source.NAME))
                        removed++;
                    InternalDataManagement.AllBinds.Remove(source.NAME);
                }
                target.bind = targetBind;
                target.RecalculateElementCount();
            }
            return removed;
        }

        internal static string ToText(EngineMergeCopiesResult result)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Copied relations with the same input");
            sb.AppendLine("Families: " + result.Count.ToString(CultureInfo.InvariantCulture) + (result.DryRun ? " (dry run, nothing changed)" : string.Empty));
            sb.AppendLine("Copies " + (result.Applied ? "merged" : "to merge") + ": " + (result.Applied ? result.CopiesRemoved : result.Families.Sum(f => f.Copies.Count)).ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("Relations: " + result.RelationsBefore.ToString(CultureInfo.InvariantCulture) + " -> " + result.RelationsAfter.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("Binds: " + result.BindsBefore.ToString(CultureInfo.InvariantCulture) + " -> " + result.BindsAfter.ToString(CultureInfo.InvariantCulture));
            foreach (EngineMergeCopiesFamily family in result.Families)
            {
                sb.AppendLine("- " + (family.Reason == "copy" ? string.Empty : "(" + family.Reason + ") ") + family.Relation + " | " + family.Device + " " + family.Input +
                              (family.Modifiers.Count > 0 ? " + " + string.Join(" + ", family.Modifiers) : string.Empty) +
                              " | copies=" + family.Copies.Count.ToString(CultureInfo.InvariantCulture) +
                              " | aircraft=" + family.Aircraft.Count.ToString(CultureInfo.InvariantCulture) +
                              " (+" + family.NewAircraft.ToString(CultureInfo.InvariantCulture) + " new)");
            }
            foreach (string warning in result.Warnings)
                sb.AppendLine("Warning: " + warning);
            return sb.ToString();
        }
    }

    internal static partial class Program
    {
        // relations merge-copies [--dry-run] [--name <relation>]: merges relations an import copied ("<name>__N") that
        // have the same bind as "<name>" back into one (EngineRelationMergeCopies). One profile version (one undo step).
        private static int RelationMergeCopiesCommand(List<string> command, string outPath, bool textOutput)
        {
            List<string> args = command.Skip(1).ToList();
            bool dryRun = PopFlag(args, "--dry-run");
            string name = PopOptionValue(args, "--name");
            if (args.Count > 0)
                return Fail("Unknown relations merge-copies argument(s): " + string.Join(" ", args) + ". Usage: relations merge-copies [--dry-run] [--name <relation>]");

            EngineMergeCopiesResult result = new EngineMergeCopiesResult { DryRun = dryRun };
            result.RelationsBefore = InternalDataManagement.AllRelations == null ? 0 : InternalDataManagement.AllRelations.Count;
            result.BindsBefore = InternalDataManagement.AllBinds == null ? 0 : InternalDataManagement.AllBinds.Count;
            List<EngineRelationMergeCopies.Plan> plans = EngineRelationMergeCopies.Find(name);
            result.Families = plans.Select(p => p.Family).ToList();
            result.Count = plans.Count;
            if (!dryRun && plans.Count > 0)
            {
                result.CopiesRemoved = EngineRelationMergeCopies.Apply(plans);
                result.Applied = true;
                InternalDataManagement.ResyncBindsToMods();
                InternalDataManagement.ResyncRelations();
                InternalDataManagement.RecalcFigures();
                if (string.IsNullOrWhiteSpace(EngineProfileHistory.Note))
                    EngineProfileHistory.Note = "Merging copied relations";
            }
            else if (!dryRun)
            {
                CommandChangedNothing = true;
            }
            int copies = plans.Sum(p => p.Copies.Count);
            result.RelationsAfter = result.Applied ? InternalDataManagement.AllRelations.Count : result.RelationsBefore - copies;
            result.BindsAfter = result.Applied ? InternalDataManagement.AllBinds.Count : result.BindsBefore - copies;
            EmitPayload(textOutput ? EngineRelationMergeCopies.ToText(result) : EngineSerialization.ToJson(result), outPath);
            return 0;
        }
    }
}
