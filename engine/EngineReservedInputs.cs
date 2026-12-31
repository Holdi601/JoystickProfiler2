using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using JoyPro.DeviceReference;
using JoyPro.Engine.Games;
using JoyPro.Setup;
using JoyPro.Engine.VJoy;

namespace JoyPro.Engine
{
    // Reserved inputs (docs/reserved-inputs.md): buttons, hat directions and axes other programs listen to
    // (OpenKneeboard, VoiceAttack, a soundboard ...). They belong to the PC, not to a profile, because those programs run
    // next to every profile and game: <data>\reserved-inputs.json (JoyProDataFolder, JOYPRO_DATA_DIR honoured).
    //   - nothing JoyPro places by itself goes on one (Auto Assign, the Setup wizard's planner, Expand, the Xbox pad's
    //     free hats, Replace device): the one filter is SetupInput.Reserved / Lookup, see "Pick" below;
    //   - the other program sees the button whatever modifier is held: a reserved input is reserved on every layer and is
    //     never chosen as a modifier;
    //   - the user may bind one by hand, and binds that exist are never changed; the check warns (Uses).
    // Devices are the profile's device names ("<name> {instance GUID}"). A device that got a new instance GUID (another
    // USB port) is found by its name when the remembered one is not connected and exactly one device of that name is.
    public static class EngineReservedInputs
    {
        internal const string FileName = "reserved-inputs.json";
        internal const string DefaultProgram = "Other program";
        private const int MaxProgramLength = 60;

        public sealed class Item
        {
            public string Device { get; set; }
            public string Input { get; set; }
            public string Program { get; set; }
            // What the program does with it ("Kneeboard next page"), "" when nobody said.
            public string Action { get; set; }
            // Passed on to the virtual joystick all the same (engine/VJoy/VJoyReserved.cs).
            public bool Forward { get; set; }
            // JoyPro read it from the program's own file (an import or export of its binds, devices reserve import): it goes
            // again when an import no longer finds it there. Entries made by hand stay.
            public bool FromFile { get; set; }
        }

        public sealed class StoreFile
        {
            public int Version { get; set; }
            public List<Item> Reserved { get; set; }
            // The devices the user named for VoiceAttack's joystick numbers (EngineReservedImport).
            public Dictionary<string, string> VoiceAttackJoysticks { get; set; }
        }

        public sealed class ListEntry
        {
            public string Device { get; set; }
            public string DeviceName { get; set; }
            public string Input { get; set; }
            public string InputName { get; set; }
            public string Program { get; set; }
            public string Action { get; set; }
            public bool Forward { get; set; }
            public bool Connected { get; set; }
            // Relations and modifiers of the loaded profile on this input.
            public List<string> Relations { get; set; }
            public List<string> Modifiers { get; set; }
            // Relations of the loaded profile that bind this input for the program itself (OpenKneeboard): the way to free
            // it. FromProfile: only they reserve it, it is not on the PC's list.
            public List<string> Owners { get; set; }
            public bool FromProfile { get; set; }
        }

        public sealed class ListResult
        {
            public string File { get; set; }
            public List<ListEntry> Reserved { get; set; }
            public int Changed { get; set; }
            public List<string> Notes { get; set; }
            public List<string> Warnings { get; set; }

            public ListResult()
            {
                File = string.Empty;
                Reserved = new List<ListEntry>();
                Notes = new List<string>();
                Warnings = new List<string>();
            }
        }

        // The layout evaluation (engine setup eval) judges the planner, not this PC.
        internal static bool Off;

        internal static string FilePath()
        {
            return Path.Combine(global::JoyPro.Logging.JoyProDataFolder.Root(), FileName);
        }

        // ---- the file ----

        // Every reservation; a missing file is none, a damaged one is none with a warning (unreadable: it exists but
        // cannot be opened - then nothing may be written over it).
        internal static List<Item> Load(List<string> warnings, out bool damaged, out string unreadable)
        {
            StoreFile file;
            return Load(warnings, out damaged, out unreadable, out file);
        }

        private static List<Item> Load(List<string> warnings, out bool damaged, out string unreadable, out StoreFile file)
        {
            file = null;
            damaged = false;
            unreadable = string.Empty;
            string path = FilePath();
            string text;
            try
            {
                if (!File.Exists(path))
                    return new List<Item>();
                text = File.ReadAllText(path, Encoding.UTF8);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                unreadable = ex.Message;
                Warn(warnings, "The list of reserved inputs could not be read (" + path + "): " + ex.Message);
                return new List<Item>();
            }
            try
            {
                file = EngineSerialization.FromJson<StoreFile>(text);
            }
            catch (Exception ex)
            {
                JoyPro.Logging.JoyProLog.Warn("Reserved", "Reading " + path + " failed", ex);
            }
            if (file == null || file.Reserved == null)
            {
                damaged = true;
                Warn(warnings, "The list of reserved inputs is damaged and is not used (" + path + "). JoyPro keeps a copy of it when you reserve an input again.");
                return new List<Item>();
            }
            List<Item> items = new List<Item>();
            foreach (Item item in file.Reserved.Where(i => i != null))
            {
                string input = Normalize(item.Input);
                string device = (item.Device ?? string.Empty).Trim();
                if (input.Length == 0 || device.Length == 0 || items.Any(i => i.Input == input && string.Equals(i.Device, device, StringComparison.OrdinalIgnoreCase)))
                    continue;
                items.Add(new Item { Device = device, Input = input, Program = CleanProgram(item.Program), Action = EngineReservedImport.CleanAction(item.Action), Forward = item.Forward, FromFile = item.FromFile });
            }
            return items;
        }

