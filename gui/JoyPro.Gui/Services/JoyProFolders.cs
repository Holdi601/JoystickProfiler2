using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JoyPro.Logging;

namespace JoyPro.Gui.Services;

// The folders JoyPro writes and the check whether it can (docs/installs.md "When JoyPro cannot write its folders"):
//   documents  JoyPro's visible folder: profiles, problem reports, cockpit pages (Documents\JoyPro2, or the folder the
//              user picked: location.json, JoyProLocations)
//   data       %LOCALAPPDATA%\JoyPro2 (or JOYPRO_DATA_DIR, or the folder the user picked) with logs and game backups
//   settings   %APPDATA%\JoyPro2 (ui-settings.json)
// Windows can refuse a write even for an administrator (Controlled folder access protects Documents); JoyPro then asks
// once, in plain words, where its files should go instead, and never shows a stack trace.
public enum JoyProFolderKind
{
    Documents,
    Data,
    Settings,
    Other
}

public sealed record JoyProFolderCheck(JoyProFolderKind Kind, string Purpose, string Folder, FolderProbe Probe)
{
    public bool Ok => Probe.Ok;

    // JoyPro can keep these files somewhere else (the profiles folder and the data folder); a game's own folder or the
    // settings folder cannot move.
    public bool CanMove => Kind is JoyProFolderKind.Documents or JoyProFolderKind.Data;
}

public static class JoyProFolders
{
    public const string ProfilesVariable = "JOYPRO_PROFILES_DIR";

    // Tests: the write check (null: JoyProLocations.Probe).
    public static Func<string, FolderProbe>? ProbeOverride { get; set; }

    // Tests: "is this process elevated" (null: ask Windows).
    public static Func<bool>? ElevatedOverride { get; set; }

    public static FolderProbe Probe(string folder) => (ProbeOverride ?? JoyProLocations.Probe)(folder);

    // JoyPro's visible folder: the user's choice, else Documents\JoyPro2 (the Documents known folder; the sandbox's in tests).
    public static string DocumentsRoot => JoyProLocations.DocumentsRoot(UserFolders.Get(Environment.SpecialFolder.MyDocuments));

    // The default without a choice (shown in Settings next to the picked one).
    public static string DefaultDocumentsRoot => Path.Combine(UserFolders.Get(Environment.SpecialFolder.MyDocuments), JoyProLocations.DocumentsFolderName);

    // JOYPRO_PROFILES_DIR (tests) replaces it.
    public static string ProfilesFolder
    {
        get
        {
            string? overrideDir = Environment.GetEnvironmentVariable(ProfilesVariable);
            return string.IsNullOrWhiteSpace(overrideDir) ? Path.Combine(DocumentsRoot, "profiles") : overrideDir;
        }
    }

    public static string DataRoot => JoyProDataFolder.Root();

    public static bool HasChosenDocumentsFolder => JoyProLocations.DocumentsOverride != null;

    // Every folder JoyPro writes, checked (each one made when missing). Purpose is the English name (the GUI translates).
    public static List<JoyProFolderCheck> CheckAll()
    {
        List<JoyProFolderCheck> checks = [];
        string data = DataRoot;
        checks.Add(new(JoyProFolderKind.Data, "JoyPro's data", data, Probe(data)));
        string logs = JoyProLog.IsStarted ? JoyProLog.Folder : JoyProLog.DefaultFolder();
        if (!IsInside(logs, data))
            checks.Add(new(JoyProFolderKind.Other, "Logs", logs, Probe(logs)));
        string backups = Path.Combine(data, "GameBackups");
        if (checks[0].Ok)
            checks.Add(new(JoyProFolderKind.Data, "Backups of your game files", backups, Probe(backups)));
        string profiles = ProfilesFolder;
        checks.Add(new(JoyProFolderKind.Documents, "Profiles", profiles, Probe(profiles)));
        string settings = AppInfo.SettingsFolder;
        checks.Add(new(JoyProFolderKind.Settings, "Settings", settings, Probe(settings)));
        return checks;
    }

