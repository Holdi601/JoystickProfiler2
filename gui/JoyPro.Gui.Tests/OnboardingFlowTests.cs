using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using JoyPro.Gui.Services.Help;
using JoyPro.Gui.ViewModels;
using Xunit;
using Xunit.Abstractions;

namespace JoyPro.Gui.Tests;

// A brand-new user (no JoyPro data, no profile) with the REAL engine: DCS and Elite Dangerous "installed" in temp folders
// (engine games install set / games config set into a fresh JOYPRO_DATA_DIR), DCS with binds of the user's own, a
// stick + throttle + pedals (engine\tests\fixtures\autoassign-matrix\stick-throttle-pedals.tsv as JOYPRO_FAKE_DEVICES), in
// the write sandbox. The whole lay-it-out wizard from "no profile" to its end, then save, export and the other pages:
// no engine call may ever run without a profile path (owner list 2026-11-28 item 4).
[SupportedOSPlatform("windows")]
public sealed class OnboardingFlowTests(ITestOutputHelper output)
{
    private const string NoProfileText = "No profile is open yet";

    // Owner list item 4 (and 12, 19): no profile, the whole wizard. Where the profile is saved is asked on the first
    // screen and the profile exists before the devices are read; DCS's own binds are kept (imported), Elite gets a layout;
    // after Apply the last screen writes Elite, makes PNG and PDF pictures, Done; then save, export and every page work
    // without a single engine call that lacks the profile.
    [Fact]
    public async Task WholeWizardFromNoProfile_ThenSaveExportAndEveryPageWork()
    {
        using NewUserWorld world = NewUserWorld.Create();
        Assert.False(world.Missing, "Build the engine first (engine/bin/x64/" + TestEngine.Configuration + "/engine.exe).");
        MainWindowViewModel vm = world.NewVm();
        List<string> statuses = RecordStatuses(vm);
        Assert.False(vm.HasProfile);
        Assert.True(vm.ShowsNoProfileChoice);
        await vm.RefreshGameCardsCommand.ExecuteAsync(null);

        SetupWizardViewModel wizard = vm.CreateSetupWizard(["DCS", "EliteDangerous"]);
        // 1 games: where to save (a suggestion in the profiles folder), and what to do with DCS's own binds.
        Assert.True(wizard.AsksProfileTarget);
        Assert.StartsWith(world.Profiles, wizard.ProfileTarget, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(wizard.ProfileTarget), "nothing is made before the user goes on");
        await wizard.LookAtGameBindsAsync();
        SetupGameChoice dcs = wizard.Games.Single(g => g.GameId == "DCS");
        Assert.True(dcs.AsksAboutBinds, "DCS has binds of the user's own");
        Assert.False(wizard.Games.Single(g => g.GameId == "EliteDangerous").AsksAboutBinds);
        Assert.True(dcs.KeepsBinds, "keeping them is the safe default");
        string target = Path.Combine(world.Root, "My stuff", "Pilot.pr0file");
        wizard.ProfileTarget = target;

        await wizard.NextCommand.ExecuteAsync(null);
        Assert.True(wizard.IsDevicesStep, wizard.Status);
        Assert.True(File.Exists(target), "the profile exists before any work that needs it");
        Assert.Equal(target, vm.ProfilePath, ignoreCase: true);
        Assert.False(wizard.AsksProfileTarget);
        Assert.True(dcs.Imported, "Keep my binds: the game's binds came into JoyPro");
        Assert.Contains(world.Engine.Calls, c => Seq(c, "dcs", "import"));
        int imported = vm.AllRelationsForTests().Count;
        Assert.True(imported > 0, "the DCS binds are relations now");

        await wizard.NextCommand.ExecuteAsync(null);
        await wizard.NextCommand.ExecuteAsync(null);
        await wizard.NextCommand.ExecuteAsync(null);
        Assert.True(wizard.IsReviewStep, wizard.Status);
        Assert.False(wizard.ShowsFinish);
        await wizard.ApplyCommand.ExecuteAsync(null);
        Assert.True(wizard.Applied, wizard.Status);
        // The last screen: saved where, write per game, pictures, Done.
        Assert.True(wizard.ShowsFinish);
        Assert.True(wizard.ShowsFinishPanel);
        Assert.False(wizard.ShowsApply);
        Assert.Contains("Pilot", wizard.ProfileSavedText);
        Assert.Equal(["DCS", "EliteDangerous"], wizard.WriteGames.Select(g => g.GameId).ToArray());
        SetupWriteGameItem elite = wizard.WriteGames.Single(g => g.GameId == "EliteDangerous");
        await wizard.WriteOneGameCommand.ExecuteAsync(elite);
        Assert.False(elite.Failed, elite.Result);
        Assert.Contains("backup", elite.Result);
        Assert.Contains(world.Engine.Calls, c => c.Contains("export") && c.Any(a => a.Contains("elite", StringComparison.OrdinalIgnoreCase)));

        await wizard.MakePicturesCommand.ExecuteAsync("png");
        Assert.True(wizard.HasPictures, wizard.PicturesResult);
        string[] pngs = Directory.GetFiles(wizard.PicturesFolder, "*.png", SearchOption.AllDirectories);
        Assert.True(pngs.Length >= 3, "a picture per device: " + wizard.PicturesResult);
        Assert.StartsWith(Path.Combine(world.Root, "My stuff"), wizard.PicturesFolder, StringComparison.OrdinalIgnoreCase);
        await wizard.MakePicturesCommand.ExecuteAsync("pdf");
        string pdf = Path.Combine(wizard.PicturesFolder, "Pilot.pdf");
        Assert.True(File.Exists(pdf), wizard.PicturesResult);
        Assert.StartsWith("%PDF", File.ReadAllText(pdf)[..4]);
        bool closed = false;
        wizard.CloseRequested += () => closed = true;
        wizard.FinishCommand.Execute(null);
        Assert.True(closed);
        Assert.Equal(UiStage.Start, vm.CurrentStage);
        Assert.False(vm.ShowsNoProfileChoice);

        // Nothing is blocked afterwards: save, the pages, an export of the whole profile.
        await vm.SaveProfileCommand.ExecuteAsync(null);
        foreach (UiStage stage in new[] { UiStage.Relations, UiStage.Binds, UiStage.Modifiers, UiStage.Layout, UiStage.Export, UiStage.Start })
        {
            vm.CurrentStage = stage;
            await Task.Delay(300);
        }
        await vm.RefreshBindsCommand.ExecuteAsync(null);
        Assert.True(vm.Binds.Count > imported, "the layout's binds are in the profile");
        output.WriteLine(string.Join(Environment.NewLine, statuses.Distinct()));
        Assert.Empty(vm.ProfileCommandsWithoutProfile);
        Assert.DoesNotContain(statuses, s => s.Contains(NoProfileText, StringComparison.Ordinal));
    }

