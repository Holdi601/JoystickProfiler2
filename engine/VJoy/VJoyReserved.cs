using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using JoyPro.DeviceReference;
using JoyPro.Engine.VJoy;

namespace JoyPro.Engine
{
    // The virtual joystick beside other programs (docs/reserved-inputs.md "The virtual joystick"). They listen to the
    // physical devices and to the vJoy devices alike:
    //   - Targets: vJoy inputs that are reserved, or that OpenKneeboard / VoiceAttack use now (EngineReservedImport.InUseNow):
    //     JoyPro gives none of them to a new slot or function output; one that is on such an input already stays and the
    //     check names both users;
    //   - Sources: a physical input reserved for a program is not passed on to a vJoy device or the Xbox pad (the game would
    //     react to it as well) unless the user allows it for that input (Item.Forward);
    //   - HiddenFrom: programs that stop seeing a device JoyPro hides (HidHide used as an allow list).
    internal static class VJoyReserved
    {
        internal sealed class Target
        {
            public int Device;
            public string DeviceName = string.Empty;
            // JOY_X, JOY_BTN12, POV1 (a whole hat: one direction in use takes it).
            public string Input = string.Empty;
            // As the other program has it (one direction of a hat).
            public string Token = string.Empty;
            public string Program = string.Empty;
            public string Action = string.Empty;
            // On the user's list; else only found in the program's own file.
            public bool OnList;
        }

        internal sealed class Targets
        {
            public readonly List<Target> Items = new List<Target>();
            // Inputs of a vJoy device JoyPro cannot tell apart now: free on no device.
            private readonly HashSet<string> anywhere = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            public bool Any { get { return Items.Count + anywhere.Count > 0; } }

            internal void AddAnywhere(string input)
            {
                anywhere.Add(input);
            }

            public Target On(int device, string input)
            {
                return Items.Count == 0 ? null : Items.FirstOrDefault(t => t.Device == device && string.Equals(t.Input, VJoyPlanner.Normalize(input), StringComparison.OrdinalIgnoreCase));
            }

            // May JoyPro pick this vJoy input by itself?
            public bool Has(int device, string input)
            {
                return anywhere.Contains(VJoyPlanner.Normalize(input)) || On(device, input) != null;
            }
        }

        internal static Targets FindTargets(VJoySettings settings)
        {
            Targets targets = new Targets();
            // Nothing of the virtual joystick is in use: no file and no device is looked at.
            if (settings.VirtualGames().Count == 0 && !settings.AllFunctions().Any())
                return targets;
            return FindTargetsNow(settings);
        }

        internal static Targets FindTargetsNow(VJoySettings settings)
        {
            Targets targets = new Targets();
            List<EngineReservedInputs.Item> listed = EngineReservedInputs.Load(null).Concat(EngineReservedInputs.Off ? new List<EngineReservedInputs.Item>() : Games.OpenKneeboardReserved.FromProfile()).Where(i => EngineVJoy.IsVJoyName(i.Device)).ToList();
            List<EngineReservedInputs.Item> used = EngineReservedImport.InUseNow().Where(i => EngineVJoy.IsVJoyName(i.Device)).ToList();
            if (listed.Count + used.Count == 0)
                return targets;
            Dictionary<int, string> names = EngineVJoy.DeviceNames(Enumerable.Range(1, VJoySettings.MaxDevices));
            foreach (EngineReservedInputs.Item item in listed.Concat(used))
            {
                VJoyInput input;
                int direction;
                if (!VJoyInput.TryFromBindToken(item.Input, out input, out direction))
                    continue;
                string slot = input.ToSlotToken();
                List<int> devices = names.Where(n => EngineAircraftGrips.SameDevice(n.Value, item.Device)).Select(n => n.Key).ToList();
                if (devices.Count == 0)
                {
                    targets.AddAnywhere(slot);
                    continue;
                }
                foreach (int device in devices)
                {
                    Target there = targets.On(device, slot);
                    if (there != null)
                    {
                        // Two programs on one input: both are named.
                        if (there.Program.IndexOf(item.Program, StringComparison.OrdinalIgnoreCase) < 0)
                            there.Program += " + " + item.Program;
                        if (there.Action.Length == 0)
                            there.Action = item.Action;
                        continue;
                    }
                    targets.Items.Add(new Target { Device = device, DeviceName = names[device], Input = slot, Token = item.Input, Program = item.Program, Action = item.Action ?? string.Empty, OnList = listed.Contains(item) });
                }
            }
            return targets;
        }

        internal static string ProgramWords(Target target)
        {
            return EngineReservedInputs.ForText(target.Program) + (target.Action.Length > 0 ? " (" + target.Action + ")" : string.Empty);
        }

        // "vJoy 1 Button 120 is used by OpenKneeboard (Kneeboard next page) and by <who>: ..."
        internal static string DoubleUseText(Target target, string who)
        {
            return "vJoy " + target.Device.ToString(CultureInfo.InvariantCulture) + " " + DeviceVocabulary.InputName(target.Token) + " is used by " + ProgramWords(target) + " and by " + who +
                   ": " + EngineReservedInputs.ForText(target.Program) + " reacts to it too. Give one of them another button.";
        }

