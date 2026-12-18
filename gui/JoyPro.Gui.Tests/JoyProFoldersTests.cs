using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using JoyPro.Gui.Services;
using JoyPro.Gui.ViewModels;
using JoyPro.Logging;
using Xunit;

namespace JoyPro.Gui.Tests;

// When Windows does not let JoyPro write its folders (2.7.7; a tester on 2.7.6 could not save anything, even as
// administrator: Controlled folder access protected Documents, every save ended in "Could not find file
// ...\Documents\JoyPro"). Simulated refused folders (a probe that says "blocked" / "access-denied", a real deny rule on
// a temp folder), never the real Documents: the one plain question, its answers (the suggested folder, another folder,
// Windows Security, administrator only when it helps), the move of the files, the engine's "[engine-write-blocked]"
// line, the redirected Documents (the known folder, never %USERPROFILE%\Documents) and the kneeboard choice that
// survives a restart. JOYPRO_DATA_DIR is this class's own temp folder (collection JoyProDataDir).
[SupportedOSPlatform("windows")]
[Collection("JoyProDataDir")]
public sealed class JoyProFoldersTests : IDisposable
{
    private readonly string temp = Path.Combine(TestEnvironment.SandboxRoot, "folders-" + Guid.NewGuid().ToString("N"));
    private readonly string? dataBefore = Environment.GetEnvironmentVariable("JOYPRO_DATA_DIR");
    private readonly string data;

    public JoyProFoldersTests()
    {
        data = Path.Combine(temp, "data");
        Directory.CreateDirectory(data);
        Environment.SetEnvironmentVariable("JOYPRO_DATA_DIR", data);
        JoyProLocations.Reset();
    }

