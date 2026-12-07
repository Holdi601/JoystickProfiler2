#if NET
#nullable disable
#endif
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace JoyPro.DeviceReference
{
    // Rules both device identifications share (the engine's roster, EngineDeviceKb.BuildRoster, and the Layout page's
    // DeviceIdentifier), learned from tester reports (2.7.7):
    // - VID first, the maker must match: a name never picks a model of another maker than the one the USB vendor id
    //   belongs to ("ORION RUDDER PEDALS" of WinWing was shown as Thrustmaster TFRP).
    // - a name made of generic words only ("Rudder Pedals", "Flight Stick") never matches by a part of the name.
    // - a grip is not told apart by its button numbers when other makers' grips fit the base on an adapter (MOZA AB9:
    //   it reports 128 buttons whatever grip is on it); the user picks it.
    // - a device whose HID name joins parts with "+" ("Orion Throttle Base II + F15EX HANDLE L + F15EX HANDLE R") is the
    //   set of those parts: the catalog's combined entry ("combines") when there is one.
    public static class DeviceMatchRules
    {
        private static readonly HashSet<string> GenericWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "rudder", "pedal", "pedals", "flight", "throttle", "throttles", "quadrant", "joystick", "joysticks", "stick", "grip", "base",
            "panel", "controller", "control", "controls", "usb", "hid", "game", "gaming", "device", "hotas", "yoke", "button", "buttons",
            "box", "simulator", "sim", "pro", "metal", "left", "right", "l", "r", "and", "the", "with", "for", "system", "unit", "set",
            "series", "edition", "module", "v1", "v2", "v3", "mk", "ii", "iii", "plus", "new", "virtual", "input", "pad", "combat",
            "ffb", "force", "feedback", "pc", "x", "t", "a", "b", "c"
        };

        // A vendor string of a catalog file that lists products of several makers.
        public static bool IsMixedVendor(string vendor)
        {
            return Regex.IsMatch(vendor ?? string.Empty, @"generic|others|misc|various", RegexOptions.IgnoreCase);
        }

        public static string Normalize(string value)
        {
            return new string((value ?? string.Empty).Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        }

        public static string VidOf(string vidPid)
        {
            string v = (vidPid ?? string.Empty).Trim().ToUpperInvariant();
            int colon = v.IndexOf(':');
            return colon == 4 ? v.Substring(0, 4) : string.Empty;
        }

        // True when the name is made of generic words only ("Rudder Pedals", "USB Joystick", "T.Flight Rudder Pedals").
        public static bool IsGenericName(string name)
        {
            string rest = string.Concat(Regex.Split(name ?? string.Empty, @"[^A-Za-z0-9]+").Where(w => w.Length > 0 && !GenericWords.Contains(w)));
            return rest.Length < 3;
        }

        // The HID name's parts joined with "+", normalized; one part when there is no "+".
        public static List<string> NameParts(string hidName)
        {
            return (hidName ?? string.Empty).Split('+').Select(Normalize).Where(p => p.Length > 0).ToList();
        }

        // VID -> maker: the USB vendor ids that only one maker's catalog file lists (a VID two makers share, such as the
        // generic 16D0 / 04D8 / 03EB of small makers, claims nothing).
        public static Dictionary<string, string> ClaimedVids<T>(IEnumerable<T> devices, Func<T, string> vendor, Func<T, IEnumerable<string>> vidPids)
        {
            Dictionary<string, HashSet<string>> makers = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (T device in devices)
            {
                string maker = vendor(device) ?? string.Empty;
                foreach (string vid in (vidPids(device) ?? Enumerable.Empty<string>()).Select(VidOf).Where(v => v.Length > 0))
                {
                    HashSet<string> set;
                    if (!makers.TryGetValue(vid, out set))
                        makers[vid] = set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    set.Add(IsMixedVendor(maker) ? "*" + maker : maker);
                }
            }
            return makers.Where(m => m.Value.Count == 1 && !m.Value.First().StartsWith("*", StringComparison.Ordinal))
                .ToDictionary(m => m.Key, m => m.Value.First(), StringComparer.OrdinalIgnoreCase);
        }

        // Whether a catalog model of this maker may be the device with this VID: an unknown VID, a VID no single maker
        // claims, or the maker's own VID. A model of a mixed file is judged by its own VID:PIDs only.
        public static bool MakerFits(string deviceVidPid, string modelVendor, IEnumerable<string> modelVidPids, Dictionary<string, string> claimed)
        {
            string vid = VidOf(deviceVidPid);
            if (vid.Length == 0)
                return true;
            List<string> own = (modelVidPids ?? Enumerable.Empty<string>()).Select(VidOf).Where(v => v.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (own.Contains(vid, StringComparer.OrdinalIgnoreCase))
                return true;
            string owner;
            if (claimed != null && claimed.TryGetValue(vid, out owner))
                return string.Equals(owner, modelVendor ?? string.Empty, StringComparison.OrdinalIgnoreCase);
            // The VID belongs to no known maker: a model whose own ids name another vendor id is another product.
            return own.Count == 0 || IsMixedVendor(modelVendor);
        }

        // A part of the device name may stand for a catalog name: only a distinctive catalog name inside the device's
        // name ("MFG Crosswind" in "MFG Crosswind V2/3"), never generic words, never the other way round for short names.
        public static bool PartialNameFits(string deviceName, string catalogName)
        {
            string name = Normalize(deviceName), n = Normalize(catalogName);
            if (n.Length < 6 || name.Length < 6 || IsGenericName(catalogName))
                return false;
            if (name.Contains(n))
                return true;
            return n.Contains(name) && name.Length >= 10 && !IsGenericName(deviceName);
        }
    }
}
