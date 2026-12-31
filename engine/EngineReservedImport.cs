using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using JoyPro.DeviceReference;
using JoyPro.Engine.Games;

namespace JoyPro.Engine
{
    // The buttons OpenKneeboard and VoiceAttack listen to, read from their own files as proposals for the list of reserved
    // inputs (docs/reserved-inputs.md "Read from the other program"). Only read, never written; nothing is reserved until
    // the user takes a proposal (devices reserve import ... --take), and reading again never removes anything.
    internal static class EngineReservedImport
    {
        internal const string OpenKneeboard = "OpenKneeboard";
        internal const string VoiceAttack = "VoiceAttack";
        private const int MaxAction = 160;

        public sealed class Proposal
        {
            // "<device>§<input>", what --take names; "" when it cannot be taken.
            public string Key { get; set; }
            // The device as JoyPro names it; "" when JoyPro does not know it.
            public string Device { get; set; }
            public string DeviceName { get; set; }
            public int Joystick { get; set; }
            public string Input { get; set; }
            public string InputName { get; set; }
            // What the program does with it.
            public string Action { get; set; }
            // The program it is reserved for already; "" when it is free.
            public string ReservedFor { get; set; }
            public bool CanTake { get; set; }
            public string Reason { get; set; }

            public Proposal()
            {
                Key = Device = DeviceName = Input = InputName = Action = ReservedFor = Reason = string.Empty;
            }
        }

        // A joystick number of VoiceAttack. FromProgram: VoiceAttack's own settings name the device; else the user picks it.
        public sealed class JoystickChoice
        {
            public int Number { get; set; }
            public string Device { get; set; }
            public string DeviceName { get; set; }
            public bool FromProgram { get; set; }
            public int Buttons { get; set; }
        }

        public sealed class Result
        {
            public string Program { get; set; }
            public string File { get; set; }
            public bool Found { get; set; }
            public string Error { get; set; }
            public List<JoystickChoice> Joysticks { get; set; }
            public List<Proposal> Items { get; set; }
            // Shortcuts JoyPro cannot read (a hat of VoiceAttack, the mouse wheel).
            public int Skipped { get; set; }
            public int Changed { get; set; }
            public List<string> Warnings { get; set; }

            public Result()
            {
                Program = File = Error = string.Empty;
                Joysticks = new List<JoystickChoice>();
                Items = new List<Proposal>();
                Warnings = new List<string>();
            }
        }

        private sealed class Raw
        {
            public Guid Guid;
            public string DeviceName = string.Empty;
            // The device as JoyPro names it, when it is known without its id (the user chose it).
            public string Device = string.Empty;
            public int Joystick;
            public string Input;
            public string Action;
        }

        internal static Result Read(string program, string file, IDictionary<int, string> joysticks)
        {
            Result result = new Result { Program = program };
            List<Raw> found = new List<Raw>();
            Names names = new Names();
            if (program == OpenKneeboard)
                ReadOpenKneeboard(file, result, found);
            else
                ReadVoiceAttack(file, joysticks, result, found, names);
            List<EngineReservedInputs.Item> reserved = EngineReservedInputs.Load(result.Warnings);
            foreach (IGrouping<string, Raw> group in found.GroupBy(f => (f.Device.Length > 0 ? f.Device : f.Guid.ToString("D") + "|" + f.Joystick.ToString(CultureInfo.InvariantCulture)) + "§" + f.Input, StringComparer.OrdinalIgnoreCase))
            {
                Raw first = group.First();
                string device = first.Device.Length > 0 ? first.Device : names.Of(first.Guid);
                Proposal item = new Proposal
                {
                    Device = device,
                    DeviceName = device.Length > 0 ? names.Words(device) : first.DeviceName.Trim(),
                    Joystick = first.Joystick,
                    Input = first.Input,
                    InputName = DeviceVocabulary.InputName(first.Input),
                    Action = Together(group.Select(g => g.Action))
                };
                if (device.Length == 0)
                    item.Reason = first.Joystick > 0 && first.Guid == Guid.Empty
                        ? "Choose which of your devices this joystick is."
                        : "This device is not connected and not in your profile.";
                else
                {
                    EngineReservedInputs.Item own = reserved.FirstOrDefault(r => r.Input == first.Input && EngineAircraftGrips.SameDevice(r.Device, device));
                    item.ReservedFor = own == null ? string.Empty : own.Program;
                    if (own != null)
                        item.Reason = "Already reserved for " + EngineReservedInputs.ForText(own.Program) + ".";
                    else
                    {
                        item.CanTake = true;
                        item.Key = device + "§" + first.Input;
                    }
                }
                result.Items.Add(item);
            }
            result.Items = result.Items.OrderBy(i => i.Device.Length == 0).ThenBy(i => i.Joystick).ThenBy(i => i.DeviceName, StringComparer.CurrentCultureIgnoreCase).ThenBy(i => DeviceVocabulary.NaturalKey(i.Input), StringComparer.Ordinal).ToList();
            foreach (JoystickChoice joystick in result.Joysticks)
                joystick.Buttons = result.Items.Count(i => i.Joystick == joystick.Number);
            if (result.Skipped > 0)
                result.Warnings.Add(result.Skipped == 1
                    ? "1 shortcut was left out: JoyPro cannot read it (a hat or the mouse wheel). Reserve it by hand if you use it."
                    : result.Skipped.ToString(CultureInfo.InvariantCulture) + " shortcuts were left out: JoyPro cannot read them (a hat or the mouse wheel). Reserve them by hand if you use them.");
            return result;
        }

