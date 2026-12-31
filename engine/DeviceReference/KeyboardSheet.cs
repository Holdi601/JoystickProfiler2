#if NET
#nullable disable
#endif
using System;
using System.Collections.Generic;
using System.Linq;

namespace JoyPro.DeviceReference
{
    // A bind of the profile on a key or a mouse input.
    public sealed class KeyUse
    {
        public string Key = string.Empty;
        // The names of the modifiers held with it (the profile's: LCtrl, Shift A).
        public List<string> Modifiers = new List<string>();
        // What the key shows (the relation, or the game's title) and the relation's own name.
        public string Title = string.Empty;
        public string Relation = string.Empty;
        // Not what the filter or the search asks for: drawn pale.
        public bool Dim;
    }

    // A key or mouse input the game itself uses (its default or the player's own setting in the game).
    public sealed class SheetGameUse
    {
        public string Key = string.Empty;
        // Keys held with it: DirectInput names (LeftControl), or Ctrl / Shift / Alt / Win for either side.
        public List<string> Modifiers = new List<string>();
        public string Title = string.Empty;
        public string Game = string.Empty;
        // Empty: every aircraft.
        public string Plane = string.Empty;
        // The game's own part of the controls ("Camera"), may be empty.
        public string Category = string.Empty;
        // The relation this game bind already belongs to (then the two are one and no conflict).
        public string Relation = string.Empty;
        // The relations the check of the keys names for it, and what an export does then ("keep", "replace", "move" to
        // MoveTo); null: not checked, every bind on the same combination counts.
        public List<string> ConflictsWith;
        public string Effect = string.Empty;
        public string MoveTo = string.Empty;
        // Pale: the search or a group filter asks for something else.
        public bool Dim;
    }

    public enum KeyState
    {
        Free,
        Profile,
        Game,
        Conflict
    }

    // What the profile's modifier names stand for. The buttons above the keyboard are slots: Ctrl, Shift, Alt, Win (either
    // side of the keyboard) and every other modifier by its name.
    public sealed class KeyboardModifiers
    {
        public const string Ctrl = "Ctrl", Shift = "Shift", Alt = "Alt", Win = "Win";
        public static readonly string[] KeyboardSlots = { Ctrl, Shift, Alt };

        private readonly Dictionary<string, string> keyOfName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // A modifier of the profile: its name, its device and input.
        public void Add(string name, string device, string input)
        {
            if (!string.IsNullOrWhiteSpace(name))
                keyOfName[name.Trim()] = KeyboardBoards.IsKeyboard(device) ? KeyboardBoards.Canonical(input) : string.Empty;
        }

        public static string SlotOfKey(string key)
        {
            switch (key)
            {
                case "LeftControl":
                case "RightControl":
                    return Ctrl;
                case "LeftShift":
                case "RightShift":
                    return Shift;
                case "LeftAlt":
                case "RightAlt":
                    return Alt;
                case "LeftWindowsKey":
                case "RightWindowsKey":
                    return Win;
                default:
                    return string.Empty;
            }
        }

        // The keyboard key a modifier is ("" = another device's button).
        public string KeyOf(string name)
        {
            string key;
            if (keyOfName.TryGetValue(name.Trim(), out key))
                return key;
            key = KeyboardBoards.Canonical(name);
            return SlotOfKey(key).Length > 0 ? key : string.Empty;
        }

        public string SlotOf(string name)
        {
            string slot = SlotOfKey(KeyOf(name));
            return slot.Length > 0 ? slot : name.Trim();
        }

        // The slots of a combination in one order: Ctrl, Shift, Alt, Win, then by name.
        public List<string> SlotsOf(IEnumerable<string> names)
        {
            return Sorted(names.Where(n => !string.IsNullOrWhiteSpace(n)).Select(SlotOf));
        }

        public static List<string> Sorted(IEnumerable<string> slots)
        {
            string[] first = { Ctrl, Shift, Alt, Win };
            return slots.Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(s => (Array.IndexOf(first, s) + first.Length + 1) % (first.Length + 1)).ThenBy(s => s, StringComparer.OrdinalIgnoreCase).ToList();
        }

        // The profile's names of the modifiers that are keys of the keyboard (key id -> names).
        public ILookup<string, string> NamesOfKeys()
        {
            return keyOfName.Where(p => p.Value.Length > 0).ToLookup(p => p.Value, p => p.Key, StringComparer.OrdinalIgnoreCase);
        }

        // The same keys held: LAlt+X and RAlt+X are two combinations; a game's "Alt" is either side.
        public bool SameCombination(KeyUse use, SheetGameUse game)
        {
            List<string> own = use.Modifiers.Where(m => !string.IsNullOrWhiteSpace(m)).Select(m => KeyOf(m).Length > 0 ? KeyOf(m) : m.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            List<string> theirs = game.Modifiers.Select(KeyboardBoards.Canonical).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return own.Count == theirs.Count && theirs.All(t => own.Any(o => string.Equals(o, t, StringComparison.OrdinalIgnoreCase) || string.Equals(SlotOfKey(o), t, StringComparison.OrdinalIgnoreCase)));
        }
    }

