#if NET
#nullable disable
#endif
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace JoyPro.Engine
{
    // Keyboard key names. JoyPro 1 and the registry games use DirectInput's names (LeftAlt, LeftControl, Oem102, D1,
    // NumberPad1, Return, ...); DCS uses its own (LAlt, LCtrl, OEM102, 1, Num1, Enter, ...). Both name the same key:
    // - ToDcs: DCS's spelling (the form a DCS import stores; unknown names stay as they are, letters and F keys are the
    //   same in both).
    // - ToDirectInput: DirectInput's spelling (for exporters that need it, e.g. IL-2's IL2DX table).
    // - SameKey: two names of one key, whatever spelling.
    // The table is TOOLS\Conversions\DCS2DX.keyboardconversion plus the keys that file lacks (Esc, Scroll, SysRQ).
    internal static class KeyboardKeyNames
    {
        private static readonly string[,] Pairs =
        {
            { "\\", "Backslash" }, { ",", "Comma" }, { ".", "Period" }, { "/", "Slash" }, { ";", "Semicolon" },
            { "[", "LeftBracket" }, { "]", "RightBracket" }, { "=", "Equals" }, { "-", "Minus" }, { "'", "Apostrophe" },
            { "0", "D0" }, { "1", "D1" }, { "2", "D2" }, { "3", "D3" }, { "4", "D4" }, { "5", "D5" }, { "6", "D6" },
            { "7", "D7" }, { "8", "D8" }, { "9", "D9" },
            { "Up", "UpArrow" }, { "Down", "DownArrow" }, { "Left", "LeftArrow" }, { "Right", "RightArrow" },
            { "Num*", "NumberPadStar" }, { "Num.", "NumberPadPeriod" }, { "Num/", "NumberPadSlash" },
            { "Num+", "NumberPadPlus" }, { "Num-", "NumberPadMinus" },
            { "Num0", "NumberPad0" }, { "Num1", "NumberPad1" }, { "Num2", "NumberPad2" }, { "Num3", "NumberPad3" },
            { "Num4", "NumberPad4" }, { "Num5", "NumberPad5" }, { "Num6", "NumberPad6" }, { "Num7", "NumberPad7" },
            { "Num8", "NumberPad8" }, { "Num9", "NumberPad9" }, { "NumEnter", "NumberPadEnter" }, { "NumLock", "NumberLock" },
            { "LWin", "LeftWindowsKey" }, { "RWin", "RightWindowsKey" },
            { "LCtrl", "LeftControl" }, { "RCtrl", "RightControl" }, { "LAlt", "LeftAlt" }, { "RAlt", "RightAlt" },
            { "LShift", "LeftShift" }, { "RShift", "RightShift" },
            { "`", "Grave" }, { "Enter", "Return" }, { "Back", "Backspace" }, { "OEM102", "Oem102" },
            { "Esc", "Escape" }, { "Scroll", "ScrollLock" }, { "SysRQ", "PrintScreen" }
        };

        // Other spellings seen in files (SharpDX's enum aliases, DCS's own variants) -> DCS's spelling.
        private static readonly Dictionary<string, string> Aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "LeftCtrl", "LCtrl" }, { "RightCtrl", "RCtrl" }, { "LControl", "LCtrl" }, { "RControl", "RCtrl" },
            { "LMenu", "LAlt" }, { "RMenu", "RAlt" }, { "LeftWin", "LWin" }, { "RightWin", "RWin" },
            { "Capital", "CapsLock" }, { "Numlock", "NumLock" }, { "Snapshot", "SysRQ" }, { "Print", "SysRQ" },
            { "Oem_102", "OEM102" }, { "BackSpace", "Back" }, { "NumPadEnter", "NumEnter" },
            // Windows' names, as the app's recorder writes them.
            { "NumPad0", "Num0" }, { "NumPad1", "Num1" }, { "NumPad2", "Num2" }, { "NumPad3", "Num3" }, { "NumPad4", "Num4" },
            { "NumPad5", "Num5" }, { "NumPad6", "Num6" }, { "NumPad7", "Num7" }, { "NumPad8", "Num8" }, { "NumPad9", "Num9" },
            { "Multiply", "Num*" }, { "Add", "Num+" }, { "Subtract", "Num-" }, { "Decimal", "Num." }, { "Divide", "Num/" },
            { "LBracket", "[" }, { "RBracket", "]" },
            { "PgUp", "PageUp" }, { "Prior", "PageUp" }, { "PgDn", "PageDown" }, { "Next", "PageDown" },
            { "Ins", "Insert" }, { "Del", "Delete" }, { "Caps", "CapsLock" }, { "Tilde", "`" },
            { "NumPadMultiply", "Num*" }, { "NumPadAdd", "Num+" }, { "NumPadSubtract", "Num-" }, { "NumPadDecimal", "Num." }, { "NumPadDivide", "Num/" }, { "NumPadLock", "NumLock" },
            { "AltGr", "RAlt" }, { "Apps", "Applications" },
            { "NumPadPlus", "Num+" }, { "NumPadMinus", "Num-" }, { "NumPadStar", "Num*" }, { "NumPadSlash", "Num/" }, { "NumPadPeriod", "Num." }
        };

        // Keys with one name in every table: only the case is put right.
        private static readonly string[] SameEverywhere =
        {
            "Space", "Tab", "Home", "End", "PageUp", "PageDown", "Insert", "Delete", "Pause", "CapsLock"
        };

        // DCS's own modifier names of the keyboard (modifiers.lua of a fresh profile): a merge keeps a name the user gave
        // before one of these.
        private static readonly HashSet<string> DcsBuiltInModifiers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "LAlt", "RAlt", "LCtrl", "RCtrl", "LShift", "RShift", "LWin", "RWin"
        };

        private static readonly Dictionary<string, string> DxByDcs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, string> DcsByDx = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        static KeyboardKeyNames()
        {
            for (int i = 0; i < Pairs.GetLength(0); i++)
            {
                DxByDcs[Pairs[i, 0]] = Pairs[i, 1];
                DcsByDx[Pairs[i, 1]] = Pairs[i, 0];
            }
            foreach (string name in SameEverywhere)
                Aliases[name] = name;
        }

        public static bool IsKeyboard(string device)
        {
            return DeviceKinds.IsKeyboard(device);
        }

        public static string ToDcs(string key)
        {
            string value = (key ?? string.Empty).Trim();
            if (value.Length == 0)
                return value;
            string mapped;
            if (DxByDcs.ContainsKey(value))
                return Canonical(DxByDcs, value);
            if (DcsByDx.TryGetValue(value, out mapped))
                return mapped;
            if (Aliases.TryGetValue(value, out mapped))
                return mapped;
            // Letters and F keys: the same in both, DCS writes them upper case.
            if (value.Length == 1 && char.IsLetter(value[0]))
                return value.ToUpperInvariant();
            int f;
            if ((value[0] == 'f' || value[0] == 'F') && int.TryParse(value.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out f))
                return "F" + f.ToString(CultureInfo.InvariantCulture);
            return value;
        }

        public static string ToDirectInput(string key)
        {
            string dcs = ToDcs(key);
            string mapped;
            return DxByDcs.TryGetValue(dcs, out mapped) ? mapped : dcs;
        }

        public static bool SameKey(string left, string right)
        {
            return string.Equals(ToDcs(left), ToDcs(right), StringComparison.OrdinalIgnoreCase);
        }

        // The input of a bind in one spelling: a keyboard key as DirectInput names it, other devices as they are.
        public static string CanonicalInput(string device, string input)
        {
            return IsKeyboard(device) ? ToDirectInput(input) : (input ?? string.Empty).Trim();
        }

        // Looks a key up in a game's table: the name as it stands first, then DirectInput's and DCS's spelling of it.
        public static bool TryLookup<T>(IDictionary<string, T> table, string key, out T value)
        {
            string name = (key ?? string.Empty).Trim();
            if (table != null && (table.TryGetValue(name, out value) || table.TryGetValue(ToDirectInput(name), out value) || table.TryGetValue(ToDcs(name), out value)))
                return true;
            value = default(T);
            return false;
        }

        // A reformer "name§device§key§switch" with a keyboard key in DirectInput's spelling (what GameInputBinding holds).
        public static string DirectInputReformer(string reformer)
        {
            string[] parts = (reformer ?? string.Empty).Split('§');
            if (parts.Length < 3 || !IsKeyboard(parts[1]))
                return reformer;
            parts[2] = ToDirectInput(parts[2]);
            return string.Join("§", parts);
        }

        public static bool IsDcsBuiltInModifier(string name)
        {
            return DcsBuiltInModifiers.Contains((name ?? string.Empty).Trim());
        }

        // The names importers give a modifier by themselves (IL-2 and the registry games name it after DirectInput's
        // key: LeftAlt, LeftControl, ...).
        private static readonly HashSet<string> DirectInputBuiltInModifiers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "LeftAlt", "RightAlt", "LeftControl", "RightControl", "LeftShift", "RightShift", "LeftWindowsKey", "RightWindowsKey"
        };

        // Which name a merge keeps: 0 = a name the user gave, 1 = DCS's built-in name, 2 = an importer's DirectInput name.
        public static int ModifierNameRank(string name)
        {
            string value = (name ?? string.Empty).Trim();
            if (DcsBuiltInModifiers.Contains(value))
                return 1;
            return DirectInputBuiltInModifiers.Contains(value) ? 2 : 0;
        }

        // A reformer "name§device§key§switch" with a keyboard key in DCS's spelling (other devices unchanged).
        public static string NormalizeReformer(string reformer)
        {
            string[] parts = (reformer ?? string.Empty).Split('§');
            if (parts.Length < 3 || !IsKeyboard(parts[1]))
                return reformer;
            string key = ToDcs(parts[2]);
            if (string.Equals(key, parts[2], StringComparison.Ordinal))
                return reformer;
            bool isSwitch;
            int number;
            bool sw = parts.Length > 3 && (bool.TryParse(parts[3], out isSwitch) ? isSwitch : int.TryParse(parts[3], out number) && number != 0);
            return parts[0] + "§" + parts[1] + "§" + key + "§" + sw.ToString();
        }

        // The table's own spelling of a DCS name given in any case ("lalt" -> "LAlt").
        private static string Canonical(Dictionary<string, string> table, string value)
        {
            foreach (string key in table.Keys)
            {
                if (string.Equals(key, value, StringComparison.OrdinalIgnoreCase))
                    return key;
            }
            return value;
        }
    }
}
