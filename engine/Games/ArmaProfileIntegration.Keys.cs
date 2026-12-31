using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace JoyPro.Engine.Games
{
    // Keyboard keys, mouse buttons and wheel steps of Arma 3 and Arma 2 / OA (docs/games/arma3.md, arma2.md "Input codes").
    // An action takes any number of keys, one key can be held with it. Written: only the lines of cataloged actions the
    // profile binds; in them only the keys JoyPro wrote or took over on import are replaced. Double taps, mouse clicks,
    // mouse movement and head tracking stay as they are.
    internal abstract partial class ArmaProfileIntegration : IGameKeyList, IGameKeyRules, IGameKeySwitch, IGameOwnershipTracking
    {
        public bool LeaveKeysOut { get; set; }
        public bool OneKeyPerFunction { get { return false; } }

        public GameKeyPress GamePress(GameKeyPress press)
        {
            return press;
        }

        // On foot, in a helicopter and in a plane the same key does different things; some functions share one by design.
        public bool KeysMeet(GameCatalog catalog, string actionId, GameKeyUse use)
        {
            if (vehicleCatalog != catalog)
            {
                vehiclesOfActions = Vehicles(catalog);
                vehicleCatalog = catalog;
            }
            return (WhereUsed(use.Action, vehiclesOfActions) & WhereUsed(actionId, vehiclesOfActions)) != 0 && !MayShareKey(use.Action, actionId);
        }

        private GameCatalog vehicleCatalog;
        private Dictionary<string, int> vehiclesOfActions;

        private const int MouseType = 0x01;
        private const int MouseAxisType = 0x10;
        private const int DoubleTap = 0x100;
        private const int MouseClick = 0x80;
        private const int WheelUpIndex = 4;
        private const int WheelDownIndex = 5;
        private const int MouseButtons = 8;
        // Where an action works, as bits: helicopter, plane, or not in an aircraft at all.
        private const int InAircraft = 3;
        private const int NotInAircraft = 4;

        // Type byte of a key held with another key: Arma 3 writes 0x13 (old profiles 0), Arma 2 / OA only 0.
        protected virtual int KeyComboType { get { return 0x00; } }
        // A wheel step with a held key: known from Arma 3 profiles only.
        protected virtual bool WheelCombos { get { return false; } }

        // The action groups of the game's config that are not used in an aircraft (Arma 3 config.bin, class
        // UserActionsConflictGroups >> ActionGroups: manBasic, manMoveGround, manMoveUnderwater, aimingHead, carMovement,
        // carFreelook, tank, seaGull, buldozer; UserActionGroups >> Submarine), and the cameras and Zeus.
        private static readonly string[] ElsewherePrefixes = { "Buld", "Seagull", "Submarine", "Car", "Swim", "Adjust", "AimHead", "Move", "Evasive", "Lean", "WalkRun", "Curator", "EditorCamera", "Camera" };
        private static readonly HashSet<string> ElsewhereActions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "AimUp", "AimDown", "AimLeft", "AimRight", "TurnLeft", "TurnRight", "Stand", "Crouch", "Prone", "TurnIn", "TurnOut",
            "TempRaiseWeapon", "ToggleRaiseWeapon", "Handgun", "Salute", "SitDown"
        };

        // Actions the game lets share a key (class UserActionsConflictGroups >> Exceptions).
        private static readonly string[][] SharedKeyActions =
        {
            new[] { "LookAround", "CommandWatch" }, new[] { "ShowMap", "HideMap" }, new[] { "LockTarget", "RevealTarget", "HoldBreath" },
            new[] { "LandGear", "LandGearUp" }, new[] { "ZoomIn", "ZoomInToggle" }, new[] { "ZoomOut", "ZoomOutToggle" },
            new[] { "DefaultAction", "ActionContext", "ActionFreeLook" }, new[] { "GunElevUp", "ZeroingUp", "HeliUp", "SeagullUp" },
            new[] { "GunElevDown", "ZeroingDown", "HeliDown", "SeagullDown" }, new[] { "AutoHover", "AutoHoverCancel" },
            new[] { "VehicleTurbo", "GunElevSlow" }
        };

        // ---- codes -----------------------------------------------------------------------------------------------------

        // A key or mouse code of the profile; false for joystick, mouse movement, head tracking and unknown codes.
        // kind: "" plain, "2x" double tap, "click" (mouse button pressed and released).
        internal static bool TryDecodeKey(int code, out GameKeyPress press, out string kind)
        {
            press = new GameKeyPress();
            kind = string.Empty;
            uint value = unchecked((uint)code);
            int held = (int)(value >> 24);
            int type = (int)((value >> 16) & 0xFF);
            int low = (int)(value & 0xFFFF);
            if (held != 0)
            {
                // With a held key bit 0x10 marks the combination; without it the same types mean a single input.
                string name = GameKeyCodes.NameFromDik(held);
                if (type == 0x11)
                    type = MouseType;
                else if (type == 0x13)
                    type = 0;
                else if (type != 0 && type != MouseAxisType)
                    return false;
                press.Modifiers.Add(name.Length > 0 ? name : UnknownKey(held));
            }
            switch (type)
            {
                case 0:
                    if (low == 0 || low >= 2 * DoubleTap)
                        return false;
                    if (low >= DoubleTap)
                        kind = "2x";
                    string key = GameKeyCodes.NameFromDik(low & 0xFF);
                    press.Input = key.Length > 0 ? key : UnknownKey(low & 0xFF);
                    return true;
                case MouseType:
                    if ((low & 0x7F) >= MouseButtons || low >= 2 * DoubleTap)
                        return false;
                    kind = (low & DoubleTap) != 0 ? "2x" : (low & MouseClick) != 0 ? "click" : string.Empty;
                    press.Mouse = true;
                    press.Input = GameKeyInputs.MouseButton(low & 0x7F);
                    return true;
                case MouseAxisType:
                    if (low != WheelUpIndex && low != WheelDownIndex)
                        return false;
                    press.Mouse = true;
                    press.Input = low == WheelUpIndex ? GameKeyInputs.WheelUp : GameKeyInputs.WheelDown;
                    return true;
                default:
                    return false;
            }
        }

        private static string UnknownKey(int dik)
        {
            return "Key" + dik.ToString(CultureInfo.InvariantCulture);
        }

        private static bool HasName(GameKeyPress press)
        {
            int dik;
            return (press.Mouse || GameKeyCodes.TryGetDik(press.Input, out dik)) && press.Modifiers.All(m => GameKeyCodes.TryGetDik(m, out dik));
        }

        // The code the game writes for a key press; the text says why there is none.
        private string EncodeKey(GameKeyPress press, out int code)
        {
            code = 0;
            if (press.Modifiers.Count > 1)
                return DisplayName + " takes one held key with another input, not " + press.Modifiers.Count.ToString(CultureInfo.InvariantCulture) + ".";
            int held = 0;
            if (press.Modifiers.Count == 1)
                GameKeyCodes.TryGetDik(press.Modifiers[0], out held);
            int type;
            int low;
            if (!press.Mouse)
            {
                GameKeyCodes.TryGetDik(press.Input, out low);
                if (low == held)
                    return "the key cannot be held with itself.";
                type = held == 0 ? 0 : KeyComboType;
            }
            else if (GameKeyInputs.TryMouseButton(press.Input, out low))
            {
                if (low >= MouseButtons)
                    return DisplayName + " knows only the first " + MouseButtons.ToString(CultureInfo.InvariantCulture) + " mouse buttons.";
                type = held == 0 ? MouseType : 0x11;
            }
            else
            {
                if (held != 0 && !WheelCombos)
                    return DisplayName + " has no known form for a held key with the mouse wheel.";
                low = press.Input == GameKeyInputs.WheelUp ? WheelUpIndex : WheelDownIndex;
                type = MouseAxisType;
            }
            code = unchecked((int)(((uint)held << 24) | ((uint)type << 16) | (uint)low));
            return string.Empty;
        }

        // The profile's plain key code with this token, null when none (an old and a new form of a combination are the same).
        private static int? CodeOf(IEnumerable<int> codes, string token)
        {
            foreach (int code in codes)
            {
                if (PlainToken(code) == token)
                    return code;
            }
            return null;
        }

        private static string PlainToken(int code)
        {
            GameKeyPress press;
            string kind;
            return TryDecodeKey(code, out press, out kind) && kind.Length == 0 ? press.Token : null;
        }

        // ---- read ------------------------------------------------------------------------------------------------------

        private void ReadKeys(ArmaProfile profile, GameCatalog catalog, GameScanResult result)
        {
            int left = 0;
            foreach (GameAction action in catalog.Actions.Where(a => !a.IsAxis))
            {
                ArmaKeyLine line = profile.FindKey(action.Id);
                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (int code in line == null ? new List<int>() : line.Codes)
                {
                    GameKeyPress press;
                    string kind;
                    if (!TryDecodeKey(code, out press, out kind))
                        continue;
                    if (kind.Length > 0 || !HasName(press))
                    {
                        left++;
                        continue;
                    }
                    if (!seen.Add(press.Token))
                        continue;
                    result.Bindings.Add(new GameInputBinding
                    {
                        ActionId = action.Id,
                        Device = press.Mouse ? GameKeyInputs.MouseDevice : GameKeyInputs.Keyboard,
                        Input = press.Input,
                        Reformers = GameKeyInputs.Reformers(press.Modifiers)
                    });
                }
            }
            if (left > 0)
                result.Warnings.Add(left.ToString(CultureInfo.InvariantCulture) + " key(s) of " + DisplayName + " not read: double taps and mouse clicks have no counterpart in JoyPro. They stay as they are.");
        }

        public List<GameKeyUse> ReadGameKeys(string configPath, GameCatalog catalog, List<string> warnings)
        {
            List<GameKeyUse> keys = new List<GameKeyUse>();
            Dictionary<string, string> titles;
            Dictionary<string, List<int>> defaults = GameDefaults(warnings, out titles);
            ArmaProfile profile = null;
            List<string> errors = new List<string>();
            if (string.IsNullOrWhiteSpace(configPath) || !ArmaProfile.TryLoad(configPath, DisplayName, errors, out profile))
                warnings.AddRange(errors);
            if (defaults.Count == 0)
                warnings.Add("The default keys of " + DisplayName + " are not known: they are read from the installed game, which was not found.");

            Dictionary<string, int> vehicles = Vehicles(catalog);
            Dictionary<string, HashSet<string>> owned = string.IsNullOrWhiteSpace(configPath) ? new Dictionary<string, HashSet<string>>() : GameOwnershipStore.Load(configPath, null);
            List<string> names = profile == null ? new List<string>() : profile.KeyLines.Select(l => l.Name).ToList();
            names.AddRange(defaults.Keys.Where(d => !names.Contains(d, StringComparer.OrdinalIgnoreCase)));
            foreach (string name in names.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                ArmaKeyLine line = profile == null ? null : profile.FindKey(name);
                List<int> standard;
                defaults.TryGetValue(name, out standard);
                List<int> current = line != null ? line.Codes : standard;
                GameAction action = catalog.Find(name);
                List<GameKeyUse> uses = new List<GameKeyUse>();
                foreach (int code in current ?? new List<int>())
                    AddKeyUse(uses, code, false);
                foreach (int code in standard ?? new List<int>())
                    AddKeyUse(uses, code, true);
                foreach (GameKeyUse use in uses)
                {
                    use.Action = action != null ? action.Id : name;
                    use.Title = ArmaGameData.Title(titles, name) ?? (action != null ? action.Title : Humanize(name));
                    use.CanChange = action != null && !action.IsAxis;
                    use.IsJoyPro = action != null && GameOwnershipStore.Contains(owned, action.Id, GameKeyInputs.Token(use.Device, use.Input, use.Modifiers));
                    int where = WhereUsed(name, vehicles);
                    use.Context = where == 1 ? "Helicopter" : where == 2 ? "Plane" : where == NotInAircraft ? "Not in aircraft" : string.Empty;
                }
                keys.AddRange(uses);
            }
            return keys;
        }

        private static void AddKeyUse(List<GameKeyUse> uses, int code, bool isDefault)
        {
            GameKeyPress press;
            string kind;
            if (!TryDecodeKey(code, out press, out kind))
                return;
            GameKeyUse use = new GameKeyUse
            {
                Device = press.Mouse ? GameKeyInputs.MouseDevice : GameKeyInputs.Keyboard,
                Input = press.Input,
                Modifiers = press.Modifiers,
                Press = kind
            };
            GameKeyUse same = uses.FirstOrDefault(u => u.SamePress(use));
            if (same == null)
                uses.Add(same = use);
            if (isDefault)
                same.IsDefault = true;
            else
                same.IsCurrent = true;
        }

        // The game's default codes per action (joystick codes left out) and its action titles, from the installed game;
        // empty when it is not installed.
        private Dictionary<string, List<int>> GameDefaults(List<string> warnings, out Dictionary<string, string> titles)
        {
            titles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, List<int>> defaults = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
            GameInstall install = GameInstalls.Find(GameId, warnings);
            if (install == null || !install.Installed || string.IsNullOrWhiteSpace(install.InstallPath))
                return defaults;
            foreach (string pbo in ConfigPbos)
            {
                Dictionary<string, List<object>> arrays = ArmaGameData.ConfigArrays(ArmaGameData.ReadPboFile(Path.Combine(install.InstallPath, pbo), "config.bin", warnings), DefaultKeysClass);
                if (arrays == null)
                    continue;
                foreach (KeyValuePair<string, List<object>> entry in arrays)
                {
                    List<int> codes = new List<int>();
                    foreach (object value in entry.Value)
                    {
                        // Joystick defaults are texts like "STICK_AXIS+8+0": no keys.
                        if (value is string && ((string)value).StartsWith("STICK", StringComparison.OrdinalIgnoreCase))
                            continue;
                        int code;
                        if (TryDefaultCode(value, out code))
                            codes.Add(code);
                        else
                            warnings.Add(DisplayName + ": a default key of '" + entry.Key + "' has a form JoyPro does not know.");
                    }
                    defaults[entry.Key] = codes;
                }
                break;
            }
            foreach (string pbo in LanguagePbos)
            {
                titles = ArmaGameData.ActionTitles(ArmaGameData.ReadPboFile(Path.Combine(install.InstallPath, pbo), "stringtable.xml", warnings));
                if (titles.Count > 0)
                    break;
            }
            return defaults;
        }

        // A default of the config: a code, a sum in text ("256+0x11", "(0x00100000 + 4)") or a pair {held key, input}.
        private bool TryDefaultCode(object value, out int code)
        {
            code = 0;
            if (value is int)
            {
                code = (int)value;
                return true;
            }
            string text = value as string;
            if (text != null)
            {
                foreach (string raw in text.Replace("(", string.Empty).Replace(")", string.Empty).Split('+'))
                {
                    string part = raw.Trim();
                    int number;
                    bool hex = part.StartsWith("0x", StringComparison.OrdinalIgnoreCase);
                    if (!int.TryParse(hex ? part.Substring(2) : part, hex ? NumberStyles.AllowHexSpecifier : NumberStyles.None, CultureInfo.InvariantCulture, out number))
                        return false;
                    code += number;
                }
                return true;
            }
            List<object> pair = value as List<object>;
            int held;
            int main;
            if (pair == null || pair.Count != 2 || !TryDefaultCode(pair[0], out held) || !TryDefaultCode(pair[1], out main) || held < 1 || held > 0xFF)
                return false;
            int type = (main >> 16) & 0xFF;
            type = type == 0 ? KeyComboType : type == MouseType ? 0x11 : type;
            code = unchecked((int)(((uint)held << 24) | ((uint)type << 16) | ((uint)main & 0xFFFF)));
            return true;
        }

        // ---- contexts --------------------------------------------------------------------------------------------------

        // Cataloged game action (the halves of an Axis.* relation) -> vehicle bits.
        private Dictionary<string, int> Vehicles(GameCatalog catalog)
        {
            Dictionary<string, int> vehicles = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (GameAction action in catalog.Actions)
            {
                Composite composite;
                int vehicle = VehicleOf(action.Category);
                string[] names = CompositeAxes.TryGetValue(action.Id, out composite) ? new[] { composite.Negative, composite.Positive } : new[] { action.Id };
                foreach (string name in names)
                    vehicles[name] = vehicles.ContainsKey(name) ? vehicles[name] | vehicle : vehicle;
            }
            return vehicles;
        }

        private static int WhereUsed(string action, Dictionary<string, int> vehicles)
        {
            int vehicle;
            if (vehicles.TryGetValue(action, out vehicle))
                return vehicle;
            return ElsewhereActions.Contains(action) || ElsewherePrefixes.Any(p => action.StartsWith(p, StringComparison.OrdinalIgnoreCase)) ? NotInAircraft : InAircraft;
        }

        private static bool MayShareKey(string one, string other)
        {
            return SharedKeyActions.Any(g => g.Contains(one, StringComparer.OrdinalIgnoreCase) && g.Contains(other, StringComparer.OrdinalIgnoreCase));
        }

        // ---- write -----------------------------------------------------------------------------------------------------

        private sealed class WantedKey
        {
            public GameInputBinding Binding;
            public string Action;
            public string Token;
            public int Code;
        }

        // newLines: actions whose line the joystick part of this export added (the game used its defaults before).
        // Returns the new ownership, null when there is nothing to keep.
        private Dictionary<string, HashSet<string>> WriteKeys(ArmaProfile profile, List<GameInputBinding> bindings, GameExportRequest request, HashSet<string> newLines, GameIoResult result)
        {
            Dictionary<string, HashSet<string>> owned = GameOwnershipStore.Load(request.ConfigPath, result.Warnings);
            Dictionary<string, int> vehicles = Vehicles(request.Catalog);
            Dictionary<string, List<int>> defaults = null;
            Func<string, List<int>> defaultKeys = name =>
            {
                Dictionary<string, string> titles;
                defaults = defaults ?? GameDefaults(result.Warnings, out titles);
                List<int> codes;
                return defaults.TryGetValue(name, out codes) ? codes : null;
            };

            List<WantedKey> wanted = new List<WantedKey>();
            HashSet<string> incomplete = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (GameInputBinding binding in bindings)
            {
                GameKeyPress press;
                int code = 0;
                GameAction action = request.Catalog.Find(binding.ActionId);
                Composite composite;
                string reason = action == null ? "not in the " + DisplayName + " catalog."
                    : CompositeAxes.TryGetValue(action.Id, out composite) ? "a key cannot move an axis" + (composite.SameAction ? "." : "; bind " + composite.Negative + " and " + composite.Positive + " instead.")
                    : string.Empty;
                if (reason.Length == 0)
                    reason = GameKeyInputs.TryRead(binding, out press);
                else
                    press = null;
                if (reason.Length == 0)
                    reason = EncodeKey(press, out code);
                if (reason.Length == 0 && (profile.FindKey(action.Id) == null || newLines.Contains(action.Id)) && defaultKeys(action.Id) == null)
                    reason = "the profile has no line for this action, so the game uses its default keys, which JoyPro could not read from the installed game. Change a control in " + DisplayName + " under Controls, confirm with OK and export again.";
                if (reason.Length > 0)
                {
                    result.BindingsSkipped++;
                    incomplete.Add(binding.ActionId ?? string.Empty);
                    result.Warnings.Add("Relation '" + binding.RelationName + "' (" + binding.ActionId + "): " + reason);
                    continue;
                }
                wanted.Add(new WantedKey { Binding = binding, Action = action.Id, Token = press.Token, Code = code });
            }

            // Every action with its keys now; a line the profile lacks holds the defaults (when known).
            Dictionary<string, List<int>> current = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
            foreach (ArmaKeyLine line in profile.KeyLines.Where(l => !current.ContainsKey(l.Name)))
                current[line.Name] = new List<int>(line.Codes);
            foreach (string action in wanted.Select(w => w.Action).Distinct(StringComparer.OrdinalIgnoreCase).ToList())
            {
                bool added = newLines.Contains(action);
                if (current.ContainsKey(action) && !added)
                    continue;
                List<int> codes = new List<int>(defaultKeys(action));
                codes.AddRange(added ? current[action].Where(c => !codes.Contains(c)) : new List<int>());
                current[action] = codes;
            }

            // Cataloged actions without a line use their defaults as well: they hold their keys like the others.
            if (wanted.Count > 0 && request.Catalog.Actions.Any(c => !c.IsAxis && !current.ContainsKey(c.Id)))
            {
                defaultKeys(string.Empty);
                foreach (KeyValuePair<string, List<int>> entry in defaults.Where(d => !current.ContainsKey(d.Key)).ToList())
                    current[entry.Key] = new List<int>(entry.Value);
            }

            HashSet<string> wants = new HashSet<string>(wanted.Select(w => w.Action + "\n" + w.Token), StringComparer.OrdinalIgnoreCase);
            List<WantedKey> accepted = new List<WantedKey>();
            List<KeyValuePair<string, int>> displaced = new List<KeyValuePair<string, int>>();
            foreach (WantedKey want in wanted)
            {
                string holder = string.Empty;
                List<KeyValuePair<string, int>> taken = new List<KeyValuePair<string, int>>();
                if (CodeOf(current[want.Action], want.Token) == null)
                {
                    foreach (KeyValuePair<string, List<int>> other in current)
                    {
                        int? code = CodeOf(other.Value, want.Token);
                        if (code == null || string.Equals(other.Key, want.Action, StringComparison.OrdinalIgnoreCase) || (WhereUsed(other.Key, vehicles) & WhereUsed(want.Action, vehicles)) == 0 ||
                            MayShareKey(other.Key, want.Action) || wants.Contains(other.Key + "\n" + want.Token))
                            continue;
                        GameAction action = request.Catalog.Find(other.Key);
                        bool changeable = action != null && !action.IsAxis;
                        // A key JoyPro wrote or took over follows the profile; a key of the game's own only when asked.
                        if (request.Mode != GameExportMode.Add && changeable && (request.TakesKey(want.Binding, action.Id, string.Empty) || 
                                                                                      GameOwnershipStore.Contains(owned, action.Id, want.Token) && request.OwnKeyLeaves(action.Id, GameKeyCheck.PressOf(want.Binding.Device, want.Binding.Input, want.Binding.Reformers), string.Empty)))
                            taken.Add(new KeyValuePair<string, int>(other.Key, code.Value));
                        else
                            holder = (action != null ? action.Title : Humanize(other.Key)) + (changeable ? string.Empty : " (JoyPro does not change this one)");
                    }
                }
                if (holder.Length > 0)
                {
                    result.SkippedTakenInputs.Add(GameKeyInputs.Skipped(GameId, want.Binding, holder, string.Empty, request.Catalog));
                    result.BindingsSkipped++;
                    incomplete.Add(want.Action);
                    continue;
                }
                foreach (KeyValuePair<string, int> loss in taken.Where(t => !displaced.Contains(t)))
                {
                    displaced.Add(loss);
                    GameAction action = request.Catalog.Find(loss.Key);
                    result.Warnings.Add("Relation '" + want.Binding.RelationName + "' (" + want.Action + ") took " + want.Token.Substring(want.Token.IndexOf('|') + 1).Replace("+", " + ") + " from '" + action.Title + "' (" + action.Id + ").");
                }
                accepted.Add(want);
                result.BindingsWritten++;
            }

            foreach (IGrouping<string, WantedKey> group in accepted.GroupBy(w => w.Action, StringComparer.OrdinalIgnoreCase))
            {
                List<int> codes = current[group.Key];
                HashSet<string> mine;
                // The bind moved: its old keys go, the ones the user added in the game stay.
                if (request.Mode != GameExportMode.Add && !incomplete.Contains(group.Key) && owned.TryGetValue(group.Key, out mine))
                {
                    HashSet<string> gone = new HashSet<string>(mine.Where(t => !group.Any(w => string.Equals(w.Token, t, StringComparison.OrdinalIgnoreCase))), StringComparer.OrdinalIgnoreCase);
                    codes.RemoveAll(c => gone.Contains(PlainToken(c) ?? string.Empty));
                    mine.ExceptWith(gone);
                }
                foreach (WantedKey want in group)
                {
                    if (CodeOf(codes, want.Token) == null)
                        codes.Add(want.Code);
                    GameOwnershipStore.Add(owned, want.Action, want.Token);
                }
            }
            foreach (KeyValuePair<string, int> loss in displaced)
            {
                current[loss.Key].Remove(loss.Value);
                HashSet<string> tokens;
                if (owned.TryGetValue(loss.Key, out tokens))
                    tokens.Remove(PlainToken(loss.Value));
            }
            foreach (string action in accepted.Select(w => w.Action).Concat(displaced.Select(d => d.Key)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                ArmaKeyLine line = profile.FindKey(action);
                if (line == null)
                    profile.AppendKey(action, current[action]);
                else if (!current[action].SequenceEqual(line.Codes))
                    profile.SetCodes(line, current[action]);
            }
            return accepted.Count > 0 || displaced.Count > 0 ? owned : null;
        }

        public void RecordImport(string configPath, List<GameInputBinding> applied, GameDeviceDirectory devices, GameIoResult result)
        {
            List<GameInputBinding> keys = applied.Where(b => b.IsKeyOrMouse).ToList();
            if (keys.Count == 0)
                return;
            Dictionary<string, HashSet<string>> owned = GameOwnershipStore.Load(configPath, result.Warnings);
            foreach (GameInputBinding binding in keys)
            {
                GameKeyPress press;
                if (GameKeyInputs.TryRead(binding, out press).Length == 0)
                    GameOwnershipStore.Add(owned, binding.ActionId, press.Token);
            }
            GameOwnershipStore.Save(configPath, GameId, owned);
        }
    }
}
