using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using JoyPro.DeviceReference;
using JoyPro.Engine.Games;
using JoyPro.Setup;

namespace JoyPro.Engine
{
    // The Setup wizard's engine side (docs/setup-wizard.md): the connected devices with their proposed roles, the
    // aircraft of the chosen games, the plan (engine\SetupWizard, shared with the GUI) and applying it to the profile.
    internal static class EngineSetupWizard
    {
        internal sealed class DeviceChoices
        {
            public Dictionary<string, string> Grips = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, string> Roles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public List<string> Added = new List<string>();
            // (2.7.7) --grip "<device>@<aircraft>=<grip>": the grip of one aircraft (EngineAircraftGrips), on top of the
            // profile's.
            public Dictionary<string, string> AircraftGrips = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            // The choices for one aircraft (null = what every aircraft has in common): its grips in Grips.
            public DeviceChoices ForAircraft(string game, string key)
            {
                DeviceChoices copy = new DeviceChoices
                {
                    Grips = EngineAircraftGrips.For(Grips, AircraftGrips, game, key),
                    Roles = new Dictionary<string, string>(Roles, StringComparer.OrdinalIgnoreCase),
                    Added = Added.ToList()
                };
                return copy;
            }
        }

        // The model shown for rudder pedals JoyPro cannot name (never another maker's model by a generic name).
        public const string UnknownPedals = "Rudder pedals (model unknown)";

        private static readonly Regex Diagonal = new Regex(@"\.(up|down)(left|right)$", RegexOptions.Compiled);

        // ---- devices ----

