using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using JoyPro.Engine.Games;

namespace JoyPro.Engine
{
    // The profile's keys and mouse buttons against the game's own (docs/keyboard-and-mouse.md). A key the game uses for
    // another function in the same context is the user's to decide: keep the game's function (the profile's bind is not
    // written), replace it (the game's function loses the key), or move the game's function to another key. The answer is
    // kept in the profile. Without one the game keeps its key and the export names the bind it left out; DCS replaces the
    // default on that key as it always did. Every exporter asks the same plan, so what "engine keys check" shows is what
    // the export does.
    internal static class GameKeyAnswer
    {
        public const string Ask = "";
        public const string Keep = "keep";
        public const string Replace = "replace";
        public const string Move = "move";
    }

    public sealed class GameKeyChoice
    {
        public string Game { get; set; }
        public string Aircraft { get; set; }
        // GameKeyInputs.Token: "KEYBOARD|LeftControl+G", "MOUSE|MOUSE_BTN4".
        public string Press { get; set; }
        // The game's function on it.
        public string GameActionId { get; set; }
        public string Answer { get; set; }
        // For "move": the new key of the game's function, "LeftAlt+G".
        public string MoveTo { get; set; }

        public GameKeyChoice()
        {
            Game = Aircraft = Press = GameActionId = Answer = MoveTo = string.Empty;
        }
    }

    // The answers in the profile (Pr0file.GameKeyChoices, one JSON object per line).
    internal static class GameKeyChoices
    {
        public static List<GameKeyChoice> All()
        {
            List<GameKeyChoice> choices = new List<GameKeyChoice>();
            foreach (string line in InternalDataManagement.GameKeyChoices ?? new List<string>())
            {
                try
                {
                    GameKeyChoice choice = EngineSerialization.FromJson<GameKeyChoice>(line);
                    if (choice != null && !string.IsNullOrWhiteSpace(choice.Game) && !string.IsNullOrWhiteSpace(choice.Press))
                        choices.Add(choice);
                }
                catch (Exception)
                {
                    // A broken line is dropped at the next change.
                }
            }
            return choices;
        }

        public static GameKeyChoice Find(string game, string aircraft, string press, string gameAction)
        {
            string key = GameKeyConflict.KeyOf(game, aircraft, press, gameAction);
            return All().LastOrDefault(c => string.Equals(KeyOf(c), key, StringComparison.OrdinalIgnoreCase));
        }

        public static string KeyOf(GameKeyChoice choice)
        {
            return GameKeyConflict.KeyOf(choice.Game, choice.Aircraft, choice.Press, choice.GameActionId);
        }

        // Answer "" forgets the choice. Returns whether anything changed.
        public static bool Set(GameKeyConflict conflict, string answer, string moveTo)
        {
            List<GameKeyChoice> all = All();
            GameKeyChoice old = all.LastOrDefault(c => string.Equals(KeyOf(c), conflict.Key, StringComparison.OrdinalIgnoreCase));
            string target = answer == GameKeyAnswer.Move ? (moveTo ?? string.Empty).Trim() : string.Empty;
            if (old == null ? answer.Length == 0 : old.Answer == answer && string.Equals(old.MoveTo ?? string.Empty, target, StringComparison.OrdinalIgnoreCase))
                return false;
            all.RemoveAll(c => string.Equals(KeyOf(c), conflict.Key, StringComparison.OrdinalIgnoreCase));
            if (answer.Length > 0)
                all.Add(new GameKeyChoice { Game = conflict.Game, Aircraft = conflict.Aircraft, Press = conflict.Press, GameActionId = conflict.GameActionId, Answer = answer, MoveTo = target });
            InternalDataManagement.GameKeyChoices = all.Select(c => EngineSerialization.ToJson(c)).Distinct(StringComparer.Ordinal).OrderBy(l => l, StringComparer.Ordinal).ToList();
            return true;
        }
    }