    public void Dispose()
    {
        JoyProFolders.ProbeOverride = null;
        JoyProFolders.ElevatedOverride = null;
        JoyProLocations.ControlledFolderAccessOverride = null;
        Environment.SetEnvironmentVariable("JOYPRO_DATA_DIR", dataBefore);
        JoyProLocations.Reset();
        try
        {
            Directory.Delete(temp, true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static MainWindowViewModel Vm(IEngineCliClient? engine = null) =>
        new(engine ?? new NoviceGuiTests.NoviceFakeEngine(), new AxisTuningFakeCapture(), loadPersistedUiSettings: false) { EnginePath = typeof(MainWindowViewModel).Assembly.Location };

    // JoyPro's files are in `old` (a choice made before), and Windows refuses every write there.
    private string BlockedOldFolder(string problem = "blocked", bool cfa = true)
    {
        string old = Path.Combine(temp, "old-documents");
        Directory.CreateDirectory(Path.Combine(old, "profiles"));
        File.WriteAllText(Path.Combine(old, "profiles", "My profile.pr0file"), "profile");
        File.WriteAllText(Path.Combine(old, "profiles", "Second.pr0file"), "second");
        JoyProLocations.Write(new LocationChoice { DocumentsFolder = old });
        JoyProFolders.ProbeOverride = folder => JoyProFolders.IsInside(folder, old)
            ? new FolderProbe { Folder = folder, Problem = problem, ErrorCode = problem == "blocked" ? 2 : 5, LikelyControlledFolderAccess = cfa, IsProtectedFolder = cfa, Detail = "refused" }
            : JoyProLocations.Probe(folder);
        return old;
    }

    private static Func<IReadOnlyList<JoyProFolderCheck>> ProfilesCheck(string old) =>
        () => [new JoyProFolderCheck(JoyProFolderKind.Documents, "Profiles", Path.Combine(old, "profiles"), JoyProFolders.Probe(Path.Combine(old, "profiles")))];

    [Fact]
    public async Task StartCheck_BlockedDocuments_AsksOnce_ThenUsesTheSafeFolder_AndTheProfilesMoveAlong()
    {
        string old = BlockedOldFolder();
        MainWindowViewModel vm = Vm();
        vm.FolderChecker = ProfilesCheck(old);
        vm.ProfilePath = Path.Combine(old, "profiles", "My profile.pr0file");
        List<ConfirmRequest> asked = [];
        vm.ConfirmHandler = r =>
        {
            asked.Add(r);
            return Task.FromResult(true);
        };

        Assert.True(await vm.CheckJoyProFoldersAsync());

        ConfirmRequest question = Assert.Single(asked);
        Assert.Equal("JoyPro cannot save its files", question.Title);
        Assert.Equal("Use the suggested folder", question.ConfirmLabel);
        Assert.Contains(data, question.Message);
        Assert.Equal("Pick another folder...", question.SecondaryLabel);
        Assert.Equal("Open Windows Security", question.ThirdLabel);
        Assert.Equal("Not now", question.CancelLabel);
        Assert.Contains("Controlled folder access", question.Message);
        Assert.Contains("even when JoyPro runs as administrator", question.Message);
        Assert.DoesNotContain("   at ", question.Message);

        // The safe folder is JoyPro's data folder; the profiles moved there, the open one follows.
        Assert.Equal(Path.GetFullPath(data), JoyProFolders.DocumentsRoot);
        Assert.Equal("profile", File.ReadAllText(Path.Combine(data, "profiles", "My profile.pr0file")));
        Assert.Equal("second", File.ReadAllText(Path.Combine(data, "profiles", "Second.pr0file")));
        Assert.False(File.Exists(Path.Combine(old, "profiles", "My profile.pr0file")));
        Assert.Equal(Path.Combine(Path.GetFullPath(data), "profiles", "My profile.pr0file"), vm.ProfilePath);
        Assert.Contains("\"DocumentsFolder\"", File.ReadAllText(Path.Combine(data, JoyProLocations.FileName)));
        Assert.Contains(Path.GetFullPath(data), vm.StatusText);

        // Remembered: a new start reads the choice (location.json), the next check asks nothing.
        JoyProLocations.Reset();
        Assert.Equal(Path.GetFullPath(data), JoyProFolders.DocumentsRoot);
        MainWindowViewModel next = Vm();
        next.ConfirmHandler = r =>
        {
            asked.Add(r);
            return Task.FromResult(true);
        };
        Assert.True(await next.CheckJoyProFoldersAsync());
        Assert.Single(asked);
    }

    [Fact]
    public async Task WindowsSecurity_OpensRansomwareProtection_AndChangesNothing_NotNow_ChangesNothing()
    {
        string old = BlockedOldFolder();
        List<string> opened = [];
        MainWindowViewModel vm = Vm();
        vm.FolderChecker = ProfilesCheck(old);
        vm.FolderShellAction = opened.Add;
        vm.ConfirmHandler = r =>
        {
            r.ThirdChosen = true;
            return Task.FromResult(true);
        };
        Assert.False(await vm.CheckJoyProFoldersAsync());
        Assert.Equal(["windowsdefender://ransomwareprotection"], opened);
        Assert.Equal(Path.GetFullPath(old), Path.GetFullPath(JoyProFolders.DocumentsRoot));

        vm.ConfirmHandler = _ => Task.FromResult(false);
        Assert.False(await vm.CheckJoyProFoldersAsync());
        Assert.Equal(Path.GetFullPath(old), Path.GetFullPath(JoyProFolders.DocumentsRoot));
        Assert.Contains("Controlled folder access", vm.StatusText);
        Assert.True(File.Exists(Path.Combine(old, "profiles", "My profile.pr0file")));
    }

    [Fact]
    public async Task Administrator_IsOfferedOnlyWhenItHelps()
    {
        ConfirmRequest? asked = null;
        async Task<string> ThirdFor(string problem, bool cfa, bool elevated)
        {
            asked = null;
            JoyProFolders.ElevatedOverride = () => elevated;
            string old = BlockedOldFolder(problem, cfa);
            MainWindowViewModel vm = Vm();
            vm.FolderChecker = ProfilesCheck(old);
            vm.ConfirmHandler = r =>
            {
                asked = r;
                return Task.FromResult(false);
            };
            await vm.CheckJoyProFoldersAsync();
            return asked!.ThirdLabel;
        }

        Assert.Equal("Start as administrator", await ThirdFor("access-denied", cfa: false, elevated: false));
        Assert.Equal(string.Empty, await ThirdFor("access-denied", cfa: false, elevated: true));
        // Controlled folder access blocks administrators too: Windows Security instead.
        Assert.Equal("Open Windows Security", await ThirdFor("blocked", cfa: true, elevated: false));
        Assert.Equal(string.Empty, await ThirdFor("missing-drive", cfa: false, elevated: false));
        Assert.Contains("not there", asked!.Message);
    }

    [Fact]
    public async Task PickAnotherFolder_UsesThePickedOne_AndAnUnwritablePickIsRefused()
    {
        string old = BlockedOldFolder();
        string picked = Path.Combine(temp, "picked");
        MainWindowViewModel vm = Vm();
        vm.FolderChecker = ProfilesCheck(old);
        vm.FolderPickHandler = (_, _) => Task.FromResult<string?>(picked);
        vm.ConfirmHandler = r =>
        {
            r.SecondaryChosen = true;
            return Task.FromResult(true);
        };
        Assert.True(await vm.CheckJoyProFoldersAsync());
        Assert.Equal(Path.GetFullPath(picked), JoyProFolders.DocumentsRoot);
        Assert.True(File.Exists(Path.Combine(picked, "profiles", "My profile.pr0file")));
        Assert.Equal(Path.Combine(Path.GetFullPath(picked), "profiles"), Path.GetFullPath(Path.Combine(JoyProFolders.DocumentsRoot, "profiles")));

        // A pick Windows refuses too: nothing changes, the status says why.
        string refused = Path.Combine(temp, "old-documents", "inside");
        Assert.False(await vm.MoveJoyProFilesAsync(JoyProFolderKind.Documents, refused));
        Assert.Equal(Path.GetFullPath(picked), JoyProFolders.DocumentsRoot);
        Assert.Contains("Pick another folder.", vm.StatusText);
    }

    // The engine refused a write ("[engine-write-blocked] <problem> <folder>" on stderr): the same question.
    [Fact]
    public async Task EngineWriteBlockedLine_AsksTheFolderQuestion()
    {
        string old = BlockedOldFolder();
        MainWindowViewModel vm = Vm();
        ConfirmRequest? asked = null;
        vm.ConfirmHandler = r =>
        {
            asked = r;
            return Task.FromResult(false);
        };
        await vm.OfferFolderFixAfterEngineFailureAsync("engine error: Windows did not let JoyPro write\n[engine-write-blocked] blocked " + Path.Combine(old, "profiles") + "\n");
        Assert.NotNull(asked);
        Assert.Contains(Path.Combine(old, "profiles"), asked!.Message);
        Assert.Equal(JoyProFolderKind.Documents, vm.FolderKindOf(Path.Combine(old, "profiles")));

        asked = null;
        await vm.OfferFolderFixAfterEngineFailureAsync("engine error: something else\n");
        Assert.Null(asked);
    }

    // Before a save into a folder Windows refuses: asked first, the engine does not run.
    [Fact]
    public async Task SaveIntoARefusedFolder_AsksBeforeTheEngineRuns()
    {
        string old = BlockedOldFolder();
        NoviceGuiTests.NoviceFakeEngine engine = new();
        MainWindowViewModel vm = Vm(engine);
        vm.ProfilePath = Path.Combine(old, "profiles", "My profile.pr0file");
        int asked = 0;
        vm.ConfirmHandler = _ =>
        {
            asked++;
            return Task.FromResult(false);
        };
        Assert.False(await vm.EnsureCanWriteAsync(Path.Combine(old, "profiles")));
        Assert.Equal(1, asked);
        // A folder JoyPro may write is checked once and remembered for a while.
        string fine = Path.Combine(temp, "fine");
        Assert.True(await vm.EnsureCanWriteAsync(fine));
        Assert.True(Directory.Exists(fine));
        Assert.Empty(Directory.GetFiles(fine));
        Assert.Equal(1, asked);
    }

    // A real refused folder (a deny rule on a temp folder) and the classification of Windows' errors.
    [Fact]
    public void Probe_RealDeniedFolder_IsAccessDenied_AndLeavesNoFile_ErrorsAreClassified()
    {
        string ok = Path.Combine(temp, "writable");
        FolderProbe fine = JoyProLocations.Probe(ok);
        Assert.True(fine.Ok);
        Assert.Empty(Directory.GetFileSystemEntries(ok));

        string locked = Path.Combine(temp, "locked");
        Directory.CreateDirectory(locked);
        string me = System.Security.Principal.WindowsIdentity.GetCurrent().Name;
        System.Security.AccessControl.DirectorySecurity security = new DirectoryInfo(locked).GetAccessControl();
        System.Security.AccessControl.FileSystemAccessRule deny = new(me,
            System.Security.AccessControl.FileSystemRights.Write | System.Security.AccessControl.FileSystemRights.AppendData | System.Security.AccessControl.FileSystemRights.CreateDirectories,
            System.Security.AccessControl.InheritanceFlags.ContainerInherit | System.Security.AccessControl.InheritanceFlags.ObjectInherit,
            System.Security.AccessControl.PropagationFlags.None, System.Security.AccessControl.AccessControlType.Deny);
        security.AddAccessRule(deny);
        new DirectoryInfo(locked).SetAccessControl(security);
        try
        {
            JoyProLocations.ControlledFolderAccessOverride = () => false;
            FolderProbe refused = JoyProLocations.Probe(Path.Combine(locked, "profiles"));
            Assert.False(refused.Ok);
            Assert.Equal("access-denied", refused.Problem);
            JoyProFolders.ElevatedOverride = () => false;
            Assert.True(JoyProFolders.AdministratorWouldHelp(refused));
            Assert.Contains("no write permission", JoyProLocations.Explain(refused));
        }
        finally
        {
            security.RemoveAccessRule(deny);
            new DirectoryInfo(locked).SetAccessControl(security);
        }

        // ERROR_FILE_NOT_FOUND on a folder whose parent is there: how Controlled folder access shows (2.7.6's log).
        JoyProLocations.ControlledFolderAccessOverride = () => true;
        FolderProbe blocked = new() { Folder = Path.Combine(temp, "Documents", "JoyPro2") };
        JoyProLocations.Classify(blocked, new FileNotFoundException("Could not find file '" + blocked.Folder + "'."));
        Assert.Equal("blocked", blocked.Problem);
        Assert.True(blocked.LikelyControlledFolderAccess);
        Assert.False(JoyProFolders.AdministratorWouldHelp(blocked));
        Assert.Contains("Controlled folder access", JoyProLocations.Explain(blocked));
        Assert.Equal(Path.Combine(temp, "Documents", "JoyPro2"), JoyProLocations.FolderOf(new FileNotFoundException("Could not find file '" + Path.Combine(temp, "Documents", "JoyPro2") + "'.")));

        FolderProbe gone = new() { Folder = @"Q:\NotThere\JoyPro2" };
        JoyProLocations.Classify(gone, new DirectoryNotFoundException("Could not find a part of the path."));
        Assert.Equal("missing-drive", gone.Problem);
    }

    // location.json keeps any path (backslashes, quotes) and both choices.
    [Fact]
    public void LocationChoice_RoundTrips()
    {
        JoyProLocations.Write(new LocationChoice { DocumentsFolder = @"D:\My ""Files""\JoyPro2", DataFolder = @"E:\JoyPro data" });
        JoyProLocations.Reset();
        LocationChoice read = JoyProLocations.Read();
        Assert.Equal(@"D:\My ""Files""\JoyPro2", read.DocumentsFolder);
        Assert.Equal(@"E:\JoyPro data", read.DataFolder);
        Assert.Equal(@"D:\My ""Files""\JoyPro2", JoyProLocations.DocumentsRoot(@"C:\Users\x\Documents"));
        // With JOYPRO_DATA_DIR (tests, portable setups) the data folder stays that one.
        Assert.Equal(data, JoyProDataFolder.Root());
        JoyProLocations.Write(new LocationChoice());
        Assert.Equal(Path.Combine(@"C:\Users\x\Documents", "JoyPro2"), JoyProLocations.DocumentsRoot(@"C:\Users\x\Documents"));
    }

    // Documents moved to OneDrive or another drive: JoyPro follows the Documents known folder (the sandbox stands in for
    // it here), and no code builds the Documents folder from %USERPROFILE%.
    [Fact]
    public void RedirectedDocuments_TheDefaultFollowsTheKnownFolder_NeverUserProfileDocuments()
    {
        Assert.Equal(Path.Combine(UserFolders.Get(Environment.SpecialFolder.MyDocuments), "JoyPro2"), JoyProFolders.DefaultDocumentsRoot);
        Assert.Equal(Path.Combine(UserFolders.Get(Environment.SpecialFolder.MyDocuments), "JoyPro2", "Problem Reports"), ProblemReporter.DefaultFolder);

        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "JoyPro.sln")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        string repo = dir!.FullName;
        Regex userProfileDocuments = new(@"(GetEnvironmentVariable\(\s*""USERPROFILE""\s*\)|SpecialFolder\.UserProfile\))[^;\n]{0,160}""Documents""", RegexOptions.Compiled);
        List<string> found = [];
        foreach (string file in Directory.EnumerateFiles(Path.Combine(repo, "engine"), "*.cs", SearchOption.AllDirectories)
                     .Concat(Directory.EnumerateFiles(Path.Combine(repo, "gui", "JoyPro.Gui"), "*.cs", SearchOption.AllDirectories)))
        {
            if (file.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar) || file.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar))
                continue;
            if (userProfileDocuments.IsMatch(File.ReadAllText(file)))
                found.Add(file);
        }
        Assert.Empty(found);
    }

