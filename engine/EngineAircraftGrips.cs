using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using JoyPro.Setup;

namespace JoyPro.Engine
{
    // A different grip per aircraft (docs/device-reference.md "A grip per aircraft"): a grip-taking base (RealSimulator
    // FSSB, MOZA AB9, VPforce Rhino, Virpil and Thrustmaster bases) reports the same USB id whatever grip is mounted, so
    // JoyPro cannot see which one it is. The base keeps one default grip (the answer to "Which grip is on it?",
    // --grip <device>=<grip>) and, kept in the profile (Pr0file.AircraftGrips), a grip per aircraft or game:
    //   "<device>@F-16C_50"     -> realsim-f16sgrh      the F-16C is flown with this grip
    //   "<device>@FA-18C_hornet" -> realsim-f18cgrh
    //   "<device>@*"            -> realsim-f16sgrh      "Always this grip": every aircraft, do not ask again
    // The CLI form is --grip "<device>@<aircraft>=<grip>" (and "<device>@*=<grip>"); an entry on the command line wins
    // over the profile's. The planners (setup plan, relations expand), the layout pictures (hud devices --plane, layout
    // render) and "Where is what?" read the grip of the aircraft they show. The binds in the games stay per aircraft as
    // they are: nothing here rewrites another aircraft's binds.
    // Asked per aircraft only for a base whose owner swaps grips ("I swap grips on this base between aircraft", unticked by
    // default, Pr0file.GripSwapBases): a grip of its own for an aircraft ticks it, unticking forgets the grips per aircraft
    // (every aircraft flies the base's grip, as with one grip).
    internal static class EngineAircraftGrips
    {
        public const string Always = "*";

        // "<device>@<aircraft>" -> device and aircraft; false for a plain device key (no '@', or a '@' inside the device's
        // instance GUID braces).
        public static bool TrySplit(string key, out string device, out string aircraft)
        {
            device = (key ?? string.Empty).Trim();
            aircraft = string.Empty;
            int at = device.LastIndexOf('@');
            if (at <= 0 || at == device.Length - 1 || device.IndexOf('}', at) >= 0)
                return false;
            aircraft = NormalizeAircraft(device.Substring(at + 1));
            device = device.Substring(0, at).Trim();
            return device.Length > 0 && aircraft.Length > 0;
        }

        public static string Key(string device, string aircraft)
        {
            return (device ?? string.Empty).Trim() + "@" + NormalizeAircraft(aircraft);
        }

        // "DCS:F-16C_50", "DCS|F-16C_50", "F-16C_50" -> "F-16C_50"; "IL2Game|IL2Game" -> "IL2Game"; "*" stays.
        public static string NormalizeAircraft(string aircraft)
        {
            string text = (aircraft ?? string.Empty).Trim();
            int split = text.IndexOfAny(new[] { ':', '|' });
            if (split > 0 && split < text.Length - 1)
                text = text.Substring(split + 1).Trim();
            return text;
        }

        // One --grip value into the base grips or the per-aircraft grips; an error text, or null.
        public static string AddOption(string value, IDictionary<string, string> grips, IDictionary<string, string> perAircraft)
        {
            string text = (value ?? string.Empty).Trim();
            int split = text.LastIndexOf('=');
            if (split <= 0 || split == text.Length - 1)
                return "--grip expects \"<device or VID:PID>=<grip id>\" or \"<device>@<aircraft>=<grip id>\".";
            string key = text.Substring(0, split).Trim();
            string grip = text.Substring(split + 1).Trim();
            string device, aircraft;
            if (perAircraft != null && TrySplit(key, out device, out aircraft))
                perAircraft[Key(device, aircraft)] = grip;
            else
                grips[key] = grip;
            return null;
        }

        // The profile's entries with the command line's on top (the command line wins).
        public static Dictionary<string, string> Merged(IDictionary<string, string> commandLine)
        {
            Dictionary<string, string> merged = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, string> entry in InternalDataManagement.AircraftGrips ?? new Dictionary<string, string>())
            {
                string device, aircraft;
                if (!string.IsNullOrWhiteSpace(entry.Value) && TrySplit(entry.Key, out device, out aircraft))
                    merged[Key(device, aircraft)] = entry.Value.Trim();
            }
            foreach (KeyValuePair<string, string> entry in commandLine ?? new Dictionary<string, string>())
            {
                string device, aircraft;
                if (!string.IsNullOrWhiteSpace(entry.Value) && TrySplit(entry.Key, out device, out aircraft))
                    merged[Key(device, aircraft)] = entry.Value.Trim();
            }
            return merged;
        }

