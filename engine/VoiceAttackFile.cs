using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml;

namespace JoyPro.Engine
{
    // VoiceAttack's command database (VoiceAttack.dat), only read, only the joystick buttons of its commands
    // (docs/reserved-inputs.md "VoiceAttack"). The layout is not documented by the program; it was worked out from files
    // written by it and checked with version 2.2:
    //   - a LiteDB 5 file: pages of 8192 bytes, data pages (type 4) with blocks, a document's blocks linked by page and
    //     index; a profile's document has a binary member "Data";
    //   - "Data" is raw deflate, unpacked a ZeroFormatter object: size, last field index, the fields' offsets, values;
    //   - profile: [1] name, [2] commands; command: [1] name, [24] "when I press button" is on, [25] joystick from 1 and
    //     [26] button from 0, [27] and [28] the same for a second button pressed together with it, [29] on release.
    // Every number is checked against the bytes that are there; anything else is a FormatException.
    internal sealed partial class VoiceAttackFile
    {
        private const int PageSize = 8192;
        private const long MaxFile = 512L * 1024 * 1024;
        private const int MaxUnpacked = 256 * 1024 * 1024;
        internal const int MaxJoysticks = 8;
        private const int MaxButtons = 128;
        private const int EnabledField = 24, FirstField = 25, ReleaseField = 29;
        private static readonly byte[] Magic = Encoding.ASCII.GetBytes("** This is a LiteDB file **");

        internal sealed class Button
        {
            // From 1, as VoiceAttack shows it.
            public int Joystick;
            // From 0.
            public int Index;
        }

        internal sealed class Shortcut
        {
            public string Profile = string.Empty;
            public string Command = string.Empty;
            public List<Button> Buttons = new List<Button>();
        }

        public List<string> Profiles { get; } = new List<string>();
        public List<Shortcut> Shortcuts { get; } = new List<Shortcut>();
        // Commands with a shortcut that is no plain button (a hat, a variable).
        public int Skipped { get; private set; }
        public int UnreadProfiles { get; private set; }

        private VoiceAttackFile()
        {
        }

        // The file as it is now, also while VoiceAttack has it open.
        public static VoiceAttackFile Read(string path)
        {
            return Parse(Bytes(path));
        }

        private static byte[] Bytes(string path, int least = PageSize)
        {
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (stream.Length > MaxFile)
                    throw new FormatException("the file is too big");
                if (stream.Length < least)
                    throw new FormatException("the file is too short");
                byte[] bytes = new byte[stream.Length];
                int read = 0;
                while (read < bytes.Length)
                {
                    int n = stream.Read(bytes, read, bytes.Length - read);
                    if (n <= 0)
                        break;
                    read += n;
                }
                if (read < bytes.Length)
                    throw new FormatException("the file ended early");
                return bytes;
            }
        }

        public static VoiceAttackFile Parse(byte[] bytes)
        {
            VoiceAttackFile result = new VoiceAttackFile();
            int unread;
            string problem;
            EachProfile(bytes, raw => result.AddProfile(raw), out unread, out problem);
            result.UnreadProfiles = unread;
            if (result.Profiles.Count == 0)
                throw new FormatException(result.UnreadProfiles > 0 ? "its profiles have another layout (" + problem + ")" : "it has no profile");
            return result;
        }

        // Every profile of a database, unpacked. A profile take cannot read is counted.
        private static void EachProfile(byte[] bytes, Action<byte[]> take, out int unread, out string problem)
        {
            if (bytes == null || bytes.Length < PageSize || !HasAt(bytes, 32, Magic))
                throw new FormatException("it is no VoiceAttack database");
            unread = 0;
            problem = string.Empty;
            int pages = bytes.Length / PageSize;
            for (int page = 0; page < pages; page++)
            {
                int start = page * PageSize;
                if (bytes[start + 4] != 4 || bytes[start + 30] == 255)
                    continue;
                for (int slot = 0; slot <= bytes[start + 30]; slot++)
                {
                    int at, length;
                    if (!TryBlock(bytes, pages, page, slot, out at, out length) || length < 7 || bytes[at] != 0)
                        continue;
                    byte[] data = BinaryMember(Document(bytes, pages, page, slot), "Data");
                    if (data == null)
                        continue;
                    try
                    {
                        take(Unpack(data));
                    }
                    catch (Exception ex) when (ex is FormatException || ex is InvalidDataException || ex is IOException)
                    {
                        problem = ex.Message;
                        unread++;
                    }
                }
            }
        }

        // ---- LiteDB ----

