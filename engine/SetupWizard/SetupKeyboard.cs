#if NET
#nullable disable
#endif
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace JoyPro.Setup
{
    // The keyboard as a keypad (owner list 2026-11-28): DCS (and most games) cannot tell keyboards apart, so "a numpad for
    // the cockpit keypads" means the cockpit keypad's digits, ENTER, CLEAR and the point on the number block of the
    // keyboard, per aircraft, in the game's keyboard column - only when the user picks that role. "Keyboard for cockpit
    // keyboards" adds the letters (A-10C CDU, AH-64 KU, CH-47 CDU ...) on the letter keys with the modifier the user
    // chooses. The plan device is the profile's "Keyboard"; the inputs carry the key names of JoyPro's keyboard binds
    // (DirectInput spelling, KeyboardKeyNames), a label the keypad functions' label rules match ("1", "ENT", "=A") and
    // an alias position panel.key.<key> (the keypad functions' own position). See docs/setup-wizard.md#keypads.
    public static class SetupKeyboard
    {
        public const string Device = "Keyboard";
        public const string DefaultModifier = "RCtrl";

        // The modifiers a cockpit keyboard may use (DCS's own keyboard modifier names) and their keys.
        public static readonly Dictionary<string, string> Modifiers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "RCtrl", "RightControl" }, { "LCtrl", "LeftControl" }, { "RAlt", "RightAlt" }, { "LAlt", "LeftAlt" },
            { "RShift", "RightShift" }, { "LShift", "LeftShift" }
        };

        // (key, label, alias) of the number block: the keypad's digits, ENTER, CLEAR, the point and the sign keys.
        private static readonly string[,] NumberBlock =
        {
            { "NumberPad0", "0", "0" }, { "NumberPad1", "1", "1" }, { "NumberPad2", "2", "2" }, { "NumberPad3", "3", "3" },
            { "NumberPad4", "4", "4" }, { "NumberPad5", "5", "5" }, { "NumberPad6", "6", "6" }, { "NumberPad7", "7", "7" },
            { "NumberPad8", "8", "8" }, { "NumberPad9", "9", "9" }, { "NumberPadEnter", "ENT", "ENTER" }, { "Delete", "CLR", "CLEAR" },
            { "NumberPadPeriod", ".", "DOT" }, { "NumberPadMinus", "-", "MINUS" }, { "NumberPadPlus", "+", "PLUS" },
            { "NumberPadSlash", "/", "DIVIDE" }, { "NumberPadStar", "*", "MULTIPLY" }
        };

        public static bool IsKeyboardRole(string role)
        {
            return role == SetupRoles.Numpad || role == SetupRoles.CockpitKeyboard;
        }

        public static bool IsKeyboard(string device)
        {
            return string.Equals((device ?? string.Empty).Trim(), Device, StringComparison.OrdinalIgnoreCase);
        }

        // "none" or one of Modifiers; anything else falls back to the default.
        public static string NormalizeModifier(string value)
        {
            string text = (value ?? string.Empty).Trim();
            if (text.Equals("none", StringComparison.OrdinalIgnoreCase) || text.Equals("no", StringComparison.OrdinalIgnoreCase))
                return "none";
            string key = Modifiers.Keys.FirstOrDefault(k => k.Equals(text, StringComparison.OrdinalIgnoreCase));
            return key ?? DefaultModifier;
        }

        // The plan device of the keyboard in the given role.
        public static SetupDevice MakeDevice(string role)
        {
            return new SetupDevice
            {
                Device = Device, Model = "Keyboard", Kind = "keyboard-keys", Hand = "either", Connected = true, Role = role,
                Buttons = role == SetupRoles.CockpitKeyboard ? NumberBlock.GetLength(0) + 27 : NumberBlock.GetLength(0)
            };
        }

        // The keys the role lays out: the number block; with a cockpit keyboard also A-Z and the space bar.
        public static List<SetupInput> Inputs(string role)
        {
            List<SetupInput> list = new List<SetupInput>();
            for (int i = 0; i < NumberBlock.GetLength(0); i++)
                list.Add(new SetupInput { Device = Device, Input = NumberBlock[i, 0], Control = "keyboard.num." + NumberBlock[i, 2].ToLowerInvariant(), Label = NumberBlock[i, 1], Type = "momentary" });
            if (role == SetupRoles.CockpitKeyboard)
            {
                for (char c = 'A'; c <= 'Z'; c++)
                    list.Add(new SetupInput { Device = Device, Input = c.ToString(), Control = "keyboard.letter." + char.ToLowerInvariant(c), Label = c.ToString(), Type = "momentary" });
                list.Add(new SetupInput { Device = Device, Input = "Space", Control = "keyboard.letter.space", Label = "SPACE", Type = "momentary" });
            }
            return list;
        }

        // The keypad position a keyboard key stands for (panel.key.1, panel.key.ENTER, panel.key.A).
        public static string Alias(string control)
        {
            string c = control ?? string.Empty;
            if (c.StartsWith("keyboard.num.", StringComparison.Ordinal))
                return "panel.key." + c.Substring("keyboard.num.".Length).ToUpperInvariant();
            if (c.StartsWith("keyboard.letter.", StringComparison.Ordinal))
                return "panel.key." + c.Substring("keyboard.letter.".Length).ToUpperInvariant();
            return string.Empty;
        }

        // A letter key (or the space bar) of the cockpit keyboard: it carries the chosen modifier.
        public static bool IsLetterKey(string control)
        {
            return (control ?? string.Empty).StartsWith("keyboard.letter.", StringComparison.Ordinal);
        }

        private static readonly Regex KeypadFunction = new Regex(@"^ufc_([0-9a-z]|enter|clear|dot|space|divide|multiply)$", RegexOptions.Compiled);

        // The keypad key a keypad function is ("ufc_7" = 7, "ufc_enter" = ENTER), empty for the other keypad functions.
        public static string KeyOf(string functionId)
        {
            Match m = KeypadFunction.Match(functionId ?? string.Empty);
            return m.Success ? m.Groups[1].Value.ToUpperInvariant() : string.Empty;
        }
    }
}