        // The answer kept in the profile for "<device>@<aircraft>=<grip>": "" (no grip of its own, an older one is forgotten)
        // when the aircraft is flown with the base's grip, so a later grip for all aircraft reaches it too.
        public static string AnswerValue(IDictionary<string, string> baseGrips, string key, string grip)
        {
            string device, aircraft;
            if (!TrySplit(key, out device, out aircraft) || aircraft == Always)
                return grip;
            string common = (baseGrips ?? new Dictionary<string, string>()).Where(g => SameDevice(g.Key, device)).Select(g => g.Value).LastOrDefault();
            return string.Equals(common, grip, StringComparison.OrdinalIgnoreCase) ? string.Empty : grip;
        }

        // Some aircraft has a grip of its own (not only "Always this grip"): the planners plan per grip.
        public static bool HasPerAircraft(IDictionary<string, string> commandLine)
        {
            foreach (string key in Merged(commandLine).Keys)
            {
                string device, aircraft;
                if (TrySplit(key, out device, out aircraft) && aircraft != Always)
                    return true;
            }
            return false;
        }

        // The device of a key and a device name are one device: the same name with its GUID, or the same name without it
        // (Windows gives a device a new GUID now and then).
        public static bool SameDevice(string key, string device)
        {
            string a = (key ?? string.Empty).Trim(), b = (device ?? string.Empty).Trim();
            if (a.Length == 0 || b.Length == 0)
                return false;
            if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
                return true;
            bool aGuid = a.EndsWith("}", StringComparison.Ordinal), bGuid = b.EndsWith("}", StringComparison.Ordinal);
            // (one GUID is one device, also under another name; two GUIDs that differ are two devices; a name without
            // GUID stands for every device of that name)
            if (aGuid && bGuid)
                return string.Equals(a.Substring(a.LastIndexOf('{')), b.Substring(b.LastIndexOf('{')), StringComparison.OrdinalIgnoreCase);
            return string.Equals(JoyPro.DeviceReference.DeviceProbe.RemoveGuid(a), JoyPro.DeviceReference.DeviceProbe.RemoveGuid(b), StringComparison.OrdinalIgnoreCase);
        }

        // The aircraft of a key is this game's aircraft (seats fold: "F-14B_RIO" flies with the grip of "F-14B").
        public static bool IsAircraft(string aircraft, string game, string key)
        {
            if (string.IsNullOrWhiteSpace(aircraft) || aircraft == Always)
                return false;
            string plane = key ?? string.Empty;
            if (string.Equals(aircraft, plane, StringComparison.OrdinalIgnoreCase))
                return true;
            string folded = AircraftGrouping.PlaneOf(game ?? "DCS", plane);
            if (string.Equals(aircraft, folded, StringComparison.OrdinalIgnoreCase))
                return true;
            // (games with one configuration: the game id is the aircraft)
            return !string.IsNullOrEmpty(game) && string.Equals(aircraft, game, StringComparison.OrdinalIgnoreCase) && string.Equals(plane, game, StringComparison.OrdinalIgnoreCase);
        }

