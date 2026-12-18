using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Styling;
using Avalonia.VisualTree;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using JoyPro.Gui.ViewModels;
using JoyPro.Gui.Views;
using JoyPro.Logging;
using Xunit;

namespace JoyPro.Gui.Tests;

// The Reports page (MainWindowViewModel.Reports.cs, Services/MyReports.cs, Services/ReporterIdentity.cs,
// docs/logging.md "The Reports page"): the reporter key from a given guid (never the registry), mine.json, the merge of
// the relay's /my-reports answer (states, deleted, unread answers -> the badge), a reply through a fake relay, and the
// highlighted page button in the bottom bar. Nothing goes to the network: the relay is a fake transport.
// JOYPRO_REPORTS_RENDER_OUT=<folder> also saves the page, light and dark.
[Collection("ProcessEnvironment")]
[SupportedOSPlatform("windows")]
public sealed class ReportsPageTests : IDisposable
{
    private const string Guid1 = "5b1c7d2e-1234-4cde-9abc-0123456789ab";
    private const string Relay = "https://relay.example.test/report";
    private readonly string work = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "reports-" + Guid.NewGuid().ToString("N"));
    private readonly string? previousData = Environment.GetEnvironmentVariable("JOYPRO_DATA_DIR");

    public ReportsPageTests()
    {
        Directory.CreateDirectory(work);
        Environment.SetEnvironmentVariable("JOYPRO_DATA_DIR", Path.Combine(work, "data"));
        LogScrubber.Configure(@"C:\Users\Pilot", "Pilot", "GAMINGPC");
        ReporterIdentity.MachineGuidOverride = () => Guid1;
        ReporterIdentity.Reset();
        AutoReportSender.RelayUrlOverride = Relay;
    }

    public void Dispose()
    {
        AutoReportSender.RelayUrlOverride = null;
        ReporterIdentity.MachineGuidOverride = null;
        ReporterIdentity.Reset();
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

    // A relay in memory: records each request, answers what the test set.
    private sealed class FakeRelay : IReportRelayTransport
    {
        public List<(string Url, string Json, Dictionary<string, string> Headers)> Requests { get; } = [];
        public Func<string, string, RelayAnswer> Answer { get; set; } = (_, _) => new RelayAnswer(200, "{\"ok\":true,\"reports\":[]}");

        public Task<RelayAnswer> PostJsonAsync(string url, string json, IReadOnlyDictionary<string, string> headers, CancellationToken cancel)
        {
            Requests.Add((url, json, headers.ToDictionary(h => h.Key, h => h.Value, StringComparer.OrdinalIgnoreCase)));
            return Task.FromResult(Answer(url, json));
        }
    }

    private static MainWindowViewModel Vm(IReportRelayTransport relay) =>
        new(new NoviceGuiTests.NoviceFakeEngine(), new AxisTuningFakeCapture(), loadPersistedUiSettings: false)
        {
            EnginePath = typeof(MainWindowViewModel).Assembly.Location,
            ReportRelayTransport = relay
        };

    // Issue 100 closed with an unread answer, 101 open with the user's own reply, 102 deleted, 103 not read this time.
    private const string MyReportsAnswer = """
        { "ok": true, "reports": [
          { "issue": 103, "title": "Crash: X", "url": "https://github.com/Holdi601/JoystickProfiler2/issues/103", "state": "unknown" },
          { "issue": 102, "title": "Problem: gone", "url": "https://github.com/Holdi601/JoystickProfiler2/issues/102", "state": "deleted", "comments": [] },
          { "issue": 101, "title": "Problem: export hangs [2.7.8]", "url": "https://github.com/Holdi601/JoystickProfiler2/issues/101", "body": "What happened",
            "state": "open", "createdAt": "2026-12-10T10:00:00Z", "updatedAt": "2026-12-11T10:00:00Z", "locked": false,
            "comments": [ { "id": 7001, "at": "2026-12-11T09:00:00Z", "who": "reporter", "text": "More details" } ] },
          { "issue": 100, "title": "Problem: DCS binds lost [2.7.8]", "url": "https://github.com/Holdi601/JoystickProfiler2/issues/100", "body": "The binds",
            "state": "closed", "stateReason": "completed", "createdAt": "2026-12-09T10:00:00Z", "locked": false,
            "comments": [ { "id": 7000, "at": "2026-12-12T08:00:00Z", "who": "maintainer", "text": "Fixed in the next version." } ] }
        ] }
        """;

    [Fact]
    public void ReporterKey_IsTheHmacOfTheMachineGuid_NeverTheGuid_AndARandomKeyWithoutOne()
    {
        string key = ReporterIdentity.Key();
        string expected = Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(Guid1), Encoding.UTF8.GetBytes("JoyPro2 reports v1"))).ToLowerInvariant();
        Assert.Equal(expected, key);
        Assert.Matches("^[0-9a-f]{64}$", key);
        Assert.DoesNotContain(Guid1.Replace("-", string.Empty), key, StringComparison.OrdinalIgnoreCase);
        // the same guid: the same key (a reinstall keeps the reports); another guid: another key
        ReporterIdentity.Reset();
        Assert.Equal(key, ReporterIdentity.Key());
        Assert.NotEqual(key, ReporterIdentity.Derive("00000000-0000-0000-0000-000000000000"));
        Assert.False(File.Exists(ReporterIdentity.FallbackFile));

        // no readable guid: a random key kept in <data>\Reports\reporter.json, the same at the next start
        ReporterIdentity.MachineGuidOverride = () => null;
        ReporterIdentity.Reset();
        string fallback = ReporterIdentity.Key();
        Assert.Matches("^[0-9a-f]{64}$", fallback);
        Assert.NotEqual(key, fallback);
        Assert.True(File.Exists(ReporterIdentity.FallbackFile));
        Assert.StartsWith(Path.Combine(work, "data"), ReporterIdentity.FallbackFile, StringComparison.OrdinalIgnoreCase);
        ReporterIdentity.Reset();
        Assert.Equal(fallback, ReporterIdentity.Key());
    }

    [Fact]
    public void MineJson_RoundTrip_AndTheEndpointsNextToTheReportAddress()
    {
        MyReports.Record(42, "Problem: the export hangs", "user", "The export hangs.\nSecond line", new DateTime(2026, 12, 10, 10, 0, 0, DateTimeKind.Utc));
        MyReports.Record(43, "Crash: NullReferenceException (UI thread)", "crash");
        MyReports.Record(42, "again", "user");
        MyReportsData data = MyReports.Read();
        Assert.Equal([43, 42], data.Reports.Select(r => r.Issue));
        MyReport user = data.Reports.Single(r => r.Issue == 42);
        Assert.Equal("Problem: the export hangs", user.Title);
        Assert.Equal("user", user.Kind);
        Assert.Equal("The export hangs.\nSecond line", user.Body);
        Assert.Equal(MyReports.Open, user.Status);
        Assert.Equal(new DateTime(2026, 12, 10, 10, 0, 0, DateTimeKind.Utc), user.SentAt);
        Assert.EndsWith("/issues/42", user.Url);
        Assert.Equal(Path.Combine(work, "data", "Reports", "mine.json"), MyReports.FilePath);
        Assert.True(MyReports.HasAny());

        Assert.Equal("https://relay.example.test/my-reports", MyReports.EndpointUrl(Relay, "my-reports"));
        Assert.Equal("https://relay.example.test/reply", MyReports.EndpointUrl(Relay, "reply"));
        Assert.Equal("https://relay.example.test/x/reply", MyReports.EndpointUrl("https://relay.example.test/x/", "reply"));
    }

    [Fact]
    public async Task Refresh_MergesTheRelaysAnswer_States_Deleted_AndTheUnreadAnswerIsTheBadge()
    {
        MyReports.Record(103, "Crash: X", "crash");
        MyReports.Update(d => d.Reports.Single(r => r.Issue == 103).Comments.Add(new MyReportComment { Id = 6000, Who = "maintainer", Text = "kept" }));
        MyReports.Update(d => d.Reports.Single(r => r.Issue == 103).LastSeenCommentId = 6000);
        FakeRelay relay = new() { Answer = (_, _) => new RelayAnswer(200, MyReportsAnswer) };
        MainWindowViewModel vm = Vm(relay);
        try
        {
            await vm.RefreshMyReportsCommand.ExecuteAsync(null);
            vm.LoadMyReports();

            (string url, string json, Dictionary<string, string> headers) = Assert.Single(relay.Requests);
            Assert.Equal("https://relay.example.test/my-reports", url);
            Assert.Equal("{}", json);
            Assert.Equal("1", headers["x-joypro-report"]);
            Assert.Equal(ReporterIdentity.Key(), headers["x-joypro-reporter"]);

            Dictionary<int, MyReportItem> items = vm.MyReportItems.ToDictionary(i => i.Issue);
            Assert.Equal(4, items.Count);
            Assert.Equal(MyReports.NewReply, items[100].Status);
            Assert.Equal(MyReports.Open, items[101].Status);
            Assert.Equal(MyReports.Deleted, items[102].Status);
            // "unknown": the copy's state and thread stay
            Assert.Equal("kept", items[103].Report.Comments.Single().Text);
            Assert.Equal(MyReports.Answered, items[103].Status);
            Assert.Equal(1, vm.ReportsUnreadCount);
            Assert.True(vm.HasUnreadReports);
            Assert.Equal("1", vm.ReportsBadgeText);

            // Opened: the thread (report, the developer's answer), read now -> no badge; closed it stays read
            vm.SelectedMyReport = items[100];
            Assert.Equal(2, vm.MyReportThread.Count);
            Assert.True(vm.MyReportThread[0].IsMine);
            Assert.True(vm.MyReportThread[1].IsMaintainer);
            Assert.Equal("Fixed in the next version.", vm.MyReportThread[1].Text);
            Assert.Equal(0, vm.ReportsUnreadCount);
            Assert.Equal(0, MyReports.UnreadCount(MyReports.Read()));
            vm.CloseMyReportCommand.Execute(null);
            Assert.Null(vm.SelectedMyReport);
            vm.LoadMyReports();
            Assert.Equal(MyReports.Closed, vm.MyReportItems.Single(i => i.Issue == 100).Status);

            // the deleted one takes no reply; the user's own reply is marked as his
            vm.SelectedMyReport = vm.MyReportItems.Single(i => i.Issue == 102);
            Assert.False(vm.CanReplyToMyReport);
            Assert.True(vm.HasMyReportReplyNote);
            vm.SelectedMyReport = vm.MyReportItems.Single(i => i.Issue == 101);
            Assert.True(vm.CanReplyToMyReport);
            Assert.True(vm.MyReportThread[1].IsMine);

            // offline: the list stays as it was
            relay.Answer = (_, _) => new RelayAnswer(null, string.Empty);
            await vm.RefreshMyReportsCommand.ExecuteAsync(null);
            Assert.Equal(4, MyReports.Read().Reports.Count);
            Assert.Contains("offline", vm.MyReportsStatus, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            vm.StopGameConfigWatcher();
        }
    }

    [Fact]
    public async Task Reply_GoesToTheRelay_Scrubbed_WithTheReporterKey_AndLandsInTheThread()
    {
        MyReports.Record(101, "Problem: export hangs", "user", "What happened");
        FakeRelay relay = new()
        {
            Answer = (url, json) => url.EndsWith("/reply", StringComparison.Ordinal)
                ? new RelayAnswer(201, "{\"ok\":true,\"comment\":{\"id\":7100,\"at\":\"2026-12-12T10:00:00Z\",\"who\":\"reporter\",\"text\":\"Log in %USERPROFILE%\\\\Saved Games\"}}")
                : new RelayAnswer(200, "{\"ok\":true,\"reports\":[]}")
        };
        MainWindowViewModel vm = Vm(relay);
        try
        {
            vm.LoadMyReports();
            vm.SelectedMyReport = vm.MyReportItems.Single();
            vm.MyReportReplyText = @"Log in C:\Users\Pilot\Saved Games";
            await vm.SendMyReportReplyCommand.ExecuteAsync(null);

            (string url, string json, Dictionary<string, string> headers) = relay.Requests.Single(r => r.Url.EndsWith("/reply", StringComparison.Ordinal));
            Assert.Equal("https://relay.example.test/reply", url);
            Assert.Equal("1", headers["x-joypro-report"]);
            Assert.Equal(ReporterIdentity.Key(), headers["x-joypro-reporter"]);
            using JsonDocument doc = JsonDocument.Parse(json);
            Assert.Equal(101, doc.RootElement.GetProperty("issue").GetInt32());
            string sent = doc.RootElement.GetProperty("text").GetString()!;
            Assert.DoesNotContain("Pilot", sent);
            Assert.Contains("%USERPROFILE%", sent);
            Assert.False(string.IsNullOrEmpty(doc.RootElement.GetProperty("appVersion").GetString()));
            Assert.DoesNotContain(Guid1, json + string.Join("", headers.Values));

            Assert.Equal(string.Empty, vm.MyReportReplyText);
            MyReportComment mine = MyReports.Read().Reports.Single().Comments.Single();
            Assert.Equal(7100, mine.Id);
            Assert.Equal(MyReports.Reporter, mine.Who);
            Assert.Contains("101", vm.MyReportReplyStatus);

            // not his (403): the text stays, the line says why
            relay.Answer = (_, _) => new RelayAnswer(403, "{\"ok\":false}");
            vm.MyReportReplyText = "one more";
            await vm.SendMyReportReplyCommand.ExecuteAsync(null);
            Assert.Equal("one more", vm.MyReportReplyText);
            Assert.Contains("not yours", vm.MyReportReplyStatus);
        }
        finally
        {
            vm.StopGameConfigWatcher();
        }
    }

    [Fact]
    public void ReportACrash_AndAWatcherProblem_OpenTheReportsPage()
    {
        MainWindowViewModel vm = Vm(new FakeRelay());
        try
        {
            vm.ReportLastCrashCommand.Execute(null);
            Assert.Equal(UiStage.Reports, vm.CurrentStage);
            Assert.True(vm.IsReportsStage);
            vm.GoSettingsCommand.Execute(null);
            vm.GoReportsCommand.Execute(null);
            Assert.True(vm.IsReportsStage);
            Assert.Contains(vm.NavPages, p => p.Id == "reports" && p.Stage == UiStage.Reports && p.IsShownInBar);
        }
        finally
        {
            vm.StopGameConfigWatcher();
        }
    }

    // Anyone's answer counts (the developer or another user), the user's own never; reading clears it; the Reports
    // button comes back into the bar while an answer is unread even when the user hid the page; the background check
    // asks only while a report is still active.
    [Fact]
    public async Task AnyonesAnswer_IsANewReply_UntilRead_AndShowsAHiddenReportsButton()
    {
        MyReports.Record(200, "Problem: two sticks", "user", "text");
        const string answer = """
            { "ok": true, "reports": [
              { "issue": 200, "title": "Problem: two sticks", "url": "https://github.com/Holdi601/JoystickProfiler2/issues/200", "state": "open",
                "comments": [ { "id": 9001, "who": "reporter", "text": "mine" }, { "id": 9002, "who": "other", "text": "Same here, merge helped." } ] }
            ] }
            """;
        FakeRelay relay = new() { Answer = (_, _) => new RelayAnswer(200, answer) };
        MainWindowViewModel vm = Vm(relay);
        try
        {
            NavPageItem reports = vm.NavPages.Single(p => p.Id == "reports");
            reports.IsVisible = false;
            Assert.False(reports.IsShownInBar);

            Assert.True(await vm.CheckMyReportsInBackgroundAsync());
            vm.LoadMyReports();
            MyReportItem item = vm.MyReportItems.Single();
            Assert.Equal(MyReports.NewReply, item.Status);
            Assert.Contains("Someone answered", item.StateTip, StringComparison.Ordinal);
            Assert.Equal(1, vm.ReportsUnreadCount);
            Assert.True(reports.IsShownInBar);
            Assert.False(vm.HasHiddenOpenPageHint);

            vm.CurrentStage = UiStage.Reports;
            vm.SelectedMyReport = vm.MyReportItems.Single();        // (opening the page reloads the list)
            Assert.Equal(0, vm.ReportsUnreadCount);
            vm.CurrentStage = UiStage.Start;
            Assert.False(reports.IsShownInBar);
            Assert.False(reports.IsVisible);        // the user's choice stays

            // the developer answers too: a new reply again, said so
            const string again = """
                { "ok": true, "reports": [
                  { "issue": 200, "state": "open", "comments": [ { "id": 9002, "who": "other", "text": "x" }, { "id": 9003, "who": "maintainer", "text": "Fixed." } ] }
                ] }
                """;
            relay.Answer = (_, _) => new RelayAnswer(200, again);
            Assert.True(await vm.CheckMyReportsInBackgroundAsync());
            vm.LoadMyReports();
            Assert.Contains("The developer answered", vm.MyReportItems.Single().StateTip, StringComparison.Ordinal);

            // nothing active (closed long ago): no request at all
            MyReports.Update(d =>
            {
                MyReport r = d.Reports.Single();
                r.State = MyReports.Closed;
                r.UpdatedAt = DateTime.UtcNow.AddDays(-30);
            });
            int asked = relay.Requests.Count;
            Assert.False(await vm.CheckMyReportsInBackgroundAsync());
            Assert.Equal(asked, relay.Requests.Count);
        }
        finally
        {
            vm.StopGameConfigWatcher();
        }
    }

    [Fact]
    public void NavButton_IsHighlighted_WithTheBadge_AndOpensThePage()
    {
        string? outDir = Environment.GetEnvironmentVariable("JOYPRO_REPORTS_RENDER_OUT");
        if (outDir != null)
            Directory.CreateDirectory(outDir);
        MyReports.Record(100, "Problem: DCS binds lost [2.7.8]", "user", "The binds of the F-16 are gone after the export.");
        MyReports.Record(101, "Crash: NullReferenceException (UI thread)", "crash");
        FakeRelay relay = new() { Answer = (_, _) => new RelayAnswer(200, MyReportsAnswer) };
        AvaloniaRenderThread.Run(() =>
        {
            MainWindowViewModel vm = Vm(relay);
            try
            {
                AvaloniaRenderThread.Wait(vm.RefreshMyReportsCommand.ExecuteAsync(null));
                vm.LoadMyReports();
                Assert.Equal(1, vm.ReportsUnreadCount);
                foreach (ThemeVariant variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
                {
                    string theme = variant == ThemeVariant.Light ? "light" : "dark";
                    vm.SelectedMyReport = null;
                    vm.CurrentStage = UiStage.Start;
                    using (HiddenWindow main = NavPagesTests.Show(vm, variant, 1400, 900))
                    {
                        main.Settle();
                        ToggleButton nav = main.Page.GetVisualDescendants().OfType<ToggleButton>().Single(b => b.Name == "Nav_reports");
                        Assert.True(nav.IsEffectivelyVisible);
                        Assert.Contains("reports", nav.Classes);
                        Assert.Contains("reports", ((MainWindow)main.Window).NavBarOrder());
                        // the developer's unread answer: a count on the button (read in the first round: none in the second)
                        Border badge = main.Page.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "ReportsNavBadge");
                        Assert.Equal(variant == ThemeVariant.Light, badge.IsEffectivelyVisible);
                        Assert.Equal(vm.HasUnreadReports, badge.IsEffectivelyVisible);
                        nav.Command!.Execute(null);
                        main.Settle();
                        Assert.True(vm.IsReportsStage);
                        Assert.True(main.Page.GetVisualDescendants().OfType<ReportsView>().Single().IsEffectivelyVisible);
                        if (outDir != null)
                            NavPagesTests.Save(main, Path.Combine(outDir, "reports-list-" + theme + ".png"));
                    }
                    // a thread with the developer's answer and the reply box
                    vm.SelectedMyReport = vm.MyReportItems.Single(i => i.Issue == 101);
                    vm.MyReportReplyText = "It also happens with the Hornet.";
                    using (HiddenWindow main = NavPagesTests.Show(vm, variant, 1400, 1100))
                    {
                        main.Settle();
                        Control thread = main.Page.GetVisualDescendants().OfType<Control>().Single(c => c.Name == "MyReportThreadPanel");
                        Assert.True(thread.IsEffectivelyVisible);
                        Button send = main.Page.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "SendMyReportReplyButton");
                        Assert.True(send.IsEffectivelyVisible);
                        if (outDir != null)
                            NavPagesTests.Save(main, Path.Combine(outDir, "reports-thread-" + theme + ".png"));
                    }
                    vm.SelectedMyReport = vm.MyReportItems.Single(i => i.Issue == 100);
                    using (HiddenWindow main = NavPagesTests.Show(vm, variant, 1400, 1100))
                    {
                        main.Settle();
                        if (outDir != null)
                            NavPagesTests.Save(main, Path.Combine(outDir, "reports-answered-" + theme + ".png"));
                    }
                }
            }
            finally
            {
                vm.StopGameConfigWatcher();
                Avalonia.Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
            }
        });
    }
}
