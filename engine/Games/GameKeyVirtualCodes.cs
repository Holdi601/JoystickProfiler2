using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace JoyPro.Engine.Games
{
    // Windows virtual key codes of JoyPro's keys (DirectInput names), for the games that keep keys by them (MSFS) or by
    // names made from them (X-Plane). A DirectInput name is a position on the keyboard, a virtual key code depends on the
    // Windows keyboard layout: on a German keyboard the key at the US position of Y gives the code of Z.
    // The table is the US layout; DependsOnLayout says for which keys the layout in use gives another code.
    internal static class GameKeyVirtualCodes
    {
        // Tests: "us" or "de" instead of the layout of the PC.
        public const string TestLayoutVariable = "JOYPRO_TEST_KEYBOARD_LAYOUT";

        public static readonly string[] Shift = { "LeftShift", "RightShift" };
        public static readonly string[] Control = { "LeftControl", "RightControl" };
        public static readonly string[] Alt = { "LeftAlt", "RightAlt" };

        private static readonly Dictionary<string, int> CodeByName = Build();
        private static readonly Dictionary<int, string> NameByCode = CodeByName.ToDictionary(e => e.Value, e => e.Key);

        // The keys the German layout gives other codes (kbdgr.dll), for the tests.
        private static readonly HashSet<string> GermanDifferent = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Minus", "Equals", "Y", "Z", "LeftBracket", "RightBracket", "Semicolon", "Grave", "Backslash", "Slash"
        };

        private static Dictionary<string, int> Build()
        {
            Dictionary<string, int> table = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                { "Backspace", 8 }, { "Tab", 9 }, { "Return", 13 }, { "Pause", 19 }, { "Escape", 27 }, { "Space", 32 }, { "PageUp", 33 }, { "PageDown", 34 },
                { "End", 35 }, { "Home", 36 }, { "LeftArrow", 37 }, { "UpArrow", 38 }, { "RightArrow", 39 }, { "DownArrow", 40 }, { "Insert", 45 }, { "Delete", 46 },
                { "NumberPadStar", 106 }, { "NumberPadPlus", 107 }, { "NumberPadMinus", 109 }, { "NumberPadPeriod", 110 }, { "NumberPadSlash", 111 },
                { "ScrollLock", 145 }, { "LeftShift", 160 }, { "RightShift", 161 }, { "LeftControl", 162 }, { "RightControl", 163 }, { "LeftAlt", 164 }, { "RightAlt", 165 },
                { "Semicolon", 186 }, { "Equals", 187 }, { "Comma", 188 }, { "Minus", 189 }, { "Period", 190 }, { "Slash", 191 },
                { "LeftBracket", 219 }, { "Backslash", 220 }, { "RightBracket", 221 }, { "Apostrophe", 222 }
            };
            for (char c = 'A'; c <= 'Z'; c++)
                table[c.ToString()] = c;
            for (int i = 0; i < 10; i++)
            {
                table["D" + (char)('0' + i)] = '0' + i;
                table["NumberPad" + (char)('0' + i)] = 96 + i;
            }
            for (int i = 1; i <= 12; i++)
                table["F" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)] = 111 + i;
            return table;
        }

        public static IEnumerable<string> Names
        {
            get { return CodeByName.Keys; }
        }

        // The code of a key on the US layout. False for the keys no file or preset of the sims shows a code of (number pad
        // Enter, Caps Lock, Num Lock, Print Screen, the Windows keys, the extra key of European keyboards, `).
        public static bool TryGetCode(string directInputName, out int code)
        {
            return CodeByName.TryGetValue((directInputName ?? string.Empty).Trim(), out code);
        }

        public static string NameOf(int code)
        {
            string name;
            return NameByCode.TryGetValue(code, out name) ? name : string.Empty;
        }

        public static bool IsModifier(string directInputName)
        {
            return Shift.Contains(directInputName) || Control.Contains(directInputName) || Alt.Contains(directInputName);
        }

        // True when the layout in use gives this key another code than the US layout (letters, digits and signs; every
        // other key has the same code everywhere).
        public static bool DependsOnLayout(string directInputName)
        {
            string test = Environment.GetEnvironmentVariable(TestLayoutVariable);
            if (!string.IsNullOrWhiteSpace(test))
                return string.Equals(test.Trim(), "de", StringComparison.OrdinalIgnoreCase) && GermanDifferent.Contains(directInputName ?? string.Empty);
            int scan;
            if (!GameKeyCodes.TryGetDik(directInputName, out scan) || !IsTypingKey(scan))
                return false;
            // The ` key has no code in the table: compared with the US code as well.
            int code;
            if (!TryGetCode(directInputName, out code))
                code = string.Equals(directInputName, "Grave", StringComparison.OrdinalIgnoreCase) ? 192 : 0;
            try
            {
                uint current = MapVirtualKeyEx((uint)scan, MapScanToVirtual, GetKeyboardLayout(0));
                return current != 0 && current != (uint)code;
            }
            catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException)
            {
                return false;
            }
        }

        private static bool IsTypingKey(int scan)
        {
            return (scan >= 0x02 && scan <= 0x0D) || (scan >= 0x10 && scan <= 0x1B) || (scan >= 0x1E && scan <= 0x29) || (scan >= 0x2B && scan <= 0x35);
        }

        private const uint MapScanToVirtual = 1;

        [DllImport("user32.dll")]
        private static extern uint MapVirtualKeyEx(uint code, uint mapType, IntPtr layout);

        [DllImport("user32.dll")]
        private static extern IntPtr GetKeyboardLayout(uint thread);
    }
}
