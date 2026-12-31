using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using JoyPro.Engine.Games;

namespace JoyPro.Engine
{
    // engine keys check|choose|uses|ignore|show: the profile's keys and mouse buttons against the keys the games use
    // (GameKeyCheck, docs/keyboard-and-mouse.md). Never writes into a game.
    internal static class EngineKeysCli
    {
        public const string Usage = "engine keys check [--game <id>] [--path <game file or folder>] [--include-ignored] | choose --game <id> (--key <key> ... | --all) --choice keep|replace|move|ask [--to <new key>] | uses --game <id> [--aircraft <name> ...] [--path <game file or folder>] [--with-defaults] | ignore --game <id> --key <key> | show --key <key>";

        // game: "" = every game the profile has keys for.
        public static GameKeyCheckDocument Check(string game, string path, bool includeIgnored)
        {
            GameKeyCheckDocument doc = new GameKeyCheckDocument();
            HashSet<string> withKeys = GamesWithKeys();
            foreach (string id in withKeys.Where(g => string.IsNullOrEmpty(game) || string.Equals(g, game, StringComparison.OrdinalIgnoreCase)).OrderBy(g => g, StringComparer.OrdinalIgnoreCase))
            {
                int keys = 0;
                string reason = string.Empty;
                List<string> notes = new List<string>();
                List<GameKeyPlan> plans = new List<GameKeyPlan>();
                try
                {
                    string gamePath = string.IsNullOrWhiteSpace(game) ? null : path;
                    IGameIntegration integration;
                    if (string.Equals(id, "DCS", StringComparison.OrdinalIgnoreCase))
                    {
                        string saved = gamePath ?? GamePathDiscovery.DiscoverDcs(new List<string>()).PreferredConfigPath;
                        plans.AddRange(EngineDcsExport.CheckKeys(saved ?? string.Empty, notes, out keys, out reason));
                    }
                    else if (string.Equals(id, "IL2Game", StringComparison.OrdinalIgnoreCase))
                    {
                        string root = GameKeyLists.Il2Path(gamePath);
                        if (string.IsNullOrWhiteSpace(root))
                            reason = "IL-2: the game was not found, its own keys are not known.";
                        else
                            plans.Add(EngineIl2.CheckKeys(root, false, notes, out keys, out reason));
                    }
                    else if (string.Equals(id, "StarCitizen", StringComparison.OrdinalIgnoreCase))
                    {
                        string root = GameKeyLists.StarCitizenPath(gamePath);
                        if (string.IsNullOrWhiteSpace(root))
                            reason = "Star Citizen: the game was not found, its own keys are not known.";
                        else
                            plans.Add(EngineStarCitizen.CheckKeys(root, false, notes, out keys, out reason));
                    }
                    else if (GameRegistry.TryResolve(id, out integration))
                        plans.Add(GameCommands.CheckKeys(integration, gamePath, false, notes, out keys, out reason));
                }
                catch (Exception ex) when (ex is System.IO.IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException)
                {
                    reason = id + ": " + ex.Message;
                }
                doc.KeysChecked += keys;
                if (!string.IsNullOrEmpty(reason))
                    doc.NotChecked.Add(reason);
                foreach (GameKeyConflict conflict in plans.Where(p => p != null).SelectMany(p => p.Conflicts))
                {
                    if (conflict.Ignored)
                        doc.IgnoredCount++;
                    if (!conflict.Ignored || includeIgnored)
                        doc.Conflicts.Add(conflict);
                }
            }
            return doc;
        }

        private static HashSet<string> GamesWithKeys()
        {
            HashSet<string> games = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, Relation> entry in InternalDataManagement.AllRelations)
            {
                if (entry.Value == null || entry.Value.NODES == null)
                    continue;
                Bind main;
                if (!InternalDataManagement.AllBinds.TryGetValue(entry.Key, out main))
                    main = entry.Value.bind;
                if (!new[] { main }.Concat(MultiBind.Extras(entry.Value)).Any(b => b != null && DeviceKinds.IsKeyOrMouse(b.Joystick)))
                    continue;
                foreach (RelationItem node in entry.Value.NODES.Where(n => n != null && !string.IsNullOrWhiteSpace(n.Game)))
                {
                    string id = GameInstalls.Resolve(node.Game);
                    games.Add(id.Length > 0 ? id : node.Game.Trim());
                }
            }
            return games;
        }