        // ---- OpenKneeboard: its button file (engine/Games/OpenKneeboard*.cs) ----

        private static void ReadOpenKneeboard(string file, Result result, List<Raw> found)
        {
            if (string.IsNullOrWhiteSpace(file))
            {
                OpenKneeboardProfiles profiles = OpenKneeboardProfiles.Find();
                if (profiles == null)
                {
                    result.Error = "OpenKneeboard has no settings on this PC. Start it once, or choose its DirectInput.json.";
                    return;
                }
                file = profiles.File;
            }
            result.File = file;
            GameIoResult io = new GameIoResult();
            OpenKneeboardDocument document;
            byte[] bytes;
            if (!OpenKneeboardIntegration.TryOpen(file, io, out document, out bytes))
            {
                result.Error = io.Errors.FirstOrDefault() ?? "OpenKneeboard's button file could not be read.";
                return;
            }
            result.Found = true;
            result.Warnings.AddRange(io.Steps);
            GameCatalog catalog = new OpenKneeboardIntegration().BuiltInCatalog();
            foreach (OpenKneeboardDocument.Device device in document.Devices.Where(d => d.IsController))
            {
                foreach (OpenKneeboardDocument.Binding binding in device.Bindings)
                {
                    GameAction action = catalog.Find(OpenKneeboardIntegration.Canonical(binding.Action));
                    List<string> tokens = new List<string>();
                    foreach (ulong button in binding.Buttons ?? new List<ulong>())
                    {
                        string token;
                        if (OpenKneeboardIntegration.TryDecode(button, out token))
                            tokens.Add(token);
                    }
                    if (tokens.Count == 0 || tokens.Count < binding.Buttons.Count)
                        result.Skipped++;
                    foreach (string token in tokens)
                        found.Add(new Raw { Guid = device.Guid, DeviceName = device.Name, Input = token, Action = With(action == null ? binding.Action : action.Title, tokens.Where(t => t != token).Select(DeviceVocabulary.InputName)) });
                }
            }
        }

        private static string With(string action, IEnumerable<string> others)
        {
            string together = string.Join(" + ", others);
            return CleanAction(action) + (together.Length > 0 ? " (together with " + together + ")" : string.Empty);
        }

        // ---- VoiceAttack: its command database and the devices of its settings ----