        private static bool TryBlock(byte[] bytes, int pages, long page, int slot, out int at, out int length)
        {
            at = length = 0;
            if (page < 0 || page >= pages || slot < 0 || slot > 254)
                return false;
            int start = (int)page * PageSize;
            int entry = start + PageSize - (slot + 1) * 4;
            length = BitConverter.ToUInt16(bytes, entry);
            int position = BitConverter.ToUInt16(bytes, entry + 2);
            at = start + position;
            return bytes[start + 4] == 4 && length > 0 && position >= 32 && position + length <= PageSize - (bytes[start + 30] + 1) * 4;
        }

        private static byte[] Document(byte[] bytes, int pages, int page, int slot)
        {
            using (MemoryStream output = new MemoryStream())
            {
                HashSet<long> seen = new HashSet<long>();
                long next = page;
                int index = slot;
                while (next != 0xFFFFFFFF)
                {
                    int at, length;
                    if (!seen.Add(next * 256 + index) || !TryBlock(bytes, pages, next, index, out at, out length) || length < 6)
                        throw new FormatException("a document of the database is broken");
                    output.Write(bytes, at + 6, length - 6);
                    next = BitConverter.ToUInt32(bytes, at + 1);
                    index = bytes[at + 5];
                }
                return output.ToArray();
            }
        }

        // A binary member of a BSON document; null when there is none.
        private static byte[] BinaryMember(byte[] doc, string name)
        {
            if (doc.Length < 5)
                return null;
            long end = Math.Min(doc.Length, (long)Int(doc, 0));
            long at = 4;
            while (at < end && doc[at] != 0)
            {
                byte type = doc[at++];
                long from = at;
                while (at < end && doc[at] != 0)
                    at++;
                if (at >= end)
                    return null;
                string member = Encoding.UTF8.GetString(doc, (int)from, (int)(at - from));
                at++;
                long size;
                switch (type)
                {
                    case 0x01: case 0x09: case 0x12: size = 8; break;
                    case 0x02: size = 4L + Int(doc, at); break;
                    case 0x03: case 0x04: size = Int(doc, at); break;
                    case 0x05: size = 5L + Int(doc, at); break;
                    case 0x07: size = 12; break;
                    case 0x08: size = 1; break;
                    case 0x0A: case 0x7F: case 0xFF: size = 0; break;
                    case 0x10: size = 4; break;
                    case 0x13: size = 16; break;
                    default: return null;
                }
                if (size < 0 || at + size > end || type == 0x05 && size < 5)
                    return null;
                if (type == 0x05 && member == name)
                    return doc.Skip((int)at + 5).Take((int)size - 5).ToArray();
                at += size;
            }
            return null;
        }