    // One key or mouse button of the profile the game uses for another function.
    public sealed class GameKeyConflict
    {
        // game|aircraft|press|game action: what an answer or "Ignore" is kept under.
        public string Key { get; set; }
        public string Game { get; set; }
        public string GameName { get; set; }
        public string Aircraft { get; set; }
        public string Relation { get; set; }
        public string ActionId { get; set; }
        public string Action { get; set; }
        public string Device { get; set; }
        public string Input { get; set; }
        public List<string> Modifiers { get; set; }
        public string Press { get; set; }
        public string GameActionId { get; set; }
        public string GameAction { get; set; }
        // The game's own default (not a key the user set in the game).
        public bool IsDefault { get; set; }
        // The user's answer: "" (none yet), keep, replace, move.
        public string Answer { get; set; }
        public string MoveTo { get; set; }
        // What an export does with it now: keep, replace or move (an answer that cannot be carried out counts as keep).
        public string Effect { get; set; }
        public bool CanReplace { get; set; }
        public bool CanMove { get; set; }
        // Why an answer cannot be carried out ("the key is in use too"), else empty.
        public string Problem { get; set; }
        public bool Ignored { get; set; }

        public GameKeyConflict()
        {
            Key = Game = GameName = Aircraft = Relation = ActionId = Action = Device = Input = Press = GameActionId = GameAction = Answer = MoveTo = Effect = Problem = string.Empty;
            Modifiers = new List<string>();
        }

        internal static string KeyOf(string game, string aircraft, string press, string gameAction)
        {
            return (game ?? string.Empty).Trim() + "|" + (aircraft ?? string.Empty).Trim() + "|" + (press ?? string.Empty).Trim() + "|" + (gameAction ?? string.Empty).Trim();
        }

        [System.Web.Script.Serialization.ScriptIgnore]
        public string InputText
        {
            get { return string.Join(" + ", (Modifiers ?? new List<string>()).Concat(new[] { Input })); }
        }
    }

    // A key or mouse bind an export wants to write.
    internal sealed class WantedGameKey
    {
        public string Relation = string.Empty;
        public string ActionId = string.Empty;
        public string Action = string.Empty;
        public string Aircraft = string.Empty;
        public GameKeyPress Press;
        // Where the action works (GameKeyUse.Context); "" = as the game's own use of the action says.
        public string Context = string.Empty;
        // The exporter's own object of the bind.
        public object Source;
    }

    internal sealed class GameKeyPlan
    {
        public List<GameKeyConflict> Conflicts = new List<GameKeyConflict>();
        // Binds that stay out because the game keeps its function on the key.
        public HashSet<object> LeftOut = new HashSet<object>();
        // Functions of the game to put on another key (one entry per function and new key).
        public List<GameKeyMove> Moves = new List<GameKeyMove>();
        public bool Replaces;
        // The profile's keys and mouse buttons that were compared.
        public int Checked;

        // Whether the export takes this press from this function of the game.
        public bool Takes(string gameAction, string press)
        {
            return Conflicts.Any(c => c.Effect != GameKeyAnswer.Keep && string.Equals(c.GameActionId, gameAction, StringComparison.OrdinalIgnoreCase) && string.Equals(c.Press, press, StringComparison.OrdinalIgnoreCase));
        }

        public IEnumerable<string> Describe(bool onlyMoves = false)
        {
            foreach (GameKeyConflict c in Conflicts.Where(c => c.Effect != GameKeyAnswer.Keep && (!onlyMoves || c.Effect == GameKeyAnswer.Move)))
                yield return c.InputText + (c.Aircraft.Length > 0 ? " (" + c.Aircraft + ")" : string.Empty) + ": the game used it for '" + c.GameAction + "', now '" + c.Action + "'" +
                             (c.Effect == GameKeyAnswer.Move ? "; '" + c.GameAction + "' is on " + c.MoveTo + " now." : "; '" + c.GameAction + "' has lost this key.");
        }

        public IEnumerable<string> Problems()
        {
            return Conflicts.Where(c => c.Problem.Length > 0).Select(c => c.InputText + " ('" + c.GameAction + "'): " + c.Problem).Distinct();
        }