    [Fact]
    public void ExportPage_KneeboardTarget_SurvivesARestart()
    {
        MainWindowViewModel first = new(new NoviceGuiTests.NoviceFakeEngine(), new AxisTuningFakeCapture(), loadPersistedUiSettings: true);
        Assert.False(first.ExportKneeboardWithGames);
        first.ExportKneeboardWithGames = true;
        MainWindowViewModel second = new(new NoviceGuiTests.NoviceFakeEngine(), new AxisTuningFakeCapture(), loadPersistedUiSettings: true);
        Assert.True(second.ExportKneeboardWithGames);
    }

    // (2.7.16) A tester's PC let the app write in Documents and the engine not (Controlled folder access decides per
    // program). The suggestion is the first folder both can write: the data folder, the user folder, %PUBLIC%.
    [Fact]
    public async Task SuggestedFolder_IsOneTheEngineCanWriteToo_ElseTheNextCandidate()
    {
        string old = BlockedOldFolder();
        List<string> candidates = JoyProFolders.SafeFolderCandidates(JoyProFolderKind.Documents);
        Assert.Equal(3, candidates.Count);
        Assert.Equal(Path.GetFullPath(data).TrimEnd('\\'), Path.GetFullPath(candidates[0]).TrimEnd('\\'));
        Assert.EndsWith(Path.Combine("Public", "JoyPro2"), candidates[2]);
        Assert.Single(JoyProFolders.SafeFolderCandidates(JoyProFolderKind.Data));

        // The engine may not write the data folder: the user folder.
        ProbeEngine engine = new(candidates[0]);
        MainWindowViewModel vm = Vm(engine);
        Assert.Equal(candidates[1], await vm.SafeFolderAsync(JoyProFolderKind.Documents));
        Assert.Equal(new[] { candidates[0], candidates[1] }, engine.Probed);

        // The app may not write the user folder either: %PUBLIC%.
        Func<string, FolderProbe>? before = JoyProFolders.ProbeOverride;
        JoyProFolders.ProbeOverride = folder => string.Equals(folder, candidates[1], StringComparison.OrdinalIgnoreCase)
            ? new FolderProbe { Folder = folder, Problem = "blocked", ErrorCode = 2 }
            : before!(folder);
        Assert.Equal(candidates[2], await vm.SafeFolderAsync(JoyProFolderKind.Documents));

        // The engine refuses every one: no suggestion (the question then offers "Pick another folder...").
        engine.Refused.AddRange(candidates);
        Assert.Null(await vm.SafeFolderAsync(JoyProFolderKind.Documents));
        Assert.True(Directory.Exists(old));
    }