        private static void ReadVoiceAttack(string file, IDictionary<int, string> chosen, Result result, List<Raw> found, Names names)
        {
            string own = VoiceAttackFile.DefaultPath();
            if (string.IsNullOrWhiteSpace(file))
            {
                file = own;
                if (!File.Exists(file))
                {
                    result.Error = "VoiceAttack's commands were not found on this PC (" + file + "). Choose the file VoiceAttack.dat.";
                    return;
                }
            }
            result.File = file;
            VoiceAttackFile commands;
            try
            {
                commands = VoiceAttackFile.Read(file);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is FormatException || ex is ArgumentException || ex is NotSupportedException)
            {
                JoyPro.Logging.JoyProLog.Warn("Reserved", "VoiceAttack's file was not read: " + ex.Message);
                result.Error = ex is FormatException
                    ? "JoyPro cannot read this file: it is damaged or from another version of VoiceAttack. You can reserve the buttons by hand."
                    : "JoyPro cannot open this file. Close VoiceAttack and try again, or reserve the buttons by hand.";
                return;
            }
            result.Found = true;
            result.Skipped = commands.Skipped;
            if (commands.UnreadProfiles > 0)
                result.Warnings.Add("JoyPro could not read every VoiceAttack profile (" + commands.UnreadProfiles.ToString(CultureInfo.InvariantCulture) + " left out). Reserve their buttons by hand.");
            // VoiceAttack's settings on this PC name the devices of its own database, not those of a file from elsewhere.
            List<VoiceAttackFile.Joystick> known = OpenKneeboardProfiles.Same(own, file) ? VoiceAttackFile.Joysticks() : new List<VoiceAttackFile.Joystick>();
            Dictionary<int, string> remembered = EngineReservedInputs.VoiceAttackJoysticks();
            foreach (int number in commands.Shortcuts.SelectMany(s => s.Buttons).Select(b => b.Joystick).Distinct().OrderBy(n => n))
            {
                VoiceAttackFile.Joystick joystick = known.FirstOrDefault(j => j.Number == number);
                string device;
                bool fromProgram = joystick != null;
                if (chosen != null && chosen.TryGetValue(number, out device))
                    fromProgram = false;
                else if (fromProgram)
                    device = names.Of(joystick.Guid);
                else if (!remembered.TryGetValue(number, out device))
                    device = string.Empty;
                result.Joysticks.Add(new JoystickChoice
                {
                    Number = number,
                    Device = device,
                    DeviceName = device.Length > 0 ? names.Words(device) : joystick != null ? joystick.Name.Trim() : string.Empty,
                    FromProgram = fromProgram
                });
                if (joystick != null && !joystick.Enabled)
                    result.Warnings.Add("Joystick " + number.ToString(CultureInfo.InvariantCulture) + " is switched off in VoiceAttack's options.");
                foreach (VoiceAttackFile.Shortcut shortcut in commands.Shortcuts)
                {
                    foreach (VoiceAttackFile.Button button in shortcut.Buttons.Where(b => b.Joystick == number))
                    {
                        found.Add(new Raw
                        {
                            Joystick = number,
                            Guid = fromProgram ? joystick.Guid : Guid.Empty,
                            Device = device,
                            DeviceName = fromProgram ? joystick.Name : "Joystick " + number.ToString(CultureInfo.InvariantCulture),
                            Input = GameInputTokens.ButtonToken(button.Index),
                            Action = With(shortcut.Command, shortcut.Buttons.Where(b => b != button)
                                .Select(b => (b.Joystick == number ? string.Empty : "Joystick " + b.Joystick.ToString(CultureInfo.InvariantCulture) + " ") + "Button " + (b.Index + 1).ToString(CultureInfo.InvariantCulture)))
                        });
                    }
                }
            }
        }

        // One line for what a button does. "Radio press" and "Radio release" (push to talk made of two commands) are "Radio".
        internal static string Together(IEnumerable<string> actions)
        {
            List<string> all = actions.Where(a => a.Length > 0).Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();
            Func<string, string> bare = a => Regex.Replace(a, @"[\s_-]+(press|pressed|release|released)$", string.Empty, RegexOptions.IgnoreCase);
            return CleanAction(string.Join(", ", all.GroupBy(bare, StringComparer.CurrentCultureIgnoreCase).Select(g => g.Count() > 1 ? g.Key : g.First())));
        }

        // A name from the other program's file, for one line of a list.
        internal static string CleanAction(string text)
        {
            string line = Regex.Replace(text ?? string.Empty, @"[\p{Cc}\p{Cf}\s]+", " ").Trim();
            return line.Length > MaxAction ? line.Substring(0, MaxAction).Trim() + "..." : line;
        }

        // JoyPro's names of the devices with these ids: connected, else in the profile or in the list.
        internal sealed class Names
        {
            private GameDeviceDirectory directory;
            private List<string> others;

