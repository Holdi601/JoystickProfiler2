using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using JoyPro.Logging;

namespace JoyPro.Gui.ViewModels;

// When Windows does not let JoyPro write its folders (docs/installs.md "When JoyPro cannot write its folders"; a tester
// on 2.7.6 could not save anything, even as administrator: Controlled folder access protects Documents). At the start
// every folder JoyPro writes is checked once, and again before a save or export into it; a refused write never ends in
// a stack trace but in ONE plain question:
//   - use the suggested folder (%LOCALAPPDATA%\JoyPro2 for the profiles, a folder in the user folder for the data),
//   - pick another folder (JoyPro remembers it in location.json and moves what is in the old place),
//   - Controlled folder access: open Windows Security to allow JoyPro (administrator rights do not help there),
//   - a plain permission problem: start JoyPro as administrator (only offered then),
//   - not now.
// Settings > Startup shows the folder and changes it at any time.
public sealed partial class MainWindowViewModel
{
    // Picks a folder (title, start folder) -> the path, or null; set by the main window.
    public Func<string, string, Task<string?>>? FolderPickHandler { get; set; }

    // Tests: every folder JoyPro writes, checked (JoyProFolders.CheckAll).
    internal Func<IReadOnlyList<JoyProFolderCheck>> FolderChecker { get; set; } = () => JoyProFolders.CheckAll();

    // Tests: opens Windows Security / starts JoyPro elevated (null: the real thing).
    internal Action<string>? FolderShellAction { get; set; }

    // The folders a write check passed lately (not checked again for a while: saves come often).
    private readonly Dictionary<string, DateTime> writableFolders = new(StringComparer.OrdinalIgnoreCase);
    private static readonly TimeSpan WritableFor = TimeSpan.FromMinutes(5);

    // One folder question at a time (an engine failure and a save can meet).
    private bool askingAboutFolders;

    // The folder JoyPro keeps profiles, problem reports and cockpit pages in (Settings > Startup).
    public string JoyProFilesFolder => JoyProFolders.DocumentsRoot;

    public string JoyProFilesFolderNote => JoyProFolders.HasChosenDocumentsFolder
        ? T("Your choice (the default is {0}).", JoyProFolders.DefaultDocumentsRoot)
        : T("The default: your Documents folder.");

    // The start: every folder JoyPro writes (a missing one is made). Asks once when one cannot be written.
    public async Task<bool> CheckJoyProFoldersAsync()
    {
        IReadOnlyList<JoyProFolderCheck> checks;
        try
        {
            checks = await Task.Run(FolderChecker);
        }
        catch (Exception ex)
        {
            JoyProLog.Warn("Folders", "The folder check failed", ex);
            return true;
        }
        List<JoyProFolderCheck> failing = checks.Where(c => !c.Ok).ToList();
        foreach (JoyProFolderCheck check in checks.Where(c => c.Ok))
            writableFolders[check.Folder] = DateTime.UtcNow;
        if (failing.Count == 0)
            return true;
        JoyProLog.Warn("Folders", "JoyPro cannot write: " + string.Join("; ", failing.Select(f => f.Purpose + " " + f.Folder + " (" + f.Probe.Problem + ", " + f.Probe.Detail + ")")));
        return await ResolveFolderProblemsAsync(failing);
    }

    // Before a save or export into `folder`: true when JoyPro can write there (now, or after the user picked another
    // folder; the caller reads the paths again then).
    internal async Task<bool> EnsureCanWriteAsync(string folder, JoyProFolderKind? kind = null)
    {
        if (string.IsNullOrWhiteSpace(folder))
            return true;
        if (writableFolders.TryGetValue(folder, out DateTime when) && DateTime.UtcNow - when < WritableFor)
            return true;
        FolderProbe probe = await Task.Run(() => JoyProFolders.Probe(folder));
        if (probe.Ok)
        {
            writableFolders[folder] = DateTime.UtcNow;
            return true;
        }
        JoyProFolderKind which = kind ?? FolderKindOf(folder);
        JoyProLog.Warn("Folders", "JoyPro cannot write " + folder + " (" + probe.Problem + ", " + probe.Detail + ")");
        return await ResolveFolderProblemsAsync([new JoyProFolderCheck(which, PurposeOf(which), folder, probe)]);
    }

