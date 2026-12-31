using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JoyPro.Engine.Games;

namespace JoyPro.Engine
{
    // The keys and mouse buttons a game uses now, read only.
    internal sealed class GameKeyListing
    {
        public string Game = string.Empty;
        public string GameName = string.Empty;
        public List<GameKeyUse> Uses = new List<GameKeyUse>();
        // Why they are not known ("" = they were read).
        public string Missing = string.Empty;
        public List<string> Warnings = new List<string>();
    }

    // One reader of the games' own keys for everything that asks: the check and the exports (GameKeyCheck), the keyboard
    // on the Layout page and the voice commands.
    internal static class GameKeyLists
    {
        // path: "" = where the game was found. aircraft: for DCS, whose keys are per aircraft.
        public static GameKeyListing Read(string game, string path, IEnumerable<string> aircraft)
        {
            GameKeyListing list = new GameKeyListing { Game = game ?? string.Empty, GameName = VoiceGames.Name(game) };
            try
            {
                IGameIntegration integration;
                if (VoiceGames.IsDcs(game))
                {
                    list.GameName = "DCS World";
                    foreach (string plane in aircraft ?? new string[0])
                    {
                        List<GameKeyUse> uses = EngineDcsExport.KeyUsesOf(path, plane, list.Warnings);
                        if (uses == null)
                            list.Missing = "JoyPro has no list of the default keys of " + plane + ".";
                        else
                            list.Uses.AddRange(uses);
                    }
                }
                else if (string.Equals(game, "IL2Game", StringComparison.OrdinalIgnoreCase))
                {
                    string root = Il2Path(path);
                    list.Uses = EngineIl2.KeyUsesOf(root, list.Warnings);
                    if (list.Uses == null)
                    {
                        list.Uses = new List<GameKeyUse>();
                        list.Missing = "The settings of IL-2 were not found on this PC, so JoyPro does not know its keys.";
                    }
                }
                else if (string.Equals(game, "StarCitizen", StringComparison.OrdinalIgnoreCase))
                {
                    string root = StarCitizenPath(path);
                    list.Uses = EngineStarCitizen.KeyUsesOf(root, list.Warnings);
                    if (list.Uses.Count == 0)
                        list.Missing = "JoyPro found no keys of Star Citizen (Settings, Games, Star Citizen). Look in the game whether a key is free.";
                }
                else if (!GameRegistry.TryResolve(game, out integration))
                    list.Missing = "JoyPro cannot read the default keys of " + VoiceGames.Name(game) + ". Look in the game whether a key is free.";
                else
                {
                    list.Uses = GameCommands.KeyUsesOf(integration, path, list.Warnings);
                    if (list.Uses == null)
                    {
                        list.Uses = new List<GameKeyUse>();
                        list.Missing = "The settings of " + integration.DisplayName + " were not found on this PC, so JoyPro does not know its keys.";
                    }
                    else if (list.Uses.Count == 0)
                        list.Missing = "JoyPro found no keys in the settings of " + integration.DisplayName + ". Look in the game whether a key is free.";
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is FormatException || ex is InvalidOperationException || ex is ArgumentException || ex is NotSupportedException)
            {
                JoyPro.Logging.JoyProLog.Warn("Keys", "The keys of " + game + " were not read", ex);
                list.Missing = "The keys of " + VoiceGames.Name(game) + " could not be read. Look in the game whether a key is free.";
            }
            // With the user's own file its keys count, without one the defaults.
            if (list.Uses.Any(u => u.IsCurrent))
                list.Uses = list.Uses.Where(u => u.IsCurrent).ToList();
            return list;
        }

        public static string Il2Path(string path)
        {
            return string.IsNullOrWhiteSpace(path) ? GamePathDiscovery.DiscoverIl2(new List<string>()).PreferredInstallPath : path;
        }

        public static string StarCitizenPath(string path)
        {
            if (!string.IsNullOrWhiteSpace(path))
                return path;
            GamePathEntry found = GamePathDiscovery.DiscoverStarCitizen(new List<string>());
            return string.IsNullOrWhiteSpace(found.PreferredConfigPath) ? found.PreferredInstallPath : found.PreferredConfigPath;
        }

        // The relation of the profile whose bind the use is ("" = the game's own key).
        public static Func<GameKeyUse, string> OwnRelations(string game)
        {
            IGameIntegration integration;
            IGameKeyRules rules = GameRegistry.TryResolve(game, out integration) ? integration as IGameKeyRules : null;
            Func<GameKeyPress, string> token = press => (rules == null ? press : rules.GamePress(press)).Token;
            Dictionary<string, List<KeyValuePair<string, string>>> binds = new Dictionary<string, List<KeyValuePair<string, string>>>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, Relation> entry in InternalDataManagement.AllRelations.Where(r => r.Value != null && r.Value.NODES != null))
            {
                Bind main;
                if (!InternalDataManagement.AllBinds.TryGetValue(entry.Key, out main))
                    main = entry.Value.bind;
                List<GameKeyPress> presses = MultiBind.ActiveBinds(entry.Value, main).Where(b => b != null).Select(b => GameKeyCheck.PressOf(b.Joystick, b.JButton, b.AllReformers)).Where(p => p != null).ToList();
                if (presses.Count == 0)
                    continue;
                foreach (KeyValuePair<string, string> action in EngineVoice.ActionsOf(entry.Value, game, string.Empty))
                    foreach (GameKeyPress press in presses)
                    {
                        string key = ActionKey(action.Value) + "\t" + token(press);
                        List<KeyValuePair<string, string>> list;
                        if (!binds.TryGetValue(key, out list))
                            binds[key] = list = new List<KeyValuePair<string, string>>();
                        list.Add(new KeyValuePair<string, string>(action.Key, entry.Key));
                    }
            }
            return use =>
            {
                List<KeyValuePair<string, string>> list;
                return binds.TryGetValue(ActionKey(use.Action) + "\t" + token(use.AsPress()), out list) ? list.Where(p => GameKeyCheck.SameAircraft(p.Key, use.Aircraft)).Select(p => p.Value).FirstOrDefault() ?? string.Empty : string.Empty;
            };
        }