            public string Of(Guid guid)
            {
                if (guid == Guid.Empty)
                    return string.Empty;
                if (directory == null)
                {
                    directory = GameDeviceDirectory.Discover(new List<string>());
                    others = Program.ReservedDeviceNames();
                }
                GameDevice device = directory.FindByInstanceGuid(guid);
                if (device != null && !string.IsNullOrEmpty(device.JoyProName))
                    return device.JoyProName;
                return others.FirstOrDefault(d =>
                {
                    string name;
                    Guid own;
                    return GameDeviceDirectory.TryParseJoyProName(d, out name, out own) && own == guid;
                }) ?? string.Empty;
            }

            public string Words(string device)
            {
                string alias = EngineDeviceAliases.Lookup(device);
                return string.IsNullOrWhiteSpace(alias) ? EngineAutoAssign.DeviceText(device) : alias;
            }
        }

        // ---- what the programs use on this PC now, for the virtual joystick (engine/VJoy/VJoyReserved.cs) ----

        // One command asks several times: kept for some seconds (the engine server lives long, the other programs save now
        // and then).
        private static List<EngineReservedInputs.Item> lastInUse;
        private static string lastInUseFor;
        private static System.Diagnostics.Stopwatch lastInUseAge;

        internal static List<EngineReservedInputs.Item> InUseNow()
        {
            List<EngineReservedInputs.Item> items = new List<EngineReservedInputs.Item>();
            if (EngineReservedInputs.Off)
                return items;
            string place = KnownFolders.LocalAppData() + "|" + KnownFolders.RoamingAppData();
            if (lastInUse != null && lastInUseFor == place && lastInUseAge.ElapsedMilliseconds < 3000)
                return lastInUse;
            foreach (string program in new[] { OpenKneeboard, VoiceAttack })
            {
                try
                {
                    if (program == VoiceAttack && !File.Exists(VoiceAttackFile.DefaultPath()))
                        continue;
                    items.AddRange(Read(program, null, null).Items.Where(i => i.Device.Length > 0)
                        .Select(i => new EngineReservedInputs.Item { Device = i.Device, Input = i.Input, Program = program, Action = i.Action }));
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException)
                {
                    JoyPro.Logging.JoyProLog.Warn("Reserved", "The buttons of " + program + " were not read: " + ex.Message);
                }
            }
            lastInUse = items;
            lastInUseFor = place;
            lastInUseAge = System.Diagnostics.Stopwatch.StartNew();
            return items;
        }