        // The virtual joystick's own use of these inputs, for the check: target -> who writes it.
        internal static List<KeyValuePair<Target, string>> Uses(VJoySettings settings)
        {
            List<KeyValuePair<Target, string>> uses = new List<KeyValuePair<Target, string>>();
            Targets targets = FindTargets(settings);
            if (targets.Items.Count == 0)
                return uses;
            return EngineVJoy.BuildPlan(settings, null, false, false).ReservedUses;
        }

        // ---- the physical side ----

        internal sealed class LeftOut
        {
            public string Device = string.Empty;
            public string Input = string.Empty;
            public string Program = string.Empty;
            public List<string> Users = new List<string>();
        }

        // Which physical inputs of these devices the virtual joystick does not pass on; null when there are none.
        internal static EngineReservedInputs.Lookup Sources(IEnumerable<string> devices)
        {
            EngineReservedInputs.Lookup lookup = EngineReservedInputs.For(devices);
            return lookup.Any ? lookup : null;
        }

        internal static void Add(List<LeftOut> list, string device, string input, string program, string user)
        {
            if (list == null)
                return;
            string token = EngineReservedInputs.Normalize(input);
            LeftOut item = list.FirstOrDefault(l => l.Input == token && string.Equals(l.Device, device, StringComparison.OrdinalIgnoreCase));
            if (item == null)
                list.Add(item = new LeftOut { Device = device, Input = token, Program = program });
            if (!item.Users.Contains(user, StringComparer.OrdinalIgnoreCase))
                item.Users.Add(user);
        }

        internal static string LeftOutText(LeftOut item)
        {
            return DeviceVocabulary.InputName(item.Input) + " on " + EngineAutoAssign.DeviceText(item.Device) + " is reserved for " + EngineReservedInputs.ForText(item.Program) +
                   ", so the virtual joystick does not pass it on. In the game this does not work: " + string.Join(", ", item.Users) +
                   ". Move it to another button, or allow the button in the list of buttons used by other programs.";
        }

        // Beside other programs, for the Virtual Joystick page: what is not passed on, and what it should know.
        internal static Dictionary<string, object> StatusOf(IEnumerable<LeftOut> leftOut, IEnumerable<KeyValuePair<Target, string>> uses, string hidden)
        {
            List<LeftOut> all = new List<LeftOut>();
            foreach (LeftOut item in leftOut)
            {
                foreach (string user in item.Users)
                    Add(all, item.Device, item.Input, item.Program, user);
            }
            return new Dictionary<string, object>
            {
                { "LeftOut", all.Select(l => new Dictionary<string, object> { { "Device", l.Device }, { "Input", l.Input }, { "InputName", DeviceVocabulary.InputName(l.Input) }, { "Program", l.Program }, { "Users", l.Users } }).ToList() },
                { "Notes", uses.Select(u => DoubleUseText(u.Key, u.Value)).Concat(new[] { hidden }).Where(n => !string.IsNullOrEmpty(n)).Distinct().ToList() }
            };
        }

        // The directions of a hat (bit 0 up .. 7 up-left) that are not passed on.
        internal static int HatMask(EngineReservedInputs.Lookup sources, string device, int hat)
        {
            int mask = 0;
            for (int direction = 0; sources != null && direction < 8; direction++)
            {
                if (sources.LeftOutFor(device, Games.GameInputTokens.PovToken(hat, direction)).Length > 0)
                    mask |= 1 << direction;
            }
            return mask;
        }

        // ---- hiding ----

        // The programs whose exe name HidHide's program list must have to keep seeing hidden devices.
        private static readonly Dictionary<string, string> Exes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { EngineReservedImport.OpenKneeboard, "OpenKneeboardApp.exe" }, { EngineReservedImport.VoiceAttack, "VoiceAttack.exe" }
        };

        // Programs with buttons on devices JoyPro hides, while HidHide lets only listed programs see hidden devices.
        internal static string HiddenFrom(IEnumerable<string> hiddenDevices, IEnumerable<string> allowedApps)
        {
            List<string> devices = hiddenDevices.ToList(), apps = (allowedApps ?? Enumerable.Empty<string>()).ToList();
            List<string> programs = EngineReservedInputs.Load(null).Concat(EngineReservedImport.InUseNow())
                .Where(i => devices.Any(d => EngineAircraftGrips.SameDevice(d, i.Device))).Select(i => i.Program).Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(p => { string exe; return !Exes.TryGetValue(p, out exe) || !apps.Any(a => a.EndsWith("\\" + exe, StringComparison.OrdinalIgnoreCase)); })
                .Select(EngineReservedInputs.ForText).ToList();
            if (programs.Count == 0)
                return string.Empty;
            return "HidHide on this PC lets only the programs on its list see hidden devices. While the virtual joystick runs, " + string.Join(", ", programs) + (programs.Count == 1 ? " does" : " do") +
                   " not see your devices any more, so the buttons there stop working for " + (programs.Count == 1 ? "it" : "them") + ". Add " + (programs.Count == 1 ? "the program" : "these programs") + " to HidHide's list of allowed programs.";
        }
    }
}