        // (Star Citizen's functions: "spaceship_general|v_eject", in older profiles with "___")
        private static string ActionKey(string action)
        {
            return (action ?? string.Empty).Replace("___", "|").Trim();
        }
    }

    // "engine keys uses": one key a game uses, with what the check says about the profile's binds on it.
    public sealed class GameKeyUseRow
    {
        public string Action { get; set; }
        public string Title { get; set; }
        public string Device { get; set; }
        public string Input { get; set; }
        public List<string> Modifiers { get; set; }
        public string Aircraft { get; set; }
        public string Context { get; set; }
        public bool IsDefault { get; set; }
        // The relation whose bind this is, "" for the game's own key.
        public string Relation { get; set; }
        // The relations that want the key for something else, and what an export does: keep, replace, move ("" = none).
        public List<string> Conflicts { get; set; }
        public string Effect { get; set; }
        public string MoveTo { get; set; }
    }

    public sealed class GameKeyUsesDocument
    {
        public string Game { get; set; }
        public string GameName { get; set; }
        public string Missing { get; set; }
        public List<GameKeyUseRow> Uses { get; set; }

        internal static GameKeyUsesDocument Of(string game, string path, List<string> aircraft)
        {
            // (all aircraft: the ones the profile has)
            GameKeyListing list = GameKeyLists.Read(game, path, aircraft.Count == 0 ? EngineVoice.PlanesOf(game) : aircraft);
            Func<GameKeyUse, string> own = GameKeyLists.OwnRelations(game);
            GameKeyUsesDocument doc = new GameKeyUsesDocument { Game = list.Game, GameName = list.GameName, Missing = list.Missing, Uses = new List<GameKeyUseRow>() };
            foreach (GameKeyUse use in list.Uses.Where(u => u.Press.Length == 0))
                doc.Uses.Add(new GameKeyUseRow
                {
                    Action = use.Action, Title = string.IsNullOrWhiteSpace(use.Title) ? use.Action : use.Title, Device = GameKeyInputs.IsMouse(use.Device) ? DeviceKinds.Mouse : DeviceKinds.Keyboard, Input = use.Input,
                    Modifiers = use.Modifiers.ToList(), Aircraft = use.Aircraft, Context = use.Context, IsDefault = use.IsDefault, Relation = own(use), Conflicts = new List<string>(), Effect = string.Empty, MoveTo = string.Empty
                });
            foreach (GameKeyConflict conflict in EngineKeysCli.Check(game, path, false).Conflicts)
            {
                if (aircraft.Count > 0 && conflict.Aircraft.Length > 0 && !aircraft.Any(a => GameKeyCheck.SameAircraft(a, conflict.Aircraft)))
                    continue;
                List<GameKeyUseRow> rows = doc.Uses.Where(u => string.Equals(u.Action, conflict.GameActionId, StringComparison.OrdinalIgnoreCase) && string.Equals(u.Input, conflict.Input, StringComparison.OrdinalIgnoreCase) &&
                                                               GameKeyCheck.SameAircraft(u.Aircraft, conflict.Aircraft) && SameHeld(u.Modifiers, conflict.Modifiers)).ToList();
                // An export has taken the key already: the game would have it again without the profile's bind.
                if (rows.Count == 0)
                {
                    rows.Add(new GameKeyUseRow
                    {
                        Action = conflict.GameActionId, Title = conflict.GameAction, Device = conflict.Device, Input = conflict.Input, Modifiers = conflict.Modifiers.ToList(), Aircraft = conflict.Aircraft, Context = string.Empty,
                        IsDefault = conflict.IsDefault, Relation = string.Empty, Conflicts = new List<string>()
                    });
                    doc.Uses.Add(rows[0]);
                }
                foreach (GameKeyUseRow row in rows)
                {
                    if (!row.Conflicts.Contains(conflict.Relation))
                        row.Conflicts.Add(conflict.Relation);
                    row.Effect = conflict.Effect;
                    row.MoveTo = conflict.MoveTo ?? string.Empty;
                }
            }
            return doc;
        }