        // Returns the error text, empty when fine. Changed = answers that are different now.
        public static string Choose(string game, string path, List<string> keys, bool all, string choice, string to, out GameKeyCheckDocument doc)
        {
            doc = Check(game, path, true);
            string answer = (choice ?? string.Empty).Trim().ToLowerInvariant();
            if (answer == "ask")
                answer = GameKeyAnswer.Ask;
            else if (answer != GameKeyAnswer.Keep && answer != GameKeyAnswer.Replace && answer != GameKeyAnswer.Move)
                return "--choice keep, replace, move or ask.";
            if (answer == GameKeyAnswer.Move && all)
                return "Every moved function needs its own key: --key <key> --choice move --to <new key>.";
            List<GameKeyConflict> chosen = doc.Conflicts.Where(c => all ? !c.Ignored : keys.Contains(c.Key, StringComparer.OrdinalIgnoreCase)).ToList();
            if (chosen.Count == 0)
                return all ? string.Empty : "No such key in the check: " + string.Join(", ", keys) + " (engine keys check lists them).";
            foreach (GameKeyConflict conflict in chosen.GroupBy(c => c.Key, StringComparer.OrdinalIgnoreCase).Select(g => g.First()))
            {
                if (answer == GameKeyAnswer.Replace && !conflict.CanReplace || answer == GameKeyAnswer.Move && !conflict.CanMove)
                {
                    if (!all)
                        return "JoyPro cannot change '" + conflict.GameAction + "' in " + conflict.GameName + ".";
                    continue;
                }
                string target = to;
                if (answer == GameKeyAnswer.Move)
                {
                    GameKeyPress press;
                    string problem = GameKeyCheck.ParsePress(to, out press);
                    if (problem.Length > 0)
                        return "--to: " + problem;
                    target = GameKeyCheck.PressText(press);
                }
                if (GameKeyChoices.Set(conflict, answer, target))
                    doc.Changed++;
            }
            int changed = doc.Changed;
            GameKeyCheckDocument after = Check(game, path, true);
            GameKeyConflict refused = answer == GameKeyAnswer.Move ? after.Conflicts.FirstOrDefault(c => keys.Contains(c.Key, StringComparer.OrdinalIgnoreCase) && c.Problem.Length > 0) : null;
            if (refused != null)
            {
                // A new key that is in use is no answer.
                foreach (GameKeyConflict before in chosen)
                    GameKeyChoices.Set(before, before.Answer, before.MoveTo);
                return "--to " + to + ": " + refused.Problem;
            }
            doc = after;
            doc.Changed = changed;
            return string.Empty;
        }

        public static int Ignore(GameKeyCheckDocument doc, List<string> keys)
        {
            return doc.Conflicts.Where(c => keys.Contains(c.Key, StringComparer.OrdinalIgnoreCase)).GroupBy(c => c.Key, StringComparer.OrdinalIgnoreCase)
                .Count(g => EngineIgnoredWarnings.Add(GameKeyCheck.IgnorePrefix, g.Key, g.Select(c => c.Relation).Distinct(StringComparer.OrdinalIgnoreCase)));
        }

        public static string ToText(GameKeyCheckDocument doc)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Keys and mouse buttons checked: " + doc.KeysChecked + "; used by the game for something else: " + doc.Conflicts.Count + (doc.IgnoredCount > 0 ? " (" + doc.IgnoredCount + " ignored)" : string.Empty));
            foreach (IGrouping<string, GameKeyConflict> game in doc.Conflicts.GroupBy(c => c.GameName))
            {
                sb.AppendLine(game.Key + ":");
                foreach (GameKeyConflict c in game)
                {
                    sb.AppendLine("  - " + c.InputText + (c.Aircraft.Length > 0 ? " (" + c.Aircraft + ")" : string.Empty) + ": the game uses it for '" + c.GameAction + "'" + (c.IsDefault ? " (default)" : string.Empty) +
                                  ", your profile for '" + c.Relation + "' (" + c.Action + ").");
                    sb.AppendLine("      " + (c.Effect == GameKeyAnswer.Keep ? "The game keeps it, your bind is not written" : c.Effect == GameKeyAnswer.Move ? "'" + c.GameAction + "' moves to " + c.MoveTo : "Your profile gets it, '" + c.GameAction + "' loses it") +
                                  (c.Answer.Length == 0 ? " (no choice made)" : string.Empty) + (c.Ignored ? " (ignored)" : string.Empty) + (c.Problem.Length > 0 ? ". " + c.Problem : "."));
                    sb.AppendLine("      Key: " + c.Key);
                }
            }
            foreach (string reason in doc.NotChecked)
                sb.AppendLine("Not checked: " + reason);
            foreach (string warning in doc.Warnings)
                sb.AppendLine("Warning: " + warning);
            return sb.ToString().TrimEnd();
        }
    }
}
