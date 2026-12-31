using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace JoyPro.Engine.Games
{
    // Falcon BMS keyboard keys (docs/games/falcon-bms.md "Keyboard"). One key per callback and aircraft:
    //   - BMS 4.38.2: JSON\KeyboardBindings_<aircraft>.json, the launcher's store: one row per key-file line with
    //     key_scancode (DIK, null = none), key_modifier_flags (1 Shift, 2 Ctrl, 4 Alt, either side of the keyboard) and a
    //     chord (a key pressed before). is_modified = the row differs from the stock key file (source_catalog_path).
    //   - BMS up to 4.38.1: the keyboard lines of "BMS - Auto.key" / "BMS - Auto-F15ABCD.key", which the launcher reads at
    //     its start and writes again on every Launch.
    // Only the row of a callback the profile binds is changed. Hidden, locked and header rows are never changed; mouse
    // buttons are not in these files.
    internal sealed partial class FalconBmsIntegration : IGameKeyList, IGameKeyRules, IGameKeySwitch
    {
        public bool LeaveKeysOut { get; set; }
        public bool OneKeyPerFunction { get { return true; } }

        // BMS does not tell the left and the right Shift, Ctrl and Alt apart.
        public GameKeyPress GamePress(GameKeyPress press)
        {
            return GameKeyInputs.WithoutSides(press);
        }

        // The keys of the radio menu work only while it is open.
        public bool KeysMeet(GameCatalog catalog, string actionId, GameKeyUse use)
        {
            return use.Context != RadioMenu;
        }

        private const string RadioMenu = "Radio menu";

        private const string AutoKeyFile = "BMS - Auto.key";
        private const string AutoKeyPrefix = "BMS - Auto-";
        private const string FullKeyPrefix = "BMS - Full-";
        private const int ShiftFlag = 1;
        private const int CtrlFlag = 2;
        private const int AltFlag = 4;
        private const string MouseRefusal = "Falcon BMS keeps no mouse buttons in its key files.";
        private static readonly Regex KeyLine = new Regex(
            @"^(?<head>\s*(?<callback>[A-Za-z0-9_]+)\s+-?\d+\s+\d+\s+)(?<key>0[xX][0-9A-Fa-f]{1,8}|0)(?<s1>\s+)(?<mods>\d+)(?<s2>\s+)(?<chord>0[xX][0-9A-Fa-f]{1,8}|0)(?<s3>\s+)(?<chordmods>\d+)(?<tail>\s+(?<visible>-?\d+)\s+""(?<text>.*)""\s*)$",
            RegexOptions.Compiled);

        private sealed class KeyRow
        {
            public string Callback;
            public string Text;
            public int Line;
            // DIK scan code, null = no key.
            public int? Key;
            public int Flags;
            // 0 = no key before it; null = works in the radio menu only (0xFFFFFFFF).
            public int? Chord;
            public int ChordFlags;
            public string Visibility;
            public BmsJsonObject Json;

            public bool Changeable
            {
                get { return Visibility == "1" && Callback != Nothing; }
            }

            public bool SameKey(int? key, int flags)
            {
                return Key == key && (key == null || (Flags == flags && Chord == 0));
            }

            public bool SameAs(KeyRow other)
            {
                return other != null && Key == other.Key && Flags == other.Flags && Chord == other.Chord && ChordFlags == other.ChordFlags;
            }
        }

        private sealed class KeySet
        {
            public string Aircraft;
            public string Path;
            public List<KeyRow> Rows = new List<KeyRow>();
            // The stock key file's rows by line (JSON) or callback.
            public Dictionary<int, KeyRow> StockByLine = new Dictionary<int, KeyRow>();
            public Dictionary<string, KeyRow> StockByCallback = new Dictionary<string, KeyRow>(StringComparer.Ordinal);
            public JsonFile Json;
            public List<string> Lines;
            public string NewLine;
            public bool Changed;

            public KeyRow Stock(KeyRow row)
            {
                KeyRow stock;
                if (StockByLine.TryGetValue(row.Line, out stock) && stock.Callback == row.Callback)
                    return stock;
                if (row.Callback != Nothing)
                    return StockByCallback.TryGetValue(row.Callback, out stock) ? stock : null;
                // Fixed keys share one callback: the line of the same name, the same key first.
                List<KeyRow> named = StockByLine.Values.Where(r => r.Callback == Nothing && r.Visibility != "-1" && r.Text == row.Text).ToList();
                return named.FirstOrDefault(r => r.SameAs(row)) ?? named.FirstOrDefault();
            }

            public void Set(KeyRow row, int? key, int flags)
            {
                if (row.SameKey(key, flags))
                    return;
                row.Key = key;
                row.Flags = key == null ? 0 : flags;
                row.Chord = 0;
                row.ChordFlags = 0;
                Changed = true;
                if (row.Json != null)
                {
                    Json.Changed = true;
                    row.Json.Set("key_scancode", key == null ? null : BmsJsonNumber.Of(key.Value));
                    row.Json.Set("key_modifier_flags", BmsJsonNumber.Of(row.Flags));
                    row.Json.Set("chord_scancode", BmsJsonNumber.Of(0));
                    row.Json.Set("chord_modifier_flags", BmsJsonNumber.Of(0));
                    row.Json.Set("is_modified", !row.SameAs(Stock(row)));
                    return;
                }
                Match match = KeyLine.Match(Lines[row.Line - 1]);
                Lines[row.Line - 1] = match.Groups["head"].Value + (key == null ? "0xFFFFFFFF" : "0x" + key.Value.ToString("X", CultureInfo.InvariantCulture)) + match.Groups["s1"].Value +
                                      row.Flags.ToString(CultureInfo.InvariantCulture) + match.Groups["s2"].Value + "0" + match.Groups["s3"].Value + "0" + match.Groups["tail"].Value;
            }
        }

        // ---- files -----------------------------------------------------------------------------------------------------

        private static List<string> SplitLines(string path, out string newLine)
        {
            string text = File.ReadAllText(path, Encoding.GetEncoding(28591));
            newLine = text.Contains("\r\n") ? "\r\n" : "\n";
            return text.Split(new[] { newLine }, StringSplitOptions.None).ToList();
        }

        private static List<KeyRow> KeyRows(List<string> lines)
        {
            List<KeyRow> rows = new List<KeyRow>();
            for (int i = 0; i < lines.Count; i++)
            {
                Match match = lines[i].TrimStart().StartsWith("#", StringComparison.Ordinal) ? Match.Empty : KeyLine.Match(lines[i]);
                if (!match.Success)
                    continue;
                rows.Add(new KeyRow
                {
                    Callback = match.Groups["callback"].Value,
                    Text = match.Groups["text"].Value,
                    Line = i + 1,
                    Key = KeyCode(match.Groups["key"].Value),
                    Flags = int.Parse(match.Groups["mods"].Value, CultureInfo.InvariantCulture),
                    Chord = KeyCode(match.Groups["chord"].Value),
                    ChordFlags = int.Parse(match.Groups["chordmods"].Value, CultureInfo.InvariantCulture),
                    // "-0" (locked) and "0" are kept apart from "1" (visible).
                    Visibility = match.Groups["visible"].Value
                });
            }
            return rows;
        }

        private static int? KeyCode(string hex)
        {
            uint value = hex.Length < 3 ? 0u : uint.Parse(hex.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return value == uint.MaxValue ? (int?)null : unchecked((int)value);
        }

        private static void AddStock(KeySet set, string fullKeyFile)
        {
            if (string.IsNullOrEmpty(fullKeyFile) || !File.Exists(fullKeyFile))
                return;
            string newLine;
            foreach (KeyRow row in KeyRows(SplitLines(fullKeyFile, out newLine)))
            {
                set.StockByLine[row.Line] = row;
                if (!set.StockByCallback.ContainsKey(row.Callback))
                    set.StockByCallback[row.Callback] = row;
            }
        }

        // The key files of every aircraft. problems: files that cannot be used, with the reason (an export stops then).
        private static List<KeySet> LoadKeySets(string configPath, List<string> problems)
        {
            List<KeySet> sets = new List<KeySet>();
            if (string.IsNullOrWhiteSpace(configPath) || !Directory.Exists(configPath))
            {
                problems.Add("BMS config folder not found: " + configPath + " (pass the User\\Config folder of the BMS install).");
                return sets;
            }
            if (UsesJsonLayout(configPath))
            {
                List<string> files = Directory.GetFiles(JsonFolder(configPath), KeyboardFilePattern).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
                foreach (string path in files)
                {
                    KeySet set = LoadJsonKeys(path, problems);
                    if (set == null)
                        continue;
                    string stock;
                    AircraftKeyFiles(configPath, new[] { set.Aircraft }).TryGetValue(set.Aircraft, out stock);
                    AddStock(set, stock);
                    sets.Add(set);
                }
                if (files.Count == 0)
                    problems.Add("BMS has no keyboard file (JSON\\KeyboardBindings_*.json) yet. Start the BMS launcher once and close it; it writes one per aircraft.");
                return sets;
            }

            string auto = System.IO.Path.Combine(configPath, AutoKeyFile);
            if (!File.Exists(auto))
            {
                problems.Add("BMS has no key file of its own (" + AutoKeyFile + ") yet. Start BMS once through its launcher; it writes the file. The stock file " + FullKeyFile + " is never changed.");
                return sets;
            }
            foreach (string path in new[] { auto }.Concat(Directory.GetFiles(configPath, AutoKeyPrefix + "*.key").OrderBy(f => f, StringComparer.OrdinalIgnoreCase)))
            {
                string name = System.IO.Path.GetFileNameWithoutExtension(path);
                string suffix = name.StartsWith(AutoKeyPrefix, StringComparison.OrdinalIgnoreCase) ? name.Substring(AutoKeyPrefix.Length) : null;
                KeySet set = new KeySet { Path = path, Aircraft = suffix ?? AxisAircraft };
                set.Lines = SplitLines(path, out set.NewLine);
                set.Rows = KeyRows(set.Lines);
                if (!set.Rows.Any(r => r.Changeable))
                {
                    problems.Add("The BMS key file '" + path + "' holds no key lines JoyPro can read.");
                    continue;
                }
                AddStock(set, System.IO.Path.Combine(configPath, suffix == null ? FullKeyFile : FullKeyPrefix + suffix + ".key"));
                sets.Add(set);
            }
            return sets;
        }

        private static KeySet LoadJsonKeys(string path, List<string> problems)
        {
            string file = System.IO.Path.GetFileName(path);
            byte[] bytes = File.ReadAllBytes(path);
            bool bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
            string text = Encoding.UTF8.GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));
            BmsJsonObject root;
            try
            {
                root = BmsJson.Parse(text) as BmsJsonObject;
            }
            catch (FormatException ex)
            {
                problems.Add("Unreadable BMS keyboard file '" + path + "': " + WriteProblems.Text(ex));
                return null;
            }
            if (root == null || !string.Equals(root.String("binding_type"), "keyboard", StringComparison.OrdinalIgnoreCase) || root.Int("schema_version") != 2 ||
                root.Array("rows") == null || string.IsNullOrWhiteSpace(root.String("aircraft_profile")))
            {
                problems.Add("The BMS keyboard file '" + file + "' is not in the form JoyPro knows (schema_version 2); it was left alone.");
                return null;
            }
            // A changed file is written whole: only one JoyPro would write byte for byte the same.
            if (!string.Equals(BmsJson.Write(root), text, StringComparison.Ordinal))
            {
                problems.Add("The BMS keyboard file '" + file + "' is laid out differently from the launcher's; it was left alone. Start the BMS launcher once and close it, it writes the file again.");
                return null;
            }

            JsonFile json = new JsonFile { Path = path, Aircraft = root.String("aircraft_profile").Trim(), Root = root, HasBom = bom };
            KeySet set = new KeySet { Path = path, Aircraft = json.Aircraft, Json = json };
            foreach (BmsJsonObject entry in Objects(root.Array("rows")))
            {
                object key = entry.Get("key_scancode");
                object chord = entry.Get("chord_scancode");
                int? visible = entry.Int("visibility");
                if (string.IsNullOrEmpty(entry.String("callback_name")) || !entry.Has("key_scancode") || !entry.Has("chord_scancode") || !entry.Has("is_modified") || !visible.HasValue ||
                    (key != null && !entry.Int("key_scancode").HasValue) || (chord != null && !entry.Int("chord_scancode").HasValue) ||
                    !entry.Int("key_modifier_flags").HasValue || !entry.Int("chord_modifier_flags").HasValue)
                {
                    problems.Add("The BMS keyboard file '" + file + "' has a row JoyPro does not know; it was left alone.");
                    return null;
                }
                string kind = entry.String("row_kind");
                set.Rows.Add(new KeyRow
                {
                    Callback = entry.String("callback_name"),
                    Text = entry.String("description") ?? string.Empty,
                    Line = entry.Int("source_line_number") ?? 0,
                    Key = entry.Int("key_scancode"),
                    Flags = entry.Int("key_modifier_flags").Value,
                    Chord = entry.Int("chord_scancode"),
                    ChordFlags = entry.Int("chord_modifier_flags").Value,
                    Visibility = visible.Value == 1 && kind != "EditableCallback" ? "0" : visible.Value.ToString(CultureInfo.InvariantCulture),
                    Json = entry
                });
            }
            return set;
        }

        // ---- names -----------------------------------------------------------------------------------------------------

        private static List<string> KeyModifiers(int flags)
        {
            List<string> modifiers = new List<string>();
            if ((flags & AltFlag) != 0)
                modifiers.Add("LeftAlt");
            if ((flags & CtrlFlag) != 0)
                modifiers.Add("LeftControl");
            if ((flags & ShiftFlag) != 0)
                modifiers.Add("LeftShift");
            return modifiers;
        }

        private static int FlagOf(string key)
        {
            switch (key)
            {
                case "LeftShift":
                case "RightShift":
                    return ShiftFlag;
                case "LeftControl":
                case "RightControl":
                    return CtrlFlag;
                case "LeftAlt":
                case "RightAlt":
                    return AltFlag;
                default:
                    return 0;
            }
        }

        private static string EncodeKey(GameInputBinding binding, out int key, out int flags, out bool rightSide)
        {
            key = 0;
            flags = 0;
            rightSide = false;
            if (binding.IsMouse)
                return MouseRefusal;
            GameKeyPress press;
            string reason = GameKeyInputs.TryRead(binding, out press);
            if (reason.Length > 0)
                return reason;
            if (FlagOf(press.Input) != 0)
                return "BMS takes Shift, Ctrl and Alt only together with another key.";
            foreach (string modifier in press.Modifiers)
            {
                int flag = FlagOf(modifier);
                if (flag == 0)
                    return "BMS keys take only Shift, Ctrl and Alt as modifiers.";
                flags |= flag;
                rightSide |= modifier.StartsWith("Right", StringComparison.Ordinal);
            }
            GameKeyCodes.TryGetDik(press.Input, out key);
            return string.Empty;
        }

        private static string AircraftId(string aircraft)
        {
            return Regex.Replace(aircraft ?? string.Empty, "[^A-Za-z0-9]", string.Empty).ToUpperInvariant();
        }

        private static string KeyText(int key, int flags)
        {
            string name = GameKeyCodes.NameFromDik(key);
            return string.Join(" + ", KeyModifiers(flags).Concat(new[] { name.Length > 0 ? name : "key " + key.ToString(CultureInfo.InvariantCulture) }));
        }

        // ---- read ------------------------------------------------------------------------------------------------------

        // Import: the keys of the catalog's callbacks, per aircraft like the buttons. Files that cannot be read only give a
        // warning, the joystick binds are read anyway.
        private static void ReadKeys(string configPath, GameCatalog catalog, GameScanResult result)
        {
            if (!UsesJsonLayout(configPath) && !File.Exists(System.IO.Path.Combine(configPath, AutoKeyFile)))
                return;
            List<string> problems = new List<string>();
            List<KeySet> sets = LoadKeySets(configPath, problems);
            result.Warnings.AddRange(problems);
            int chords = 0;
            Dictionary<string, List<string>> found = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            List<GameInputBinding> bindings = new List<GameInputBinding>();
            foreach (KeySet set in sets)
            {
                foreach (KeyRow row in set.Rows.Where(r => r.Changeable && r.Key.HasValue))
                {
                    GameAction action = catalog.Find(row.Callback);
                    if (action == null || action.IsAxis)
                        continue;
                    string key = GameKeyCodes.NameFromDik(row.Key.Value);
                    if (row.Chord != 0 || key.Length == 0)
                    {
                        chords++;
                        continue;
                    }
                    string id = action.Id + "|" + row.Key.Value.ToString(CultureInfo.InvariantCulture) + "|" + row.Flags.ToString(CultureInfo.InvariantCulture);
                    List<string> aircraft;
                    if (!found.TryGetValue(id, out aircraft))
                    {
                        found[id] = aircraft = new List<string>();
                        bindings.Add(new GameInputBinding
                        {
                            ActionId = action.Id,
                            Device = GameKeyInputs.Keyboard,
                            Input = key,
                            Reformers = GameKeyInputs.Reformers(KeyModifiers(row.Flags)),
                            Aircraft = aircraft,
                            KeepAircraft = true
                        });
                    }
                    if (!aircraft.Contains(set.Aircraft))
                        aircraft.Add(set.Aircraft);
                }
            }
            foreach (GameInputBinding binding in bindings)
            {
                List<string> possible = sets.Where(s => s.Rows.Any(r => r.Changeable && r.Callback == binding.ActionId)).Select(s => s.Aircraft).ToList();
                if (possible.All(binding.Aircraft.Contains))
                    binding.Aircraft = new List<string>();
            }
            result.Bindings.AddRange(bindings);
            if (chords > 0)
                result.Warnings.Add(chords.ToString(CultureInfo.InvariantCulture) + " BMS key(s) not read: they need another key pressed first (Alt+C, then the key) or a key JoyPro has no name for. They stay as they are.");
        }

        public List<GameKeyUse> ReadGameKeys(string configPath, GameCatalog catalog, List<string> warnings)
        {
            List<GameKeyUse> keys = new List<GameKeyUse>();
            List<KeySet> sets = LoadKeySets(configPath, warnings);
            foreach (KeySet set in sets)
            {
                foreach (KeyRow row in set.Rows)
                {
                    KeyRow stock = set.Stock(row);
                    // Without the stock file a JSON row still says whether it is changed.
                    bool isStock = stock != null ? row.SameAs(stock) : row.Json != null && row.Json.Bool("is_modified") == false;
                    AddKeyUse(keys, set, row, row, true, isStock, catalog);
                    if (stock != null && !isStock)
                        AddKeyUse(keys, set, row, stock, false, true, catalog);
                }
            }
            // The same key of the same function in every aircraft is one entry for all.
            if (sets.Count > 1)
            {
                foreach (List<GameKeyUse> same in keys.GroupBy(k => k.Action + "\n" + k.Title + "\n" + k.InputText + "\n" + k.IsCurrent + k.IsDefault + k.CanChange + k.Context).Select(g => g.ToList()))
                {
                    if (same.Select(k => k.Aircraft).Distinct().Count() < sets.Count)
                        continue;
                    same[0].Aircraft = string.Empty;
                    foreach (GameKeyUse other in same.Skip(1))
                        keys.Remove(other);
                }
            }
            return keys;
        }

        private static void AddKeyUse(List<GameKeyUse> keys, KeySet set, KeyRow row, KeyRow values, bool current, bool isDefault, GameCatalog catalog)
        {
            if (!values.Key.HasValue || values.Visibility == "-1")
                return;
            string name = GameKeyCodes.NameFromDik(values.Key.Value);
            keys.Add(new GameKeyUse
            {
                Action = row.Callback,
                Title = row.Text.Trim(),
                Input = name.Length > 0 ? name : "Key" + values.Key.Value.ToString(CultureInfo.InvariantCulture),
                Modifiers = KeyModifiers(values.Flags),
                IsCurrent = current,
                IsDefault = isDefault,
                Aircraft = set.Aircraft,
                Context = values.Chord == null ? RadioMenu : string.Empty,
                Press = values.Chord.HasValue && values.Chord.Value != 0 ? "after " + KeyText(values.Chord.Value, values.ChordFlags) : string.Empty,
                CanChange = row.Changeable && catalog.Contains(row.Callback)
            });
        }

        // ---- write -----------------------------------------------------------------------------------------------------

        private void WriteKeys(GameExportRequest request, List<GameInputBinding> bindings, GameIoResult result)
        {
            List<string> problems = new List<string>();
            List<KeySet> sets = LoadKeySets(request.ConfigPath, problems);
            if (problems.Count > 0)
            {
                result.BindingsSkipped += bindings.Count;
                result.Errors.AddRange(problems.Select(p => "Keyboard keys not written: " + p));
                return;
            }

            // What the profile wants, per aircraft: callback -> bind.
            HashSet<GameInputBinding> written = new HashSet<GameInputBinding>();
            HashSet<GameInputBinding> skipped = new HashSet<GameInputBinding>();
            HashSet<GameInputBinding> encoded = new HashSet<GameInputBinding>();
            HashSet<GameInputBinding> placed = new HashSet<GameInputBinding>();
            bool rightSide = false;
            foreach (KeySet set in sets)
            {
                List<Tuple<GameInputBinding, KeyRow, int, int>> wanted = new List<Tuple<GameInputBinding, KeyRow, int, int>>();
                foreach (GameInputBinding binding in bindings)
                {
                    int key;
                    int flags;
                    bool right;
                    GameAction action = request.Catalog.Find(binding.ActionId);
                    string reason = action == null ? "not in the BMS catalog." : action.IsAxis ? "a key cannot move a BMS axis." : EncodeKey(binding, out key, out flags, out right);
                    if (reason.Length > 0)
                    {
                        if (encoded.Add(binding))
                            SkipKey(binding, reason, skipped, result);
                        continue;
                    }
                    EncodeKey(binding, out key, out flags, out right);
                    if (binding.Aircraft != null && binding.Aircraft.Count > 0 && !binding.Aircraft.Any(a => AircraftId(a) == AircraftId(set.Aircraft)))
                        continue;
                    KeyRow row = set.Rows.FirstOrDefault(r => r.Changeable && r.Callback == action.Id && r.SameKey(key, flags)) ??
                                 set.Rows.FirstOrDefault(r => r.Changeable && r.Callback == action.Id);
                    if (row == null)
                        continue;
                    placed.Add(binding);
                    rightSide |= right;
                    Tuple<GameInputBinding, KeyRow, int, int> clash = wanted.FirstOrDefault(w => w.Item2 == row || (w.Item3 == key && w.Item4 == flags));
                    if (clash != null)
                    {
                        if (clash.Item2 == row && clash.Item3 == key && clash.Item4 == flags)
                            continue;
                        SkipKey(binding, clash.Item2 == row
                            ? "BMS has one key per function; it has the one of relation '" + clash.Item1.RelationName + "'."
                            : "the key is already used by relation '" + clash.Item1.RelationName + "'.", skipped, result);
                        continue;
                    }
                    wanted.Add(Tuple.Create(binding, row, key, flags));
                }

                HashSet<KeyRow> moving = new HashSet<KeyRow>(wanted.Select(w => w.Item2));
                // A bind that stays out keeps its row's old key, which another bind may want: repeat until nothing changes.
                bool again = true;
                while (again)
                {
                    again = false;
                    foreach (Tuple<GameInputBinding, KeyRow, int, int> want in wanted.ToList())
                    {
                        string holder = KeyHolder(set, want.Item1, want.Item2, want.Item3, want.Item4, moving, request, out _);
                        bool kept = request.Mode == GameExportMode.Add && want.Item2.Key.HasValue && !want.Item2.SameKey(want.Item3, want.Item4);
                        if (holder.Length == 0 && !kept)
                            continue;
                        if (kept)
                            SkipKey(want.Item1, "BMS has one key per function and already has one for it (" + KeyText(want.Item2.Key.Value, want.Item2.Flags) + ", " + set.Aircraft + "); \"only add\" keeps it.", skipped, result);
                        else
                        {
                            result.SkippedTakenInputs.Add(GameKeyInputs.Skipped(GameId, want.Item1, holder, set.Aircraft, request.Catalog));
                            skipped.Add(want.Item1);
                        }
                        wanted.Remove(want);
                        moving.Remove(want.Item2);
                        again = true;
                    }
                }

                foreach (Tuple<GameInputBinding, KeyRow, int, int> want in wanted)
                {
                    List<KeyRow> displaced;
                    KeyHolder(set, want.Item1, want.Item2, want.Item3, want.Item4, moving, request, out displaced);
                    foreach (KeyRow other in displaced)
                    {
                        result.Warnings.Add("Relation '" + want.Item1.RelationName + "' (" + want.Item1.ActionId + ") took the key " + KeyText(want.Item3, want.Item4) + " from '" + other.Text.Trim() + "' (" +
                                            other.Callback + ", " + set.Aircraft + "), which has no key now.");
                        set.Set(other, null, 0);
                    }
                    set.Set(want.Item2, want.Item3, want.Item4);
                    written.Add(want.Item1);
                }
            }

            foreach (GameInputBinding binding in bindings.Where(b => !placed.Contains(b) && !skipped.Contains(b)))
                SkipKey(binding, "the BMS key files" + (binding.Aircraft != null && binding.Aircraft.Count > 0 ? " of " + string.Join(", ", binding.Aircraft) : string.Empty) + " have no such function.", skipped, result);
            result.BindingsWritten += written.Count;
            result.BindingsSkipped += skipped.Count(b => !written.Contains(b));
            if (rightSide)
                result.Steps.Add("BMS does not tell the left Shift, Ctrl and Alt from the right ones: the keys work with both.");

            List<KeySet> changed = sets.Where(s => s.Changed).ToList();
            if (request.DryRun)
            {
                result.Steps.Add("Dry run: " + changed.Count.ToString(CultureInfo.InvariantCulture) + " BMS keyboard file(s) would change.");
                return;
            }
            foreach (KeySet set in changed)
                SaveKeys(set, result);
            result.Steps.Add(changed.Count == 0 ? "The BMS keyboard files already match." : changed.Count.ToString(CultureInfo.InvariantCulture) + " BMS keyboard file(s) changed.");
        }

        private static void SkipKey(GameInputBinding binding, string reason, HashSet<GameInputBinding> skipped, GameIoResult result)
        {
            skipped.Add(binding);
            string text = "Relation '" + binding.RelationName + "' (" + binding.ActionId + "): " + reason;
            if (!result.Warnings.Contains(text))
                result.Warnings.Add(text);
        }

        // The function that keeps the bind from its key ("" = free or may be taken; then displaced lists the rows that lose
        // it). Rows the profile moves away are no holders; radio menu keys (chord 0xFFFFFFFF) work in the menu only.
        private static string KeyHolder(KeySet set, GameInputBinding want, KeyRow own, int key, int flags, HashSet<KeyRow> moving, GameExportRequest request, out List<KeyRow> displaced)
        {
            displaced = new List<KeyRow>();
            foreach (KeyRow row in set.Rows.Where(r => r != own && r.Visibility != "-1" && r.Key.HasValue && r.SameKey(key, flags)))
            {
                if (moving.Contains(row) || own.SameKey(key, flags))
                    continue;
                bool changeable = row.Changeable && request.Catalog.Contains(row.Callback);
                if (!changeable || !request.TakesKey(want, row.Callback, set.Aircraft))
                    return row.Text.Trim() + (changeable ? string.Empty : " (JoyPro does not change this one)");
                displaced.Add(row);
            }
            return string.Empty;
        }

        private static void SaveKeys(KeySet set, GameIoResult result)
        {
            GameExportSafety.BackupBeforeOverwrite(set.Path, result.Warnings);
            byte[] bytes;
            if (set.Json != null)
            {
                bytes = new UTF8Encoding(false).GetBytes(BmsJson.Write(set.Json.Root));
                if (set.Json.HasBom)
                    bytes = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(bytes).ToArray();
            }
            else
                bytes = Encoding.GetEncoding(28591).GetBytes(string.Join(set.NewLine, set.Lines));
            FileAttributes attributes = File.GetAttributes(set.Path);
            bool readOnly = (attributes & FileAttributes.ReadOnly) != 0;
            string temp = set.Path + ".jptmp";
            try
            {
                if (readOnly)
                    File.SetAttributes(set.Path, attributes & ~FileAttributes.ReadOnly);
                File.WriteAllBytes(temp, bytes);
                SafeFileIo.CopyOverAndDelete(temp, set.Path);
                result.FilesWritten.Add(set.Path);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                result.Errors.Add("Could not write '" + set.Path + "': " + WriteProblems.Text(ex));
            }
            finally
            {
                if (readOnly && File.Exists(set.Path))
                    File.SetAttributes(set.Path, attributes);
            }
        }
    }
}