        // (a game without left and right gives the left side)
        private static bool SameHeld(IEnumerable<string> a, IEnumerable<string> b)
        {
            Func<IEnumerable<string>, HashSet<string>> plain = m => new HashSet<string>(GameKeyInputs.WithoutSides(new GameKeyPress { Input = "A", Modifiers = m.ToList() }).Modifiers, StringComparer.OrdinalIgnoreCase);
            return plain(a).SetEquals(plain(b));
        }

        internal string ToText()
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.AppendLine(GameName + ": " + Uses.Count + " keys and mouse buttons");
            foreach (GameKeyUseRow use in Uses)
                sb.AppendLine("  - " + string.Join(" + ", use.Modifiers.Concat(new[] { use.Input })) + (use.Aircraft.Length > 0 ? " (" + use.Aircraft + ")" : string.Empty) + ": " + use.Title +
                              (use.IsDefault ? " (default)" : string.Empty) + (use.Relation.Length > 0 ? ", your relation '" + use.Relation + "'" : string.Empty) +
                              (use.Conflicts.Count > 0 ? "; your profile wants it for '" + string.Join("', '", use.Conflicts) + "': " + use.Effect + (use.Effect == GameKeyAnswer.Move ? " to " + use.MoveTo : string.Empty) : string.Empty));
            if (Missing.Length > 0)
                sb.AppendLine(Missing);
            return sb.ToString().TrimEnd();
        }
    }
}
