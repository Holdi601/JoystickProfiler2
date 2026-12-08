using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using JoyPro.Gui.Services;
using JoyPro.Gui.ViewModels;
using JoyPro.Logging;
using Xunit;

namespace JoyPro.Gui.Tests;

// Automatic problem reports (Services/AutoReports.cs, AutoReportSender.cs, docs/logging.md): what is queued (crashes,
// write errors, engine crashes, "Wrong device?"), what the relay gets (scrubbed, at most 60 KB, file contents only when
// ticked), when it is sent (only with the yes or on "Send now"; offline and 429/5xx stay queued, 4xx is put aside) and
// the answer surviving a restart. The relay is a local fake server: nothing leaves this PC.
[Collection("ProcessEnvironment")]
[SupportedOSPlatform("windows")]
public sealed class AutoReportTests : IDisposable
{
    private readonly string work = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "autoreport-" + Guid.NewGuid().ToString("N"));
    private readonly string? previousData = Environment.GetEnvironmentVariable("JOYPRO_DATA_DIR");
    private const string FakeProfile = @"C:\Users\Pilot";

    public AutoReportTests()
    {
        Directory.CreateDirectory(work);
        Environment.SetEnvironmentVariable("JOYPRO_DATA_DIR", Path.Combine(work, "data"));
        LogScrubber.Configure(FakeProfile, "Pilot", "GAMINGPC");
        AutoReports.ForgetSession();
        AutoReports.Devices = [new ReportDeviceEntry { Name = "WINWING Orion Throttle", VidPid = "4098:BE62", Model = "winwing-orion2-throttle" }];
        AutoReportSender.ResetForTests();
        AutoReportSender.RelayUrlOverride = null;
        CrashReporter.ContextProvider = null;
    }

    public void Dispose()
    {
        AutoReportSender.RelayUrlOverride = null;
        AutoReportSender.RetryDelayOverride = null;
        AutoReportSender.ResetForTests();
        AutoReports.Devices = [];
        AutoReports.ForgetSession();
        CrashReporter.ContextProvider = null;
        LogScrubber.Reset();
        Environment.SetEnvironmentVariable("JOYPRO_DATA_DIR", previousData);
        try
        {
            Directory.Delete(work, true);
        }
        catch (IOException)
        {
        }
    }

    private static Exception Thrown(string message)
    {
        try
        {
            throw new InvalidOperationException(message);
        }
        catch (InvalidOperationException ex)
        {
            return ex;
        }
    }

    private static Exception ThrownArgument(string message)
    {
        try
        {
            throw new ArgumentException(message);
        }
        catch (ArgumentException ex)
        {
            return ex;
        }
    }

    [Fact]
    public void ACrash_IsQueuedOnce_Scrubbed_WithDevicesAndTouchedFiles()
    {
        CrashReporter.ContextProvider = () => "engine export --game DCS\n  written: " + FakeProfile + @"\Saved Games\DCS\Config\Input\x.diff.lua | before: missing | now: size 12";
        Exception ex = Thrown(@"Could not read C:\Users\Pilot\Documents\JoyPro2\a.pr0file for pilot@example.com");
        string file = AutoReports.QueueCrash(ex, "UI thread");
        Assert.StartsWith(AutoReports.PendingFolder, file);
        // the same crash again in this session: not queued twice
        Assert.Equal(string.Empty, AutoReports.QueueCrash(ex, "UI thread"));
        string json = File.ReadAllText(file);
        Assert.DoesNotContain("Pilot", json);
        Assert.DoesNotContain("pilot@example.com", json);
        ReportPayload report = AutoReports.Load(file)!;
        Assert.Equal("crash", report.Kind);
        Assert.Equal("System.InvalidOperationException", report.Exception!.Type);
        Assert.Contains(report.Exception.Frames!, f => f.Contains(nameof(Thrown)));
        Assert.Contains(report.Files!, f => f.StartsWith("%USERPROFILE%", StringComparison.Ordinal) && f.EndsWith("x.diff.lua", StringComparison.Ordinal));
        Assert.Equal("4098:BE62", Assert.Single(report.Devices!).VidPid);
        Assert.Contains(AutoReports.Pending(), p => p.Title.StartsWith("Crash: InvalidOperationException", StringComparison.Ordinal));
    }

    [Fact]
    public void ARefusedWrite_IsAnErrorReport_OncePerFolder()
    {
        UiErrors.ForgetTold();
        string folder = Path.Combine(work, "blocked");
        UnauthorizedAccessException denied = new("Access to the path '" + Path.Combine(folder, "x.json") + "' is denied.");
        _ = UiErrors.Text(denied);
        _ = UiErrors.Text(denied);
        List<string> files = AutoReports.PendingFiles();
        string file = Assert.Single(files);
        ReportPayload report = AutoReports.Load(file)!;
        Assert.Equal("error", report.Kind);
        Assert.NotNull(report.Problem);
        Assert.False(string.IsNullOrEmpty(report.Problem!.Kind));
        UiErrors.ForgetTold();
    }

    [Fact]
    public void EngineCrashes_AreImportedOnce_OldOnesAreNot()
    {
        string crashes = Path.Combine(work, "data", "CrashReports");
        Directory.CreateDirectory(crashes);
        File.WriteAllText(Path.Combine(crashes, "engine-20261201-100000-000.txt"), EngineCrash("System.IO.IOException"));
        // first run: what is there already is only noted
        Assert.Equal(0, AutoReports.ImportEngineCrashes());
        File.WriteAllText(Path.Combine(crashes, "engine-20261205-100000-000.txt"), EngineCrash("System.NullReferenceException"));
        Assert.Equal(1, AutoReports.ImportEngineCrashes());
        Assert.Equal(0, AutoReports.ImportEngineCrashes());
        ReportPayload report = AutoReports.Load(Assert.Single(AutoReports.PendingFiles()))!;
        Assert.Equal("System.NullReferenceException", report.Exception!.Type);
        Assert.Equal("2.7.7", report.AppVersion);
        Assert.Equal("engine export", report.Context);
        Assert.Equal(2, report.Exception.Frames!.Count);
        Assert.Contains(report.Files!, f => f.EndsWith("options.lua", StringComparison.Ordinal));
    }

    private static string EngineCrash(string type) =>
        "JoyPro2 engine crash report\nTime: 2026-12-05 10:00:00\nEngine: 2.7.7+abc1234\nOS: Microsoft Windows NT 10.0.26100.0 x64\n" +
        "Command: engine --profile \"%USERPROFILE%\\Documents\\JoyPro2\\p.pr0file\" export --game DCS\nLog: %USERPROFILE%\\AppData\\Local\\JoyPro2\\Logs (session 1)\n\n" +
        type + ": Object reference not set to an instance of an object.\n   at JoyPro.Engine.DcsExport.Write(String path) in D:\\src\\EngineDcsExport.cs:line 12\n   at JoyPro.Engine.Program.Run(String[] args)\n\n" +
        "Environment and files of this run:\nRun: DCS | export\n  read: %USERPROFILE%\\Saved Games\\DCS\\Config\\options.lua | size 10\n";

    [Fact]
    public void AWrongDetectionReport_BecomesThePayloadOfTheRelay()
    {
        string file = WrongDetection.Queue(new WrongDetectionReport
        {
            AppVersion = "2.7.7", VidPid = "4098:BEF1", HidName = "Rudder Pedals", Axes = 3, AxisNames = ["JOY_X", "JOY_Y", "JOY_Z"],
            GuessedId = "thrustmaster-tfrp", PickedId = "winwing-orion-metal-rudder-pedals", PickedName = "WINWING Orion Metal Rudder Pedals", Where = "layout"
        });
        Assert.Contains(file, AutoReports.PendingFiles());
        ReportPayload report = AutoReports.Load(file)!;
        string json = AutoReports.BuildPayload(report, includeFileContents: false);
        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement root = doc.RootElement;
        Assert.Equal(1, root.GetProperty("schema").GetInt32());
        Assert.Equal("wrong-detection", root.GetProperty("kind").GetString());
        Assert.Equal("4098:BEF1", root.GetProperty("device").GetProperty("vidPid").GetString());
        Assert.Equal("winwing-orion-metal-rudder-pedals", root.GetProperty("device").GetProperty("pickedId").GetString());
        Assert.Equal("4098:BE62", root.GetProperty("devices")[0].GetProperty("vidPid").GetString());
        // only the relay's fields (it refuses any other)
        string[] allowed = ["schema", "kind", "appVersion", "os", "dotnet", "language", "created", "context", "exception", "problem", "device", "devices", "files", "fileContents", "log"];
        Assert.All(root.EnumerateObject(), p => Assert.Contains(p.Name, allowed));
    }

    [Fact]
    public void FileContents_OnlyWhenTicked_AndThePayloadStaysUnder60KB()
    {
        string binds = Path.Combine(work, "binds.diff.lua");
        File.WriteAllText(binds, "local diff = { keyDiffs = {} } -- " + new string('x', 30000));
        ReportPayload report = new() { Kind = "crash", AppVersion = "2.7.7", Exception = new ReportException { Type = "X", Text = new string('t', 16000) }, Files = [binds], Log = new string('l', 12000) };
        string without = AutoReports.BuildPayload(report, includeFileContents: false);
        Assert.DoesNotContain("keyDiffs", without);
        string with = AutoReports.BuildPayload(report, includeFileContents: true);
        Assert.Contains("keyDiffs", with);
        Assert.True(Encoding.UTF8.GetByteCount(with) <= AutoReports.MaxBytes);
    }

    [Fact]
    public async Task Sender_WithoutTheYes_SendsNothing_SendNowDoes()
    {
        using FakeRelay relay = new();
        AutoReportSender.RelayUrlOverride = relay.Url;
        AutoReports.QueueCrash(Thrown("one"), "UI thread");
        Assert.Equal(AutoReportSettings.Ask, AutoReportSettings.Consent);
        ReportSendResult auto = await AutoReportSender.SendAsync(userAsked: false);
        Assert.Equal("off", auto.Stopped);
        Assert.Empty(relay.Bodies);
        Assert.Single(AutoReports.PendingFiles());

        ReportSendResult now = await AutoReportSender.SendAsync(userAsked: true);
        Assert.Equal(1, now.Sent);
        Assert.Equal([42], now.Issues);
        Assert.Empty(AutoReports.PendingFiles());
        Assert.Matches(@"-issue-42\.json$", Directory.GetFiles(AutoReports.SentFolder).Single());
        Assert.Equal([42], AutoReports.SentIssues());
        Assert.Equal("1", relay.Headers.Single()["x-joypro-report"]);
        Assert.StartsWith("application/json", relay.Headers.Single()["Content-Type"]);
        using JsonDocument doc = JsonDocument.Parse(relay.Bodies.Single());
        Assert.Equal("crash", doc.RootElement.GetProperty("kind").GetString());
    }

    [Fact]
    public async Task Sender_WithTheYes_Sends_OfflineAndBusyRelaysKeepTheReports()
    {
        AutoReportSettings.Consent = AutoReportSettings.Yes;
        AutoReports.QueueCrash(Thrown("a"), "UI thread");
        AutoReports.QueueCrash(new AggregateException(ThrownArgument("b")), "task");
        AutoReportSender.RetryDelayOverride = _ => TimeSpan.FromHours(1);

        // nothing listens there: offline, the reports stay
        AutoReportSender.RelayUrlOverride = "http://localhost:" + FakeReleaseFeed.FreePort() + "/report";
        ReportSendResult offline = await AutoReportSender.SendAsync(userAsked: false);
        Assert.Equal("offline", offline.Stopped);
        Assert.Equal(2, AutoReports.PendingFiles().Count);

        using (FakeRelay busy = new(429))
        {
            AutoReportSender.RelayUrlOverride = busy.Url;
            Assert.Equal("later", (await AutoReportSender.SendAsync(userAsked: false)).Stopped);
            Assert.Equal(2, AutoReports.PendingFiles().Count);
        }
        using (FakeRelay down = new(503))
        {
            AutoReportSender.RelayUrlOverride = down.Url;
            Assert.Equal("offline", (await AutoReportSender.SendAsync(userAsked: false)).Stopped);
        }
        using (FakeRelay ok = new())
        {
            AutoReportSender.RelayUrlOverride = ok.Url;
            ReportSendResult sent = await AutoReportSender.SendAsync(userAsked: false);
            Assert.Equal(2, sent.Sent);
            Assert.Empty(AutoReports.PendingFiles());
            // the AggregateException's one inner exception is what is reported
            Assert.Contains(ok.Bodies, body => body.Contains("\"type\": \"System.ArgumentException\"", StringComparison.Ordinal) && body.Contains("\"context\": \"task\"", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task Sender_ARefusedReport_IsPutAside_NotSentAgain()
    {
        using FakeRelay relay = new(400);
        AutoReportSender.RelayUrlOverride = relay.Url;
        AutoReports.QueueCrash(Thrown("bad"), "UI thread");
        ReportSendResult result = await AutoReportSender.SendAsync(userAsked: true);
        Assert.Equal(1, result.Rejected);
        Assert.Empty(AutoReports.PendingFiles());
        Assert.Single(Directory.GetFiles(AutoReports.RejectedFolder));
    }

    [Fact]
    public async Task Sender_NoRelayAddress_TheReportsStay()
    {
        AutoReportSender.RelayUrlOverride = string.Empty;
        AutoReportSettings.Consent = AutoReportSettings.Yes;
        AutoReports.QueueCrash(Thrown("x"), "UI thread");
        ReportSendResult result = await AutoReportSender.SendAsync(userAsked: true);
        Assert.Equal("not-set-up", result.Stopped);
        Assert.Equal(1, result.Waiting);
        // only https, or http on this PC
        Assert.False(AutoReportSender.IsAllowedUrl("http://relay.example.com/report"));
        Assert.True(AutoReportSender.IsAllowedUrl("https://relay.example.com/report"));
        Assert.True(AutoReportSender.IsAllowedUrl("http://127.0.0.1:5000/report"));
        Assert.False(AutoReportSender.IsAllowedUrl("file:///c:/x"));
    }

    // (2.7.8, issue #10) The every-command smoke test pressed "Send report" and opened a real public issue: a test run
    // (the test host, or any JoyPro under JOYPRO_TEST_SANDBOX) never reaches the shipped relay, only a fake one.
    [Fact]
    public async Task TestRuns_NeverReachTheShippedRelay()
    {
        AutoReportSender.RelayUrlOverride = null;
        Assert.Equal(string.Empty, AutoReportSender.RelayUrl());
        Assert.False(AutoReportSender.IsSetUp);
        bool blocked = AutoReportSender.BlockShippedRelay;
        string? sandbox = Environment.GetEnvironmentVariable(UserFolders.SandboxVariable);
        try
        {
            // The sandbox alone is enough (a JoyPro a test starts as its own process).
            AutoReportSender.BlockShippedRelay = false;
            Environment.SetEnvironmentVariable(UserFolders.SandboxVariable, Path.Combine(work, "sandbox"));
            Assert.Equal(string.Empty, AutoReportSender.RelayUrl());
            string zip = Path.Combine(work, "r.zip");
            File.WriteAllBytes(zip, [0x50, 0x4B, 0x05, 0x06, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]);
            Assert.Equal("not-set-up", (await ProblemReportUpload.SendAsync(zip, "Watcher: test")).Stopped);
            // A test's own fake relay still works.
            AutoReportSender.RelayUrlOverride = "http://localhost:1/report";
            Assert.Equal("http://localhost:1/report", AutoReportSender.RelayUrl());
        }
        finally
        {
            AutoReportSender.RelayUrlOverride = null;
            AutoReportSender.BlockShippedRelay = blocked;
            Environment.SetEnvironmentVariable(UserFolders.SandboxVariable, sandbox);
        }
    }

    [Fact]
    public void TheShippedRelayConfig_IsEmptyUntilTheRelayIsSetUp_AndReadable()
    {
        string config = AutoReportSender.ConfigFile();
        Assert.True(File.Exists(config), config);
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(config));
        Assert.Equal(JsonValueKind.String, doc.RootElement.GetProperty("url").ValueKind);
    }

    [Fact]
    public void TheAnswer_SurvivesARestart_AndTheViewModelShowsIt()
    {
        Assert.Equal(AutoReportSettings.Ask, AutoReportSettings.Consent);
        MainWindowViewModel first = new(new AxisTuningFakeEngine(), new AxisTuningFakeCapture(), loadPersistedUiSettings: false);
        Assert.False(first.AutoSendReports);
        first.AutoSendReports = true;
        first.ReportFileContents = true;
        Assert.Equal(AutoReportSettings.Yes, AutoReportSettings.Consent);
        // "restart": a new view model reads the file
        MainWindowViewModel second = new(new AxisTuningFakeEngine(), new AxisTuningFakeCapture(), loadPersistedUiSettings: false);
        Assert.True(second.AutoSendReports);
        Assert.True(second.ReportFileContents);
        second.AutoSendReports = false;
        Assert.Equal(AutoReportSettings.No, AutoReportSettings.Read().Consent);
        Assert.True(AutoReportSettings.Read().IncludeFileContents);
    }

    [Fact]
    public void TheStartPageQuestion_AnswersOnce()
    {
        MainWindowViewModel vm = new(new AxisTuningFakeEngine(), new AxisTuningFakeCapture(), loadPersistedUiSettings: false);
        vm.NeedsReportConsent = true;
        vm.AnswerReportConsentCommand.Execute("yes");
        Assert.False(vm.NeedsReportConsent);
        Assert.True(vm.AutoSendReports);
        Assert.Equal(AutoReportSettings.Yes, AutoReportSettings.Consent);
        vm.AnswerReportConsentCommand.Execute("no");
        Assert.Equal(AutoReportSettings.No, AutoReportSettings.Consent);
        // answered: the welcome does not ask again
        vm.OpenWelcome();
        Assert.False(vm.WelcomeAsksReports);
    }

    [Fact]
    public void TheWelcome_AsksWhileNeverAnswered()
    {
        MainWindowViewModel vm = new(new AxisTuningFakeEngine(), new AxisTuningFakeCapture(), loadPersistedUiSettings: false);
        vm.OpenWelcome();
        Assert.True(vm.WelcomeAsksReports);
        vm.WelcomeReportsYes = true;
        vm.WelcomeReportsNo = true;
        Assert.False(vm.WelcomeReportsYes);
    }

    // The relay as JoyPro sees it: POST, answers {"ok":true,"issue":42} (or the given status).
    private sealed class FakeRelay : IDisposable
    {
        private readonly HttpListener listener = new();
        private readonly CancellationTokenSource stop = new();
        private readonly int status;

        public FakeRelay(int status = 201)
        {
            this.status = status;
            int port = FakeReleaseFeed.FreePort();
            listener.Prefixes.Add("http://localhost:" + port + "/");
            listener.Start();
            Url = "http://localhost:" + port + "/report";
            _ = Task.Run(ServeAsync);
        }

        public string Url { get; }

        public ConcurrentQueue<string> Bodies { get; } = new();

        public ConcurrentQueue<Dictionary<string, string>> Headers { get; } = new();

        private async Task ServeAsync()
        {
            while (!stop.IsCancellationRequested)
            {
                HttpListenerContext context;
                try
                {
                    context = await listener.GetContextAsync();
                }
                catch (Exception)
                {
                    return;
                }
                using (StreamReader reader = new(context.Request.InputStream, Encoding.UTF8))
                    Bodies.Enqueue(await reader.ReadToEndAsync());
                Headers.Enqueue(context.Request.Headers.AllKeys.Where(k => k != null).ToDictionary(k => k!, k => context.Request.Headers[k] ?? string.Empty, StringComparer.OrdinalIgnoreCase));
                context.Response.StatusCode = status;
                if (status == 429)
                    context.Response.Headers["Retry-After"] = "120";
                byte[] answer = Encoding.UTF8.GetBytes(status < 300 ? "{\"ok\":true,\"issue\":42,\"duplicate\":false}" : "{\"ok\":false}");
                context.Response.ContentType = "application/json";
                await context.Response.OutputStream.WriteAsync(answer);
                context.Response.Close();
            }
        }

        public void Dispose()
        {
            stop.Cancel();
            listener.Stop();
            listener.Close();
        }
    }
}