    // Answers "engine folders probe" (blocked for the refused folders), everything else like the novice fake.
    private sealed class ProbeEngine(params string[] refused) : IEngineCliClient
    {
        private readonly NoviceGuiTests.NoviceFakeEngine inner = new();
        public List<string> Refused { get; } = [.. refused];
        public List<string> Probed { get; } = [];

        public Task<JoyPro.Gui.Models.EngineCommandResult> RunAsync(string engineExePath, IReadOnlyList<string> arguments, CancellationToken cancellationToken = default)
        {
            if (arguments.Count < 2 || arguments[0] != "folders")
                return inner.RunAsync(engineExePath, arguments, cancellationToken);
            List<string> lines = [];
            foreach (string folder in arguments.Skip(2).Where(a => !a.StartsWith("--", StringComparison.Ordinal)))
            {
                Probed.Add(folder);
                lines.Add((Refused.Contains(folder, StringComparer.OrdinalIgnoreCase) ? "blocked " : "ok ") + folder);
            }
            return Task.FromResult(new JoyPro.Gui.Models.EngineCommandResult { ExitCode = lines.Any(l => l.StartsWith("blocked", StringComparison.Ordinal)) ? 1 : 0, StandardOutput = string.Join("\n", lines), Arguments = arguments });
        }
    }
}