        private static byte[] Unpack(byte[] data)
        {
            using (DeflateStream deflate = new DeflateStream(new MemoryStream(data), CompressionMode.Decompress))
            using (MemoryStream output = new MemoryStream())
            {
                byte[] buffer = new byte[81920];
                int read;
                while ((read = deflate.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (output.Length + read > MaxUnpacked)
                        throw new FormatException("a profile is too big");
                    output.Write(buffer, 0, read);
                }
                return output.ToArray();
            }
        }

        // ---- the profile ----

        private void AddProfile(byte[] raw)
        {
            Record profile = new Record(raw, 0, raw.Length);
            string name = profile.Text(1);
            int at = profile.At(2, 4);
            int count = Int(raw, at);
            at += 4;
            if (count < 0 || count > (profile.End - at) / 8)
                throw new FormatException("the number of commands is wrong");
            List<Shortcut> found = new List<Shortcut>();
            int skipped = 0;
            for (int i = 0; i < count; i++)
            {
                Record command = new Record(raw, at, profile.End);
                at = command.End;
                // (a flag is 0 or 1: anything else means another layout)
                byte enabled = raw[command.At(EnabledField, 1)], release = raw[command.At(ReleaseField, 1)];
                if (enabled > 1 || release > 1)
                    throw new FormatException("a command has other fields");
                if (enabled == 0)
                    continue;
                Shortcut shortcut = new Shortcut { Profile = name, Command = command.Text(1) };
                bool other = false;
                for (int pair = 0; pair < 2; pair++)
                {
                    int joystick = Int(raw, command.At(FirstField + pair * 2, 4)), button = Int(raw, command.At(FirstField + 1 + pair * 2, 4));
                    if (joystick == 0 || button == -1)
                        continue;
                    if (joystick < 1 || joystick > MaxJoysticks || button < 0 || button >= MaxButtons)
                        other = true;
                    else
                        shortcut.Buttons.Add(new Button { Joystick = joystick, Index = button });
                }
                if (shortcut.Buttons.Count > 0)
                    found.Add(shortcut);
                if (other || shortcut.Buttons.Count == 0)
                    skipped++;
            }
            Profiles.Add(name);
            Shortcuts.AddRange(found);
            Skipped += skipped;
        }

        // One object: its fields by index, inside [start, limit).
        private sealed class Record
        {
            private readonly byte[] raw;
            private readonly int start;
            private readonly int last;
            public readonly int End;
            public int Start { get { return start; } }

            public Record(byte[] raw, int start, int limit)
            {
                this.raw = raw;
                this.start = start;
                if (start < 0 || limit - start < 8)
                    throw new FormatException("an entry ends early");
                int size = Int(raw, start);
                last = Int(raw, start + 4);
                if (size < 8 || size > limit - start || last < 0 || last > 4096 || 8 + (last + 1) * 4 > size)
                    throw new FormatException("an entry has a wrong size");
                End = start + size;
            }

            // Where a field of at least size bytes starts.
            public int At(int field, int size)
            {
                if (field > last)
                    throw new FormatException("a field is missing");
                int offset = Int(raw, start + 8 + field * 4);
                if (offset < 8 + (last + 1) * 4 || offset > End - start - size)
                    throw new FormatException("a field is outside its entry");
                return start + offset;
            }

            public string Text(int field)
            {
                int at = At(field, 4), length = Int(raw, at);
                if (length == -1)
                    return string.Empty;
                if (length < 0 || length > End - at - 4)
                    throw new FormatException("a text is outside its entry");
                return Encoding.UTF8.GetString(raw, at + 4, length);
            }
        }

        private static int Int(byte[] raw, long at)
        {
            if (at < 0 || at + 4 > raw.Length)
                throw new FormatException("it ends early");
            return BitConverter.ToInt32(raw, (int)at);
        }

        private static bool HasAt(byte[] raw, int at, byte[] what)
        {
            for (int i = 0; i < what.Length; i++)
            {
                if (raw[at + i] != what[i])
                    return false;
            }
            return true;
        }

        // ---- which device is "Joystick 1" ----

        internal sealed class Joystick
        {
            public int Number;
            public Guid Guid;
            public string Name = string.Empty;
            public bool Enabled = true;
        }

        public static string DefaultPath()
        {
            return Path.Combine(KnownFolders.RoamingAppData(), "VoiceAttack2", "VoiceAttack.dat");
        }

        // The devices VoiceAttack's own settings on this PC give the joystick numbers (user.config, the newest version's).
        public static List<Joystick> Joysticks()
        {
            List<Joystick> joysticks = new List<Joystick>();
            try
            {
                string root = Path.Combine(KnownFolders.LocalAppData(), "VoiceAttack.com");
                if (!Directory.Exists(root))
                    return joysticks;
                FileInfo config = Directory.GetDirectories(root, "VoiceAttack*").SelectMany(d => Directory.GetDirectories(d))
                    .Select(d => new FileInfo(Path.Combine(d, "user.config"))).Where(f => f.Exists).OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
                if (config == null || config.Length > 16 * 1024 * 1024)
                    return joysticks;
                XmlDocument xml = new XmlDocument { XmlResolver = null };
                using (FileStream stream = new FileStream(config.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (XmlReader reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
                    xml.Load(reader);
                Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (XmlElement setting in xml.GetElementsByTagName("setting").OfType<XmlElement>())
                    values[setting.GetAttribute("name")] = (setting["value"] == null ? string.Empty : setting["value"].InnerText).Trim();
                for (int number = 1; number <= MaxJoysticks; number++)
                {
                    string prefix = "Joystick" + number.ToString(CultureInfo.InvariantCulture), id, name, enabled;
                    Guid guid;
                    if (!values.TryGetValue(prefix + "Id", out id) || !Guid.TryParse(id, out guid) || guid == Guid.Empty)
                        continue;
                    values.TryGetValue(prefix + "Name", out name);
                    values.TryGetValue(prefix + "Enabled", out enabled);
                    joysticks.Add(new Joystick { Number = number, Guid = guid, Name = name ?? string.Empty, Enabled = !string.Equals(enabled, "False", StringComparison.OrdinalIgnoreCase) });
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is XmlException)
            {
                JoyPro.Logging.JoyProLog.Warn("Reserved", "VoiceAttack's settings were not read: " + ex.Message);
            }
            return joysticks;
        }
    }
}
