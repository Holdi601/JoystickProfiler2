using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using JoyPro.Gui.Services;
using JoyPro.Gui.Services.Components;

namespace JoyPro.Gui.Tests;

// Before any test: nothing a command does may reach the PC outside the test folders. Commands that open a browser,
// Explorer, an installer (UAC prompt) or the update script start nothing, and problem reports go to a temp folder
// instead of the user's Documents (AllViewModelCommands_ExecuteWithoutThrowing runs every command).
// Telemetry force feedback: JoyPro.Ffb is never started (a real force feedback stick is connected), no game process
// is looked up, and graphs and settings live in a temp folder.
internal static class TestEnvironment
{
    public static string FfbFolder { get; } = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "ffb-telemetry");

    // The Run key every AutostartService of the tests gets (in memory).
    public static InMemoryRunKeyStore SharedRunKey { get; } = new();

    private static System.Threading.Timer? memTimer;

    [ModuleInitializer]
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    internal static void Initialize()
    {
        ExternalProcess.Start = _ => null;
        // VoiceAttack on this PC does not add its page to the bar of the tests.
        VoiceAttackInstall.IsFound = () => false;
        // No test and no engine a test starts lists or opens the controllers of this PC; only the opt-in vJoy tests do.
        if (Environment.GetEnvironmentVariable("JOYPRO_RECORD_VJOY") != "1")
            Environment.SetEnvironmentVariable("JOYPRO_TEST_NO_CONTROLLERS", "1");
        // (diagnostics, opt-in) JOYPRO_TEST_MEMLOG=<file>: every 15 s the managed heap, committed GC memory, private bytes
        // and handles of the test host, to tell a managed leak from native memory (render targets, windows).
        string? memLog = Environment.GetEnvironmentVariable("JOYPRO_TEST_MEMLOG");
        if (!string.IsNullOrWhiteSpace(memLog))
        {
            memTimer = new System.Threading.Timer(_ =>
            {
                try
                {
                    GCMemoryInfo info = GC.GetGCMemoryInfo();
                    using System.Diagnostics.Process self = System.Diagnostics.Process.GetCurrentProcess();
                    File.AppendAllText(memLog, DateTime.Now.ToString("HH:mm:ss") + " heap " + (info.HeapSizeBytes >> 20) + " MB, committed " + (info.TotalCommittedBytes >> 20) +
                                               " MB, private " + (self.PrivateMemorySize64 >> 20) + " MB, ws " + (self.WorkingSet64 >> 20) + " MB, handles " + self.HandleCount +
                                               ", gen2 " + GC.CollectionCount(2) + Environment.NewLine);
                }
                catch (Exception)
                {
                }
            }, null, 15000, 15000);
        }
        // The autosave never fires by its timer: a view model a test leaves behind would otherwise write its unsaved marker
        // positions 2 s later, into the same data folder, in the middle of the next test (seen: "Reset to default" found
        // the file it had just moved away, written by the marker assistant test's view model). A test of the autosave sets
        // its own delay (ProfileHistoryTests) or flushes (FlushAutosaveAsync).
        // (2.7.6) Infinite, not an hour: a pending hour's delay is a timer that kept every view model with a change (and the
        // pages its events reach) alive for the rest of the run; an infinite delay has no timer, only its cancellation.
        JoyPro.Gui.ViewModels.MainWindowViewModel.AutosaveDelay = System.Threading.Timeout.InfiniteTimeSpan;
        // No picture is downloaded from the internet (manufacturers' product pictures, docs/device-reference.md).
        DeviceImageCache.InternetPicturesEnabled = false;
        DeviceImageCache.InternetPicturesBlocked = true;
        // Game covers: an engine a test starts never downloads one (engine media --no-internet-pictures, also by
        // this variable), docs/export.md#pictures.
        System.Environment.SetEnvironmentVariable("JOYPRO_NO_INTERNET_PICTURES", "1");
        // The update check (at start and "Check for updates") never asks GitHub: a feed file that does not exist reads
        // as "no release". The update tests point it at their own fake feeds (UpdateFeedTests).
        System.Environment.SetEnvironmentVariable(UpdateService.FeedVariable, Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "no-update-feed", "latest.json"));
        // The cockpit picture packs (Cockpits page) are never looked up on GitHub either: an empty folder has no
        // manifest. The pack tests use their own local feeds (CockpitPicturePackTests).
        System.Environment.SetEnvironmentVariable(CockpitPicturePacks.FeedVariable, Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "no-picture-feed"));
        ProblemReporter.FolderOverride = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "problem-reports");
        // Reports ("Send report", automatic and "Wrong device?" reports) never reach the real relay, which opens public
        // GitHub issues (issue #10 was opened by AllViewModelCommands_ExecuteWithoutThrowing): only a test's fake relay.
        AutoReportSender.BlockShippedRelay = true;
        // The reporter key (Reports page) is never made from this PC's MachineGuid in a test: the random key of the test's
        // data folder, or a test's own guid (ReportsPageTests).
        ReporterIdentity.BlockRegistry = true;
        // The engine the tests start keeps its data (game folders, hidden games, sync records, last profile) in
        // JOYPRO_DATA_DIR: a fresh folder per run, never the user's %LOCALAPPDATA%\JoyPro or Documents\JoyPro.
        // Tests that need their own folder set and restore it themselves.
        string data = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "data-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(data);
        System.Environment.SetEnvironmentVariable("JOYPRO_DATA_DIR", data);
        // The move of an old %LOCALAPPDATA%\JoyPro into JoyPro2 (JoyProDataFolder) never runs in a test, also not in an
        // engine a test starts or while a test has JOYPRO_DATA_DIR unset: the migration tests call it on temp folders.
        System.Environment.SetEnvironmentVariable(JoyPro.Logging.JoyProDataFolder.NoMigrationVariable, "1");
        JoyPro.Logging.JoyProDataFolder.LocalAppDataOverride = Path.Combine(data, "localappdata");
        // New profiles ("New profile", the first import) get their automatic name here, not in Documents\JoyPro2\profiles;
        // the profile history (<data>\ProfileHistory) is in the data folder above.
        System.Environment.SetEnvironmentVariable("JOYPRO_PROFILES_DIR", Path.Combine(data, "profiles"));
        // The usage recording (docs/usage-statistics.md) of an engine a test starts reads an empty folder instead of this
        // PC's games, Saved Games, Documents and Steam (tests that need sources point it at a fixture copy).
        string usageRoot = Path.Combine(data, "usage-root");
        Directory.CreateDirectory(usageRoot);
        System.Environment.SetEnvironmentVariable("JOYPRO_USAGE_ROOT", usageRoot);
        // "Start with Windows": never the real HKCU\...\CurrentVersion\Run key, also not from a view model with
        // persisted settings.
        AutostartService.StoreFactory = () => SharedRunKey;
        FfbTelemetryServices.Launcher = new NoFfbHostLauncher();
        FfbTelemetryServices.FindGameProcess = _ => null;
        FfbTelemetryServices.GraphFolder = () => Path.Combine(FfbFolder, "Graphs");
        FfbTelemetryServices.ConfigFile = () => Path.Combine(FfbFolder, "telemetry-ffb.json");
        FfbTelemetryServices.ExePath = () => Path.Combine(FfbFolder, "never-started", "JoyPro.Ffb.exe");
        // Virtual joystick: JoyPro.VJoy is never started (it would write to the user's vJoy device 1, which the e2e kit
        // uses), no game is looked up, and an engine a test might start sees a fake vJoy and HidHide (JOYPRO_VJOY_FAKE):
        // the real HidHide configuration and vJoyConfig are never reached.
        VirtualJoystickServices.Launcher = new NoFfbHostLauncher();
        VirtualJoystickServices.FindGameProcess = _ => null;
        VirtualJoystickServices.ProcessPath = _ => null;
        VirtualJoystickServices.ExePath = () => Path.Combine(FfbFolder, "never-started", "JoyPro.VJoy.exe");
        VirtualJoystickServices.DataFolder = () => Path.Combine(data, "VirtualJoystick");
        // Components (vJoy, HidHide, ViGEmBus, .NET Framework): nothing is detected on the real PC, downloaded, checked
        // against a real file or installed. Tests that need specific behaviour set their own fakes and restore these.
        ComponentServices.Probe = ComponentFakes.NothingInstalledProbe;
        ComponentServices.Downloader = ComponentFakes.NoDownloader;
        ComponentServices.SignatureVerifier = ComponentFakes.NoSignatures;
        ComponentServices.Runner = ComponentFakes.NoRunner;
        ComponentServices.DownloadFolder = () => Path.Combine(data, "Components");
        string vjoyFake = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "vjoy-fake-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(vjoyFake);
        System.Environment.SetEnvironmentVariable("JOYPRO_VJOY_FAKE", vjoyFake);
        // The test sandbox (docs/testing.md "Test sandbox"): every engine a test starts refuses writes outside the sandbox,
        // temp and its data folder, and the app's default game paths (Saved Games\DCS, Star Citizen, Documents, Program
        // Files) are stand-in folders inside it (UserFolders). A stand-in DCS Saved Games exists, so the app keeps it
        // instead of looking for the real one. The real game and JoyPro folders are fingerprinted now and checked after
        // the last test (RealFolderGuardTests).
        Directory.CreateDirectory(SandboxRoot);
        System.Environment.SetEnvironmentVariable(UserFolders.SandboxVariable, SandboxRoot);
        Directory.CreateDirectory(Path.Combine(UserFolders.Get(System.Environment.SpecialFolder.UserProfile), "Saved Games", "DCS", "Config", "Input"));
        RealFolderGuard.Start(EnginePath());
    }

    // The sandbox root of this run (JOYPRO_TEST_SANDBOX).
    public static string SandboxRoot { get; } = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "sandbox-" + System.Guid.NewGuid().ToString("N"));

    // The engine build of this configuration, or null.
    public static string? EnginePath()
    {
        DirectoryInfo? dir = new(System.AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "engine", "bin")))
            dir = dir.Parent;
        string? engine = dir == null ? null : Path.Combine(dir.FullName, "engine", "bin", "x64", TestEngine.Configuration, "engine.exe");
        return engine != null && File.Exists(engine) ? engine : null;
    }

    private sealed class NoFfbHostLauncher : IFfbHostLauncher
    {
        public IFfbHostProcess Start(string exePath, IReadOnlyList<string> arguments) =>
            throw new InvalidOperationException("JoyPro.Ffb is never started by the GUI tests.");

        public Task<FfbToolResult> RunToolAsync(string exePath, IReadOnlyList<string> arguments, CancellationToken cancellationToken = default) =>
            Task.FromResult(new FfbToolResult(1, string.Empty, "JoyPro.Ffb is never started by the GUI tests."));
    }
}
