using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using JoyPro.DeviceReference;
using JoyPro.Engine.Games;

namespace JoyPro.Engine
{
    // Voice commands of the profile for VoiceAttack (docs/voice-commands.md). A command belongs to a relation in one game and,
    // when the user chose one, one aircraft. It presses one key the game knows. JoyPro writes a .vap the user imports and
    // reads VoiceAttack's own files; it never writes into VoiceAttack's data.
    internal static class EngineVoice
    {
        internal const string FromProfile = "profile";
        internal const string FromGame = "game";
        internal const string FreeKey = "new";
        internal const string NoKey = "none";
        internal const int TrialCommands = 20;
        private const string Program = "VoiceAttack";
        private static readonly Regex Mark = new Regex(@"\[JoyPro:([0-9a-fA-F]{32})\]", RegexOptions.CultureInvariant);

        // One line of Pr0file.VoiceCommands (JSON).
        public sealed class Entry
        {
            public string Id { get; set; }
            public string Relation { get; set; }
            public string Game { get; set; }
            // "" = every aircraft of the relation.
            public string Plane { get; set; }
            public string Phrase { get; set; }
            // DirectInput names, "RightControl+G".
            public string Keys { get; set; }
            // "profile": a keyboard bind of the relation; "game": the key the game has for the action anyway.
            public string Source { get; set; }
            public double Seconds { get; set; }
            // The joystick button that starts the command in VoiceAttack too, "" = none.
            public string Device { get; set; }
            public string Input { get; set; }
            // The keyboard bind was added for this command: a new key takes its place, --remove-key takes it away again.
            public bool Added { get; set; }
            // The user built the command further in VoiceAttack: JoyPro leaves it out of its files.
            public bool Own { get; set; }
            // What the last written .vap had (null: never written).
            public Sent Sent { get; set; }

            public Entry()
            {
                Id = Relation = Game = Plane = Phrase = Keys = Device = Input = string.Empty;
                Source = FromProfile;
                Seconds = 0.1;
            }

            public bool Is(string relation, string game, string plane)
            {
                return Same(Relation, relation) && Same(Game, game) && Same(Plane, plane ?? string.Empty);
            }
        }

        public sealed class Sent
        {
            public string Phrase { get; set; }
            public string Keys { get; set; }
            public double Seconds { get; set; }
            public string Device { get; set; }
            public string Input { get; set; }
        }

