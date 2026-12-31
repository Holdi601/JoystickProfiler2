using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace JoyPro.Engine.Games
{
    // X-Plane's keyboard list ("X-Plane Keys.prf", "<Name> - Keys.prf"): "I", "1005 Version", then one line per shortcut
    // "<key> <modifiers> <command>[ <description>]" (the description only for commands of plugins). A key can have several
    // lines, a command several keys. Every line JoyPro does not change keeps its bytes, also one it cannot read.
    internal sealed class XPlaneKeysFile
    {
        internal sealed class Shortcut
        {
            // The key and the modifiers as DirectInput names (Shift, Ctrl and Alt as the left ones: X-Plane does not tell the
            // sides apart); Key is empty for a key or modifier JoyPro has no name for.
            public string Key = string.Empty;
            public List<string> Modifiers = new List<string>();
            public string Command = string.Empty;
            public string Description = string.Empty;
            // The line as X-Plane shows it ("G <NONE>").
            public string KeyText = string.Empty;
            internal string Line;

            public string Token
            {
                get { return Key.Length == 0 ? string.Empty : GameKeyInputs.Token(GameKeyInputs.Keyboard, Key, Modifiers); }
            }
        }

        // One byte is one character, so that every line can be written back as it was.
        private static readonly Encoding Bytes = Encoding.GetEncoding(28591);
        private const string NoModifiers = "<NONE>";

        private static readonly Dictionary<string, string> TextByKey = BuildNames();
        private static readonly Dictionary<string, string> KeyByText = TextByKey.ToDictionary(e => e.Value, e => e.Key, StringComparer.OrdinalIgnoreCase);

        // Lines keep their "\r" (split at "\n"); the last one is empty when the file ends with a line end.
        private List<string> lines;
        private bool windowsLineEnds;

        public List<Shortcut> Shortcuts { get; private set; }
        // Lines that are no shortcut (kept as they are).
        public int UnknownLines { get; private set; }
        public int ChangedLines { get; private set; }

        private static Dictionary<string, string> BuildNames()
        {
            Dictionary<string, string> names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "Backspace", "Backspace" }, { "Tab", "Tab" }, { "Return", "Return" }, { "Escape", "Escape" }, { "Space", "Space" },
                { "PageUp", "PageUp" }, { "PageDown", "PageDown" }, { "End", "End" }, { "Home", "Home" }, { "Insert", "Insert" }, { "Delete", "Delete" },
                { "LeftArrow", "Left" }, { "UpArrow", "Up" }, { "RightArrow", "Right" }, { "DownArrow", "Down" },
                { "Equals", "=" }, { "Minus", "-" }, { "LeftBracket", "[" }, { "RightBracket", "]" }, { "Semicolon", ";" }, { "Apostrophe", "'" },
                { "Backslash", "\\" }, { "Comma", "," }, { "Period", "." }, { "Slash", "/" }, { "Grave", "`" },
                { "NumberPadStar", "Numpad-*" }, { "NumberPadPlus", "Numpad-+" }, { "NumberPadMinus", "Numpad--" }, { "NumberPadPeriod", "Numpad-." },
                { "NumberPadSlash", "Numpad-/" }, { "NumberPadEnter", "Numpad-Enter" }
            };
            for (char c = 'A'; c <= 'Z'; c++)
                names[c.ToString()] = c.ToString();
            for (char c = '0'; c <= '9'; c++)
            {
                names["D" + c] = c.ToString();
                names["NumberPad" + c] = "Numpad-" + c;
            }
            for (int i = 1; i <= 15; i++)
                names["F" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)] = "F" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return names;
        }

        public static bool HasName(string directInputName)
        {
            return TextByKey.ContainsKey(directInputName ?? string.Empty);
        }

        public static bool TryLoad(string path, List<string> errors, out XPlaneKeysFile file)
        {
            file = null;
            string text;
            try
            {
                text = Bytes.GetString(File.ReadAllBytes(path));
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                errors.Add("X-Plane's keyboard file could not be read: " + path + " (" + WriteProblems.Text(ex) + ")");
                return false;
            }
            List<string> lines = text.Split('\n').ToList();
            if (lines.Count < 2 || (lines[0].Trim() != "I" && lines[0].Trim() != "A") || !lines[1].TrimEnd().EndsWith(" Version", StringComparison.OrdinalIgnoreCase))
            {
                errors.Add("Not an X-Plane keyboard file (expected 'I' and '<n> Version' on the first lines), left as it is: " + path);
                return false;
            }
            file = new XPlaneKeysFile { lines = lines, windowsLineEnds = lines[0].EndsWith("\r", StringComparison.Ordinal), Shortcuts = new List<Shortcut>() };
            for (int i = 2; i < lines.Count; i++)
            {
                Shortcut shortcut = Parse(lines[i]);
                if (shortcut != null)
                    file.Shortcuts.Add(shortcut);
                else if (lines[i].Trim().Length > 0)
                    file.UnknownLines++;
            }
            // A cut or overwritten file: nothing in it is a shortcut.
            if (file.Shortcuts.Count == 0 && file.UnknownLines > 0)
            {
                errors.Add("X-Plane's keyboard file has no line JoyPro can read, left as it is: " + path);
                file = null;
                return false;
            }
            return true;
        }

        // Null: no shortcut line.
        public static Shortcut Parse(string line)
        {
            string[] parts = line.TrimEnd('\r').Split(new[] { ' ' }, 4);
            if (parts.Length < 3 || parts[0].Length == 0 || parts[1].Length == 0 || parts[2].IndexOf('/') < 0)
                return null;
            Shortcut shortcut = new Shortcut { KeyText = parts[0] + " " + parts[1], Command = parts[2], Description = parts.Length > 3 ? parts[3].Trim() : string.Empty, Line = line };
            string key;
            List<string> modifiers;
            if (KeyByText.TryGetValue(parts[0], out key) && TryModifiers(parts[1], out modifiers))
            {
                shortcut.Key = key;
                shortcut.Modifiers = modifiers;
            }
            return shortcut;
        }

        private static bool TryModifiers(string text, out List<string> modifiers)
        {
            modifiers = new List<string>();
            if (string.Equals(text, NoModifiers, StringComparison.OrdinalIgnoreCase))
                return true;
            foreach (string part in text.Split('+'))
            {
                switch (part.ToUpperInvariant())
                {
                    case "SHIFT": modifiers.Add("LeftShift"); break;
                    case "CTRL": modifiers.Add("LeftControl"); break;
                    // The shipped lists also use the Mac names of Alt.
                    case "ALT": case "OPT": case "OPTION": modifiers.Add("LeftAlt"); break;
                    default: return false;
                }
            }
            modifiers.Sort(StringComparer.OrdinalIgnoreCase);
            return true;
        }

        private static string Render(string key, ICollection<string> modifiers, string command)
        {
            List<string> parts = new List<string>();
            if (modifiers.Contains("LeftShift"))
                parts.Add("SHIFT");
            if (modifiers.Contains("LeftAlt"))
                parts.Add("ALT");
            if (modifiers.Contains("LeftControl"))
                parts.Add("CTRL");
            return TextByKey[key] + " " + (parts.Count == 0 ? NoModifiers : string.Join("+", parts)) + " " + command;
        }

        public List<Shortcut> On(string token)
        {
            return Shortcuts.Where(s => s.Key.Length > 0 && string.Equals(s.Token, token, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        // Puts a command on a key (modifiers: LeftShift, LeftControl, LeftAlt); replaced lines go, the first one's place is used.
        public void Set(string key, List<string> modifiers, string command, List<Shortcut> replaced)
        {
            string line = Render(key, modifiers, command) + (windowsLineEnds ? "\r" : string.Empty);
            Shortcut added = Parse(line);
            if (replaced.Count > 0)
            {
                lines[IndexOf(replaced[0])] = line;
                Shortcuts[Shortcuts.IndexOf(replaced[0])] = added;
                foreach (Shortcut other in replaced.Skip(1))
                    Remove(other);
            }
            else
            {
                // After the last line with text; a file without line end at its end gets one first and stays without.
                int last = lines.FindLastIndex(l => l.Trim().Length > 0);
                if (last == lines.Count - 1 && windowsLineEnds)
                {
                    Shortcut before = Shortcuts.FirstOrDefault(s => ReferenceEquals(s.Line, lines[last]));
                    lines[last] += "\r";
                    if (before != null)
                        before.Line = lines[last];
                    line = line.TrimEnd('\r');
                    added.Line = line;
                }
                lines.Insert(last + 1, line);
                Shortcuts.Add(added);
            }
            ChangedLines++;
        }

        public void Remove(Shortcut shortcut)
        {
            lines.RemoveAt(IndexOf(shortcut));
            Shortcuts.Remove(shortcut);
            ChangedLines++;
        }

        private int IndexOf(Shortcut shortcut)
        {
            return lines.FindIndex(l => ReferenceEquals(l, shortcut.Line));
        }

        // Written beside the file and put in its place, so a stop in between leaves the old file.
        public void Save(string path)
        {
            string temp = path + ".joypro-tmp";
            File.WriteAllBytes(temp, Bytes.GetBytes(string.Join("\n", lines)));
            try
            {
                SafeFileIo.ReplaceFile(temp, path);
            }
            finally
            {
                if (File.Exists(temp))
                    File.Delete(temp);
            }
        }
    }
}