        internal static List<Item> Load(List<string> warnings)
        {
            bool damaged;
            string unreadable;
            return Off ? new List<Item>() : Load(warnings, out damaged, out unreadable);
        }

        internal static Dictionary<int, string> VoiceAttackJoysticks()
        {
            bool damaged;
            string unreadable;
            StoreFile file;
            Load(new List<string>(), out damaged, out unreadable, out file);
            Dictionary<int, string> devices = new Dictionary<int, string>();
            foreach (KeyValuePair<string, string> entry in (file == null ? null : file.VoiceAttackJoysticks) ?? new Dictionary<string, string>())
            {
                int number;
                if (int.TryParse(entry.Key, NumberStyles.None, CultureInfo.InvariantCulture, out number) && !string.IsNullOrWhiteSpace(entry.Value))
                    devices[number] = entry.Value.Trim();
            }
            return devices;
        }

        // Reads, changes and writes the list as one step (several JoyPro processes may run). Returns an error, or "".
        // also: other parts of the file to change in the same step.
        internal static string Update(Func<List<Item>, bool> change, List<string> warnings, Action<StoreFile> also = null)
        {
            string path = FilePath();
            using (Mutex gate = new Mutex(false, "JoyPro2.ReservedInputs"))
            {
                bool mine = false;
                try
                {
                    try
                    {
                        mine = gate.WaitOne(TimeSpan.FromSeconds(10));
                    }
                    catch (AbandonedMutexException)
                    {
                        mine = true;
                    }
                    if (!mine)
                        return "Another JoyPro process is changing the reserved inputs right now. Please try again.";
                    bool damaged;
                    string unreadable;
                    StoreFile before;
                    List<Item> items = Load(new List<string>(), out damaged, out unreadable, out before);
                    if (unreadable.Length > 0)
                        return "The list of reserved inputs could not be read, so nothing was changed: " + unreadable;
                    if (!change(items) && also == null)
                        return string.Empty;
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    if (damaged)
                    {
                        string copy = path + ".damaged-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
                        File.Copy(path, copy, true);
                        Warn(warnings, "The damaged list was kept as " + copy + ".");
                    }
                    StoreFile file = new StoreFile { Version = 1, Reserved = Sorted(items).ToList(), VoiceAttackJoysticks = (before == null ? null : before.VoiceAttackJoysticks) ?? new Dictionary<string, string>() };
                    if (also != null)
                        also(file);
                    string temp = path + ".tmp";
                    File.WriteAllText(temp, EngineSerialization.ToJson(file), new UTF8Encoding(false));
                    SafeFileIo.ReplaceFile(temp, path);
                    return string.Empty;
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    return "The list of reserved inputs could not be saved (" + path + "): " + ex.Message;
                }
                finally
                {
                    if (mine)
                        gate.ReleaseMutex();
                }
            }
        }

        private static IEnumerable<Item> Sorted(IEnumerable<Item> items)
        {
            return items.OrderBy(i => i.Device, StringComparer.OrdinalIgnoreCase).ThenBy(i => DeviceVocabulary.NaturalKey(i.Input), StringComparer.Ordinal);
        }

        private static void Warn(List<string> warnings, string text)
        {
            if (warnings != null && !warnings.Contains(text))
                warnings.Add(text);
        }

        // "17", "button 17", "BTN17", "POV1_U", "x" -> the input token of the binds; "" for anything else.
        internal static string Normalize(string input)
        {
            string text = (input ?? string.Empty).Trim().ToUpperInvariant();
            if (text.Length == 0)
                return string.Empty;
            JoyInput parsed;
            foreach (string candidate in new[] { text, "JOY_" + text, "JOY_BTN_" + text, Regex.Replace(text, @"^(?:JOY_|JOY)?\s*(?:BUTTON|BTN)?\s*(\d+)$", "JOY_BTN$1") })
            {
                if (!GameInputTokens.TryParse(candidate, out parsed))
                    continue;
                switch (parsed.Kind)
                {
                    case JoyInputKind.Axis: return GameInputTokens.AxisToken(parsed.Index);
                    case JoyInputKind.Button: return GameInputTokens.ButtonToken(parsed.Index);
                    case JoyInputKind.Pov: return GameInputTokens.PovToken(parsed.Index, parsed.Direction);
                }
            }
            return string.Empty;
        }

