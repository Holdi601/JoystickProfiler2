using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace JoyPro.Engine.Games
{
    // The keyboard keys and mouse buttons of Arma Reforger, read only (docs/games/arma-reforger.md "Keyboard"): the
    // defaults from the game's Configs/System/chimeraInputCommon.conf ("keyboard:KC_W", "mouse:button0", combinations as
    // InputSourceCombo), the changed ones from InputUserSettings.conf (same form, only the changed actions).
    internal static class ReforgerKeys
    {
        // Key names that differ from DirectInput's by more than the KC_ prefix and the case.
        private static readonly Dictionary<string, string> KeyNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "ADD", "NumberPadPlus" }, { "SUBTRACT", "NumberPadMinus" }, { "MULTIPLY", "NumberPadStar" }, { "DIVIDE", "NumberPadSlash" }, { "DECIMAL", "NumberPadPeriod" },
            { "BACK", "Backspace" }, { "CAPITAL", "CapsLock" }, { "NUMLOCK", "NumberLock" }, { "SCROLL", "ScrollLock" }, { "SYSRQ", "PrintScreen" }, { "OEM_102", "Oem102" },
            { "LCONTROL", "LeftControl" }, { "RCONTROL", "RightControl" }, { "LSHIFT", "LeftShift" }, { "RSHIFT", "RightShift" }, { "LMENU", "LeftAlt" }, { "RMENU", "RightAlt" },
            { "LWIN", "LeftWindowsKey" }, { "RWIN", "RightWindowsKey" }, { "LBRACKET", "LeftBracket" }, { "RBRACKET", "RightBracket" },
            { "PRIOR", "PageUp" }, { "NEXT", "PageDown" }, { "UP", "UpArrow" }, { "DOWN", "DownArrow" }, { "LEFT", "LeftArrow" }, { "RIGHT", "RightArrow" }
        };

        // Contexts by the start of their name -> where the key works. Not listed: may be active together with an aircraft.
        private static readonly string[][] ContextNames =
        {
            new[] { "Helicopter", "Helicopter" }, new[] { "Airplane", "Plane" }, new[] { "Car", "Car" }, new[] { "Turret", "Turret" }, new[] { "Editor", "Game master" },
            new[] { "CharacterMovement", "On foot" }, new[] { "CharacterWeapon", "On foot" }, new[] { "CharacterPlacement", "On foot" }, new[] { "Building", "On foot" },
            new[] { "Debug", "Debug" }, new[] { "ManualCamera", "Camera" }, new[] { "ScriptCamera", "Camera" }
        };

        private sealed class Press
        {
            public string Preset;
            public string Filter;
            public List<string> Inputs = new List<string>();
        }

        public static List<GameKeyUse> Read(string inputConfig, string userConfig, GameCatalog catalog, Func<string, string, string> title, List<string> warnings)
        {
            List<GameKeyUse> keys = new List<GameKeyUse>();
            EnfusionNode manager = EnfusionNode.Parse(inputConfig).Block("ActionManager");
            if (manager == null)
            {
                warnings.Add("The controls file of Arma Reforger holds no ActionManager; its keys are not known.");
                return keys;
            }
            Dictionary<string, List<string>> contexts = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            Dictionary<string, List<Press>> defaults = new Dictionary<string, List<Press>>(StringComparer.Ordinal);
            foreach (EnfusionNode action in Actions(manager))
                Collect(action, defaults);
            foreach (EnfusionNode context in (manager.Block("Contexts") ?? new EnfusionNode()).Blocks("ActionContext").Where(c => c.Head.Count > 1))
            {
                foreach (EnfusionNode action in Actions(context))
                {
                    Collect(action, defaults);
                    AddContext(contexts, action.Head[1], context.Head[1]);
                }
                EnfusionNode refs = context.Block("ActionRefs");
                foreach (EnfusionNode line in (refs == null ? new List<EnfusionNode>() : refs.Children).Where(l => l.Children == null))
                    AddContext(contexts, line.Name, context.Head[1]);
            }

            Dictionary<string, List<Press>> changed = new Dictionary<string, List<Press>>(StringComparer.Ordinal);
            if (!string.IsNullOrWhiteSpace(userConfig))
            {
                foreach (EnfusionNode action in EnfusionNode.Parse(userConfig).Descendants().Where(n => n.Children != null && n.Name == "Action" && n.Head.Count > 1))
                    Collect(action, changed);
                if (changed.Count > 0)
                    warnings.Add("Keys changed in Arma Reforger were read from InputUserSettings.conf; how the game combines them with its defaults has not been checked in the game.");
            }

            foreach (string action in defaults.Keys.Concat(changed.Keys.Where(c => !defaults.ContainsKey(c))).ToList())
            {
                List<Press> standard;
                List<Press> own;
                defaults.TryGetValue(action, out standard);
                List<GameKeyUse> uses = new List<GameKeyUse>();
                changed.TryGetValue(action, out own);
                foreach (Press press in own ?? standard)
                    Add(uses, action, press, false, title);
                foreach (Press press in standard ?? new List<Press>())
                    Add(uses, action, press, true, title);
                string context = ContextOf(contexts, action);
                foreach (GameKeyUse use in uses)
                    use.Context = context;
                keys.AddRange(uses);
            }
            return keys;
        }

        private static IEnumerable<EnfusionNode> Actions(EnfusionNode parent)
        {
            EnfusionNode actions = parent.Block("Actions");
            return actions == null ? new EnfusionNode[0] : actions.Blocks("Action").Where(a => a.Head.Count > 1);
        }

        private static void AddContext(Dictionary<string, List<string>> contexts, string action, string context)
        {
            List<string> list;
            if (!contexts.TryGetValue(action, out list))
                contexts[action] = list = new List<string>();
            string[] known = ContextNames.FirstOrDefault(c => context.StartsWith(c[0], StringComparison.Ordinal));
            list.Add(known == null ? string.Empty : known[1]);
        }

        private static string ContextOf(Dictionary<string, List<string>> contexts, string action)
        {
            List<string> list;
            return contexts.TryGetValue(action, out list) && list.Distinct().Count() == 1 ? list[0] : string.Empty;
        }

        private static void Collect(EnfusionNode action, Dictionary<string, List<Press>> output)
        {
            List<Press> presses = new List<Press>();
            Collect(action, string.Empty, presses);
            presses.RemoveAll(p => p.Inputs.Count == 0 || p.Inputs.Any(i => !IsKeyOrMouse(i)));
            if (presses.Count == 0)
                return;
            List<Press> list;
            if (!output.TryGetValue(action.Head[1], out list))
                output[action.Head[1]] = list = new List<Press>();
            list.AddRange(presses);
        }

        private static void Collect(EnfusionNode node, string preset, List<Press> presses)
        {
            foreach (EnfusionNode child in (node.Children ?? new List<EnfusionNode>()).Where(c => c.Children != null))
            {
                // "InputSource InputSourceSum "{id}" {" (the action's source) or "InputSourceValue "{id}" {" (in a list).
                string kind = child.Name == "InputSource" && child.Head.Count > 1 ? child.Head[1] : child.Name;
                string own = child.Value("FilterPreset").Length > 0 ? child.Value("FilterPreset") : preset;
                if (kind == "InputSourceCombo")
                {
                    List<EnfusionNode> parts = child.Descendants().Where(d => d.Children != null && d.Name == "InputSourceValue").ToList();
                    presses.Add(new Press { Preset = own, Filter = Filter(parts.LastOrDefault()), Inputs = parts.Select(p => p.Value("Input")).ToList() });
                }
                else if (kind == "InputSourceValue")
                    presses.Add(new Press { Preset = own, Filter = Filter(child), Inputs = new List<string> { child.Value("Input") } });
                else
                    Collect(child, own, presses);
            }
        }

        private static string Filter(EnfusionNode source)
        {
            EnfusionNode filter = source == null ? null : source.Block("Filter");
            return filter != null && filter.Head.Count > 1 ? filter.Head[1] : string.Empty;
        }

        private static bool IsKeyOrMouse(string input)
        {
            return input.StartsWith("keyboard:KC_", StringComparison.Ordinal) || input.StartsWith("mouse:button", StringComparison.Ordinal) || input == "mouse:wheel+" || input == "mouse:wheel-";
        }

        private static string InputName(string input)
        {
            if (input == "mouse:wheel+")
                return GameKeyInputs.WheelUp;
            if (input == "mouse:wheel-")
                return GameKeyInputs.WheelDown;
            int button;
            if (input.StartsWith("mouse:button", StringComparison.Ordinal))
                return int.TryParse(input.Substring("mouse:button".Length), out button) ? GameKeyInputs.MouseButton(button) : input;
            string key = input.Substring("keyboard:KC_".Length);
            string name;
            if (KeyNames.TryGetValue(key, out name))
                return name;
            if (key.Length == 1 && char.IsDigit(key[0]))
                key = "D" + key;
            else if (key.StartsWith("NUMPAD", StringComparison.OrdinalIgnoreCase))
                key = "NumberPad" + key.Substring("NUMPAD".Length);
            int dik;
            return GameKeyCodes.TryGetDik(key, out dik) ? GameKeyCodes.NameFromDik(dik) : "KC_" + key;
        }

        private static void Add(List<GameKeyUse> uses, string action, Press press, bool isDefault, Func<string, string, string> title)
        {
            string main = press.Inputs.Last();
            GameKeyUse use = new GameKeyUse
            {
                Action = action,
                Title = title(action, press.Preset),
                Device = main.StartsWith("mouse:", StringComparison.Ordinal) ? GameKeyInputs.MouseDevice : GameKeyInputs.Keyboard,
                Input = InputName(main),
                Modifiers = press.Inputs.Take(press.Inputs.Count - 1).Select(InputName).ToList(),
                Press = press.Filter == "InputFilterDoubleClick" ? "2x" : press.Filter.StartsWith("InputFilterHold", StringComparison.Ordinal) ? "hold" : string.Empty
            };
            GameKeyUse same = uses.FirstOrDefault(u => u.SamePress(use) && u.Title == use.Title);
            if (same == null)
                uses.Add(same = use);
            if (isDefault)
                same.IsDefault = true;
            else
                same.IsCurrent = true;
        }
    }
}