    // The quick path ("Get me going as quickly as possible", "Lay it out for me"): its first card asks where to save and
    // what to do with DCS's own binds; "Ignore this game" leaves DCS out of the layout (nothing of DCS is read or planned).
    [Fact]
    public async Task QuickPath_AsksWhereToSave_IgnoreLeavesTheGameOut()
    {
        using NewUserWorld world = NewUserWorld.Create();
        Assert.False(world.Missing, "Build the engine first.");
        MainWindowViewModel vm = world.NewVm();
        List<string> statuses = RecordStatuses(vm);
        await vm.RefreshGameCardsCommand.ExecuteAsync(null);
        await vm.StartQuickSetupAsync();
        SetupWizardViewModel wizard = vm.SetupWizard!;
        await QuickFlow.ToReviewAsync(wizard);
        Assert.True(wizard.QuickAsksStart, wizard.QuickSummary);
        Assert.Equal("Before JoyPro starts", wizard.StepHeading);
        Assert.True(wizard.AsksProfileTarget);
        Assert.Equal(["DCS"], wizard.GamesWithBindsQuestion.Select(g => g.GameId).ToArray());
        Assert.DoesNotContain(world.Engine.Calls, c => Seq(c, "setup", "devices"));
        wizard.GamesWithBindsQuestion.Single().IgnoresGame = true;
        // A bare name: the profiles folder, .pr0file added.
        wizard.ProfileTarget = "Quick pilot";
        await wizard.QuickStartNextCommand.ExecuteAsync(null);
        await QuickFlow.ToReviewAsync(wizard);
        Assert.False(wizard.QuickAsksStart);
        Assert.Equal(Path.Combine(world.Profiles, "Quick pilot.pr0file"), vm.ProfilePath, ignoreCase: true);
        Assert.True(File.Exists(vm.ProfilePath));
        Assert.True(wizard.IsReviewStep, wizard.Status + " / " + wizard.QuickSummary);
        Assert.Equal(["EliteDangerous"], wizard.ChosenGames);
        Assert.DoesNotContain(world.Engine.Calls, c => Seq(c, "dcs", "import"));
        Assert.Contains(world.Engine.Calls, c => Seq(c, "setup", "plan") && c.Contains("EliteDangerous") && !c.Contains("DCS") && !c.Any(a => a.Contains("DCS,", StringComparison.Ordinal)));
        await wizard.ApplyCommand.ExecuteAsync(null);
        Assert.True(wizard.Applied, wizard.Status);
        Assert.True(wizard.ShowsFinish);
        Assert.False(wizard.ShowsWriteGames, "the quick path keeps its one blue Write to my game");
        Assert.Empty(vm.ProfileCommandsWithoutProfile);
        Assert.DoesNotContain(statuses, s => s.Contains(NoProfileText, StringComparison.Ordinal));
    }