        internal static string CleanProgram(string program)
        {
            string text = Regex.Replace(program ?? string.Empty, @"[\p{Cc}\s]+", " ").Trim();
            if (text.Length > MaxProgramLength)
                text = text.Substring(0, MaxProgramLength).Trim();
            return text.Length == 0 ? DefaultProgram : text;
        }

        // The program in a sentence: "reserved for OpenKneeboard", "reserved for another program".
        internal static string ForText(string program)
        {
            return string.Equals(program, DefaultProgram, StringComparison.OrdinalIgnoreCase) ? "another program" : program;
        }

        // ---- reading: which inputs of these devices are reserved ----

        internal sealed class Lookup
        {
            private readonly Dictionary<string, string> programs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            private readonly HashSet<string> forward = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            internal void Add(string device, string input, string program, bool passOn = false)
            {
                string key = device.Trim() + "|" + input;
                if (programs.ContainsKey(key))
                    return;
                programs[key] = program;
                if (passOn)
                    forward.Add(key);
            }

            // The program whose input the virtual joystick leaves out, "" when it passes the input on.
            public string LeftOutFor(string device, string input)
            {
                string program = Program(device, input);
                return program.Length > 0 && !forward.Contains(device.Trim() + "|" + Normalize(input)) ? program : string.Empty;
            }

            public bool Any { get { return programs.Count > 0; } }

            // The program an input is reserved for, "" when it is not.
            public string Program(string device, string input)
            {
                if (programs.Count == 0 || string.IsNullOrWhiteSpace(device))
                    return string.Empty;
                string program;
                return programs.TryGetValue(device.Trim() + "|" + Normalize(input), out program) ? program : string.Empty;
            }

            public bool Has(string device, string input)
            {
                return Program(device, input).Length > 0;
            }

            // A hat ("device", 0-based number) with a reserved direction.
            public bool HasHat(string device, int hat)
            {
                return Enumerable.Range(0, 8).Any(d => Has(device, GameInputTokens.PovToken(hat, d)));
            }
        }

