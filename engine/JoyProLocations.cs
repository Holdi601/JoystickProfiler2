// Where JoyPro2 keeps its files when the user picked other folders, and the check whether JoyPro can write a folder
// (docs/installs.md "When JoyPro cannot write its folders"). C# 7.3, compiled into the engine and into JoyPro.Logging
// (GUI, tray host, watcher), so every process resolves the same folders.
//
// location.json ({"DocumentsFolder": "...", "DataFolder": "..."}) is read from <data default>\location.json
// (%LOCALAPPDATA%\JoyPro2) and, when that folder itself cannot be written, from %APPDATA%\JoyPro2\location.json. With
// JOYPRO_DATA_DIR (tests, portable setups) only <JOYPRO_DATA_DIR>\location.json counts.
//   DocumentsFolder: JoyPro's own visible folder (profiles, problem reports, cockpit pages, MSFS import files);
//                    empty = Documents\JoyPro2 (the Windows "Documents" known folder, also when it is on OneDrive).
//   DataFolder:      the data folder (JoyProDataFolder.Root); empty = %LOCALAPPDATA%\JoyPro2.
#pragma warning disable CA1416 // Windows only (the registry read of Controlled folder access)
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace JoyPro.Logging
{
    public sealed class LocationChoice
    {
        public string DocumentsFolder = string.Empty;
        public string DataFolder = string.Empty;

        public bool IsEmpty
        {
            get { return string.IsNullOrWhiteSpace(DocumentsFolder) && string.IsNullOrWhiteSpace(DataFolder); }
        }
    }

    // The result of one write check of a folder.
    public sealed class FolderProbe
    {
        public string Folder = string.Empty;
        public bool Ok;
        // "ok", "missing-drive" (the drive or network share is not there), "blocked" (Windows refused the write
        // although the folder or its parent exists: usually Controlled folder access), "access-denied" (no write
        // permission), "read-only" (a read-only drive or folder), "full" (no space left), "other".
        public string Problem = "ok";
        public int ErrorCode;
        public string Detail = string.Empty;
        // Windows Security's Controlled folder access is on and the folder is one it protects (or Windows refused the
        // write the way it does): allowing JoyPro there (or another folder) helps, administrator rights do not.
        public bool LikelyControlledFolderAccess;
        // A folder Windows protects with Controlled folder access (Documents, Pictures, Desktop, ...).
        public bool IsProtectedFolder;
    }

    public static class JoyProLocations
    {
        public const string FileName = "location.json";
        public const string DocumentsFolderName = "JoyPro2";

        private static readonly object Gate = new object();
        private static LocationChoice cached;
        private static string cachedKey;

        // Tests: stands in for the registry read of Controlled folder access (null: read it).
        public static Func<bool?> ControlledFolderAccessOverride;

        // The places location.json is read from (first one with a value wins) and written to (first writable one).
        public static IList<string> Files()
        {
            string custom = Environment.GetEnvironmentVariable(JoyProDataFolder.Variable);
            if (!string.IsNullOrWhiteSpace(custom))
                return new[] { Path.Combine(custom.Trim(), FileName) };
            string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            List<string> files = new List<string> { Path.Combine(JoyProDataFolder.DefaultRoot, FileName) };
            if (!string.IsNullOrWhiteSpace(roaming))
                files.Add(Path.Combine(roaming, JoyProDataFolder.FolderName, FileName));
            return files;
        }

        // The user's choice (cached per process; Reset after a change). Never throws.
        public static LocationChoice Read()
        {
            IList<string> files = Files();
            string key = string.Join("|", files.ToArray());
            lock (Gate)
            {
                if (cached != null && string.Equals(cachedKey, key, StringComparison.OrdinalIgnoreCase))
                    return cached;
            }
            LocationChoice choice = new LocationChoice();
            foreach (string file in files)
            {
                LocationChoice one = ReadFile(file);
                if (one == null)
                    continue;
                if (choice.DocumentsFolder.Length == 0)
                    choice.DocumentsFolder = one.DocumentsFolder;
                if (choice.DataFolder.Length == 0)
                    choice.DataFolder = one.DataFolder;
            }
            lock (Gate)
            {
                cached = choice;
                cachedKey = key;
            }
            return choice;
        }

        public static void Reset()
        {
            lock (Gate)
            {
                cached = null;
                cachedKey = null;
            }
        }

        // The folder the user picked for JoyPro's visible files, or null (Documents\JoyPro2).
        public static string DocumentsOverride
        {
            get
            {
                string value = Read().DocumentsFolder;
                return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
            }
        }

        // The data folder the user picked, or null (%LOCALAPPDATA%\JoyPro2).
        public static string DataOverride
        {
            get
            {
                string value = Read().DataFolder;
                return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
            }
        }

        // JoyPro's visible folder: the user's choice, else <documents>\JoyPro2 (documents: the caller's Documents folder,
        // the test sandbox's in tests).
        public static string DocumentsRoot(string documents)
        {
            string chosen = DocumentsOverride;
            return chosen ?? Path.Combine(documents ?? string.Empty, DocumentsFolderName);
        }

        // Writes the choice to the first place that takes it (the file written); throws IOException when none does.
        public static string Write(LocationChoice choice)
        {
            if (choice == null)
                choice = new LocationChoice();
            StringBuilder json = new StringBuilder();
            json.Append("{\n");
            json.Append("  \"DocumentsFolder\": \"").Append(Escape(choice.DocumentsFolder)).Append("\",\n");
            json.Append("  \"DataFolder\": \"").Append(Escape(choice.DataFolder)).Append("\"\n");
            json.Append("}\n");
            Exception last = null;
            IList<string> files = Files();
            string written = null;
            foreach (string file in files)
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    string temp = file + ".tmp";
                    File.WriteAllText(temp, json.ToString(), new UTF8Encoding(false));
                    if (File.Exists(file))
                        File.Delete(file);
                    File.Move(temp, file);
                    written = file;
                    break;
                }
                catch (IOException ex)
                {
                    last = ex;
                }
                catch (UnauthorizedAccessException ex)
                {
                    last = ex;
                }
            }
            if (written == null)
                throw new IOException("JoyPro could not save where its folders are (" + string.Join(", ", files.ToArray()) + ").", last);
            // A later place would win for a value the written file leaves empty: it gets the same content.
            foreach (string file in files)
            {
                if (string.Equals(file, written, StringComparison.OrdinalIgnoreCase) || !File.Exists(file))
                    continue;
                try
                {
                    File.WriteAllText(file, json.ToString(), new UTF8Encoding(false));
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }
            Reset();
            return written;
        }

        private static LocationChoice ReadFile(string file)
        {
            try
            {
                if (!File.Exists(file))
                    return null;
                string text = File.ReadAllText(file);
                return new LocationChoice
                {
                    DocumentsFolder = JsonString(text, "DocumentsFolder"),
                    DataFolder = JsonString(text, "DataFolder")
                };
            }
            catch (IOException)
            {
                return null;
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }
        }

        private static string JsonString(string json, string name)
        {
            Match match = Regex.Match(json ?? string.Empty, "\"" + Regex.Escape(name) + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            if (!match.Success)
                return string.Empty;
            string raw = match.Groups[1].Value;
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if (c != '\\' || i + 1 >= raw.Length)
                {
                    sb.Append(c);
                    continue;
                }
                char next = raw[++i];
                switch (next)
                {
                    case 'n': sb.Append('\n'); break;
                    case 't': sb.Append('\t'); break;
                    case 'r': sb.Append('\r'); break;
                    case 'u':
                        if (i + 4 < raw.Length && int.TryParse(raw.Substring(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
                        {
                            sb.Append((char)code);
                            i += 4;
                        }
                        break;
                    default: sb.Append(next); break;
                }
            }
            return sb.ToString().Trim();
        }

        private static string Escape(string value)
        {
            return (value ?? string.Empty).Trim().Replace("\\", "\\\\").Replace("\"", "\\\"");
        }

        // ---- the write check ----

        // Can JoyPro write this folder? Makes the folder when it is missing, writes and deletes a small file. Never throws.
        public static FolderProbe Probe(string folder)
        {
            FolderProbe probe = new FolderProbe { Folder = folder ?? string.Empty };
            if (string.IsNullOrWhiteSpace(folder))
            {
                probe.Problem = "other";
                probe.Detail = "no folder";
                return probe;
            }
            string test = null;
            try
            {
                string full = Path.GetFullPath(folder);
                probe.Folder = full;
                probe.IsProtectedFolder = IsProtectedFolder(full);
                string root = Path.GetPathRoot(full);
                if (!string.IsNullOrEmpty(root) && !Directory.Exists(root))
                {
                    probe.Problem = "missing-drive";
                    probe.ErrorCode = 3;
                    probe.Detail = "The drive or share " + root + " is not there.";
                    return probe;
                }
                Directory.CreateDirectory(full);
                test = Path.Combine(full, ".joypro-write-check-" + System.Diagnostics.Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp");
                using (FileStream stream = new FileStream(test, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    stream.WriteByte(42);
                File.Delete(test);
                probe.Ok = true;
                probe.Problem = "ok";
                return probe;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is NotSupportedException || ex is ArgumentException || ex is System.Security.SecurityException)
            {
                Classify(probe, ex);
                if (test != null)
                {
                    try
                    {
                        if (File.Exists(test))
                            File.Delete(test);
                    }
                    catch (IOException)
                    {
                    }
                    catch (UnauthorizedAccessException)
                    {
                    }
                }
                return probe;
            }
        }

        // Fills Problem / ErrorCode / Detail / LikelyControlledFolderAccess from a failed write.
        public static void Classify(FolderProbe probe, Exception ex)
        {
            probe.Ok = false;
            probe.Detail = ex == null ? string.Empty : ex.Message;
            int code = ex is UnauthorizedAccessException ? 5 : ex == null ? 0 : (ex.HResult & 0xFFFF);
            probe.ErrorCode = code;
            if (!probe.IsProtectedFolder && probe.Folder.Length > 0)
                probe.IsProtectedFolder = IsProtectedFolder(probe.Folder);
            bool parentThere = NearestExistingParent(probe.Folder) != null;
            switch (code)
            {
                case 2:    // ERROR_FILE_NOT_FOUND on a folder whose parent is there: how Windows reports a blocked write
                    probe.Problem = parentThere ? "blocked" : "missing-drive";
                    break;
                case 3:    // ERROR_PATH_NOT_FOUND
                case 21:   // ERROR_NOT_READY
                case 53:   // ERROR_BAD_NETPATH
                case 67:   // ERROR_BAD_NET_NAME
                    probe.Problem = parentThere ? "blocked" : "missing-drive";
                    break;
                case 5:    // ERROR_ACCESS_DENIED
                    probe.Problem = "access-denied";
                    break;
                case 19:   // ERROR_WRITE_PROTECT
                    probe.Problem = "read-only";
                    break;
                case 39:   // ERROR_HANDLE_DISK_FULL
                case 112:  // ERROR_DISK_FULL
                    probe.Problem = "full";
                    break;
                default:
                    probe.Problem = ex is UnauthorizedAccessException ? "access-denied" : "other";
                    break;
            }
            if (probe.Problem == "blocked" || probe.Problem == "access-denied")
            {
                bool? cfa = ControlledFolderAccessOn();
                probe.LikelyControlledFolderAccess = probe.Problem == "blocked"
                    ? cfa != false
                    : probe.IsProtectedFolder && cfa == true;
                if (probe.LikelyControlledFolderAccess)
                    probe.Problem = "blocked";
            }
        }

        // True for an exception that means "Windows did not let JoyPro write there" (and not "a file JoyPro reads is
        // missing"): access denied, a write-protected or full drive, or a folder Windows did not let JoyPro make.
        public static bool IsWriteFailure(Exception ex)
        {
            if (ex is UnauthorizedAccessException)
                return true;
            if (!(ex is IOException))
                return false;
            int code = ex.HResult & 0xFFFF;
            if (code == 5 || code == 19 || code == 39 || code == 112)
                return true;
            string stack = ex.StackTrace ?? string.Empty;
            if (stack.IndexOf("CreateDirectory", StringComparison.Ordinal) >= 0)
                return true;
            // A file JoyPro writes into a folder that is not there (Windows did not let JoyPro make it before, a drive
            // that is gone): "Could not find a part of the path" from a write, not from a read.
            if (code == 2 || code == 3 || code == 21 || code == 53 || code == 67)
            {
                if (WriteFrames.Any(frame => stack.IndexOf(frame, StringComparison.Ordinal) >= 0))
                    return true;
                // The engine's own "new FileStream(...)" (SandboxedIo): its frame is the same for a read and a write, so
                // the stream notes the file it opens for writing. Controlled folder access refuses the create of that file
                // as "Could not find file" (a profile save, a support zip).
                string writing = openingForWrite;
                return !string.IsNullOrEmpty(writing) && (ex.Message ?? string.Empty).IndexOf(writing, StringComparison.OrdinalIgnoreCase) >= 0;
            }
            return false;
        }

        [ThreadStatic]
        private static string openingForWrite;

        // Called by the engine's FileStream before it opens a file: the path when the stream writes, else nothing.
        public static void NoteFileOpen(string path, bool write)
        {
            if (!write || string.IsNullOrWhiteSpace(path))
            {
                openingForWrite = null;
                return;
            }
            try
            {
                // Windows' message names the full path.
                openingForWrite = Path.GetFullPath(path);
            }
            catch (Exception)
            {
                openingForWrite = path;
            }
        }

        private static readonly string[] WriteFrames =
        {
            "File.Create", "File.WriteAll", "File.InternalWriteAll", "File.AppendAll", "File.OpenWrite", "File.Copy", "File.Move",
            "File.Replace", "FileInfo.CopyTo", "FileInfo.MoveTo", "Directory.Move", "StreamWriter..ctor", "FileSystem.CopyFile",
            "FileSystem.MoveFile", "File.WriteAllBytes", "ZipFile.CreateFromDirectory", "ZipFile.Open"
        };

        // Told once per folder whenever ErrorText met a refused write: the engine prints its "[engine-write-blocked]"
        // line, the app asks where JoyPro should keep its files (or how to allow it).
        public static Action<FolderProbe> WriteBlocked;
        private static readonly HashSet<string> toldFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // The message for an error shown to the user: for a refused write (Controlled folder access, no permission, a
        // full or missing drive) the plain sentence of Explain instead of Windows' raw text; else the exception's message.
        public static string ErrorText(Exception ex)
        {
            if (ex == null)
                return string.Empty;
            Exception write = WriteFailureIn(ex);
            if (write == null)
                return ex.Message;
            FolderProbe probe = new FolderProbe { Folder = FolderOf(write) };
            Classify(probe, write);
            bool tell;
            lock (toldFolders)
                tell = toldFolders.Add(probe.Problem + "|" + probe.Folder);
            if (tell)
            {
                try
                {
                    Action<FolderProbe> hook = WriteBlocked;
                    if (hook != null)
                        hook(probe);
                }
                catch (Exception)
                {
                    // Telling is best effort; the sentence is returned anyway.
                }
            }
            return Explain(probe);
        }

        // A new command (the engine server runs many): each refused folder is told again.
        public static void ForgetTold()
        {
            lock (toldFolders)
                toldFolders.Clear();
        }

        // The refused write in an exception or the exceptions inside it (a task's AggregateException, a wrapped error).
        public static Exception WriteFailureIn(Exception ex)
        {
            for (int depth = 0; ex != null && depth < 8; depth++)
            {
                if (IsWriteFailure(ex))
                    return ex;
                AggregateException aggregate = ex as AggregateException;
                if (aggregate != null && aggregate.InnerExceptions.Count > 0)
                {
                    foreach (Exception inner in aggregate.InnerExceptions)
                    {
                        Exception found = WriteFailureIn(inner);
                        if (found != null)
                            return found;
                    }
                    return null;
                }
                ex = ex.InnerException;
            }
            return null;
        }

        // The folder a write failure names (the path in the message), else empty.
        public static string FolderOf(Exception ex)
        {
            if (ex == null)
                return string.Empty;
            Match match = Regex.Match(ex.Message ?? string.Empty, "'([^']+)'");
            if (!match.Success)
                return string.Empty;
            string path = match.Groups[1].Value;
            try
            {
                if (Directory.Exists(path))
                    return path;
                string ext = Path.GetExtension(path);
                // A file (profile.pr0file, a lua): its folder; a folder Windows did not let JoyPro make: itself.
                return ext.Length > 0 && ext.Length <= 9 ? (Path.GetDirectoryName(path) ?? path) : path;
            }
            catch (ArgumentException)
            {
                return path;
            }
        }

        // One plain sentence why the write failed and what helps (English: the engine's messages; the GUI says its own).
        public static string Explain(FolderProbe probe)
        {
            if (probe == null || probe.Ok)
                return string.Empty;
            string folder = probe.Folder;
            switch (probe.Problem)
            {
                case "missing-drive":
                    return "JoyPro cannot write to " + folder + ": the drive or folder is not there (a disconnected drive, OneDrive not running?). Pick another folder.";
                case "blocked" when !probe.LikelyControlledFolderAccess:
                    return "Windows did not let JoyPro write to " + folder + " (security software, or a folder that is not really there?). Pick another folder for JoyPro's files.";
                case "blocked":
                    return "Windows did not let JoyPro write to " + folder + ". This is usually Controlled folder access (Windows Security > Virus & threat protection > Ransomware protection): allow JoyPro2 there, or pick another folder for JoyPro's files. Running as administrator does not help.";
                case "access-denied":
                    return "JoyPro may not write to " + folder + " (no write permission). Pick another folder, or give your user write permission there.";
                case "read-only":
                    return "JoyPro cannot write to " + folder + ": the drive is read-only. Pick another folder.";
                case "full":
                    return "JoyPro cannot write to " + folder + ": the drive is full. Free some space or pick another folder.";
                default:
                    return "JoyPro cannot write to " + folder + (probe.Detail.Length > 0 ? " (" + probe.Detail + ")" : string.Empty) + ".";
            }
        }

        // Folders Controlled folder access protects by default: Documents, Pictures, Videos, Music, Desktop, Favorites
        // (where Windows has them, OneDrive included).
        public static bool IsProtectedFolder(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return false;
            Environment.SpecialFolder[] protectedFolders =
            {
                Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyVideos,
                Environment.SpecialFolder.MyMusic, Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.Favorites
            };
            string full;
            try
            {
                full = Path.GetFullPath(path).TrimEnd('\\', '/');
            }
            catch (Exception)
            {
                return false;
            }
            foreach (Environment.SpecialFolder special in protectedFolders)
            {
                string top = Environment.GetFolderPath(special);
                if (string.IsNullOrWhiteSpace(top))
                    continue;
                top = top.TrimEnd('\\', '/');
                if (full.Equals(top, StringComparison.OrdinalIgnoreCase) || full.StartsWith(top + "\\", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        // Controlled folder access: true on, false off, null unknown. Read only (never written).
        public static bool? ControlledFolderAccessOn()
        {
            Func<bool?> hook = ControlledFolderAccessOverride;
            if (hook != null)
                return hook();
            try
            {
                foreach (string key in new[]
                         {
                             @"SOFTWARE\Policies\Microsoft\Windows Defender\Windows Defender Exploit Guard\Controlled Folder Access",
                             @"SOFTWARE\Microsoft\Windows Defender\Windows Defender Exploit Guard\Controlled Folder Access"
                         })
                {
                    using (Microsoft.Win32.RegistryKey open = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(key, false))
                    {
                        object value = open == null ? null : open.GetValue("EnableControlledFolderAccess");
                        // 1 = block; 0 off, 2 audit only, 3/4 disk sectors only: folders are not blocked
                        if (value is int number)
                            return number == 1;
                    }
                }
            }
            catch (Exception)
            {
                return null;
            }
            return null;
        }

        private static string NearestExistingParent(string folder)
        {
            try
            {
                string current = Path.GetDirectoryName(Path.GetFullPath(folder));
                while (!string.IsNullOrEmpty(current))
                {
                    if (Directory.Exists(current))
                        return current;
                    current = Path.GetDirectoryName(current);
                }
            }
            catch (Exception)
            {
                return null;
            }
            return null;
        }
    }
}