    // What JoyPro suggests instead: the first that can be written of the data folder (Documents is what Windows protects),
    // a folder in the user folder and (profiles only) one in %PUBLIC% (the Public user folder); for the data a folder in the user folder.
    // null when none can be written.
    public static string? SafeFolderFor(JoyProFolderKind kind) => SafeFolderCandidates(kind).FirstOrDefault(c => Probe(c).Ok);

    // (2.7.16) The folders tried in this order (a tester's PC let JoyPro write nowhere in Documents).
    public static List<string> SafeFolderCandidates(JoyProFolderKind kind)
    {
        string user = Path.Combine(UserFolders.Get(Environment.SpecialFolder.UserProfile), JoyProLocations.DocumentsFolderName);
        if (kind == JoyProFolderKind.Data)
            return [user];
        List<string> candidates = [DataRoot, user];
        // %PUBLIC% (not its Documents, which Windows protects); under the test sandbox a folder of the sandbox.
        string publicRoot = UserFolders.IsSandboxed
            ? Path.Combine(UserFolders.SandboxRoot!, "UserFolders", "Public")
            : Environment.GetEnvironmentVariable("PUBLIC") ?? string.Empty;
        if (publicRoot.Length > 0)
            candidates.Add(Path.Combine(publicRoot, JoyProLocations.DocumentsFolderName));
        return candidates;
    }

    // Keeps JoyPro's visible files (or its data) in `folder` from now on and moves what is in the old place. The result
    // says what moved; throws IOException when the choice cannot be saved.
    public static DataMigrationResult UseFolder(JoyProFolderKind kind, string folder)
    {
        string full = Path.GetFullPath(folder);
        LocationChoice choice = JoyProLocations.Read();
        LocationChoice next = new() { DocumentsFolder = choice.DocumentsFolder, DataFolder = choice.DataFolder };
        string from;
        if (kind == JoyProFolderKind.Data)
        {
            from = DataRoot;
            next.DataFolder = SameFolder(full, JoyProDataFolder.DefaultRoot) ? string.Empty : full;
        }
        else
        {
            from = DocumentsRoot;
            next.DocumentsFolder = SameFolder(full, DefaultDocumentsRoot) ? string.Empty : full;
        }
        // The data folder is where location.json lives: it moves after the choice is saved (the choice is read from
        // the default place, which stays).
        JoyProLocations.Write(next);
        DataMigrationResult moved = kind == JoyProFolderKind.Data
            ? new DataMigrationResult { From = from, To = full, Status = "kept" }
            : JoyProDataFolder.MoveFolderContents(from, full);
        JoyProLog.Info("Folders", "JoyPro's " + (kind == JoyProFolderKind.Data ? "data" : "files") + " folder is now " + full + " (" + JoyProDataFolder.Describe(moved) + ")");
        return moved;
    }

    // Would starting JoyPro as administrator help? Only for a plain permission problem, not for Controlled folder access
    // (it blocks administrators too) or a missing, full or read-only drive.
    public static bool AdministratorWouldHelp(FolderProbe probe) =>
        probe is { Ok: false, Problem: "access-denied", LikelyControlledFolderAccess: false } && !IsElevated();

    public static bool IsElevated()
    {
        if (ElevatedOverride != null)
            return ElevatedOverride();
        if (!OperatingSystem.IsWindows())
            return false;
        try
        {
            using System.Security.Principal.WindowsIdentity identity = System.Security.Principal.WindowsIdentity.GetCurrent();
            return new System.Security.Principal.WindowsPrincipal(identity).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static bool IsInside(string path, string folder)
    {
        try
        {
            string a = Path.GetFullPath(path).TrimEnd('\\', '/');
            string b = Path.GetFullPath(folder).TrimEnd('\\', '/');
            return a.Equals(b, StringComparison.OrdinalIgnoreCase) || a.StartsWith(b + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static bool SameFolder(string a, string b)
    {
        try
        {
            return string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception)
        {
            return false;
        }
    }
}
