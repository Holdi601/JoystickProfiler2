using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace JoyPro.Engine.Games
{
    // OpenKneeboard's DirectInput.json, read with the position of every value and changed in its text: only the bindings
    // that change are cut out or added, every other character stays as OpenKneeboard wrote it (unknown members, numbers,
    // order, layout). docs/games/openkneeboard.md "The file".
    internal sealed class OpenKneeboardDocument
    {
        // ---- values with their place in the text ----

        internal enum NodeKind { Object, Array, String, Number, Word }

        internal sealed class Node
        {
            public NodeKind Kind;
            public int Start;
            // Behind the value's last character.
            public int End;
            public string Text = string.Empty;
            public List<KeyValuePair<string, Node>> Members;
            public List<Node> Items;

            // A name given twice: the last one counts, as in the program's JSON reader. The program also takes the name with
            // a small first letter when there is none with the capital one (very old files).
            public Node Get(string name)
            {
                return Exact(name) ?? Exact(char.ToLowerInvariant(name.Length == 0 ? ' ' : name[0]) + (name.Length == 0 ? string.Empty : name.Substring(1)));
            }

            private Node Exact(string name)
            {
                return Members == null ? null : Members.Where(m => string.Equals(m.Key, name, StringComparison.Ordinal)).Select(m => m.Value).LastOrDefault();
            }

            public string String(string name)
            {
                Node node = Get(name);
                return node != null && node.Kind == NodeKind.String ? node.Text : string.Empty;
            }
        }

        internal sealed class Binding
        {
            public Node Node;
            // The action as the file spells it; Buttons null when they are not a list of whole numbers.
            public string Action = string.Empty;
            public List<ulong> Buttons;
            public bool Removed;
        }

        internal sealed class Device
        {
            public Guid Guid;
            public Node Node;
            public Node BindingsNode;
            public string Name = string.Empty;
            public string Kind = string.Empty;
            public List<Binding> Bindings = new List<Binding>();
            public List<KeyValuePair<string, List<ulong>>> Added = new List<KeyValuePair<string, List<ulong>>>();

            // A controller (also an entry that does not say its kind); keyboards and mice are not JoyPro's.
            public bool IsController
            {
                get { return Kind.Length == 0 || string.Equals(Kind, "GameController", StringComparison.OrdinalIgnoreCase); }
            }

            public bool Changed
            {
                get { return Added.Count > 0 || Bindings.Any(b => b.Removed); }
            }
        }

        // Deeper than any file of the program; a file made to be deeper is refused instead of ending the engine.
        private const int MaxDepth = 64;
        // OpenKneeboard's own file is some kilobytes.
        private const long MaxBytes = 16 * 1024 * 1024;

        private readonly string text;
        private readonly bool bom;
        private readonly Node root;
        private readonly Node devicesNode;
        private readonly string newLine;
        private readonly string unit;

        public List<Device> Devices { get; private set; }

        private OpenKneeboardDocument(string text, bool bom)
        {
            this.text = text;
            this.bom = bom;
            Devices = new List<Device>();
            int position = 0;
            root = Parse(text, ref position, 0);
            Skip(text, ref position);
            if (position != text.Length)
                throw new FormatException("unexpected text after the end");
            if (root.Kind != NodeKind.Object)
                throw new FormatException("it is no JSON object");
            newLine = text.IndexOf('\n') < 0 ? string.Empty : text.Contains("\r\n") ? "\r\n" : "\n";
            unit = IndentUnit(text);
            devicesNode = root.Get("Devices");
            if (devicesNode == null)
                return;
            if (devicesNode.Kind != NodeKind.Object)
                throw new FormatException("its \"Devices\" are no JSON object");
            foreach (IGrouping<string, KeyValuePair<string, Node>> entry in devicesNode.Members.GroupBy(m => m.Key, StringComparer.Ordinal))
            {
                Node node = entry.Last().Value;
                Guid guid;
                if (!Guid.TryParse(entry.Key, out guid) || node.Kind != NodeKind.Object)
                    continue;
                Device device = new Device { Guid = guid, Node = node, Name = node.String("Name"), Kind = node.String("Kind"), BindingsNode = node.Get("ButtonBindings") };
                if (device.BindingsNode != null && device.BindingsNode.Kind != NodeKind.Array)
                    throw new FormatException("the \"ButtonBindings\" of a device are no list");
                if (device.BindingsNode != null)
                    device.Bindings.AddRange(device.BindingsNode.Items.Select(ReadBinding));
                // One controller under two spellings of its id: the program looks for its own (lower case, in braces).
                int twin = Devices.FindIndex(d => d.Guid == guid);
                if (twin < 0)
                    Devices.Add(device);
                else if (entry.Key == KeyOf(guid))
                    Devices[twin] = device;
            }
        }

        // A device id as the program writes it.
        internal static string KeyOf(Guid guid)
        {
            return guid.ToString("B").ToLowerInvariant();
        }

        // The file has a device list of its own (a profile without one uses the default profile's).
        public bool HasDevices
        {
            get { return devicesNode != null; }
        }

        // This file with the device list of another one, for a profile that used the default profile's buttons until now: the
        // program takes a list of the profile's own instead of the default one, never both.
        public OpenKneeboardDocument WithDevicesOf(OpenKneeboardDocument parent)
        {
            if (parent.devicesNode == null)
                return this;
            string list = "\"Devices\": " + parent.text.Substring(parent.devicesNode.Start, parent.devicesNode.End - parent.devicesNode.Start);
            Edit edit = NewMember(root, 1, list);
            return new OpenKneeboardDocument(new StringBuilder(text).Remove(edit.Start, edit.End - edit.Start).Insert(edit.Start, edit.Text).ToString(), bom);
        }

        // A JSON file of the program that JoyPro only reads (Profiles.json).
        public static bool TryParse(string path, out Node node)
        {
            node = null;
            try
            {
                if (new FileInfo(path).Length > MaxBytes)
                    return false;
                string content = File.ReadAllText(path, new UTF8Encoding(false, true));
                int position = 0;
                node = Parse(content, ref position, 0);
                Skip(content, ref position);
                return position == content.Length && node.Kind == NodeKind.Object;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is FormatException || ex is ArgumentException)
            {
                JoyPro.Logging.JoyProLog.Warn("Games", "OpenKneeboard's " + Path.GetFileName(path) + " was not read: " + ex.Message);
                return false;
            }
        }

        private static Binding ReadBinding(Node node)
        {
            Binding binding = new Binding { Node = node };
            if (node.Kind != NodeKind.Object)
                return binding;
            binding.Action = node.String("Action");
            Node buttons = node.Get("Buttons");
            if (buttons == null || buttons.Kind != NodeKind.Array)
                return binding;
            List<ulong> values = new List<ulong>();
            foreach (Node item in buttons.Items)
            {
                ulong value;
                if (item.Kind != NodeKind.Number || !ulong.TryParse(item.Text, NumberStyles.None, CultureInfo.InvariantCulture, out value))
                    return binding;
                if (!values.Contains(value))
                    values.Add(value);
            }
            binding.Buttons = values;
            return binding;
        }

        // ---- reading and writing the file ----

        // bytes: what was read, to see before writing whether the program changed the file meanwhile.
        public static bool TryLoad(string path, List<string> errors, out OpenKneeboardDocument document, out byte[] bytes)
        {
            document = null;
            bytes = null;
            try
            {
                if (new FileInfo(path).Length > MaxBytes)
                {
                    errors.Add("OpenKneeboard's button file is far too big to be one; nothing was read or changed: " + path);
                    return false;
                }
                bytes = File.ReadAllBytes(path);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                errors.Add("OpenKneeboard's button file could not be read (" + path + "): " + WriteProblems.Text(ex));
                return false;
            }
            try
            {
                bool bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
                string text = new UTF8Encoding(false, true).GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));
                document = new OpenKneeboardDocument(text, bom);
                return true;
            }
            catch (Exception ex) when (ex is FormatException || ex is ArgumentException)
            {
                errors.Add("OpenKneeboard's button file is damaged (" + ex.Message + "). JoyPro does not change it: " + path);
                return false;
            }
        }

        // A profile without a button file (it has none while nothing differs from the default one), laid out as the program
        // writes its files.
        public static OpenKneeboardDocument Empty()
        {
            return new OpenKneeboardDocument("{\r\n}\r\n", false);
        }

        public Device Find(Guid guid)
        {
            return Devices.FirstOrDefault(d => d.Guid == guid);
        }

        public Device Add(Guid guid, string name)
        {
            Device device = new Device { Guid = guid, Name = name ?? string.Empty, Kind = "GameController" };
            Devices.Add(device);
            return device;
        }

        public bool Changed
        {
            get { return Devices.Any(d => d.Changed); }
        }

        public byte[] ToBytes()
        {
            byte[] content = new UTF8Encoding(false).GetBytes(Render());
            return bom ? new byte[] { 0xEF, 0xBB, 0xBF }.Concat(content).ToArray() : content;
        }

        private sealed class Edit
        {
            public int Start;
            public int End;
            public string Text;
        }

        internal string Render()
        {
            List<Edit> edits = new List<Edit>();
            foreach (Device device in Devices.Where(d => d.Node != null && d.Changed))
            {
                if (device.BindingsNode == null)
                {
                    int depth = Depth(device.Node) + 1;
                    edits.Add(NewMember(device.Node, depth, "\"ButtonBindings\": " + BindingList(device, depth)));
                    continue;
                }
                edits.Add(new Edit { Start = device.BindingsNode.Start, End = device.BindingsNode.End, Text = BindingList(device, Depth(device.BindingsNode)) });
            }
            List<Device> added = Devices.Where(d => d.Node == null && d.Added.Count > 0).ToList();
            if (added.Count > 0)
            {
                int depth = devicesNode != null ? Depth(devicesNode) + 1 : 2;
                string members = string.Join("," + Break(depth), added.Select(d => DeviceMember(d, depth)));
                if (devicesNode != null)
                    edits.Add(NewMember(devicesNode, depth, members));
                else
                    edits.Add(NewMember(root, 1, "\"Devices\": {" + Break(2) + members + Break(1) + "}"));
            }
            StringBuilder sb = new StringBuilder(text);
            foreach (Edit edit in edits.OrderByDescending(e => e.Start))
                sb.Remove(edit.Start, edit.End - edit.Start).Insert(edit.Start, edit.Text);
            return sb.ToString();
        }

        // A member behind the last one of an object (or the first of an empty one).
        private Edit NewMember(Node owner, int depth, string member)
        {
            if (owner.Members.Count > 0)
            {
                int at = owner.Members.Max(m => m.Value.End);
                return new Edit { Start = at, End = at, Text = "," + Break(depth) + member };
            }
            return new Edit { Start = owner.Start + 1, End = owner.End - 1, Text = Break(depth) + member + Break(depth - 1) };
        }

        private string DeviceMember(Device device, int depth)
        {
            string id = Quote(KeyOf(device.Guid));
            return id + ": {" + Break(depth + 1) + "\"ButtonBindings\": " + BindingList(device, depth + 1) + "," +
                   Break(depth + 1) + "\"ID\": " + id + "," + Break(depth + 1) + "\"Kind\": \"GameController\"," +
                   Break(depth + 1) + "\"Name\": " + Quote(device.Name) + Break(depth) + "}";
        }

        // The device's list: the bindings that stay with their own text, then the new ones.
        private string BindingList(Device device, int depth)
        {
            List<string> items = device.Bindings.Where(b => !b.Removed).Select(b => text.Substring(b.Node.Start, b.Node.End - b.Node.Start)).ToList();
            foreach (KeyValuePair<string, List<ulong>> add in device.Added)
            {
                items.Add("{" + Break(depth + 2) + "\"Action\": " + Quote(add.Key) + "," + Break(depth + 2) + "\"Buttons\": [" + Break(depth + 3) +
                          string.Join("," + Break(depth + 3), add.Value.Select(b => b.ToString(CultureInfo.InvariantCulture))) +
                          Break(depth + 2) + "]" + Break(depth + 1) + "}");
            }
            return items.Count == 0 ? "[]" : "[" + Break(depth + 1) + string.Join("," + Break(depth + 1), items) + Break(depth) + "]";
        }

        private string Break(int depth)
        {
            return newLine.Length == 0 ? string.Empty : newLine + string.Concat(Enumerable.Repeat(unit, Math.Max(0, depth)));
        }

        // How deep the line a value starts on is indented.
        private int Depth(Node node)
        {
            if (newLine.Length == 0)
                return 0;
            int line = text.LastIndexOf('\n', Math.Max(0, node.Start - 1)) + 1;
            int end = line;
            while (end < text.Length && (text[end] == ' ' || text[end] == '\t'))
                end++;
            return (end - line) / Math.Max(1, unit.Length);
        }

        private static string IndentUnit(string text)
        {
            foreach (string line in text.Split('\n').Skip(1))
            {
                string indent = line.Substring(0, line.Length - line.TrimStart(' ', '\t').Length);
                if (indent.Length > 0 && line.Trim().Length > 0)
                    return indent;
            }
            return "  ";
        }

        internal static string Quote(string value)
        {
            StringBuilder sb = new StringBuilder("\"");
            foreach (char c in value ?? string.Empty)
            {
                if (c == '"' || c == '\\')
                    sb.Append('\\').Append(c);
                else if (c < 0x20)
                    sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                else
                    sb.Append(c);
            }
            return sb.Append('"').ToString();
        }

        // ---- the parser ----

        private static void Skip(string text, ref int position)
        {
            while (position < text.Length && (text[position] == ' ' || text[position] == '\t' || text[position] == '\r' || text[position] == '\n'))
                position++;
        }

        private static FormatException Unexpected(int position)
        {
            return new FormatException("not valid JSON at character " + (position + 1).ToString(CultureInfo.InvariantCulture));
        }

        private static void Expect(string text, ref int position, char wanted)
        {
            if (position >= text.Length || text[position] != wanted)
                throw Unexpected(position);
            position++;
        }

        private static Node Parse(string text, ref int position, int depth)
        {
            if (depth > MaxDepth)
                throw new FormatException("nested too deep");
            Skip(text, ref position);
            if (position >= text.Length)
                throw Unexpected(position);
            Node node = new Node { Start = position };
            char first = text[position];
            if (first == '{')
            {
                node.Kind = NodeKind.Object;
                node.Members = new List<KeyValuePair<string, Node>>();
                position++;
                Skip(text, ref position);
                bool more = position < text.Length && text[position] != '}';
                while (more)
                {
                    Skip(text, ref position);
                    string name = ParseString(text, ref position);
                    Skip(text, ref position);
                    Expect(text, ref position, ':');
                    node.Members.Add(new KeyValuePair<string, Node>(name, Parse(text, ref position, depth + 1)));
                    Skip(text, ref position);
                    more = position < text.Length && text[position] == ',';
                    if (more)
                        position++;
                }
                Expect(text, ref position, '}');
            }
            else if (first == '[')
            {
                node.Kind = NodeKind.Array;
                node.Items = new List<Node>();
                position++;
                Skip(text, ref position);
                bool more = position < text.Length && text[position] != ']';
                while (more)
                {
                    node.Items.Add(Parse(text, ref position, depth + 1));
                    Skip(text, ref position);
                    more = position < text.Length && text[position] == ',';
                    if (more)
                        position++;
                }
                Expect(text, ref position, ']');
            }
            else if (first == '"')
            {
                node.Kind = NodeKind.String;
                node.Text = ParseString(text, ref position);
            }
            else
            {
                while (position < text.Length && (char.IsLetterOrDigit(text[position]) || text[position] == '-' || text[position] == '+' || text[position] == '.'))
                    position++;
                node.Text = text.Substring(node.Start, position - node.Start);
                double number;
                if (node.Text == "true" || node.Text == "false" || node.Text == "null")
                    node.Kind = NodeKind.Word;
                else if (node.Text.Length > 0 && (node.Text[0] == '-' || (node.Text[0] >= '0' && node.Text[0] <= '9')) &&
                         double.TryParse(node.Text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out number))
                    node.Kind = NodeKind.Number;
                else
                    throw Unexpected(node.Start);
            }
            node.End = position;
            return node;
        }

        private static string ParseString(string text, ref int position)
        {
            Expect(text, ref position, '"');
            StringBuilder sb = new StringBuilder();
            while (true)
            {
                if (position >= text.Length || text[position] < 0x20)
                    throw Unexpected(position);
                char c = text[position++];
                if (c == '"')
                    return sb.ToString();
                if (c != '\\')
                {
                    sb.Append(c);
                    continue;
                }
                if (position >= text.Length)
                    throw Unexpected(position);
                char escape = text[position++];
                int known = "\"\\/bfnrt".IndexOf(escape);
                if (known >= 0)
                {
                    sb.Append("\"\\/\b\f\n\r\t"[known]);
                    continue;
                }
                int code;
                if (escape != 'u' || position + 4 > text.Length ||
                    !int.TryParse(text.Substring(position, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out code))
                    throw Unexpected(position - 1);
                sb.Append((char)code);
                position += 4;
            }
        }
    }
}
