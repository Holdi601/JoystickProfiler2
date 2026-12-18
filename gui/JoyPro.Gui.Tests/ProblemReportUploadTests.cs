using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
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

// Settings > Report a problem > "Send report" (Services/ProblemReportUpload.cs, MainWindowViewModel.AppServices.cs,
// docs/logging.md "Problem report"): the zip goes to the relay's POST /report-file (kept privately), then the issue
// through POST /report with kind "user", the scrubbed text and the file's id only. The relay is a local fake server
// (nothing leaves this PC); the view model's test uses an injected upload and the fake engine of SupportFileTests.
[Collection("ProcessEnvironment")]
[SupportedOSPlatform("windows")]
public sealed class ProblemReportUploadTests : IDisposable
{
    private readonly string work = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "reportupload-" + Guid.NewGuid().ToString("N"));
    private readonly string? previousData = Environment.GetEnvironmentVariable("JOYPRO_DATA_DIR");

    public ProblemReportUploadTests()
    {
        Directory.CreateDirectory(work);
        Environment.SetEnvironmentVariable("JOYPRO_DATA_DIR", Path.Combine(work, "data"));
        LogScrubber.Configure(@"C:\Users\Pilot", "Pilot", "GAMINGPC");
        AutoReportSender.RelayUrlOverride = null;
    }

    public void Dispose()
    {
        AutoReportSender.RelayUrlOverride = null;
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

    private string Zip()
    {
        string path = Path.Combine(work, "JoyPro2-report-" + Guid.NewGuid().ToString("N") + ".zip");
        using (ZipArchive zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            using StreamWriter writer = new(zip.CreateEntry("report.txt").Open());
            writer.Write("What happened: export hangs");
        }
        return path;
    }

    [Theory]
    [InlineData("https://relay.example.workers.dev/report", "https://relay.example.workers.dev/report-file")]
    [InlineData("https://relay.example.workers.dev/", "https://relay.example.workers.dev/report-file")]
    [InlineData("http://localhost:5000/report", "http://localhost:5000/report-file")]
    public void FileUrl_IsNextToTheReportAddress(string relay, string expected)
    {
        Assert.Equal(expected, ProblemReportUpload.FileUrl(relay));
    }

    [Fact]
    public async Task Send_UploadsTheZip_ThenTheIssueNamesOnlyItsId()
    {
        using FakeRelay relay = new();
        AutoReportSender.RelayUrlOverride = relay.ReportUrl;
        string zip = Zip();
        List<string> steps = [];
        ProblemUploadResult result = await ProblemReportUpload.SendAsync(zip, "Export hangs.\nMy folder: C:\\Users\\Pilot\\Saved Games\\DCS", new InlineProgress(steps.Add));

        Assert.True(result.Sent, result.Stopped);
        Assert.Equal(77, result.Issue);
        Assert.Equal(FakeRelay.FileId, result.FileId);
        Assert.Equal(2, steps.Count);
        Assert.Equal(["/report-file", "/report"], relay.Requests.Select(r => r.Path).ToArray());

        FakeRelay.Request upload = relay.Requests.First();
        Assert.Equal(File.ReadAllBytes(zip), upload.Body);
        Assert.Equal("application/zip", upload.Headers["Content-Type"]);
        Assert.Equal("1", upload.Headers["x-joypro-report"]);

        FakeRelay.Request issue = relay.Requests.Last();
        Assert.StartsWith("application/json", issue.Headers["Content-Type"]);
        string json = Encoding.UTF8.GetString(issue.Body);
        using JsonDocument doc = JsonDocument.Parse(json);
        Assert.Equal("user", doc.RootElement.GetProperty("kind").GetString());
        Assert.Equal(FakeRelay.FileId, doc.RootElement.GetProperty("reportFile").GetString());
        string description = doc.RootElement.GetProperty("description").GetString()!;
        Assert.Contains("Export hangs.", description, StringComparison.Ordinal);
        Assert.Contains("%USERPROFILE%", description, StringComparison.Ordinal);
        Assert.DoesNotContain("Pilot", json, StringComparison.Ordinal);
        // the relay's schema: nothing of the zip in the issue's JSON
        Assert.False(doc.RootElement.TryGetProperty("files", out _));
        Assert.False(doc.RootElement.TryGetProperty("fileContents", out _));
        Assert.False(doc.RootElement.TryGetProperty("devices", out _));
    }

    [Theory]
    [InlineData(503, "not-set-up")]
    [InlineData(404, "not-set-up")]
    [InlineData(429, "later")]
    [InlineData(413, "too-large")]
    [InlineData(400, "refused")]
    [InlineData(502, "failed")]
    public async Task Send_TheZipRefused_NoIssue(int status, string stopped)
    {
        using FakeRelay relay = new(fileStatus: status);
        AutoReportSender.RelayUrlOverride = relay.ReportUrl;
        ProblemUploadResult result = await ProblemReportUpload.SendAsync(Zip(), "x");
        Assert.False(result.Sent);
        Assert.Equal(stopped, result.Stopped);
        Assert.Equal(0, result.Issue);
        Assert.Equal(["/report-file"], relay.Requests.Select(r => r.Path).ToArray());
    }

    [Fact]
    public async Task Send_NotSetUpOrOffline_SendsNothing()
    {
        AutoReportSender.RelayUrlOverride = string.Empty;
        Assert.Equal("not-set-up", (await ProblemReportUpload.SendAsync(Zip(), "x")).Stopped);
        AutoReportSender.RelayUrlOverride = "http://localhost:" + FakeReleaseFeed.FreePort() + "/report";
        Assert.Equal("offline", (await ProblemReportUpload.SendAsync(Zip(), "x")).Stopped);
    }

    // A report without words: JoyPro asks for a description first ("Send anyway" still sends), not after a crash.
    [Fact]
    public async Task SendReport_WithoutADescription_AsksForOne_UnlessJoyProCrashed()
    {
        AutoReportSender.RelayUrlOverride = "http://localhost:" + FakeReleaseFeed.FreePort() + "/report";
        SupportFileTests.BundleFakeEngine engine = new();
        MainWindowViewModel vm = new(engine, new AxisTuningFakeCapture(), loadPersistedUiSettings: false) { EnginePath = typeof(MainWindowViewModel).Assembly.Location };
        List<ConfirmRequest> asked = [];
        vm.ConfirmHandler = request =>
        {
            asked.Add(request);
            request.SecondaryChosen = request.SecondaryLabel.Length > 0;      // "Write a description"
            return Task.FromResult(true);
        };
        List<string> uploaded = [];
        vm.ProblemUploadOverride = (zip, text, progress) =>
        {
            uploaded.Add(zip);
            return Task.FromResult(new ProblemUploadResult { Issue = 78, FileId = "r-20261218-0123456789ab" });
        };
        bool focused = false;
        vm.ProblemDescriptionFocusRequested += () => focused = true;
        try
        {
            foreach (string thin in new[] { "", "   ", "bug", "Watcher: help", "doesnt work!!" })
            {
                vm.ProblemDescription = thin;
                Assert.True(vm.ProblemDescriptionTooThin(), thin);
            }

            vm.ProblemDescription = "";
            await vm.SendProblemReportCommand.ExecuteAsync(null);
            Assert.Single(asked);
            Assert.Contains("helps us hardly", asked[0].Message, StringComparison.Ordinal);
            Assert.Equal("Write a description", asked[0].SecondaryLabel);
            Assert.True(asked[0].SecondaryIsPrimary);
            Assert.Empty(uploaded);
            Assert.True(focused);
            Assert.Contains("box above", vm.ProblemReportStatus, StringComparison.Ordinal);

            // "Send anyway": it goes out (the next question is the usual one about what goes in)
            asked.Clear();
            vm.ConfirmHandler = request =>
            {
                asked.Add(request);
                return Task.FromResult(true);
            };
            await vm.SendProblemReportCommand.ExecuteAsync(null);
            Assert.Equal(2, asked.Count);
            Assert.Single(uploaded);

            // a real description: no extra question
            asked.Clear();
            vm.ProblemDescription = "Export to DCS lost my binds";
            Assert.False(vm.ProblemDescriptionTooThin());
            await vm.SendProblemReportCommand.ExecuteAsync(null);
            Assert.Single(asked);

            // after a crash the crash report says it: no question either
            vm.ProblemDescription = "";
            vm.ReportLastCrashCommand.Execute(null);
            vm.ProblemDescription = "";
            Assert.False(vm.ProblemDescriptionTooThin());
        }
        finally
        {
            foreach (string zip in uploaded.Where(File.Exists))
                File.Delete(zip);
        }
    }

    // The button: the confirm dialog says what goes in and that it goes privately to the developer (with the
    // automatic reports off: that this one report is sent once), then the status line names the issue. A failed
    // upload shows the issue page as the fallback.
    [Fact]
    public async Task SendReportButton_AsksFirst_ShowsTheIssue_OrTheFallback()
    {
        AutoReportSender.RelayUrlOverride = "http://localhost:" + FakeReleaseFeed.FreePort() + "/report";
        Assert.Equal(AutoReportSettings.Ask, AutoReportSettings.Consent);
        SupportFileTests.BundleFakeEngine engine = new();
        MainWindowViewModel vm = new(engine, new AxisTuningFakeCapture(), loadPersistedUiSettings: false) { EnginePath = typeof(MainWindowViewModel).Assembly.Location };
        vm.ProblemDescription = "Export to DCS lost my binds";
        List<ConfirmRequest> asked = [];
        vm.ConfirmHandler = request =>
        {
            asked.Add(request);
            return Task.FromResult(true);
        };
        List<string> uploaded = [];
        vm.ProblemUploadOverride = (zip, text, progress) =>
        {
            uploaded.Add(zip);
            progress.Report("Uploading...");
            return Task.FromResult(new ProblemUploadResult { Issue = 77, FileId = "r-20261207-0123456789ab" });
        };
        List<string> started = [];
        Func<System.Diagnostics.ProcessStartInfo, System.Diagnostics.Process?> original = ExternalProcess.Start;
        ExternalProcess.Start = info => { started.Add(info.FileName); return null; };
        try
        {
            await vm.SendProblemReportCommand.ExecuteAsync(null);
            Assert.Single(asked);
            Assert.Contains("privately", asked[0].Message, StringComparison.Ordinal);
            Assert.Contains("- JoyPro's logs: 2 file(s), 1.0 KB", asked[0].Message, StringComparison.Ordinal);
            Assert.Contains("this one report once", asked[0].Message, StringComparison.Ordinal);
            Assert.Equal([vm.LastProblemReportPath], uploaded);
            Assert.True(File.Exists(vm.LastProblemReportPath));
            Assert.Contains("#77", vm.ProblemReportStatus, StringComparison.Ordinal);
            Assert.Contains("r-20261207-0123456789ab", vm.ProblemReportStatus, StringComparison.Ordinal);
            Assert.Equal(77, vm.SentProblemIssue);
            Assert.False(vm.ShowProblemIssueFallback);
            Assert.Empty(started);

            // with both switches on, no extra line; the upload fails: the fallback
            AutoReportSettings.Consent = AutoReportSettings.Yes;
            AutoReportSettings.IncludeFileContents = true;
            vm.ProblemUploadOverride = (_, _, _) => Task.FromResult(new ProblemUploadResult { Stopped = "offline" });
            await vm.SendProblemReportCommand.ExecuteAsync(null);
            Assert.DoesNotContain("this one report once", asked[1].Message, StringComparison.Ordinal);
            Assert.True(vm.ShowProblemIssueFallback);
            Assert.Contains("offline", vm.ProblemReportStatus, StringComparison.Ordinal);

            // answered no: nothing made, nothing sent
            int calls = engine.Calls.Count(c => c.Contains("--out"));
            vm.ConfirmHandler = _ => Task.FromResult(false);
            vm.ProblemUploadOverride = (_, _, _) => throw new InvalidOperationException("must not upload");
            await vm.SendProblemReportCommand.ExecuteAsync(null);
            Assert.Equal(calls, engine.Calls.Count(c => c.Contains("--out")));
        }
        finally
        {
            ExternalProcess.Start = original;
            foreach (string zip in uploaded.Where(File.Exists))
                File.Delete(zip);
        }
    }

    // The relay settings survive a restart (the consent switches are the upload's switches).
    [Fact]
    public void ConsentSwitches_AreReadBackFromDisk()
    {
        AutoReportSettings.Consent = AutoReportSettings.Yes;
        AutoReportSettings.IncludeFileContents = true;
        AutoReportSettingsData data = AutoReportSettings.Read();
        Assert.Equal(AutoReportSettings.Yes, data.Consent);
        Assert.True(data.IncludeFileContents);
    }

    private sealed class InlineProgress(Action<string> report) : IProgress<string>
    {
        public void Report(string value) => report(value);
    }

    // The relay as "Send report" sees it: /report-file answers {"ok":true,"id":...} (or fileStatus), /report
    // {"ok":true,"issue":77}.
    private sealed class FakeRelay : IDisposable
    {
        public const string FileId = "r-20261207-0123456789ab";
        private readonly HttpListener listener = new();
        private readonly CancellationTokenSource stop = new();
        private readonly int fileStatus;

        public sealed record Request(string Path, byte[] Body, Dictionary<string, string> Headers);

        public FakeRelay(int fileStatus = 201)
        {
            this.fileStatus = fileStatus;
            int port = FakeReleaseFeed.FreePort();
            listener.Prefixes.Add("http://localhost:" + port + "/");
            listener.Start();
            ReportUrl = "http://localhost:" + port + "/report";
            _ = Task.Run(ServeAsync);
        }

        public string ReportUrl { get; }

        public ConcurrentQueue<Request> Requests { get; } = new();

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
                using MemoryStream body = new();
                await context.Request.InputStream.CopyToAsync(body);
                string path = context.Request.Url!.AbsolutePath;
                Requests.Enqueue(new Request(path, body.ToArray(),
                    context.Request.Headers.AllKeys.Where(k => k != null).ToDictionary(k => k!, k => context.Request.Headers[k] ?? string.Empty, StringComparer.OrdinalIgnoreCase)));
                int status = path == "/report-file" ? fileStatus : 201;
                string answer = path == "/report-file"
                    ? (status < 300 ? "{\"ok\":true,\"id\":\"" + FileId + "\",\"size\":" + body.Length + "}" : "{\"ok\":false}")
                    : "{\"ok\":true,\"issue\":77,\"duplicate\":false}";
                context.Response.StatusCode = status;
                context.Response.ContentType = "application/json";
                byte[] bytes = Encoding.UTF8.GetBytes(answer);
                await context.Response.OutputStream.WriteAsync(bytes);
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
