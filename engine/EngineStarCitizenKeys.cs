using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using JoyPro.Engine.Games;

namespace JoyPro.Engine
{
    // Star Citizen: the profile's keys and mouse buttons against the game's own (GameKeyCheck): the rebinds of the ship
    // controls in actionmaps.xml and, where an action has none, the default of the game's defaultProfile.xml (catalog).
    // The game itself puts one key on functions of several action maps, so a default only counts inside its own map; a key
    // the user set counts everywhere on the ship.
    internal static partial class EngineStarCitizen
    {
        private const string KeyOwner = "key:";

        // The default input of an action: an attribute of the game's defaultProfile.xml, a child element of JoyPro's
        // catalog. " " and "" are no input, nor are the 0/1 flags of the mouse ("0" and "1" are keys, too).
        internal static string DefaultInput(XElement action, string attribute, string element)
        {
            XElement child = action.Elements().FirstOrDefault(e => e.Name.LocalName.Equals(element, StringComparison.OrdinalIgnoreCase));
            string value = (child != null ? (string)child.Attribute("input") : (string)action.Attribute(attribute)) ?? string.Empty;
            value = value.Trim();
            return attribute != "keyboard" && (value == "0" || value == "1") ? string.Empty : value;
        }

        // "engine keys check": what an export would do with the profile's keys. Reads only.
        internal static GameKeyPlan CheckKeys(string rootOrPath, bool replaceGameKeys, List<string> warnings, out int keys, out string reason)
        {
            EngineStarCitizenExportResult result = Export(rootOrPath, "merge-overwrite", new EngineStarCitizenExportOptions { IncludeKeyboard = true, ReplaceGameKeys = replaceGameKeys, PlanOnly = true });
            keys = result.KeyPlan == null ? 0 : result.KeyPlan.Checked;
            reason = result.Errors.Count == 0 ? string.Empty : "Star Citizen: " + string.Join(" ", result.Errors);
            warnings.AddRange(result.Warnings);
            return result.KeyPlan;
        }

        // "lalt+g", "f6+lalt" (the game's own order varies), "mouse1", "mwheel_up"; null for anything else.
        private static GameKeyPress PressOf(string body, Dictionary<string, string> scToDx)
        {
            List<string> tokens = (body ?? string.Empty).Split('+').Select(t => t.Trim()).Where(t => t.Length > 0).ToList();
            if (tokens.Count == 0)
                return null;
            string main = tokens.LastOrDefault(t => !HeldKeys.Contains(t)) ?? tokens[tokens.Count - 1];
            tokens.Remove(main);
            string device = DeviceKinds.Mouse;
            string input;
            int button;
            if (main.StartsWith("mouse", StringComparison.OrdinalIgnoreCase) && int.TryParse(main.Substring(5), out button) && button > 0)
                input = GameKeyInputs.MouseButton(button - 1);
            else if (string.Equals(main, "mwheel_up", StringComparison.OrdinalIgnoreCase))
                input = GameKeyInputs.WheelUp;
            else if (string.Equals(main, "mwheel_down", StringComparison.OrdinalIgnoreCase))
                input = GameKeyInputs.WheelDown;
            else
            {
                device = DeviceKinds.Keyboard;
                TryConvertScTokenToJoyPro("kb", main, scToDx, out input);
            }
            List<string> held = new List<string>();
            foreach (string token in tokens)
            {
                string key;
                if (!TryConvertScTokenToJoyPro("kb", token, scToDx, out key))
                    return null;
                held.Add(Il2LegacyInput.KeyboardReformer(key));
            }
            return GameKeyCheck.PressOf(device, input, held);
        }

        private static readonly HashSet<string> HeldKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "lalt", "ralt", "lctrl", "rctrl", "lshift", "rshift" };

        private static string BodyOf(string input)
        {
            int split = (input ?? string.Empty).IndexOf('_');
            return split < 0 ? string.Empty : input.Substring(split + 1).Trim();
        }

        private static bool IsKeyType(string type)
        {
            return type == "kb" || type == "mo";
        }