        // The reservations of these device names (the names a setup or a profile uses). connected: the names of the
        // connected devices, asked only when a reserved device is not among the given ones.
        internal static Lookup For(IEnumerable<string> devices, List<string> warnings = null, Func<IEnumerable<string>> connected = null)
        {
            Lookup lookup = new Lookup();
            List<Item> items = Load(warnings);
            if (!Off)
                items.AddRange(OpenKneeboardReserved.FromProfile());
            if (items.Count == 0)
                return lookup;
            List<string> names = (devices ?? Enumerable.Empty<string>()).Where(d => !string.IsNullOrWhiteSpace(d)).Select(d => d.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            List<string> present = null;
            foreach (IGrouping<string, Item> device in items.GroupBy(i => i.Device, StringComparer.OrdinalIgnoreCase))
            {
                List<string> targets = names.Where(n => EngineAircraftGrips.SameDevice(device.Key, n)).ToList();
                if (targets.Count == 0)
                {
                    string name = DeviceProbe.RemoveGuid(device.Key);
                    List<string> sameName = names.Where(n => string.Equals(DeviceProbe.RemoveGuid(n), name, StringComparison.OrdinalIgnoreCase)).ToList();
                    if (sameName.Count == 1)
                    {
                        if (present == null)
                            present = (connected == null ? Connected(warnings) : connected()).ToList();
                        // (two of a kind: the reserved one is connected, or another one of that name is: not this device)
                        List<string> ofName = present.Where(p => string.Equals(DeviceProbe.RemoveGuid(p), name, StringComparison.OrdinalIgnoreCase)).ToList();
                        if (ofName.All(p => EngineAircraftGrips.SameDevice(p, sameName[0])))
                            targets = sameName;
                    }
                }
                foreach (string target in targets)
                {
                    foreach (Item item in device)
                        lookup.Add(target, item.Input, item.Program, item.Forward);
                }
            }
            return lookup;
        }

        internal static List<string> Connected(List<string> warnings)
        {
            try
            {
                return GameDeviceDirectory.Discover(warnings ?? new List<string>()).Devices.Where(d => d.Connected).Select(d => d.JoyProName).ToList();
            }
            catch (Exception ex)
            {
                JoyPro.Logging.JoyProLog.Warn("Reserved", "The connected devices could not be read", ex);
                return new List<string>();
            }
        }

        // Pick: marks the inputs of a setup (EngineSetupWizard.Devices). SetupRequest.Inputs holds only the others, so
        // whatever the planner looks at by itself is free of them.
        internal static void Mark(List<SetupInput> inputs, IEnumerable<SetupDevice> devices, List<string> warnings)
        {
            Lookup reserved = For(devices.Select(d => d.Device), warnings, () => devices.Where(d => d.Connected).Select(d => d.Device));
            if (!reserved.Any)
                return;
            foreach (SetupInput input in inputs)
                input.Reserved = reserved.Program(input.Device, input.Input);
        }

        // "Left free for other programs: VKB Gladiator Button 17 (OpenKneeboard), ..." - "" without any.
        internal static string LeftFreeText(IEnumerable<Item> items)
        {
            return SetupReserved.LeftFree(Sorted(items).Select(i => Words(i.Device, i.Input) + " (" + i.Program + ")"));
        }

        internal static string Words(string device, string input)
        {
            return EngineAutoAssign.DeviceText(device) + " " + DeviceVocabulary.InputName(input);
        }

        // ---- the check ----

        // A reserved input something in the profile uses.
        public sealed class Use
        {
            // "<device>§<input>"
            public string Key { get; set; }
            public string Message { get; set; }
            public string Device { get; set; }
            public string Input { get; set; }
            public string Program { get; set; }
            public bool IsAxis { get; set; }
            public List<string> Relations { get; set; }
            public List<string> Modifiers { get; set; }
            // JoyPro's own virtual joystick writes this vJoy input ("the virtual joystick (...)", a virtual function).
            public List<string> Virtual { get; set; }
            // The profile's own binds of that program on it (OpenKneeboard).
            public List<string> Owners { get; set; }
            // Not on the list: found in the program's own file.
            public bool FoundOnly { get; set; }
            // Ignored by the user; ShownAgain: ignored before, back because these joined since (relations; a modifier as
            // "modifier <name>").
            public bool Kept { get; set; }
            public bool ShownAgain { get; set; }
            public List<string> NowAlsoIn { get; set; }

            public Use()
            {
                Relations = new List<string>();
                Modifiers = new List<string>();
                Virtual = new List<string>();
                Owners = new List<string>();
                NowAlsoIn = new List<string>();
            }

            internal List<string> Members()
            {
                return Relations.Concat(Modifiers.Select(m => "modifier " + m)).Concat(Virtual).ToList();
            }
        }

        // Every (relation, modifier) of the profile on a device input: relation or modifier name, device, input.
        private static IEnumerable<Tuple<string, bool, string, string>> ProfileInputs()
        {
            foreach (KeyValuePair<string, Bind> entry in MultiBind.WithActiveExtras(InternalDataManagement.AllBinds))
            {
                Bind bind = entry.Value;
                if (bind == null)
                    continue;
                Relation relation = bind.Rl;
                if (relation == null && InternalDataManagement.AllRelations != null)
                    InternalDataManagement.AllRelations.TryGetValue(entry.Key ?? string.Empty, out relation);
                string name = relation != null && !string.IsNullOrWhiteSpace(relation.NAME) ? relation.NAME : entry.Key ?? string.Empty;
                string input = relation != null ? (relation.ISAXIS ? bind.JAxis : bind.JButton) : string.IsNullOrWhiteSpace(bind.JAxis) ? bind.JButton : bind.JAxis;
                if (name.Length > 0 && !string.IsNullOrWhiteSpace(bind.Joystick) && !string.IsNullOrWhiteSpace(input))
                    yield return Tuple.Create(name, false, bind.Joystick.Trim(), input.Trim());
                foreach (Modifier modifier in (bind.AllReformers ?? new List<string>()).Select(Modifier.ReformerToMod).Where(m => m != null))
                {
                    if (!string.IsNullOrWhiteSpace(modifier.device) && !string.IsNullOrWhiteSpace(modifier.key))
                        yield return Tuple.Create(modifier.name ?? string.Empty, true, modifier.device.Trim(), modifier.key.Trim());
                }
            }
            foreach (Modifier modifier in (InternalDataManagement.AllModifiers ?? new Dictionary<string, Modifier>()).Values.Where(m => m != null))
            {
                if (!string.IsNullOrWhiteSpace(modifier.device) && !string.IsNullOrWhiteSpace(modifier.key))
                    yield return Tuple.Create(modifier.name ?? string.Empty, true, modifier.device.Trim(), modifier.key.Trim());
            }
        }

        // The inputs the loaded profile binds for another program (OpenKneeboard) and the relations that do.
        public sealed class ProfileItem
        {
            public string Device { get; set; }
            public string Input { get; set; }
            public string Program { get; set; }
            public List<string> Relations { get; set; }
        }

        internal static List<ProfileItem> OfProfile()
        {
            if (Off)
                return new List<ProfileItem>();
            List<Item> items = OpenKneeboardReserved.FromProfile();
            if (items.Count == 0)
                return new List<ProfileItem>();
            List<Tuple<string, bool, string, string>> used = ProfileInputs().Where(u => !u.Item2).ToList();
            return items.Select(i => new ProfileItem
            {
                Device = i.Device, Input = i.Input, Program = i.Program,
                Relations = used.Where(u => string.Equals(u.Item3, i.Device, StringComparison.OrdinalIgnoreCase) && Normalize(u.Item4) == i.Input && OpenKneeboardReserved.Owns(u.Item1, i.Program))
                    .Select(u => u.Item1).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
            }).ToList();
        }

        private static List<string> OwnersOf(List<ProfileItem> own, string device, string input, string program)
        {
            return own.Where(o => o.Input == input && string.Equals(o.Program, program, StringComparison.OrdinalIgnoreCase) && EngineAircraftGrips.SameDevice(o.Device, device))
                .SelectMany(o => o.Relations).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        internal static List<Use> Uses(bool includeKept, List<string> warnings = null)
        {
            List<Use> uses = new List<Use>();
            List<Tuple<string, bool, string, string>> used = ProfileInputs().ToList();
            Lookup reserved = For(used.Select(u => u.Item3), warnings);
            if (!reserved.Any)
                return WithVirtual(uses, includeKept);
            Dictionary<string, Use> byKey = new Dictionary<string, Use>(StringComparer.OrdinalIgnoreCase);
            foreach (Tuple<string, bool, string, string> item in used)
            {
                string program = reserved.Program(item.Item3, item.Item4);
                if (program.Length == 0 || (!item.Item2 && OpenKneeboardReserved.Owns(item.Item1, program)))
                    continue;
                string input = Normalize(item.Item4);
                string key = item.Item3 + "§" + input;
                Use use;
                if (!byKey.TryGetValue(key, out use))
                {
                    JoyInput parsed;
                    byKey[key] = use = new Use { Key = key, Device = item.Item3, Input = input, Program = program, IsAxis = GameInputTokens.TryParse(input, out parsed) && parsed.Kind == JoyInputKind.Axis };
                    uses.Add(use);
                }
                List<string> list = item.Item2 ? use.Modifiers : use.Relations;
                if (!list.Contains(item.Item1, StringComparer.OrdinalIgnoreCase))
                    list.Add(item.Item1);
            }
            return WithVirtual(uses, includeKept);
        }

        // Adds what the virtual joystick writes, the texts and what the user ignored.
        private static List<Use> WithVirtual(List<Use> uses, bool includeKept)
        {
            if (!Off)
            {
                foreach (KeyValuePair<VJoyReserved.Target, string> item in VJoyReserved.Uses(EngineVJoy.LoadSettings()))
                {
                    string key = item.Key.DeviceName + "§" + item.Key.Token;
                    Use use = uses.FirstOrDefault(u => string.Equals(u.Key, key, StringComparison.OrdinalIgnoreCase));
                    if (use == null)
                        uses.Add(use = new Use { Key = key, Device = item.Key.DeviceName, Input = item.Key.Token, Program = item.Key.Program, FoundOnly = !item.Key.OnList, IsAxis = item.Key.Token.IndexOf("BTN", StringComparison.Ordinal) < 0 });
                    if (!use.Virtual.Contains(item.Value))
                        use.Virtual.Add(item.Value);
                }
            }
            if (uses.Count == 0)
                return uses;
            EngineIgnoredWarnings.Index ignored = EngineIgnoredWarnings.Read();
            List<ProfileItem> own = OfProfile();
            foreach (Use use in uses)
            {
                use.Owners = OwnersOf(own, use.Device, use.Input, use.Program);
                List<string> who = use.Relations.Concat(use.Modifiers.Select(m => "the modifier " + m)).Concat(use.Virtual).ToList();
                use.Message = DeviceVocabulary.InputName(use.Input) + " on " + EngineAutoAssign.DeviceText(use.Device) + (use.FoundOnly ? " is used by " : " is reserved for ") + ForText(use.Program) + ", but " +
                              string.Join(", ", who) + (who.Count == 1 ? " uses it" : " use it");
                List<string> now = use.Members();
                use.Kept = ignored.Covers(EngineIgnoredWarnings.ReservedPrefix, use.Key, now);
                EngineIgnoredWarnings.Entry before = use.Kept ? null : ignored.ShownAgain(EngineIgnoredWarnings.ReservedPrefix, use.Key, now);
                if (before != null)
                {
                    use.ShownAgain = true;
                    use.NowAlsoIn = now.Where(n => !before.Set.Contains(n)).ToList();
                }
            }
            return uses.Where(u => includeKept || !u.Kept).ToList();
        }

        // ---- the list with the loaded profile's uses ----

        internal static ListResult List(string device)
        {
            ListResult result = new ListResult { File = FilePath() };
            List<Item> items = Load(result.Warnings);
            List<ProfileItem> own = OfProfile();
            HashSet<Item> profileOnly = new HashSet<Item>();
            foreach (ProfileItem item in own.Where(o => !items.Any(i => i.Input == o.Input && EngineAircraftGrips.SameDevice(i.Device, o.Device))).ToList())
            {
                Item added = new Item { Device = item.Device, Input = item.Input, Program = item.Program, Action = string.Empty };
                items.Add(added);
                profileOnly.Add(added);
            }
            if (items.Count == 0)
                return result;
            List<string> connected = Connected(null);
            List<Tuple<string, bool, string, string>> used = ProfileInputs().ToList();
            foreach (Item item in Sorted(items).Where(i => string.IsNullOrEmpty(device) || EngineAircraftGrips.SameDevice(i.Device, device)))
            {
                string name = EngineDeviceAliases.Lookup(item.Device);
                // (the uses are found like the check finds them: also under a new instance GUID)
                List<Tuple<string, bool, string, string>> mine = used.Where(u => Normalize(u.Item4) == item.Input && (EngineAircraftGrips.SameDevice(item.Device, u.Item3) ||
                    string.Equals(DeviceProbe.RemoveGuid(item.Device), DeviceProbe.RemoveGuid(u.Item3), StringComparison.OrdinalIgnoreCase) && !connected.Any(c => EngineAircraftGrips.SameDevice(c, item.Device)))).ToList();
                List<string> owners = OwnersOf(own, item.Device, item.Input, item.Program);
                result.Reserved.Add(new ListEntry
                {
                    Owners = owners,
                    FromProfile = profileOnly.Contains(item),
                    Device = item.Device,
                    DeviceName = string.IsNullOrWhiteSpace(name) ? EngineAutoAssign.DeviceText(item.Device) : name,
                    Input = item.Input,
                    InputName = DeviceVocabulary.InputName(item.Input),
                    Program = item.Program,
                    Action = item.Action,
                    Forward = item.Forward,
                    Connected = connected.Any(c => EngineAircraftGrips.SameDevice(c, item.Device)),
                    Relations = mine.Where(u => !u.Item2).Select(u => u.Item1).Distinct(StringComparer.OrdinalIgnoreCase).Except(owners, StringComparer.OrdinalIgnoreCase).ToList(),
                    Modifiers = mine.Where(u => u.Item2).Select(u => u.Item1).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
                });
            }
            return result;
        }

        // null keeps what an entry has (action: another program's action goes).
        internal static bool Set(List<Item> items, string device, string input, string program, string action = null, bool? forward = null)
        {
            Item own = items.FirstOrDefault(i => i.Input == input && EngineAircraftGrips.SameDevice(i.Device, device));
            if (own == null)
            {
                // (one spelling per device in the file)
                items.Add(new Item { Device = items.Where(i => EngineAircraftGrips.SameDevice(i.Device, device)).Select(i => i.Device).FirstOrDefault() ?? device, Input = input,
                    Program = CleanProgram(program), Action = EngineReservedImport.CleanAction(action), Forward = forward ?? false });
                return true;
            }
            string newProgram = program == null ? own.Program : CleanProgram(program);
            string newAction = action != null ? EngineReservedImport.CleanAction(action) : newProgram == own.Program ? own.Action : string.Empty;
            bool newForward = forward ?? own.Forward;
            if (newProgram == own.Program && newAction == own.Action && newForward == own.Forward)
                return false;
            own.FromFile = own.FromFile && newProgram == own.Program;
            own.Program = newProgram;
            own.Action = newAction;
            own.Forward = newForward;
            return true;
        }

        // A device under another name (devices exchange): its reservations go along, input by input.
        internal static int Rename(string oldDevice, string newDevice, List<string> warnings)
        {
            if (Load(null).All(i => !EngineAircraftGrips.SameDevice(i.Device, oldDevice)))
                return 0;
            int moved = Move(oldDevice, newDevice, input => input, warnings).Count;
            List<Item> after = Load(null);
            List<string> stay = after.Where(i => EngineAircraftGrips.SameDevice(i.Device, oldDevice) && after.Any(n => n.Input == i.Input && EngineAircraftGrips.SameDevice(n.Device, newDevice))).Select(i => DeviceVocabulary.InputName(i.Input) + " (" + i.Program + ")").ToList();
            if (stay.Count > 0)
                Warn(warnings, "Still reserved on the old device, because the new one has another reservation there: " + string.Join(", ", stay) + ".");
            return moved;
        }

        // What the automatic remap says when the new device has another name (the same product, renamed): its reservations are
        // not found by name then, and the list is the user's to change. "" = nothing to say.
        internal static string AfterRemap(string oldDevice, string newDevice)
        {
            if (Off || string.Equals(DeviceProbe.RemoveGuid(oldDevice), DeviceProbe.RemoveGuid(newDevice), StringComparison.OrdinalIgnoreCase) ||
                Load(null).All(i => !EngineAircraftGrips.SameDevice(i.Device, oldDevice)))
                return string.Empty;
            return "The buttons reserved for other programs are still listed under the old name '" + DeviceProbe.RemoveGuid(oldDevice) + "'. Reserve them on '" + DeviceProbe.RemoveGuid(newDevice) + "' again.";
        }

        // Moves the reservations of a device to the inputs map names ("" = stays). Returns the moved ones (old input).
        internal static List<Item> Move(string oldDevice, string newDevice, Func<string, string> map, List<string> warnings)
        {
            List<Item> moved = new List<Item>();
            string error = Update(items =>
            {
                foreach (Item item in items.Where(i => EngineAircraftGrips.SameDevice(i.Device, oldDevice)).ToList())
                {
                    string target = Normalize(map(item.Input));
                    if (target.Length == 0)
                        continue;
                    Item there = items.FirstOrDefault(i => i != item && i.Input == target && EngineAircraftGrips.SameDevice(i.Device, newDevice));
                    if (there != null && !string.Equals(there.Program, item.Program, StringComparison.OrdinalIgnoreCase))
                        continue;
                    moved.Add(new Item { Device = item.Device, Input = item.Input, Program = item.Program });
                    if (there != null)
                    {
                        items.Remove(item);
                        continue;
                    }
                    item.Device = newDevice;
                    item.Input = target;
                }
                return moved.Count > 0;
            }, warnings);
            if (error.Length == 0)
                return moved;
            Warn(warnings, error);
            return new List<Item>();
        }

        internal static string ToText(ListResult result)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Reserved inputs: " + result.Reserved.Count.ToString(CultureInfo.InvariantCulture));
            foreach (ListEntry entry in result.Reserved)
            {
                sb.AppendLine("  - " + entry.DeviceName + " | " + entry.Input + " (" + entry.InputName + ") | " + entry.Program + (entry.Action.Length > 0 ? ": " + entry.Action : string.Empty) + (entry.Forward ? " | also passed on to the virtual joystick" : string.Empty) + (entry.Connected ? string.Empty : " | not connected") +
                              (entry.Owners.Count > 0 ? " | set by the bind " + string.Join(", ", entry.Owners) : string.Empty) +
                              (entry.Relations.Count > 0 ? " | used by " + string.Join(", ", entry.Relations) : string.Empty) +
                              (entry.Modifiers.Count > 0 ? " | modifier " + string.Join(", ", entry.Modifiers) : string.Empty));
            }
            foreach (string note in result.Notes)
                sb.AppendLine(note);
            foreach (string warning in result.Warnings)
                sb.AppendLine("Warning: " + warning);
            return sb.ToString().TrimEnd();
        }
    }