        internal static string ToText(Result result)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(result.Program + ": " + (result.Error.Length > 0 ? result.Error : result.File));
            foreach (JoystickChoice joystick in result.Joysticks)
                sb.AppendLine("Joystick " + joystick.Number.ToString(CultureInfo.InvariantCulture) + ": " + (joystick.Device.Length > 0 ? joystick.Device + (joystick.FromProgram ? " (VoiceAttack's settings)" : string.Empty)
                    : joystick.FromProgram ? joystick.DeviceName + " (VoiceAttack's settings; not known to JoyPro)" : "not known, name it with --joystick " + joystick.Number.ToString(CultureInfo.InvariantCulture) + "=<device>"));
            if (result.Found)
                sb.AppendLine("Buttons found: " + result.Items.Count.ToString(CultureInfo.InvariantCulture));
            foreach (Proposal item in result.Items)
                sb.AppendLine("  - " + (item.DeviceName.Length > 0 ? item.DeviceName : "a device without a name") + " | " + item.Input + " (" + item.InputName + ") | " + item.Action + (item.CanTake ? string.Empty : " | " + item.Reason));
            if (result.Changed > 0)
                sb.AppendLine("Reserved now: " + result.Changed.ToString(CultureInfo.InvariantCulture));
            foreach (string warning in result.Warnings)
                sb.AppendLine("Note: " + warning);
            return sb.ToString().TrimEnd();
        }
    }

    internal static partial class Program
    {
        // Every device name of the profile and of the list of reserved inputs.
        internal static List<string> ReservedDeviceNames()
        {
            return ProfileDeviceUse().Select(u => u.Device).Concat(EngineReservedInputs.Load(null).Select(i => i.Device)).Where(d => !string.IsNullOrWhiteSpace(d)).Select(d => d.Trim()).ToList();
        }

        private const string ReserveImportUsage = "devices reserve import openkneeboard|voiceattack [--file <path>] [--joystick <n>=<device>]... [--take <device>§<input>]... [--take-all]";

        // devices reserve import: without --take only the proposals.
        private static int RunDevicesReserveImport(List<string> rest, string outPath, bool textOutput)
        {
            string file = PopOptionValue(rest, "--file");
            bool all = PopFlag(rest, "--take-all");
            List<string> take = new List<string>(), numbers = new List<string>();
            string value;
            while ((value = PopOptionValue(rest, "--take")) != null)
                take.Add(value.Trim());
            while ((value = PopOptionValue(rest, "--joystick")) != null)
                numbers.Add(value.Trim());
            if (rest.Count != 1)
                return Fail("Usage: " + ReserveImportUsage);
            string word = Regex.Replace(rest[0], @"[^A-Za-z]", string.Empty).ToLowerInvariant();
            string program = word == "openkneeboard" || word == "okb" ? EngineReservedImport.OpenKneeboard : word == "voiceattack" || word == "va" ? EngineReservedImport.VoiceAttack : null;
            if (program == null)
                return Fail("Unknown program: " + rest[0] + ". Usage: " + ReserveImportUsage);
            if (numbers.Count > 0 && program != EngineReservedImport.VoiceAttack)
                return Fail("--joystick is for VoiceAttack: OpenKneeboard's file names the devices.");
            Dictionary<int, string> joysticks = new Dictionary<int, string>();
            foreach (string item in numbers)
            {
                int split = item.IndexOf('='), number;
                if (split < 1 || !int.TryParse(item.Substring(0, split).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out number) || number < 1 || number > VoiceAttackFile.MaxJoysticks)
                    return Fail("--joystick needs <number>=<device>, for example --joystick 1=\"VKB Gladiator\".");
                string error;
                string device = ResolveReservedDevice(item.Substring(split + 1).Trim(), out error);
                if (device.Length == 0)
                    return Fail(error);
                joysticks[number] = device;
            }
            EngineReservedImport.Result result = EngineReservedImport.Read(program, file, joysticks);
            if ((all || take.Count > 0) && result.Error.Length > 0)
                return Fail(result.Error);
            if (all || take.Count > 0)
            {
                List<EngineReservedImport.Proposal> chosen = new List<EngineReservedImport.Proposal>();
                foreach (string key in take)
                {
                    EngineReservedImport.Proposal item = result.Items.FirstOrDefault(i => i.CanTake && string.Equals(i.Key, key, StringComparison.OrdinalIgnoreCase));
                    if (item == null)
                        return Fail("Not a button that can be taken from " + program + ": " + key + ". Nothing was reserved.");
                    chosen.Add(item);
                }
                if (all)
                    chosen = result.Items.Where(i => i.CanTake).ToList();
                List<string> warnings = new List<string>();
                int changed = 0;
                OpenKneeboardProfiles profiles = program == EngineReservedImport.OpenKneeboard ? OpenKneeboardProfiles.Find() : null;
                bool ownFile = profiles != null && profiles.IsFile(result.File);
                string failure = EngineReservedInputs.Update(items =>
                {
                    foreach (EngineReservedImport.Proposal item in chosen)
                    {
                        if (!EngineReservedInputs.Set(items, item.Device, item.Input, program, item.Action, null))
                            continue;
                        changed++;
                        items.First(i => i.Input == item.Input && EngineAircraftGrips.SameDevice(i.Device, item.Device)).FromFile = ownFile;
                    }
                    return changed > 0;
                }, warnings, joysticks.Count == 0 ? (Action<EngineReservedInputs.StoreFile>)null : store =>
                {
                    foreach (KeyValuePair<int, string> joystick in joysticks)
                        store.VoiceAttackJoysticks[joystick.Key.ToString(CultureInfo.InvariantCulture)] = joystick.Value;
                });
                if (failure.Length > 0)
                    return Fail(failure);
                result = EngineReservedImport.Read(program, file, joysticks);
                result.Changed = changed;
                result.Warnings.InsertRange(0, warnings);
            }
            EmitPayload(textOutput ? EngineReservedImport.ToText(result) : EngineSerialization.ToJson(result), outPath);
            return result.Error.Length > 0 ? 1 : 0;
        }
    }
}