    // A write the app itself was refused (UiErrors.Text met it: a layout picture, a PDF, a settings file, a report): the
    // same question for that folder, once at a time.
    internal Task OfferFolderFixAsync(FolderProbe probe)
    {
        if (askingAboutFolders || string.IsNullOrWhiteSpace(probe.Folder))
            return Task.CompletedTask;
        writableFolders.Remove(probe.Folder);
        JoyProFolderKind which = FolderKindOf(probe.Folder);
        return ResolveFolderProblemsAsync([new JoyProFolderCheck(which, PurposeOf(which), probe.Folder, probe)]);
    }

    // The engine said a write was refused ("[engine-write-blocked] <problem> <folder>", on stderr, or inside a command's
    // output): the same question.
    internal Task OfferFolderFixAfterEngineFailureAsync(string? standardError, string? standardOutput = null)
    {
        const string marker = "[engine-write-blocked] ";
        string? line = ((standardError ?? string.Empty) + "\n" + (standardOutput ?? string.Empty)).Split('\n').Select(l => l.TrimEnd('\r').Trim()).FirstOrDefault(l => l.StartsWith(marker, StringComparison.Ordinal));
        if (line == null || askingAboutFolders)
            return Task.CompletedTask;
        string rest = line[marker.Length..];
        int space = rest.IndexOf(' ');
        string folder = space < 0 ? string.Empty : rest[(space + 1)..].Trim();
        if (folder.Length == 0)
            return Task.CompletedTask;
        writableFolders.Remove(folder);
        return EnsureCanWriteAsync(folder);
    }

    internal JoyProFolderKind FolderKindOf(string folder)
    {
        if (JoyProFolders.IsInside(folder, JoyProFolders.DocumentsRoot) || JoyProFolders.IsInside(folder, JoyProFolders.ProfilesFolder))
            return JoyProFolderKind.Documents;
        if (JoyProFolders.IsInside(folder, JoyProFolders.DataRoot))
            return JoyProFolderKind.Data;
        return JoyProFolderKind.Other;
    }

    // The folders' names (JoyProFolders.CheckAll and PurposeOf), translated where shown.
    private static readonly string[] FolderPurposes = [N("Profiles"), N("JoyPro's data"), N("Settings"), N("Logs"), N("Backups of your game files"), N("Files")];

    private static string PurposeOf(JoyProFolderKind kind) => kind switch
    {
        JoyProFolderKind.Documents => FolderPurposes[0],
        JoyProFolderKind.Data => FolderPurposes[1],
        JoyProFolderKind.Settings => FolderPurposes[2],
        _ => FolderPurposes[5]
    };

    // The plain words for one refused folder.
    internal string FolderProblemText(JoyProFolderCheck check)
    {
        return T(check.Purpose) + ": " + check.Folder + Environment.NewLine + UiErrors.Reason(check.Probe);
    }

    // (2.7.16) The folder to suggest: the first candidate both the app and the engine can write. Controlled folder access
    // decides per program: on a tester's PC the app could write in Documents and the engine could not.
    internal async Task<string?> SafeFolderAsync(JoyProFolderKind kind)
    {
        foreach (string candidate in JoyProFolders.SafeFolderCandidates(kind))
        {
            if (!await Task.Run(() => JoyProFolders.Probe(candidate).Ok))
                continue;
            if (await EngineCanWriteAsync(candidate))
                return candidate;
        }
        return null;
    }