    // "Let JoyPro propose its own layout": the game is planned, its binds are not imported.
    [Fact]
    public async Task QuickPath_ProposeOwnLayout_PlansTheGameWithoutImport()
    {
        using NewUserWorld world = NewUserWorld.Create();
        Assert.False(world.Missing, "Build the engine first.");
        MainWindowViewModel vm = world.NewVm();
        await vm.RefreshGameCardsCommand.ExecuteAsync(null);
        await vm.StartQuickSetupAsync();
        SetupWizardViewModel wizard = vm.SetupWizard!;
        await QuickFlow.ToReviewAsync(wizard);
        Assert.True(wizard.QuickAsksStart);
        wizard.GamesWithBindsQuestion.Single().ProposesLayout = true;
        await wizard.QuickStartNextCommand.ExecuteAsync(null);
        await QuickFlow.ToReviewAsync(wizard);
        // DCS has many aircraft: the quick path asks which ones (one answer).
        Assert.True(wizard.IsReviewStep, wizard.Status + " / " + wizard.QuickSummary);
        Assert.Contains("DCS", wizard.ChosenGames);
        Assert.DoesNotContain(world.Engine.Calls, c => Seq(c, "dcs", "import"));
        Assert.Contains(world.Engine.Calls, c => Seq(c, "setup", "plan") && c.Any(a => a.Contains("DCS", StringComparison.Ordinal)));
    }

    // The welcome: three answers (the tour that fits this PC, the quick way, no tour).
    [Fact]
    public void Welcome_HasThreeAnswers()
    {
        MainWindowViewModel vm = new(new OkEngine(), new AxisTuningFakeCapture(), loadPersistedUiSettings: false) { EnginePath = typeof(MainWindowViewModel).Assembly.Location };
        vm.DevicesForWelcome = () => (true, false);
        vm.InstalledGamesForWelcome = () => ["DCS", "EliteDangerous"];
        vm.GamesWithoutBindsForWelcome = () => ["EliteDangerous"];
        vm.OpenWelcome();
        Assert.Equal([TourCatalog.Dcs, TourCatalog.Quick, TourCatalog.NoTour], vm.WelcomeOptions.Select(o => o.Id).ToArray());
        Assert.Equal(["Take the tour", "Get me going as quickly as possible", "I know JoyPro: just open it"], vm.WelcomeOptions.Select(o => o.Title).ToArray());
        // Games and a stick: the quick way is suggested, like the Start page's "Lay it out for me" (one recommendation).
        Assert.Equal(TourCatalog.Quick, vm.WelcomeOptions.Single(o => o.IsSelected).Id);
        Assert.True(vm.WelcomeOptions.Single(o => o.Id == TourCatalog.Quick).IsSuggested);

        // Nothing found yet: the newcomer's tour is the tour; the quick way is picked.
        vm.InstalledGamesForWelcome = () => [];
        vm.WelcomeOptions.Clear();
        vm.OpenWelcome();
        Assert.Equal([TourCatalog.Newcomer, TourCatalog.Quick, TourCatalog.NoTour], vm.WelcomeOptions.Select(o => o.Id).ToArray());
        Assert.Equal(TourCatalog.Quick, vm.WelcomeOptions.Single(o => o.IsSelected).Id);
    }

