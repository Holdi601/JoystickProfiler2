#if NET
#nullable disable
#endif
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace JoyPro.Setup
{
    // Device roles of the Setup wizard. One device per hand and aircraft class: the right hand holds the main stick
    // (or the helicopter stick), the left hand the throttle for aircraft, the collective for helicopters and the left
    // stick for spaceships; the feet the pedals; panels take system switches. See docs/setup-wizard.md#roles.
    public static class SetupRoles
    {
        public const string MainStick = "main-stick";
        public const string HeliStick = "heli-stick";
        public const string LeftStick = "left-stick";
        public const string Throttle = "throttle";
        public const string Collective = "collective";
        // (2.7.7) a second throttle next to the main one (a jet throttle and an airliner quadrant): its levers and switches
        // take extra functions where they fit, like a panel; the main throttle keeps the throttle and the collective.
        public const string SecondThrottle = "throttle-2";
        public const string Pedals = "pedals";
        public const string Panel = "panel";
        // (owner list 2026-11-28: keypads and displays are laid out too) a UFC / ICP / CDU keypad panel, an MFD bezel panel
        // (Cougar MFDs), the keyboard's number block for the cockpit keypads, the whole keyboard for cockpit keyboards
        public const string KeypadPanel = "keypad-panel";
        public const string MfdPanel = "mfd-panel";
        public const string Numpad = "numpad";
        public const string CockpitKeyboard = "cockpit-keyboard";
        public const string KeyboardJoystick = "keyboard-joystick";
        public const string Virtual = "virtual";
        public const string Unused = "unused";

        public static readonly string[] All = { MainStick, HeliStick, LeftStick, Throttle, SecondThrottle, Collective, Pedals, Panel, KeypadPanel, MfdPanel, Numpad, CockpitKeyboard, KeyboardJoystick, Virtual, Unused };

        public static string Title(string role)
        {
            switch (role)
            {
                case MainStick: return "Main stick (right hand)";
                case HeliStick: return "Stick for helicopters";
                case LeftStick: return "Left stick (space sims)";
                // (2.7.7) no hand in the name: the planner does not place by the side the throttle stands on.
                case Throttle: return "Throttle";
                case SecondThrottle: return "Second throttle / quadrant";
                case Collective: return "Collective (helicopters)";
                case Pedals: return "Pedals";
                case Panel: return "Panel / button box";
                case KeypadPanel: return "UFC / keypad panel";
                case MfdPanel: return "MFD bezel panel";
                case Numpad: return "Numpad (for cockpit keypads)";
                case CockpitKeyboard: return "Keyboard for cockpit keyboards";
                case KeyboardJoystick: return "Keyboard joystick (extra)";
                case Virtual: return "Virtual device (kept as is)";
                default: return "Not used";
            }
        }

        // Roles whose inputs the plan binds.
        public static bool Binds(string role)
        {
            return role == MainStick || role == HeliStick || role == LeftStick || role == Throttle || role == SecondThrottle || role == Collective || role == Pedals || role == Panel ||
                   role == KeypadPanel || role == MfdPanel || role == Numpad || role == CockpitKeyboard;
        }

        // A panel role (system switches, keypads, display keys): no hand holds it in flight.
        public static bool IsPanel(string role)
        {
            return role == Panel || role == SecondThrottle || role == KeypadPanel || role == MfdPanel || role == Numpad || role == CockpitKeyboard;
        }

        // A role whose inputs take only keypad / display functions (the keypad functions on a keypad panel or the keyboard,
        // the display keys on an MFD bezel panel).
        public static bool KeysOnly(string role)
        {
            return role == KeypadPanel || role == MfdPanel || role == Numpad || role == CockpitKeyboard;
        }

        // The proposal: catalog kind and hand first, then the device the profile already uses most, a known layout and
        // more inputs. Every role but panel is taken once; a second right-hand stick is an alternative (unused) the user
        // can turn into the helicopter stick.
        public static void Propose(List<SetupDevice> devices)
        {
            foreach (SetupDevice device in devices)
            {
                device.ProposedRole = string.Empty;
                device.Reason = string.Empty;
            }

            // A gamepad is held with both hands: it flies only when no joystick, HOTAS or yoke is there.
            bool hasStick = devices.Any(d => IsStickKind(d.Kind));
            foreach (SetupDevice device in devices)
            {
                string name = (device.Model + " " + device.Device).ToLowerInvariant();
                string kind = (device.Kind ?? string.Empty).ToLowerInvariant();
                if (kind == "gamepad" && !hasStick)
                    continue;
                if (kind == "keyboard-keys")
                    Set(device, device.Role.Length > 0 ? device.Role : Numpad, "the keyboard: the cockpit keypads' keys in the game's keyboard column (only when you choose it)");
                else if (kind == "virtual" || Regex.IsMatch(name, @"\bvjoy\b|vigem|virtual (joystick|device|controller)") || device.VidPid.Equals("1234:BEAD", StringComparison.OrdinalIgnoreCase))
                    Set(device, Virtual, "virtual device: binds on it are kept, the plan does not use it");
                // (tester 2026-12-06) the name word "keyboard" never outweighs a flight kind or a stick's inputs (FSSB "RS Keyboard")
                else if (kind == "keyboard" || (!IsStickKind(kind) && kind != "throttle" && kind != "pedals" && kind != "collective" && KeyboardByName(name, device.Axes, device.Hats)))
                    Set(device, KeyboardJoystick, "keyboard with joystick mode: an extra, kept for your keyboard binds");
                else if (kind == "wheel" || kind == "gamepad" || kind == "other")
                    Set(device, Unused, kind == "wheel" ? "racing wheel" : kind == "gamepad" ? "gamepad: a joystick is connected, which flies better" : "not a flight device");
            }

            List<SetupDevice> open = devices.Where(d => d.ProposedRole.Length == 0).ToList();
            Func<IEnumerable<SetupDevice>, List<SetupDevice>> ranked = list => list
                .OrderByDescending(d => d.Connected)
                .ThenByDescending(d => d.ProfileUses)
                .ThenByDescending(d => !d.Generic && !d.NeedsGrip)
                // (2.7.7) the inputs JoyPro knows of it (a base with its picked grip counts the grip's), then what it reports
                .ThenByDescending(d => d.KnownInputs)
                .ThenByDescending(d => d.Buttons + d.Hats * 4 + d.Axes)
                .ThenBy(d => d.Device, StringComparer.Ordinal).ToList();

            List<SetupDevice> pedals = ranked(open.Where(d => d.Kind == "pedals"));
            TakeFirst(pedals, Pedals, "rudder pedals: yaw / rudder and toe brakes");
            List<SetupDevice> collectives = ranked(open.Where(d => d.Kind == "collective"));
            TakeFirst(collectives, Collective, "collective: the helicopters' collective and throttle");
            // A jet throttle before an airliner quadrant; a second one is the second throttle (not unused).
            List<SetupDevice> throttles = ranked(open.Where(d => d.Kind == "throttle" || d.Kind == "quadrant"))
                .OrderByDescending(d => d.Connected).ThenByDescending(d => d.Kind == "throttle").ToList();
            TakeFirst(throttles, Throttle, "throttle: the aircraft's throttle (and the helicopters' collective when there is no collective)");
            if (throttles.Count > 1 && throttles[0].ProposedRole == Throttle && throttles[1].ProposedRole.Length == 0 && throttles[1].Connected)
                Set(throttles[1], SecondThrottle, "second throttle / quadrant: its levers and switches take extra functions where they fit (flaps, speed brake, engines); the main throttle keeps the throttle");

            List<SetupDevice> sticks = open.Where(d => IsStickKind(d.Kind)).ToList();
            List<SetupDevice> pads = ranked(open.Where(d => d.Kind == "gamepad"));
            if (sticks.Count == 0 && pads.Count > 0)
                Set(pads[0], MainStick, "gamepad: both hands (no joystick connected): left stick pitch and roll, triggers rudder, right stick throttle");
            List<SetupDevice> left = ranked(sticks.Where(IsLeftHand));
            List<SetupDevice> right = ranked(sticks.Where(d => !IsLeftHand(d)));
            if (right.Count == 0 && left.Count > 0)
            {
                // Only left-hand sticks: the first one is the main stick (left-handed pilot).
                right.Add(left[0]);
                left.RemoveAt(0);
            }
            TakeFirst(right, MainStick, "main stick: the right hand in every aircraft");
            // A second stick that fits either hand and no throttle (two T.16000M for space sims): the left stick.
            if (left.Count == 0 && throttles.Count == 0)
            {
                SetupDevice twin = right.FirstOrDefault(d => d.ProposedRole.Length == 0 && d.Hand == "either" && d.Kind == "stick");
                if (twin != null)
                    left.Add(twin);
            }
            TakeFirst(left, LeftStick, "left-hand stick: translation in space sims" + (throttles.Count > 0 ? string.Empty : "; also the throttle side (no throttle)"));

            foreach (SetupDevice device in devices.Where(d => d.ProposedRole.Length == 0))
            {
                string kind = device.Kind ?? string.Empty;
                if (kind == "mfd")
                    Set(device, MfdPanel, "MFD bezel panel: the display keys (OSB) and rockers of the aircraft's displays");
                else if (kind == "panel" && KeypadLike(device))
                    Set(device, KeypadPanel, "UFC / keypad panel: the cockpit keypad's keys, digits on digits");
                else if (kind == "panel" || kind == "buttonbox" || kind == "controller")
                    Set(device, Panel, "panel / button box: system switches where their type and label fit");
                else if (kind == "stick" || kind == "hotas" || kind == "yoke" || kind == "base")
                    Set(device, Unused, "a second " + (IsLeftHand(device) ? "left" : "right") + "-hand stick: an alternative (one device per hand)" +
                                        (device.ForceFeedback ? "; choose \"Stick for helicopters\" to fly helicopters with it" : string.Empty));
                else if (kind == "gamepad")
                    Set(device, Unused, "a second gamepad: an alternative (one device for both hands)");
                else if (kind == "throttle" || kind == "quadrant" || kind == "collective" || kind == "pedals")
                    Set(device, Unused, kind == "pedals" ? "a second set of rudder pedals: an alternative (one set for the feet)"
                        : "a second " + kind + ": an alternative (one device per hand)");
                else
                    Set(device, Panel, "unknown device: used like a button box");
            }

            foreach (SetupDevice device in devices)
            {
                if (device.Role.Length == 0 || !All.Contains(device.Role))
                    device.Role = device.ProposedRole;
            }
        }

        // A keyboard by its name: "wooting" always, the word "keyboard" only without a stick's inputs (two axes and a hat);
        // same rule as EngineDeviceKb.KeyboardByName (the FSSB-R3L reports "RS Keyboard").
        public static bool KeyboardByName(string name, int axes, int hats)
        {
            string lower = (name ?? string.Empty).ToLowerInvariant();
            return Regex.IsMatch(lower, @"wooting") || (Regex.IsMatch(lower, @"keyboard") && !(axes >= 2 && hats > 0));
        }

        public static bool IsStickKind(string kind)
        {
            return kind == "stick" || kind == "hotas" || kind == "yoke" || kind == "base";
        }

        public static bool IsLeftHand(SetupDevice device)
        {
            if (device.Hand == "left")
                return true;
            if (device.Hand == "right")
                return false;
            string name = (device.Model + " " + device.Device).Trim().ToLowerInvariant();
            return Regex.IsMatch(name, @"^(l-|l\s)|\bleft\b|\blh\b|\[l\]");
        }

        private static void TakeFirst(List<SetupDevice> list, string role, string reason)
        {
            if (list.Count > 0 && list[0].ProposedRole.Length == 0)
                Set(list[0], role, reason);
        }

        // A panel that is a cockpit keypad (WinWing UFC / ICP, MCDU, a keypad box): its keys are digits, or its name says so.
        private static bool KeypadLike(SetupDevice device)
        {
            return device.Keypad || Regex.IsMatch(device.Model + " " + device.ModelId, @"\b(ufc|icp|cdu|mcdu|fmc|keypad|ufcp|pvi)\b", RegexOptions.IgnoreCase);
        }

        // Whether these inputs are a keypad's: ten digits (labels 0-9, keypad positions panel.key.0-9).
        public static bool KeypadInputs(IEnumerable<SetupInput> inputs)
        {
            HashSet<string> digits = new HashSet<string>(StringComparer.Ordinal);
            foreach (SetupInput input in inputs.Where(i => !i.IsAxis))
            {
                Match label = Regex.Match(input.Label ?? string.Empty, @"^\s*(\d)(\s|/|$)");
                Match key = Regex.Match(input.Control ?? string.Empty, @"^panel\.key\.(\d)$");
                if (label.Success)
                    digits.Add(label.Groups[1].Value);
                else if (key.Success)
                    digits.Add(key.Groups[1].Value);
            }
            return digits.Count >= 10;
        }

        private static void Set(SetupDevice device, string role, string reason)
        {
            device.ProposedRole = role;
            device.Reason = reason;
        }

        // ---- Hands per aircraft class ----

        public static SetupDevice RoleDevice(IEnumerable<SetupDevice> devices, string role)
        {
            return devices.FirstOrDefault(d => d.Role == role);
        }

        // The device in the right hand for a class.
        public static SetupDevice RightHand(List<SetupDevice> devices, string cls)
        {
            if (cls == SetupClasses.Rotary)
            {
                SetupDevice heli = RoleDevice(devices, HeliStick);
                if (heli != null)
                    return heli;
            }
            return RoleDevice(devices, MainStick) ?? (cls == SetupClasses.Rotary ? null : RoleDevice(devices, HeliStick));
        }

        // The device in the left hand for a class: helicopters take the collective, spaceships the left stick, aircraft the
        // throttle; each falls back to the others.
        public static SetupDevice LeftHand(List<SetupDevice> devices, string cls)
        {
            string[] order;
            if (cls == SetupClasses.Rotary)
                order = new[] { Collective, Throttle, LeftStick };
            else if (cls == SetupClasses.Space)
                order = new[] { LeftStick, Throttle, Collective };
            else
                order = new[] { Throttle, LeftStick, Collective };
            foreach (string role in order)
            {
                SetupDevice device = RoleDevice(devices, role);
                if (device != null)
                    return device;
            }
            return null;
        }

        // Devices the hands, feet and panels reach for an aircraft class.
        public static HashSet<string> Reachable(List<SetupDevice> devices, string cls)
        {
            HashSet<string> set = new HashSet<string>(StringComparer.Ordinal);
            SetupDevice right = RightHand(devices, cls);
            SetupDevice left = LeftHand(devices, cls);
            if (right != null)
                set.Add(right.Device);
            if (left != null)
                set.Add(left.Device);
            foreach (SetupDevice device in devices.Where(d => d.Role == Pedals || IsPanel(d.Role)))
                set.Add(device.Device);
            return set;
        }

        // The rules the plan follows for this setup, in words (the wizard shows them under the device list).
        public static List<string> Rules(List<SetupDevice> devices)
        {
            List<string> rules = new List<string>();
            SetupDevice main = RoleDevice(devices, MainStick);
            SetupDevice heli = RoleDevice(devices, HeliStick);
            SetupDevice throttle = RoleDevice(devices, Throttle);
            SetupDevice secondThrottle = RoleDevice(devices, SecondThrottle);
            SetupDevice collective = RoleDevice(devices, Collective);
            SetupDevice leftStick = RoleDevice(devices, LeftStick);
            SetupDevice pedals = RoleDevice(devices, Pedals);
            List<SetupDevice> panels = devices.Where(d => d.Role == Panel).ToList();

            rules.Add(main != null ? "Right hand: " + Short(main) + " in every aircraft" + (heli != null ? " except helicopters (" + Short(heli) + ")" : string.Empty) + "."
                : "Right hand: no main stick chosen.");
            SetupDevice fixedLeft = LeftHand(devices, SetupClasses.Fixed);
            rules.Add(fixedLeft != null ? "Left hand in aircraft: " + Short(fixedLeft) + " (throttle, airbrake, sensors)." : "Left hand: no throttle: throttle functions go on the main stick and panels.");
            if (collective != null)
                rules.Add("Helicopters: the collective is " + Short(collective) + "; the throttle " + (throttle != null ? Short(throttle) + " stays with the aircraft" : "is not used") + ".");
            else if (throttle != null)
                rules.Add("Helicopters: no collective: the collective goes on the throttle axis of " + Short(throttle) + ".");
            if (leftStick != null)
                rules.Add("Space sims: translation on the left stick " + Short(leftStick) + " (X = strafe left/right, Y = forward/back, twist = up/down), its buttons for the ship.");
            else if (throttle != null)
                rules.Add("Space sims: no left stick: translation on the throttle's mini-stick, axes and hats (" + Short(throttle) + ").");
            if (secondThrottle != null)
                rules.Add("Second throttle / quadrant: " + Short(secondThrottle) + " takes extra functions on its levers and switches where they fit; the throttle stays on " + (throttle != null ? Short(throttle) : "the main throttle") + ".");
            if (pedals != null)
                rules.Add("Pedals: yaw / rudder and toe brakes on " + Short(pedals) + ".");
            if (panels.Count > 0)
                rules.Add("Panels: system switches (gear, lights, master arm ...) where their type and label fit: " + string.Join(", ", panels.Select(Short)) + ".");
            List<SetupDevice> keypads = devices.Where(d => KeysOnly(d.Role)).ToList();
            if (keypads.Count > 0)
                rules.Add("Keypads and display keys: the cockpit keypads' keys (digits on digits) and the displays' keys: " + string.Join(", ", keypads.Select(Short)) + ".");
            // Devices JoyPro does not know (not in its device list): set up anyway, like a usual device of their kind.
            foreach (SetupDevice device in devices.Where(d => d.Generic && Binds(d.Role)))
            {
                if (device.Role == MainStick || device.Role == HeliStick || device.Role == LeftStick)
                    rules.Add("JoyPro does not know the exact model of " + Short(device) + ". It is set up like a usual joystick: moving it steers, button 1 fires, the first hat trims. Check it in the review.");
                else if (device.Role == Throttle || device.Role == SecondThrottle || device.Role == Collective)
                    rules.Add("JoyPro does not know the exact model of " + Short(device) + ". It is set up like a usual throttle: its first lever is the throttle, its buttons get the other functions. Check it in the review.");
                else
                    rules.Add("JoyPro does not know the exact model of " + Short(device) + ". Its buttons get functions by their numbers. Check it in the review.");
            }
            List<SetupDevice> assumed = devices.Where(d => d.Assumed && Binds(d.Role)).ToList();
            if (assumed.Count > 0)
                rules.Add("Button numbers not published for " + string.Join(", ", assumed.Select(Short)) + ": JoyPro assumed the usual order (button 1 = trigger, hat 1 = the first hat). Check them in the review.");
            foreach (SetupDevice device in devices.Where(d => d.Role == KeyboardJoystick))
                rules.Add(Short(device) + ": an extra, kept for your keyboard binds (the plan does not bind it).");
            foreach (SetupDevice device in devices.Where(d => d.Role == Virtual))
                rules.Add(Short(device) + ": virtual, its binds are kept.");
            List<SetupDevice> unused = devices.Where(d => d.Role == Unused).ToList();
            if (unused.Count > 0)
                rules.Add("Not used: " + string.Join(", ", unused.Select(Short)) + ".");
            return rules;
        }

        public static string Short(SetupDevice device)
        {
            // An unknown device's model is its Windows name with the instance GUID: shown without it.
            string name = device.Model.Length > 0 ? device.Model : device.Device;
            return Regex.Replace(name, @"\s*\{[0-9A-Fa-f-]+\}\s*$", string.Empty).Trim();
        }
    }
}
