using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using JoyPro.DeviceReference;
using JoyPro.Engine.Games;

namespace JoyPro.Engine
{
    // A key with its modifiers as one text, DirectInput's names in the order they are pressed: "RightControl+G".
    internal static class VoiceKeys
    {
        internal static readonly string[] ModifierOrder = { "LeftControl", "RightControl", "LeftShift", "RightShift", "LeftAlt", "RightAlt", "LeftWindowsKey", "RightWindowsKey" };

        // Position (scan code) of the keys whose Windows code depends on the layout; US code for tests and as a fallback.
        private static readonly Dictionary<string, int[]> Typed = BuildTyped();
        // Keys whose Windows code is the same on every keyboard layout.
        private static readonly Dictionary<string, int> Fixed = BuildFixed();
        private static Dictionary<string, int> codes;
        private static string codesFor;
        private static KeyLabels labels;

        public static bool IsModifier(string key)
        {
            return ModifierOrder.Contains(key, StringComparer.OrdinalIgnoreCase);
        }

        // Modifiers first, in one order, no key twice, DirectInput's spelling; "" when a key is unknown or there is not
        // exactly one key that is no modifier (a modifier alone is one too).
        public static string Normalize(string text)
        {
            List<string> keys = Split(text);
            return keys.Count == 0 ? string.Empty : Join(keys);
        }

        public static List<string> Split(string text)
        {
            List<string> keys = new List<string>();
            string rest = (text ?? string.Empty).Trim();
            while (rest.Length > 0)
            {
                // ("Num+" and "+" are keys themselves)
                int plus = rest.IndexOf('+', 1);
                if (plus > 0 && plus == rest.Length - 1)
                    plus = -1;
                else if (plus > 0 && rest.Substring(0, plus).Trim().Equals("Num", StringComparison.OrdinalIgnoreCase) && rest[plus + 1] == '+')
                    plus++;
                string part = (plus < 0 ? rest : rest.Substring(0, plus)).Trim();
                rest = plus < 0 ? string.Empty : rest.Substring(plus + 1).Trim();
                string key = Spelling(KeyboardKeyNames.ToDirectInput(Short(part)));
                if (key.Length == 0)
                    return new List<string>();
                if (!keys.Contains(key))
                    keys.Add(key);
            }
            List<string> ordered = ModifierOrder.Where(keys.Contains).Concat(keys.Where(k => !IsModifier(k))).ToList();
            int plain = ordered.Count(k => !IsModifier(k));
            return plain == 1 || (plain == 0 && ordered.Count == 1) ? ordered : new List<string>();
        }

        public static string Join(IEnumerable<string> keys)
        {
            return string.Join("+", keys);
        }

        // What people type: Ctrl, Strg, Shift, Alt.
        private static string Short(string part)
        {
            switch (part.ToLowerInvariant())
            {
                case "ctrl": case "control": case "strg": return "LeftControl";
                case "shift": case "umschalt": return "LeftShift";
                case "alt": return "LeftAlt";
                default: return part;
            }
        }

        private static string Spelling(string key)
        {
            int dik;
            return GameKeyCodes.TryGetDik(key, out dik) ? GameKeyCodes.NameFromDik(dik) : string.Empty;
        }

        // The key of a bind (profile or game): its modifiers and the key; "" when a modifier is no keyboard key.
        public static string Of(string key, IEnumerable<string> reformers)
        {
            List<string> parts = new List<string>();
            foreach (string reformer in reformers ?? new List<string>())
            {
                if (string.IsNullOrWhiteSpace(reformer))
                    continue;
                Modifier modifier = Modifier.ReformerToMod(reformer);
                if (modifier == null)
                {
                    Modifier known;
                    if (InternalDataManagement.AllModifiers != null && InternalDataManagement.AllModifiers.TryGetValue(reformer.Trim(), out known) && known != null)
                        modifier = known;
                    else
                        modifier = new Modifier { device = "Keyboard", key = reformer.Trim() };
                }
                if (!KeyboardKeyNames.IsKeyboard(modifier.device))
                    return string.Empty;
                parts.Add(KeyboardKeyNames.ToDirectInput(modifier.key));
            }
            parts.Add(KeyboardKeyNames.ToDirectInput(key));
            return parts.Any(p => Spelling(p).Length == 0) ? string.Empty : Normalize(string.Join("+", parts));
        }