        // The grips the roster uses for one aircraft: the base grips (the answer for the device), "Always this grip" where
        // the base has no answer, then the aircraft's own grip.
        public static Dictionary<string, string> For(IDictionary<string, string> baseGrips, IDictionary<string, string> commandLine, string game, string key)
        {
            Dictionary<string, string> result = new Dictionary<string, string>(baseGrips ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> merged = Merged(commandLine);
            foreach (KeyValuePair<string, string> entry in merged)
            {
                string device, aircraft;
                if (TrySplit(entry.Key, out device, out aircraft) && aircraft == Always && !result.Keys.Any(k => SameDevice(k, device)))
                    result[device] = entry.Value;
            }
            if (!string.IsNullOrEmpty(key))
            {
                foreach (KeyValuePair<string, string> entry in merged)
                {
                    string device, aircraft;
                    if (!TrySplit(entry.Key, out device, out aircraft) || !IsAircraft(aircraft, game, key))
                        continue;
                    // (the roster takes the last key that matches a device: only the aircraft's own answer stays)
                    foreach (string other in result.Keys.Where(k => SameDevice(k, device)).ToList())
                        result.Remove(other);
                    result[device] = entry.Value;
                }
                foreach (KeyValuePair<string, string> assumed in AssumedOver(result, baseGrips, merged))
                    result[assumed.Key] = assumed.Value;
            }
            return result;
        }

        // An aircraft without an answer on a base that has no grip of its own and a grip only per aircraft (the state after
        // "For the F-16C only"): the base is not flown bare, the aircraft is taken to fly the grip known on it (SharedGrip:
        // the one grip known there, else the one most aircraft fly). The planners say so (AssumedNote). device -> grip.
        public static Dictionary<string, string> Assumed(IDictionary<string, string> baseGrips, IDictionary<string, string> commandLine, string game, string key)
        {
            Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(key))
                return result;
            Dictionary<string, string> answered = For(baseGrips, commandLine, null, null);
            Dictionary<string, string> merged = Merged(commandLine);
            foreach (KeyValuePair<string, string> entry in merged)
            {
                string device, aircraft;
                if (TrySplit(entry.Key, out device, out aircraft) && IsAircraft(aircraft, game, key))
                    answered[device] = entry.Value;
            }
            return AssumedOver(answered, baseGrips, merged);
        }

