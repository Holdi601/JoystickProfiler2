using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace JoyPro.Engine.Games
{
    // One key or mouse input a game uses for a function (current or by default), for the check of the profile's keys
    // against the game's own. Not limited to JoyPro's catalog: every function the game's files name is listed (on foot,
    // vehicles, menus ...). Key names are DirectInput's (KeyboardKeyNames), mouse names the MOUSE_* tokens.
    internal sealed class GameKeyUse
    {
        public string Action { get; set; }
        // The game's own name of the function (English), the action id when the files hold none.
        public string Title { get; set; }
        // "Keyboard" or "Mouse".
        public string Device { get; set; }
        public string Input { get; set; }
        // Keys held with it (DirectInput names, sorted); empty when none.
        public List<string> Modifiers { get; set; }
        // The two are independent: a key can be the default and still in use, only current, or a default the user changed.
        public bool IsDefault { get; set; }
        public bool IsCurrent { get; set; }
        // Where the key works ("Helicopter", "Plane", "" = everywhere or not known): uses of two different named
        // contexts are no conflict.
        public string Context { get; set; }
        // Games with binds per aircraft: the aircraft; "" = all.
        public string Aircraft { get; set; }
        // JoyPro can change this key (its action is in the catalog and the game lets it be changed).
        public bool CanChange { get; set; }
        // JoyPro can take the key from the function, though it cannot give it another one (the function is not in its
        // catalog). Always true with CanChange.
        public bool CanFree
        {
            get { return canFree || CanChange; }
            set { canFree = value; }
        }
        private bool canFree;
        // JoyPro wrote this key or took it over with an import (games that keep that per key, IGameKeyRules).
        public bool IsJoyPro { get; set; }
        // Press kind the profile cannot express ("2x" double tap, "click"), "" for a plain key.
        public string Press { get; set; }

        public GameKeyUse()
        {
            Action = Title = Input = Context = Aircraft = Press = string.Empty;
            Device = GameKeyInputs.Keyboard;
            Modifiers = new List<string>();
        }

        public string InputText
        {
            get { return string.Join(" + ", Modifiers.Concat(new[] { Input })) + (Press.Length > 0 ? " (" + Press + ")" : string.Empty); }
        }

        internal GameKeyPress AsPress()
        {
            return new GameKeyPress { Mouse = GameKeyInputs.IsMouse(Device), Input = Input ?? string.Empty, Modifiers = (Modifiers ?? new List<string>()).ToList() };
        }

        // The same physical press (modifiers in any order, both spellings of a key).
        public bool SamePress(GameKeyUse other)
        {
            return other != null && string.Equals(Press, other.Press, StringComparison.OrdinalIgnoreCase) &&
                   string.Equals(GameKeyInputs.Token(Device, Input, Modifiers), GameKeyInputs.Token(other.Device, other.Input, other.Modifiers), StringComparison.OrdinalIgnoreCase);
        }
    }

    // Games that can list the keys they use now and by default.
    internal interface IGameKeyList
    {
        // Reads only. A missing or damaged file gives a warning and the keys that could still be read (the defaults of the
        // installed game when only the user's file is missing).
        List<GameKeyUse> ReadGameKeys(string configPath, GameCatalog catalog, List<string> warnings);
    }

    // A keyboard or mouse bind of the profile, read once for every writer: canonical names, sorted modifiers.
    internal sealed class GameKeyPress
    {
        public bool Mouse;
        public string Input = string.Empty;
        public List<string> Modifiers = new List<string>();

        public string Token
        {
            get { return GameKeyInputs.Token(Mouse ? GameKeyInputs.MouseDevice : GameKeyInputs.Keyboard, Input, Modifiers); }
        }
    }

    internal static class GameKeyInputs
    {
        public const string Keyboard = "Keyboard";
        public const string MouseDevice = "Mouse";
        public const string WheelUp = "MOUSE_WHEEL_UP";
        public const string WheelDown = "MOUSE_WHEEL_DOWN";
        private const string ButtonPrefix = "MOUSE_BTN";

        public static bool IsMouse(string device)
        {
            return string.Equals((device ?? string.Empty).Trim(), MouseDevice, StringComparison.OrdinalIgnoreCase);
        }

        public static string MouseButton(int zeroBased)
        {
            return ButtonPrefix + (zeroBased + 1).ToString(CultureInfo.InvariantCulture);
        }

        // MOUSE_BTN1 -> 0; false for the wheel, the axes and anything else.
        public static bool TryMouseButton(string token, out int zeroBased)
        {
            zeroBased = -1;
            string value = (token ?? string.Empty).Trim();
            int number;
            if (!value.StartsWith(ButtonPrefix, StringComparison.OrdinalIgnoreCase) ||
                !int.TryParse(value.Substring(ButtonPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out number) || number < 1)
                return false;
            zeroBased = number - 1;
            return true;
        }

        public static string Token(string device, string input, IEnumerable<string> modifiers)
        {
            bool mouse = IsMouse(device);
            List<string> parts = (modifiers ?? new string[0]).Select(KeyboardKeyNames.ToDirectInput).Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(m => m, StringComparer.OrdinalIgnoreCase).ToList();
            parts.Add(mouse ? (input ?? string.Empty).Trim().ToUpperInvariant() : KeyboardKeyNames.ToDirectInput(input));
            return (mouse ? "MOUSE|" : "KEYBOARD|") + string.Join("+", parts);
        }

        // Reads the bind of a relation; the text says why it is no key press ("" = fine).
        public static string TryRead(GameInputBinding binding, out GameKeyPress press)
        {
            press = new GameKeyPress { Mouse = IsMouse(binding.Device) };
            string input = (binding.Input ?? string.Empty).Trim();
            if (press.Mouse)
            {
                int button;
                press.Input = input.ToUpperInvariant();
                if (!TryMouseButton(press.Input, out button) && press.Input != WheelUp && press.Input != WheelDown)
                    return "'" + input + "' is not a mouse button or wheel step (mouse movement is never changed).";
            }
            else
            {
                press.Input = KeyboardKeyNames.ToDirectInput(input);
                int dik;
                if (!GameKeyCodes.TryGetDik(press.Input, out dik))
                    return "unknown key '" + input + "'.";
                press.Input = GameKeyCodes.NameFromDik(dik);
            }
            foreach (string reformer in binding.Reformers ?? new List<string>())
            {
                string device;
                string key;
                int dik;
                if (!Il2LegacyInput.TrySplitReformer(reformer, out device, out key) || !KeyboardKeyNames.IsKeyboard(device))
                    return "a key or mouse button can only be combined with keyboard keys.";
                if (!GameKeyCodes.TryGetDik(KeyboardKeyNames.ToDirectInput(key), out dik))
                    return "unknown modifier key '" + key + "'.";
                string name = GameKeyCodes.NameFromDik(dik);
                if (!press.Modifiers.Contains(name))
                    press.Modifiers.Add(name);
            }
            press.Modifiers.Sort(StringComparer.OrdinalIgnoreCase);
            return string.Empty;
        }

        // The right Shift, Ctrl and Alt as the left ones, for games that keep no side.
        public static GameKeyPress WithoutSides(GameKeyPress press)
        {
            return new GameKeyPress
            {
                Mouse = press.Mouse, Input = press.Input,
                Modifiers = press.Modifiers.Select(m => m == "RightShift" || m == "RightControl" || m == "RightAlt" ? "Left" + m.Substring(5) : m).Distinct().OrderBy(m => m, StringComparer.OrdinalIgnoreCase).ToList()
            };
        }

        // A bind left out because the game uses its key for another function.
        public static ExportSkippedBind Skipped(string game, GameInputBinding binding, string gameAction, string aircraft, GameCatalog catalog)
        {
            GameAction action = catalog == null ? null : catalog.Find(binding.ActionId);
            GameKeyPress press;
            TryRead(binding, out press);
            return new ExportSkippedBind
            {
                Game = game,
                Aircraft = aircraft ?? string.Empty,
                Device = binding.Device ?? string.Empty,
                Input = binding.Input ?? string.Empty,
                Modifiers = press.Modifiers,
                Relation = binding.RelationName ?? string.Empty,
                ActionId = binding.ActionId ?? string.Empty,
                Action = action != null && !string.IsNullOrEmpty(action.Title) ? action.Title : binding.ActionId ?? string.Empty,
                GameAction = gameAction ?? string.Empty
            };
        }

        public static List<string> Reformers(IEnumerable<string> modifiers)
        {
            return (modifiers ?? new string[0]).Select(Il2LegacyInput.KeyboardReformer).ToList();
        }
    }
}