        public List<ExportSkippedBind> Skipped()
        {
            return Conflicts.Where(c => c.Effect == GameKeyAnswer.Keep)
                .GroupBy(c => c.Relation + "\t" + c.ActionId + "\t" + c.Aircraft + "\t" + c.Press, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
                .Select(c => new ExportSkippedBind
                {
                    Game = c.Game, Aircraft = c.Aircraft, Device = c.Device, Input = c.Input, Modifiers = c.Modifiers.ToList(), Relation = c.Relation,
                    ActionId = c.ActionId, Action = c.Action, GameActionId = c.GameActionId, GameAction = c.GameAction
                }).ToList();
        }
    }

    // What a game adds to the common rules (IGameKeyRules, the keys JoyPro wrote before).
    internal sealed class GameKeyPlanRules
    {
        public Func<GameKeyPress, GameKeyPress> GamePress;
        // Whether an action of the profile and a use of the same key get in each other's way; null = by their contexts.
        public Func<string, GameKeyUse, bool> Meet;
        // Whether the export frees the key of this use by itself, while the given binds stay out.
        public Func<GameKeyUse, HashSet<object>, bool> Leaves;

        public string TokenOf(GameKeyPress press)
        {
            return (GamePress == null ? press : GamePress(press)).Token;
        }

        public string TokenOf(GameKeyUse use)
        {
            return TokenOf(use.AsPress());
        }
    }

    internal sealed class GameKeyMove
    {
        public string GameActionId = string.Empty;
        public string Aircraft = string.Empty;
        public GameKeyPress To;
        // The key it leaves.
        public string From = string.Empty;
    }

    internal static class GameKeyCheck
    {
        internal const string IgnorePrefix = "gamekey|";

        // unanswered: what an export does with a key the user gave no answer for (keep; replace for DCS or with
        // --replace-game-keys).
        public static GameKeyPlan Plan(string game, string gameName, IEnumerable<GameKeyUse> gameUses, IEnumerable<WantedGameKey> wantedKeys, string unanswered, bool canMove, bool onlyAdd = false,
                                       GameKeyPlanRules rules = null)
        {
            List<GameKeyUse> uses = (gameUses ?? new List<GameKeyUse>()).ToList();
            List<WantedGameKey> wanted = (wantedKeys ?? new List<WantedGameKey>()).ToList();
            rules = rules ?? new GameKeyPlanRules();
            // A bind that stays out does not free the key its function has: then another bind may meet that function.
            HashSet<object> leftOut = new HashSet<object>();
            while (true)
            {
                GameKeyPlan plan = PlanOnce(game, gameName, uses, wanted, unanswered, canMove, onlyAdd, rules, leftOut);
                if (rules.Leaves == null || plan.LeftOut.IsSubsetOf(leftOut))
                    return plan;
                leftOut.UnionWith(plan.LeftOut);
            }
        }

