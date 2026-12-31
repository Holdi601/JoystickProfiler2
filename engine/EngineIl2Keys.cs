using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using JoyPro.Engine.Games;

namespace JoyPro.Engine
{
    // IL-2 Great Battles: the profile's keys and mouse buttons against the lines of global.actions (GameKeyCheck).
    internal static partial class EngineIl2
    {
        // Parts of the game with their own controls: the game itself puts one key on functions of several of them (Space
        // fires the guns and brakes a vehicle). Everything else is flying.
        private static readonly HashSet<string> OwnControls = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "vc", "tc", "bc", "mc", "rb", "gui" };

        private static string KeyContext(string actionId)
        {
            string prefix = (actionId ?? string.Empty).Split('_')[0].Trim();
            return OwnControls.Contains(prefix) ? prefix.ToLowerInvariant() : "flight";
        }

        // "engine keys check": what an export would do with the profile's keys. Reads only.
        internal static GameKeyPlan CheckKeys(string rootPath, bool replaceGameKeys, List<string> warnings, out int keys, out string reason)
        {
            EngineIl2ExportResult result = Export(rootPath, "merge-overwrite", null, false, null, true, replaceGameKeys, true);
            keys = result.ActionLinesGenerated;
            reason = keys > 0 || result.Errors.Count == 0 ? string.Empty : "IL-2: " + string.Join(" ", result.Errors);
            if (keys > 0 && !System.IO.File.Exists(result.GlobalActionsFile))
                reason = "IL-2: no global.actions found, its own keys are not known.";
            warnings.AddRange(result.Warnings);
            return result.KeyPlan;
        }

        private static bool IsKeyTemplate(ExportTemplate template)
        {
            return new[] { template.Primary, template.Secondary }.Any(p => p != null && DeviceKinds.IsKeyOrMouse(p.Joystick));
        }

        private static bool IsKeyLine(ActionLine line)
        {
            string device = DeviceOf(line);
            return device == "key" || device == "mouse";
        }

        // The presses of a line, one per side ("key_right/key_left" are two); null for a side that is none (mouse
        // movement, an unknown key, a stick button held with it).
        private static List<GameKeyPress> PressesOf(ActionLine line, Dictionary<string, string> il2ToDx)
        {
            return (line.Command ?? string.Empty).Split('/').Select(side => PressOf(side, il2ToDx)).ToList();
        }

        private static GameKeyPress PressOf(string side, Dictionary<string, string> il2ToDx)
        {
            List<string> tokens = side.Split('+').Select(t => t.Trim().TrimStart('-')).Where(t => t.Length > 0).ToList();
            if (tokens.Count == 0)
                return null;
            string main = tokens[tokens.Count - 1];
            string device = DeviceKinds.Keyboard;
            string input;
            int button;
            if (main.StartsWith("mouse_b", StringComparison.OrdinalIgnoreCase) && int.TryParse(main.Substring(7), NumberStyles.None, CultureInfo.InvariantCulture, out button))
            {
                device = DeviceKinds.Mouse;
                input = GameKeyInputs.MouseButton(button);
            }
            else if (!TryKey(main, il2ToDx, out input))
                return null;
            List<string> held = new List<string>();
            foreach (string token in tokens.Take(tokens.Count - 1))
            {
                string key;
                if (!TryKey(token, il2ToDx, out key))
                    return null;
                held.Add(Il2LegacyInput.KeyboardReformer(key));
            }
            return GameKeyCheck.PressOf(device, input, held);
        }

        private static bool TryKey(string token, Dictionary<string, string> il2ToDx, out string key)
        {
            string device;
            bool axis;
            string error;
            key = string.Empty;
            return token.StartsWith("key_", StringComparison.OrdinalIgnoreCase) && TryConvertIl2TokenToDcs(token, new Dictionary<int, string>(), il2ToDx, out device, out key, out axis, out error);
        }

        private static GameKeyPlan PlanKeys(List<ActionLine> existing, List<ActionLine> generated, Dictionary<ActionLine, ExportTemplate> templateOf, Dictionary<string, string> il2ToDx,
                                            EngineIl2ExportMode mode, bool replaceGameKeys)
        {
            List<WantedGameKey> wanted = new List<WantedGameKey>();
            foreach (ActionLine line in generated.Where(IsKeyLine))
            {
                ExportTemplate template = templateOf[line];
                List<GameKeyPress> presses = PressesOf(line, il2ToDx);
                for (int i = 0; i < presses.Count; i++)
                {
                    ExportPart part = i == 0 ? template.Primary : template.Secondary ?? template.Primary;
                    if (presses[i] != null)
                        wanted.Add(new WantedGameKey { Relation = part.RelationName ?? string.Empty, ActionId = line.Id, Action = TitleOf(line), Press = presses[i], Context = KeyContext(line.Id), Source = line });
                }
            }
            if (wanted.Count == 0)
                return new GameKeyPlan();
            return GameKeyCheck.Plan(Il2Game, "IL-2 Great Battles", UsesOf(existing, il2ToDx), wanted, replaceGameKeys ? GameKeyAnswer.Replace : GameKeyAnswer.Keep, true, mode == EngineIl2ExportMode.Add);
        }