    // A new profile is made where the user said: a bare name goes into the profiles folder; a taken name is refused.
    [Fact]
    public async Task NewProfile_IsMadeWhereTheUserSaid()
    {
        string folder = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "profile-prompt-" + Guid.NewGuid().ToString("N")[..8]);
        string? before = Environment.GetEnvironmentVariable("JOYPRO_PROFILES_DIR");
        Environment.SetEnvironmentVariable("JOYPRO_PROFILES_DIR", Path.Combine(folder, "profiles"));
        try
        {
            OkEngine engine = new();
            MainWindowViewModel vm = new(engine, new AxisTuningFakeCapture(), loadPersistedUiSettings: false) { EnginePath = typeof(MainWindowViewModel).Assembly.Location };
            Assert.Equal(Path.Combine(folder, "profiles", "My profile.pr0file"), MainWindowViewModel.SuggestProfilePath());
            Assert.False(Directory.Exists(Path.Combine(folder, "profiles")), "a suggestion makes no folder");
            vm.ChooseNewProfileCommand.Execute(null);
            Assert.True(vm.IsProfilePromptOpen);
            Assert.Equal(MainWindowViewModel.SuggestProfilePath(), vm.ProfilePromptPath);
            vm.ProfilePromptPath = "Hornet";
            await vm.ConfirmProfilePromptCommand.ExecuteAsync(null);
            Assert.False(vm.IsProfilePromptOpen, vm.ProfilePromptError);
            Assert.Equal(Path.Combine(folder, "profiles", "Hornet.pr0file"), vm.ProfilePath);
            Assert.Contains(engine.Calls, c => Seq(c, "profile", "new") && c.Contains(vm.ProfilePath));
            Assert.Equal(UiStage.Relations, vm.CurrentStage);

            File.WriteAllText(Path.Combine(folder, "profiles", "Taken.pr0file"), "x");
            Assert.NotNull(await vm.CreateProfileAtAsync("Taken"));
            Assert.NotNull(await vm.CreateProfileAtAsync("   "));
            Assert.NotNull(await vm.CreateProfileAtAsync("bad<name"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("JOYPRO_PROFILES_DIR", before);
        }
    }

    // A new user's command lists in the background: a missing list is built (low priority, outside the app's queue),
    // the progress says which game, and the setup's steps that read the lists wait for it.
    [Fact]
    public async Task CommandLists_UpdateInTheBackground_TheSetupWaits()
    {
        OkEngine engine = new()
        {
            Answer = args => Seq(args, "db", "check-updates")
                ? "{\"Games\":[{\"Game\":\"WarThunder\",\"DisplayName\":\"War Thunder\",\"State\":\"no-catalog\",\"Message\":\"\",\"RefreshCommand\":\"engine warthunder refresh-db\"}]}"
                : "{}",
            Delay = args => Seq(args, "warthunder", "refresh-db") ? 600 : 0
        };
        MainWindowViewModel vm = new(engine, new AxisTuningFakeCapture(), loadPersistedUiSettings: false) { EnginePath = typeof(MainWindowViewModel).Assembly.Location };
        Task update = vm.UpdateCommandListsInBackground();
        await Task.Delay(200);
        Assert.True(vm.IsUpdatingCommandLists);
        Assert.Contains("War Thunder", vm.CommandListUpdateText);
        Assert.False(vm.IsBusy, "the app is not busy: the user can go on");
        Assert.Same(update, vm.UpdateCommandListsInBackground());
        vm.OpenSetupWizardFor(["WarThunder"]);
        SetupWizardViewModel wizard = vm.SetupWizard!;
        Task<EngineCommandResult?> aircraft = vm.RunSetupWizardEngineForTestsAsync(["setup", "aircraft", "--games", "WarThunder"]);
        await Task.Delay(100);
        Assert.False(aircraft.IsCompleted, "setup aircraft waits for the lists");
        Assert.StartsWith("Waiting for the command lists", wizard.Status);
        await update;
        await aircraft;
        Assert.False(vm.IsUpdatingCommandLists);
        Assert.Equal("The command lists of your games are up to date.", vm.CommandListUpdateText);
        int refresh = engine.Calls.FindIndex(c => Seq(c, "warthunder", "refresh-db"));
        int plan = engine.Calls.FindIndex(c => Seq(c, "setup", "aircraft"));
        Assert.True(refresh >= 0 && plan > refresh, "the list is built before the setup reads it");
    }

    // A DCS refresh that could not read some aircraft (luae.exe crashed in every attempt) still succeeds: the background
    // update shows one quiet line, no failure (2.7.7, a tester's "Command list update failed (exit code 1)").
    [Fact]
    public async Task CommandLists_KeptPreviousAircraft_OneQuietLine()
    {
        OkEngine engine = new()
        {
            Answer = args => Seq(args, "db", "check-updates")
                ? "{\"Games\":[{\"Game\":\"DCS\",\"DisplayName\":\"DCS World\",\"State\":\"game-updated\",\"Message\":\"\",\"RefreshCommand\":\"engine dcs refresh id\"}]}"
                : Seq(args, "dcs", "refresh", "id")
                    ? "{\"Action\":\"id\",\"KeptPrevious\":[\"UH-1H_Gunner\",\"Mi-24P_Gunner\",\"DCS default profiles\"],\"Warnings\":[],\"Errors\":[]}"
                    : "{}"
        };
        MainWindowViewModel vm = new(engine, new AxisTuningFakeCapture(), loadPersistedUiSettings: false) { EnginePath = typeof(MainWindowViewModel).Assembly.Location };
        await vm.UpdateCommandListsInBackground();
        Assert.Contains(engine.Calls, c => Seq(c, "dcs", "refresh", "id"));
        Assert.Equal("Aircraft that keep their previous command list: 3. The next update tries again.", vm.CommandListUpdateText);

        Assert.Equal(["F-14", "AJS37"], MainWindowViewModel.KeptPreviousAircraft("Planes Scanned: 80\r\nKept Previous: F-14, AJS37\r\nSteps:\r\n"));
        Assert.Empty(MainWindowViewModel.KeptPreviousAircraft("{\"Action\":\"id\",\"KeptPrevious\":[],\"Errors\":[]}"));
        Assert.Empty(MainWindowViewModel.KeptPreviousAircraft("{}"));
        Assert.Equal("Aircraft that keep their previous command list: 1. The next update tries again.", MainWindowViewModel.KeptPreviousLine(1));
    }

    private static List<string> RecordStatuses(MainWindowViewModel vm)
    {
        List<string> statuses = [];
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.StatusText))
                lock (statuses)
                    statuses.Add(vm.StatusText);
        };
        return statuses;
    }

    internal static bool Seq(IReadOnlyList<string> args, params string[] words)
    {
        for (int i = 0; i + words.Length <= args.Count; i++)
        {
            bool all = true;
            for (int j = 0; j < words.Length && all; j++)
                all = string.Equals(args[i + j], words[j], StringComparison.OrdinalIgnoreCase);
            if (all)
                return true;
        }
        return false;
    }

    // Answers every engine call with exit code 0 (Answer: the output, Delay: ms before it answers); records the calls.
    private sealed class OkEngine : IEngineCliClient
    {
        public List<IReadOnlyList<string>> Calls { get; } = [];
        public Func<IReadOnlyList<string>, string>? Answer { get; init; }
        public Func<IReadOnlyList<string>, int>? Delay { get; init; }

        public async Task<EngineCommandResult> RunAsync(string engineExePath, IReadOnlyList<string> arguments, CancellationToken cancellationToken = default)
        {
            lock (Calls)
                Calls.Add(arguments.ToArray());
            int delay = Delay?.Invoke(arguments) ?? 0;
            if (delay > 0)
                await Task.Delay(delay, cancellationToken);
            return new EngineCommandResult { ExitCode = 0, StandardOutput = Answer?.Invoke(arguments) ?? "{}", StandardError = string.Empty, Arguments = arguments.ToArray(), Duration = TimeSpan.FromMilliseconds(1) };
        }
    }


    // The temp world of a new user: data folder, sandbox, fake game installs with their config folders.
    internal sealed class NewUserWorld : IDisposable
    {
        public string Root { get; private init; } = string.Empty;
        public string Data => Path.Combine(Root, "data");
        public string Profiles => Path.Combine(Root, "Documents", "JoyPro2", "profiles");
        public string DcsSaved => Path.Combine(Root, "saved", "DCS");
        public string EliteBinds => Path.Combine(Root, "elite-options", "Custom.4.2.binds");
        public RealEngine Engine { get; private init; } = null!;
        public bool Missing { get; private init; }
        private string? oldProfilesDir;

        // devices: a file of fixtures\autoassign-matrix or a full path; dcsFixture: the Saved Games folder of the fixtures;
        // renameDevices: the device names of the fixture's bind files -> the names of this device set.
        public static NewUserWorld Create(string devices = "stick-throttle-pedals.tsv", string dcsFixture = "dcs-saved-games", IReadOnlyDictionary<string, string>? renameDevices = null)
        {
            string? exe = FindRepoFile(Path.Combine("engine", "bin", "x64", TestEngine.Configuration, "engine.exe"));
            string? fixtures = FindRepoDir(Path.Combine("engine", "tests", "fixtures"));
            if (exe == null || fixtures == null)
                return new NewUserWorld { Missing = true };
            string root = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "onboarding-" + Guid.NewGuid().ToString("N")[..10]);
            Directory.CreateDirectory(root);
            NewUserWorld world = new()
            {
                Root = root,
                Engine = new RealEngine(exe, Path.IsPathRooted(devices) ? devices : Path.Combine(fixtures, "autoassign-matrix", devices), Path.Combine(root, "data"))
            };
            Directory.CreateDirectory(world.Data);
            // DCS: an install folder with its marker, Saved Games with binds of the user's own (A-10C).
            Directory.CreateDirectory(Path.Combine(root, "games", "DCS", "bin"));
            File.WriteAllText(Path.Combine(root, "games", "DCS", "bin", "DCS.exe"), string.Empty);
            CopyDirectory(Path.Combine(fixtures, dcsFixture), world.DcsSaved);
            foreach (string file in renameDevices == null ? [] : Directory.GetFiles(world.DcsSaved, "*.diff.lua", SearchOption.AllDirectories))
            {
                string name = Path.GetFileName(file)[..^".diff.lua".Length];
                if (renameDevices!.TryGetValue(name, out string? other))
                    File.Move(file, Path.Combine(Path.GetDirectoryName(file)!, other + ".diff.lua"));
            }
            // Elite Dangerous: an install folder and its binds file.
            Directory.CreateDirectory(Path.Combine(root, "games", "Elite"));
            Directory.CreateDirectory(Path.GetDirectoryName(world.EliteBinds)!);
            File.Copy(Path.Combine(fixtures, "elite", "Custom.4.2.binds"), world.EliteBinds);
            foreach (string[] args in new[]
                     {
                         new[] { "games", "install", "set", "DCS", Path.Combine(root, "games", "DCS") },
                         new[] { "games", "config", "set", "DCS", world.DcsSaved },
                         new[] { "games", "install", "set", "EliteDangerous", Path.Combine(root, "games", "Elite") },
                         new[] { "games", "config", "set", "EliteDangerous", world.EliteBinds }
                     })
            {
                EngineCommandResult r = world.Engine.RunReal(args).GetAwaiter().GetResult();
                if (r.ExitCode != 0)
                    throw new InvalidOperationException(string.Join(" ", args) + ": " + r.StandardError);
            }
            world.oldProfilesDir = Environment.GetEnvironmentVariable("JOYPRO_PROFILES_DIR");
            Environment.SetEnvironmentVariable("JOYPRO_PROFILES_DIR", world.Profiles);
            return world;
        }

        public MainWindowViewModel NewVm()
        {
            MainWindowViewModel vm = new(Engine, new AxisTuningFakeCapture(), loadPersistedUiSettings: false)
            {
                EnginePath = Engine.Exe,
                ConfirmHandler = _ => Task.FromResult(true)
            };
            // The GUI's own game paths point at the temp world (never the PC's Saved Games).
            vm.DcsSavedGamesPath = DcsSaved;
            vm.ImportDcsPath = DcsSaved;
            vm.ExportDcsPath = Path.Combine(Root, "export", "DCS");
            Directory.CreateDirectory(vm.ExportDcsPath);
            return vm;
        }

        public void Dispose()
        {
            Environment.SetEnvironmentVariable("JOYPRO_PROFILES_DIR", oldProfilesDir);
            try
            {
                if (Root.Length > 0 && Directory.Exists(Root))
                    Directory.Delete(Root, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A file still open by an engine that ends a moment later: the temp folder stays.
            }
        }

        private static void CopyDirectory(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (string file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
            {
                string target = Path.Combine(to, Path.GetRelativePath(from, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target, overwrite: true);
            }
        }
    }

    // Every engine call runs in the real engine, in the sandbox with the temp data folder and the fake devices.
    internal sealed class RealEngine(string exe, string devices, string data) : IEngineCliClient
    {
        public string Exe { get; } = exe;
        public List<IReadOnlyList<string>> Calls { get; } = [];

        public Task<EngineCommandResult> RunAsync(string engineExePath, IReadOnlyList<string> arguments, CancellationToken cancellationToken = default)
        {
            lock (Calls)
                Calls.Add(arguments.ToArray());
            return RunReal(arguments, cancellationToken);
        }

        public async Task<EngineCommandResult> RunReal(IReadOnlyList<string> arguments, CancellationToken cancellationToken = default)
        {
            ProcessStartInfo info = new(Exe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            foreach (string arg in arguments)
                info.ArgumentList.Add(arg);
            info.Environment["JOYPRO_FAKE_DEVICES"] = devices;
            info.Environment["JOYPRO_TEST_SANDBOX"] = TestEnvironment.SandboxRoot;
            info.Environment["JOYPRO_DATA_DIR"] = data;
            info.Environment["JOYPRO_TEST_IGNORE_RUNNING_GAMES"] = "1";
            info.Environment["JOYPRO_NO_INTERNET_PICTURES"] = "1";
            info.Environment["JOYPRO_INSTALL_DETECTION"] = "off";
            info.Environment["JOYPRO_STDIO"] = "utf8";
            Stopwatch watch = Stopwatch.StartNew();
            using Process process = Process.Start(info)!;
            Task<string> stdout = process.StandardOutput.ReadToEndAsync(cancellationToken);
            Task<string> stderr = process.StandardError.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken);
            return new EngineCommandResult
            {
                ExitCode = process.ExitCode, StandardOutput = await stdout, StandardError = await stderr, Arguments = arguments.ToArray(), Duration = watch.Elapsed
            };
        }
    }

    private static string? FindRepoFile(string relative)
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, relative);
            if (File.Exists(candidate))
                return candidate;
        }
        return null;
    }

    private static string? FindRepoDir(string relative)
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, relative);
            if (Directory.Exists(candidate))
                return candidate;
        }
        return null;
    }
}