        // For people: "Right Ctrl + G" with the letter of the user's own keyboard.
        public static string Show(string keys)
        {
            return string.Join(" + ", Split(keys).Select(Label));
        }

        // What Show writes (or a name Split knows) back into keys; "" when a part is no key. The letters are the ones on the
        // user's own keyboard.
        public static string FromShown(string text)
        {
            Dictionary<string, string> labels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string key in ModifierOrder.Concat(Codes().Keys))
            {
                string label = Label(key).Replace(" ", string.Empty);
                if (!labels.ContainsKey(label))
                    labels[label] = key;
            }
            List<string> keys = new List<string>();
            foreach (string part in (text ?? string.Empty).Replace("Num +", "NumberPadPlus").Split('+').Select(p => p.Trim()))
            {
                string key;
                if (part.Length == 0)
                    return string.Empty;
                keys.Add(labels.TryGetValue(part.Replace(" ", string.Empty), out key) ? key : part);
            }
            return Normalize(Join(keys));
        }

        private static string Label(string key)
        {
            Codes();
            return KeyboardBoards.InWords(key, labels);
        }

        // ---- Windows virtual key codes (what a VoiceAttack file has) ----

        public static bool TryCode(string key, out int code)
        {
            return Codes().TryGetValue(key ?? string.Empty, out code);
        }

        public static List<int> CodesOf(string keys)
        {
            List<int> list = new List<int>();
            foreach (string key in Split(keys))
            {
                int code;
                if (!TryCode(key, out code))
                    return new List<int>();
                list.Add(code);
            }
            return list;
        }

        // The keys of a VoiceAttack key press, "" when one of them is none JoyPro knows.
        public static string FromCodes(IEnumerable<int> list)
        {
            List<string> keys = new List<string>();
            foreach (int code in list)
            {
                string key = code == 16 ? "LeftShift" : code == 17 ? "LeftControl" : code == 18 ? "LeftAlt" : Codes().Where(c => c.Value == code).Select(c => c.Key).FirstOrDefault();
                if (key == null)
                    return string.Empty;
                keys.Add(key);
            }
            return keys.Count == 0 ? string.Empty : Normalize(string.Join("+", keys));
        }

        private static Dictionary<string, int> Codes()
        {
            string test = (Environment.GetEnvironmentVariable(GameKeyVirtualCodes.TestLayoutVariable) ?? string.Empty).Trim().ToLowerInvariant();
            IntPtr layout = test.Length > 0 ? IntPtr.Zero : GetKeyboardLayout(0);
            string wanted = test + "|" + layout.ToInt64().ToString(CultureInfo.InvariantCulture);
            if (codes != null && codesFor == wanted)
                return codes;
            Dictionary<string, int> table = new Dictionary<string, int>(Fixed, StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, int[]> key in Typed)
            {
                int code = key.Value[1];
                if (test == "de" && key.Value[2] != 0)
                    code = key.Value[2];
                else if (test.Length == 0)
                {
                    int here = (int)MapVirtualKeyEx((uint)key.Value[0], 3, layout);
                    if (here != 0)
                        code = here;
                }
                if (!table.ContainsValue(code))
                    table[key.Key] = code;
            }
            codes = table;
            labels = KeyboardBoards.Labels(test.Length > 0 ? test : KeyboardBoards.Automatic);
            codesFor = wanted;
            return table;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetKeyboardLayout(uint thread);

        [DllImport("user32.dll", EntryPoint = "MapVirtualKeyExW")]
        private static extern uint MapVirtualKeyEx(uint code, uint type, IntPtr layout);

        private static Dictionary<string, int> BuildFixed()
        {
            // (the Enter key of the number pad has the same code as Enter, with a flag no public file shows: left out)
            Dictionary<string, int> table = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                { "CapsLock", 20 }, { "LeftWindowsKey", 91 }, { "RightWindowsKey", 92 }, { "NumberLock", 144 }, { "PrintScreen", 44 }, { "F13", 124 }, { "F14", 125 }, { "F15", 126 }
            };
            foreach (string key in GameKeyVirtualCodes.Names.Where(k => !Typed.ContainsKey(k)))
            {
                int code;
                GameKeyVirtualCodes.TryGetCode(key, out code);
                table[key] = code;
            }
            return table;
        }