        internal static bool Same(string a, string b)
        {
            return string.Equals((a ?? string.Empty).Trim(), (b ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase);
        }

        // ---- the list in the profile ----

        internal static List<Entry> Load()
        {
            List<Entry> entries = new List<Entry>();
            JavaScriptSerializer json = new JavaScriptSerializer();
            foreach (string line in InternalDataManagement.VoiceCommands ?? new List<string>())
            {
                Entry entry = null;
                try
                {
                    entry = json.Deserialize<Entry>(line);
                }
                catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
                {
                    JoyPro.Logging.JoyProLog.Warn("Voice", "A voice command of the profile was not read: " + ex.Message);
                }
                Guid id;
                if (entry == null || !Guid.TryParse(entry.Id, out id) || string.IsNullOrWhiteSpace(entry.Relation) || string.IsNullOrWhiteSpace(entry.Game) || entries.Any(e => e.Id == id.ToString("N")))
                    continue;
                entry.Id = id.ToString("N");
                entry.Plane = entry.Plane ?? string.Empty;
                entry.Phrase = entry.Phrase ?? string.Empty;
                entry.Keys = VoiceKeys.Normalize(entry.Keys);
                entry.Source = entry.Source == FromGame ? FromGame : FromProfile;
                entry.Device = entry.Device ?? string.Empty;
                entry.Input = entry.Input ?? string.Empty;
                if (double.IsNaN(entry.Seconds) || entry.Seconds < 0.01 || entry.Seconds > 30)
                    entry.Seconds = 0.1;
                entries.Add(entry);
            }
            return entries;
        }

        internal static void Save(IEnumerable<Entry> entries)
        {
            JavaScriptSerializer json = new JavaScriptSerializer();
            InternalDataManagement.VoiceCommands = entries.Select(e => json.Serialize(e)).ToList();
        }

        internal static void RenameRelation(string oldName, string newName)
        {
            if (InternalDataManagement.VoiceCommands == null || InternalDataManagement.VoiceCommands.Count == 0)
                return;
            List<Entry> entries = Load();
            foreach (Entry entry in entries.Where(e => Same(e.Relation, oldName)))
                entry.Relation = newName;
            Save(entries);
        }

        // The button of a voice command goes along when its device is replaced (map: old input -> new input, "" = stays).
        internal static List<string> FollowDevice(string oldDevice, string newDevice, Func<string, string> map)
        {
            List<string> moved = new List<string>();
            if (InternalDataManagement.VoiceCommands == null || InternalDataManagement.VoiceCommands.Count == 0)
                return moved;
            List<Entry> entries = Load();
            foreach (Entry entry in entries.Where(e => e.Input.Length > 0 && EngineAircraftGrips.SameDevice(e.Device, oldDevice)))
            {
                string target = EngineReservedInputs.Normalize(map(entry.Input));
                if (target.Length == 0)
                    continue;
                entry.Device = newDevice;
                entry.Input = target;
                moved.Add(entry.Phrase);
            }
            if (moved.Count > 0)
                Save(entries);
            return moved;
        }

        // ---- relations, their keys, and what could be said ----

        public sealed class Row
        {
            public string Relation { get; set; }
            public string Game { get; set; }
            public string Plane { get; set; }
            public string Category { get; set; }
            public string Phrase { get; set; }
            public string Keys { get; set; }
            public string KeysText { get; set; }
            // profile | game | new | none
            public string KeySource { get; set; }
            public string Note { get; set; }
            // The command the profile has for it, "" when none.
            public string Id { get; set; }
            public double Seconds { get; set; }
            public string Device { get; set; }
            public string DeviceName { get; set; }
            public string Input { get; set; }
            public string InputName { get; set; }
            // The number the device has in VoiceAttack, 0: not known (or no button).
            public int Joystick { get; set; }
            public bool OwnInVoiceAttack { get; set; }
            // Changed since the last file was written (or never written).
            public bool Pending { get; set; }

            public Row()
            {
                Relation = Game = Plane = Category = Phrase = Keys = KeysText = Note = Id = Device = DeviceName = Input = InputName = string.Empty;
                KeySource = NoKey;
                Seconds = 0.1;
            }
        }

        public sealed class GameItem
        {
            public string Game { get; set; }
            public string Name { get; set; }
            public List<string> Planes { get; set; }
        }

        public sealed class ListResult
        {
            // The games of the profile that can have voice commands (only without --game).
            public List<GameItem> Games { get; set; }
            public string Game { get; set; }
            public string GameName { get; set; }
            public string Plane { get; set; }
            public List<string> Planes { get; set; }
            public List<Row> Rows { get; set; }
            public int Commands { get; set; }
            public List<string> Notes { get; set; }
            public List<string> Warnings { get; set; }

            public ListResult()
            {
                Game = GameName = Plane = string.Empty;
                Games = new List<GameItem>();
                Planes = new List<string>();
                Rows = new List<Row>();
                Notes = new List<string>();
                Warnings = new List<string>();
            }
        }

        // A relation's actions of one game: (aircraft or "", id).
        internal static List<KeyValuePair<string, string>> ActionsOf(Relation relation, string game, string plane)
        {
            List<KeyValuePair<string, string>> actions = new List<KeyValuePair<string, string>>();
            foreach (RelationItem node in relation.NODES ?? new List<RelationItem>())
            {
                if (node == null || string.IsNullOrWhiteSpace(node.ID) || !VoiceGames.Matches(game, node.Game))
                    continue;
                Dictionary<string, bool> aircraft = node.AIRCRAFT ?? new Dictionary<string, bool>();
                if (aircraft.Count == 0)
                {
                    actions.Add(new KeyValuePair<string, string>(string.Empty, node.ID.Trim()));
                    continue;
                }
                foreach (KeyValuePair<string, bool> item in aircraft.Where(a => a.Value && !string.IsNullOrWhiteSpace(a.Key)))
                {
                    // (a game without aircraft has its own id there)
                    string own = VoiceGames.Matches(game, item.Key) ? string.Empty : item.Key.Trim();
                    if (plane.Length == 0 || own.Length == 0 || Same(own, plane))
                        actions.Add(new KeyValuePair<string, string>(own, node.ID.Trim()));
                }
            }
            return actions;
        }

        internal static List<string> PlanesOf(string game)
        {
            return (InternalDataManagement.AllRelations ?? new Dictionary<string, Relation>()).Values.Where(r => r != null && !r.ISAXIS)
                .SelectMany(r => ActionsOf(r, game, string.Empty)).Select(a => a.Key).Where(p => p.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static Bind MainOf(string name, Relation relation)
        {
            Bind bind;
            return InternalDataManagement.AllBinds != null && InternalDataManagement.AllBinds.TryGetValue(name, out bind) && bind != null ? bind : relation.bind;
        }

        private static List<Bind> KeyBinds(string name, Relation relation)
        {
            return MultiBind.ActiveBinds(relation, MainOf(name, relation)).Where(b => MultiBind.IsBound(relation, b) && KeyboardKeyNames.IsKeyboard(b.Joystick)).ToList();
        }

        // The keys the relation is bound to in the profile.
        private static List<string> KeysOf(string name, Relation relation)
        {
            return KeyBinds(name, relation).Where(b => !b.doubleTap).Select(b => VoiceKeys.Of(b.JButton, b.AllReformers)).Where(k => k.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        }

        // The game's and the profile's keys around one game and aircraft: finds the key of a relation, and free ones.
        internal sealed class KeyBook
        {
            private readonly string game;
            private readonly string plane;
            private readonly VoiceGameKeys gameKeys;
            private readonly HashSet<string> used = new HashSet<string>(StringComparer.Ordinal);
            private readonly Dictionary<string, List<string>> profile = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            public string Missing { get { return gameKeys.Missing; } }

            public KeyBook(string game, string plane, IEnumerable<Entry> entries)
            {
                this.game = game;
                this.plane = plane;
                gameKeys = VoiceGameKeys.Load(game, plane.Length > 0 ? new List<string> { plane } : PlanesOf(game));
                foreach (KeyValuePair<string, Relation> relation in InternalDataManagement.AllRelations.Where(r => r.Value != null))
                {
                    List<string> keys = KeyBinds(relation.Key, relation.Value).Select(b => VoiceKeys.Of(b.JButton, b.AllReformers)).Where(k => k.Length > 0).ToList();
                    used.UnionWith(keys);
                    if (keys.Count > 0 && ActionsOf(relation.Value, game, plane).Count > 0)
                        profile[relation.Key] = keys;
                }
                foreach (Modifier modifier in (InternalDataManagement.AllModifiers ?? new Dictionary<string, Modifier>()).Values.Where(m => m != null && KeyboardKeyNames.IsKeyboard(m.device)))
                    used.Add(VoiceKeys.Normalize(modifier.key));
                used.UnionWith(gameKeys.Items.Select(i => i.Keys));
                used.UnionWith(entries.Select(e => e.Keys));
            }

            // A key a relation got in this run.
            public void Use(string relation, string keys)
            {
                List<string> own;
                if (!profile.TryGetValue(relation, out own))
                    profile[relation] = own = new List<string>();
                own.Add(keys);
                used.Add(keys);
            }

            // The other relations and game actions on these keys, for a warning.
            public List<string> Others(string relation, string keys)
            {
                List<string> names = profile.Where(p => !Same(p.Key, relation) && p.Value.Contains(keys)).Select(p => p.Key).ToList();
                Relation own;
                HashSet<string> actions = new HashSet<string>(InternalDataManagement.AllRelations.TryGetValue(relation, out own) && own != null ? ActionsOf(own, game, plane).Select(a => a.Value) : new string[0], StringComparer.OrdinalIgnoreCase);
                names.AddRange(gameKeys.Items.Where(i => i.Keys == keys && !actions.Contains(i.ActionId)).Select(i => i.Title.Length > 0 ? i.Title : i.ActionId).Distinct(StringComparer.OrdinalIgnoreCase).Take(3));
                return names;
            }

            // The key the game has for the relation's actions in every aircraft meant; "" when there is none for all of them.
            public string GameKey(string relationName, Relation relation)
            {
                List<string> common = null;
                foreach (IGrouping<string, KeyValuePair<string, string>> aircraft in ActionsOf(relation, game, plane).GroupBy(a => a.Key, StringComparer.OrdinalIgnoreCase))
                {
                    HashSet<string> ids = new HashSet<string>(aircraft.Select(a => a.Value), StringComparer.OrdinalIgnoreCase);
                    List<string> keys = gameKeys.Items.Where(i => ids.Contains(i.ActionId) && (i.Plane.Length == 0 || Same(i.Plane, aircraft.Key))).Select(i => i.Keys).Distinct().ToList();
                    // (a key another relation of the profile has is taken from the game's own action at the next export)
                    keys.RemoveAll(k => profile.Any(p => !Same(p.Key, relationName) && p.Value.Contains(k)) || VoiceKeys.CodesOf(k).Count == 0);
                    common = common == null ? keys : common.Intersect(keys).ToList();
                }
                return common == null ? string.Empty : common.OrderBy(k => VoiceKeys.Split(k).Count).ThenBy(k => k.Length).ThenBy(k => k, StringComparer.Ordinal).FirstOrDefault() ?? string.Empty;
            }

            // A key nothing in the game or the profile uses; taken for this run. First keys that are free without a modifier
            // too: some games also act on the plain key.
            public string TakeFree()
            {
                List<string> plain = Enumerable.Range('A', 26).Select(c => ((char)c).ToString()).Concat(Enumerable.Range(0, 10).Select(d => "D" + d.ToString(CultureInfo.InvariantCulture)))
                    .Concat(Enumerable.Range(5, 8).Select(f => "F" + f.ToString(CultureInfo.InvariantCulture))).ToList();
                // (Right Alt is AltGr on many keyboards; the left keys are for typing by hand)
                foreach (string[] modifiers in new[] { new[] { "RightControl" }, new[] { "RightShift" }, new[] { "RightControl", "RightShift" }, new[] { "LeftControl", "RightShift" }, new[] { "LeftControl", "LeftShift" } })
                {
                    if (modifiers.Any(used.Contains))
                        continue;
                    foreach (string key in plain.OrderBy(k => used.Contains(k) ? 1 : 0))
                    {
                        string keys = VoiceKeys.Join(modifiers.Concat(new[] { key }));
                        if (VoiceKeys.CodesOf(keys).Count > 0 && used.Add(keys))
                            return keys;
                    }
                }
                return string.Empty;
            }
        }

        // The key of a stored command as it is now: its relation's bind may have another one since.
        internal static string CurrentKeys(Entry entry)
        {
            Relation relation;
            if (entry.Source == FromGame || !InternalDataManagement.AllRelations.TryGetValue(entry.Relation, out relation) || relation == null)
                return entry.Keys;
            List<string> keys = KeysOf(entry.Relation, relation);
            return keys.Contains(entry.Keys) ? entry.Keys : keys.FirstOrDefault() ?? string.Empty;
        }

        internal static string CategoryOf(Entry entry)
        {
            return CategoryOf(entry.Relation, entry.Game, entry.Plane);
        }

        private static string CategoryOf(string name, string game, string plane)
        {
            Relation relation;
            string group = InternalDataManagement.AllRelations.TryGetValue(name, out relation) && relation != null && relation.Groups != null ? relation.Groups.FirstOrDefault(g => !string.IsNullOrWhiteSpace(g)) ?? string.Empty : string.Empty;
            string where = plane.Length > 0 ? plane : VoiceGames.Name(game);
            return group.Length > 0 ? where + " - " + group.Trim() : where;
        }

        private static bool IsPending(Entry entry, string keys)
        {
            return !entry.Own && (entry.Sent == null || entry.Sent.Phrase != entry.Phrase || entry.Sent.Keys != keys || Math.Abs(entry.Sent.Seconds - entry.Seconds) > 0.0005 || !SameButton(entry, entry.Sent.Device, entry.Sent.Input));
        }

        private static bool SameButton(Entry entry, string device, string input)
        {
            return entry.Input.Length == 0 && string.IsNullOrEmpty(input) || entry.Input == (input ?? string.Empty) && EngineAircraftGrips.SameDevice(entry.Device, device ?? string.Empty);
        }

        private static List<GameItem> GamesOf()
        {
            return InternalDataManagement.AllRelations.Values.Where(r => r != null && !r.ISAXIS).SelectMany(r => r.NODES ?? new List<RelationItem>()).Where(n => n != null)
                .Select(n => string.IsNullOrWhiteSpace(n.Game) ? "DCS" : n.Game.Trim()).Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(VoiceGames.Resolve).Where(g => g.Length > 0 && g != EngineReservedImport.OpenKneeboard).Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(g => new GameItem { Game = g, Name = VoiceGames.Name(g), Planes = PlanesOf(g) }).OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        private static void AddJoysticks(ListResult result)
        {
            if (result.Rows.All(r => r.Input.Length == 0))
                return;
            Dictionary<int, string> joysticks = Joysticks(null);
            foreach (Row row in result.Rows.Where(r => r.Input.Length > 0))
                row.Joystick = NumberOf(joysticks, row.Device);
        }

        private static Row RowOf(Entry entry, KeyBook book)
        {
            Row row = new Row
            {
                Relation = entry.Relation, Game = entry.Game, Plane = entry.Plane, Category = CategoryOf(entry), Phrase = entry.Phrase, Id = entry.Id, Seconds = entry.Seconds,
                Device = entry.Device, DeviceName = entry.Device.Length == 0 ? string.Empty : NameOfDevice(entry.Device), Input = entry.Input,
                InputName = entry.Input.Length == 0 ? string.Empty : DeviceVocabulary.InputName(entry.Input), OwnInVoiceAttack = entry.Own, KeySource = entry.Source, Keys = CurrentKeys(entry)
            };
            row.KeysText = VoiceKeys.Show(row.Keys);
            row.Pending = IsPending(entry, row.Keys);
            Relation relation;
            if (!InternalDataManagement.AllRelations.TryGetValue(entry.Relation, out relation) || relation == null)
                row.Note = "This relation is no longer in the profile.";
            else if (row.Keys.Length == 0)
                row.Note = "The relation has no key any more. Choose a key again.";
            else if (entry.Source == FromGame && book != null && book.Missing.Length == 0 && book.GameKey(entry.Relation, relation) != row.Keys && !KeysOf(entry.Relation, relation).Contains(row.Keys))
                row.Note = "The game no longer has this key for the action. Choose a key again.";
            else if (book != null)
            {
                List<string> others = book.Others(entry.Relation, row.Keys);
                if (others.Count > 0)
                    row.Note = "The same key is also used by: " + string.Join(", ", others) + ".";
                else
                    row.Note = OneInputNote(entry.Relation, relation, entry.Game, entry.Source == FromProfile);
            }
            return row;
        }

        // A game that takes one input per action only gets the relation's main bind.
        private static string OneInputNote(string name, Relation relation, string game, bool needsBind)
        {
            string reason;
            Bind main = MainOf(name, relation);
            return needsBind && MultiBind.SupportOf(game, out reason) == MultiBind.ExportSupport.MainOnly && MultiBind.IsBound(relation, main) && !KeyboardKeyNames.IsKeyboard(main.Joystick)
                ? VoiceGames.Name(game) + " takes one input per action, and this relation has a joystick button: set the key in the game yourself."
                : string.Empty;
        }

        internal static string NameOfDevice(string device)
        {
            string alias = EngineDeviceAliases.Lookup(device);
            return string.IsNullOrWhiteSpace(alias) ? EngineAutoAssign.DeviceText(device) : alias;
        }

        // Every stored command that fits (null: all games, null: all aircraft).
        internal static ListResult List(string game, string plane)
        {
            List<Entry> entries = Load();
            ListResult result = new ListResult { Game = game ?? string.Empty, GameName = game == null ? string.Empty : VoiceGames.Name(game), Plane = plane ?? string.Empty };
            Dictionary<string, KeyBook> books = new Dictionary<string, KeyBook>(StringComparer.OrdinalIgnoreCase);
            foreach (Entry entry in entries.Where(e => (game == null || Same(e.Game, game)) && (plane == null || Same(e.Plane, plane))))
            {
                KeyBook book;
                if (!books.TryGetValue(entry.Game + "|" + entry.Plane, out book))
                    books[entry.Game + "|" + entry.Plane] = book = new KeyBook(entry.Game, entry.Plane, entries);
                result.Rows.Add(RowOf(entry, book));
            }
            result.Rows = result.Rows.OrderBy(r => r.Game, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Plane, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Category, StringComparer.CurrentCultureIgnoreCase).ThenBy(r => r.Relation, StringComparer.CurrentCultureIgnoreCase).ToList();
            result.Commands = result.Rows.Count;
            if (game != null)
                result.Planes = PlanesOf(game);
            else
                result.Games = GamesOf();
            AddJoysticks(result);
            return result;
        }

        // Every relation of the game that can have a voice command: the ones there are, and a proposal for the others.
        internal static ListResult Suggest(string game, string plane, ICollection<string> only = null)
        {
            List<Entry> entries = Load();
            ListResult result = new ListResult { Game = game, GameName = VoiceGames.Name(game), Plane = plane, Planes = PlanesOf(game) };
            KeyBook book = new KeyBook(game, plane, entries);
            HashSet<string> said = new HashSet<string>(entries.Where(e => Same(e.Game, game) && Same(e.Plane, plane)).SelectMany(e => VoicePhrases.Variants(e.Phrase)), StringComparer.Ordinal);
            foreach (KeyValuePair<string, Relation> item in InternalDataManagement.AllRelations.Where(r => r.Value != null && !r.Value.ISAXIS).OrderBy(r => r.Key, StringComparer.CurrentCultureIgnoreCase))
            {
                if (only != null && !only.Contains(item.Key, StringComparer.OrdinalIgnoreCase) || ActionsOf(item.Value, game, plane).Count == 0)
                    continue;
                Entry entry = entries.FirstOrDefault(e => e.Is(item.Key, game, plane));
                if (entry != null)
                {
                    result.Rows.Add(RowOf(entry, book));
                    result.Commands++;
                    continue;
                }
                Row row = new Row { Relation = item.Key, Game = game, Plane = plane, Category = CategoryOf(item.Key, game, plane) };
                row.Phrase = VoicePhrases.Unique(VoicePhrases.FromName(game, item.Key), said);
                said.UnionWith(VoicePhrases.Variants(row.Phrase));
                row.Keys = KeysOf(item.Key, item.Value).FirstOrDefault(k => VoiceKeys.CodesOf(k).Count > 0) ?? string.Empty;
                row.KeySource = FromProfile;
                if (row.Keys.Length == 0)
                {
                    row.Keys = book.GameKey(item.Key, item.Value);
                    row.KeySource = FromGame;
                }
                if (row.Keys.Length == 0)
                {
                    row.Keys = book.TakeFree();
                    row.KeySource = row.Keys.Length == 0 ? NoKey : FreeKey;
                    row.Note = row.Keys.Length == 0 ? "JoyPro found no free key. Choose one yourself." : OneInputNote(item.Key, item.Value, game, true);
                }
                else
                {
                    List<string> others = book.Others(item.Key, row.Keys);
                    row.Note = others.Count > 0 ? "The same key is also used by: " + string.Join(", ", others) + "." : OneInputNote(item.Key, item.Value, game, row.KeySource == FromProfile);
                }
                row.KeysText = VoiceKeys.Show(row.Keys);
                result.Rows.Add(row);
            }
            if (book.Missing.Length > 0)
                result.Warnings.Add(book.Missing);
            AddJoysticks(result);
            return result;
        }

        // ---- changing ----

        // Adds or changes the command of a relation. keys: null = the relation's or the game's own key; addKey: the user agrees
        // that a key the relation does not have becomes a keyboard bind of it. Returns "" or why nothing was changed.
        internal static string Set(List<Entry> entries, string relationName, string game, string plane, string phrase, string keys, bool addKey, double? seconds, string device, string input, List<string> notes, KeyBook book = null)
        {
            Relation relation;
            if (!InternalDataManagement.AllRelations.TryGetValue(relationName, out relation) || relation == null)
                return "There is no relation '" + relationName + "'.";
            if (relation.ISAXIS)
                return "'" + relationName + "' is an axis. A voice command can only press a button.";
            if (ActionsOf(relation, game, plane).Count == 0)
                return "'" + relationName + "' has no action in " + VoiceGames.Name(game) + (plane.Length > 0 ? " for " + plane : string.Empty) + ".";
            Entry entry = entries.FirstOrDefault(e => e.Is(relationName, game, plane));
            bool isNew = entry == null;
            HashSet<string> said = new HashSet<string>(entries.Where(e => e != entry && Same(e.Game, game) && Same(e.Plane, plane)).SelectMany(e => VoicePhrases.Variants(e.Phrase)), StringComparer.Ordinal);
            string wanted = phrase == null ? (isNew ? VoicePhrases.Unique(VoicePhrases.FromName(game, relationName), said) : entry.Phrase) : VoicePhrases.Clean(phrase);
            string problem = VoicePhrases.Problem(wanted);
            if (problem.Length > 0)
                return problem;
            string twice = VoicePhrases.Variants(wanted).FirstOrDefault(said.Contains);
            if (twice != null)
                return "'" + twice + "' already belongs to another command (" + entries.Where(e => e != entry && Same(e.Game, game) && Same(e.Plane, plane)).First(e => VoicePhrases.Variants(e.Phrase).Contains(twice)).Relation + "). Every phrase must be different.";
            if (seconds.HasValue && (double.IsNaN(seconds.Value) || seconds.Value < 0.01 || seconds.Value > 30))
                return "A key can be held for 0.01 to 30 seconds.";
            string token = input == null ? null : EngineReservedInputs.Normalize(input);
            JoyInput parsed;
            if (!string.IsNullOrEmpty(input) && (token.Length == 0 || !GameInputTokens.TryParse(token, out parsed) || parsed.Kind != JoyInputKind.Button || parsed.Index >= 128))
                return "VoiceAttack needs a plain button here. JoyPro cannot write hat directions and axes.";

            string source = isNew ? FromProfile : entry.Source, now = isNew ? string.Empty : CurrentKeys(entry), add = null;
            List<string> own = KeysOf(relationName, relation);
            if (keys != null || isNew)
            {
                string chosen = keys == null ? string.Empty : VoiceKeys.Normalize(keys);
                if (keys != null && chosen.Length == 0)
                    return "'" + keys + "' is no key JoyPro knows. Examples: G, RightControl+G, F5.";
                if (keys != null && VoiceKeys.CodesOf(chosen).Count == 0)
                    return "JoyPro does not know how VoiceAttack names the key " + VoiceKeys.Show(chosen) + ". Choose another one.";
                book = book ?? new KeyBook(game, plane, entries);
                string gameKey = book.GameKey(relationName, relation);
                if (chosen.Length == 0)
                    chosen = own.FirstOrDefault(k => VoiceKeys.CodesOf(k).Count > 0) ?? (gameKey.Length > 0 ? gameKey : book.TakeFree());
                if (chosen.Length == 0)
                    return "JoyPro found no free key for '" + relationName + "'. Choose one yourself.";
                source = own.Contains(chosen) ? FromProfile : chosen == gameKey ? FromGame : FreeKey;
                if (source == FreeKey)
                {
                    if (!addKey)
                        return "'" + relationName + "' has no key " + VoiceKeys.Show(chosen) + " yet. JoyPro adds it to the profile only when you agree (--add-key).";
                    if (!MultiBind.Enabled)
                        return "Several inputs per relation are switched off for this call, so JoyPro cannot add a key.";
                    add = chosen;
                    source = FromProfile;
                }
                List<string> others = book.Others(relationName, chosen);
                if (others.Count > 0)
                    notes.Add(VoiceKeys.Show(chosen) + " is also used by: " + string.Join(", ", others) + ".");
                now = chosen;
            }
            if (add != null)
            {
                // (the old key of this command, when no other command presses it, makes room for the new one)
                string old = isNew || !entry.Added || entry.Source != FromProfile ? string.Empty : CurrentKeys(entry);
                AddKeyBind(relationName, relation, add, old.Length > 0 && !entries.Any(e => e != entry && Same(e.Relation, relationName) && e.Source == FromProfile && CurrentKeys(e) == old) ? old : string.Empty);
                string note = OneInputNote(relationName, relation, game, true);
                if (note.Length > 0)
                    notes.Add(note);
            }
            if (book != null)
                book.Use(relationName, now);
            if (isNew)
            {
                entry = new Entry { Id = Guid.NewGuid().ToString("N"), Relation = relationName, Game = game, Plane = plane };
                entries.Add(entry);
            }
            entry.Added = add != null || entry.Added && entry.Source == source && now == entry.Keys;
            entry.Phrase = wanted;
            entry.Keys = now;
            entry.Source = source;
            entry.Seconds = seconds ?? entry.Seconds;
            if (input != null && !SameButton(entry, device, token))
            {
                entry.Device = token.Length == 0 ? string.Empty : device;
                entry.Input = token;
            }
            if (input != null && token.Length > 0)
                Reserve(entry, notes);
            return string.Empty;
        }

        // VoiceAttack listens to the button from now on: JoyPro leaves it free (engine/EngineReservedInputs.cs).
        private static void Reserve(Entry entry, List<string> notes)
        {
            string error = EngineReservedInputs.Update(items => EngineReservedInputs.Set(items, entry.Device, entry.Input, Program, entry.Phrase), notes);
            if (error.Length > 0)
                notes.Add(error);
        }

        // A keyboard bind next to the relation's other inputs; replace: the keys of the bind it takes the place of, or "".
        internal static void AddKeyBind(string relationName, Relation relation, string keys, string replace)
        {
            List<string> names = VoiceKeys.Split(keys);
            bool dcs = (relation.NODES ?? new List<RelationItem>()).Any(n => n != null && VoiceGames.IsDcs(string.IsNullOrWhiteSpace(n.Game) ? "DCS" : n.Game));
            Func<string, string> spell = k => dcs ? KeyboardKeyNames.ToDcs(k) : k;
            List<string> reformers = new List<string>();
            foreach (string key in names.Take(names.Count - 1))
            {
                Modifier known = (InternalDataManagement.AllModifiers ?? new Dictionary<string, Modifier>()).Values.FirstOrDefault(m => m != null && KeyboardKeyNames.IsKeyboard(m.device) && KeyboardKeyNames.SameKey(m.key, key));
                Modifier modifier = known == null ? new Modifier { name = spell(key), device = "Keyboard", key = spell(key) } : known.Copy();
                reformers.Add(modifier.toReformerString());
            }
            Bind bind = replace.Length == 0 ? null : KeyBinds(relationName, relation).FirstOrDefault(b => VoiceKeys.Of(b.JButton, b.AllReformers) == replace);
            Bind main = MainOf(relationName, relation);
            if (bind == null)
            {
                bind = MultiBind.NewExtra(relation);
                if (!MultiBind.IsBound(relation, main))
                {
                    relation.bind = bind;
                    InternalDataManagement.AllBinds[relationName] = bind;
                }
                else
                    MultiBind.Add(relation, bind);
            }
            bind.Joystick = "Keyboard";
            bind.JAxis = string.Empty;
            bind.JButton = spell(names[names.Count - 1]);
            bind.doubleTap = false;
            bind.AllReformers = reformers;
            InternalDataManagement.ResyncBindsToMods();
            InternalDataManagement.ResyncRelations();
            InternalDataManagement.RecalcFigures();
        }

        // Takes the keyboard bind of a removed command away again.
        internal static void RemoveKeyBind(string relationName, string keys)
        {
            Relation relation;
            if (keys.Length == 0 || !InternalDataManagement.AllRelations.TryGetValue(relationName, out relation) || relation == null)
                return;
            Bind bind = KeyBinds(relationName, relation).LastOrDefault(b => VoiceKeys.Of(b.JButton, b.AllReformers) == keys);
            if (bind == null)
                return;
            if (relation.ExtraBinds == null || !relation.ExtraBinds.Remove(bind))
            {
                bind.Joystick = bind.JButton = string.Empty;
                bind.AllReformers = new List<string>();
            }
            MultiBind.Normalize(relation);
            InternalDataManagement.ResyncBindsToMods();
            InternalDataManagement.ResyncRelations();
            InternalDataManagement.RecalcFigures();
        }

        // ---- which joystick number a device has in VoiceAttack ----

        internal static Dictionary<int, string> Joysticks(IDictionary<int, string> chosen)
        {
            Dictionary<int, string> devices = new Dictionary<int, string>();
            EngineReservedImport.Names names = new EngineReservedImport.Names();
            foreach (VoiceAttackFile.Joystick joystick in VoiceAttackFile.Joysticks())
            {
                string device = names.Of(joystick.Guid);
                if (device.Length > 0)
                    devices[joystick.Number] = device;
            }
            foreach (KeyValuePair<int, string> remembered in EngineReservedInputs.VoiceAttackJoysticks().Where(j => !devices.ContainsKey(j.Key)))
                devices[remembered.Key] = remembered.Value;
            foreach (KeyValuePair<int, string> choice in chosen ?? new Dictionary<int, string>())
            {
                foreach (int other in devices.Where(d => EngineAircraftGrips.SameDevice(d.Value, choice.Value)).Select(d => d.Key).ToList())
                    devices.Remove(other);
                devices[choice.Key] = choice.Value;
            }
            return devices;
        }

        internal static int NumberOf(Dictionary<int, string> joysticks, string device)
        {
            return joysticks.Where(j => EngineAircraftGrips.SameDevice(j.Value, device)).Select(j => j.Key).OrderBy(n => n).FirstOrDefault();
        }

        // ---- the file for VoiceAttack ----

        public sealed class ExportFile
        {
            public string Game { get; set; }
            public string Plane { get; set; }
            public string Name { get; set; }
            public string File { get; set; }
            public int Commands { get; set; }
        }

        public sealed class ExportResult
        {
            public List<ExportFile> Files { get; set; }
            // "phrase: why"
            public List<string> LeftOut { get; set; }
            public List<string> Notes { get; set; }
            public List<string> NextSteps { get; set; }

            public ExportResult()
            {
                Files = new List<ExportFile>();
                LeftOut = new List<string>();
                Notes = new List<string>();
                NextSteps = new List<string>();
            }
        }

        internal static string DefaultFolder()
        {
            return Path.Combine(global::JoyPro.Logging.JoyProDataFolder.Root(), "voice");
        }

        internal static string ProfileName(string game, string plane)
        {
            return "JoyPro " + (plane.Length > 0 ? plane + " (" + VoiceGames.Name(game) + ")" : VoiceGames.Name(game));
        }

        internal static string SafeFileName(string name)
        {
            string file = new string(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray()).Trim(' ', '.');
            return file.Length == 0 ? "JoyPro" : file.Length > 120 ? file.Substring(0, 120).Trim() : file;
        }

        // "" or why JoyPro does not write there: VoiceAttack's own folders are never touched.
        internal static string WriteProblem(string path)
        {
            string full;
            try
            {
                full = Path.GetFullPath(path);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException)
            {
                return "This is no usable file name: " + path;
            }
            foreach (string folder in new[] { Path.Combine(KnownFolders.RoamingAppData(), "VoiceAttack2"), Path.Combine(KnownFolders.RoamingAppData(), "VoiceAttack"), Path.Combine(KnownFolders.LocalAppData(), "VoiceAttack.com") })
            {
                if (full.StartsWith(folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
                    return "JoyPro never writes into VoiceAttack's own folder. Choose another folder and import the file in VoiceAttack.";
            }
            return full.EndsWith(".vap", StringComparison.OrdinalIgnoreCase) ? string.Empty : "The file must end with .vap.";
        }

        // One write path for every .vap: a temporary file, then replace.
        internal static void WriteFile(string path, byte[] bytes)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            string temp = path + ".tmp";
            File.WriteAllBytes(temp, bytes);
            SafeFileIo.ReplaceFile(temp, path);
        }

        internal static string Export(List<Entry> entries, string game, string plane, string file, bool changedOnly, IDictionary<int, string> chosen, ExportResult result)
        {
            List<Entry> meant = entries.Where(e => (game == null || Same(e.Game, game)) && (plane == null || Same(e.Plane, plane))).ToList();
            if (meant.Count == 0)
                return "The profile has no voice commands" + (game == null ? string.Empty : " for " + VoiceGames.Name(game) + (string.IsNullOrEmpty(plane) ? string.Empty : " " + plane)) + " yet.";
            List<IGrouping<string, Entry>> sets = meant.GroupBy(e => e.Game + "|" + e.Plane, StringComparer.OrdinalIgnoreCase).ToList();
            if (file != null && sets.Count > 1)
                return "These commands belong to several games or aircraft, each gets its own file. Leave out --file, or name one with --game and --plane.";
            Dictionary<int, string> joysticks = null;
            List<Tuple<string, byte[], ExportFile, List<Tuple<Entry, Sent>>>> ready = new List<Tuple<string, byte[], ExportFile, List<Tuple<Entry, Sent>>>>();
            foreach (IGrouping<string, Entry> set in sets)
            {
                Entry first = set.First();
                List<VoiceAttackProfileWriter.Command> commands = new List<VoiceAttackProfileWriter.Command>();
                List<Tuple<Entry, Sent>> sent = new List<Tuple<Entry, Sent>>();
                foreach (Entry entry in set.OrderBy(e => CategoryOf(e), StringComparer.CurrentCultureIgnoreCase).ThenBy(e => e.Phrase, StringComparer.CurrentCultureIgnoreCase))
                {
                    string keys = CurrentKeys(entry);
                    List<int> codes = VoiceKeys.CodesOf(keys);
                    Relation relation;
                    if (entry.Own)
                    {
                        result.LeftOut.Add(entry.Phrase + ": you built this command further in VoiceAttack, so JoyPro leaves it alone.");
                        continue;
                    }
                    if (!InternalDataManagement.AllRelations.TryGetValue(entry.Relation, out relation) || relation == null)
                    {
                        result.LeftOut.Add(entry.Phrase + ": the relation '" + entry.Relation + "' is no longer in the profile.");
                        continue;
                    }
                    if (codes.Count == 0)
                    {
                        result.LeftOut.Add(entry.Phrase + ": '" + entry.Relation + "' has no key VoiceAttack can press.");
                        continue;
                    }
                    if (changedOnly && !IsPending(entry, keys))
                        continue;
                    Guid id = new Guid(entry.Id);
                    VoiceAttackProfileWriter.Command command = new VoiceAttackProfileWriter.Command
                    {
                        Id = id, Phrase = string.Join(";", VoicePhrases.Split(entry.Phrase).Select(p => p.Trim())), Category = CategoryOf(entry), Keys = codes, Seconds = entry.Seconds,
                        Description = EngineReservedImport.CleanAction(entry.Relation) + " [JoyPro:" + entry.Id + "]"
                    };
                    Sent now = new Sent { Phrase = entry.Phrase, Keys = keys, Seconds = entry.Seconds, Device = string.Empty, Input = string.Empty };
                    if (entry.Input.Length > 0)
                    {
                        joysticks = joysticks ?? Joysticks(chosen);
                        JoyInput button;
                        command.Joystick = NumberOf(joysticks, entry.Device);
                        if (command.Joystick == 0 || !GameInputTokens.TryParse(entry.Input, out button))
                        {
                            command.Joystick = 0;
                            result.Notes.Add(entry.Phrase + ": JoyPro does not know which joystick number " + NameOfDevice(entry.Device) + " has in VoiceAttack, so the file has no button for it. Choose the number, then make the file again.");
                        }
                        else
                        {
                            command.Button = button.Index;
                            now.Device = entry.Device;
                            now.Input = entry.Input;
                        }
                    }
                    commands.Add(command);
                    sent.Add(Tuple.Create(entry, now));
                }
                if (commands.Count == 0)
                    continue;
                string name = ProfileName(first.Game, first.Plane), path = file ?? Path.Combine(DefaultFolder(), SafeFileName(name) + ".vap"), problem = WriteProblem(path);
                if (problem.Length > 0)
                    return problem;
                ready.Add(Tuple.Create(path, VoiceAttackProfileWriter.Write(name, commands),
                    new ExportFile { Game = first.Game, Plane = first.Plane, Name = name, File = Path.GetFullPath(path), Commands = commands.Count }, sent));
            }
            if (ready.Count == 0)
                return changedOnly && result.LeftOut.Count == 0 ? "Nothing has changed since the last file for VoiceAttack." : "No command can be written: " + string.Join(" ", result.LeftOut);
            foreach (Tuple<string, byte[], ExportFile, List<Tuple<Entry, Sent>>> item in ready)
            {
                try
                {
                    WriteFile(item.Item1, item.Item2);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    return "The file could not be written (" + item.Item1 + "): " + WriteProblems.Text(ex);
                }
                foreach (Tuple<Entry, Sent> pair in item.Item4)
                    pair.Item1.Sent = pair.Item2;
                result.Files.Add(item.Item3);
                if (item.Item3.Commands > TrialCommands)
                    result.Notes.Add("This file has " + item.Item3.Commands.ToString(CultureInfo.InvariantCulture) + " commands. The free trial of VoiceAttack keeps 20 commands in its one profile and may drop the rest.");
            }
            result.NextSteps.AddRange(ImportSteps());
            result.NextSteps.Add("Export the profile to the game too, with the keyboard switched on, so that the game knows the new keys.");
            return string.Empty;
        }

        internal static List<string> ImportSteps()
        {
            return new List<string>
            {
                "In VoiceAttack, open your profile (Edit Profile) and click Import Commands at the bottom left. Choose the file.",
                "Commands in red are there already: leave them ticked to update them. Click Import, then Done.",
                "When a phrase has changed, VoiceAttack may keep the old command as well: delete the old one."
            };
        }

        // ---- reading VoiceAttack back ----

        public sealed class Change
        {
            // "<id>|<what>", what --take names; "" when there is nothing to take over.
            public string Key { get; set; }
            public string Id { get; set; }
            public string Relation { get; set; }
            public string Game { get; set; }
            public string Plane { get; set; }
            public string Phrase { get; set; }
            // phrase | key | hold | button | steps | deleted | new
            public string What { get; set; }
            public string InJoyPro { get; set; }
            public string InVoiceAttack { get; set; }
            // Changed in VoiceAttack ("there"), in JoyPro since the last file ("here"), or in both ("both").
            public string Where { get; set; }
            public bool CanTake { get; set; }
            public string Note { get; set; }

            public Change()
            {
                Key = Id = Relation = Game = Plane = Phrase = What = InJoyPro = InVoiceAttack = Note = string.Empty;
                Where = "there";
            }
        }

        public sealed class ReadResult
        {
            public string File { get; set; }
            public bool Found { get; set; }
            public string Error { get; set; }
            public string VoiceAttackProfile { get; set; }
            public int OwnCommands { get; set; }
            public int OtherCommands { get; set; }
            public int Unchanged { get; set; }
            public List<Change> Changes { get; set; }
            public List<string> Taken { get; set; }
            public List<string> Warnings { get; set; }

            public ReadResult()
            {
                File = Error = VoiceAttackProfile = string.Empty;
                Changes = new List<Change>();
                Taken = new List<string>();
                Warnings = new List<string>();
            }
        }

        // The id JoyPro gave a command: the mark in its description; without one, the command's own id.
        internal static string IdOf(VoiceAttackCommand command, ICollection<string> known)
        {
            Match mark = Mark.Match(command.Description);
            if (mark.Success)
                return mark.Groups[1].Value.ToLowerInvariant();
            foreach (string id in new[] { command.Id.ToString("N"), command.OtherId.ToString("N") })
            {
                if (command.Id != Guid.Empty && known.Contains(id))
                    return id;
            }
            return string.Empty;
        }

        // take: the keys of changes to take over ("*": every one that can be taken without a doubt); relationsFor: the
        // relation the user chose for a new command.
        internal static ReadResult Read(List<Entry> entries, string file, string game, string plane, string vaProfile, IDictionary<int, string> chosen, ICollection<string> take, IDictionary<string, string> relationsFor)
        {
            ReadResult result = new ReadResult();
            if (string.IsNullOrWhiteSpace(file))
            {
                file = VoiceAttackFile.DefaultPath();
                if (!File.Exists(file))
                {
                    result.Error = "VoiceAttack's commands were not found on this PC (" + file + "). Choose a .vap file or VoiceAttack.dat.";
                    return result;
                }
            }
            result.File = file;
            VoiceAttackContents contents;
            try
            {
                contents = VoiceAttackContents.Read(file);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is FormatException || ex is ArgumentException || ex is NotSupportedException || ex is OutOfMemoryException)
            {
                JoyPro.Logging.JoyProLog.Warn("Voice", "VoiceAttack's file was not read: " + ex.Message);
                result.Error = ex is FormatException ? "JoyPro cannot read this file: it is damaged, or no VoiceAttack profile." : "JoyPro cannot open this file: " + WriteProblems.Text(ex);
                return result;
            }
            result.Found = true;
            if (contents.UnreadProfiles > 0)
                result.Warnings.Add("JoyPro could not read every VoiceAttack profile (" + contents.UnreadProfiles.ToString(CultureInfo.InvariantCulture) + " left out).");
            HashSet<string> known = new HashSet<string>(entries.Select(e => e.Id), StringComparer.OrdinalIgnoreCase);
            Dictionary<VoiceAttackCommand, string> ids = contents.Commands.ToDictionary(c => c, c => IdOf(c, known));
            result.OwnCommands = ids.Count(i => i.Value.Length > 0);
            result.OtherCommands = ids.Count - result.OwnCommands;
            int strangers = ids.Where(i => i.Value.Length > 0 && !known.Contains(i.Value)).Select(i => i.Value).Distinct().Count();
            if (strangers > 0)
                result.Warnings.Add((strangers == 1 ? "1 command comes" : strangers.ToString(CultureInfo.InvariantCulture) + " commands come") + " from JoyPro but not from this profile. JoyPro leaves them alone.");
            Dictionary<int, string> joysticks = null;
            KeyBook newBook = null;
            string newBookFor = null;
            List<string> profilesUsed = new List<string>();
            foreach (IGrouping<string, Entry> set in entries.Where(e => (game == null || Same(e.Game, game)) && (plane == null || Same(e.Plane, plane))).GroupBy(e => e.Game + "|" + e.Plane, StringComparer.OrdinalIgnoreCase).ToList())
            {
                Entry first = set.First();
                HashSet<string> mine = new HashSet<string>(set.Select(e => e.Id), StringComparer.OrdinalIgnoreCase);
                // The VoiceAttack profile with most of the commands (the last one of equals: imported last).
                List<string> profiles = contents.Commands.Where(c => mine.Contains(ids[c]) && (vaProfile == null || Same(c.Profile, vaProfile))).GroupBy(c => c.Profile).Select((g, i) => new { g.Key, Count = g.Select(c => ids[c]).Distinct().Count(), i })
                    .OrderByDescending(p => p.Count).ThenByDescending(p => p.i).Select(p => p.Key).ToList();
                if (profiles.Count == 0)
                {
                    if (set.Any(e => e.Sent != null))
                        result.Warnings.Add("None of the voice commands for " + ProfileName(first.Game, first.Plane).Substring(7) + " is in VoiceAttack yet. Import JoyPro's file there first (and click Done).");
                    continue;
                }
                if (profiles.Count > 1)
                    result.Warnings.Add("Several VoiceAttack profiles have JoyPro's commands (" + string.Join(", ", profiles) + "). JoyPro compares with '" + profiles[0] + "'.");
                if (!profilesUsed.Contains(profiles[0]))
                    profilesUsed.Add(profiles[0]);
                List<VoiceAttackCommand> there = contents.Commands.Where(c => c.Profile == profiles[0]).ToList();
                foreach (Entry entry in set.ToList())
                {
                    List<VoiceAttackCommand> copies = there.Where(c => Same(ids[c], entry.Id)).ToList();
                    string keys = CurrentKeys(entry);
                    if (copies.Count == 0)
                    {
                        if (entry.Sent != null && !entry.Own)
                            result.Changes.Add(new Change { Key = entry.Id + "|deleted", Id = entry.Id, Relation = entry.Relation, Game = entry.Game, Plane = entry.Plane, Phrase = entry.Phrase, What = "deleted", InJoyPro = entry.Phrase,
                                CanTake = true, Note = "The command is not in VoiceAttack: deleted there, or not imported. Taking this over removes it from JoyPro too; the key stays in the profile." });
                        continue;
                    }
                    VoiceAttackCommand command = copies.FirstOrDefault(c => VoicePhrases.Clean(c.Phrase) == entry.Phrase) ?? copies.FirstOrDefault(c => entry.Sent == null || VoicePhrases.Clean(c.Phrase) != entry.Sent.Phrase) ?? copies[0];
                    if (copies.Count > 1)
                        result.Warnings.Add("VoiceAttack has '" + entry.Phrase + "' " + copies.Count.ToString(CultureInfo.InvariantCulture) + " times (also as: " + string.Join(", ", copies.Where(c => c != command).Select(c => EngineReservedImport.CleanAction(c.Phrase))) + "). Delete the old one there.");
                    int before = result.Changes.Count;
                    Sent sent = entry.Sent ?? new Sent { Phrase = entry.Phrase, Keys = keys, Seconds = entry.Seconds, Device = entry.Device, Input = entry.Input };
                    string phrase = VoicePhrases.Clean(command.Phrase);
                    if (phrase != entry.Phrase)
                        Add(result, entry, "phrase", entry.Phrase, phrase, phrase == sent.Phrase, entry.Phrase == sent.Phrase, VoicePhrases.Problem(phrase));
                    if (!command.Spoken || !command.Enabled)
                        result.Warnings.Add("'" + entry.Phrase + "' is switched off in VoiceAttack.");
                    VoiceAttackStep press = command.OnlyKeyPress();
                    if (press == null)
                    {
                        if (!entry.Own)
                            Add(result, entry, "steps", VoiceKeys.Show(keys), command.Steps.Count == 0 ? "nothing" : command.Steps.Count.ToString(CultureInfo.InvariantCulture) + " steps of your own", false, true, string.Empty,
                                "You changed what this command does. Taking this over means: JoyPro leaves the command out of its files, so your steps stay.");
                    }
                    else
                    {
                        string pressed = VoiceKeys.FromCodes(press.Keys);
                        if (pressed != keys)
                            Add(result, entry, "key", VoiceKeys.Show(keys), pressed.Length == 0 ? "a key JoyPro does not know" : VoiceKeys.Show(pressed), pressed == sent.Keys, keys == sent.Keys,
                                pressed.Length == 0 ? "JoyPro does not know this key. Choose another one in VoiceAttack." : string.Empty, KeyNote(entries, entry, pressed, ref newBook, ref newBookFor), pressed);
                        if (Math.Abs(press.Seconds - entry.Seconds) > 0.0005)
                        {
                            string span = press.Seconds.ToString("0.###", CultureInfo.InvariantCulture);
                            Add(result, entry, "hold", entry.Seconds.ToString("0.###", CultureInfo.InvariantCulture) + " s", span + " s", Math.Abs(press.Seconds - sent.Seconds) < 0.0005, Math.Abs(entry.Seconds - sent.Seconds) < 0.0005,
                                press.Seconds < 0.01 || press.Seconds > 30 ? "JoyPro takes 0.01 to 30 seconds." : string.Empty, string.Empty, span);
                        }
                    }
                    joysticks = joysticks ?? Joysticks(chosen);
                    CompareButton(result, entry, sent, command, joysticks);
                    if (result.Changes.Count == before)
                        result.Unchanged++;
                }
                foreach (VoiceAttackCommand command in there.Where(c => ids[c].Length == 0 && c.Enabled && c.Spoken))
                {
                    VoiceAttackStep press = command.OnlyKeyPress();
                    string pressed = press == null ? string.Empty : VoiceKeys.FromCodes(press.Keys), phrase = VoicePhrases.Clean(command.Phrase);
                    if (pressed.Length == 0 || VoicePhrases.Problem(phrase).Length > 0)
                        continue;
                    string key = "new|" + command.Id.ToString("N");
                    string relation = null;
                    if (relationsFor != null)
                        relationsFor.TryGetValue(key, out relation);
                    if (relation == null)
                    {
                        List<string> fits = InternalDataManagement.AllRelations.Where(r => r.Value != null && !r.Value.ISAXIS && ActionsOf(r.Value, first.Game, first.Plane).Count > 0 && KeysOf(r.Key, r.Value).Contains(pressed)).Select(r => r.Key).ToList();
                        relation = fits.Count == 1 ? fits[0] : string.Empty;
                    }
                    bool taken = entries.Any(e => e.Is(relation, first.Game, first.Plane));
                    result.Changes.Add(new Change
                    {
                        Key = key, Relation = relation, Game = first.Game, Plane = first.Plane, Phrase = phrase, What = "new", InVoiceAttack = phrase + " (" + VoiceKeys.Show(pressed) + ")", CanTake = relation.Length > 0 && !taken,
                        Note = taken ? "'" + relation + "' has a voice command already." : relation.Length == 0 ? "Your own command. JoyPro does not know which relation it belongs to: choose one to take it over, or leave it." : "Your own command. Its key belongs to this relation. You can take it over, or leave it."
                    });
                }
            }
            result.VoiceAttackProfile = string.Join(", ", profilesUsed);
            if (take != null && take.Count > 0)
                Take(entries, result, contents, joysticks ?? new Dictionary<int, string>(), take);
            return result;
        }

        private static string KeyNote(List<Entry> entries, Entry entry, string pressed, ref KeyBook book, ref string bookFor)
        {
            if (pressed.Length == 0)
                return string.Empty;
            string wanted = entry.Game + "|" + entry.Plane;
            if (book == null || bookFor != wanted)
            {
                book = new KeyBook(entry.Game, entry.Plane, entries);
                bookFor = wanted;
            }
            List<string> others = book.Others(entry.Relation, pressed);
            return others.Count > 0 ? "Careful, this key is also used by: " + string.Join(", ", others) + "." : string.Empty;
        }

        private static void Add(ReadResult result, Entry entry, string what, string here, string there, bool thereIsOld, bool hereIsOld, string problem, string note = "", string value = null)
        {
            Change change = new Change
            {
                Key = entry.Id + "|" + what, Id = entry.Id, Relation = entry.Relation, Game = entry.Game, Plane = entry.Plane, Phrase = entry.Phrase, What = what, InJoyPro = here, InVoiceAttack = there,
                Where = thereIsOld ? "here" : hereIsOld ? "there" : "both", CanTake = !thereIsOld && problem.Length == 0, Note = problem.Length > 0 ? problem : note
            };
            if (thereIsOld)
                change.Note = "You changed this in JoyPro. Make a new file and import it in VoiceAttack.";
            else if (change.Where == "both" && problem.Length == 0)
                change.Note = ("Changed in both programs since the last file. " + note).Trim();
            result.Changes.Add(change);
        }

        private static void CompareButton(ReadResult result, Entry entry, Sent sent, VoiceAttackCommand command, Dictionary<int, string> joysticks)
        {
            string device = string.Empty, input = string.Empty, text = "no button", problem = string.Empty;
            if (command.ButtonOn && command.Joystick > 0)
            {
                text = "Joystick " + command.Joystick.ToString(CultureInfo.InvariantCulture) + " Button " + (command.Button + 1).ToString(CultureInfo.InvariantCulture);
                if (command.Button < 0 || command.Button >= 128 || command.Joystick2 > 0 && command.Button2 >= 0 || command.OnRelease)
                {
                    problem = "JoyPro can only take over a single button (no hat, no two buttons, not on release).";
                    text = command.Button >= 128 ? "a hat direction" : text;
                }
                else if (!joysticks.TryGetValue(command.Joystick, out device))
                {
                    device = string.Empty;
                    problem = "JoyPro does not know which device Joystick " + command.Joystick.ToString(CultureInfo.InvariantCulture) + " is in VoiceAttack. Choose it.";
                }
                else
                {
                    input = GameInputTokens.ButtonToken(command.Button);
                    text = NameOfDevice(device) + " " + DeviceVocabulary.InputName(input);
                }
            }
            if (problem.Length == 0 && SameButton(entry, device, input))
                return;
            bool old = problem.Length == 0 && (input.Length == 0 ? string.IsNullOrEmpty(sent.Input) : input == (sent.Input ?? string.Empty) && EngineAircraftGrips.SameDevice(device, sent.Device ?? string.Empty));
            Add(result, entry, "button", entry.Input.Length == 0 ? "no button" : NameOfDevice(entry.Device) + " " + DeviceVocabulary.InputName(entry.Input), text, old, SameButton(entry, sent.Device, sent.Input), problem);
        }

        private static void Take(List<Entry> entries, ReadResult result, VoiceAttackContents contents, Dictionary<int, string> joysticks, ICollection<string> take)
        {
            bool all = take.Contains("*");
            HashSet<string> known = new HashSet<string>(entries.Select(e => e.Id), StringComparer.OrdinalIgnoreCase);
            foreach (Change change in result.Changes.ToList())
            {
                // ("everything" is what was only changed in VoiceAttack and leaves no question)
                bool wanted = take.Contains(change.Key) || all && change.CanTake && change.Where == "there" && change.Note.Length == 0;
                if (!wanted || !change.CanTake)
                    continue;
                string problem = string.Empty;
                Entry entry = entries.FirstOrDefault(e => e.Id == change.Id);
                VoiceAttackCommand command = change.What == "new" ? contents.Commands.FirstOrDefault(c => "new|" + c.Id.ToString("N") == change.Key)
                    : contents.Commands.Where(c => Same(IdOf(c, known), change.Id) && result.VoiceAttackProfile.Split(new[] { ", " }, StringSplitOptions.None).Contains(c.Profile))
                        .OrderBy(c => entry != null && VoicePhrases.Clean(c.Phrase) == entry.Phrase ? 0 : entry != null && entry.Sent != null && VoicePhrases.Clean(c.Phrase) == entry.Sent.Phrase ? 2 : 1).FirstOrDefault();
                Sent sent = entry == null ? null : entry.Sent ?? (entry.Sent = new Sent { Phrase = entry.Phrase, Keys = CurrentKeys(entry), Seconds = entry.Seconds, Device = entry.Device, Input = entry.Input });
                switch (change.What)
                {
                    case "deleted":
                        entries.Remove(entry);
                        break;
                    case "phrase":
                        problem = Set(entries, entry.Relation, entry.Game, entry.Plane, command.Phrase, null, false, null, null, null, result.Warnings);
                        sent.Phrase = entry.Phrase;
                        break;
                    case "hold":
                        entry.Seconds = sent.Seconds = Math.Round(command.OnlyKeyPress().Seconds, 3);
                        break;
                    case "steps":
                        entry.Own = true;
                        break;
                    case "key":
                    {
                        string pressed = VoiceKeys.FromCodes(command.OnlyKeyPress().Keys);
                        problem = Set(entries, entry.Relation, entry.Game, entry.Plane, null, pressed, true, null, null, null, result.Warnings);
                        if (problem.Length == 0)
                            sent.Keys = pressed;
                        break;
                    }
                    case "button":
                    {
                        string device = string.Empty;
                        bool on = command.ButtonOn && command.Joystick > 0 && joysticks.TryGetValue(command.Joystick, out device);
                        entry.Device = on ? device : string.Empty;
                        entry.Input = on ? GameInputTokens.ButtonToken(command.Button) : string.Empty;
                        sent.Device = entry.Device;
                        sent.Input = entry.Input;
                        if (on)
                            Reserve(entry, result.Warnings);
                        break;
                    }
                    case "new":
                    {
                        VoiceAttackStep press = command.OnlyKeyPress();
                        problem = Set(entries, change.Relation, change.Game, change.Plane, command.Phrase, VoiceKeys.FromCodes(press.Keys), true, press.Seconds < 0.01 ? (double?)null : Math.Min(30, press.Seconds), null, null, result.Warnings);
                        break;
                    }
                }
                if (problem.Length > 0)
                {
                    change.Note = problem;
                    result.Warnings.Add(change.Phrase + ": " + problem);
                    continue;
                }
                result.Taken.Add(change.Key);
                result.Changes.Remove(change);
            }
        }
    }
}
