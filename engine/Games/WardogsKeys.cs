using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace JoyPro.Engine.Games
{
    // The keyboard keys and mouse buttons changed in WARDOGS, read only (docs/games/wardogs.md "Keyboard"). The game keeps
    // them twice: Saved\SaveGames\EnhancedInputUserSettings.sav (GVAS) and CustomKeybindings= in GameUserSettings.ini. Which
    // of the two it follows is not known, so JoyPro changes neither. The defaults are in the packed game files only.
    internal static class WardogsKeys
    {
        private const string TagPrefix = "Input.NamedActions.";
        private static readonly Regex Entry = new Regex(
            "TagName=\"(?<tag>[^\"]+)\"\\),\\s*\\((?:PrimaryKey=\\((?<first>[^()]*)\\))?,?(?:SecondaryKey=\\((?<second>[^()]*)\\))?\\)", RegexOptions.Compiled);
        private static readonly Dictionary<string, string> MouseNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "LeftMouseButton", GameKeyInputs.MouseButton(0) }, { "RightMouseButton", GameKeyInputs.MouseButton(1) }, { "MiddleMouseButton", GameKeyInputs.MouseButton(2) },
            { "ThumbMouseButton", GameKeyInputs.MouseButton(3) }, { "ThumbMouseButton2", GameKeyInputs.MouseButton(4) },
            { "MouseScrollUp", GameKeyInputs.WheelUp }, { "MouseScrollDown", GameKeyInputs.WheelDown }
        };

        public static List<GameKeyUse> Read(string iniPath, List<string> warnings)
        {
            List<GameKeyUse> keys = new List<GameKeyUse>();
            string save = SavePath(iniPath);
            bool ini = !string.IsNullOrWhiteSpace(iniPath) && File.Exists(iniPath);
            bool newer = save != null && File.Exists(save) && (!ini || File.GetLastWriteTimeUtc(save) >= File.GetLastWriteTimeUtc(iniPath));
            warnings.Add("WARDOGS stores only the keys changed in the game; its default keys are in packed game files and are not listed.");
            if (newer)
            {
                GvasKeyMappings file;
                List<string> errors = new List<string>();
                if (GvasKeyMappings.TryLoad(save, errors, out file))
                {
                    foreach (GvasKeyMapping mapping in file.Mappings)
                        Add(keys, mapping.MappingName, mapping.CurrentKey, false);
                    return keys;
                }
                warnings.AddRange(errors);
            }
            if (!ini)
            {
                warnings.Add("The WARDOGS settings file was not found: " + iniPath);
                return keys;
            }
            foreach (string line in File.ReadAllLines(iniPath, Encoding.UTF8).Where(l => l.StartsWith("CustomKeybindings=", StringComparison.OrdinalIgnoreCase)))
            {
                foreach (Match match in Entry.Matches(line))
                {
                    AddText(keys, match.Groups["tag"].Value, match.Groups["first"].Value);
                    AddText(keys, match.Groups["tag"].Value, match.Groups["second"].Value);
                }
            }
            return keys;
        }

        // Saved\Config\WindowsClient\GameUserSettings.ini -> Saved\SaveGames\EnhancedInputUserSettings.sav
        private static string SavePath(string iniPath)
        {
            if (string.IsNullOrWhiteSpace(iniPath))
                return null;
            DirectoryInfo folder = new FileInfo(iniPath).Directory;
            DirectoryInfo saved = folder == null || folder.Parent == null ? null : folder.Parent.Parent;
            return saved == null ? null : Path.Combine(saved.FullName, "SaveGames", "EnhancedInputUserSettings.sav");
        }

        // "Key=X,bIsCustom=True"; without Key the function has no key there, without bIsCustom it is the default.
        private static void AddText(List<GameKeyUse> keys, string tag, string fields)
        {
            Match key = Regex.Match(fields, "(?:^|,)Key=(?<key>[^,]+)");
            if (key.Success)
                Add(keys, tag, key.Groups["key"].Value, fields.IndexOf("bIsCustom=True", StringComparison.OrdinalIgnoreCase) < 0);
        }

        private static void Add(List<GameKeyUse> keys, string tag, string unrealKey, bool isDefault)
        {
            string key = (unrealKey ?? string.Empty).Trim();
            if (key.Length == 0 || key == "None" || key.StartsWith("Gamepad_", StringComparison.OrdinalIgnoreCase))
                return;
            string mouse;
            bool isMouse = MouseNames.TryGetValue(key, out mouse);
            string name = isMouse ? mouse : GameKeyCodes.NameFromUnrealKey(key);
            string action = tag.StartsWith(TagPrefix, StringComparison.Ordinal) ? tag.Substring(TagPrefix.Length) : tag;
            keys.Add(new GameKeyUse
            {
                Action = action,
                Title = Regex.Replace(action.Replace('.', ' '), "(?<=[a-z0-9])(?=[A-Z])", " "),
                Device = isMouse ? GameKeyInputs.MouseDevice : GameKeyInputs.Keyboard,
                Input = name.Length > 0 ? name : key,
                IsCurrent = true,
                IsDefault = isDefault,
                // Voice chat works everywhere.
                Context = action.Contains("VOIP") ? string.Empty : action.StartsWith("Vehicle.", StringComparison.Ordinal) ? "Vehicle" : action.StartsWith("Player.", StringComparison.Ordinal) ? "On foot" : string.Empty
            });
        }
    }
}