    // One key as it is shown.
    public sealed class KeyCell
    {
        public KeyPart Part;
        public string Label = string.Empty;
        public KeyState State;
        // On this key in the shown combination (every combination: all of them), what the key shows first.
        public List<KeyUse> Uses = new List<KeyUse>();
        public List<SheetGameUse> Game = new List<SheetGameUse>();
        public string Text = string.Empty;
        // "Ctrl+Shift": the first bind's combination, while every combination is shown.
        public string Combination = string.Empty;
        // Binds of the profile on this key besides the one it shows.
        public int More;
        public bool Dim;
        // The key is one of the modifiers whose combination is shown.
        public bool Held;
        // The name the profile gave a modifier key ("Shift A" on the space bar).
        public string ModifierName = string.Empty;
    }

    // The state of every key of a board for one combination of modifiers.
    public static class KeyboardSheet
    {
        // slots: the modifiers held (empty = none); null = every combination.
        public static List<KeyCell> Build(KeyboardBoard board, KeyLabels labels, IEnumerable<KeyUse> uses, IEnumerable<SheetGameUse> gameUses, KeyboardModifiers modifiers, ICollection<string> slots,
            Func<string, string> translate = null)
        {
            ILookup<string, KeyUse> ofKey = (uses ?? new KeyUse[0]).ToLookup(u => KeyboardBoards.Canonical(u.Key), StringComparer.OrdinalIgnoreCase);
            ILookup<string, SheetGameUse> gameOfKey = (gameUses ?? new SheetGameUse[0]).ToLookup(u => KeyboardBoards.Canonical(u.Key), StringComparer.OrdinalIgnoreCase);
            ILookup<string, string> modifierKeys = modifiers.NamesOfKeys();
            List<string> wanted = slots == null ? null : KeyboardModifiers.Sorted(slots);
            List<KeyCell> cells = new List<KeyCell>();
            foreach (KeyPart part in board.Parts)
            {
                List<KeyUse> all = ofKey[part.Id].OrderBy(u => u.Dim).ThenBy(u => u.Modifiers.Count).ThenBy(u => u.Title, StringComparer.OrdinalIgnoreCase).ToList();
                KeyCell cell = new KeyCell { Part = part, Label = board.IsMouse ? (translate == null ? part.Name : translate(part.Name)) : labels.Of(part.Id) };
                cell.Uses = all.Where(u => wanted == null || Same(modifiers.SlotsOf(u.Modifiers), wanted)).ToList();
                cell.Game = gameOfKey[part.Id].Where(g => wanted == null || Same(modifiers.SlotsOf(g.Modifiers), wanted)).ToList();
                bool conflict = cell.Uses.Any(u => cell.Game.Any(g => Conflicts(u, g, modifiers)));
                cell.State = conflict ? KeyState.Conflict : cell.Uses.Count > 0 ? KeyState.Profile : cell.Game.Count > 0 ? KeyState.Game : KeyState.Free;
                if (cell.Uses.Count > 0)
                {
                    KeyUse first = cell.Uses[0];
                    cell.Text = first.Title;
                    cell.Dim = cell.Uses.All(u => u.Dim);
                    if (wanted == null)
                        cell.Combination = string.Join("+", modifiers.SlotsOf(first.Modifiers));
                }
                else if (cell.State == KeyState.Game)
                {
                    cell.Dim = cell.Game.All(g => g.Dim);
                    SheetGameUse first = cell.Game.OrderBy(g => g.Dim).ThenBy(g => g.Modifiers.Count).First();
                    cell.Text = first.Title;
                    if (wanted == null)
                        cell.Combination = string.Join("+", modifiers.SlotsOf(first.Modifiers));
                }
                cell.More = Math.Max(0, all.Count - (cell.Uses.Count > 0 ? 1 : 0));
                string slot = KeyboardModifiers.SlotOfKey(part.Id);
                cell.ModifierName = string.Join(", ", modifierKeys[part.Id].Where(n => !string.Equals(KeyboardBoards.Canonical(n), part.Id, StringComparison.OrdinalIgnoreCase)));
                cell.Held = wanted != null && (slot.Length > 0 && wanted.Contains(slot, StringComparer.OrdinalIgnoreCase) || modifierKeys[part.Id].Any(n => wanted.Contains(n, StringComparer.OrdinalIgnoreCase)));
                cells.Add(cell);
            }
            // The free keys are pale too when the search found something: what it found stands out.
            if (cells.Any(c => c.Dim) && cells.Any(c => c.State != KeyState.Free && !c.Dim))
                foreach (KeyCell cell in cells.Where(c => c.State == KeyState.Free && !c.Held))
                    cell.Dim = true;
            return cells;
        }

        // The game uses the same key with the same keys held for something else.
        public static bool Conflicts(KeyUse use, SheetGameUse game, KeyboardModifiers modifiers)
        {
            if (game.ConflictsWith != null)
                return game.ConflictsWith.Contains(use.Relation, StringComparer.OrdinalIgnoreCase) && modifiers.SameCombination(use, game);
            return !(game.Relation.Length > 0 && string.Equals(game.Relation, use.Relation, StringComparison.OrdinalIgnoreCase)) && modifiers.SameCombination(use, game);
        }

        // Binds whose key the board does not have (a number block key on a small keyboard).
        public static List<KeyUse> NotOnBoard(KeyboardBoard board, IEnumerable<KeyUse> uses)
        {
            HashSet<string> ids = new HashSet<string>(board.Parts.Select(p => p.Id), StringComparer.OrdinalIgnoreCase);
            return (uses ?? new KeyUse[0]).Where(u => !ids.Contains(KeyboardBoards.Canonical(u.Key))).ToList();
        }

        private static bool Same(List<string> a, List<string> b)
        {
            return a.SequenceEqual(b, StringComparer.OrdinalIgnoreCase);
        }
    }
}