    internal static partial class Program
    {
        private const string ReserveUsage = "devices reserve list [--device <device>] | set <device> <input> [--program <name>] [--action <text>] [--forward on|off] | import openkneeboard|voiceattack [--file <path>] [--take ...] | remove <device> <input> | remove <device> --all";

        // devices reserve list | set | remove (EngineReservedInputs): the list of this PC; the profile is never changed.
        private static int RunDevicesReserve(List<string> args, string outPath, bool textOutput)
        {
            CommandChangedNothing = true;
            string action = args.Count == 0 || args[0].StartsWith("--", StringComparison.Ordinal) ? "list" : args[0].ToLowerInvariant();
            List<string> rest = args.Count > 0 && !args[0].StartsWith("--", StringComparison.Ordinal) ? args.Skip(1).ToList() : args.ToList();
            if (action == "import" || action == "read")
                return RunDevicesReserveImport(rest, outPath, textOutput);
            string device = PopOptionValue(rest, "--device");
            string does = PopOptionValue(rest, "--action");
            string pass = PopOptionValue(rest, "--forward");
            if (pass != null && !new[] { "on", "off", "true", "false" }.Contains(pass.Trim().ToLowerInvariant()))
                return Fail("--forward must be on or off.");
            bool? forward = pass == null ? (bool?)null : pass.Trim().ToLowerInvariant() == "on" || pass.Trim().ToLowerInvariant() == "true";
            string input = PopOptionValue(rest, "--input");
            string program = PopOptionValue(rest, "--program") ?? PopOptionValue(rest, "--for");
            bool all = PopFlag(rest, "--all");
            string unknown = rest.FirstOrDefault(a => a.StartsWith("--", StringComparison.Ordinal));
            if (unknown != null)
                return Fail("Unknown devices reserve argument(s): " + unknown + ". Usage: " + ReserveUsage);
            if (device == null && rest.Count > 0)
            {
                device = rest[0];
                rest.RemoveAt(0);
            }
            if (input == null && rest.Count > 0 && action != "list")
            {
                input = rest[0];
                rest.RemoveAt(0);
            }
            if (rest.Count > 0)
                return Fail("Unknown devices reserve argument(s): " + string.Join(" ", rest) + ". Usage: " + ReserveUsage);

            if (action != "set" && action != "add" && (does != null || pass != null))
                return Fail("--action and --forward belong to devices reserve set.");
            string resolved = null;
            if (!string.IsNullOrWhiteSpace(device))
            {
                string error;
                resolved = ResolveReservedDevice(device.Trim(), out error);
                if (resolved.Length == 0)
                    return Fail(error);
            }
            List<string> warnings = new List<string>();
            int changed = 0;
            string failure = string.Empty;
            switch (action)
            {
                case "list":
                    if (all || input != null || program != null)
                        return Fail("devices reserve list takes only --device <device>.");
                    break;
                case "set":
                case "add":
                {
                    if (resolved == null || string.IsNullOrWhiteSpace(input) || all)
                        return Fail("devices reserve set requires <device> <input> [--program <name>].");
                    if (IsKeyboardDevice(resolved))
                        return Fail("devices reserve is for joysticks and other game controllers, not for the keyboard or mouse.");
                    string token = EngineReservedInputs.Normalize(input);
                    if (token.Length == 0)
                        return Fail("Unknown input '" + input + "'. Use an input id such as JOY_BTN17, JOY_BTN_POV1_U or JOY_X (engine devices inputs lists them).");
                    failure = EngineReservedInputs.Update(items =>
                    {
                        changed = EngineReservedInputs.Set(items, resolved, token, program, does, forward) ? 1 : 0;
                        return changed > 0;
                    }, warnings);
                    break;
                }
                case "remove":
                case "clear":
                {
                    if (resolved == null || string.IsNullOrWhiteSpace(input) == !all)
                        return Fail("devices reserve remove requires <device> <input>, or <device> --all.");
                    string token = all ? string.Empty : EngineReservedInputs.Normalize(input);
                    if (!all && token.Length == 0)
                        return Fail("Unknown input '" + input + "'. Use an input id such as JOY_BTN17, JOY_BTN_POV1_U or JOY_X (engine devices inputs lists them).");
                    failure = EngineReservedInputs.Update(items =>
                    {
                        changed = items.RemoveAll(i => EngineAircraftGrips.SameDevice(i.Device, resolved) && (all || i.Input == token));
                        return changed > 0;
                    }, warnings);
                    if (failure.Length == 0 && changed == 0)
                        return Fail(all ? "Nothing is reserved on " + resolved + "." : token + " on " + resolved + " is not reserved.");
                    break;
                }
                default:
                    return Fail("Unknown devices reserve action: " + action + " (list, set, import, remove).");
            }
            if (failure.Length > 0)
                return Fail(failure);
            EngineReservedInputs.ListResult result = EngineReservedInputs.List(action == "list" ? resolved : null);
            result.Changed = changed;
            result.Warnings.InsertRange(0, warnings);
            EmitPayload(textOutput ? EngineReservedInputs.ToText(result) : EngineSerialization.ToJson(result), outPath);
            return 0;
        }