        private static GameKeyPlan PlanOnce(string game, string gameName, IEnumerable<GameKeyUse> gameUses, IEnumerable<WantedGameKey> wantedKeys, string unanswered, bool canMove, bool onlyAdd,
                                            GameKeyPlanRules rules, HashSet<object> leftOut)
        {
            GameKeyPlan plan = new GameKeyPlan();
            List<GameKeyUse> uses = (gameUses ?? new List<GameKeyUse>()).Where(u => u != null && !string.IsNullOrWhiteSpace(u.Input)).ToList();
            // Without the user's own file only the defaults are known.
            if (uses.Any(u => u.IsCurrent))
                uses = uses.Where(u => u.IsCurrent).ToList();
            if (rules.Leaves != null)
                uses = uses.Where(u => !rules.Leaves(u, leftOut)).ToList();
            List<WantedGameKey> wanted = (wantedKeys ?? new List<WantedGameKey>()).Where(w => w != null && w.Press != null).ToList();
            if (uses.Count == 0 || wanted.Count == 0)
                return plan;

            ILookup<string, GameKeyUse> usesByPress = uses.Where(u => u.Press.Length == 0).ToLookup(u => rules.TokenOf(u), StringComparer.OrdinalIgnoreCase);
            ILookup<string, string> contexts = uses.ToLookup(u => u.Action ?? string.Empty, u => u.Context ?? string.Empty, StringComparer.OrdinalIgnoreCase);
            HashSet<string> wantedPairs = new HashSet<string>(wanted.Select(w => w.Aircraft + "\t" + w.ActionId + "\t" + rules.TokenOf(w.Press)), StringComparer.OrdinalIgnoreCase);
            EngineIgnoredWarnings.Index ignored = EngineIgnoredWarnings.Read();
            foreach (WantedGameKey want in wanted)
            {
                string gamePress = rules.TokenOf(want.Press);
                foreach (GameKeyUse use in usesByPress[gamePress])
                {
                    if (string.Equals(use.Action, want.ActionId, StringComparison.OrdinalIgnoreCase) || !SameAircraft(use.Aircraft, want.Aircraft) || !(rules.Meet != null ? rules.Meet(want.ActionId, use) : SameContext(use.Context, want.Context.Length > 0 ? new[] { want.Context } : contexts[want.ActionId])))
                        continue;
                    // The profile itself puts that function on this key: no question about the game's keys.
                    string aircraft = want.Aircraft.Length > 0 ? want.Aircraft : use.Aircraft;
                    if (wantedPairs.Contains(want.Aircraft + "\t" + use.Action + "\t" + gamePress) || wantedPairs.Contains("\t" + use.Action + "\t" + gamePress))
                        continue;
                    GameKeyConflict conflict = new GameKeyConflict
                    {
                        Game = game, GameName = gameName, Aircraft = aircraft, Relation = want.Relation, ActionId = want.ActionId, Action = want.Action.Length > 0 ? want.Action : want.ActionId,
                        Device = want.Press.Mouse ? DeviceKinds.Mouse : DeviceKinds.Keyboard, Input = want.Press.Input, Modifiers = want.Press.Modifiers.ToList(), Press = want.Press.Token,
                        GameActionId = use.Action, GameAction = string.IsNullOrWhiteSpace(use.Title) ? use.Action : use.Title, IsDefault = use.IsDefault,
                        CanReplace = use.CanFree, CanMove = canMove && use.CanChange,
                        Key = GameKeyConflict.KeyOf(game, aircraft, want.Press.Token, use.Action)
                    };
                    if (plan.Conflicts.Any(c => c.Key == conflict.Key && c.Relation == conflict.Relation && c.ActionId == conflict.ActionId))
                        continue;
                    GameKeyChoice choice = GameKeyChoices.Find(game, aircraft, conflict.Press, use.Action);
                    conflict.Answer = choice == null ? GameKeyAnswer.Ask : choice.Answer ?? string.Empty;
                    conflict.MoveTo = choice == null ? string.Empty : choice.MoveTo ?? string.Empty;
                    string effect = conflict.Answer.Length == 0 ? unanswered : conflict.Answer;
                    if (effect != GameKeyAnswer.Keep && onlyAdd)
                    {
                        conflict.Problem = conflict.Answer.Length == 0 ? string.Empty : "\"Only add\" never changes the game's own keys.";
                        effect = GameKeyAnswer.Keep;
                    }
                    if (effect != GameKeyAnswer.Keep && !use.CanFree)
                    {
                        conflict.Problem = conflict.Answer.Length == 0 ? string.Empty : "JoyPro cannot change this function in the game.";
                        effect = GameKeyAnswer.Keep;
                    }
                    if (effect == GameKeyAnswer.Move)
                    {
                        GameKeyPress to;
                        string problem = MoveProblem(conflict, uses, wanted, rules, out to);
                        if (problem.Length > 0)
                        {
                            conflict.Problem = problem;
                            effect = GameKeyAnswer.Keep;
                        }
                        else
                        {
                            conflict.MoveTo = PressText(to);
                            if (!plan.Moves.Any(m => string.Equals(m.GameActionId, use.Action, StringComparison.OrdinalIgnoreCase) && string.Equals(m.Aircraft, aircraft, StringComparison.OrdinalIgnoreCase) &&
                                                     m.To.Token == to.Token))
                                plan.Moves.Add(new GameKeyMove { GameActionId = use.Action, Aircraft = aircraft, To = to, From = conflict.Press });
                        }
                    }
                    conflict.Effect = effect;
                    conflict.Ignored = ignored.Covers(IgnorePrefix, conflict.Key, new List<string> { conflict.Relation });
                    plan.Conflicts.Add(conflict);
                }
            }
            // One function that keeps the key keeps it: the bind stays out as a whole, and nothing is replaced or moved for it.
            foreach (IGrouping<string, GameKeyConflict> bind in plan.Conflicts.GroupBy(c => c.Aircraft + "\t" + c.Relation + "\t" + c.ActionId + "\t" + c.Press, StringComparer.OrdinalIgnoreCase))
            {
                if (bind.All(c => c.Effect != GameKeyAnswer.Keep))
                    continue;
                GameKeyConflict keeper = bind.First(c => c.Effect == GameKeyAnswer.Keep);
                foreach (GameKeyConflict other in bind.Where(c => c.Effect != GameKeyAnswer.Keep))
                {
                    if (other.Answer.Length > 0)
                        other.Problem = "the key stays with '" + keeper.GameAction + "'.";
                    other.Effect = GameKeyAnswer.Keep;
                }
                foreach (WantedGameKey want in wanted.Where(w => w.Press.Token == keeper.Press && string.Equals(w.ActionId, keeper.ActionId, StringComparison.OrdinalIgnoreCase) &&
                                                                 (w.Aircraft.Length == 0 || string.Equals(w.Aircraft, keeper.Aircraft, StringComparison.OrdinalIgnoreCase))))
                    plan.LeftOut.Add(want.Source ?? want);
            }
            plan.Moves.RemoveAll(m => !plan.Conflicts.Any(c => c.Effect == GameKeyAnswer.Move && string.Equals(c.GameActionId, m.GameActionId, StringComparison.OrdinalIgnoreCase) &&
                                                               string.Equals(c.Aircraft, m.Aircraft, StringComparison.OrdinalIgnoreCase) && c.Press == m.From));
            plan.Replaces = plan.Conflicts.Any(c => c.Effect != GameKeyAnswer.Keep);
            return plan;
        }