        private static GameKeyPlan PlanKeys(ScActionmapsDocument document, Dictionary<string, ScCatalogAction> catalog, Dictionary<string, Dictionary<string, ScWantedRebind>> wanted,
                                            StarCitizenExportMode mode, bool replaceGameKeys)
        {
            Dictionary<string, string> scToDx = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            LoadKeyboardConversion(scToDx, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), new List<string>());
            List<WantedGameKey> keys = new List<WantedGameKey>();
            foreach (KeyValuePair<string, Dictionary<string, ScWantedRebind>> entry in wanted)
            {
                foreach (KeyValuePair<string, ScWantedRebind> want in entry.Value.Where(t => IsKeyType(t.Key)))
                {
                    GameKeyPress press = PressOf(BodyOf(want.Value.Input), scToDx);
                    if (press != null)
                        keys.Add(new WantedGameKey { Relation = want.Value.RelationName ?? string.Empty, ActionId = entry.Key, Action = want.Value.State.Title ?? entry.Key, Press = press, Context = want.Value.State.Category ?? string.Empty, Source = want.Value });
                }
            }
            if (keys.Count == 0)
                return new GameKeyPlan();
            GameKeyPlan plan = GameKeyCheck.Plan(StarCitizenGame, "Star Citizen", UsesOf(document, catalog, scToDx), keys, replaceGameKeys ? GameKeyAnswer.Replace : GameKeyAnswer.Keep, true, mode == StarCitizenExportMode.Add);
            plan.Checked = keys.Count;
            return plan;
        }

        // The ship controls' keys: the rebinds of actionmaps.xml (rootOrPath, may be missing) and the defaults of the catalog.
        internal static List<GameKeyUse> KeyUsesOf(string rootOrPath, List<string> warnings)
        {
            Dictionary<string, ScOptionGroupInfo> optionTree;
            Dictionary<string, ScCatalogAction> catalog = LoadCatalog(warnings, out optionTree);
            Dictionary<string, string> scToDx = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            LoadKeyboardConversion(scToDx, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), new List<string>());
            ScProfilePaths paths = ResolveProfilePaths(rootOrPath, null, true, new List<string>());
            ScActionFileData data = new ScActionFileData();
            bool known = paths.IsValid && TryReadActionFile(paths.ActionmapsFile, warnings, out data);
            return UsesOf(known ? ScActionmapsDocument.Open(paths.ActionmapsFile, true, data) : null, catalog, scToDx);
        }

        private static List<GameKeyUse> UsesOf(ScActionmapsDocument document, Dictionary<string, ScCatalogAction> catalog, Dictionary<string, string> scToDx)
        {
            List<GameKeyUse> uses = new List<GameKeyUse>();
            HashSet<string> rebound = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (XElement action in document == null ? new XElement[0] : document.ShipActions())
            {
                string key = BuildNodeKey((string)action.Parent.Attribute("name"), (string)action.Attribute("name"));
                foreach (XElement rebind in action.Elements("rebind").Where(r => IsKeyType(RebindType(r))))
                {
                    rebound.Add(RebindType(rebind) + "|" + key);
                    AddUse(uses, key, catalog, BodyOf(RebindInput(rebind)), scToDx, string.Empty, false);
                }
            }
            foreach (KeyValuePair<string, ScCatalogAction> entry in catalog.Where(c => IsFlightMap(c.Value.Category)))
            {
                if (!rebound.Contains("kb|" + entry.Key))
                    AddUse(uses, entry.Key, catalog, entry.Value.DefaultKeyboard, scToDx, entry.Value.Category, true);
                if (!rebound.Contains("mo|" + entry.Key))
                    AddUse(uses, entry.Key, catalog, entry.Value.DefaultMouse, scToDx, entry.Value.Category, true);
            }
            return uses;
        }

        private static void AddUse(List<GameKeyUse> uses, string key, Dictionary<string, ScCatalogAction> catalog, string body, Dictionary<string, string> scToDx, string context, bool isDefault)
        {
            GameKeyPress press = string.IsNullOrWhiteSpace(body) ? null : PressOf(body, scToDx);
            if (press == null)
                return;
            ScCatalogAction item;
            uses.Add(new GameKeyUse
            {
                Action = key, Title = catalog.TryGetValue(key, out item) && !string.IsNullOrWhiteSpace(item.Title) ? item.Title : key, Device = press.Mouse ? DeviceKinds.Mouse : DeviceKinds.Keyboard,
                Input = press.Input, Modifiers = press.Modifiers.ToList(), IsCurrent = true, IsDefault = isDefault, Context = context, CanChange = true
            });
        }

        // The game's functions that gave up their key: the rebind goes, a default is switched off with an empty rebind
        // ("kb1_ ", as the game's menu clears one), a moved function gets its new key. Clean also takes the keys JoyPro
        // wrote for actions the profile has on no key any more.
        private static void ReleaseKeys(ScActionmapsDocument document, Dictionary<string, ScCatalogAction> catalog, GameKeyPlan plan, Dictionary<string, Dictionary<string, ScWantedRebind>> wanted,
                                        StarCitizenExportMode mode, Dictionary<string, HashSet<string>> ownedBefore, bool includeKeyboard, EngineStarCitizenExportResult result)
        {
            Dictionary<string, string> scToDx = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> dxToSc = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            LoadKeyboardConversion(scToDx, dxToSc, new List<string>());
            foreach (IGrouping<string, GameKeyConflict> function in plan.Conflicts.Where(c => c.Effect != GameKeyAnswer.Keep).GroupBy(c => c.GameActionId, StringComparer.OrdinalIgnoreCase))
            {
                ScCatalogAction item;
                catalog.TryGetValue(function.Key, out item);
                string[] parts = function.Key.Split(new[] { "___", "|" }, StringSplitOptions.None);
                string category = item != null ? item.Category : parts[0];
                string id = item != null ? item.Id : parts[parts.Length - 1];
                XElement action = document.FindAction(category, id);
                foreach (GameKeyConflict conflict in function)
                {
                    GameKeyMove move = plan.Moves.FirstOrDefault(m => string.Equals(m.GameActionId, function.Key, StringComparison.OrdinalIgnoreCase) && string.Equals(m.From, conflict.Press, StringComparison.OrdinalIgnoreCase));
                    foreach (string type in new[] { "kb", "mo" })
                    {
                        XElement rebind = action == null ? null : action.Elements("rebind").FirstOrDefault(r => RebindType(r) == type);
                        string standard = item == null ? string.Empty : type == "kb" ? item.DefaultKeyboard : item.DefaultMouse;
                        GameKeyPress press = PressOf(rebind != null ? BodyOf(RebindInput(rebind)) : standard, scToDx);
                        if (press == null || !string.Equals(press.Token, conflict.Press, StringComparison.OrdinalIgnoreCase))
                            continue;
                        string now = move == null || move.To.Mouse != (type == "mo") ? string.Empty : TokenOf(move.To, dxToSc);
                        string input = type + "1_" + (now.Length > 0 ? now : " ");
                        if (now.Length == 0 && string.IsNullOrWhiteSpace(standard) && rebind != null)
                            ScActionmapsDocument.RemoveWithIndent(rebind);
                        else if (rebind != null)
                            rebind.SetAttributeValue("input", input);
                        else
                            document.AddRebind(action = action ?? document.FindOrCreateAction(category, id, item == null ? id : item.Title, item != null && item.IsAxis), input);
                        // (a mouse button moved to a key, or the other way round: the other slot of the action)
                        if (move != null && now.Length == 0 && TokenOf(move.To, dxToSc).Length > 0)
                        {
                            string other = move.To.Mouse ? "mo" : "kb";
                            action = action ?? document.FindOrCreateAction(category, id, item == null ? id : item.Title, item != null && item.IsAxis);
                            XElement slot = action.Elements("rebind").FirstOrDefault(r => RebindType(r) == other);
                            if (slot != null)
                                slot.SetAttributeValue("input", other + "1_" + TokenOf(move.To, dxToSc));
                            else
                                document.AddRebind(action, other + "1_" + TokenOf(move.To, dxToSc));
                        }
                        result.MergeConflictsOverwritten++;
                    }
                }
                if (action != null && !action.Elements().Any())
                    document.RemoveEmptyAction(action);
            }

            // (a profile without any key leaves the keyboard alone: JoyPro's mark can come from another profile)
            if (mode != StarCitizenExportMode.Clean || !includeKeyboard || !wanted.Values.Any(types => types.Keys.Any(IsKeyType)))
                return;
            foreach (XElement action in document.ShipActions().ToList())
            {
                string key = BuildNodeKey((string)action.Parent.Attribute("name"), (string)action.Attribute("name"));
                Dictionary<string, ScWantedRebind> types;
                wanted.TryGetValue(key, out types);
                foreach (XElement rebind in action.Elements("rebind").Where(r => IsKeyType(RebindType(r))).ToList())
                {
                    if ((types != null && types.ContainsKey(RebindType(rebind))) || !GameOwnershipStore.Contains(ownedBefore, KeyOwner + key, RebindInput(rebind)))
                        continue;
                    ScActionmapsDocument.RemoveWithIndent(rebind);
                    result.MergeConflictsOverwritten++;
                }
                if (!action.Elements().Any())
                    document.RemoveEmptyAction(action);
            }
        }

        private static string TokenOf(GameKeyPress press, Dictionary<string, string> dxToSc)
        {
            List<string> tokens = new List<string>();
            foreach (string key in press.Modifiers)
            {
                string token;
                if (!TryConvertJoyProTokenToSc("kb", key, dxToSc, out token))
                    return string.Empty;
                tokens.Add(token);
            }
            string main;
            if (press.Mouse)
                main = MouseTokenToSc(press.Input);
            else if (!TryConvertJoyProTokenToSc("kb", press.Input, dxToSc, out main))
                return string.Empty;
            tokens.Add(main);
            return main.Length == 0 ? string.Empty : string.Join("+", tokens);
        }

        // The key and mouse rebinds that are JoyPro's: the profile's of this export, earlier ones while they are in the file.
        private static void KeepKeyOwnership(ScActionmapsDocument document, Dictionary<string, Dictionary<string, ScWantedRebind>> wanted, Dictionary<string, HashSet<string>> ownedBefore,
                                             Dictionary<string, HashSet<string>> owned)
        {
            foreach (XElement action in document.ShipActions())
            {
                string key = BuildNodeKey((string)action.Parent.Attribute("name"), (string)action.Attribute("name"));
                Dictionary<string, ScWantedRebind> types;
                wanted.TryGetValue(key, out types);
                foreach (XElement rebind in action.Elements("rebind").Where(r => IsKeyType(RebindType(r))))
                {
                    if ((types != null && types.Values.Any(w => string.Equals(w.Input, RebindInput(rebind), StringComparison.OrdinalIgnoreCase))) || GameOwnershipStore.Contains(ownedBefore, KeyOwner + key, RebindInput(rebind)))
                        GameOwnershipStore.Add(owned, KeyOwner + key, RebindInput(rebind));
                }
            }
        }
    }
}