        // The keys of global.actions; null without the file.
        internal static List<GameKeyUse> KeyUsesOf(string rootPath, List<string> warnings)
        {
            string input = ResolveInputPath(rootPath);
            string file = string.IsNullOrEmpty(input) ? string.Empty : System.IO.Path.Combine(input, "global.actions");
            if (!System.IO.File.Exists(file))
                return null;
            Dictionary<string, string> il2ToDx, unused;
            LoadKeyboardConversions(out il2ToDx, out unused, warnings);
            return UsesOf(ParseActionsFile(file, false, null), il2ToDx);
        }

        private static List<GameKeyUse> UsesOf(List<ActionLine> existing, Dictionary<string, string> il2ToDx)
        {
            List<GameKeyUse> uses = new List<GameKeyUse>();
            foreach (ActionLine line in existing.Where(l => l != null && IsKeyLine(l)))
            {
                foreach (GameKeyPress press in PressesOf(line, il2ToDx).Where(p => p != null))
                    uses.Add(new GameKeyUse
                    {
                        Action = line.Id, Title = TitleOf(line), Device = press.Mouse ? DeviceKinds.Mouse : DeviceKinds.Keyboard, Input = press.Input, Modifiers = press.Modifiers.ToList(),
                        IsCurrent = true, Context = KeyContext(line.Id), CanChange = KeyContext(line.Id) != "gui"
                    });
            }
            return uses;
        }

        private static string TitleOf(ActionLine line)
        {
            return string.IsNullOrWhiteSpace(line.Description) ? line.Id : line.Description.Trim();
        }

        private static bool TakesKey(GameKeyPlan plan, ActionLine line, Dictionary<string, string> il2ToDx)
        {
            return plan.Replaces && PressesOf(line, il2ToDx).Any(p => p != null && plan.Takes(line.Id, p.Token));
        }

        // The game's functions the user put on another key: their old line with the new key, at its old place's end.
        private static void MoveKeys(GameKeyPlan plan, List<ActionLine> before, List<ActionLine> after, Dictionary<string, string> il2ToDx, Dictionary<string, string> dxToIl)
        {
            if (plan.Moves.Count == 0)
                return;
            foreach (ActionLine old in before.Where(l => l != null && IsKeyLine(l) && !after.Contains(l)).ToList())
            {
                List<string> sides = old.Command.Split('/').ToList();
                bool moved = false;
                for (int i = 0; i < sides.Count; i++)
                {
                    GameKeyPress press = PressOf(sides[i], il2ToDx);
                    GameKeyMove move = press == null ? null : plan.Moves.FirstOrDefault(m => string.Equals(m.GameActionId, old.Id, StringComparison.OrdinalIgnoreCase) && string.Equals(m.From, press.Token, StringComparison.OrdinalIgnoreCase));
                    string token = move == null ? string.Empty : TokenOf(move.To, dxToIl);
                    if (token.Length == 0)
                        continue;
                    sides[i] = token;
                    moved = true;
                }
                if (!moved)
                    continue;
                string command = string.Join("/", sides);
                after.Add(new ActionLine
                {
                    Id = old.Id, Command = command, Inverted = old.Inverted, Description = old.Description, Sides = ParseActionSides(command), RawLine = old.RawLine.Replace(old.Command, command)
                });
            }
        }

        private static string TokenOf(GameKeyPress press, Dictionary<string, string> dxToIl)
        {
            List<string> tokens = new List<string>();
            string error;
            foreach (string key in press.Modifiers)
            {
                string token;
                if (!TryConvertDcsTokenToIl2(DeviceKinds.Keyboard, key, false, new Dictionary<string, int>(), dxToIl, out token, out error))
                    return string.Empty;
                tokens.Add(token);
            }
            string main;
            if (!TryConvertDcsTokenToIl2(press.Mouse ? DeviceKinds.Mouse : DeviceKinds.Keyboard, press.Input, false, new Dictionary<string, int>(), dxToIl, out main, out error))
                return string.Empty;
            tokens.Add(main);
            return string.Join("+", tokens);
        }
    }
}
