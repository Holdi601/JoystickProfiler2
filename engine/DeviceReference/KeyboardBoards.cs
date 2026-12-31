#if NET
#nullable disable
#endif
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace JoyPro.DeviceReference
{
    // One key of a keyboard, or one part of the mouse: its place in key units (1 = a letter key).
    public sealed class KeyPart
    {
        // DirectInput's name (D5, LeftControl, NumberPad1) or the mouse's (MOUSE_BTN1): one physical position.
        public string Id = string.Empty;
        public double X, Y, W = 1, H = 1;
        // The lower part of the ISO Enter key.
        public bool HasSecond;
        public double X2, Y2, W2, H2;
        // The mouse: the part's name and short label (English), an axis, only shown when it is bound, the end of its line.
        public string Name = string.Empty;
        public string Short = string.Empty;
        public bool Axis;
        public bool Optional;
        public bool HasSpot;
        public double SpotX, SpotY;

        public bool Contains(double x, double y)
        {
            return x >= X && x < X + W && y >= Y && y < Y + H || HasSecond && x >= X2 && x < X2 + W2 && y >= Y2 && y < Y2 + H2;
        }
    }

    // A shape of the mouse drawing; Part is empty for the body.
    public sealed class MouseShape
    {
        public string Part = string.Empty;
        public double X, Y, W, H;
        // Corner radii: top left, top right, bottom right, bottom left.
        public double[] Radii = new double[4];
    }

    public sealed class KeyboardBoard
    {
        public string Id = string.Empty;
        public bool IsMouse;
        public double Width, Height;
        public List<KeyPart> Parts = new List<KeyPart>();
        public List<MouseShape> Shapes = new List<MouseShape>();

        public KeyPart Part(string id)
        {
            return Parts.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
        }

        public KeyPart At(double x, double y)
        {
            KeyPart box = Parts.FirstOrDefault(p => p.Contains(x, y));
            if (box != null || !IsMouse)
                return box;
            MouseShape shape = Shapes.LastOrDefault(s => s.Part.Length > 0 && x >= s.X && x < s.X + s.W && y >= s.Y && y < s.Y + s.H);
            return shape == null ? null : Part(shape.Part);
        }
    }

    // What is printed on the keys: a layout of the list, or the one Windows uses right now.
    public sealed class KeyLabels
    {
        public string LayoutId = string.Empty;
        public string Title = string.Empty;
        // "iso" (a key right of the left Shift, tall Enter) or "ansi".
        public string Shape = "iso";
        internal Dictionary<string, string> Keys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        internal Dictionary<string, string> Names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public string Of(string key)
        {
            string label;
            if (Keys.TryGetValue(key, out label) || Names.TryGetValue(key, out label) || KeyboardBoards.EnglishNames.TryGetValue(key, out label))
                return label;
            if (key.Length == 2 && key[0] == 'D' && char.IsDigit(key[1]))
                return key.Substring(1);
            return key.StartsWith("NumberPad", StringComparison.Ordinal) ? key.Substring(9) : key;
        }

        // The label with what the drawing shows by the key's place: "Num 1", "Ctrl right".
        public string LongOf(string key, Func<string, string> translate)
        {
            Func<string, string> t = translate ?? (s => s);
            string label = Of(key);
            if (key.StartsWith("NumberPad", StringComparison.Ordinal))
                return "Num " + label;
            if (key.StartsWith("Left", StringComparison.Ordinal) && KeyboardModifiers.SlotOfKey(key).Length > 0)
                return label + " " + t("left");
            if (key.StartsWith("Right", StringComparison.Ordinal) && KeyboardModifiers.SlotOfKey(key).Length > 0)
                return label + " " + t("right");
            return label;
        }
    }

    // The keyboards and the mouse JoyPro draws (keyboards.json, made by tools/keyboard/make_keyboards.py): sizes, key
    // places, key names in every spelling, labels per layout. Shared by the app and the engine.
    public static class KeyboardBoards
    {
        public const string Keyboard = JoyPro.Engine.DeviceKinds.Keyboard;
        public const string Mouse = JoyPro.Engine.DeviceKinds.Mouse;
        // The labels follow the Windows layout; the shape follows the layout.
        public const string Automatic = "auto";

        private static readonly Dictionary<string, object> Data = LoadData();
        // The keys the boards have; the other spellings are KeyboardKeyNames'.
        private static readonly Dictionary<string, string> IdBySpelling = BuildSpellings();
        internal static readonly Dictionary<string, string> EnglishNames = Texts(Map(Data["names"])["en"]);

        // (id, English name) of the keyboard sizes, the biggest first.
        public static readonly List<KeyValuePair<string, string>> Sizes =
            List(Data["sizes"]).Select(s => new KeyValuePair<string, string>((string)Map(s)["id"], (string)Map(s)["name"])).ToList();

        // (id, the language's own name) of the layouts with labels.
        public static readonly List<KeyValuePair<string, string>> Layouts =
            List(Data["layouts"]).Select(s => new KeyValuePair<string, string>((string)Map(s)["id"], (string)Map(s)["title"])).ToList();

        public static bool IsKeyboard(string device)
        {
            return JoyPro.Engine.DeviceKinds.IsKeyboard(device);
        }

        public static bool IsMouse(string device)
        {
            return JoyPro.Engine.DeviceKinds.IsMouse(device);
        }

        public static bool IsKeyboardOrMouse(string device)
        {
            return IsKeyboard(device) || IsMouse(device);
        }

        // A key or mouse input in any spelling (Num1, NumPad1, NumberPad1; LCtrl; mouse_btn1) as its one id; an unknown
        // name stays as it is.
        public static string Canonical(string input)
        {
            string value = (input ?? string.Empty).Trim();
            string id;
            if (IdBySpelling.TryGetValue(value, out id) || IdBySpelling.TryGetValue(JoyPro.Engine.KeyboardKeyNames.ToDirectInput(value), out id))
                return id;
            return value.StartsWith("MOUSE_", StringComparison.OrdinalIgnoreCase) || value.Length == 1 ? value.ToUpperInvariant() : value;
        }

        // A keyboard of the size ("full", "tkl", "75", "65", "60") and shape ("iso", "ansi"); narrow: the blocks right of
        // the letters go below them.
        public static KeyboardBoard Board(string size, string shape, bool narrow)
        {
            Dictionary<string, object> def = List(Data["sizes"]).Select(Map).FirstOrDefault(s => (string)s["id"] == size) ?? Map(List(Data["sizes"])[0]);
            Dictionary<string, object> blocks = Map(Data["blocks"]);
            object places;
            if (!narrow || !def.TryGetValue("narrow", out places))
                places = def["blocks"];
            KeyboardBoard board = new KeyboardBoard { Id = (string)def["id"] };
            foreach (List<object> place in List(places).Select(List))
            {
                string name = (string)place[0];
                object block;
                if (!blocks.TryGetValue(name, out block))
                    block = blocks[name + (shape == "ansi" ? "-ansi" : "-iso")];
                foreach (KeyValuePair<string, object> key in Map(block))
                {
                    List<double> r = Numbers(key.Value);
                    double dx = Convert.ToDouble(place[1]), dy = Convert.ToDouble(place[2]);
                    KeyPart part = new KeyPart { Id = key.Key, X = r[0] + dx, Y = r[1] + dy, W = r[2], H = r[3] };
                    if (r.Count == 8)
                    {
                        part.HasSecond = true;
                        part.X2 = r[4] + dx;
                        part.Y2 = r[5] + dy;
                        part.W2 = r[6];
                        part.H2 = r[7];
                    }
                    board.Parts.Add(part);
                }
            }
            board.Width = board.Parts.Max(p => p.X + p.W);
            board.Height = board.Parts.Max(p => p.HasSecond ? p.Y2 + p.H2 : p.Y + p.H);
            return board;
        }

        // The mouse; a part most mice do not have only when it is in `used`.
        public static KeyboardBoard MouseBoard(ICollection<string> used)
        {
            Dictionary<string, object> def = Map(Data["mouse"]);
            KeyboardBoard board = new KeyboardBoard { Id = "mouse", IsMouse = true, Width = Convert.ToDouble(def["width"]), Height = Convert.ToDouble(def["height"]) };
            foreach (Dictionary<string, object> p in List(def["parts"]).Select(Map))
            {
                List<double> box = Numbers(p["box"]);
                KeyPart part = new KeyPart
                {
                    Id = (string)p["id"], Name = (string)p["name"], Short = (string)p["short"], X = box[0], Y = box[1], W = box[2], H = box[3],
                    Axis = p.ContainsKey("axis"), Optional = p.ContainsKey("optional")
                };
                if (part.Optional && (used == null || !used.Contains(part.Id)))
                    continue;
                object spot;
                if (p.TryGetValue("spot", out spot))
                {
                    part.HasSpot = true;
                    part.SpotX = Numbers(spot)[0];
                    part.SpotY = Numbers(spot)[1];
                }
                board.Parts.Add(part);
            }
            foreach (List<object> s in List(def["shapes"]).Select(List))
            {
                List<double> n = s.Skip(1).Select(Convert.ToDouble).ToList();
                board.Shapes.Add(new MouseShape { Part = (string)s[0], X = n[0], Y = n[1], W = n[2], H = n[3], Radii = n.Skip(4).ToArray() });
            }
            board.Height = Math.Max(board.Height, board.Parts.Max(p => p.Y + p.H));
            return board;
        }

        // The English name of any mouse input, also of one most mice do not have.
        public static string MouseName(string id)
        {
            Dictionary<string, object> part = List(Map(Data["mouse"])["parts"]).Select(Map).FirstOrDefault(p => (string)p["id"] == Canonical(id));
            return part == null ? id : (string)part["name"];
        }

        // "auto" = what the Windows layout in use prints on the keys, else a layout of the list.
        public static KeyLabels Labels(string layoutId)
        {
            Dictionary<string, object> def = LayoutOf(l => (string)l["id"] == layoutId);
            return def != null ? LabelsOf(def) : WindowsLabels();
        }

        // A key in words, for a line of text people read and type (the voice commands): "Right Ctrl", "Num 1", the letter
        // printed on the user's own keyboard. A key that prints a plus goes by its name: the plus joins the keys.
        public static string InWords(string key, KeyLabels labels)
        {
            switch (key)
            {
                case "LeftControl": return "Left Ctrl";
                case "RightControl": return "Right Ctrl";
                case "LeftShift": return "Left Shift";
                case "RightShift": return "Right Shift";
                case "LeftAlt": return "Left Alt";
                case "RightAlt": return "Right Alt";
                case "LeftWindowsKey": return "Left Win";
                case "RightWindowsKey": return "Right Win";
                case "Return": return "Enter";
                case "Escape": return "Esc";
                case "UpArrow": return "Up";
                case "DownArrow": return "Down";
                case "LeftArrow": return "Left";
                case "RightArrow": return "Right";
                case "NumberPadPlus": return "Num +";
                case "NumberPadMinus": return "Num -";
                case "NumberPadStar": return "Num *";
                case "NumberPadSlash": return "Num /";
                case "NumberPadPeriod": return "Num .";
            }
            if (key.StartsWith("NumberPad", StringComparison.Ordinal))
                return "Num " + key.Substring(9);
            if (!Map(Data["scan"]).ContainsKey(key))
                return key;
            string label = labels.Of(key);
            return label.Length == 1 && label != "+" ? label : key;
        }

        private static KeyLabels LabelsOf(Dictionary<string, object> def)
        {
            object names;
            Map(Data["names"]).TryGetValue((string)def["names"], out names);
            return new KeyLabels
            {
                LayoutId = (string)def["id"], Title = (string)def["title"], Shape = (string)def["shape"], Keys = Texts(def["keys"]),
                Names = names == null ? new Dictionary<string, string>() : Texts(names)
            };
        }

        private static Dictionary<string, object> LayoutOf(Func<Dictionary<string, object>, bool> fits)
        {
            return List(Data["layouts"]).Select(Map).FirstOrDefault(fits);
        }

        // ---- the Windows layout in use ----

        // What a Windows layout prints on a character key ("Z" on a German keyboard's Y place); empty for every other key.
        public static string PrintedOn(string key, IntPtr layout)
        {
            object scan;
            return Map(Data["scan"]).TryGetValue(Canonical(key), out scan) ? CharacterOf(Convert.ToUInt32(scan), layout) : string.Empty;
        }

        private static KeyLabels WindowsLabels()
        {
            try
            {
                IntPtr layout = GetKeyboardLayout(0);
                // The high word is the layout's own language (a German keyboard under English: 0x0407).
                int lang = (int)((layout.ToInt64() >> 16) & 0xFFFF);
                if (lang >= 0xF000 || lang == 0)
                    lang = (int)(layout.ToInt64() & 0xFFFF);
                Dictionary<string, object> def = LayoutOf(l => Convert.ToInt32(l["lang"]) == lang) ?? LayoutOf(l => (Convert.ToInt32(l["lang"]) & 0x3FF) == (lang & 0x3FF));
                KeyLabels labels = def != null ? LabelsOf(def) : new KeyLabels { LayoutId = Automatic, Shape = "iso" };
                foreach (KeyValuePair<string, object> scan in Map(Data["scan"]))
                {
                    string text = CharacterOf(Convert.ToUInt32(scan.Value), layout);
                    if (text.Length > 0)
                        labels.Keys[scan.Key] = text;
                }
                return labels;
            }
            catch (Exception)
            {
                // Not Windows, or no keyboard driver: the US labels.
                return LabelsOf(LayoutOf(l => (string)l["id"] == "us"));
            }
        }

        private static string CharacterOf(uint scan, IntPtr layout)
        {
            uint key = MapVirtualKeyEx(scan, 3, layout) & 0xFF;
            if (key == 0)
                return string.Empty;
            byte[] state = new byte[256];
            string plain = Character(key, scan, state, layout);
            state[0x10] = 0x80;
            string shifted = Character(key, scan, state, layout);
            if (shifted.Length == 1 && char.IsDigit(shifted[0]))
                return shifted;
            return plain.Length == 1 && plain != "\u00B5" && plain.ToUpperInvariant().Length == 1 ? shifted.Length == 1 && char.IsLetter(plain[0]) && char.IsLetter(shifted[0]) ? shifted : plain.ToUpperInvariant() : plain;
        }

        private static string Character(uint key, uint scan, byte[] state, IntPtr layout)
        {
            StringBuilder text = new StringBuilder(8);
            // Flag 4: the keyboard state of the app stays as it is (dead keys).
            int length = ToUnicodeEx(key, scan, state, text, text.Capacity, 4, layout);
            string value = length == 0 || text.Length == 0 ? string.Empty : text.ToString(0, 1);
            return value.Length == 1 && (char.IsControl(value[0]) || char.IsWhiteSpace(value[0])) ? string.Empty : value;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetKeyboardLayout(uint thread);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern uint MapVirtualKeyEx(uint code, uint type, IntPtr layout);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int ToUnicodeEx(uint key, uint scan, byte[] state, [Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder text, int size, uint flags, IntPtr layout);

        // ---- the file ----

        private static Dictionary<string, object> LoadData()
        {
            using (Stream stream = typeof(KeyboardBoards).Assembly.GetManifestResourceStream("JoyPro.Keyboards.json"))
            using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                return Map(MiniJson.Parse(reader.ReadToEnd()));
        }

        private static Dictionary<string, string> BuildSpellings()
        {
            Dictionary<string, string> ids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, object> block in Map(Data["blocks"]))
                foreach (string key in Map(block.Value).Keys)
                    ids[key] = key;
            return ids;
        }

        private static Dictionary<string, object> Map(object value)
        {
            return (Dictionary<string, object>)value;
        }

        private static List<object> List(object value)
        {
            return (List<object>)value;
        }

        private static List<double> Numbers(object value)
        {
            return List(value).Select(Convert.ToDouble).ToList();
        }

        private static Dictionary<string, string> Texts(object value)
        {
            return Map(value).ToDictionary(p => p.Key, p => (string)p.Value, StringComparer.OrdinalIgnoreCase);
        }
    }
}