    // The engine's own write check of one folder ("engine folders probe"). Only an answer that says the folder cannot
    // be written counts as no; no engine, an old engine or an unreadable answer count as yes (the app's check passed).
    private async Task<bool> EngineCanWriteAsync(string folder)
    {
        try
        {
            string engine = ResolveEnginePath();
            if (string.IsNullOrWhiteSpace(engine) || !File.Exists(engine))
                return true;
            EngineCommandResult result = await cliClient.RunAsync(engine, ["folders", "probe", folder, "--text"]);
            string line = result.StandardOutput.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.EndsWith(folder.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)) ?? string.Empty;
            return line.Length == 0 || line.StartsWith("ok ", StringComparison.Ordinal);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return true;
        }
    }

    // The one question (see the class comment). True when JoyPro can write now.
    internal async Task<bool> ResolveFolderProblemsAsync(List<JoyProFolderCheck> failing)
    {
        if (failing.Count == 0)
            return true;
        if (askingAboutFolders)
            return false;
        askingAboutFolders = true;
        try
        {
            JoyProFolderCheck main = failing.FirstOrDefault(c => c.CanMove) ?? failing[0];
            bool cfa = failing.Any(c => c.Probe.LikelyControlledFolderAccess);
            bool admin = !cfa && failing.All(c => JoyProFolders.AdministratorWouldHelp(c.Probe));
            string? safe = main.CanMove ? await SafeFolderAsync(main.Kind) : null;

            List<string> lines = [];
            foreach (JoyProFolderCheck check in failing)
                lines.Add(FolderProblemText(check) + Environment.NewLine);
            lines.Add(T("What you can do:"));
            if (main.CanMove)
                lines.Add("- " + (safe != null
                    ? T("Keep these files in the suggested folder {0} from now on (Windows does not protect it). What is in the old folder moves along.", safe)
                    : T("Pick another folder for these files; what is in the old folder moves along.")));
            if (main.CanMove && safe != null)
                lines.Add("- " + T("Or pick another folder yourself."));
            if (cfa)
                lines.Add("- " + T("Or allow JoyPro in Windows Security: Virus & threat protection > Manage ransomware protection > Allow an app through Controlled folder access > Add an allowed app: JoyPro.Gui.exe and engine\\engine.exe in {0}.", AppInfo.InstallFolder.TrimEnd('\\', '/')));
            else if (admin)
                lines.Add("- " + T("Or start JoyPro as administrator: that helps here."));
            else if (!main.CanMove)
                lines.Add("- " + T("Fix it (plug the drive in, free some space), then press Try again."));
            string message = string.Join(Environment.NewLine, lines).Trim();

            string confirm = main.CanMove
                ? safe != null ? T("Use the suggested folder") : T("Pick another folder...")
                : T("Try again");
            ConfirmRequest request = new(T("JoyPro cannot save its files"), message, confirm, IsDanger: false)
            {
                SecondaryLabel = main.CanMove && safe != null ? T("Pick another folder...") : string.Empty,
                ThirdLabel = cfa ? T("Open Windows Security") : admin ? T("Start as administrator") : string.Empty,
                CancelLabel = T("Not now")
            };
            AskedConfirmations.Add(request);
            string firstLine = FolderProblemText(main).Replace(Environment.NewLine, " ");
            if (ConfirmHandler == null)
            {
                StatusText = firstLine;
                return false;
            }
            bool answered = await ConfirmHandler(request);
            if (!answered)
            {
                StatusText = firstLine;
                WarningRequested?.Invoke(StatusText);
                return false;
            }
            if (request.ThirdChosen)
            {
                if (cfa)
                {
                    RunFolderShell("windowsdefender://ransomwareprotection");
                    StatusText = T("Allow JoyPro2 in Windows Security, then try again (JoyPro checks the folder at the next save).");
                }
                else
                {
                    RestartElevated();
                }
                return false;
            }
            if (!main.CanMove)
            {
                // "Try again": the user fixed it meanwhile (allowed JoyPro, plugged the drive in).
                FolderProbe again = await Task.Run(() => JoyProFolders.Probe(main.Folder));
                if (again.Ok)
                {
                    writableFolders[main.Folder] = DateTime.UtcNow;
                    StatusText = T("JoyPro can write to {0} now.", main.Folder);
                    return true;
                }
                StatusText = firstLine;
                return false;
            }
            string? target = request.SecondaryChosen || safe == null ? await PickJoyProFolderAsync(main.Kind) : safe;
            if (string.IsNullOrWhiteSpace(target))
                return false;
            return await MoveJoyProFilesAsync(main.Kind, target);
        }
        finally
        {
            askingAboutFolders = false;
        }
    }

    private async Task<string?> PickJoyProFolderAsync(JoyProFolderKind kind)
    {
        if (FolderPickHandler == null)
            return null;
        string start = kind == JoyProFolderKind.Data ? JoyProFolders.DataRoot : JoyProFolders.DocumentsRoot;
        string? picked = await FolderPickHandler(kind == JoyProFolderKind.Data ? T("A folder for JoyPro's data") : T("A folder for your profiles and JoyPro's files"), start);
        return string.IsNullOrWhiteSpace(picked) ? null : picked.Trim();
    }

    // Settings > Startup "Change folder...": JoyPro's files (profiles, problem reports, cockpit pages) go elsewhere.
    [RelayCommand]
    private async Task ChangeJoyProFilesFolderAsync()
    {
        string? target = await PickJoyProFolderAsync(JoyProFolderKind.Documents);
        if (!string.IsNullOrWhiteSpace(target))
            await MoveJoyProFilesAsync(JoyProFolderKind.Documents, target);
    }

    [RelayCommand]
    private void OpenJoyProFilesFolder()
    {
        string folder = JoyProFolders.DocumentsRoot;
        try
        {
            Directory.CreateDirectory(folder);
            RunFolderShell(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText = T("JoyPro cannot open {0}: {1}", folder, UiErrors.Text(ex));
        }
    }

    // Uses `target` for JoyPro's files (or its data) from now on and moves what is in the old place; the open profile
    // follows when it moved along. True when JoyPro can write there.
    internal async Task<bool> MoveJoyProFilesAsync(JoyProFolderKind kind, string target)
    {
        FolderProbe probe = await Task.Run(() => JoyProFolders.Probe(target));
        if (!probe.Ok)
        {
            JoyProFolderCheck check = new(kind, PurposeOf(kind), probe.Folder, probe);
            StatusText = FolderProblemText(check).Replace(Environment.NewLine, " ") + " " + T("Pick another folder.");
            WarningRequested?.Invoke(StatusText);
            return false;
        }
        string oldRoot = kind == JoyProFolderKind.Data ? JoyProFolders.DataRoot : JoyProFolders.DocumentsRoot;
        string newRoot = probe.Folder;
        DataMigrationResult moved;
        try
        {
            moved = await Task.Run(() => JoyProFolders.UseFolder(kind, newRoot));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText = T("JoyPro could not remember the new folder: {0}", UiErrors.Text(ex));
            return false;
        }
        writableFolders.Clear();
        UiErrors.ForgetTold();
        writableFolders[newRoot] = DateTime.UtcNow;
        // The open profile and the last one moved along: JoyPro opens them from the new place.
        string? NewPlace(string? path)
        {
            if (string.IsNullOrWhiteSpace(path) || !JoyProFolders.IsInside(path, oldRoot))
                return null;
            string relative = Path.GetRelativePath(oldRoot, path);
            string candidate = Path.Combine(newRoot, relative);
            return File.Exists(candidate) ? candidate : null;
        }
        if (kind == JoyProFolderKind.Documents)
        {
            if (NewPlace(ProfilePath) is { } profile)
                ProfilePath = profile;
            if (NewPlace(LastProfilePath) is { } last)
                RememberLastProfilePath(last);
        }
        OnPropertyChanged(nameof(JoyProFilesFolder));
        OnPropertyChanged(nameof(JoyProFilesFolderNote));
        string summary = moved.Moved > 0 ? T("{0} moved there.", moved.Moved) : string.Empty;
        if (moved.Left.Count > 0)
            summary += " " + T("{0} could not move (in use); they stay in {1}.", moved.Left.Count, oldRoot);
        StatusText = (kind == JoyProFolderKind.Data
            ? T("JoyPro keeps its data in {0} from now on. Start JoyPro again so all its parts use it.", newRoot)
            : T("JoyPro keeps your profiles and its files in {0} from now on.", newRoot)) + (summary.Length > 0 ? " " + summary.Trim() : string.Empty);
        return true;
    }

    private void RunFolderShell(string target)
    {
        if (FolderShellAction != null)
        {
            FolderShellAction(target);
            return;
        }
        OpenExternal(target);
    }

    // "Start as administrator": a plain permission problem (never Controlled folder access). Windows asks (UAC); this
    // JoyPro closes, the new one waits until it is gone.
    private void RestartElevated()
    {
        string exe = Environment.ProcessPath ?? string.Empty;
        if (FolderShellAction != null)
        {
            FolderShellAction("runas:" + exe);
            return;
        }
        if (exe.Length == 0)
            return;
        try
        {
            ExternalProcess.Start(new ProcessStartInfo(exe)
            {
                UseShellExecute = true,
                Verb = "runas",
                Arguments = StartupOptions.WaitForPreviousArgument + " " + Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture)
            })?.Dispose();
            ShutdownRequested?.Invoke();
        }
        catch (Exception ex)
        {
            // The user said no to Windows' question.
            StatusText = T("JoyPro was not started as administrator ({0}).", UiErrors.Text(ex));
        }
    }
}