        public static List<SetupDevice> Devices(DeviceChoices choices, List<string> warnings, out List<SetupInput> inputs)
        {
            inputs = new List<SetupInput>();
            GameDeviceDirectory directory = GameDeviceDirectory.Discover(warnings);
            // (2.7.7) "Always this grip" of the profile where the base has no answer of its own
            Dictionary<string, string> grips = EngineAircraftGrips.For(choices.Grips, choices.AircraftGrips, null, null);
            List<RosterDevice> roster = EngineDeviceKb.BuildRoster(directory, grips, choices.Added, null, warnings)
                .OrderBy(r => r.JoyProName, StringComparer.Ordinal).ToList();
            List<KbDevice> kb = EngineDeviceKb.Load(warnings);
            Dictionary<string, int> uses = ProductUses();

            List<SetupDevice> devices = new List<SetupDevice>();
            foreach (RosterDevice entry in roster)
            {
                GameDevice reported = directory.Devices.FirstOrDefault(d => d.JoyProName == entry.JoyProName);
                SetupDevice device = new SetupDevice
                {
                    Device = entry.JoyProName,
                    Connected = entry.Connected,
                    Generic = entry.Generic,
                    NeedsGrip = entry.Model == null && entry.GripChoices.Count > 0,
                    Model = entry.Model != null ? entry.Model.Name : BaseDisplayName(entry),
                    ModelId = entry.Model != null && !entry.Generic ? entry.Model.Id : string.Empty,
                    Kind = entry.Model != null ? entry.Model.Kind : "base",
                    Hand = entry.Model != null ? entry.Model.Hand : HandFromName(entry.JoyProName),
                    VidPid = reported != null && reported.HasVidPid ? GameDeviceDirectory.VidPidKey(reported.VendorId, reported.ProductId).ToUpperInvariant() : string.Empty,
                    Buttons = entry.ButtonCount,
                    Hats = entry.PovCount,
                    Axes = entry.AxisSlots.Count,
                    ProfileUses = uses.ContainsKey(Product(entry.JoyProName)) ? uses[Product(entry.JoyProName)] : 0
                };
                if (reported != null && device.Buttons == 0 && device.Axes == 0)
                {
                    directory.EnsureCapabilities(reported, warnings);
                    device.Buttons = reported.ButtonCount;
                    device.Hats = reported.PovCount;
                    device.Axes = (reported.AxisSlots ?? new List<int>()).Count;
                }
                if (device.Hand == "either" && Regex.IsMatch(entry.JoyProName, @"^(l-|left\b)", RegexOptions.IgnoreCase))
                    device.Hand = "left";
                // (the device's name counts for a grip on a base and a base; not for an add-on that reports under a base's
                // name: the MTP on the AB9's RJ11 port is no force feedback device)
                string ffbName = entry.Model == null || entry.Generic || entry.Model.IsGrip || entry.Model.Kind == "base" ? " " + entry.JoyProName : string.Empty;
                device.ForceFeedback = Regex.IsMatch(device.Model + " " + device.ModelId + ffbName,@"ffb|rhino ffb|vpforce|brunner|force feedback|moza ab|\bab9\b|simucube", RegexOptions.IgnoreCase);
                foreach (KbDevice grip in entry.GripChoices)
                    device.Grips.Add(new SetupGripChoice { Id = grip.Id, Name = grip.Name, Image = grip.Image });
                // (2.7.7, a grip per aircraft) A grip picked for the base: the other grips of the base stay on offer, another
                // aircraft may fly with another grip on it (EngineAircraftGrips).
                if (device.Grips.Count == 0 && entry.Model != null && entry.Model.IsGrip && entry.BaseModel != null && !entry.Generic)
                {
                    foreach (KbDevice grip in new[] { entry.Model }.Concat(kb.Where(k => k.IsGrip && k.FitsBase(entry.BaseModel.Id) && k.Id != entry.Model.Id)))
                        device.Grips.Add(new SetupGripChoice { Id = grip.Id, Name = grip.Name, Image = grip.Image });
                    if (device.Grips.Count < 2)
                        device.Grips.Clear();
                }
                string chosen;
                if (grips.TryGetValue(entry.JoyProName, out chosen) || grips.TryGetValue(Product(entry.JoyProName), out chosen))
                {
                    device.Grip = chosen;
                    // (issue #17) A grip that reports as a USB device of its own picked for the base (the VKB grip on the
                    // Rhino's VKB adapter): the device is the plain base; the base's grips stay on offer, the pick shown.
                    KbDevice ownGrip = kb.FirstOrDefault(k => string.Equals(k.Id, chosen, StringComparison.OrdinalIgnoreCase));
                    if (device.Grips.Count == 0 && ownGrip != null && ownGrip.OwnDevice && ownGrip.IsGrip && entry.Model != null && !entry.Generic &&
                        string.Equals(entry.Model.Id, ownGrip.Base, StringComparison.OrdinalIgnoreCase))
                    {
                        foreach (KbDevice grip in new[] { ownGrip }.Concat(kb.Where(k => k.IsGrip && k.FitsBase(ownGrip.Base) && k.Id != ownGrip.Id)))
                            device.Grips.Add(new SetupGripChoice { Id = grip.Id, Name = grip.Name, Image = grip.Image });
                    }
                }
                devices.Add(device);
                List<SetupInput> own = InputsOf(entry, device).ToList();
                device.KnownInputs = entry.Generic ? 0 : own.Count;
                device.Keypad = SetupRoles.KeypadInputs(own);
                // (owner rule 2.7.7) pedals JoyPro cannot name are still pedals: said so, never a guessed model.
                if (entry.Generic && device.Kind == "pedals")
                    device.Model = UnknownPedals + ": " + DisplayName(entry.JoyProName);
                inputs.AddRange(own);
            }

            // (2.7.7) Several devices of one model (WinWing MFD L / C / R): each named with its own HID name, so the list
            // tells them apart.
            foreach (IGrouping<string, SetupDevice> same in devices.Where(d => d.Model.Length > 0 && !d.Generic).GroupBy(d => d.Model, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
            {
                foreach (SetupDevice twin in same)
                {
                    string own = DisplayName(twin.Device);
                    if (own.Length > 0 && !string.Equals(own, twin.Model, StringComparison.OrdinalIgnoreCase))
                        twin.Model = twin.Model + " [" + own + "]";
                }
            }

            // Devices the catalog calls "other" (keyboards with joystick mode, vJoy, wheels, gamepads): listed, not bound.
            foreach (GameDevice reported in directory.Devices.Where(d => d.Connected && roster.All(r => r.JoyProName != d.JoyProName)).OrderBy(d => d.JoyProName, StringComparer.Ordinal))
            {
                string vidPid = reported.HasVidPid ? GameDeviceDirectory.VidPidKey(reported.VendorId, reported.ProductId).ToUpperInvariant() : string.Empty;
                KbDevice model = vidPid.Length > 0 ? kb.FirstOrDefault(k => k.VidPids.Contains(vidPid)) : null;
                string name = (reported.HidProductString + " " + reported.InstanceName + " " + (model != null ? model.Name : string.Empty)).ToLowerInvariant();
                string kind = Regex.IsMatch(name, @"vjoy|vigem|virtual|simhub|remapper bridge") || (model != null && model.Virtual) ? "virtual"
                    : EngineDeviceKb.KeyboardByName(name, (reported.AxisSlots ?? new List<int>()).Count, reported.PovCount) ? "keyboard"
                    : Regex.IsMatch(name, @"wheel|racing|shifter|handbrake|hand brake|\bcrp\b|\bsr-?p\b|moza r\d|\br\d+ base|fanatec|simucube|logitech g\d{2,3}\b") ? "wheel"
                    : Regex.IsMatch(name, @"gamepad|xbox|dualsense|dualshock|controller") ? "gamepad" : "other";
                devices.Add(new SetupDevice
                {
                    Device = reported.JoyProName,
                    Model = model != null ? model.Name : DisplayName(reported.JoyProName),
                    ModelId = model != null ? model.Id : string.Empty,
                    Kind = kind,
                    Connected = true,
                    VidPid = vidPid,
                    Buttons = reported.ButtonCount,
                    Hats = reported.PovCount,
                    Axes = (reported.AxisSlots ?? new List<int>()).Count
                });
            }

            // (owner list 2026-11-28) The keyboard as a keypad: only when the user gives it that role (--role Keyboard=numpad or
            // Keyboard=cockpit-keyboard): DCS cannot tell keyboards apart, the keys go into the game's keyboard column.
            string keyboardRole;
            if ((choices.Roles.TryGetValue(SetupKeyboard.Device, out keyboardRole) || choices.Roles.TryGetValue("Numpad", out keyboardRole)) && SetupKeyboard.IsKeyboardRole(keyboardRole))
            {
                devices.RemoveAll(d => SetupKeyboard.IsKeyboard(d.Device));
                devices.Add(SetupKeyboard.MakeDevice(keyboardRole));
                inputs.AddRange(SetupKeyboard.Inputs(keyboardRole));
            }

            foreach (SetupDevice device in devices)
            {
                string role;
                if (TryChoice(choices.Roles, device, out role))
                {
                    if (!SetupRoles.All.Contains(role))
                        warnings.Add("Unknown role '" + role + "' for " + device.Device + "; use " + string.Join(", ", SetupRoles.All) + ".");
                    else
                        device.Role = role;
                }
            }
            SetupRoles.Propose(devices);
            EngineReservedInputs.Mark(inputs, devices, warnings);
            return devices;
        }

        private static bool TryChoice(Dictionary<string, string> choices, SetupDevice device, out string value)
        {
            if (choices.TryGetValue(device.Device, out value) || choices.TryGetValue(Product(device.Device), out value) ||
                (device.VidPid.Length > 0 && choices.TryGetValue(device.VidPid, out value)) || (device.Model.Length > 0 && choices.TryGetValue(device.Model, out value)))
                return true;
            value = null;
            return false;
        }

        // The inputs of a device: its catalog layout (base and grip), plus what Windows reports beyond it.
        private static IEnumerable<SetupInput> InputsOf(RosterDevice entry, SetupDevice device)
        {
            List<SetupInput> list = new List<SetupInput>();
            IEnumerable<KbControl> axes = (entry.BaseModel != null ? entry.BaseModel.Axes : Enumerable.Empty<KbControl>()).Concat(entry.Model != null ? entry.Model.Axes : Enumerable.Empty<KbControl>());
            IEnumerable<KbControl> controls = (entry.BaseModel != null ? entry.BaseModel.Controls : Enumerable.Empty<KbControl>()).Concat(entry.Model != null ? entry.Model.Controls : Enumerable.Empty<KbControl>());
            // (2.7.7) A catalog axis the device does not report is not there: the twist of a WinWing Orion 2 base without its
            // Z-axis module, the paddle axis of a grip whose base reports it on another slot (the ViperAce grips on a MOZA AB9).
            HashSet<string> standard = new HashSet<string>(Enumerable.Range(0, 8).Select(GameInputTokens.AxisToken), StringComparer.OrdinalIgnoreCase);
            HashSet<string> reported = new HashSet<string>(entry.AxisSlots.Where(a => a >= 0 && a <= 7).Select(GameInputTokens.AxisToken), StringComparer.OrdinalIgnoreCase);
            foreach (KbControl axis in axes.Where(a => a.Input.Length > 0))
            {
                if (list.Any(i => i.Input == axis.Input))
                    continue;
                if (entry.AxisSlots.Count > 0 && standard.Contains(axis.Input) && !reported.Contains(axis.Input))
                    continue;
                list.Add(new SetupInput { Device = entry.JoyProName, Input = axis.Input, Control = axis.Control, Label = axis.Label ?? string.Empty, IsAxis = true, Type = SetupPlanner.AxisType(axis.Type), Hotas = axis.Hotas.ToList() });
            }
            foreach (KbControl control in controls.Where(c => c.Input.Length > 0 && !Diagonal.IsMatch(c.Control)))
            {
                if (list.Any(i => i.Input == control.Input))
                    continue;
                list.Add(new SetupInput { Device = entry.JoyProName, Input = control.Input, Control = control.Control, Label = control.Label ?? string.Empty, Type = control.Type, IsAxis = false, Hotas = control.Hotas.ToList(), Guarded = control.Guarded });
            }
            bool assumed = AssumeNumbers(entry, list, axes.ToList(), controls.ToList());
            if (assumed)
                device.Assumed = true;
            // (2.7.7) A grip on a base whose numbering the catalog does not give (Tianhang F/A-18 grip on the FSSB R3, which
            // reports 64 buttons with any grip): only the grip's and the base's known controls are planned; what the base
            // reports beyond them is no known switch of this grip (spare) - a function there may never fire.
            bool knownOnly = entry.Model != null && entry.Model.IsGrip && entry.BaseModel != null && (assumed || entry.Model.Incomplete);
            string kind = entry.Model != null ? entry.Model.Kind : "stick";
            string family = kind == "stick" || kind == "throttle" || kind == "collective" || kind == "yoke" || kind == "base" ? (kind == "base" ? "stick" : kind)
                : kind == "hotas" || kind == "gamepad" ? "stick" : kind == "pedals" ? "pedals" : "panel";
            bool grip = family != "panel" && family != "pedals";
            if (family == "pedals")
                return list;   // pedal buttons are calibration / mode buttons
            int n = 0;
            foreach (int axis in entry.AxisSlots.Where(a => a >= 0 && a <= 7))
            {
                string token = GameInputTokens.AxisToken(axis);
                if (list.Any(i => string.Equals(i.Input, token, StringComparison.OrdinalIgnoreCase)))
                    continue;
                list.Add(new SetupInput { Device = entry.JoyProName, Input = token, Control = family + ".axis.extra" + (++n).ToString(CultureInfo.InvariantCulture), IsAxis = true, Type = "analog" });
            }
            for (int b = 0; b < (knownOnly ? 0 : entry.ButtonCount); b++)
            {
                string token = GameInputTokens.ButtonToken(b);
                if (list.Any(i => string.Equals(i.Input, token, StringComparison.OrdinalIgnoreCase)))
                    continue;
                string number = (b + 1).ToString(CultureInfo.InvariantCulture);
                list.Add(new SetupInput { Device = entry.JoyProName, Input = token, Control = grip ? family + ".base.button.in" + number : "panel.button.in" + number });
            }
            string[] dirs = { "up", null, "right", null, "down", null, "left", null };
            for (int h = 0; h < (knownOnly ? 0 : entry.PovCount); h++)
            {
                string hat = (h + 1).ToString(CultureInfo.InvariantCulture);
                for (int d = 0; d < 8; d += 2)
                {
                    string token = GameInputTokens.PovToken(h, d);
                    if (list.Any(i => string.Equals(i.Input, token, StringComparison.OrdinalIgnoreCase)))
                        continue;
                    list.Add(new SetupInput { Device = entry.JoyProName, Input = token, Control = grip ? family + ".hat.pov" + hat + "." + dirs[d] : "panel.button.pov" + hat + dirs[d] });
                }
            }
            // Inputs the catalog marks as no switch of their own (a base that reports more buttons than the grip has: "spare
            // input 20 (the FSSB reports it, no switch of this grip)"; a POV that only copies a grip hat; an attached panel the device
            // may not have: "VIPER Panel MASTER ARM: ARM (attached panel, not planned)") keep their catalog
            // entry above, so neither the usual numbering nor a generic "base button" takes the number, and then leave the plan:
            // a function there would never fire, or fire twice.
            HashSet<string> noSwitch = new HashSet<string>(axes.Concat(controls).Where(c => c.Input.Length > 0 && NoSwitch.IsMatch(c.Label ?? string.Empty)).Select(c => c.Input), StringComparer.OrdinalIgnoreCase);
            list.RemoveAll(i => noSwitch.Contains(i.Input));
            OneModePerThumbStick(list);
            return list;
        }

        internal static readonly Regex NoSwitch = new Regex(@"^spare input\b|\bno switch of this grip\b|\bcopies a grip hat\b|\bnot planned\)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex ThumbDirection = new Regex(@"^(\w+)\.ministick(2?)\.(up|down|left|right|upright|downright|downleft|upleft)$", RegexOptions.Compiled);

        // A thumb stick that reports both a hat / direction mode and an analog mode (VKB A1 and Master Mode ministick, WinWing
        // analog sticks) is ONE physical control (review 5 M1, harness L19): the plan uses one mode, never trim on the hat and
        // the look axes on the analog mode. A hat mode reported as a POV is the device's default (VKB: the A1 click switches
        // to analog), so the axes go; direction buttons beside the axes are virtual buttons of the analog stick, so they go.
        internal static void OneModePerThumbStick(List<SetupInput> list)
        {
            foreach (IGrouping<string, SetupInput> stick in list.Where(i => !i.IsAxis && ThumbDirection.IsMatch(i.Control ?? string.Empty))
                         .GroupBy(i => i.Device + "|" + ThumbDirection.Match(i.Control).Groups[1].Value + "|" + ThumbDirection.Match(i.Control).Groups[2].Value).ToList())
            {
                string[] key = stick.Key.Split('|');
                Regex axisOf = new Regex("^" + Regex.Escape(key[1]) + @"\.axis\.ministick" + key[2] + @"\.[xy]$");
                List<SetupInput> axes = list.Where(i => i.IsAxis && i.Device == key[0] && axisOf.IsMatch(i.Control ?? string.Empty)).ToList();
                if (axes.Count == 0)
                    continue;
                bool povMode = stick.Any(i => (i.Input ?? string.Empty).StartsWith("JOY_BTN_POV", StringComparison.OrdinalIgnoreCase));
                foreach (SetupInput gone in povMode ? axes : stick.ToList())
                    list.Remove(gone);
            }
        }

        private static readonly string[] AxisOrder = { "JOY_X", "JOY_Y", "JOY_Z", "JOY_RX", "JOY_RY", "JOY_RZ", "JOY_SLIDER1", "JOY_SLIDER2" };
        private static readonly Regex HatDirection = new Regex(@"^(.*\.hat\.[^.]+)\.(up|down|left|right)$", RegexOptions.Compiled);

        // A catalog model whose DirectInput numbers are not published (low-confidence grips, many devices added from the
        // catalog): the usual numbering instead of none, so the plan still knows the trigger, the hats and the axes -
        // button 1 = the trigger, hat 1 = the first hat, stick X / Y = roll / pitch, twist = RZ, pedals X / Y = toe brakes,
        // RZ = rudder, a throttle's main lever Z - then the catalog's order. A connected device only gets numbers it
        // reports. The wizard says so (SetupRoles.Rules) and the review shows every input.
        private static bool AssumeNumbers(RosterDevice entry, List<SetupInput> list, List<KbControl> axes, List<KbControl> controls)
        {
            bool connected = entry.Connected;
            HashSet<string> used = new HashSet<string>(list.Select(i => i.Input), StringComparer.OrdinalIgnoreCase);
            bool assumed = false;
            // Partly numbered axes (pedals whose toe brakes are numbered but not the rudder: WinWing Orion 32 / Cyber Taurus;
            // a stick whose twist and slider are not: Fox 2 Pro Shock): the unnumbered ones take the usual places too (rudder
            // and twist RZ, else the first free axis the device reports).
            if (axes.Count > 0 && axes.Any(a => string.IsNullOrEmpty(a.Input) && !string.IsNullOrEmpty(a.Control)))
            {
                foreach (KbControl axis in axes.Where(a => !string.IsNullOrEmpty(a.Control) && string.IsNullOrEmpty(a.Input)))
                {
                    string c = axis.Control;
                    string wanted = Regex.IsMatch(c, @"\.axis\.roll$") ? "JOY_X" : Regex.IsMatch(c, @"\.axis\.pitch$") ? "JOY_Y" : Regex.IsMatch(c, @"\.axis\.(twist|rudder)$") ? "JOY_RZ"
                        : c.EndsWith(".axis.brake_left", StringComparison.Ordinal) ? "JOY_X" : c.EndsWith(".axis.brake_right", StringComparison.Ordinal) ? "JOY_Y"
                        : Regex.IsMatch(c, @"^(throttle|quadrant|collective)\.axis\.main$") ? "JOY_Z" : null;
                    Func<string, bool> fits = t => t != null && !used.Contains(t) &&
                                                       (!connected || entry.AxisSlots.Any(s => string.Equals(GameInputTokens.AxisToken(s), t, StringComparison.OrdinalIgnoreCase)));
                    string token = fits(wanted) ? wanted : AxisOrder.FirstOrDefault(fits);
                    if (token == null)
                        continue;
                    used.Add(token);
                    list.Add(new SetupInput { Device = entry.JoyProName, Input = token, Control = c, Label = axis.Label ?? string.Empty, IsAxis = true, Type = SetupPlanner.AxisType(axis.Type) });
                    assumed = true;
                }
            }
            List<KbControl> open = controls.Where(c => !string.IsNullOrEmpty(c.Control) && !Diagonal.IsMatch(c.Control)).ToList();
            if (open.Count == 0 || controls.Any(c => !string.IsNullOrEmpty(c.Input)))
                return assumed;
            // Hats: each 4-way hat of the catalog on the next free POV.
            HashSet<KbControl> done = new HashSet<KbControl>();
            int pov = 0;
            foreach (IGrouping<string, KbControl> hat in open.Where(c => HatDirection.IsMatch(c.Control)).GroupBy(c => HatDirection.Match(c.Control).Groups[1].Value, StringComparer.Ordinal))
            {
                List<KbControl> directions = hat.GroupBy(c => HatDirection.Match(c.Control).Groups[2].Value, StringComparer.Ordinal).Select(g => g.First()).ToList();
                if (directions.Count < 2)
                    continue;
                while (pov < 4 && used.Any(u => u.StartsWith("JOY_BTN_POV" + (pov + 1).ToString(CultureInfo.InvariantCulture) + "_", StringComparison.OrdinalIgnoreCase)))
                    pov++;
                if (pov >= 4 || (connected && pov >= entry.PovCount))
                    break;
                foreach (KbControl direction in directions)
                {
                    string dir = HatDirection.Match(direction.Control).Groups[2].Value;
                    int d = dir == "up" ? 0 : dir == "right" ? 2 : dir == "down" ? 4 : 6;
                    string token = GameInputTokens.PovToken(pov, d);
                    used.Add(token);
                    list.Add(new SetupInput { Device = entry.JoyProName, Input = token, Control = direction.Control, Label = direction.Label ?? string.Empty, Type = direction.Type, IsAxis = false });
                    done.Add(direction);
                }
                pov++;
                assumed = true;
            }
            // Buttons: the trigger is button 1, then the catalog's order.
            int limit = connected ? entry.ButtonCount : 128;
            int next = 0;
            foreach (KbControl control in open.Where(c => !done.Contains(c)).OrderBy(c => c.Control == "stick.trigger.stage1" ? 0 : 1))
            {
                while (next < limit && used.Contains(GameInputTokens.ButtonToken(next)))
                    next++;
                if (next >= limit)
                    break;
                string token = GameInputTokens.ButtonToken(next);
                used.Add(token);
                list.Add(new SetupInput { Device = entry.JoyProName, Input = token, Control = control.Control, Label = control.Label ?? string.Empty, Type = control.Type, IsAxis = false });
                assumed = true;
            }
            return assumed;
        }

        // Binds of the profile per product ("vkb-sim gunfighter modern combat pro twist"): the user's main devices.
        private static Dictionary<string, int> ProductUses()
        {
            Dictionary<string, int> uses = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (Bind bind in InternalDataManagement.AllBinds.Values.Where(b => b != null && !string.IsNullOrWhiteSpace(b.Joystick)))
            {
                string product = Product(bind.Joystick);
                uses[product] = (uses.ContainsKey(product) ? uses[product] : 0) + 1;
            }
            return uses;
        }

        private static string DisplayName(string joyProName)
        {
            return Regex.Replace(Regex.Replace(joyProName ?? string.Empty, @"\{[0-9A-Fa-f-]+\}\s*$", string.Empty), @"\s+", " ").Trim();
        }

        // (2.7.7) A base without its grip picked: its Windows name plus the base product when the name does not say it
        // ("F-16C SSC (RealSimulator FSSB-R3)"; "MOZA AB9 FFB Base" stays as it is).
        private static string BaseDisplayName(RosterDevice entry)
        {
            string own = DisplayName(entry.JoyProName);
            string baseName = entry.BaseName ?? string.Empty;
            if (baseName.Length == 0 || own.IndexOf(baseName, StringComparison.OrdinalIgnoreCase) >= 0)
                return own;
            // (the base's name without its maker already in the Windows name: "FSSB R3 MJF SGRH" says FSSB-R3 enough)
            string product = baseName.Contains(' ') ? baseName.Substring(baseName.IndexOf(' ') + 1) : baseName;
            if (Regex.Replace(own, @"[\s\-_]", string.Empty).IndexOf(Regex.Replace(product, @"[\s\-_]", string.Empty), StringComparison.OrdinalIgnoreCase) >= 0)
                return own;
            // (nothing new in it: "VPforce Rhino FFB Joystick" already says "VPforce Rhino FFB Base" but for the kind words)
            string[] generic = { "base", "ffb", "joystick", "stick", "force", "feedback", "flight", "the" };
            HashSet<string> ownWords = new HashSet<string>(Regex.Split(own.ToLowerInvariant(), @"[^a-z0-9]+").Where(w => w.Length > 0));
            if (Regex.Split(baseName.ToLowerInvariant(), @"[^a-z0-9]+").Where(w => w.Length > 0 && !generic.Contains(w)).All(ownWords.Contains))
                return own;
            return own + " (" + baseName + ")";
        }

        internal static string Product(string joyProName)
        {
            string name = Regex.Replace(joyProName ?? string.Empty, @"\{[0-9A-Fa-f-]+\}\s*$", string.Empty);
            return Regex.Replace(name, @"\s+", " ").Trim().ToLowerInvariant();
        }

        private static string HandFromName(string name)
        {
            string n = (name ?? string.Empty).Trim().ToLowerInvariant();
            if (Regex.IsMatch(n, @"^(l-|l\s)|\bleft\b"))
                return "left";
            if (Regex.IsMatch(n, @"^(r-|r\s)|\bright\b"))
                return "right";
            return "either";
        }

        // ---- the request ----

        // The catalog part of a request (functions, aircraft, the commands the local databases know, the cockpit
        // database): the same for every setup of the same games. setup eval keeps it between plans (CacheCatalog).
        internal sealed class CatalogPart
        {
            public Dictionary<string, SetupFunction> Functions = new Dictionary<string, SetupFunction>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, SetupAircraft> Aircraft = new Dictionary<string, SetupAircraft>(StringComparer.OrdinalIgnoreCase);
            public List<SetupCommand> AllCommands = new List<SetupCommand>();
            public List<SetupCommand> Commands = new List<SetupCommand>();
            public List<string> Warnings = new List<string>();
            public List<string> Notes = new List<string>();
            public ICockpitPositions Cockpits;
            public bool Loaded;
        }

        // setup eval runs hundreds of plans of the same games: their catalog part is read once (off for the CLI and GUI,
        // which read it fresh every run).
        internal static bool CacheCatalog;
        private static readonly Dictionary<string, CatalogPart> catalogCache = new Dictionary<string, CatalogPart>(StringComparer.OrdinalIgnoreCase);

        internal static void ForgetCatalog()
        {
            catalogCache.Clear();
        }

        internal static CatalogPart Catalog(SetupOptions options)
        {
            List<string> only = (options.OnlyAircraft ?? new List<string>()).Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a.Trim()).ToList();
            string key = string.Join(",", (options.Games ?? new List<string>()).OrderBy(g => g, StringComparer.OrdinalIgnoreCase)) + "|" +
                         string.Join(",", only.OrderBy(a => a, StringComparer.OrdinalIgnoreCase)) + "|" + options.ExistingOnly;
            CatalogPart part;
            if (CacheCatalog && catalogCache.TryGetValue(key, out part))
                return part;
            part = LoadCatalog(options, only);
            if (CacheCatalog)
                catalogCache[key] = part;
            return part;
        }

        private static CatalogPart LoadCatalog(SetupOptions options, List<string> only)
        {
            CatalogPart part = new CatalogPart();
            Dictionary<string, SetupFunction> functions;
            Dictionary<string, SetupAircraft> aircraft;
            List<SetupCommand> commands;
            List<string> errors = new List<string>();
            if (!SetupCatalog.Load(FunctionsFolder(), errors, out functions, out aircraft, out commands))
            {
                part.Warnings.AddRange(errors);
                return part;
            }
            part.Warnings.AddRange(errors);
            part.Loaded = true;
            part.Functions = functions;
            part.Aircraft = aircraft;
            part.AllCommands = commands;

            // Only the DCS modules the user has (--only-aircraft): the input layers and the other games stay.
            HashSet<string> onlySet = new HashSet<string>(only, StringComparer.OrdinalIgnoreCase);
            Func<string, string, bool> wanted = (game, plane) =>
            {
                if (onlySet.Count == 0 || !EngineAutoGroup.IsDcs(game) || onlySet.Contains(plane))
                    return true;
                SetupAircraft known;
                return aircraft.TryGetValue(plane, out known) && known.SharedLayer;
            };

            // Only commands the local database knows, with the type of their function (like Auto Group).
            HashSet<string> games = new HashSet<string>(options.Games, StringComparer.OrdinalIgnoreCase);
            Dictionary<string, HashSet<string>> dbIds = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, bool?> axisCache = new Dictionary<string, bool?>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> missing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // (Lay out with AI with the profile's relations only needs none of them: no new relations are made.)
            foreach (SetupCommand command in options.ExistingOnly ? new List<SetupCommand>() : commands)
            {
                SetupFunction function;
                if (!games.Contains(command.Game) || !functions.TryGetValue(command.Function, out function) || !aircraft.ContainsKey(command.Aircraft) || !wanted(command.Game, command.Aircraft))
                    continue;
                // The same scope as the export: Star Citizen's export writes ship controls only (spaceship_*, the ship
                // maps), so the plan does not offer the head-tracking map's voice push-to-talk either.
                if (string.Equals(command.Game, "StarCitizen", StringComparison.OrdinalIgnoreCase) && command.Action.IndexOf("___", StringComparison.Ordinal) > 0 &&
                    !EngineStarCitizen.IsFlightMap(command.Action.Substring(0, command.Action.IndexOf("___", StringComparison.Ordinal))))
                    continue;
                bool? isAxis;
                if (EngineAutoGroup.IsDcs(command.Game))
                {
                    HashSet<string> known = EngineAutoGroup.DatabaseIds(dbIds, command.Aircraft);
                    if (known.Count == 0)
                    {
                        missing.Add(command.Aircraft);
                        continue;
                    }
                    isAxis = known.Contains(command.Action) ? command.Action.StartsWith("a", StringComparison.OrdinalIgnoreCase) : (bool?)null;
                }
                else
                {
                    string key = command.Game + "|" + command.Action;
                    if (!axisCache.TryGetValue(key, out isAxis))
                        axisCache[key] = isAxis = EngineAutoGroup.GameCommandAxis(command.Game, command.Action);
                }
                if (!isAxis.HasValue || (isAxis.Value != function.IsAxis && !KeyOnAxisCommand(command.Game, command.Action, function) && !EngineAutoGroup.PadButtonsOnAxis(command.Game, function.IsAxis, isAxis.Value)))
                    continue;
                part.Commands.Add(command);
            }
            if (!options.ExistingOnly)
                AddFallbackCommands(functions, aircraft, commands, part, games, wanted);
            if (!options.ExistingOnly)
            {
                SetupRequest scratch = new SetupRequest { Functions = functions, Aircraft = aircraft, Commands = part.Commands };
                AddMapCommands(scratch, games);
                part.Commands = scratch.Commands.Where(c => wanted(c.Game, c.Aircraft)).ToList();
                part.Warnings.AddRange(scratch.Warnings);
                part.Notes.AddRange(scratch.Notes);
                // (owner 2026-11-28: a picked game that silently vanished from the plan) A game none of whose commands is
                // known on this PC (its command list is built from the installed game) gets no relation: said, per game.
                foreach (string game in games.Where(g => !part.Commands.Any(c => string.Equals(c.Game, g, StringComparison.OrdinalIgnoreCase))).OrderBy(g => g, StringComparer.OrdinalIgnoreCase))
                    part.Warnings.Add(game + ": nothing laid out - JoyPro has not read this game's commands on this PC yet (it reads them from the installed game). Install or start the game once, then make the plan again.");
            }

            // The cockpit database itself (docs/cockpits.md): every game aircraft a variant names.
            CockpitPositionTable cockpits = new CockpitPositionTable();
            cockpits.AddCatalog(Program.LoadCockpitCatalog(), "DB\\Cockpits");
            cockpits.AddEquivalenceFile(FunctionsFolder(), part.Warnings);
            part.Cockpits = cockpits;
            if (missing.Count > 0)
                part.Warnings.Add("Not in the local DCS database (refresh it to include them): " + string.Join(", ", missing.OrderBy(m => m, StringComparer.OrdinalIgnoreCase).Take(12)) + (missing.Count > 12 ? " ..." : string.Empty));
            return part;
        }

        // Plain names (the title layer): a function whose commands of the plan all belong to one game other than DCS - every
        // relation of a one-game plan, the pad games (ACE COMBAT 8, HLL: Vietnam) - is named after the game's action ("Map",
        // "Radar map", "Change weapon", "Fire gun"), not after the catalog slot a novice cannot read ("Kneeboard TOGGLE",
        // "Select Heater", "Trigger1stStage"); several actions share their first words ("Throttle up" + "Throttle down" ->
        // "Throttle", "Yaw left" + "Yaw right" -> "Yaw"). A title two functions would share keeps the slot names (one
        // relation per function). Copies: the catalog stays as it is; Auto Group and suggestions find the function from the
        // relation's commands (EngineRelationPurpose), not from its name.
        internal static Dictionary<string, SetupFunction> PadFunctionNames(Dictionary<string, SetupFunction> functions, List<SetupCommand> commands)
        {
            List<IGrouping<string, SetupCommand>> byFunction = commands.Where(c => c != null && !string.Equals(c.Status, "substitute", StringComparison.OrdinalIgnoreCase))
                .GroupBy(c => c.Function, StringComparer.OrdinalIgnoreCase).ToList();
            Dictionary<string, Dictionary<string, string>> titles = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, SetupFunction> renamed = null;
            Dictionary<string, string> proposed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (IGrouping<string, SetupCommand> group in byFunction)
            {
                SetupFunction function;
                if (!functions.TryGetValue(group.Key, out function) || group.Select(c => EngineAutoGroup.IsDcs(c.Game) ? "DCS" : c.Game).Distinct(StringComparer.OrdinalIgnoreCase).Count() != 1 ||
                    EngineAutoGroup.IsDcs(group.First().Game))
                    continue;
                List<string> names = new List<string>();
                foreach (SetupCommand command in group)
                {
                    Dictionary<string, string> game;
                    if (!titles.TryGetValue(command.Game, out game))
                    {
                        titles[command.Game] = game = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        IGameIntegration integration;
                        if (GameRegistry.TryResolve(command.Game, out integration))
                        {
                            foreach (GameAction action in GameCatalogStore.Load(integration, new List<string>()).Actions)
                                game[action.Id] = Regex.Replace(action.Title ?? string.Empty, @"\s*\([^)]*\)\s*$", string.Empty).Trim();
                        }
                    }
                    string title;
                    game.TryGetValue(command.Action, out title);
                    // (JoyPro's own action names - DB\Functions\ActionTexts - where the game has a table: IL-2's "Map mode")
                    try
                    {
                        title = EngineActionTexts.Title(command.Game, command.Action, title ?? string.Empty) ?? string.Empty;
                        // (Star Citizen ids of the function tables are "actionmap___action", JoyPro's names "actionmap|action")
                        if (command.Action.IndexOf("___", StringComparison.Ordinal) > 0)
                            title = EngineActionTexts.Title(command.Game, command.Action.Replace("___", "|"), title) ?? title;
                    }
                    catch (Exception)
                    {
                        title = title ?? string.Empty;
                    }
                    title = Regex.Replace(title, @"\s*\([^)]*\)\s*$", string.Empty).Trim();
                    if (title.Length > 0 && !names.Contains(title, StringComparer.OrdinalIgnoreCase))
                        names.Add(title);
                }
                string name = CommonWords(names);
                // (a title must read as a name: not a raw id - "v_weapon_preset_attack", "KEY_GEAR_UP" - and not empty)
                if (name.Length < 2 || string.Equals(name, function.Name, StringComparison.Ordinal) || Regex.IsMatch(name, @"^[A-Za-z0-9]+(_[A-Za-z0-9]+)+$"))
                    continue;
                proposed[group.Key] = name;
            }
            // One title, one function: titles two functions would share stay slot names.
            foreach (IGrouping<string, KeyValuePair<string, string>> same in proposed.GroupBy(p => p.Value, StringComparer.OrdinalIgnoreCase))
            {
                // (only functions the plan's commands use can share a name: the catalog's "Fire gun" of DCS's second trigger
                // stage does not block ACE COMBAT's "Fire gun")
                if (same.Count() > 1 || functions.Values.Any(f => !proposed.ContainsKey(f.Id) && string.Equals(f.Name, same.Key, StringComparison.OrdinalIgnoreCase) && byFunction.Any(g => string.Equals(g.Key, f.Id, StringComparison.OrdinalIgnoreCase))))
                    continue;
                KeyValuePair<string, string> only = same.First();
                if (renamed == null)
                    renamed = new Dictionary<string, SetupFunction>(functions, StringComparer.OrdinalIgnoreCase);
                SetupFunction copy = functions[only.Key].Copy();
                copy.Name = only.Value;
                renamed[only.Key] = copy;
            }
            return renamed ?? functions;
        }

        // An aircraft or game of the plan that flies (fixed wing, helicopter) but whose catalog rows have no pitch or roll
        // (a game table JoyPro has not filled yet): its quality must not read 100 %. The missing flight axes count as
        // essential functions not placed, and the plan says so.
        internal static readonly string[] FlightAxes = { "pitch", "roll" };

        internal static void FlightAxesGuard(SetupPlan plan, SetupRequest request)
        {
            foreach (SetupQuality quality in plan.Quality)
            {
                SetupAircraft plane;
                if (!request.Aircraft.TryGetValue(quality.Aircraft, out plane) || plane.SharedLayer || (plane.Type != "fixed_wing" && plane.Type != "rotary_wing"))
                    continue;
                // (owner list 2026-11-28, item 9: a seat that does not fly - operator, gunner, the AI menu - has no pitch
                // and roll of its own; that is no gap)
                if (EngineAutoGroup.IsDcs(plane.Game) && AircraftGrouping.IsNonPilotSeat(quality.Aircraft))
                    continue;
                List<string> missing = FlightAxes.Where(f => !request.Commands.Any(c => string.Equals(c.Aircraft, quality.Aircraft, StringComparison.OrdinalIgnoreCase) && string.Equals(c.Function, f, StringComparison.OrdinalIgnoreCase)) &&
                                                             !request.Existing.Any(e => string.Equals(e.Function, f, StringComparison.OrdinalIgnoreCase) && e.Nodes.Any(n => string.Equals(n.Aircraft, quality.Aircraft, StringComparison.OrdinalIgnoreCase))))
                    .ToList();
                if (missing.Count == 0)
                    continue;
                quality.Score = Math.Round(quality.Score * quality.Total / (double)(quality.Total + missing.Count), 1);
                quality.Total += missing.Count;
                quality.EssentialTotal += missing.Count;
                plan.Warnings.Add(quality.Aircraft + ": JoyPro's function catalog has no " + string.Join(" / ", missing) + " for it yet, so the plan cannot put the flight controls on your devices. Set them in the game.");
            }
        }

        // The words all names start with ("Throttle up", "Throttle down" -> "Throttle"); one name: itself.
        private static string CommonWords(List<string> names)
        {
            if (names.Count == 0)
                return string.Empty;
            if (names.Count == 1)
                return names[0];
            string[] first = names[0].Split(' ');
            int count = 0;
            while (count < first.Length && names.All(n => { string[] w = n.Split(' '); return w.Length > count && string.Equals(w[count], first[count], StringComparison.OrdinalIgnoreCase); }))
                count++;
            return string.Join(" ", first.Take(count)).Trim(' ', ':', '-', '/');
        }

        public static SetupRequest Request(List<SetupDevice> devices, List<SetupInput> inputs, SetupOptions options, List<string> cockpitFiles, List<string> warnings)
        {
            // (docs/reserved-inputs.md: the one filter for everything that plans - no reservations: the very same list)
            SetupRequest request = new SetupRequest { Devices = devices, Inputs = inputs.All(i => i.Reserved.Length == 0) ? inputs : inputs.Where(i => i.Reserved.Length == 0).ToList(), Options = options };
            request.ReservedInputs = inputs.Where(i => i.Reserved.Length > 0).ToList();
            request.Warnings.AddRange(warnings);
            foreach (string game in options.Games ?? new List<string>())
                request.ModifierSupport[game] = EngineGameSupport.ModifierSupport(game);
            CatalogPart catalog = Catalog(options);
            request.Warnings.AddRange(catalog.Warnings.Where(w => !w.StartsWith("Not in the local DCS database", StringComparison.Ordinal)));
            if (!catalog.Loaded)
                return request;
            Dictionary<string, SetupFunction> functions = catalog.Functions;
            List<SetupCommand> commands = catalog.AllCommands;
            request.Aircraft = new Dictionary<string, SetupAircraft>(catalog.Aircraft, StringComparer.OrdinalIgnoreCase);
            request.Commands = new List<SetupCommand>(catalog.Commands);
            Program.CommandTitles(request.Commands, request.Warnings);
            request.Functions = functions = PadFunctionNames(functions, request.Commands);
            request.Variants = SetupVariantTable.Load(FunctionsFolder(), request.Warnings);
            request.Notes.AddRange(catalog.Notes);

            // The profile: its relations, binds (mapped onto this setup by product) and modifiers.
            HashSet<string> binding = new HashSet<string>(devices.Where(d => SetupRoles.Binds(d.Role)).Select(d => d.Device), StringComparer.Ordinal);
            Dictionary<string, List<string>> slotsOf = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (SetupCommand command in commands.Where(c => !string.Equals(c.Status, "substitute", StringComparison.OrdinalIgnoreCase)))
            {
                string key = SetupPlanner.CommandKey(EngineAutoGroup.IsDcs(command.Game) ? "DCS" : command.Game, command.Action, command.Aircraft);
                List<string> list;
                if (!slotsOf.TryGetValue(key, out list))
                    slotsOf[key] = list = new List<string>();
                list.Add(command.Function);
            }
            // (a relation named by an earlier JoyPro with the catalog's spelling, or with the readable name of today)
            Dictionary<string, string> byName = functions.Values.Where(f => f.CatalogName.Length > 0).GroupBy(f => f.CatalogName, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Id, StringComparer.OrdinalIgnoreCase);
            foreach (IGrouping<string, SetupFunction> readable in functions.Values.GroupBy(f => f.Name, StringComparer.OrdinalIgnoreCase))
            {
                if (!byName.ContainsKey(readable.Key))
                    byName[readable.Key] = readable.OrderBy(f => f.Id, StringComparer.Ordinal).First().Id;
            }
            foreach (KeyValuePair<string, Relation> pair in InternalDataManagement.AllRelations.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
            {
                Relation relation = pair.Value;
                if (relation == null || relation.NODES == null || relation.NODES.Count == 0)
                    continue;
                SetupExistingRelation existing = new SetupExistingRelation { Name = pair.Key, IsAxis = relation.ISAXIS, Everywhere = OpenKneeboardReserved.Claims(relation) };
                Dictionary<string, int> votes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                foreach (RelationItem node in relation.NODES.Where(n => n != null && !string.IsNullOrWhiteSpace(n.ID)))
                {
                    string game = string.IsNullOrWhiteSpace(node.Game) ? "DCS" : node.Game;
                    List<string> planes = new List<string>();
                    if (EngineAutoGroup.IsDcs(game))
                    {
                        foreach (KeyValuePair<string, bool> plane in (node.AIRCRAFT ?? new Dictionary<string, bool>()))
                        {
                            if (plane.Value)
                                planes.Add(plane.Key);
                            else
                                request.Disabled.Add(SetupPlanner.CommandKey("DCS", node.ID, plane.Key));
                        }
                        game = "DCS";
                    }
                    else
                    {
                        planes.Add(game);
                    }
                    foreach (string plane in planes)
                    {
                        existing.Nodes.Add(new SetupNode { Game = game, Action = node.ID, Aircraft = plane });
                        List<string> slots;
                        if (slotsOf.TryGetValue(SetupPlanner.CommandKey(game, node.ID, plane), out slots))
                        {
                            foreach (string slot in slots)
                                votes[slot] = (votes.ContainsKey(slot) ? votes[slot] : 0) + 1;
                        }
                    }
                }
                string named;
                existing.Function = byName.TryGetValue(Regex.Replace(pair.Key, @"\s*\[[^\]]*\]$", string.Empty), out named) ? named
                    : votes.Count > 0 ? votes.OrderByDescending(v => v.Value).ThenBy(v => v.Key, StringComparer.Ordinal).First().Key : string.Empty;
                Bind bind;
                InternalDataManagement.AllBinds.TryGetValue(pair.Key, out bind);
                string input = bind == null ? string.Empty : relation.ISAXIS ? bind.JAxis : bind.JButton;
                if (bind != null && !string.IsNullOrWhiteSpace(bind.Joystick) && !string.IsNullOrWhiteSpace(input))
                {
                    existing.Device = MapDevice(bind.Joystick, devices);
                    existing.Input = input.Trim();
                    Modifier modifier = bind.AllReformers != null && bind.AllReformers.Count > 0 ? Modifier.ReformerToMod(bind.AllReformers[0]) : null;
                    existing.Modifier = modifier == null ? string.Empty : modifier.name ?? string.Empty;
                    existing.OnSetup = binding.Contains(existing.Device);
                    existing.Missing = IsMissingDevice(existing.Device, devices);
                }
                request.Existing.Add(existing);
            }
            Dictionary<string, int> modifierUses = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (Bind bind in InternalDataManagement.AllBinds.Values.Where(b => b != null && b.AllReformers != null))
            {
                foreach (string reformer in bind.AllReformers)
                {
                    Modifier parsed = Modifier.ReformerToMod(reformer);
                    if (parsed != null)
                        modifierUses[parsed.name ?? string.Empty] = (modifierUses.ContainsKey(parsed.name ?? string.Empty) ? modifierUses[parsed.name ?? string.Empty] : 0) + 1;
                }
            }
            foreach (Modifier modifier in InternalDataManagement.AllModifiers.Values.Where(m => m != null && !string.IsNullOrWhiteSpace(m.device)))
            {
                request.ExistingModifiers.Add(new SetupModifierChoice
                {
                    Name = modifier.name ?? string.Empty,
                    Device = MapDevice(modifier.device, devices),
                    Input = modifier.key ?? string.Empty,
                    Uses = modifierUses.ContainsKey(modifier.name ?? string.Empty) ? modifierUses[modifier.name ?? string.Empty] : 0
                });
            }

            // The cockpit database: files the caller passes (engine cockpits get ... --json) first, then DB\Cockpits\*.json.
            if (cockpitFiles != null && cockpitFiles.Count > 0)
            {
                CockpitPositionTable cockpits = new CockpitPositionTable();
                foreach (string file in cockpitFiles)
                {
                    if (!File.Exists(file))
                    {
                        request.Warnings.Add("Cockpit entry not found: " + file);
                        continue;
                    }
                    cockpits.AddJson(File.ReadAllText(file, Encoding.UTF8), Path.GetFileNameWithoutExtension(file), request.Warnings);
                }
                // The cockpit database itself (docs/cockpits.md): every game aircraft a variant names, unless a file above
                // already gave it.
                cockpits.AddCatalog(Program.LoadCockpitCatalog(), "DB\\Cockpits");
                cockpits.AddEquivalenceFile(FunctionsFolder(), request.Warnings);
                request.Cockpits = cockpits;
            }
            else
            {
                request.Cockpits = catalog.Cockpits;
            }
            request.Warnings.AddRange(catalog.Warnings.Where(w => w.StartsWith("Not in the local DCS database", StringComparison.Ordinal)));
            // New or unused aircraft follow the layout of the user's most used aircraft of their class (usage ranking).
            Program.AddUsageStyleRules(request);
            return request;
        }

        // The function knowledge map (EngineFunctionMap, as Auto Group uses it): the actions, aircraft and games the
        // catalog rows do not list join the slot the catalog uses most for their function (War Thunder, MSFS, X-Plane ...).
        internal static void AddMapCommands(SetupRequest request, HashSet<string> games)
        {
            EngineAutoGroupResult scratch = new EngineAutoGroupResult();
            Dictionary<string, EngineAutoGroup.Slot> slots;
            Dictionary<string, EngineAutoGroup.Aircraft> aircraft;
            List<EngineAutoGroup.Row> rows;
            if (!EngineAutoGroup.TryLoadCatalog(FunctionsFolder(), scratch, out slots, out aircraft, out rows))
                return;
            List<EngineAutoGroup.Row> usable = request.Commands.Select(c => new EngineAutoGroup.Row { Game = c.Game, Plane = c.Aircraft, Slot = c.Function, Action = c.Action, Status = c.Status }).ToList();
            int before = usable.Count;
            try
            {
                EngineAutoGroup.AddMapRows(slots, aircraft, usable, scratch);
            }
            catch (Exception ex)
            {
                request.Warnings.Add("The function map could not be used: " + WriteProblems.Text(ex));
                return;
            }
            int added = 0;
            foreach (EngineAutoGroup.Row row in usable.Skip(before))
            {
                string game = EngineAutoGroup.IsDcs(row.Game) ? "DCS" : row.Game;
                SetupFunction function;
                if (!games.Contains(game) || !request.Functions.TryGetValue(row.Slot, out function))
                    continue;
                if (!request.Aircraft.ContainsKey(row.Plane))
                {
                    EngineAutoGroup.Aircraft plane;
                    if (!aircraft.TryGetValue(row.Plane, out plane))
                        continue;
                    request.Aircraft[row.Plane] = new SetupAircraft { Key = row.Plane, Game = game, Type = plane.Type, Era = plane.Era, VariantOf = plane.VariantOf };
                }
                request.Commands.Add(new SetupCommand { Game = game, Aircraft = row.Plane, Function = row.Slot, Action = row.Action, Status = "map" });
                added++;
            }
            // The map's own warnings (game lists of other games not on this PC) are not the plan's business.
            if (added > 0)
                request.Notes.Add("Function map: " + added.ToString(CultureInfo.InvariantCulture) + " more actions the catalog does not list.");
        }

        // IL-2 takes a key or a joystick button on its plane-control axes too (its own default binds the key "/" to
        // rpc_wheel_brakes): the wheel brake button may use that axis command (the export writes joyN_bM on it).
        // "same-button" (0, the same function on the same button in every aircraft), "real-aircraft" (1, where the real
        // aircraft has it) or a position 0..1 / 0..100 %.
        // The open profile's head-tracking answer (Pr0file.HeadTracking): "yes", "no" or empty (not asked).
        internal static string ProfileHeadTrackingAnswer()
        {
            string value = (InternalDataManagement.HeadTracking ?? string.Empty).Trim().ToLowerInvariant();
            return value == "yes" || value == "no" ? value : string.Empty;
        }

        // With head tracking or VR no relation for looking around (snap views, look axes) is made or suggested in the sims
        // that support it (the recenter stays): Auto Group and the suggestions ask this.
        internal static bool SkipForHeadTracking(string function, string game)
        {
            return ProfileHeadTrackingAnswer() == "yes" && SetupPlanner.HeadTrackingLook.IsMatch(function ?? string.Empty) && SetupPlanner.HeadTrackingGame(game);
        }

        // yes / no (true / false, on / off, 1 / 0) for --head-tracking.
        internal static bool TryHeadTracking(string text, out bool value)
        {
            switch ((text ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "yes": case "true": case "on": case "1": case "planned":
                    value = true;
                    return true;
                case "no": case "false": case "off": case "0":
                    value = false;
                    return true;
                default:
                    value = false;
                    return false;
            }
        }

        internal static bool TryPlacement(string text, out double value)
        {
            value = 0.5;
            string t = (text ?? string.Empty).Trim().ToLowerInvariant();
            if (t == "same-button" || t == "same" || t == "function")
            {
                value = 0;
                return true;
            }
            if (t == "real-aircraft" || t == "real" || t == "cockpit")
            {
                value = 1;
                return true;
            }
            double parsed;
            if (!double.TryParse(t.TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out parsed) || parsed < 0 || parsed > 100)
                return false;
            value = parsed > 1 || t.EndsWith("%", StringComparison.Ordinal) ? parsed / 100.0 : parsed;
            return true;
        }

        internal static bool KeyOnAxisCommand(string game, string action, SetupFunction function)
        {
            return function != null && !function.IsAxis && string.Equals(function.Id, "wheelbrakes_button", StringComparison.OrdinalIgnoreCase) &&
                   (string.Equals(game, "IL2Game", StringComparison.OrdinalIgnoreCase) || string.Equals(game, "IL2Korea", StringComparison.OrdinalIgnoreCase)) &&
                   string.Equals(action, "rpc_wheel_brakes", StringComparison.OrdinalIgnoreCase);
        }

        internal static string FunctionsFolder()
        {
            return EngineNlGroup.FunctionsFolder();
        }

        // A device named in the profile -> the device of the setup: same name, else the only one with that product name.
        // (fix 2.7.6, walkthrough 3) A bind on a device that is neither connected nor part of this setup (the Warthog throttle
        // left at home) places nothing: the bind stays, its commands are planned again on the connected hardware.
        public static bool IsMissingDevice(string device, List<SetupDevice> devices)
        {
            return !string.IsNullOrWhiteSpace(device) && !SetupKeyboard.IsKeyboard(device) &&
                   !devices.Any(d => d.Device == device && (d.Connected || SetupRoles.Binds(d.Role)));
        }

        private static string MapDevice(string profileDevice, List<SetupDevice> devices)
        {
            if (string.IsNullOrWhiteSpace(profileDevice) || devices.Any(d => d.Device == profileDevice))
                return profileDevice ?? string.Empty;
            string product = Product(profileDevice);
            List<SetupDevice> same = devices.Where(d => Product(d.Device) == product).ToList();
            return same.Count == 1 ? same[0].Device : profileDevice;
        }

        // The aircraft the user can put in the priority list: the chosen games' aircraft the local database has.
        public static List<SetupAircraft> Aircraft(List<string> games, List<string> warnings)
        {
            Dictionary<string, SetupFunction> functions;
            Dictionary<string, SetupAircraft> aircraft;
            List<SetupCommand> commands;
            if (!SetupCatalog.Load(FunctionsFolder(), warnings, out functions, out aircraft, out commands))
                return new List<SetupAircraft>();
            Dictionary<string, HashSet<string>> dbIds = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> withCommands = new HashSet<string>(commands.Select(c => c.Aircraft), StringComparer.OrdinalIgnoreCase);
            // A module newer than the catalog whose commands match by their titles is in the list too.
            foreach (EngineCatalogFallback.Derived derived in FallbackRows(functions, commands, warnings))
            {
                EnsureFallbackAircraft(aircraft, derived);
                withCommands.Add(derived.Plane);
            }
            return SetupCatalog.AircraftOf(aircraft, games, a => withCommands.Contains(a.Key) && (!EngineAutoGroup.IsDcs(a.Game) || EngineAutoGroup.DatabaseIds(dbIds, a.Key).Count > 0));
        }

        // The catalog rows of aircraft and game versions newer than the catalog (EngineCatalogFallback).
        internal static List<EngineCatalogFallback.Derived> FallbackRows(Dictionary<string, SetupFunction> functions, List<SetupCommand> commands, List<string> warnings)
        {
            try
            {
                return EngineCatalogFallback.Rows(FunctionsFolder(), commands.Select(c => new EngineCatalogFallback.CatalogRow { Game = c.Game, Plane = c.Aircraft, Slot = c.Function, Action = c.Action, Status = c.Status }).ToList(), s =>
                {
                    SetupFunction function;
                    return functions.TryGetValue(s, out function) ? function.IsAxis : (bool?)null;
                }, warnings);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException || ex is ArgumentException)
            {
                warnings.Add("Newer aircraft could not be matched by their titles: " + ex.Message);
                return new List<EngineCatalogFallback.Derived>();
            }
        }

        // A new aircraft gets the type, era and role of the aircraft its titles come from.
        private static void EnsureFallbackAircraft(Dictionary<string, SetupAircraft> aircraft, EngineCatalogFallback.Derived derived)
        {
            if (aircraft.ContainsKey(derived.Plane))
                return;
            SetupAircraft from;
            aircraft.TryGetValue(derived.FromPlane, out from);
            aircraft[derived.Plane] = new SetupAircraft
            {
                Key = derived.Plane, Game = derived.Game, Type = from != null ? from.Type : "fixed_wing", Era = from != null ? from.Era : string.Empty, Role = from != null ? from.Role : string.Empty
            };
        }

        // The commands of newer aircraft and game versions join the plan's commands with the hotas side, frequency and
        // control of the catalog row they follow.
        private static void AddFallbackCommands(Dictionary<string, SetupFunction> functions, Dictionary<string, SetupAircraft> aircraft, List<SetupCommand> all, CatalogPart part,
            HashSet<string> games, Func<string, string, bool> wanted)
        {
            List<EngineCatalogFallback.Derived> derived = FallbackRows(functions, all, part.Warnings);
            if (derived.Count == 0)
                return;
            Dictionary<string, SetupCommand> source = new Dictionary<string, SetupCommand>(StringComparer.OrdinalIgnoreCase);
            foreach (SetupCommand command in all)
            {
                string key = command.Aircraft + "|" + command.Function + "|" + command.Action;
                if (!source.ContainsKey(key))
                    source[key] = command;
            }
            HashSet<string> have = new HashSet<string>(part.Commands.Select(c => c.Aircraft + "|" + c.Function + "|" + c.Action), StringComparer.OrdinalIgnoreCase);
            HashSet<string> planes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int added = 0;
            foreach (EngineCatalogFallback.Derived d in derived)
            {
                if (!games.Contains(d.Game) || !functions.ContainsKey(d.Slot) || !wanted(d.Game, d.Plane) || !have.Add(d.Plane + "|" + d.Slot + "|" + d.Action))
                    continue;
                EnsureFallbackAircraft(aircraft, d);
                SetupCommand from;
                source.TryGetValue(d.FromPlane + "|" + d.Slot + "|" + d.FromAction, out from);
                part.Commands.Add(new SetupCommand
                {
                    Game = d.Game, Aircraft = d.Plane, Function = d.Slot, Action = d.Action, Status = d.Status,
                    Hotas = from != null ? from.Hotas : string.Empty, Frequency = from != null ? from.Frequency : string.Empty, Control = from != null ? from.Control : string.Empty
                });
                planes.Add(d.Plane);
                added++;
            }
            if (added > 0)
                part.Notes.Add("Newer than JoyPro's catalog (" + string.Join(", ", planes.OrderBy(p => p, StringComparer.OrdinalIgnoreCase).Take(6)) +
                               "): " + added.ToString(CultureInfo.InvariantCulture) + " commands matched by their titles.");
        }

        // The plan JSON's GameTitle / GameDescription (docs/setup-wizard.md#plan-file): DCS titles from the local command
        // lists (DB\DCS\<aircraft>.html), the other games' from their action lists; the explanation from JoyPro's action
        // texts (DB\Functions\ActionTexts) where the catalog has none.
        public static void FillGameTexts(SetupPlan plan)
        {
            Dictionary<string, Dictionary<string, string>> dcs = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            foreach (SetupPlanItem item in plan.Relations.SelectMany(r => r.Items).Concat(plan.NotPlaced.SelectMany(n => n.Items)))
            {
                string aircraft = item.Seat.Length > 0 ? item.Seat : item.Plane;
                if (item.GameTitle.Length == 0 && EngineAutoGroup.IsDcs(item.Game))
                {
                    Dictionary<string, string> titles;
                    if (!dcs.TryGetValue(aircraft, out titles))
                    {
                        dcs[aircraft] = titles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        try
                        {
                            string file = GameDataPaths.DbFile("DCS", aircraft + ".html");
                            if (File.Exists(file))
                            {
                                foreach (DCSInput input in InternalDataManagement.ParseDcsHtmlInputs(file, aircraft))
                                {
                                    if (input != null && !string.IsNullOrWhiteSpace(input.ID) && !titles.ContainsKey(input.ID))
                                        titles[input.ID] = (input.Title ?? string.Empty).Trim();
                                }
                            }
                        }
                        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                        {
                        }
                    }
                    string title;
                    if (titles.TryGetValue(item.Action, out title))
                        item.GameTitle = title;
                }
                if (!EngineAutoGroup.IsDcs(item.Game))
                {
                    ActionTexts.Entry entry = EngineActionTexts.Find(item.Game, item.Action);
                    if (entry != null)
                    {
                        if (item.GameTitle.Length == 0 && entry.Name.Length > 0)
                            item.GameTitle = entry.Name;
                        if (entry.Explanation.Length > 0)
                            item.GameDescription = entry.Explanation;
                    }
                }
            }
        }

        // The profile's binds on the connected devices as a plan (the layout preview after the setup): every bound relation
        // on a device JoyPro knows, with the function name the catalog gives its commands.
        public static SetupPlan ProfilePlan(List<string> warnings, DeviceChoices choices = null)
        {
            choices = choices ?? new DeviceChoices();
            List<SetupInput> inputs;
            List<SetupDevice> devices = Devices(choices, warnings, out inputs);
            SetupOptions options = new SetupOptions { ExistingOnly = true };
            SetupRequest request = Request(devices, inputs, options, null, warnings);
            SetupPlan plan = new SetupPlan { Devices = devices, Inputs = inputs };
            foreach (SetupModifierChoice modifier in request.ExistingModifiers.Where(m => devices.Any(d => d.Device == m.Device)))
            {
                SetupInput input = inputs.FirstOrDefault(i => i.Device == modifier.Device && string.Equals(i.Input, modifier.Input, StringComparison.OrdinalIgnoreCase));
                plan.Modifiers.Add(new SetupPlanModifier { Name = modifier.Name, Device = modifier.Device, Input = modifier.Input, Control = input != null ? input.Control : string.Empty, Existing = true });
            }
            foreach (SetupExistingRelation existing in request.Existing.Where(e => e.OnSetup && e.Device.Length > 0 && e.Input.Length > 0))
            {
                SetupInput input = inputs.FirstOrDefault(i => i.Device == existing.Device && string.Equals(i.Input, existing.Input, StringComparison.OrdinalIgnoreCase));
                SetupFunction function;
                string name = existing.Function.Length > 0 && request.Functions.TryGetValue(existing.Function, out function) && function.Name.Length > 0 ? function.Name : existing.Name;
                plan.Relations.Add(new SetupPlanRelation
                {
                    Name = existing.Name, Function = existing.Function, FunctionName = name, IsAxis = existing.IsAxis, Existing = true, Kept = true,
                    Nodes = existing.Nodes, Aircraft = existing.Nodes.Select(n => n.Aircraft).Where(a => a.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                    Device = existing.Device, Input = existing.Input, Control = input != null ? input.Control : string.Empty, Label = input != null ? input.Label : string.Empty,
                    Modifier = existing.Modifier, Reason = "your bind"
                });
            }
            // (2.7.7) the aircraft flown with another grip: their pictures and tables show it
            EngineSetupPerGrip.AddAircraftGrips(plan, choices, request.Existing.SelectMany(e => e.Nodes)
                .Where(n => n.Aircraft.Length > 0 && !(request.Aircraft.ContainsKey(n.Aircraft) && request.Aircraft[n.Aircraft].SharedLayer))
                .Select(n => new KeyValuePair<string, string>(EngineAutoGroup.IsDcs(n.Game) ? "DCS" : n.Game, n.Aircraft)), warnings);
            return plan;
        }

        // ---- apply ----

        internal sealed class ApplyResult
        {
            public int Created;
            public int Extended;
            public int Bound;
            public int NodesAdded;
            public int ModifiersAdded;
            public List<string> Skipped = new List<string>();
            public List<string> Problems = new List<string>();
        }

        // The function catalog's own rows (DB/Functions, not the map's guesses and not substitutes): plane|action|slot.
        private static HashSet<string> catalogRows;
        private static readonly object CatalogRowsSync = new object();

        internal static bool CatalogFiles(string plane, string action, string function)
        {
            if (string.IsNullOrEmpty(plane) || string.IsNullOrEmpty(action) || string.IsNullOrEmpty(function))
                return false;
            lock (CatalogRowsSync)
            {
                if (catalogRows == null)
                {
                    HashSet<string> rows = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    Dictionary<string, SetupFunction> functions;
                    Dictionary<string, SetupAircraft> aircraft;
                    List<SetupCommand> commands;
                    if (SetupCatalog.Load(FunctionsFolder(), new List<string>(), out functions, out aircraft, out commands))
                    {
                        foreach (SetupCommand command in commands.Where(c => !string.Equals(c.Status, "substitute", StringComparison.OrdinalIgnoreCase) &&
                                                                             !string.Equals(c.Status, "map", StringComparison.OrdinalIgnoreCase)))
                            rows.Add(command.Aircraft + "|" + command.Action + "|" + command.Function);
                    }
                    catalogRows = rows;
                }
                return catalogRows.Contains(plane + "|" + action + "|" + function);
            }
        }

        public static ApplyResult Apply(SetupPlan plan, bool dryRun, bool force)
        {
            ApplyResult result = new ApplyResult();
            result.Problems.AddRange(SetupPlanEdit.Validate(plan));
            if (result.Problems.Count > 0 && !force)
                return result;

            // A command a relation of the profile already uses stays there (it would make two relations fight).
            Dictionary<string, string> used = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, Relation> pair in InternalDataManagement.AllRelations)
            {
                // (fix 2.7.6) a relation bound only to a missing device keeps its bind; the plan binds its commands again on the
                // connected hardware (the planner did the same, SetupExistingRelation.Missing)
                Bind away;
                if (plan.Devices.Count > 0 && InternalDataManagement.AllBinds.TryGetValue(pair.Key, out away) && away != null && !string.IsNullOrWhiteSpace(away.Joystick) &&
                    !string.IsNullOrWhiteSpace(pair.Value != null && pair.Value.ISAXIS ? away.JAxis : away.JButton) && IsMissingDevice(MapDevice(away.Joystick, plan.Devices), plan.Devices))
                    continue;
                foreach (RelationItem node in (pair.Value == null ? null : pair.Value.NODES) ?? new List<RelationItem>())
                {
                    if (node == null)
                        continue;
                    string game = EngineAutoGroup.IsDcs(node.Game) ? "DCS" : node.Game;
                    if (game == "DCS")
                    {
                        foreach (KeyValuePair<string, bool> plane in (node.AIRCRAFT ?? new Dictionary<string, bool>()))
                            used[SetupPlanner.CommandKey(game, node.ID, plane.Key)] = pair.Key;
                    }
                    else
                    {
                        used[SetupPlanner.CommandKey(game, node.ID, game)] = pair.Key;
                    }
                }
            }

            Dictionary<string, Modifier> modifiers = new Dictionary<string, Modifier>(StringComparer.Ordinal);
            foreach (SetupPlanModifier planned in plan.Modifiers.Where(m => plan.Placed.Any(r => !r.Kept && r.Modifier == m.Name)))
            {
                Modifier modifier;
                if (!InternalDataManagement.AllModifiers.TryGetValue(planned.Name, out modifier) || modifier == null)
                {
                    modifier = new Modifier { name = planned.Name, device = planned.Device, key = planned.Input, sw = planned.Switch };
                    if (!dryRun)
                        InternalDataManagement.AllModifiers[planned.Name] = modifier;
                    result.ModifiersAdded++;
                }
                modifiers[planned.Name] = modifier;
            }

            foreach (SetupPlanRelation planned in plan.Relations.Where(r => !r.Removed))
            {
                bool bindIt = !planned.Kept && planned.Device.Length > 0 && planned.Input.Length > 0;
                if (!bindIt && (planned.Nodes.Count == 0 || !planned.Kept))
                    continue;
                // (fix 2.7.6) A kept relation that other aircraft's commands joined takes the readable function name.
                string lookup = planned.Name;
                if (planned.Kept && planned.KeptName.Length > 0 && !InternalDataManagement.AllRelations.ContainsKey(planned.Name) &&
                    InternalDataManagement.AllRelations.ContainsKey(planned.KeptName))
                {
                    lookup = dryRun ? planned.KeptName : Program.RenameRelation(planned.KeptName, planned.Name);
                    if (!dryRun)
                        planned.Name = lookup;
                    foreach (string key in used.Where(u => string.Equals(u.Value, planned.KeptName, StringComparison.OrdinalIgnoreCase)).Select(u => u.Key).ToList())
                        used[key] = planned.Name;
                }
                Relation relation;
                bool exists = InternalDataManagement.AllRelations.TryGetValue(lookup, out relation) && relation != null;
                if (exists && relation.ISAXIS != planned.IsAxis)
                {
                    result.Skipped.Add(planned.Name + ": the profile has it as " + (relation.ISAXIS ? "an axis" : "a button") + " now");
                    continue;
                }
                if (!exists)
                {
                    if (planned.Nodes.Count == 0)
                    {
                        result.Skipped.Add(planned.Name + ": no longer in the profile");
                        continue;
                    }
                    relation = new Relation { NAME = planned.Name, ISAXIS = planned.IsAxis, Groups = new List<string> { "Setup" }, NODES = new List<RelationItem>() };
                }
                int added = 0;
                // Per DCS id: aircraft where the id means something else than in the relation's other aircraft are
                // left out (switched off in the node, one tick brings them back; EngineIdMeanings.Guard).
                HashSet<string> meaningOut = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (IGrouping<string, SetupNode> sameId in planned.Nodes.Where(n => EngineAutoGroup.IsDcs(n.Game)).GroupBy(n => n.Action, StringComparer.OrdinalIgnoreCase))
                {
                    List<string> excluded;
                    List<string> notes;
                    EngineIdMeanings.Guard("DCS", sameId.Key, sameId.Select(n => n.Aircraft), planned.Name, out excluded, out notes);
                    foreach (string plane in excluded)
                    {
                        // Review 6 B9: the function catalog itself files this aircraft's command as the relation's function
                        // (the Mi-8's cyclic FIRE button and the gunner's door gun share the id d84pnilu84 and are both
                        // trigger2ndstage): the planner placed it on purpose, the meaning check must not switch it off - it
                        // was the Mi-8 pilot's only gun bind.
                        if (CatalogFiles(plane, sameId.Key, planned.Function))
                            continue;
                        meaningOut.Add(sameId.Key + "|" + plane);
                        result.Skipped.Add(planned.Name + ": " + (notes.FirstOrDefault(n => n.StartsWith(plane + " ", StringComparison.OrdinalIgnoreCase)) ?? plane + " " + sameId.Key) + " (left out, switched off)");
                    }
                }
                foreach (SetupNode node in planned.Nodes)
                {
                    string game = EngineAutoGroup.IsDcs(node.Game) ? "DCS" : node.Game;
                    if (game == "DCS" && meaningOut.Contains(node.Action + "|" + node.Aircraft))
                    {
                        if (!dryRun && relation.AddNode(node.Action, node.Game, planned.IsAxis, node.Aircraft))
                        {
                            RelationItem off = relation.NODES.FirstOrDefault(n => n != null && string.Equals(n.ID, node.Action, StringComparison.OrdinalIgnoreCase) && EngineAutoGroup.IsDcs(n.Game ?? "DCS"));
                            if (off != null)
                                off.SetAircraftActivity(node.Aircraft, false);
                        }
                        continue;
                    }
                    string owner;
                    if (used.TryGetValue(SetupPlanner.CommandKey(game, node.Action, SetupPlanner.NodeKey(node)), out owner) && !string.Equals(owner, planned.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        result.Skipped.Add(node.Aircraft + " " + node.Action + " stays in '" + owner + "'");
                        continue;
                    }
                    if (dryRun || relation.AddNode(node.Action, node.Game, planned.IsAxis, node.Aircraft))
                        added++;
                }
                if (!exists && added == 0)
                {
                    result.Skipped.Add(planned.Name + ": every command is in another relation now");
                    continue;
                }
                result.NodesAdded += added;
                if (!exists)
                {
                    result.Created++;
                    if (!dryRun)
                        InternalDataManagement.AllRelations[relation.NAME] = relation;
                }
                else if (added > 0)
                {
                    result.Extended++;
                }
                if (!bindIt)
                    continue;
                result.Bound++;
                if (dryRun)
                    continue;
                // A relation that had a bind keeps its axis tuning (base curve, per game / aircraft tuning) on the new input.
                Bind old;
                InternalDataManagement.AllBinds.TryGetValue(relation.NAME, out old);
                Bind bind = old != null && old.Joystick != null ? old.Copy(relation) : new Bind(relation);
                bind.Joystick = planned.Device;
                bind.JoyBackup = planned.Device;
                if (old != null && !string.Equals(old.Joystick, planned.Device, StringComparison.Ordinal))
                    bind.AliasJoystick = string.Empty;
                if (planned.IsAxis)
                {
                    bind.JAxis = planned.Input;
                    bind.JButton = string.Empty;
                }
                else
                {
                    bind.JButton = planned.Input;
                    bind.JAxis = string.Empty;
                }
                Modifier modifier;
                bind.AllReformers = planned.Modifier.Length > 0 && modifiers.TryGetValue(planned.Modifier, out modifier) ? new List<string> { modifier.toReformerString() } : new List<string>();
                relation.bind = bind;
                InternalDataManagement.AllBinds[relation.NAME] = bind;
            }
            return result;
        }

        // ---- callout sheets of the plan ----

        // (2.7.7) The grip a device is flown with in an aircraft (SetupPlan.AircraftGrips), else the plan's grip / model.
        internal static string GripModelOf(SetupPlan plan, SetupDevice device, string aircraft)
        {
            SetupAircraftGrip own = OwnGripOf(plan, device, aircraft);
            if (own != null && own.Grip.Length > 0)
                return own.Grip;
            return device.Grip.Length > 0 ? device.Grip : device.ModelId;
        }

        // The device's name on a sheet for an aircraft: the grip it is flown with there.
        internal static string ShortFor(SetupPlan plan, SetupDevice device, string aircraft)
        {
            SetupAircraftGrip own = OwnGripOf(plan, device, aircraft);
            return own != null && own.Model.Length > 0 ? SetupRoles.Short(new SetupDevice { Device = device.Device, Model = own.Model }) : SetupRoles.Short(device);
        }

        private static SetupAircraftGrip OwnGripOf(SetupPlan plan, SetupDevice device, string aircraft)
        {
            if (string.IsNullOrEmpty(aircraft) || plan.AircraftGrips == null)
                return null;
            return plan.AircraftGrips.FirstOrDefault(g => g.Device == device.Device && g.Aircraft.Any(a => string.Equals(a, aircraft, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(AircraftGrouping.PlaneOf("DCS", a), aircraft, StringComparison.OrdinalIgnoreCase)));
        }

        // A relation is on the picture of a device for an aircraft (all aircraft: those flown with the plan's grip; the
        // aircraft of another grip have pictures of their own).
        internal static bool ShownOnGrip(SetupPlan plan, SetupDevice device, SetupPlanRelation relation, string aircraft)
        {
            if (!string.IsNullOrEmpty(aircraft))
                return relation.Aircraft.Contains(aircraft, StringComparer.OrdinalIgnoreCase) ||
                       relation.Aircraft.Any(a => string.Equals(AircraftGrouping.PlaneOf("DCS", a), aircraft, StringComparison.OrdinalIgnoreCase));
            List<SetupAircraftGrip> others = (plan.AircraftGrips ?? new List<SetupAircraftGrip>()).Where(g => g.Device == device.Device).ToList();
            return others.Count == 0 || relation.Aircraft.Count == 0 || !relation.Aircraft.All(a => others.Any(g => g.Aircraft.Contains(a, StringComparer.OrdinalIgnoreCase)));
        }

        public static List<KeyValuePair<string, string>> Render(SetupPlan plan, string outDir, string aircraft, bool light, int width, List<string> warnings)
        {
            return Render(plan, outDir, aircraft, light, width, warnings, null, null);
        }

        // spots (setup render --spots, the wizard's review): per device its picture alone (<n>-<device>.spots.png, on the
        // picture's background, up to twice the sheet's size, 2400 pixels wide at most) and a numbered spot per control group that has a function
        // (numbered top to bottom, left to right; X / Y from 0 to 1 on the picture), so the app shows the device with
        // readable numbers next to its list of what goes where (a whole sheet squeezed into a window cannot be read).
        // captions (file -> "<device>\t<aircraft>"): what each picture shows, in words (the PDF's contents page).
        public static List<KeyValuePair<string, string>> Render(SetupPlan plan, string outDir, string aircraft, bool light, int width, List<string> warnings,
                                                                Dictionary<string, Dictionary<string, object>> spots, Dictionary<string, string> captions = null,
                                                                Dictionary<string, string> photos = null, Dictionary<string, string> photoKeys = null)
        {
            List<KeyValuePair<string, string>> files = new List<KeyValuePair<string, string>>();
            Directory.CreateDirectory(outDir);
            DeviceCatalog catalog = Program.LoadReferenceCatalog();
            int index = 0;
            foreach (SetupDevice device in plan.Devices.Where(d => SetupRoles.Binds(d.Role)))
            {
                index++;
                string modelId = GripModelOf(plan, device, aircraft);
                RefDevice model = modelId.Length > 0 ? catalog.Find(modelId) : null;
                if (model == null)
                {
                    warnings.Add(ShortFor(plan, device, aircraft) + ": no drawing (not in the device catalog); see the table.");
                    continue;
                }
                List<SetupPlanRelation> mine = plan.Placed.Where(r => r.Device == device.Device && ShownOnGrip(plan, device, r, aircraft)).ToList();
                Func<string, bool, string> text = (input, withModifier) =>
                {
                    List<string> labels = mine.Where(r => string.Equals(r.Input, input, StringComparison.OrdinalIgnoreCase) && (r.Modifier.Length > 0) == withModifier)
                        .OrderBy(r => r.Modifier, StringComparer.Ordinal).ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
                        .Select(r => (withModifier && plan.Modifiers.Count > 1 ? ShortModifier(plan, r.Modifier) + ": " : string.Empty) +
                                     (string.IsNullOrEmpty(aircraft) || r.FunctionName.Length == 0 ? r.Name : r.FunctionName))
                        .Distinct().ToList();
                    return string.Join(" / ", labels);
                };
                string name = ShortFor(plan, device, aircraft);
                string stem = index.ToString("D2", CultureInfo.InvariantCulture) + " " + FileName(name, 60);
                RenderSheet(plan, device, model, modelId, name, stem, aircraft, outDir, light, width, warnings, text, spots, captions, photos, photoKeys, catalog, files);
                // (2.7.10) A grip on a base with switches and knobs of its own (an Orion 2 throttle base): the base gets a
                // sheet of its own from its own picture and spots, next to the grip's.
                RefDevice baseModel = catalog.SheetBaseOf(model);
                if (baseModel != null)
                {
                    string baseName = SetupRoles.Short(new SetupDevice { Device = device.Device, Model = baseModel.Name });
                    RenderSheet(plan, device, baseModel, baseModel.Id, baseName, index.ToString("D2", CultureInfo.InvariantCulture) + "b " + FileName(baseName, 60),
                                aircraft, outDir, light, width, warnings, text, spots, captions, OnlyModel(photos, baseModel.Id), OnlyModel(photoKeys, baseModel.Id), catalog, files);
                }
            }
            return files;
        }

        // One sheet of a device of the plan: the grip's (model = the grip it is flown with) or its base's (2.7.10).
        private static void RenderSheet(SetupPlan plan, SetupDevice device, RefDevice model, string modelId, string name, string stem, string aircraft, string outDir,
                                        bool light, int width, List<string> warnings, Func<string, bool, string> text, Dictionary<string, Dictionary<string, object>> spots,
                                        Dictionary<string, string> captions, Dictionary<string, string> photos, Dictionary<string, string> photoKeys, DeviceCatalog catalog,
                                        List<KeyValuePair<string, string>> files)
        {
            Bitmap picture = null;
            Bitmap inset = null;
            try
            {
                // JoyPro's line drawing of the model with its shipped sheet when there is one, else its schematic.
                DeviceLayoutSet set = Program.LineArtSetOf(model.Id);
                CalloutSheet sheet = set != null ? set.Callouts : null;
                if (sheet == null)
                {
                    DeviceSchematic drawing = SchematicBuilder.ForSheet(model, catalog);
                    set = new DeviceLayoutSet { Model = model.Id, PhotoKind = "drawing" };
                    foreach (SchematicMarker marker in drawing.Markers)
                        set.Markers[marker.Id] = new[] { marker.X, marker.Y };
                    sheet = CalloutLayouter.Arrange(drawing, set.Markers, drawing.Width, drawing.Height, null);
                }
                sheet.Modifier = plan.Modifiers.Count == 1 ? plan.Modifiers[0].Name : plan.Modifiers.Count > 1 ? "Modifiers" : string.Empty;
                // (2.7.7) The user shows the maker's photo (or an own picture) of this device: the tables stay - on
                // the photo where JoyPro knows the controls' spots on it, else beside it with a numbered drawing.
                string photoFile = PhotoOf(photos, device, modelId);
                string photoKey = PhotoOf(photoKeys, device, modelId, false);
                string pictureOverride = null;
                if (photoFile != null)
                {
                    DeviceLayoutSet onPhoto;
                    CalloutSheet photoSheet = PhotoSheet(model, catalog, photoFile, photoKey, sheet, set, !light, warnings, out onPhoto, out inset);
                    if (photoSheet != null)
                    {
                        photoSheet.Modifier = sheet.Modifier;
                        sheet = photoSheet;
                        set = onPhoto;
                        pictureOverride = photoFile;
                    }
                }
                picture = EngineCalloutRenderer.LoadPicture(set, sheet, pictureOverride, !light, warnings);
                CalloutRenderOptions options = new CalloutRenderOptions
                {
                    Dark = !light,
                    PrintWidth = Math.Max(0, Math.Min(6000, width)),
                    // The footer names the plan's games ("GAME: IL-2 Sturmovik: Great Battles"), never "Setup plan".
                    // (and the aircraft by its name: "F-16C Block 50/52", never the folder id "F-16C_50")
                    Game = string.IsNullOrEmpty(aircraft) ? PlanGameNames(plan) : EngineLayoutRenderer.HeaderGame(GameOf(plan, aircraft)),
                    Plane = string.IsNullOrEmpty(aircraft) ? "All aircraft" : EngineLayoutRenderer.HeaderPlane(GameOf(plan, aircraft), aircraft),
                    Device = name + " - " + SetupRoles.Title(device.Role),
                    Inset = inset
                };
                EngineCalloutRenderer.ApplyStyle(options, set);
                // (2.7.6) The file names a person reads: the device and the aircraft by their names ("F-16C Block 50-52",
                // never "F-16C_50" or "Mi-24P_pilot").
                string file = Path.Combine(outDir, stem + (string.IsNullOrEmpty(aircraft) ? string.Empty : " - " + FileName(options.Plane, 50)) + ".png");
                if (captions != null)
                    captions[file] = name + "\t" + options.Plane;
                using (Bitmap rendered = EngineCalloutRenderer.Render(sheet, picture, text, options))
                    rendered.Save(JoyPro.Engine.TestSandbox.EnsureWritable(file, "Image save"), ImageFormat.Png);
                files.Add(new KeyValuePair<string, string>(device.Device, file));
                if (spots != null)
                {
                    Dictionary<string, object> numbered = SpotsOf(set, sheet, text, Path.ChangeExtension(file, null) + ".spots.png", light, warnings, pictureOverride);
                    if (numbered != null)
                        spots[file] = numbered;
                }
            }
            catch (Exception ex)
            {
                warnings.Add(name + ": the sheet could not be drawn: " + WriteProblems.Text(ex));
            }
            finally
            {
                if (picture != null)
                    picture.Dispose();
                if (inset != null)
                    inset.Dispose();
            }
        }

        // The photos given for one catalog model only (a base's sheet never shows the photo given for its device's grip).
        private static Dictionary<string, string> OnlyModel(Dictionary<string, string> given, string modelId)
        {
            if (given == null)
                return null;
            string value;
            Dictionary<string, string> only = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (given.TryGetValue(modelId, out value))
                only[modelId] = value;
            return only;
        }

        // The photo file given for a device (--photo "<device or catalog id>=<file>"); null when none or missing.
        private static string PhotoOf(Dictionary<string, string> photos, SetupDevice device, string modelId, bool isFile = true)
        {
            if (photos == null || photos.Count == 0)
                return null;
            string file;
            if (!photos.TryGetValue(device.Device, out file) && !photos.TryGetValue(Product(device.Device), out file) &&
                !photos.TryGetValue(DisplayName(device.Device), out file) && !photos.TryGetValue(modelId, out file))
                return null;
            return string.IsNullOrWhiteSpace(file) ? null : !isFile || File.Exists(file) ? file : null;
        }

        // The sheet of a model on a photo: JoyPro's shipped positions for exactly this photo (DB\DeviceLayouts, by its
        // SHA-256, or the key the app knows the photo by: the maker's server may send the same picture re-encoded) with the
        // tables and lines on it; else the drawing's tables beside the photo with the numbered drawing as the inset
        // (CalloutBeside). Null when the photo cannot be read.
        internal static CalloutSheet PhotoSheet(RefDevice model, DeviceCatalog catalog, string photoFile, string photoKey, CalloutSheet drawingSheet, DeviceLayoutSet drawingSet, bool dark,
                                               List<string> warnings, out DeviceLayoutSet set, out Bitmap inset)
        {
            set = null;
            inset = null;
            int photoW, photoH;
            string sha;
            try
            {
                using (Image photo = Image.FromFile(photoFile))
                {
                    photoW = photo.Width;
                    photoH = photo.Height;
                }
                using (System.Security.Cryptography.SHA256 hash = System.Security.Cryptography.SHA256.Create())
                using (FileStream stream = File.OpenRead(photoFile))
                    sha = BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", string.Empty).ToLowerInvariant();
            }
            catch (Exception ex)
            {
                warnings.Add(model.Name + ": the picture could not be read (" + ex.Message + "); JoyPro's drawing is shown.");
                return null;
            }
            string catalogFolder = DeviceCatalog.CatalogFolder(MainStructure.PROGPATH);
            // A set that reports as one device (UFC + HUD) shows on a photo of one of its parts with that part's spots.
            HashSet<string> ids = new HashSet<string>(new[] { model.Id }.Concat(model.Combines), StringComparer.OrdinalIgnoreCase);
            DeviceLayoutSet curated = DeviceLayoutSet.LoadFolder(DevicePhotoDb.LayoutFolderOf(catalogFolder), null)
                .Where(s => ids.Contains(s.Model) && s.PhotoKind != "lineart" && s.Markers.Count > 0 &&
                            (string.Equals(s.PhotoSha256, sha, StringComparison.OrdinalIgnoreCase) || (!string.IsNullOrEmpty(photoKey) && string.Equals(s.PhotoSha256, photoKey, StringComparison.OrdinalIgnoreCase))))
                .FirstOrDefault();
            if (curated != null)
            {
                set = DeviceLayoutSet.Parse(curated.ToJson(false), curated.File);
                if (!string.Equals(set.Model, model.Id, StringComparison.OrdinalIgnoreCase))
                {
                    set.Model = model.Id;
                    set.Callouts = null;
                }
                // (a shipped set with an empty sheet: arranged here)
                DeviceSchematic schematic = SchematicBuilder.ForSheet(model, catalog);
                if (set.Callouts == null || set.Callouts.Tables.Count == 0)
                    set.Callouts = CalloutLayouter.Arrange(schematic, set.Markers, photoW, photoH, null);
                else
                {
                    // (2.7.10) the base's own buttons are on the base's sheet; a hat's real name ("TMS hat")
                    CalloutLayouter.DropBaseTables(set.Callouts, model, catalog);
                    CalloutLayouter.NameGenericTitles(set.Callouts, schematic);
                }
                return set.Callouts.Clone();
            }
            CalloutSheet beside = CalloutBeside.Arrange(drawingSheet, photoW, photoH);
            inset = EngineCalloutRenderer.LoadPicture(drawingSet, drawingSheet, null, dark, warnings);
            set = new DeviceLayoutSet { Model = model.Id, PhotoKind = "user", PhotoSha256 = sha };
            return beside;
        }

        private static Dictionary<string, object> SpotsOf(DeviceLayoutSet set, CalloutSheet sheet, Func<string, bool, string> text, string file, bool light, List<string> warnings,
                                                          string pictureOverride = null)
        {
            if (sheet.PictureWidth < 1 || sheet.PictureHeight < 1)
                return null;
            // The control groups with a function, at the spot their line starts on the picture.
            var bound = sheet.Tables
                .Select(t => new
                {
                    Table = t,
                    Inputs = t.Rows.Select(r => r.Input).Where(i => !string.IsNullOrEmpty(i) && (text(i, false).Length > 0 || text(i, true).Length > 0))
                        .Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                    Line = sheet.Lines.FirstOrDefault(l => l.Table == t.Id && l.Points.Count > 0)
                })
                .Where(x => x.Inputs.Count > 0 && x.Line != null)
                .Select(x => new
                {
                    x.Table,
                    x.Inputs,
                    X = Math.Max(0, Math.Min(1, (x.Line.Points[0][0] - sheet.PictureX) / sheet.PictureWidth)),
                    Y = Math.Max(0, Math.Min(1, (x.Line.Points[0][1] - sheet.PictureY) / sheet.PictureHeight))
                })
                .ToList();
            if (bound.Count == 0)
                return null;
            // Reading order: bands of an eighth of the picture's height, left to right in a band.
            bound = bound.OrderBy(b => Math.Floor(b.Y * 8)).ThenBy(b => b.X).ThenBy(b => b.Y).ToList();
            CalloutSheet big = sheet.Clone();
            double factor = Math.Max(1, Math.Min(2, 2400 / sheet.PictureWidth));
            big.PictureWidth *= factor;
            big.PictureHeight *= factor;
            using (Bitmap picture = EngineCalloutRenderer.LoadPicture(set, big, pictureOverride, !light, warnings))
            {
                if (picture == null)
                    return null;
                int w = (int)Math.Round(big.PictureWidth), h = (int)Math.Round(big.PictureHeight);
                using (Bitmap output = new Bitmap(w, h, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(output))
                    {
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                        g.Clear(EngineCalloutRenderer.PictureBackOf(!light));
                        g.DrawImage(picture, new Rectangle(0, 0, w, h));
                    }
                    output.Save(JoyPro.Engine.TestSandbox.EnsureWritable(file, "Image save"), ImageFormat.Png);
                }
            }
            int number = 0;
            return new Dictionary<string, object>
            {
                { "Picture", file },
                { "Aspect", sheet.PictureWidth / sheet.PictureHeight },
                { "Spots", bound.Select(b => (object)new Dictionary<string, object>
                    {
                        { "Number", ++number }, { "Title", b.Table.Title }, { "X", Math.Round(b.X, 4) }, { "Y", Math.Round(b.Y, 4) },
                        { "Inputs", b.Inputs.Cast<object>().ToList() }
                    }).ToList() }
            };
        }

        // The layout window's live view (docs/setup-wizard.md#layout-window): per device of the plan the drawing alone
        // (<n>-<device>.picture.png), its callout sheet (<n>-<device>.sheet.json, CalloutSheet format) and what each row
        // shows for the aircraft (input -> texts of the main and the modifier column). The GUI draws the sheet itself
        // (CalloutSheetCanvas), so the row of a pressed input can light up.
        public static List<Dictionary<string, object>> LiveData(SetupPlan plan, string outDir, string aircraft, bool light, List<string> warnings)
        {
            List<Dictionary<string, object>> list = new List<Dictionary<string, object>>();
            Directory.CreateDirectory(outDir);
            DeviceCatalog catalog = Program.LoadReferenceCatalog();
            int index = 0;
            foreach (SetupDevice device in plan.Devices.Where(d => SetupRoles.Binds(d.Role)))
            {
                index++;
                string modelId = GripModelOf(plan, device, aircraft);
                RefDevice model = modelId.Length > 0 ? catalog.Find(modelId) : null;
                if (model == null)
                {
                    warnings.Add(ShortFor(plan, device, aircraft) + ": no drawing (not in the device catalog).");
                    continue;
                }
                List<SetupPlanRelation> mine = plan.Placed.Where(r => r.Device == device.Device && ShownOnGrip(plan, device, r, aircraft)).ToList();
                Func<string, bool, string> text = TextOf(plan, mine, aircraft);
                string stem = Path.Combine(outDir, index.ToString("D2", CultureInfo.InvariantCulture) + "-" + Safe(ShortFor(plan, device, aircraft)));
                Dictionary<string, object> entry = LiveEntry(plan, device, model, ShortFor(plan, device, aircraft), stem, text, light, catalog, warnings);
                if (entry != null)
                    list.Add(entry);
                // (2.7.10) the base's own switches and knobs: a sheet of their own (Part "base")
                RefDevice baseModel = catalog.SheetBaseOf(model);
                if (baseModel != null)
                {
                    string baseName = SetupRoles.Short(new SetupDevice { Device = device.Device, Model = baseModel.Name });
                    entry = LiveEntry(plan, device, baseModel, baseName, stem + "-base", text, light, catalog, warnings);
                    if (entry != null)
                    {
                        entry["Part"] = "base";
                        list.Add(entry);
                    }
                }
            }
            return list;
        }

        private static Dictionary<string, object> LiveEntry(SetupPlan plan, SetupDevice device, RefDevice model, string name, string stem, Func<string, bool, string> text,
                                                           bool light, DeviceCatalog catalog, List<string> warnings)
        {
            Bitmap picture = null;
            try
            {
                DeviceLayoutSet set = Program.LineArtSetOf(model.Id);
                CalloutSheet sheet = set != null ? set.Callouts : null;
                if (sheet == null)
                {
                    DeviceSchematic drawing = SchematicBuilder.ForSheet(model, catalog);
                    set = new DeviceLayoutSet { Model = model.Id, PhotoKind = "drawing" };
                    foreach (SchematicMarker marker in drawing.Markers)
                        set.Markers[marker.Id] = new[] { marker.X, marker.Y };
                    sheet = CalloutLayouter.Arrange(drawing, set.Markers, drawing.Width, drawing.Height, null);
                }
                sheet = sheet.Clone();
                sheet.Modifier = plan.Modifiers.Count == 1 ? plan.Modifiers[0].Name : plan.Modifiers.Count > 1 ? "Modifiers" : string.Empty;
                sheet.Combos.Clear();
                picture = EngineCalloutRenderer.LoadPicture(set, sheet, null, !light, warnings);
                string pictureFile = string.Empty;
                if (picture != null)
                {
                    pictureFile = stem + ".picture.png";
                    picture.Save(JoyPro.Engine.TestSandbox.EnsureWritable(pictureFile, "Image save"), ImageFormat.Png);
                }
                string sheetFile = stem + ".sheet.json";
                File.WriteAllText(JoyPro.Engine.TestSandbox.EnsureWritable(sheetFile, "Sheet save"), sheet.ToJson(), new UTF8Encoding(false));
                Dictionary<string, object> texts = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                foreach (string input in sheet.Tables.SelectMany(t => t.Rows).Select(r => r.Input).Where(i => !string.IsNullOrEmpty(i)).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    string main = text(input, false), shifted = text(input, true);
                    if (main.Length > 0 || shifted.Length > 0)
                        texts[input] = new List<object> { main, shifted };
                }
                return new Dictionary<string, object>
                {
                    { "Device", device.Device }, { "Name", name }, { "Role", device.Role }, { "Model", model.Id },
                    { "Picture", pictureFile }, { "Sheet", sheetFile }, { "Texts", texts }
                };
            }
            catch (Exception ex)
            {
                warnings.Add(name + ": the sheet could not be made: " + WriteProblems.Text(ex));
                return null;
            }
            finally
            {
                if (picture != null)
                    picture.Dispose();
            }
        }

        // What a row shows: the functions on the input (with the modifier's short name in the modifier column when the
        // plan has several), one aircraft's function names or the relation names.
        private static Func<string, bool, string> TextOf(SetupPlan plan, List<SetupPlanRelation> mine, string aircraft)
        {
            return (input, withModifier) =>
            {
                List<string> labels = mine.Where(r => string.Equals(r.Input, input, StringComparison.OrdinalIgnoreCase) && (r.Modifier.Length > 0) == withModifier)
                    .OrderBy(r => r.Modifier, StringComparer.Ordinal).ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
                    .Select(r => (withModifier && plan.Modifiers.Count > 1 ? ShortModifier(plan, r.Modifier) + ": " : string.Empty) +
                                 (string.IsNullOrEmpty(aircraft) || r.FunctionName.Length == 0 ? r.Name : r.FunctionName))
                    .Distinct().ToList();
                return string.Join(" / ", labels);
            };
        }

        private static string GameOf(SetupPlan plan, string aircraft)
        {
            SetupQuality quality = plan.Quality.FirstOrDefault(q => string.Equals(q.Aircraft, aircraft, StringComparison.OrdinalIgnoreCase));
            return quality != null ? quality.Game : string.Empty;
        }

        // The plan's games by their names (DCS World, IL-2 Sturmovik: Great Battles ...), joined.
        private static string PlanGameNames(SetupPlan plan)
        {
            List<string> ids = plan.Games.Count > 0 ? plan.Games : plan.Quality.Select(q => q.Game).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return string.Join(", ", ids.Where(g => !string.IsNullOrWhiteSpace(g)).Select(g =>
            {
                IGameIntegration integration;
                return EngineAutoGroup.IsDcs(g) ? "DCS World" : GameRegistry.TryResolve(g, out integration) ? integration.DisplayName : g;
            }).Distinct(StringComparer.OrdinalIgnoreCase));
        }

        private static string ShortModifier(SetupPlan plan, string name)
        {
            int index = plan.Modifiers.FindIndex(m => m.Name == name);
            return index >= 0 ? "S" + (index + 1).ToString(CultureInfo.InvariantCulture) : name;
        }

        // A name as a file name: what Windows refuses becomes "-", spaces stay.
        private static string FileName(string name, int max)
        {
            string safe = Regex.Replace(name ?? string.Empty, @"[\\/:*?""<>|\x00-\x1f]+", "-");
            safe = Regex.Replace(safe, @"\s+", " ").Trim(' ', '.', '-');
            if (safe.Length > max)
                safe = safe.Substring(0, max).TrimEnd(' ', '.', '-');
            return safe.Length > 0 ? safe : "device";
        }

        private static string Safe(string name)
        {
            string safe = Regex.Replace(name ?? string.Empty, @"[^A-Za-z0-9_.-]+", "_").Trim('_');
            return safe.Length > 40 ? safe.Substring(0, 40) : safe;
        }
    }

    internal static partial class Program
    {
        // engine setup devices [--grip <device>=<grip id>]... [--role <device>=<role>]... [--add-device <catalog id>]...
        // engine setup aircraft --games <g1,g2>
        // engine setup plan --games <g1,g2> [--priorities "A>B|C>D"] [--priority "B|C"]... [--modifiers N] [--prefer-fewer|--use-all-modifiers]
        //     [--realism 0..1] [--seed N] [--replace-existing] [--phase-layers on|off|auto] [--role ...] [--grip ...] [--add-device ...] [--cockpit-file <json>]...
        //     [--out-plan <plan.json>] (also --plan-file)
        // engine setup check --plan <plan.json> [--modifiers N]
        // engine setup apply --plan <plan.json> [--dry-run] [--force]
        // engine setup render --plan <plan.json> --out-dir <folder> [--aircraft <name>] [--light] [--width <px>] [--spots] [--photo <device>=<file>]...
        private static int RunSetup(List<string> command, string outPath, bool textOutput)
        {
            string action = command.Count == 0 ? "devices" : command[0].ToLowerInvariant();
            List<string> args = command.Skip(1).ToList();
            List<string> warnings = new List<string>();
            switch (action)
            {
                case "devices":
                {
                    EngineSetupWizard.DeviceChoices choices;
                    string error = ParseSetupDeviceChoices(args, out choices);
                    if (error != null)
                        return Fail(error);
                    if (args.Count > 0)
                        return Fail("Unknown setup devices argument(s): " + string.Join(" ", args));
                    List<SetupInput> inputs;
                    List<SetupDevice> devices = EngineSetupWizard.Devices(choices, warnings, out inputs);
                    if (textOutput)
                    {
                        StringBuilder sb = new StringBuilder();
                        sb.AppendLine("Setup Devices: " + devices.Count.ToString(CultureInfo.InvariantCulture));
                        foreach (SetupDevice device in devices)
                        {
                            sb.AppendLine("  - " + device.Device + " => " + device.Role + (device.Model.Length > 0 ? " | " + device.Model : string.Empty) + " | " + device.Kind +
                                          (device.Hand != "none" && device.Hand.Length > 0 ? " | " + device.Hand + " hand" : string.Empty) + (device.ForceFeedback ? " | FFB" : string.Empty) +
                                          (device.NeedsGrip ? " | grip needed" : string.Empty) + " | " + inputs.Count(i => i.Device == device.Device).ToString(CultureInfo.InvariantCulture) + " inputs" +
                                          (device.Reason.Length > 0 ? " - " + device.Reason : string.Empty));
                            foreach (SetupGripChoice grip in device.Grips)
                                sb.AppendLine("      grip: " + grip.Id + " | " + grip.Name);
                        }
                        sb.AppendLine("Rules:");
                        foreach (string rule in SetupRoles.Rules(devices))
                            sb.AppendLine("  - " + rule);
                        foreach (string warning in warnings.Distinct())
                            sb.AppendLine("Warning: " + warning);
                        EmitPayload(sb.ToString(), outPath);
                    }
                    else
                    {
                        Dictionary<string, object> root = new Dictionary<string, object>
                        {
                            { "Devices", devices.Select(d =>
                                {
                                    Dictionary<string, object> item = SetupPlanJson.DeviceObject(d);
                                    item["Inputs"] = inputs.Count(i => i.Device == d.Device);
                                    item["RoleTitle"] = SetupRoles.Title(d.Role);
                                    return (object)item;
                                }).ToList() },
                            { "Rules", SetupRoles.Rules(devices).Cast<object>().ToList() },
                            { "Roles", SetupRoles.All.Select(r => (object)new Dictionary<string, object> { { "Id", r }, { "Title", SetupRoles.Title(r) } }).ToList() },
                            { "Warnings", warnings.Distinct().Cast<object>().ToList() }
                        };
                        EmitPayload(MiniJson.Write(root, false), outPath);
                    }
                    return 0;
                }
                case "aircraft":
                {
                    List<string> games = SplitList(PopOptionValue(args, "--games"));
                    if (args.Count > 0)
                        return Fail("Unknown setup aircraft argument(s): " + string.Join(" ", args));
                    if (games.Count == 0)
                        return Fail("setup aircraft needs --games <game ids>.");
                    List<SetupAircraft> aircraft = EngineSetupWizard.Aircraft(games, warnings);
                    Dictionary<string, string> installed = aircraft.Any(a => EngineAutoGroup.IsDcs(a.Game)) ? InstalledDcsModules(warnings) : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    // Seat grouping (AircraftGrouping): one entry per aircraft with its seats as children.
                    List<AircraftGrouping.Group> groups = AircraftGrouping.Build(aircraft.Select(a => new KeyValuePair<string, string>(a.Game, a.Key)));
                    if (textOutput)
                    {
                        StringBuilder sb = new StringBuilder();
                        sb.AppendLine("Setup Aircraft: " + aircraft.Count.ToString(CultureInfo.InvariantCulture));
                        foreach (SetupAircraft plane in aircraft)
                            sb.AppendLine("  - " + plane.Key + " | " + plane.Game + " | " + SetupClasses.Title(plane.Class));
                        sb.AppendLine("Groups: " + groups.Count.ToString(CultureInfo.InvariantCulture));
                        foreach (AircraftGrouping.Group group in groups.Where(g => g.Seats.Count > 1))
                            sb.AppendLine("  - " + group.Parent + " | " + group.Game + " | " + string.Join(", ", group.Seats.Select(s => s.Key + " (" + s.Name + (s.Pseudo ? ", hidden" : string.Empty) + ")")));
                        foreach (string warning in warnings.Distinct())
                            sb.AppendLine("Warning: " + warning);
                        EmitPayload(sb.ToString(), outPath);
                    }
                    else
                    {
                        Dictionary<string, object> root = new Dictionary<string, object>
                        {
                            { "Aircraft", aircraft.Select(a =>
                                {
                                    Dictionary<string, object> entry = new Dictionary<string, object>
                                    {
                                        { "Key", a.Key }, { "Game", a.Game }, { "Type", a.Type }, { "Class", a.Class }, { "ClassTitle", SetupClasses.Title(a.Class) }, { "Era", a.Era }
                                    };
                                    foreach (KeyValuePair<string, object> part in SetupAircraftChoice(a, installed))
                                        entry[part.Key] = part.Value;
                                    AircraftGrouping.Seat seat = AircraftGrouping.SeatOf(a.Key);
                                    bool dcs = EngineAutoGroup.IsDcs(a.Game);
                                    entry["Parent"] = AircraftGrouping.PlaneOf(a.Game, a.Key);
                                    entry["SeatName"] = dcs ? seat.Name : string.Empty;
                                    entry["PseudoSeat"] = dcs && seat.Pseudo;
                                    return (object)entry;
                                }).ToList() },
                            { "Groups", groups.Select(g => (object)new Dictionary<string, object>
                                {
                                    { "Parent", g.Parent }, { "Game", g.Game }, { "Primary", g.Primary },
                                    { "Seats", g.Seats.Select(s => (object)new Dictionary<string, object>
                                        {
                                            { "Key", s.Key }, { "Seat", s.Name }, { "Primary", s.Key == g.Primary }, { "Pseudo", s.Pseudo }, { "Variant", s.Variant }
                                        }).ToList() }
                                }).ToList() },
                            { "Warnings", warnings.Distinct().Cast<object>().ToList() }
                        };
                        EmitPayload(MiniJson.Write(root, false), outPath);
                    }
                    return 0;
                }
                case "plan":
                {
                    StartClean();
                    EngineSetupWizard.DeviceChoices choices;
                    string error = ParseSetupDeviceChoices(args, out choices);
                    if (error != null)
                        return Fail(error);
                    SetupOptions options = new SetupOptions();
                    options.Games = SplitList(PopOptionValue(args, "--games"));
                    string priorities = PopOptionValue(args, "--priorities");
                    if (!string.IsNullOrWhiteSpace(priorities))
                        options.Priorities.AddRange(priorities.Split('>').Select(SplitTier).Where(t => t.Count > 0));
                    foreach (string tier in PopOptionValues(args, "--priority"))
                    {
                        List<string> parsed = SplitTier(tier);
                        if (parsed.Count > 0)
                            options.Priorities.Add(parsed);
                    }
                    string modifiers = PopOptionValue(args, "--modifiers");
                    if (modifiers != null)
                    {
                        int parsed;
                        if (!int.TryParse(modifiers, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed) || parsed < 0 || parsed > 8)
                            return Fail("--modifiers takes 0 to 8.");
                        options.Modifiers = parsed;
                    }
                    bool preferFewer = PopFlag(args, "--prefer-fewer");
                    bool useAll = PopFlag(args, "--use-all-modifiers");
                    if (preferFewer && useAll)
                        return Fail("--prefer-fewer and --use-all-modifiers exclude each other.");
                    options.PreferFewer = !useAll;
                    // (fix 2.7.6, "Cover more") As many modifiers as help, but never more than asked: the plan the plan page
                    // compared ("with 2 modifiers: 94 %", setup coverage) is the plan "Use this" makes.
                    if (useAll)
                        options.ForcedModifierLimit = options.Modifiers;
                    // Where functions go: --placement same-button | real-aircraft | <0..1> (--realism is the old name of it).
                    string realism = PopOptionValue(args, "--placement") ?? PopOptionValue(args, "--realism");
                    if (realism != null)
                    {
                        double parsed;
                        if (!EngineSetupWizard.TryPlacement(realism, out parsed))
                            return Fail("--placement takes same-button, real-aircraft or 0..1 (or 0..100 %).");
                        options.Realism = parsed;
                    }
                    options.Seed = PopOptionInt(args, "--seed", 1);
                    // Head tracking / VR (or planned): no inputs for looking around in the sims that support it.
                    // Without the option the profile's answer (an earlier wizard, engine profile head-tracking) holds.
                    string headTracking = PopOptionValue(args, "--head-tracking");
                    string headTrackingAnswer = EngineSetupWizard.ProfileHeadTrackingAnswer();
                    if (headTracking != null)
                    {
                        bool parsedTracking;
                        if (!EngineSetupWizard.TryHeadTracking(headTracking, out parsedTracking))
                            return Fail("--head-tracking takes yes or no.");
                        headTrackingAnswer = parsedTracking ? "yes" : "no";
                    }
                    options.HeadTracking = headTrackingAnswer == "yes";
                    options.OnlyAircraft = SplitList(PopOptionValue(args, "--only-aircraft"));
                    // A game controller that flies: controller (the gamepad layout, docs/gamepad-layout.md) or classic.
                    string padLayout = PopOptionValue(args, "--pad-layout");
                    if (padLayout != null)
                    {
                        string normalized = padLayout.Trim().ToLowerInvariant();
                        if (normalized != "controller" && normalized != "classic")
                            return Fail("--pad-layout takes controller or classic.");
                        options.PadLayout = normalized;
                    }
                    // The cockpit keyboard's letters (keyboard role cockpit-keyboard): --keyboard-modifier none|RCtrl|RAlt|LCtrl|LAlt|RShift|LShift
                    string keyboardModifier = PopOptionValue(args, "--keyboard-modifier");
                    if (keyboardModifier != null)
                    {
                        if (!keyboardModifier.Trim().Equals("none", StringComparison.OrdinalIgnoreCase) && !SetupKeyboard.Modifiers.ContainsKey(keyboardModifier.Trim()))
                            return Fail("--keyboard-modifier takes none, " + string.Join(", ", SetupKeyboard.Modifiers.Keys) + ".");
                        options.KeyboardModifier = SetupKeyboard.NormalizeModifier(keyboardModifier);
                    }
                    // One way per function: --action-style auto|toggle|separate, --action-style-for gear=separate,flaps=toggle
                    string actionStyle = PopOptionValue(args, "--action-style");
                    if (actionStyle != null)
                    {
                        string style = actionStyle.Trim().ToLowerInvariant();
                        if (style != "auto" && style != "toggle" && style != "separate")
                            return Fail("--action-style takes auto, toggle or separate.");
                        options.ActionStyle = style;
                    }
                    foreach (string list in PopOptionValues(args, "--action-style-for"))
                    {
                        foreach (string item in list.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            string[] pair = item.Split('=');
                            string value = pair.Length == 2 ? pair[1].Trim().ToLowerInvariant() : string.Empty;
                            if (pair.Length != 2 || pair[0].Trim().Length == 0 || (value != "toggle" && value != "separate" && value != "auto"))
                                return Fail("--action-style-for expects <function>=toggle|separate[,...] (function: gear, flaps, airbrake, master_arm ... or a slot id).");
                            options.ActionStyleFor[pair[0].Trim()] = value;
                        }
                    }
                    options.ReplaceExisting = PopFlag(args, "--replace-existing");
                    string phaseLayers = PopOptionValue(args, "--phase-layers");
                    if (phaseLayers != null && !Regex.IsMatch(phaseLayers.Trim(), "^(on|off|auto)$", RegexOptions.IgnoreCase))
                        return Fail("--phase-layers takes on, off or auto.");
                    options.PhaseLayers = phaseLayers ?? "auto";
                    List<string> cockpitFiles = PopOptionValues(args, "--cockpit-file").Select(NormalizePath).ToList();
                    string save = PopOptionValue(args, "--out-plan") ?? PopOptionValue(args, "--plan-file");
                    if (args.Count > 0)
                        return Fail("Unknown setup plan argument(s): " + string.Join(" ", args));
                    if (options.Games.Count == 0)
                        return Fail("setup plan needs --games <game ids> (the games ticked for watching on the Start page).");

                    List<SetupInput> inputs;
                    List<SetupDevice> devices = EngineSetupWizard.Devices(choices, warnings, out inputs);
                    if (!devices.Any(d => SetupRoles.Binds(d.Role)))
                        return Fail("No device to plan with: connect your devices (or give them a role with --role).");
                    SetupRequest request = EngineSetupWizard.Request(devices, inputs, options, cockpitFiles, warnings);
                    // (2.7.7) a grip per aircraft: the aircraft of one grip planned together (EngineSetupPerGrip)
                    SetupPlan plan = EngineSetupPerGrip.Plan(choices, devices, inputs, request, cockpitFiles, warnings);
                    plan.HeadTracking = headTrackingAnswer;
                    EngineSetupWizard.FlightAxesGuard(plan, request);
                    EngineSetupWizard.FillGameTexts(plan);
                    string json = SetupPlanJson.Write(plan, false);
                    if (!string.IsNullOrWhiteSpace(save))
                    {
                        string target = NormalizePath(save);
                        string directory = Path.GetDirectoryName(target);
                        if (!string.IsNullOrEmpty(directory))
                            Directory.CreateDirectory(directory);
                        File.WriteAllText(target, SetupPlanJson.Write(plan, true), new UTF8Encoding(false));
                    }
                    EmitPayload(textOutput ? SetupPlanText.Write(plan, 40) : json, outPath);
                    return 0;
                }
                case "check":
                {
                    // The rules every plan must keep (SetupPlanChecks): conflicts, modifiers, dedicated controls, MFDs,
                    // printed labels, slew vs TMS, CMS, one device per hand, phase layers, games without modifier binds.
                    string file = PopOptionValue(args, "--plan");
                    int allowed = PopOptionInt(args, "--modifiers", 2);
                    if (args.Count > 0)
                        return Fail("Unknown setup check argument(s): " + string.Join(" ", args));
                    if (string.IsNullOrWhiteSpace(file) || !File.Exists(NormalizePath(file)))
                        return Fail("setup check needs --plan <plan.json> (from engine setup plan --out-plan).");
                    SetupPlan plan;
                    try
                    {
                        plan = SetupPlanJson.Read(File.ReadAllText(NormalizePath(file), Encoding.UTF8));
                    }
                    catch (Exception ex)
                    {
                        return Fail("The plan could not be read: " + WriteProblems.Text(ex));
                    }
                    Dictionary<string, SetupFunction> functions;
                    Dictionary<string, SetupAircraft> catalogAircraft;
                    List<SetupCommand> commands;
                    List<string> errors = new List<string>();
                    SetupCatalog.Load(EngineSetupWizard.FunctionsFolder(), errors, out functions, out catalogAircraft, out commands);
                    Dictionary<string, string> support = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (string game in plan.Games.Concat(plan.Relations.SelectMany(r => r.Nodes).Select(n => n.Game)).Where(g => !string.IsNullOrWhiteSpace(g)).Distinct(StringComparer.OrdinalIgnoreCase))
                        support[game] = EngineGameSupport.ModifierSupport(game);
                    SetupCheckReport report = SetupPlanChecks.Check(plan, functions, support, Math.Max(allowed, plan.ModifiersWanted), commands,
                        SetupVariantTable.Load(EngineSetupWizard.FunctionsFolder(), errors));
                    EmitPayload(textOutput ? SetupPlanChecks.ToText(report) : EngineSerialization.ToJson(report), outPath);
                    // Exit code 1 when a rule failed (the report says which), as for db check.
                    return report.Passed ? 0 : 1;
                }
                case "coverage":
                    return RunSetupCoverage(args, outPath, textOutput);
                case "apply":
                {
                    string file = PopOptionValue(args, "--plan");
                    bool dryRun = PopFlag(args, "--dry-run");
                    bool force = PopFlag(args, "--force");
                    if (args.Count > 0)
                        return Fail("Unknown setup apply argument(s): " + string.Join(" ", args));
                    if (string.IsNullOrWhiteSpace(file) || !File.Exists(NormalizePath(file)))
                        return Fail("setup apply needs --plan <plan.json> (from engine setup plan --out-plan).");
                    SetupPlan plan;
                    try
                    {
                        plan = SetupPlanJson.Read(File.ReadAllText(NormalizePath(file), Encoding.UTF8));
                    }
                    catch (Exception ex)
                    {
                        return Fail("The plan could not be read: " + WriteProblems.Text(ex));
                    }
                    EngineSetupWizard.ApplyResult result = EngineSetupWizard.Apply(plan, dryRun, force);
                    if (result.Problems.Count > 0 && !force)
                        return Fail("The plan puts functions of the same aircraft on one input:" + Environment.NewLine + string.Join(Environment.NewLine, result.Problems.Select(p => "  - " + p)) +
                                    Environment.NewLine + "Fix them in the review (or apply with --force).");
                    if (!dryRun)
                    {
                        // The head-tracking answer the plan was made with belongs to the profile (Auto Group, suggestions).
                        if (plan.HeadTracking == "yes" || plan.HeadTracking == "no")
                            InternalDataManagement.HeadTracking = plan.HeadTracking;
                        // (2.7.7) and so do the grips the user named per aircraft (EngineAircraftGrips)
                        foreach (KeyValuePair<string, string> answer in plan.GripAnswers)
                        {
                            string gripDevice, gripAircraft;
                            if (EngineAircraftGrips.TrySplit(answer.Key, out gripDevice, out gripAircraft))
                                EngineAircraftGrips.Set(gripDevice, gripAircraft, answer.Value);
                        }
                        InternalDataManagement.ResyncBindsToMods();
                        InternalDataManagement.ResyncRelations();
                        InternalDataManagement.RecalcFigures();
                        // One version in the profile history for the whole setup (Undo takes all of it back).
                        EngineProfileHistory.Note = "Setup wizard: " + (result.Created + result.Extended).ToString(CultureInfo.InvariantCulture) + " relations, " +
                                                    result.Bound.ToString(CultureInfo.InvariantCulture) + " binds" +
                                                    (result.ModifiersAdded > 0 ? ", " + result.ModifiersAdded.ToString(CultureInfo.InvariantCulture) + " modifiers" : string.Empty);
                    }
                    if (textOutput)
                    {
                        StringBuilder sb = new StringBuilder();
                        sb.AppendLine("Setup Apply");
                        sb.AppendLine("Dry Run: " + dryRun);
                        sb.AppendLine("Relations Created: " + result.Created.ToString(CultureInfo.InvariantCulture));
                        sb.AppendLine("Relations Extended: " + result.Extended.ToString(CultureInfo.InvariantCulture));
                        sb.AppendLine("Commands Added: " + result.NodesAdded.ToString(CultureInfo.InvariantCulture));
                        sb.AppendLine("Binds Set: " + result.Bound.ToString(CultureInfo.InvariantCulture));
                        sb.AppendLine("Modifiers Added: " + result.ModifiersAdded.ToString(CultureInfo.InvariantCulture));
                        foreach (string skipped in result.Skipped.Take(50))
                            sb.AppendLine("Skipped: " + skipped);
                        foreach (string problem in result.Problems)
                            sb.AppendLine("Problem: " + problem);
                        EmitPayload(sb.ToString(), outPath);
                    }
                    else
                    {
                        EmitPayload(MiniJson.Write(new Dictionary<string, object>
                        {
                            { "DryRun", dryRun }, { "Created", result.Created }, { "Extended", result.Extended }, { "NodesAdded", result.NodesAdded },
                            { "Bound", result.Bound }, { "ModifiersAdded", result.ModifiersAdded }, { "Skipped", result.Skipped.Cast<object>().ToList() },
                            { "Problems", result.Problems.Cast<object>().ToList() }
                        }, false), outPath);
                    }
                    return 0;
                }
                case "render":
                {
                    string file = PopOptionValue(args, "--plan");
                    string outDir = PopOptionValue(args, "--out-dir");
                    string aircraft = PopOptionValue(args, "--aircraft") ?? string.Empty;
                    bool light = PopFlag(args, "--light");
                    int width = PopOptionInt(args, "--width", 1800);
                    bool withSpots = PopFlag(args, "--spots");
                    // (2.7.7) --photo "<device or catalog id>=<picture file>": the device is shown on that picture (the
                    // maker's photo or the user's own), its tables on it or beside it.
                    Dictionary<string, string> renderPhotos = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    Dictionary<string, string> renderPhotoKeys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (string key in PopOptionValues(args, "--photo-key"))
                    {
                        int eq = key.LastIndexOf('=');
                        if (eq <= 0 || eq == key.Length - 1)
                            return Fail("--photo-key expects \"<device or catalog id>=<SHA-256>\".");
                        renderPhotoKeys[key.Substring(0, eq).Trim()] = key.Substring(eq + 1).Trim();
                    }
                    foreach (string photo in PopOptionValues(args, "--photo"))
                    {
                        int eq = photo.LastIndexOf('=');
                        if (eq <= 0 || eq == photo.Length - 1)
                            return Fail("--photo expects \"<device or catalog id>=<picture file>\".");
                        renderPhotos[photo.Substring(0, eq).Trim()] = NormalizePath(photo.Substring(eq + 1).Trim());
                    }
                    DrawingStyle optionStyle = DrawingStyle.FromOptions(args, DrawingStyle.FromSettings(DeviceCatalog.DataRoot(), true));
                    if (optionStyle != null)
                        EngineCalloutRenderer.ExportStyle = optionStyle;
                    if (args.Count > 0)
                        return Fail("Unknown setup render argument(s): " + string.Join(" ", args));
                    if (string.IsNullOrWhiteSpace(file) || !File.Exists(NormalizePath(file)) || string.IsNullOrWhiteSpace(outDir))
                        return Fail("setup render needs --plan <plan.json> and --out-dir <folder>.");
                    SetupPlan plan;
                    try
                    {
                        plan = SetupPlanJson.Read(File.ReadAllText(NormalizePath(file), Encoding.UTF8));
                    }
                    catch (Exception ex)
                    {
                        return Fail("The plan could not be read: " + WriteProblems.Text(ex));
                    }
                    Dictionary<string, Dictionary<string, object>> spots = withSpots ? new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase) : null;
                    Dictionary<string, string> captions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    List<KeyValuePair<string, string>> files = EngineSetupWizard.Render(plan, NormalizePath(outDir), aircraft, light, width, warnings, spots, captions, renderPhotos, renderPhotoKeys);
                    if (textOutput)
                    {
                        StringBuilder sb = new StringBuilder();
                        sb.AppendLine("Setup Sheets: " + files.Count.ToString(CultureInfo.InvariantCulture));
                        foreach (KeyValuePair<string, string> item in files)
                            sb.AppendLine("  - " + item.Key + " => " + item.Value);
                        foreach (string warning in warnings.Distinct())
                            sb.AppendLine("Warning: " + warning);
                        EmitPayload(sb.ToString(), outPath);
                    }
                    else
                    {
                        EmitPayload(MiniJson.Write(new Dictionary<string, object>
                        {
                            { "Sheets", files.Select(f =>
                            {
                                Dictionary<string, object> item = new Dictionary<string, object> { { "Device", f.Key }, { "File", f.Value } };
                                string caption;
                                if (captions.TryGetValue(f.Value, out caption))
                                {
                                    item["Name"] = caption.Split('\t')[0];
                                    item["Plane"] = caption.Split('\t')[1];
                                }
                                Dictionary<string, object> numbered;
                                if (spots != null && spots.TryGetValue(f.Value, out numbered))
                                    item["Numbered"] = numbered;
                                return (object)item;
                            }).ToList() },
                            { "Warnings", warnings.Distinct().Cast<object>().ToList() }
                        }, false), outPath);
                    }
                    return 0;
                }
                case "eval":
                    StartClean();
                    return RunSetupEval(args, outPath, textOutput);
                case "eval-pad":
                    StartClean();
                    return RunSetupEvalPad(args, outPath, textOutput);
                case "games":
                    return RunSetupGames(args, outPath, textOutput);
                case "grip-sweep":
                    StartClean();
                    return RunSetupGripSweep(args, outPath);
                case "preview":
                    return RunSetupPreview(args, outPath, textOutput);
                default:
                    return Fail("Unknown setup action: " + action + " (devices, aircraft, plan, check, apply, render, eval, eval-pad, games, preview, grip-sweep).");
            }
        }

        // engine setup games [--games <ids>] [--path <game>=<config folder>]... [--status-only]: per game whether the user
        // already has binds there (the Start page's auto setup, docs/setup-wizard.md#start-page). Read-only: the game's
        // control files are only read (engine profile game-state), the profile is not changed. --status-only (the app):
        // a game the profile already decides (binds in the profile, imported from or exported to it) keeps its control
        // files unread (GameBindsRead false, GameBinds 0): its status is "profile" whatever the game has. The connected
        // devices are read once for the whole run (each registry game asked Windows again, 0.2-0.4 s per game).
        //   empty   - nothing assigned: neither the game's own files nor the profile have binds for it -> set it up;
        //   game    - the game has binds of its own that the profile does not have -> import them first, then fill the gaps;
        //   profile - the profile has binds for it (or imported from / exported to it) -> only fill the gaps.
        // (harness loophole, 2026-11-16) Without an explicit --profile, setup plan / eval / eval-pad start from an empty
        // profile: before, they inherited the data folder's last-used profile and planned around its relations as "your
        // binds, kept". With --profile the given profile is used, as before.
        private static void StartClean()
        {
            if (string.IsNullOrWhiteSpace(EngineProfileHistory.ProfilePath))
                InternalDataManagement.NewFile(true);
        }

        // The quick path's aircraft question (docs/setup-wizard.md#quick-path) reads, per aircraft: the name a person
        // reads (DCS's own module name when the module is on this PC, else the cockpit database's variant name without its
        // seat, else the id made readable; a game's own entry is the game's name), the module it belongs to, whether that
        // module is on this PC, its rank among the popular DCS modules (-1: not among them) and whether it is a second seat
        // (gunner, RIO, WSO, the AI menu ...), which comes with its module instead of being offered on its own.
        internal static Dictionary<string, object> SetupAircraftChoice(SetupAircraft aircraft, Dictionary<string, string> installed)
        {
            bool dcs = EngineAutoGroup.IsDcs(aircraft.Game);
            string name;
            if (!dcs || string.Equals(aircraft.Key, aircraft.Game, StringComparison.OrdinalIgnoreCase))
                name = GameDisplayName(aircraft.Game);
            else if (installed.TryGetValue(aircraft.Key, out name) && !string.IsNullOrWhiteSpace(name))
                name = name.Trim();
            else if (CockpitUnitNames().TryGetValue("DCS|" + aircraft.Key, out name) && !string.IsNullOrWhiteSpace(name))
                name = WithoutSeat(name);
            else
                name = ReadableUnitId(aircraft.Key);
            return new Dictionary<string, object>
            {
                { "Name", name },
                { "Module", aircraft.Module.Length > 0 ? aircraft.Module : aircraft.Key },
                { "Installed", dcs && installed.ContainsKey(aircraft.Key) },
                { "Popular", dcs ? Array.FindIndex(EngineSetupEval.TypicalHangar, k => string.Equals(k, aircraft.Key, StringComparison.OrdinalIgnoreCase)) : -1 },
                { "Seat", dcs && IsSecondSeat(aircraft.Key) }
            };
        }

        // "F-14_RIO", "AH-64D_BLK_II_CPG", "Mi-24P_operator", "UH-1H_Gunner", "SA342 Copilot", "C-130J_UI", "AH-64D_BLK_II_AI_Menu".
        internal static bool IsSecondSeat(string key)
        {
            return Regex.IsMatch(key ?? string.Empty, @"(_(RIO|WSO|CPG|Gunner|TrackIR_Gunner|GUN|operator|AimingStation|LoadMaster|UI|AI_Menu)$)|(\s(Copilot|Gunner)(\s+Personal\s+Weapon)?$)", RegexOptions.IgnoreCase);
        }

        // "F-15E Strike Eagle (pilot)" -> "F-15E Strike Eagle", "Mi-24P, pilot" -> "Mi-24P".
        internal static string WithoutSeat(string name)
        {
            string text = Regex.Replace(name ?? string.Empty, @"\s*\((pilot|front seat)\)\s*$", string.Empty, RegexOptions.IgnoreCase);
            text = Regex.Replace(text, @",\s*pilot\s*$", string.Empty, RegexOptions.IgnoreCase);
            return text.Trim();
        }

        // The DCS modules on this PC (DCS's own names, entry.lua displayName) by aircraft key; none when DCS is not found.
        // Install detection off (tests): only a DCS folder the user set counts.
        private static Dictionary<string, string> InstalledDcsModules(List<string> warnings)
        {
            Dictionary<string, string> names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (Environment.GetEnvironmentVariable(GameInstalls.DetectionVariable) == "off" && GameInstalls.OverrideFolder("DCS") == null)
                return names;
            try
            {
                foreach (EngineMediaAircraft plane in EngineMedia.Aircraft(warnings))
                {
                    if (!names.ContainsKey(plane.Plane))
                        names[plane.Plane] = plane.DisplayName ?? string.Empty;
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
            {
                warnings.Add("The DCS modules on this PC could not be read: " + WriteProblems.Text(ex));
            }
            return names;
        }

        // The game's own title of each command of a game with an action list (review 7 B14 / L43): an id like IL-2 Cliffs of
        // Dover's "pilot.enginei01" does not say it is a toggle, its title "Engine start/stop" does. DCS keeps its ids.
        internal static void CommandTitles(List<SetupCommand> commands, List<string> warnings)
        {
            foreach (IGrouping<string, SetupCommand> game in commands.Where(c => !EngineAutoGroup.IsDcs(c.Game)).GroupBy(c => c.Game, StringComparer.OrdinalIgnoreCase))
            {
                IGameIntegration integration;
                if (!GameRegistry.TryResolve(game.Key, out integration))
                    continue;
                GameCatalog catalog = null;
                try
                {
                    catalog = GameCatalogStore.Load(integration, new List<string>());
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException)
                {
                    warnings.Add(integration.DisplayName + ": action titles not read (" + WriteProblems.Text(ex) + ").");
                }
                if (catalog == null)
                    continue;
                Dictionary<string, string> titles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (GameAction action in catalog.Actions.Where(a => !string.IsNullOrWhiteSpace(a.Id) && !string.IsNullOrWhiteSpace(a.Title)))
                    titles[action.Id] = action.Title;
                foreach (SetupCommand command in game)
                {
                    string title;
                    if (titles.TryGetValue(command.Action ?? string.Empty, out title))
                        command.Title = title;
                }
            }
        }

        // engine setup coverage --plan <plan.json> [--modifiers 0,1,2,3] [--json]
        // (owner list 2026-11-28, item 7: "I want higher coverage") The plan made again with each number of JoyPro modifier
        // buttons on the same devices, games, aircraft and choices: per game and aircraft (seats folded) the share of the
        // essential functions and of all functions placed. The plan page shows "with 1 modifier: 94 %"; choosing one makes
        // the plan again with --modifiers N.
        private static int RunSetupCoverage(List<string> args, string outPath, bool textOutput)
        {
            string file = PopOptionValue(args, "--plan");
            string counts = PopOptionValue(args, "--modifiers") ?? "0,1,2,3";
            PopFlag(args, "--json");
            if (args.Count > 0)
                return Fail("Unknown setup coverage argument(s): " + string.Join(" ", args));
            if (string.IsNullOrWhiteSpace(file) || !File.Exists(NormalizePath(file)))
                return Fail("setup coverage needs --plan <plan.json> (from engine setup plan --out-plan).");
            List<int> modifiers = new List<int>();
            foreach (string part in counts.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int n;
                if (!int.TryParse(part.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n) || n < 0 || n > 3)
                    return Fail("--modifiers takes a list of 0 to 3 (e.g. 0,1,2,3).");
                if (!modifiers.Contains(n))
                    modifiers.Add(n);
            }
            SetupPlan source;
            try
            {
                source = SetupPlanJson.Read(File.ReadAllText(NormalizePath(file), Encoding.UTF8));
            }
            catch (Exception ex)
            {
                return Fail("The plan could not be read: " + WriteProblems.Text(ex));
            }
            List<string> warnings = new List<string>();
            Dictionary<string, Dictionary<int, SetupQuality[]>> rows = new Dictionary<string, Dictionary<int, SetupQuality[]>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> gameOf = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<int, double[]> overallOf = new Dictionary<int, double[]>();
            Dictionary<int, int> usedOf = new Dictionary<int, int>();
            foreach (int count in modifiers)
            {
                SetupOptions options = new SetupOptions
                {
                    Games = source.Games.ToList(),
                    Priorities = source.Priorities.Select(t => t.ToList()).ToList(),
                    Modifiers = count,
                    // (what the devices can reach with that many modifiers: every layer offered)
                    PreferFewer = false,
                    ForcedModifierLimit = count,
                    Realism = source.Realism,
                    Seed = source.Seed,
                    PhaseLayers = source.PhaseLayers.Length > 0 ? source.PhaseLayers : "auto",
                    HeadTracking = source.HeadTracking == "yes",
                    OnlyAircraft = source.OnlyAircraft.ToList(),
                    ActionStyle = source.ActionStyle,
                    ActionStyleFor = new Dictionary<string, string>(source.ActionStyleFor, StringComparer.OrdinalIgnoreCase)
                };
                List<SetupInput> inputs = source.Inputs.ToList();
                SetupRequest request = EngineSetupWizard.Request(source.Devices.ToList(), inputs, options, new List<string>(), warnings);
                SetupPlan plan = SetupPlanner.Plan(request);
                // The whole plan for the picked aircraft (every aircraft without a priority list): important, then all functions.
                bool tiers = plan.Quality.Any(q => q.Tier >= 0);
                List<SetupQuality> picked = plan.Quality.Where(q => !AircraftGrouping.IsPseudoSeat(q.Aircraft) && (!tiers || q.Tier >= 0)).ToList();
                int pe = picked.Sum(q => q.EssentialPlaced), te = picked.Sum(q => q.EssentialTotal), pa = picked.Sum(q => q.Placed), ta = picked.Sum(q => q.Total);
                overallOf[count] = new[] { te <= 0 ? 100 : Math.Round(100.0 * pe / te, 1), ta <= 0 ? 100 : Math.Round(100.0 * pa / ta, 1) };
                usedOf[count] = plan.Modifiers.Count(m => !m.Switch);
                foreach (SetupQuality quality in plan.Quality)
                {
                    if (AircraftGrouping.IsPseudoSeat(quality.Aircraft))
                        continue;
                    string plane = AircraftGrouping.PlaneOf(quality.Game, quality.Aircraft);
                    string key = quality.Game + "|" + plane;
                    gameOf[key] = quality.Game;
                    Dictionary<int, SetupQuality[]> byCount;
                    if (!rows.TryGetValue(key, out byCount))
                        rows[key] = byCount = new Dictionary<int, SetupQuality[]>();
                    SetupQuality[] seats;
                    byCount[count] = byCount.TryGetValue(count, out seats) ? seats.Concat(new[] { quality }).ToArray() : new[] { quality };
                }
            }
            Func<double, double, double> pct = (a, b) => b <= 0 ? 100 : Math.Round(100.0 * a / b, 1);
            // (fix 2.7.6, walkthrough: 2 modifiers showed more than "Use this" then gave, and 1 modifier less than none) Per
            // number of modifiers the plan that reaches most of the picked aircraft's functions with at most that many: the
            // numbers of every row are that plan's, and PlanWith is the number "Use this" makes the plan with - more
            // modifiers never show less, and what is shown is what the plan then gives.
            Dictionary<int, int> planWith = new Dictionary<int, int>();
            foreach (int count in modifiers.OrderBy(c => c))
            {
                int best = count;
                foreach (int fewer in modifiers.Where(c => c < count).OrderBy(c => c))
                {
                    double[] a = overallOf[fewer], b = overallOf[best];
                    if (a[0] > b[0] + 0.05 || (Math.Abs(a[0] - b[0]) <= 0.05 && a[1] >= b[1] - 0.05))
                        best = fewer;
                }
                planWith[count] = best;
            }
            List<object> list = new List<object>();
            StringBuilder text = new StringBuilder("Setup Coverage: " + Path.GetFileName(file) + Environment.NewLine);
            foreach (KeyValuePair<string, Dictionary<int, SetupQuality[]>> row in rows.OrderBy(r => r.Key, StringComparer.OrdinalIgnoreCase))
            {
                string plane = row.Key.Substring(row.Key.IndexOf('|') + 1);
                List<object> perCount = new List<object>();
                StringBuilder line = new StringBuilder("  - " + gameOf[row.Key] + " / " + plane + ":");
                foreach (int count in modifiers.OrderBy(c => c))
                {
                    SetupQuality[] seats;
                    int with = planWith[count];
                    if (!row.Value.TryGetValue(with, out seats))
                        continue;
                    int ep = seats.Sum(q => q.EssentialPlaced), et = seats.Sum(q => q.EssentialTotal), ap = seats.Sum(q => q.Placed), at = seats.Sum(q => q.Total);
                    perCount.Add(new Dictionary<string, object>
                    {
                        { "Modifiers", count }, { "Essentials", pct(ep, et) }, { "All", pct(ap, at) }, { "PlanWith", with },
                        { "EssentialPlaced", ep }, { "EssentialTotal", et }, { "Placed", ap }, { "Total", at }
                    });
                    line.Append(string.Format(CultureInfo.InvariantCulture, " {0} {3}: essentials {1} %, all {2} %;", count, pct(ep, et), pct(ap, at), count == 1 ? "modifier" : "modifiers"));
                }
                list.Add(new Dictionary<string, object>
                {
                    { "Game", gameOf[row.Key] }, { "Plane", plane },
                    { "Seats", row.Value.Values.SelectMany(s => s).Select(s => (object)s.Aircraft).Distinct().ToList() },
                    { "Coverage", perCount }
                });
                text.AppendLine(line.ToString().TrimEnd(';'));
            }
            Dictionary<string, object> root = new Dictionary<string, object>
            {
                { "Plan", NormalizePath(file) }, { "Modifiers", modifiers.Cast<object>().ToList() }, { "Rows", list },
                // the picked aircraft together, per number: the plan "Use this" makes (PlanWith) and the modifiers it uses
                { "Overall", modifiers.OrderBy(c => c).Select(c => (object)new Dictionary<string, object>
                    {
                        { "Count", c }, { "PlanWith", planWith[c] }, { "EssentialsPercent", overallOf[planWith[c]][0] }, { "AllPercent", overallOf[planWith[c]][1] }, { "Uses", usedOf[planWith[c]] }
                    }).ToList() },
                { "Warnings", warnings.Distinct().Cast<object>().ToList() }
            };
            EmitPayload(textOutput ? text.ToString() : MiniJson.Write(root, false), outPath);
            return 0;
        }

        // engine setup grip-sweep [--games DCS,IL2Game,StarCitizen] [--only-aircraft F-16C_50] [--only <catalog ids>]
        // (review 7 B12 / L44) Every catalog stick or grip with a numbered trigger, planned alone: the gun of every game lands
        // on a trigger without a modifier. Exit code 1 names the grips where it does not. Runs on the catalog only (the
        // connected devices are left out: JOYPRO_FAKE_DEVICES points at an empty list for this run).
        private static int RunSetupGripSweep(List<string> args, string outPath)
        {
            List<string> games = SplitList(PopOptionValue(args, "--games"));
            if (games.Count == 0)
                games = new List<string> { "DCS", "IL2Game", "StarCitizen" };
            List<string> aircraft = SplitList(PopOptionValue(args, "--only-aircraft"));
            if (aircraft.Count == 0)
                aircraft = new List<string> { "F-16C_50" };
            List<string> only = SplitList(PopOptionValue(args, "--only"));
            if (args.Count > 0)
                return Fail("Unknown setup grip-sweep argument(s): " + string.Join(" ", args));
            string empty = Path.Combine(Path.GetTempPath(), "joypro-grip-sweep-" + Guid.NewGuid().ToString("N") + ".tsv");
            File.WriteAllText(empty, "# JoyPro device\tVID\tPID\tHID product string\taxes\tbuttons\thats" + Environment.NewLine, new UTF8Encoding(false));
            string before = Environment.GetEnvironmentVariable(GameDeviceDirectory.FakeDevicesEnvironmentVariable);
            Environment.SetEnvironmentVariable(GameDeviceDirectory.FakeDevicesEnvironmentVariable, empty);
            Regex trigger = new Regex(@"^\w+\.trigger(\.|$)", RegexOptions.Compiled);
            StringBuilder report = new StringBuilder();
            int grips = 0, failed = 0, skipped = 0;
            try
            {
                List<string> kbWarnings = new List<string>();
                foreach (KbDevice model in EngineDeviceKb.Load(kbWarnings).Where(k => k.Kind == "stick" || k.Kind == "grip" || k.Kind == "hotas" || k.IsGrip)
                             .Where(k => k.Controls.Any(c => trigger.IsMatch(c.Control ?? string.Empty))).OrderBy(k => k.Id, StringComparer.OrdinalIgnoreCase))
                {
                    if (only.Count > 0 && !only.Contains(model.Id, StringComparer.OrdinalIgnoreCase))
                        continue;
                    List<string> warnings = new List<string>();
                    EngineSetupWizard.DeviceChoices choices = new EngineSetupWizard.DeviceChoices();
                    choices.Added.Add(model.Id);
                    List<SetupInput> inputs;
                    List<SetupDevice> devices = EngineSetupWizard.Devices(choices, warnings, out inputs);
                    SetupDevice device = devices.FirstOrDefault(d => SetupRoles.Binds(d.Role));
                    if (device == null || !inputs.Any(i => i.Device == device.Device && !i.IsAxis && trigger.IsMatch(i.Control ?? string.Empty)))
                    {
                        skipped++;
                        report.AppendLine(model.Id + ": skipped (no numbered trigger input" + (device == null ? ", no role" : string.Empty) + ")");
                        continue;
                    }
                    grips++;
                    SetupOptions options = new SetupOptions { Games = games, OnlyAircraft = aircraft, Seed = 1 };
                    SetupRequest request = EngineSetupWizard.Request(devices, inputs, options, new List<string>(), warnings);
                    SetupPlan plan = SetupPlanner.Plan(request);
                    List<string> misses = new List<string>();
                    foreach (string game in games)
                    {
                        List<SetupPlanRelation> guns = plan.Placed.Where(r => (r.Function == "trigger1ststage" || r.Function == "trigger2ndstage") &&
                                                                              r.Nodes.Any(n => string.Equals(string.IsNullOrWhiteSpace(n.Game) ? "DCS" : n.Game, game, StringComparison.OrdinalIgnoreCase))).ToList();
                        bool gunCommand = request.Commands.Any(c => string.Equals(c.Game, game, StringComparison.OrdinalIgnoreCase) && (c.Function == "trigger1ststage" || c.Function == "trigger2ndstage"));
                        if (!gunCommand)
                            continue;
                        if (!guns.Any(r => r.Modifier.Length == 0 && trigger.IsMatch(r.Control ?? string.Empty)))
                            misses.Add(game + ": gun " + (guns.Count == 0 ? "not placed" : "on " + string.Join(", ", guns.Select(r => r.Control + (r.Modifier.Length > 0 ? " + " + r.Modifier : string.Empty)).Distinct())));
                    }
                    if (misses.Count > 0)
                        failed++;
                    report.AppendLine(model.Id + ": " + (misses.Count == 0 ? "ok" : "FAIL " + string.Join("; ", misses)));
                }
            }
            finally
            {
                Environment.SetEnvironmentVariable(GameDeviceDirectory.FakeDevicesEnvironmentVariable, before);
                try { File.Delete(empty); } catch (IOException) { }
            }
            report.Insert(0, "Grip sweep: " + grips.ToString(CultureInfo.InvariantCulture) + " grips with a trigger, gun on the trigger in " + (grips - failed).ToString(CultureInfo.InvariantCulture) +
                             ", failed " + failed.ToString(CultureInfo.InvariantCulture) + ", skipped " + skipped.ToString(CultureInfo.InvariantCulture) + " (games " + string.Join(", ", games) + ")" + Environment.NewLine);
            EmitPayload(report.ToString(), outPath);
            return failed > 0 ? 1 : 0;
        }

        private static int RunSetupGames(List<string> args, string outPath, bool textOutput)
        {
            List<string> games = SplitList(PopOptionValue(args, "--games"));
            Dictionary<string, string> paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string item in PopOptionValues(args, "--path"))
            {
                int split = item.IndexOf('=');
                if (split <= 0 || split == item.Length - 1)
                    return Fail("--path expects \"<game>=<config folder>\".");
                paths[item.Substring(0, split).Trim()] = NormalizePath(item.Substring(split + 1).Trim());
            }
            bool statusOnly = PopFlag(args, "--status-only");
            if (args.Count > 0)
                return Fail("Unknown setup games argument(s): " + string.Join(" ", args));
            GameDeviceDirectory.ReadOnceThisRun();
            if (games.Count == 0)
                games = new[] { "DCS" }.Concat(EngineSetupEval.WizardGames).ToList();
            HashSet<string> wizard = new HashSet<string>(new[] { "DCS" }.Concat(EngineSetupEval.WizardGames), StringComparer.OrdinalIgnoreCase);
            List<Dictionary<string, object>> list = new List<Dictionary<string, object>>();
            foreach (string game in games)
            {
                string path;
                paths.TryGetValue(game, out path);
                EngineProfileGameState state;
                try
                {
                    state = EngineSync.GameState(game, path, statusOnly ? (Func<string, bool>)(id => ProfileBindsOf(id) > 0) : null);
                }
                catch (Exception ex)
                {
                    state = new EngineProfileGameState { Game = game };
                    state.Warnings.Add(WriteProblems.Text(ex));
                }
                int profileBinds = ProfileBindsOf(state.Game.Length > 0 ? state.Game : game);
                string status = profileBinds > 0 || state.Imported || state.Exported ? "profile" : state.GameJoystickBindCount > 0 ? "game" : "empty";
                // The wizard plans every game with a function table of its own (what engine games support shows as
                // "Setup wizard / Auto Assign"), the pad games included.
                bool derivedTable;
                bool planned = wizard.Contains(game) || (EngineGameSupport.FunctionRows(game, out derivedTable) > 0 && !derivedTable);
                list.Add(new Dictionary<string, object>
                {
                    { "Game", state.Game.Length > 0 ? state.Game : game }, { "Status", status }, { "Wizard", planned }, { "ConfigFound", state.ConfigPath.Length > 0 },
                    { "GameBinds", state.GameJoystickBindCount }, { "GameKeyboardBinds", state.GameBindCount - state.GameJoystickBindCount }, { "GameBindsRead", state.GameFilesRead },
                    { "ProfileBinds", profileBinds }, { "Imported", state.Imported }, { "Exported", state.Exported },
                    // The game's own stick binds per aircraft (DCS: per aircraft folder), for the per-aircraft question.
                    { "GameBindsByAircraft", state.GameJoystickBindsByPlane.ToDictionary(p => p.Key, p => (object)p.Value, StringComparer.OrdinalIgnoreCase) },
                    { "Warnings", state.Warnings.Cast<object>().ToList() }
                });
            }
            if (textOutput)
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("Setup Games: " + list.Count.ToString(CultureInfo.InvariantCulture));
                foreach (Dictionary<string, object> item in list)
                    sb.AppendLine("  - " + item["Game"] + " | " + item["Status"] + " | game binds " + ((bool)item["GameBindsRead"] ? item["GameBinds"].ToString() : "not read") + " | profile binds " + item["ProfileBinds"] +
                                  ((bool)item["Wizard"] ? string.Empty : " | no auto setup") + ((bool)item["ConfigFound"] ? string.Empty : " | no control files yet"));
                EmitPayload(sb.ToString(), outPath);
            }
            else
            {
                EmitPayload(MiniJson.Write(new Dictionary<string, object> { { "Games", list.Cast<object>().ToList() } }, false), outPath);
            }
            return 0;
        }

        // engine setup preview (--plan <plan.json> | --from-profile) [--game <id>] [--aircraft <key>] [--out-dir <folder>] [--light] [--width <px>] [--live-data]
        // [--grip <device>=<grip id>]... [--grip <device>@<aircraft>=<grip id>]... (--from-profile: the grips of the devices; an
        // aircraft flown with another grip shows that grip, EngineAircraftGrips):
        // (--live-data: instead of finished sheets, per device its drawing, callout sheet and row texts for the layout
        // window, which draws them itself and lights up the pressed input)
        // the layout preview window (docs/setup-wizard.md#layout-preview): the games and aircraft that have binds, and with
        // --aircraft and --out-dir one sheet per device (JoyPro's drawing with the function names of that aircraft, as setup
        // render draws them). --from-profile reads the profile's binds on the connected devices instead of a plan.
        // Read-only (the sheets go to --out-dir).
        private static int RunSetupPreview(List<string> args, string outPath, bool textOutput)
        {
            string planFile = PopOptionValue(args, "--plan");
            bool fromProfile = PopFlag(args, "--from-profile");
            string game = PopOptionValue(args, "--game") ?? string.Empty;
            string aircraft = PopOptionValue(args, "--aircraft") ?? string.Empty;
            string outDir = PopOptionValue(args, "--out-dir");
            bool light = PopFlag(args, "--light");
            bool liveData = PopFlag(args, "--live-data");
            int width = PopOptionInt(args, "--width", 1600);
            DrawingStyle optionStyle = DrawingStyle.FromOptions(args, DrawingStyle.FromSettings(DeviceCatalog.DataRoot(), true));
            if (optionStyle != null)
                EngineCalloutRenderer.ExportStyle = optionStyle;
            EngineSetupWizard.DeviceChoices previewChoices;
            string choiceError = ParseSetupDeviceChoices(args, out previewChoices);
            if (choiceError != null)
                return Fail(choiceError);
            if (args.Count > 0)
                return Fail("Unknown setup preview argument(s): " + string.Join(" ", args));
            if (fromProfile == !string.IsNullOrWhiteSpace(planFile))
                return Fail("setup preview needs --plan <plan.json> or --from-profile.");
            List<string> warnings = new List<string>();
            SetupPlan plan;
            if (fromProfile)
            {
                plan = EngineSetupWizard.ProfilePlan(warnings, previewChoices);
            }
            else
            {
                if (!File.Exists(NormalizePath(planFile)))
                    return Fail("The plan was not found: " + planFile);
                try
                {
                    plan = SetupPlanJson.Read(File.ReadAllText(NormalizePath(planFile), Encoding.UTF8));
                }
                catch (Exception ex)
                {
                    return Fail("The plan could not be read: " + WriteProblems.Text(ex));
                }
            }
            // Games and their aircraft with at least one placed function (DCS input layers are left out: they belong to
            // every aircraft).
            Dictionary<string, SetupAircraft> known;
            Dictionary<string, SetupFunction> functions;
            List<SetupCommand> commands;
            SetupCatalog.Load(EngineSetupWizard.FunctionsFolder(), new List<string>(), out functions, out known, out commands);
            Dictionary<string, SortedSet<string>> byGame = new Dictionary<string, SortedSet<string>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, int> placedOf = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (SetupPlanRelation relation in plan.Placed)
            {
                IEnumerable<SetupNode> nodes = relation.Nodes.Count > 0 ? relation.Nodes : relation.Aircraft.Select(a => new SetupNode { Aircraft = a, Game = GameOfAircraft(known, a) });
                foreach (SetupNode node in nodes)
                {
                    string g = string.IsNullOrWhiteSpace(node.Game) ? GameOfAircraft(known, node.Aircraft) : (EngineAutoGroup.IsDcs(node.Game) ? "DCS" : node.Game);
                    SetupAircraft plane;
                    if (string.IsNullOrWhiteSpace(node.Aircraft) || (known.TryGetValue(node.Aircraft, out plane) && plane.SharedLayer))
                        continue;
                    if (game.Length > 0 && !string.Equals(g, game, StringComparison.OrdinalIgnoreCase))
                        continue;
                    SortedSet<string> set;
                    if (!byGame.TryGetValue(g, out set))
                        byGame[g] = set = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
                    set.Add(node.Aircraft);
                    int count;
                    placedOf[node.Aircraft] = placedOf.TryGetValue(node.Aircraft, out count) ? count + 1 : 1;
                }
            }
            // (2.7.6) The aircraft a window opens on: the plan's first priority, else the one with the most functions
            // placed (never simply the first by name: "a-10a").
            Func<SortedSet<string>, string> firstOf = set => set
                .OrderBy(a =>
                {
                    SetupQuality q = plan.Quality.FirstOrDefault(x => string.Equals(x.Aircraft, a, StringComparison.OrdinalIgnoreCase));
                    return q != null && q.Tier >= 0 ? q.Tier : int.MaxValue;
                })
                // (the aircraft itself before its "_easy" variant, its seats and its AI menu)
                .ThenBy(a => AircraftGrouping.IsPseudoSeat(a) ? 2 : string.Equals(AircraftGrouping.ParentOf(a), a, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                .ThenByDescending(a => placedOf.TryGetValue(a, out int n) ? n : 0)
                .ThenBy(a => a, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault() ?? string.Empty;
            List<KeyValuePair<string, string>> sheets = new List<KeyValuePair<string, string>>();
            List<Dictionary<string, object>> live = new List<Dictionary<string, object>>();
            if (liveData && aircraft.Length > 0 && !string.IsNullOrWhiteSpace(outDir))
            {
                live = EngineSetupWizard.LiveData(plan, NormalizePath(outDir), aircraft, light, warnings);
            }
            else if (aircraft.Length > 0 && !string.IsNullOrWhiteSpace(outDir))
            {
                // The sheet's title names the aircraft's game: a plan made from the profile has no quality list.
                if (plan.Quality.All(q => !string.Equals(q.Aircraft, aircraft, StringComparison.OrdinalIgnoreCase)))
                    plan.Quality.Add(new SetupQuality { Aircraft = aircraft, Game = game.Length > 0 ? game : GameOfAircraft(known, aircraft) });
                sheets = EngineSetupWizard.Render(plan, NormalizePath(outDir), aircraft, light, width, warnings);
            }
            if (textOutput)
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("Setup Preview: " + (fromProfile ? "your profile" : "the plan"));
                foreach (KeyValuePair<string, SortedSet<string>> item in byGame.OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
                    sb.AppendLine("  - " + item.Key + ": " + string.Join(", ", item.Value));
                foreach (KeyValuePair<string, string> sheet in sheets)
                    sb.AppendLine("Sheet: " + sheet.Key + " => " + sheet.Value);
                foreach (string warning in warnings.Distinct())
                    sb.AppendLine("Warning: " + warning);
                EmitPayload(sb.ToString(), outPath);
            }
            else
            {
                EmitPayload(MiniJson.Write(new Dictionary<string, object>
                {
                    { "Source", fromProfile ? "profile" : "plan" },
                    { "Games", byGame.OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase).Select(g => (object)new Dictionary<string, object>
                        {
                            { "Game", g.Key }, { "Aircraft", g.Value.Cast<object>().ToList() },
                            // (2.7.6) the names a person reads, in the same order ("A-10A", never "a-10a")
                            { "Names", g.Value.Select(a => (object)EngineLayoutRenderer.HeaderPlane(g.Key, a)).ToList() },
                            { "First", firstOf(g.Value) }
                        }).ToList() },
                    { "Sheets", sheets.Select(s =>
                        {
                            SetupDevice device = plan.Devices.FirstOrDefault(d => d.Device == s.Key);
                            return (object)new Dictionary<string, object>
                            {
                                { "Device", s.Key }, { "Name", device != null ? EngineSetupWizard.ShortFor(plan, device, aircraft) : s.Key }, { "Role", device != null ? device.Role : string.Empty }, { "File", s.Value }
                            };
                        }).ToList() },
                    { "Devices", live.Cast<object>().ToList() },
                    { "Warnings", warnings.Distinct().Cast<object>().ToList() }
                }, false), outPath);
            }
            return 0;
        }

        private static string GameOfAircraft(Dictionary<string, SetupAircraft> known, string aircraft)
        {
            SetupAircraft plane;
            return known.TryGetValue(aircraft ?? string.Empty, out plane) && plane.Game.Length > 0 ? plane.Game : aircraft ?? string.Empty;
        }

        // Relations of the profile with a bind (device and input) and a command of the game.
        private static int ProfileBindsOf(string game)
        {
            int count = 0;
            foreach (KeyValuePair<string, Relation> pair in InternalDataManagement.AllRelations ?? new Dictionary<string, Relation>())
            {
                Relation relation = pair.Value;
                if (relation == null || relation.NODES == null)
                    continue;
                bool ofGame = relation.NODES.Any(n => n != null && (EngineAutoGroup.IsDcs(game) ? EngineAutoGroup.IsDcs(string.IsNullOrWhiteSpace(n.Game) ? "DCS" : n.Game) : string.Equals(n.Game, game, StringComparison.OrdinalIgnoreCase)));
                if (!ofGame)
                    continue;
                Bind bind;
                if (!InternalDataManagement.AllBinds.TryGetValue(pair.Key, out bind) || bind == null || string.IsNullOrWhiteSpace(bind.Joystick))
                    continue;
                string input = relation.ISAXIS ? bind.JAxis : bind.JButton;
                if (!string.IsNullOrWhiteSpace(input))
                    count++;
            }
            return count;
        }

        private static string ParseSetupDeviceChoices(List<string> args, out EngineSetupWizard.DeviceChoices choices)
        {
            choices = new EngineSetupWizard.DeviceChoices();
            foreach (string grip in PopOptionValues(args, "--grip"))
            {
                string error = EngineAircraftGrips.AddOption(grip, choices.Grips, choices.AircraftGrips);
                if (error != null)
                    return error;
            }
            foreach (string role in PopOptionValues(args, "--role"))
            {
                int split = role.LastIndexOf('=');
                if (split <= 0 || split == role.Length - 1)
                    return "--role expects \"<device or VID:PID>=<role>\" (" + string.Join(", ", SetupRoles.All) + ").";
                choices.Roles[role.Substring(0, split).Trim()] = role.Substring(split + 1).Trim().ToLowerInvariant();
            }
            choices.Added.AddRange(PopOptionValues(args, "--add-device"));
            return null;
        }

        private static List<string> SplitList(string value)
        {
            return (value ?? string.Empty).Split(new[] { ',', '|', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(v => v.Trim()).Where(v => v.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static List<string> SplitTier(string value)
        {
            return (value ?? string.Empty).Split(new[] { '|', '=' }, StringSplitOptions.RemoveEmptyEntries).Select(v => v.Trim()).Where(v => v.Length > 0).ToList();
        }
    }
}
