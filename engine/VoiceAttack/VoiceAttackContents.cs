using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace JoyPro.Engine
{
    // One command of a VoiceAttack profile, as far as JoyPro uses it.
    internal sealed class VoiceAttackCommand
    {
        public string Profile = string.Empty;
        public Guid Id;
        // The same bytes read the other way round (the database does not say which order it has).
        public Guid OtherId;
        public string Phrase = string.Empty;
        public string Description = string.Empty;
        public string Category = string.Empty;
        public bool Enabled = true;
        public bool Spoken = true;
        public bool ButtonOn;
        // Joystick from 1, button from 0; none: joystick 0.
        public int Joystick;
        public int Button;
        public int Joystick2;
        public int Button2;
        public bool OnRelease;
        public List<VoiceAttackStep> Steps = new List<VoiceAttackStep>();

        // The one key press the command is made of, or null when it does anything else.
        public VoiceAttackStep OnlyKeyPress()
        {
            return Steps.Count == 1 && Steps[0].IsKeyPress && Steps[0].Keys.Count > 0 ? Steps[0] : null;
        }
    }

    internal sealed class VoiceAttackStep
    {
        public const int PressKey = 0;
        public int Kind = -1;
        public double Seconds;
        // Windows virtual key codes, in the order they are pressed.
        public List<int> Keys = new List<int>();

        public bool IsKeyPress { get { return Kind == PressKey; } }
    }

    // The commands of a VoiceAttack profile file or database (docs/voice-commands.md "File format"):
    //   - .vap as XML ("VoiceAttack Profile Expanded as XML"), root element Profile;
    //   - .vap as VoiceAttack saves it by default: raw deflate of the same object the database holds;
    //   - VoiceAttack.dat, the database.
    // Only read. External entities and document types are refused, sizes are capped, every offset is checked.
    internal sealed class VoiceAttackContents
    {
        private const int MaxCommands = 200000;
        private const int MaxSteps = 1000000;
        public string File = string.Empty;
        public bool IsDatabase;
        public List<string> Profiles = new List<string>();
        public List<VoiceAttackCommand> Commands = new List<VoiceAttackCommand>();
        public int UnreadProfiles;

        public static VoiceAttackContents Read(string path)
        {
            return VoiceAttackFile.Contents(path);
        }

        internal static bool LooksLikeXml(byte[] bytes)
        {
            int at = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
            if (bytes.Length >= 4 && (bytes[0] == 0xFF && bytes[1] == 0xFE && bytes[2] == (byte)'<' || bytes[0] == 0xFE && bytes[1] == 0xFF && bytes[3] == (byte)'<'))
                return true;
            while (at < bytes.Length && (bytes[at] == ' ' || bytes[at] == '\t' || bytes[at] == '\r' || bytes[at] == '\n'))
                at++;
            return at < bytes.Length && bytes[at] == (byte)'<';
        }

        internal static XmlReaderSettings XmlSettings()
        {
            return new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersFromEntities = 1024, IgnoreComments = true, IgnoreProcessingInstructions = true, CloseInput = false };
        }

        internal void ReadXml(byte[] bytes)
        {
            try
            {
                using (MemoryStream stream = new MemoryStream(bytes, false))
                using (XmlReader reader = XmlReader.Create(stream, XmlSettings()))
                {
                    reader.MoveToContent();
                    if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "Profile")
                        throw new FormatException("it is no VoiceAttack profile");
                    string name = string.Empty;
                    if (!reader.IsEmptyElement)
                    {
                        reader.Read();
                        while (!reader.EOF && !(reader.Depth == 0 && reader.NodeType == XmlNodeType.EndElement))
                        {
                            if (reader.Depth == 1 && reader.NodeType == XmlNodeType.Element && reader.LocalName == "Name")
                                name = reader.ReadElementContentAsString();
                            else if (reader.Depth == 1 && reader.NodeType == XmlNodeType.Element && reader.LocalName == "Commands")
                                reader.Read();
                            else if (reader.Depth == 2 && reader.NodeType == XmlNodeType.Element && reader.LocalName == "Command")
                                Commands.Add(FromXml(reader));
                            else if (reader.Depth >= 1 && reader.NodeType == XmlNodeType.Element)
                                reader.Skip();
                            else
                                reader.Read();
                            if (Commands.Count > MaxCommands)
                                throw new FormatException("it has too many commands");
                        }
                    }
                    Profiles.Add(name);
                    foreach (VoiceAttackCommand command in Commands)
                        command.Profile = name;
                }
            }
            catch (Exception ex) when (ex is XmlException || ex is InvalidOperationException || ex is DecoderFallbackException)
            {
                throw new FormatException("the text of the file is damaged (" + ex.Message + ")");
            }
        }

        // Reads one Command element and leaves the reader behind it. Fields by name, a missing one keeps its default.
        private static VoiceAttackCommand FromXml(XmlReader reader)
        {
            VoiceAttackCommand command = new VoiceAttackCommand();
            Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.Ordinal);
            if (reader.IsEmptyElement)
            {
                reader.Read();
                return command;
            }
            int depth = reader.Depth;
            VoiceAttackStep step = null;
            Dictionary<string, string> stepValues = null;
            reader.Read();
            while (!reader.EOF && !(reader.Depth == depth && reader.NodeType == XmlNodeType.EndElement))
            {
                int level = reader.Depth - depth;
                if (reader.NodeType == XmlNodeType.Element)
                {
                    if (level == 1 && reader.LocalName == "ActionSequence" || level == 3 && reader.LocalName == "KeyCodes")
                    {
                        reader.Read();
                        continue;
                    }
                    if (level == 2 && reader.LocalName == "CommandAction")
                    {
                        FinishStep(step, stepValues);
                        step = new VoiceAttackStep();
                        stepValues = new Dictionary<string, string>(StringComparer.Ordinal);
                        command.Steps.Add(step);
                        if (command.Steps.Count > MaxSteps)
                            throw new FormatException("a command has too many steps");
                        reader.Read();
                        continue;
                    }
                    if (level == 4 && step != null && reader.LocalName == "unsignedShort")
                    {
                        int key;
                        if (!int.TryParse(reader.ReadElementContentAsString().Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out key) || key > 65535 || step.Keys.Count >= 256)
                            throw new FormatException("a key press has no usable key");
                        step.Keys.Add(key);
                        continue;
                    }
                    if (level == 1 || level == 3 && step != null && (reader.LocalName == "ActionType" || reader.LocalName == "Duration" || reader.LocalName == "Context"))
                    {
                        string field = reader.LocalName;
                        bool nil = string.Equals(reader.GetAttribute("nil", "http://www.w3.org/2001/XMLSchema-instance"), "true", StringComparison.Ordinal);
                        // A field with elements inside is none JoyPro uses.
                        string value = LeafText(reader);
                        if (value != null && !nil)
                            (level == 1 ? values : stepValues)[field] = value;
                        continue;
                    }
                    reader.Skip();
                    continue;
                }
                reader.Read();
            }
            FinishStep(step, stepValues);
            reader.Read();

            Guid.TryParse(Of(values, "Id"), out command.Id);
            command.OtherId = command.Id;
            command.Phrase = Of(values, "CommandString");
            command.Description = Of(values, "Description");
            command.Category = Of(values, "Category");
            command.Enabled = Flag(values, "Enabled", true);
            command.Spoken = Flag(values, "UseSpokenPhrase", true);
            command.ButtonOn = Flag(values, "UseJoystick", false);
            command.Joystick = Number(values, "joystickNumber", 0);
            command.Button = Number(values, "joystickButton", -1);
            command.Joystick2 = Number(values, "joystickNumber2", 0);
            command.Button2 = Number(values, "joystickButton2", -1);
            command.OnRelease = Flag(values, "joystickUp", false);
            return command;
        }

        private static string LeafText(XmlReader reader)
        {
            if (reader.IsEmptyElement)
            {
                reader.Read();
                return string.Empty;
            }
            int depth = reader.Depth;
            bool leaf = true;
            StringBuilder text = new StringBuilder();
            reader.Read();
            while (!reader.EOF && !(reader.Depth == depth && reader.NodeType == XmlNodeType.EndElement))
            {
                if (reader.NodeType == XmlNodeType.Element)
                    leaf = false;
                else if (reader.NodeType == XmlNodeType.Text || reader.NodeType == XmlNodeType.CDATA || reader.NodeType == XmlNodeType.SignificantWhitespace || reader.NodeType == XmlNodeType.Whitespace)
                    text.Append(reader.Value);
                reader.Read();
            }
            reader.Read();
            return leaf ? text.ToString() : null;
        }

        private static void FinishStep(VoiceAttackStep step, Dictionary<string, string> values)
        {
            if (step == null)
                return;
            double seconds;
            if (double.TryParse(Of(values, "Duration"), NumberStyles.Float, CultureInfo.InvariantCulture, out seconds) && !double.IsNaN(seconds) && !double.IsInfinity(seconds))
                step.Seconds = seconds;
            // (a key press by a variable has its name in Context and no key)
            step.Kind = Of(values, "ActionType") == "PressKey" && Of(values, "Context").Length == 0 ? VoiceAttackStep.PressKey : -1;
        }

        private static string Of(Dictionary<string, string> values, string name)
        {
            string value;
            return values != null && values.TryGetValue(name, out value) ? value : string.Empty;
        }

        private static bool Flag(Dictionary<string, string> values, string name, bool missing)
        {
            string value = Of(values, name).Trim();
            return value.Length == 0 ? missing : value == "true" || value == "1";
        }

        private static int Number(Dictionary<string, string> values, string name, int missing)
        {
            int value;
            return int.TryParse(Of(values, name).Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value) ? value : missing;
        }
    }

    // The commands of the database and of a packed .vap (the same object), and a copy of them with moved buttons.
    internal sealed partial class VoiceAttackFile
    {
        internal static VoiceAttackContents Contents(string path)
        {
            byte[] bytes = Bytes(path, 2);
            VoiceAttackContents contents = new VoiceAttackContents { File = path };
            if (IsDatabase(bytes))
            {
                contents.IsDatabase = true;
                string problem;
                EachProfile(bytes, raw => AddContents(raw, contents), out contents.UnreadProfiles, out problem);
                if (contents.Profiles.Count == 0)
                    throw new FormatException(contents.UnreadProfiles > 0 ? "its profiles have another layout (" + problem + ")" : "it has no profile");
            }
            else if (VoiceAttackContents.LooksLikeXml(bytes))
                contents.ReadXml(bytes);
            else
                AddContents(UnpackFile(bytes), contents);
            return contents;
        }

        private static bool IsDatabase(byte[] bytes)
        {
            return bytes.Length >= PageSize && HasAt(bytes, 32, Magic);
        }

        private static byte[] UnpackFile(byte[] bytes)
        {
            try
            {
                return Unpack(bytes);
            }
            catch (InvalidDataException)
            {
                throw new FormatException("it is no VoiceAttack profile");
            }
        }

        private static void AddContents(byte[] raw, VoiceAttackContents contents)
        {
            Record profile = new Record(raw, 0, raw.Length);
            string name = profile.Text(1);
            List<VoiceAttackCommand> found = new List<VoiceAttackCommand>();
            foreach (Record command in Commands(raw, profile))
            {
                int id = command.At(0, 16);
                VoiceAttackCommand item = new VoiceAttackCommand
                {
                    Profile = name,
                    Id = new Guid(raw.Skip(id).Take(16).ToArray()),
                    OtherId = BigEndian(raw, id),
                    Phrase = command.Text(1),
                    Description = command.Text(6),
                    Category = command.Text(7),
                    Enabled = raw[command.At(4, 1)] != 0,
                    // (a flag that may be missing: "has a value", then the value)
                    Spoken = raw[command.At(15, 2)] == 0 || raw[command.At(15, 2) + 1] != 0,
                    ButtonOn = raw[command.At(EnabledField, 1)] != 0,
                    Joystick = Int(raw, command.At(FirstField, 4)),
                    Button = Int(raw, command.At(FirstField + 1, 4)),
                    Joystick2 = Int(raw, command.At(FirstField + 2, 4)),
                    Button2 = Int(raw, command.At(FirstField + 3, 4)),
                    OnRelease = raw[command.At(ReleaseField, 1)] != 0
                };
                int at = command.At(2, 4), steps = Int(raw, at);
                at += 4;
                if (steps < -1 || steps > (command.End - at) / 8)
                    throw new FormatException("the number of steps is wrong");
                for (int i = 0; i < steps; i++)
                {
                    Record action = new Record(raw, at, command.End);
                    at = action.End;
                    VoiceAttackStep step = new VoiceAttackStep { Kind = Int(raw, action.At(1, 4)), Seconds = BitConverter.ToDouble(raw, action.At(2, 8)) };
                    int keys = action.At(4, 4), count = Int(raw, keys);
                    if (count < -1 || count > (action.End - keys - 4) / 2)
                        throw new FormatException("a key press is broken");
                    for (int k = 0; k < count; k++)
                        step.Keys.Add(BitConverter.ToUInt16(raw, keys + 4 + k * 2));
                    if (step.Kind == VoiceAttackStep.PressKey && action.Text(5).Length > 0)
                        step.Kind = -1;
                    item.Steps.Add(step);
                }
                found.Add(item);
            }
            contents.Profiles.Add(name);
            contents.Commands.AddRange(found);
        }

        private static Guid BigEndian(byte[] raw, int at)
        {
            byte[] b = raw.Skip(at).Take(16).ToArray();
            Array.Reverse(b, 0, 4);
            Array.Reverse(b, 4, 2);
            Array.Reverse(b, 6, 2);
            return new Guid(b);
        }

        private static IEnumerable<Record> Commands(byte[] raw, Record profile)
        {
            int at = profile.At(2, 4), count = Int(raw, at);
            at += 4;
            if (count < 0 || count > (profile.End - at) / 8)
                throw new FormatException("the number of commands is wrong");
            for (int i = 0; i < count; i++)
            {
                Record command = new Record(raw, at, profile.End);
                at = command.End;
                yield return command;
            }
        }

        // ---- moving a button: a .vap with the changed commands only, everything else in them byte for byte as it was ----

        internal sealed class MovedFile
        {
            public string Profile = string.Empty;
            public byte[] Bytes;
            public List<string> Commands = new List<string>();
        }

        // move: (joystick from 1, button from 0) -> the new pair, or null to leave it. One file per profile that has one.
        internal static List<MovedFile> MoveButtons(string path, Func<int, int, Tuple<int, int>> move)
        {
            byte[] bytes = Bytes(path, 2);
            List<MovedFile> files = new List<MovedFile>();
            if (IsDatabase(bytes))
            {
                int unread;
                string problem;
                EachProfile(bytes, raw => AddMoved(raw, move, files), out unread, out problem);
                if (unread > 0 && files.Count == 0)
                    throw new FormatException("its profiles have another layout (" + problem + ")");
            }
            else if (VoiceAttackContents.LooksLikeXml(bytes))
                AddMovedXml(bytes, move, files);
            else
                AddMoved(UnpackFile(bytes), move, files);
            return files;
        }

        private static void AddMoved(byte[] raw, Func<int, int, Tuple<int, int>> move, List<MovedFile> files)
        {
            Record profile = new Record(raw, 0, raw.Length);
            byte[] copy = (byte[])raw.Clone();
            MovedFile file = new MovedFile { Profile = profile.Text(1) };
            MemoryStream kept = new MemoryStream();
            int listAt = profile.At(2, 4), listEnd = listAt + 4;
            foreach (Record command in Commands(raw, profile))
            {
                listEnd = command.End;
                if (raw[command.At(EnabledField, 1)] == 0)
                    continue;
                bool changed = false;
                for (int pair = 0; pair < 2; pair++)
                {
                    int joystickAt = command.At(FirstField + pair * 2, 4), buttonAt = command.At(FirstField + 1 + pair * 2, 4);
                    int joystick = Int(raw, joystickAt), button = Int(raw, buttonAt);
                    Tuple<int, int> target = joystick >= 1 && button >= 0 ? move(joystick, button) : null;
                    if (target == null)
                        continue;
                    BitConverter.GetBytes(target.Item1).CopyTo(copy, joystickAt);
                    BitConverter.GetBytes(target.Item2).CopyTo(copy, buttonAt);
                    changed = true;
                }
                if (!changed)
                    continue;
                kept.Write(copy, command.Start, command.End - command.Start);
                file.Commands.Add(command.Text(1));
            }
            if (file.Commands.Count == 0)
                return;
            // The profile with a shorter list: the fields behind the list move forward.
            byte[] list = kept.ToArray();
            int less = listEnd - listAt - 4 - list.Length;
            byte[] result = new byte[raw.Length - less];
            Array.Copy(raw, 0, result, 0, listAt);
            BitConverter.GetBytes(file.Commands.Count).CopyTo(result, listAt);
            list.CopyTo(result, listAt + 4);
            Array.Copy(raw, listEnd, result, listAt + 4 + list.Length, raw.Length - listEnd);
            BitConverter.GetBytes(profile.End - less).CopyTo(result, 0);
            int last = Int(raw, 4);
            for (int field = 0; field <= last; field++)
            {
                int offset = Int(raw, 8 + field * 4);
                if (offset >= listEnd)
                    BitConverter.GetBytes(offset - less).CopyTo(result, 8 + field * 4);
            }
            using (MemoryStream packed = new MemoryStream())
            {
                using (DeflateStream deflate = new DeflateStream(packed, CompressionLevel.Optimal, true))
                    deflate.Write(result, 0, result.Length);
                file.Bytes = packed.ToArray();
            }
            files.Add(file);
        }

        private static void AddMovedXml(byte[] bytes, Func<int, int, Tuple<int, int>> move, List<MovedFile> files)
        {
            // (the same checks as reading: a damaged file ends here)
            new VoiceAttackContents().ReadXml(bytes);
            XDocument document;
            using (MemoryStream stream = new MemoryStream(bytes, false))
            using (XmlReader reader = XmlReader.Create(stream, VoiceAttackContents.XmlSettings()))
                document = XDocument.Load(reader, LoadOptions.PreserveWhitespace);
            XElement commands = document.Root.Element("Commands");
            MovedFile file = new MovedFile { Profile = (string)document.Root.Element("Name") ?? string.Empty };
            foreach (XElement command in commands == null ? new List<XElement>() : commands.Elements("Command").ToList())
            {
                bool changed = false;
                for (int pair = 0; pair < 2 && Value(command, "UseJoystick").Trim() == "true"; pair++)
                {
                    string suffix = pair == 0 ? string.Empty : "2";
                    int joystick, button;
                    if (!int.TryParse(Value(command, "joystickNumber" + suffix), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out joystick) ||
                        !int.TryParse(Value(command, "joystickButton" + suffix), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out button) || joystick < 1 || button < 0)
                        continue;
                    Tuple<int, int> target = move(joystick, button);
                    if (target == null)
                        continue;
                    command.Element("joystickNumber" + suffix).Value = target.Item1.ToString(CultureInfo.InvariantCulture);
                    command.Element("joystickButton" + suffix).Value = target.Item2.ToString(CultureInfo.InvariantCulture);
                    changed = true;
                }
                if (changed)
                    file.Commands.Add(Value(command, "CommandString"));
                else
                    command.Remove();
            }
            if (file.Commands.Count == 0)
                return;
            using (MemoryStream output = new MemoryStream())
            {
                using (XmlWriter writer = XmlWriter.Create(output, new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = false, CheckCharacters = true }))
                    document.Save(writer);
                file.Bytes = output.ToArray();
            }
            files.Add(file);
        }

        private static string Value(XElement command, string name)
        {
            XElement element = command.Element(name);
            return element == null ? string.Empty : element.Value;
        }
    }
}