        private static Dictionary<string, string> AssumedOver(Dictionary<string, string> answered, IDictionary<string, string> baseGrips, Dictionary<string, string> merged)
        {
            Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, string> entry in merged)
            {
                string device, aircraft;
                if (!TrySplit(entry.Key, out device, out aircraft) || aircraft == Always || entry.Value.Length == 0 ||
                    answered.Keys.Any(k => SameDevice(k, device)) || result.Keys.Any(k => SameDevice(k, device)))
                    continue;
                string grip = SharedGrip(baseGrips, merged, device);
                if (grip != null)
                    result[device] = grip;
            }
            return result;
        }

        // The lines the planners add for an aircraft that flies an assumed grip (Assumed), one per base.
        public static List<string> AssumedNotes(IDictionary<string, string> baseGrips, IDictionary<string, string> commandLine, string game, string key, string displayName)
        {
            Dictionary<string, string> assumed = Assumed(baseGrips, commandLine, game, key);
            List<string> parts = new List<string>();
            if (assumed.Count == 0)
                return parts;
            Dictionary<string, string> merged = Merged(commandLine);
            List<KbDevice> kb = EngineDeviceKb.Load(new List<string>());
            foreach (KeyValuePair<string, string> grip in assumed.OrderBy(a => a.Key, StringComparer.OrdinalIgnoreCase))
            {
                List<string> flownBy = merged.Where(m =>
                {
                    string d, a;
                    return TrySplit(m.Key, out d, out a) && a != Always && SameDevice(d, grip.Key) && string.Equals(m.Value, grip.Value, StringComparison.OrdinalIgnoreCase);
                }).Select(m => { string d, a; TrySplit(m.Key, out d, out a); return AircraftGrouping.DisplayName(game ?? "DCS", a); })
                  .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(a => a, StringComparer.OrdinalIgnoreCase).ToList();
                int grips = merged.Where(m => { string d, a; return TrySplit(m.Key, out d, out a) && a != Always && SameDevice(d, grip.Key) && m.Value.Length > 0; })
                    .Select(m => m.Value).Distinct(StringComparer.OrdinalIgnoreCase).Count();
                string name = kb.Where(k => string.Equals(k.Id, grip.Value, StringComparison.OrdinalIgnoreCase)).Select(k => k.Name).FirstOrDefault() ?? grip.Value;
                parts.Add(string.Format(CultureInfo.InvariantCulture,
                    grips == 1 ? "{0}: no grip was picked for it on the {1}; planned with the {2}, the grip known on it ({3}). Pick its grip if it is flown with another one."
                               : "{0}: no grip was picked for it on the {1}; planned with the {2}, the grip most aircraft fly on it ({3}). Pick its grip if it is flown with another one.",
                    displayName, JoyPro.DeviceReference.DeviceProbe.RemoveGuid(grip.Key), name, string.Join(", ", flownBy)));
            }
            return parts;
        }

        // The grip of a device for what serves every aircraft (a DCS input layer: Default, ground units ...; Auto Assign's
        // one layout): the base's answer, else "Always this grip", else the grip most aircraft with a grip of their own fly
        // on it (the same count: the first by name; leaveOut: aircraft not counted, e.g. the one Expand adds). null = none.
        // One grip for every aircraft that has one is so the same model as that grip on the base.
        public static string SharedGrip(IDictionary<string, string> baseGrips, IDictionary<string, string> commandLine, string device, ICollection<string> leaveOut = null)
        {
            string common = For(baseGrips, commandLine, null, null).Where(g => SameDevice(g.Key, device)).Select(g => g.Value).LastOrDefault();
            if (common != null)
                return common;
            List<KeyValuePair<string, string>> own = new List<KeyValuePair<string, string>>();
            foreach (KeyValuePair<string, string> entry in Merged(commandLine))
            {
                string key, aircraft;
                if (TrySplit(entry.Key, out key, out aircraft) && aircraft != Always && SameDevice(key, device) && entry.Value.Length > 0 &&
                    (leaveOut == null || !leaveOut.Contains(aircraft, StringComparer.OrdinalIgnoreCase)))
                    own.Add(new KeyValuePair<string, string>(aircraft, entry.Value));
            }
            return own.GroupBy(o => o.Value, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.Key).FirstOrDefault();
        }

        // What differs for this aircraft from the grips every aircraft uses ("" = none): aircraft of one signature are
        // planned together.
        public static string Signature(IDictionary<string, string> baseGrips, IDictionary<string, string> commandLine, string game, string key)
        {
            Dictionary<string, string> common = For(baseGrips, commandLine, null, null);
            Dictionary<string, string> own = For(baseGrips, commandLine, game, key);
            List<string> parts = new List<string>();
            foreach (KeyValuePair<string, string> entry in own.OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase))
            {
                string before = common.Where(c => SameDevice(c.Key, entry.Key)).Select(c => c.Value).LastOrDefault();
                if (!string.Equals(before, entry.Value, StringComparison.OrdinalIgnoreCase))
                    parts.Add(entry.Key + "=" + entry.Value);
            }
            return string.Join(";", parts);
        }

        // The grips of one aircraft that differ from the common ones: device -> grip id.
        public static Dictionary<string, string> OwnGrips(IDictionary<string, string> baseGrips, IDictionary<string, string> commandLine, string game, string key)
        {
            Dictionary<string, string> found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string signature = Signature(baseGrips, commandLine, game, key);
            foreach (string part in signature.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int split = part.LastIndexOf('=');
                if (split > 0)
                    found[part.Substring(0, split)] = part.Substring(split + 1);
            }
            return found;
        }

        // ------------------------------------------------------------------ the role of a control

        // The control of an input on a device's grip (catalog vocabulary: stick.trigger.stage1, stick.hat.tms.up ...).
        public static string ControlOf(IEnumerable<SetupInput> inputs, string device, string input)
        {
            SetupInput found = (inputs ?? Enumerable.Empty<SetupInput>()).FirstOrDefault(i => i.Device == device && string.Equals(i.Input, input, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(i.Control));
            return found == null ? string.Empty : found.Control;
        }

        // Roles that are the same control on grips that call it differently (a one-stage trigger and the first stage of a
        // two-stage one, the paddle and the pinky lever).
        private static readonly string[][] SameRole =
        {
            new[] { "stick.trigger.stage1", "stick.trigger", "stick.trigger.1" },
            new[] { "stick.trigger.stage2", "stick.trigger.2" },
            new[] { "stick.pinky.lever", "stick.paddle", "stick.lever" },
            new[] { "stick.weapon_release", "stick.pickle", "stick.button.pickle" }
        };

        // The input of the target grip that has the control (role) the source input has: the same control first, then the
        // same role under another name. Empty when the target grip lacks it (the reason says what is missing).
        public static string InputForRole(IEnumerable<SetupInput> targetInputs, string device, string control, out string reason)
        {
            reason = string.Empty;
            List<SetupInput> own = (targetInputs ?? Enumerable.Empty<SetupInput>()).Where(i => i.Device == device && !string.IsNullOrEmpty(i.Control)).ToList();
            if (string.IsNullOrEmpty(control))
            {
                reason = "the control of its input is not known on the grip it is bound on";
                return string.Empty;
            }
            SetupInput same = own.FirstOrDefault(i => string.Equals(i.Control, control, StringComparison.OrdinalIgnoreCase));
            if (same != null)
                return same.Input;
            foreach (string[] names in SameRole.Where(r => r.Contains(control, StringComparer.OrdinalIgnoreCase)))
            {
                SetupInput alias = own.FirstOrDefault(i => names.Contains(i.Control, StringComparer.OrdinalIgnoreCase));
                if (alias != null)
                    return alias.Input;
            }
            reason = "the grip has no " + JoyPro.DeviceReference.DeviceVocabulary.Describe(control, string.Empty);
            return string.Empty;
        }

        // ------------------------------------------------------------------ the profile

        // Sets (grip != null) or forgets (grip == null) the grip of a device for an aircraft ("*" = every aircraft).
        public static bool Set(string device, string aircraft, string grip)
        {
            if (InternalDataManagement.AircraftGrips == null)
                InternalDataManagement.AircraftGrips = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string key = Key(device, aircraft);
            string plane = NormalizeAircraft(aircraft);
            // (the entry of this aircraft kept under another name of the device: one device, one answer)
            List<string> same = InternalDataManagement.AircraftGrips.Keys.Where(k =>
            {
                string d, a;
                return TrySplit(k, out d, out a) && string.Equals(a, plane, StringComparison.OrdinalIgnoreCase) && SameDevice(d, device) &&
                       (d.EndsWith("}", StringComparison.Ordinal) == (device ?? string.Empty).Trim().EndsWith("}", StringComparison.Ordinal) || string.IsNullOrWhiteSpace(grip));
            }).ToList();
            if (string.IsNullOrWhiteSpace(grip))
            {
                foreach (string k in same)
                    InternalDataManagement.AircraftGrips.Remove(k);
                return same.Count > 0;
            }
            string old;
            if (same.Count == 1 && InternalDataManagement.AircraftGrips.TryGetValue(same[0], out old) && string.Equals(old, grip.Trim(), StringComparison.OrdinalIgnoreCase))
                return false;
            foreach (string k in same)
                InternalDataManagement.AircraftGrips.Remove(k);
            InternalDataManagement.AircraftGrips[key] = grip.Trim();
            // (a grip of its own for an aircraft: the base swaps grips)
            if (plane != Always)
                SetSwap(device, true);
            return true;
        }

        // ------------------------------------------------------------------ "I swap grips on this base between aircraft"

        // The base is asked for a grip per aircraft (its owner ticked it, or some aircraft has a grip of its own on it).
        public static bool SwapsGrips(string device)
        {
            return (InternalDataManagement.GripSwapBases ?? new List<string>()).Any(b => SameDevice(b, device));
        }

        public static List<string> SwapBases()
        {
            return (InternalDataManagement.GripSwapBases ?? new List<string>()).OrderBy(b => b, StringComparer.OrdinalIgnoreCase).ToList();
        }

        // Ticks or unticks the switch of a base; unticked, the grips per aircraft of the base are forgotten (every aircraft
        // flies the base's grip; "Always this grip" stays, it is the grip for every aircraft). True when something changed.
        public static bool SetSwap(string device, bool on)
        {
            string name = (device ?? string.Empty).Trim();
            if (name.Length == 0)
                return false;
            if (InternalDataManagement.GripSwapBases == null)
                InternalDataManagement.GripSwapBases = new List<string>();
            List<string> same = InternalDataManagement.GripSwapBases.Where(b => SameDevice(b, name)).ToList();
            if (on)
            {
                if (same.Count > 0)
                    return false;
                InternalDataManagement.GripSwapBases.Add(name);
                return true;
            }
            bool changed = same.Count > 0;
            foreach (string b in same)
                InternalDataManagement.GripSwapBases.Remove(b);
            foreach (string key in (InternalDataManagement.AircraftGrips ?? new Dictionary<string, string>()).Keys.Where(k =>
            {
                string d, a;
                return TrySplit(k, out d, out a) && a != Always && SameDevice(d, name);
            }).ToList())
            {
                InternalDataManagement.AircraftGrips.Remove(key);
                changed = true;
            }
            return changed;
        }

        // A profile from before the switch (or a grip per aircraft set elsewhere): every base with a grip of its own for an
        // aircraft swaps grips.
        public static void SwapForAnswers()
        {
            foreach (string key in (InternalDataManagement.AircraftGrips ?? new Dictionary<string, string>()).Keys.ToList())
            {
                string device, aircraft;
                if (TrySplit(key, out device, out aircraft) && aircraft != Always)
                    SetSwap(device, true);
            }
        }

        // Forgets every grip of a device (it left the profile); the count of entries removed.
        public static int Forget(string device)
        {
            if (InternalDataManagement.AircraftGrips == null)
                return 0;
            List<string> keys = InternalDataManagement.AircraftGrips.Keys.Where(k =>
            {
                string d, a;
                return TrySplit(k, out d, out a) && SameDevice(d, device);
            }).ToList();
            foreach (string key in keys)
                InternalDataManagement.AircraftGrips.Remove(key);
            if (InternalDataManagement.GripSwapBases != null)
                InternalDataManagement.GripSwapBases.RemoveAll(b => SameDevice(b, device));
            return keys.Count;
        }

        // A device was moved to another (devices replace / exchange): its grips go with it.
        public static void Rename(string oldDevice, string newDevice)
        {
            if (string.IsNullOrWhiteSpace(newDevice))
                return;
            if (InternalDataManagement.GripSwapBases != null && InternalDataManagement.GripSwapBases.RemoveAll(b => string.Equals(b, oldDevice, StringComparison.OrdinalIgnoreCase)) > 0)
                SetSwap(newDevice, true);
            if (InternalDataManagement.AircraftGrips == null)
                return;
            foreach (KeyValuePair<string, string> entry in InternalDataManagement.AircraftGrips.ToList())
            {
                string device, aircraft;
                if (!TrySplit(entry.Key, out device, out aircraft) || !string.Equals(device, oldDevice, StringComparison.OrdinalIgnoreCase))
                    continue;
                InternalDataManagement.AircraftGrips.Remove(entry.Key);
                InternalDataManagement.AircraftGrips[Key(newDevice, aircraft)] = entry.Value;
            }
        }

        public sealed class Entry
        {
            public string Device = string.Empty;
            public string Aircraft = string.Empty;      // the aircraft / game id, "*" = every aircraft
            public string Grip = string.Empty;          // catalog id
            public string GripName = string.Empty;      // catalog name (empty when the catalog does not know it)
        }

        public static List<Entry> List(List<string> warnings)
        {
            List<KbDevice> kb = EngineDeviceKb.Load(warnings);
            List<Entry> entries = new List<Entry>();
            foreach (KeyValuePair<string, string> pair in (InternalDataManagement.AircraftGrips ?? new Dictionary<string, string>()).OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
            {
                string device, aircraft;
                if (!TrySplit(pair.Key, out device, out aircraft))
                    continue;
                KbDevice model = kb.FirstOrDefault(k => string.Equals(k.Id, pair.Value, StringComparison.OrdinalIgnoreCase));
                entries.Add(new Entry { Device = device, Aircraft = aircraft, Grip = pair.Value, GripName = model != null ? model.Name : string.Empty });
            }
            return entries;
        }

        public static string ToText(List<Entry> entries)
        {
            StringBuilder sb = new StringBuilder();
            foreach (string swaps in SwapBases())
                sb.AppendLine("Grips swapped between aircraft: " + swaps);
            if (entries.Count == 0)
            {
                sb.AppendLine("No grip per aircraft: every aircraft uses the grip picked for the base.");
                return sb.ToString();
            }
            sb.AppendLine("Grip per aircraft: " + entries.Count.ToString(CultureInfo.InvariantCulture));
            foreach (IGrouping<string, Entry> device in entries.GroupBy(e => e.Device, StringComparer.OrdinalIgnoreCase))
            {
                sb.AppendLine(device.Key);
                foreach (Entry entry in device.OrderBy(e => e.Aircraft == Always ? 0 : 1).ThenBy(e => e.Aircraft, StringComparer.OrdinalIgnoreCase))
                    sb.AppendLine("  " + (entry.Aircraft == Always ? "every aircraft (always)" : entry.Aircraft) + ": " + (entry.GripName.Length > 0 ? entry.GripName + " (" + entry.Grip + ")" : entry.Grip));
            }
            return sb.ToString();
        }
    }
}