        private static Dictionary<string, int[]> BuildTyped()
        {
            Dictionary<string, int[]> table = new Dictionary<string, int[]>(StringComparer.OrdinalIgnoreCase);
            Action<string, int, int> add = (key, us, de) =>
            {
                int dik;
                GameKeyCodes.TryGetDik(key, out dik);
                table[key] = new[] { dik, us, de };
            };
            for (char c = 'A'; c <= 'Z'; c++)
                add(c.ToString(), c, c == 'Y' ? 'Z' : c == 'Z' ? 'Y' : 0);
            for (int i = 0; i < 10; i++)
                add("D" + i.ToString(CultureInfo.InvariantCulture), '0' + i, 0);
            add("Minus", 189, 219);
            add("Equals", 187, 221);
            add("LeftBracket", 219, 186);
            add("RightBracket", 221, 187);
            add("Semicolon", 186, 192);
            add("Apostrophe", 222, 222);
            add("Grave", 192, 220);
            add("Backslash", 220, 191);
            add("Comma", 188, 188);
            add("Period", 190, 190);
            add("Slash", 191, 189);
            add("Oem102", 226, 226);
            return table;
        }
    }

    // The keys a game uses, as far as JoyPro can read them: action and key. Read only.
    internal sealed class VoiceGameKeys
    {
        public sealed class Item
        {
            // "" for a game without aircraft.
            public string Plane = string.Empty;
            public string ActionId = string.Empty;
            public string Title = string.Empty;
            public string Keys = string.Empty;
        }

        public List<Item> Items = new List<Item>();
        // Where JoyPro could not look ("" = everything was read).
        public string Missing = string.Empty;

        public static VoiceGameKeys Load(string game, IEnumerable<string> planes)
        {
            GameKeyListing list = GameKeyLists.Read(game, string.Empty, planes);
            VoiceGameKeys result = new VoiceGameKeys { Missing = list.Missing };
            foreach (GameKeyUse use in list.Uses.Where(u => !GameKeyInputs.IsMouse(u.Device) && u.Press.Length == 0))
            {
                string keys = VoiceKeys.Normalize(VoiceKeys.Join(use.Modifiers.Concat(new[] { use.Input })));
                if (keys.Length > 0 && !result.Items.Any(i => i.Keys == keys && i.ActionId == use.Action && i.Plane == use.Aircraft))
                    result.Items.Add(new Item { Plane = use.Aircraft, ActionId = use.Action, Title = use.Title, Keys = keys });
            }
            return result;
        }
    }

    internal static class VoiceGames
    {
        public static bool IsDcs(string game)
        {
            return string.Equals((game ?? string.Empty).Trim(), "DCS", StringComparison.OrdinalIgnoreCase);
        }

        // The game's id as relations have it; "" when JoyPro does not know it.
        public static string Resolve(string text)
        {
            string game = (text ?? string.Empty).Trim();
            if (IsDcs(game))
                return "DCS";
            string bare = new string(game.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
            if (bare == "il2" || bare == "il2game" || bare == "il2greatbattles")
                return "IL2Game";
            if (bare == "sc" || bare == "starcitizen")
                return "StarCitizen";
            IGameIntegration integration;
            return game.Length > 0 && GameRegistry.TryResolve(game, out integration) ? integration.GameId : string.Empty;
        }

        public static string Name(string game)
        {
            if (string.Equals(game, "IL2Game", StringComparison.OrdinalIgnoreCase))
                return "IL-2 Great Battles";
            if (string.Equals(game, "StarCitizen", StringComparison.OrdinalIgnoreCase))
                return "Star Citizen";
            IGameIntegration integration;
            return GameRegistry.TryResolve(game, out integration) ? integration.DisplayName : game;
        }

        public static bool Matches(string game, string nodeGame)
        {
            string node = string.IsNullOrWhiteSpace(nodeGame) ? "DCS" : nodeGame.Trim();
            if (string.Equals(game, node, StringComparison.OrdinalIgnoreCase))
                return true;
            IGameIntegration integration;
            return !IsDcs(game) && GameRegistry.TryResolve(game, out integration) && GameRegistry.GameMatches(integration, node);
        }
    }
}