        // The full device name, or a name (its own one, the alias) only one device has: connected, in the profile or in the
        // list. Never the nearest one: a reservation on the wrong device would leave the wrong button free.
        private static string ResolveReservedDevice(string token, out string error)
        {
            error = string.Empty;
            List<string> known = EngineReservedInputs.Load(null).Select(i => i.Device)
                .Concat(EngineReservedInputs.Connected(null)).Concat(ProfileDeviceUse().Select(u => u.Device)).Where(d => !string.IsNullOrWhiteSpace(d)).Select(d => d.Trim()).ToList();
            string exact = known.FirstOrDefault(d => string.Equals(d, token, StringComparison.OrdinalIgnoreCase));
            if (exact != null)
                return exact;
            Guid guid;
            if (TryDeviceGuid(token, out guid))
                return CollapseSpaces(token);
            foreach (Func<string, bool> tier in new Func<string, bool>[]
            {
                d => string.Equals(DeviceProbe.RemoveGuid(d), token, StringComparison.OrdinalIgnoreCase) || string.Equals(EngineDeviceAliases.Lookup(d), token, StringComparison.OrdinalIgnoreCase),
                d => d.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0
            })
            {
                List<string> found = new List<string>();
                foreach (string device in known.Where(tier))
                {
                    if (!found.Any(f => EngineAircraftGrips.SameDevice(f, device)))
                        found.Add(device);
                }
                if (found.Count == 1)
                    return found[0];
                if (found.Count > 1)
                {
                    error = "'" + token + "' fits several devices: " + string.Join(", ", found) + ". Use the full name with its {id}.";
                    return string.Empty;
                }
            }
            error = "No device '" + token + "'. Known devices: " + string.Join(", ", known.Distinct(StringComparer.OrdinalIgnoreCase)) + ".";
            return string.Empty;
        }
    }
}