        // Either may name several ("A, B"); the games and the profile write the same name in different ways (F-16C / F16C).
        internal static bool SameAircraft(string left, string right)
        {
            if (string.IsNullOrEmpty(left) || string.IsNullOrEmpty(right) || string.Equals(left, right, StringComparison.OrdinalIgnoreCase))
                return true;
            HashSet<string> names = new HashSet<string>(left.Split(',').Select(PlainName).Where(n => n.Length > 0));
            return right.Split(',').Select(PlainName).Any(names.Contains);
        }

        private static string PlainName(string aircraft)
        {
            return new string(aircraft.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
        }

        // Two different named contexts never meet; a function whose context is not known meets every one.
        private static bool SameContext(string use, IEnumerable<string> own)
        {
            List<string> named = own.Where(c => c.Length > 0).ToList();
            return string.IsNullOrEmpty(use) || named.Count == 0 || named.Contains(use, StringComparer.OrdinalIgnoreCase);
        }

        private static string MoveProblem(GameKeyConflict conflict, List<GameKeyUse> uses, List<WantedGameKey> wanted, GameKeyPlanRules rules, out GameKeyPress to)
        {
            to = null;
            if (!conflict.CanMove)
                return "JoyPro cannot put this function on another key in this game.";
            string problem = ParsePress(conflict.MoveTo, out to);
            if (problem.Length > 0)
                return problem;
            string target = rules.TokenOf(to);
            GameKeyUse taken = uses.FirstOrDefault(u => u.Press.Length == 0 && SameAircraft(u.Aircraft, conflict.Aircraft) && !string.Equals(u.Action, conflict.GameActionId, StringComparison.OrdinalIgnoreCase) &&
                                                        string.Equals(rules.TokenOf(u), target, StringComparison.OrdinalIgnoreCase));
            if (taken != null)
                return "the game uses " + PressText(to) + " for '" + (string.IsNullOrWhiteSpace(taken.Title) ? taken.Action : taken.Title) + "'.";
            WantedGameKey own = wanted.FirstOrDefault(w => SameAircraft(w.Aircraft, conflict.Aircraft) && string.Equals(rules.TokenOf(w.Press), target, StringComparison.OrdinalIgnoreCase));
            return own == null ? string.Empty : "your profile uses " + PressText(to) + " for '" + own.Relation + "'.";
        }

        // "LeftControl+G", "LCtrl + G", "MOUSE_BTN4" -> the press; the text says what is wrong ("" = fine).
        internal static string ParsePress(string text, out GameKeyPress press)
        {
            press = null;
            string value = (text ?? string.Empty).Trim();
            if (value.Length == 0)
                return "no key given to move it to.";
            // The numeric keypad's plus is a key itself ("Num+").
            List<string> parts = value.Replace("Num+", "NumberPadPlus").Split('+').Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
            if (parts.Count == 0)
                return "'" + value + "' is no key.";
            string main = parts[parts.Count - 1];
            GameInputBinding binding = new GameInputBinding
            {
                Device = main.StartsWith("MOUSE_", StringComparison.OrdinalIgnoreCase) ? DeviceKinds.Mouse : DeviceKinds.Keyboard,
                Input = main,
                Reformers = parts.Take(parts.Count - 1).Select(p => Il2LegacyInput.KeyboardReformer(KeyboardKeyNames.ToDirectInput(p))).ToList()
            };
            return GameKeyInputs.TryRead(binding, out press);
        }

        internal static string PressText(GameKeyPress press)
        {
            return string.Join("+", press.Modifiers.Concat(new[] { press.Input }));
        }

        // The relation's bind as a press, or null when it is no key or mouse button (or cannot be read as one).
        internal static GameKeyPress PressOf(string device, string input, IEnumerable<string> reformers)
        {
            if (!DeviceKinds.IsKeyOrMouse(device))
                return null;
            GameKeyPress press;
            GameInputBinding binding = new GameInputBinding { Device = device.Trim(), Input = input, Reformers = (reformers ?? new string[0]).ToList() };
            return GameKeyInputs.TryRead(binding, out press).Length == 0 ? press : null;
        }

        // Reads the use from the import form of a game's bind (JoyPro's own reading of the file).
        internal static GameKeyUse UseOf(GameInputBinding binding, GameCatalog catalog, string context)
        {
            GameKeyPress press = PressOf(binding.Device, binding.Input, binding.Reformers);
            if (press == null || binding.IsAxis)
                return null;
            GameAction action = catalog == null ? null : catalog.Find(binding.ActionId);
            return new GameKeyUse
            {
                Action = binding.ActionId, Title = action == null ? binding.ActionId : action.Title, Device = press.Mouse ? DeviceKinds.Mouse : DeviceKinds.Keyboard, Input = press.Input,
                Modifiers = press.Modifiers.ToList(), IsCurrent = true, CanChange = true, Context = context ?? string.Empty
            };
        }
    }

    public sealed class GameKeyCheckDocument
    {
        public List<GameKeyConflict> Conflicts { get; set; }
        // Games with keys or mouse buttons in the profile whose own keys JoyPro cannot read, with the reason.
        public List<string> NotChecked { get; set; }
        public int KeysChecked { get; set; }
        public int IgnoredCount { get; set; }
        public int Changed { get; set; }
        public List<string> Warnings { get; set; }

        public GameKeyCheckDocument()
        {
            Conflicts = new List<GameKeyConflict>();
            NotChecked = new List<string>();
            Warnings = new List<string>();
        }
    }
}
