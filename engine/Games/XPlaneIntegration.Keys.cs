using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace JoyPro.Engine.Games
{
    // X-Plane's keyboard shortcuts (docs/games/xplane.md "Keys.prf"): the list beside the joystick file of the export,
    // "X-Plane Keys.prf" for the global one, "<Name> - Keys.prf" for a control profile. Only the lines of the keys the
    // profile binds are changed. X-Plane has no mouse buttons in its lists.
    internal sealed partial class XPlaneIntegration : IGameKeyList, IGameKeyRules, IGameKeySwitch
    {
        public bool LeaveKeysOut { get; set; }
        public bool OneKeyPerFunction { get { return false; } }

        // X-Plane does not tell the left and the right Shift, Ctrl and Alt apart.
        public GameKeyPress GamePress(GameKeyPress press)
        {
            return GameKeyInputs.WithoutSides(press);
        }

        // One list for everything: a key does one thing.
        public bool KeysMeet(GameCatalog catalog, string actionId, GameKeyUse use)
        {
            return true;
        }

        private const string GlobalJoystickFile = "X-Plane Joystick Settings.prf";
        private const string GlobalKeysFile = "X-Plane Keys.prf";
        private const string JoystickSuffix = " - Joysticks.prf";
        private const string KeysSuffix = " - Keys.prf";
        private const string MouseRefusal = "X-Plane keeps no mouse buttons in its key list, so JoyPro cannot write them.";
        // The key's place in the ownership file of the key list: "K" + the key's token.
        private const string KeyOwner = "K:";

        // X-Plane's own menu, window and radio-menu keys: JoyPro never takes them away.
        private static readonly HashSet<string> ProtectedCommands = new HashSet<string>(StringComparer.Ordinal)
        {
            "sim/operation/show_menu", "sim/operation/quit", "sim/operation/toggle_settings_window", "sim/operation/toggle_flight_config", "sim/operation/contact_atc"
        };

        // The key list that belongs to a joystick file ("" when the file has another name).
        internal static string KeysPathOf(string joystickPath)
        {
            string name = Path.GetFileName(joystickPath ?? string.Empty);
            string folder = Path.GetDirectoryName(joystickPath ?? string.Empty) ?? string.Empty;
            if (string.Equals(name, GlobalJoystickFile, StringComparison.OrdinalIgnoreCase))
                return Path.Combine(folder, GlobalKeysFile);
            return name.EndsWith(JoystickSuffix, StringComparison.OrdinalIgnoreCase)
                ? Path.Combine(folder, name.Substring(0, name.Length - JoystickSuffix.Length) + KeysSuffix)
                : string.Empty;
        }

        // The key list JoyPro has written to (watched for changes made in X-Plane then); "" when it never did.
        internal static string WrittenKeysPath(string joystickPath)
        {
            string keys = KeysPathOf(joystickPath);
            return keys.Length > 0 && File.Exists(keys + GameOwnershipStore.Suffix) ? keys : string.Empty;
        }

        private static string LayoutText(IEnumerable<string> keys)
        {
            return string.Join(", ", keys.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(k => k, StringComparer.OrdinalIgnoreCase));
        }

        // Import and scan. A missing list is no problem (X-Plane writes it on its first start).
        private static void ReadKeys(string configPath, GameCatalog catalog, GameScanResult result)
        {
            string path = KeysPathOf(configPath);
            if (path.Length == 0 || !File.Exists(path))
                return;
            XPlaneKeysFile file;
            List<string> problems = new List<string>();
            if (!XPlaneKeysFile.TryLoad(path, problems, out file))
            {
                result.Warnings.AddRange(problems);
                return;
            }
            List<string> uncertain = new List<string>();
            int unnamed = 0;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (XPlaneKeysFile.Shortcut shortcut in file.Shortcuts)
            {
                GameAction action = catalog.Find(shortcut.Command);
                if (action == null || action.IsAxis)
                    continue;
                if (shortcut.Key.Length == 0)
                {
                    unnamed++;
                    continue;
                }
                if (GameKeyVirtualCodes.DependsOnLayout(shortcut.Key))
                {
                    uncertain.Add(shortcut.KeyText + " (" + action.Title + ")");
                    continue;
                }
                if (seen.Add(action.Id + "|" + shortcut.Token))
                    result.Bindings.Add(new GameInputBinding { ActionId = action.Id, Device = GameKeyInputs.Keyboard, Input = shortcut.Key, Reformers = GameKeyInputs.Reformers(shortcut.Modifiers) });
            }
            if (uncertain.Count > 0)
                result.Steps.Add("X-Plane keys left out, because on your Windows keyboard layout JoyPro cannot tell which key they are: " + string.Join(", ", uncertain) + ".");
            if (unnamed > 0)
                result.Steps.Add(unnamed.ToString(CultureInfo.InvariantCulture) + " X-Plane shortcut(s) left out: they are on a key JoyPro has no name for.");
        }

        // The key of a bind as the list keeps it; the text says why it cannot be written ("" = fine).
        private static string EncodeKey(GameInputBinding binding, out GameKeyPress press, out bool rightSide)
        {
            rightSide = false;
            press = null;
            if (binding.IsMouse)
                return MouseRefusal;
            string reason = GameKeyInputs.TryRead(binding, out press);
            if (reason.Length > 0)
                return reason;
            if (GameKeyVirtualCodes.IsModifier(press.Input))
                return "X-Plane takes Shift, Ctrl and Alt only together with another key.";
            if (!XPlaneKeysFile.HasName(press.Input))
                return "X-Plane has no name for the key '" + press.Input + "'.";
            if (press.Modifiers.Any(m => !GameKeyVirtualCodes.IsModifier(m)))
                return "X-Plane takes only Shift, Ctrl and Alt as modifiers.";
            rightSide = press.Modifiers.Any(m => m.StartsWith("Right", StringComparison.Ordinal));
            press = GameKeyInputs.WithoutSides(press);
            if (GameKeyVirtualCodes.DependsOnLayout(press.Input))
                return "on your Windows keyboard layout it is not certain which key X-Plane would use for '" + press.Input + "' (its place differs from the US keyboard). Set this key in X-Plane, or choose another one.";
            return string.Empty;
        }

        private static string Pressed(GameKeyPress press)
        {
            return string.Join(" + ", press.Modifiers.Concat(new[] { press.Input }));
        }

        private void WriteKeys(GameExportRequest request, List<GameInputBinding> bindings, GameIoResult result)
        {
            Action<GameInputBinding, string> skip = (binding, reason) =>
            {
                result.BindingsSkipped++;
                result.Warnings.Add("Relation '" + binding.RelationName + "' (" + binding.ActionId + "): " + reason);
            };
            Dictionary<string, KeyValuePair<GameKeyPress, GameInputBinding>> wanted = new Dictionary<string, KeyValuePair<GameKeyPress, GameInputBinding>>(StringComparer.OrdinalIgnoreCase);
            bool anyRight = false;
            foreach (GameInputBinding binding in bindings)
            {
                GameAction action = request.Catalog.Find(binding.ActionId);
                GameKeyPress press = null;
                bool right = false;
                string reason = action == null ? "not in the " + DisplayName + " catalog." : action.IsAxis ? "the action needs an axis." : EncodeKey(binding, out press, out right);
                KeyValuePair<GameKeyPress, GameInputBinding> same;
                if (reason.Length == 0 && wanted.TryGetValue(press.Token, out same))
                {
                    if (string.Equals(same.Value.ActionId, binding.ActionId, StringComparison.Ordinal))
                        continue;
                    reason = "the key is already used by relation '" + same.Value.RelationName + "'.";
                }
                if (reason.Length > 0)
                {
                    skip(binding, reason);
                    continue;
                }
                anyRight |= right;
                wanted[press.Token] = new KeyValuePair<GameKeyPress, GameInputBinding>(press, binding);
            }
            if (wanted.Count == 0)
                return;

            string path = KeysPathOf(request.ConfigPath);
            XPlaneKeysFile file = null;
            string problem = null;
            List<string> errors = new List<string>();
            if (path.Length == 0)
                problem = "JoyPro does not know which key list belongs to '" + Path.GetFileName(request.ConfigPath) + "' (expected '" + GlobalJoystickFile + "' or '<Name>" + JoystickSuffix + "').";
            else if (!File.Exists(path))
                problem = "X-Plane has no key list there yet (" + path + "). Start X-Plane once, change a key in Settings > Keyboard, close X-Plane and export again.";
            else if (!XPlaneKeysFile.TryLoad(path, errors, out file))
                problem = string.Join(" ", errors);
            if (problem != null)
            {
                result.BindingsSkipped += wanted.Count;
                result.Warnings.Add(wanted.Count.ToString(CultureInfo.InvariantCulture) + " key(s) not written: " + problem);
                return;
            }
            if (anyRight)
                result.Steps.Add("X-Plane does not tell the left and the right Shift, Ctrl and Alt key apart: the keys work with both.");

            Dictionary<string, HashSet<string>> owned = GameOwnershipStore.Load(path, result.Warnings);
            Func<string, string> title = command =>
            {
                GameAction known = request.Catalog.Find(command);
                return known != null && known.Title.Length > 0 ? known.Title : command;
            };
            foreach (KeyValuePair<string, KeyValuePair<GameKeyPress, GameInputBinding>> entry in wanted)
            {
                GameKeyPress press = entry.Value.Key;
                GameInputBinding binding = entry.Value.Value;
                List<XPlaneKeysFile.Shortcut> there = file.On(entry.Key);
                if (!there.Any(s => s.Command == binding.ActionId))
                {
                    if (there.Count > 0)
                    {
                        string uses = string.Join(", ", there.Select(s => title(s.Command)));
                        // Keys JoyPro wrote for functions the profile has elsewhere now are free.
                        List<XPlaneKeysFile.Shortcut> own = there.Where(s => GameOwnershipStore.Contains(owned, s.Command, KeyOwner + entry.Key) && request.OwnKeyLeaves(s.Command, press, string.Empty)).ToList();
                        if (there.Any(s => ProtectedCommands.Contains(s.Command)))
                        {
                            skip(binding, "X-Plane uses " + Pressed(press) + " for '" + uses + "'; JoyPro never takes away X-Plane's own menu keys.");
                            continue;
                        }
                        if (there.Except(own).Any(s => !request.TakesKey(binding, s.Command, string.Empty)))
                        {
                            result.BindingsSkipped++;
                            result.SkippedTakenInputs.Add(GameKeyInputs.Skipped(GameId, binding, uses, string.Empty, request.Catalog));
                            continue;
                        }
                        result.Warnings.Add("Relation '" + binding.RelationName + "' (" + binding.ActionId + "): " + Pressed(press) + " was taken from X-Plane's '" + uses + "'.");
                        foreach (XPlaneKeysFile.Shortcut left in own)
                            owned[left.Command].Remove(KeyOwner + entry.Key);
                    }
                    file.Set(press.Input, press.Modifiers, binding.ActionId, there);
                }
                GameOwnershipStore.Add(owned, binding.ActionId, KeyOwner + entry.Key);
                result.BindingsWritten++;
            }
            // A key moved in JoyPro: the one JoyPro wrote (or imported) for the command before goes.
            if (request.Mode != GameExportMode.Add)
            {
                foreach (string command in wanted.Values.Select(w => w.Value.ActionId).Distinct(StringComparer.Ordinal).Where(owned.ContainsKey).ToList())
                {
                    // Only when the command has its new key.
                    if (!wanted.Any(w => w.Value.Value.ActionId == command && file.On(w.Key).Any(s => s.Command == command)))
                        continue;
                    foreach (string token in owned[command].Where(t => t.StartsWith(KeyOwner, StringComparison.OrdinalIgnoreCase) && !wanted.ContainsKey(t.Substring(KeyOwner.Length))).ToList())
                    {
                        foreach (XPlaneKeysFile.Shortcut old in file.On(token.Substring(KeyOwner.Length)).Where(s => s.Command == command).ToList())
                        {
                            file.Remove(old);
                            result.Steps.Add("Key moved: '" + title(command) + "' no longer has its earlier key " + old.KeyText.Replace(" <NONE>", string.Empty) + ".");
                        }
                        owned[command].Remove(token);
                    }
                }
            }

            string changes = file.ChangedLines.ToString(CultureInfo.InvariantCulture) + " line(s) of X-Plane's key list";
            if (request.DryRun)
            {
                result.Steps.Add("Dry run: " + changes + " would change (" + path + ").");
                return;
            }
            if (file.ChangedLines > 0)
            {
                GameExportSafety.BackupBeforeOverwrite(path, result.Warnings);
                file.Save(path);
                result.FilesWritten.Add(path);
                result.Steps.Add(changes + " changed.");
            }
            else
                result.Steps.Add("X-Plane's key list already matches.");
            GameOwnershipStore.Save(path, GameId, owned);
        }

        private static void RecordKeyImport(string configPath, string gameId, List<GameInputBinding> applied, GameIoResult result)
        {
            string path = KeysPathOf(configPath);
            List<GameInputBinding> keys = applied.Where(b => b.IsKeyboard).ToList();
            if (keys.Count == 0 || path.Length == 0 || !File.Exists(path))
                return;
            Dictionary<string, HashSet<string>> owned = GameOwnershipStore.Load(path, result.Warnings);
            foreach (GameInputBinding binding in keys)
            {
                GameKeyPress press;
                bool right;
                if (EncodeKey(binding, out press, out right).Length == 0)
                    GameOwnershipStore.Add(owned, binding.ActionId, KeyOwner + press.Token);
            }
            GameOwnershipStore.Save(path, gameId, owned);
            result.FilesWritten.Add(path + GameOwnershipStore.Suffix);
        }

        // Every command of the key list with its key, and X-Plane 12's own first list as the defaults.
        public List<GameKeyUse> ReadGameKeys(string configPath, GameCatalog catalog, List<string> warnings)
        {
            List<XPlaneKeysFile.Shortcut> current = new List<XPlaneKeysFile.Shortcut>();
            string path = KeysPathOf(configPath);
            XPlaneKeysFile file;
            if (path.Length == 0 || !File.Exists(path))
                warnings.Add("X-Plane's key list was not found" + (path.Length > 0 ? " (" + path + ")" : string.Empty) + "; X-Plane writes it on its first start.");
            else if (XPlaneKeysFile.TryLoad(path, warnings, out file))
                current = file.Shortcuts;
            List<XPlaneKeysFile.Shortcut> defaults = version == 12 ? XPlaneDefaultKeys.Version12.Select(XPlaneKeysFile.Parse).ToList() : new List<XPlaneKeysFile.Shortcut>();
            if (version != 12)
                warnings.Add("JoyPro does not know the keys X-Plane 11 has by default: only the current ones are listed.");

            Dictionary<string, HashSet<string>> owned = path.Length == 0 ? new Dictionary<string, HashSet<string>>() : GameOwnershipStore.Load(path, null);
            Dictionary<string, string> titles = CommandTitles();
            Dictionary<string, GameKeyUse> uses = new Dictionary<string, GameKeyUse>(StringComparer.OrdinalIgnoreCase);
            List<GameKeyUse> keys = new List<GameKeyUse>();
            List<string> uncertain = new List<string>();
            Action<XPlaneKeysFile.Shortcut, bool> add = (shortcut, isCurrent) =>
            {
                if (shortcut.Key.Length == 0)
                    return;
                GameKeyUse use;
                string id = shortcut.Command + "|" + shortcut.Token;
                if (!uses.TryGetValue(id, out use))
                {
                    GameAction action = catalog == null ? null : catalog.Find(shortcut.Command);
                    string text;
                    if (action != null && action.Title.Length > 0)
                        text = action.Title;
                    else if (!titles.TryGetValue(shortcut.Command, out text))
                        text = shortcut.Description.Length > 0 ? shortcut.Description : shortcut.Command;
                    bool layout = GameKeyVirtualCodes.DependsOnLayout(shortcut.Key);
                    if (layout)
                        uncertain.Add(shortcut.Key);
                    use = new GameKeyUse
                    {
                        Action = shortcut.Command, Title = text, Input = shortcut.Key, Modifiers = shortcut.Modifiers,
                        CanChange = action != null && !action.IsAxis && !layout && !ProtectedCommands.Contains(shortcut.Command),
                        CanFree = !layout && !ProtectedCommands.Contains(shortcut.Command),
                        IsJoyPro = GameOwnershipStore.Contains(owned, shortcut.Command, KeyOwner + shortcut.Token)
                    };
                    uses[id] = use;
                    keys.Add(use);
                }
                use.IsCurrent |= isCurrent;
                use.IsDefault |= !isCurrent;
            };
            foreach (XPlaneKeysFile.Shortcut shortcut in current)
                add(shortcut, true);
            foreach (XPlaneKeysFile.Shortcut shortcut in defaults)
                add(shortcut, false);
            if (uncertain.Count > 0)
                warnings.Add("On your Windows keyboard layout these X-Plane keys may be in another place than listed: " + LayoutText(uncertain) + ".");
            return keys;
        }

        // Command -> description of the installed X-Plane's Commands.txt (empty when it is not found).
        private Dictionary<string, string> CommandTitles()
        {
            Dictionary<string, string> titles = new Dictionary<string, string>(StringComparer.Ordinal);
            string commands = CommandsFile();
            if (commands == null)
                return titles;
            try
            {
                foreach (string line in File.ReadAllLines(commands, Encoding.UTF8))
                {
                    string[] parts = line.Split(new[] { ' ', '\t' }, 2, StringSplitOptions.RemoveEmptyEntries);
                    string text = parts.Length > 1 ? parts[1].Trim().TrimEnd('.') : string.Empty;
                    if (text.Length > 0)
                        titles[parts[0]] = text;
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                JoyPro.Logging.JoyProLog.Debug("XPlane", "No command names: " + ex.Message);
            }
            return titles;
        }
    }
}
