using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using JoyPro.Logging;

namespace JoyPro.Gui.Services;

// The outcome of one send run (Settings > Report a problem shows it).
public sealed class ReportSendResult
{
    public int Sent { get; set; }
    public int Rejected { get; set; }
    public int Waiting { get; set; }
    public List<int> Issues { get; } = [];

    // empty: everything went; "not-set-up": no relay address in this version; "offline": the relay could not be
    // reached; "later": the relay asked to wait (rate limit); "off": the user did not say yes; "busy": a run is going.
    public string Stopped { get; set; } = string.Empty;
}

// Posts the waiting reports (AutoReports) to the report relay (tools/report-relay: a small web service that holds the
// GitHub token and opens the issue; JoyPro holds no token, only the relay's public address, DB\Reports\relay.json).
// Only with the user's yes (AutoReportSettings) or on "Send now". No polling: a run at the start, one after each new
// report, and after a failure one retry later (1, 5, 15, 60 minutes; the relay's Retry-After wins). Offline the reports
// stay where they are.
public static class AutoReportSender
{
    private static readonly SemaphoreSlim Running = new(1, 1);
    private static readonly int[] RetryMinutes = [1, 5, 15, 60];
    private static HttpClient? client;
    private static int retries;
    private static int retryScheduled;
    private static int rerun;

    // Tests: the relay's address (a local fake server), else DB\Reports\relay.json.
    public static string? RelayUrlOverride { get; set; }

    // Tests: the shipped relay address (DB\Reports\relay.json) is never used, also when a test resets the override.
    internal static bool BlockShippedRelay { get; set; }

    // Tests: the waits between retries (null: RetryMinutes).
    internal static Func<int, TimeSpan>? RetryDelayOverride { get; set; }

    public const int MaxPerRun = 10;

    // The relay's address: "url" of DB\Reports\relay.json (next to DB\Devices; empty until the relay is set up). Only
    // https, or http on this PC (tests).
    public static string RelayUrl()
    {
        // (2.7.8, issue #10) A test run never reaches the real relay: the GUI test suite's every-command smoke test pressed
        // "Send report" and opened a public issue. Under the test sandbox (JOYPRO_TEST_SANDBOX) or in the test host only a
        // test's own fake relay (RelayUrlOverride) is used; without one nothing is set up.
        if (RelayUrlOverride == null && (BlockShippedRelay || UserFolders.IsSandboxed))
            return string.Empty;
        // (the shipped file is read once per run: the settings page asks often)
        string url = RelayUrlOverride ?? (configuredUrl ??= ReadConfiguredUrl());
        return IsAllowedUrl(url) ? url : string.Empty;
    }

    private static string? configuredUrl;

    public static string ConfigFile()
    {
        string devices = DeviceReferenceService.CatalogFolder();
        string db = Path.GetDirectoryName(devices.TrimEnd('\\', '/')) ?? devices;
        return Path.Combine(db, "Reports", "relay.json");
    }

    private static string ReadConfiguredUrl()
    {
        try
        {
            string file = ConfigFile();
            if (!File.Exists(file))
                return string.Empty;
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(file));
            return doc.RootElement.TryGetProperty("url", out JsonElement url) && url.ValueKind == JsonValueKind.String ? url.GetString()?.Trim() ?? string.Empty : string.Empty;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return string.Empty;
        }
    }

    internal static bool IsAllowedUrl(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
            return false;
        return uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback);
    }

    public static bool IsSetUp => RelayUrl().Length > 0;

    // After a new report and at the start: a run in the background, only with the user's yes. Cheap when there is
    // nothing to send (one folder listing).
    public static void Kick()
    {
        if (!AutoReportSettings.SendsAutomatically || !IsSetUp)
            return;
        _ = Task.Run(() => SendAsync(userAsked: false));
    }

    // Sends the waiting reports (at most MaxPerRun). userAsked: "Send now" (also when the automatic sending is off).
    public static async Task<ReportSendResult> SendAsync(bool userAsked, CancellationToken cancel = default)
    {
        ReportSendResult result = new();
        if (!userAsked && !AutoReportSettings.SendsAutomatically)
        {
            result.Stopped = "off";
            return result;
        }
        string url = RelayUrl();
        AutoReports.ImportEngineCrashes();
        if (url.Length == 0)
        {
            result.Stopped = "not-set-up";
            result.Waiting = AutoReports.PendingFiles().Count;
            return result;
        }
        if (!await Running.WaitAsync(0, cancel))
        {
            // A run is going: it runs once more at its end (the new report is in the folder by then).
            Interlocked.Exchange(ref rerun, 1);
            result.Stopped = "busy";
            return result;
        }
        try
        {
            do
            {
                Interlocked.Exchange(ref rerun, 0);
                await SendBatchAsync(url, userAsked, result, cancel);
            }
            while (result.Stopped.Length == 0 && Interlocked.Exchange(ref rerun, 0) == 1 && result.Sent + result.Rejected < MaxPerRun);
        }
        finally
        {
            Running.Release();
        }
        result.Waiting = AutoReports.PendingFiles().Count;
        if (result.Sent > 0 || result.Rejected > 0)
        {
            JoyProLog.Info("Report", "Problem reports sent: " + result.Sent.ToString(CultureInfo.InvariantCulture) + (result.Issues.Count > 0 ? " (issues " + string.Join(", ", result.Issues.Select(i => "#" + i.ToString(CultureInfo.InvariantCulture))) + ")" : string.Empty) +
                                     ", refused: " + result.Rejected.ToString(CultureInfo.InvariantCulture) + ", waiting: " + result.Waiting.ToString(CultureInfo.InvariantCulture));
            AutoReports.RaiseQueueChanged();
        }
        if (result.Stopped is "offline" or "later" && !userAsked)
            ScheduleRetry(result);
        else if (result.Stopped.Length == 0)
            retries = 0;
        return result;
    }

    private static async Task SendBatchAsync(string url, bool userAsked, ReportSendResult result, CancellationToken cancel)
    {
        bool contents = AutoReportSettings.IncludeFileContents;
        foreach (string file in AutoReports.PendingFiles())
        {
            if (result.Sent + result.Rejected >= MaxPerRun || cancel.IsCancellationRequested)
                return;
            ReportPayload? report = AutoReports.Load(file);
            if (report == null)
            {
                Move(file, AutoReports.RejectedFolder, Path.GetFileName(file));
                result.Rejected++;
                continue;
            }
            string json = AutoReports.BuildPayload(report, contents);
            (HttpStatusCode? status, int issue, TimeSpan? retryAfter) = await PostAsync(url, json, cancel);
            if (status == null)
            {
                result.Stopped = "offline";
                return;
            }
            int code = (int)status.Value;
            if (code is >= 200 and < 300 && issue > 0)
            {
                Move(file, AutoReports.SentFolder, Path.GetFileNameWithoutExtension(file) + "-issue-" + issue.ToString(CultureInfo.InvariantCulture) + ".json");
                result.Sent++;
                result.Issues.Add(issue);
                // The Reports page lists it with its state and the developer's answers.
                MyReports.Record(issue, AutoReports.TitleOf(report), report.Kind);
            }
            else if (code is 400 or 404 or 413 or 415 or 422)
            {
                // The relay does not take it (an old schema, too big): it never will; kept apart for a look.
                JoyProLog.Warn("Report", "The relay refused " + Path.GetFileName(file) + " (" + code.ToString(CultureInfo.InvariantCulture) + ")");
                Move(file, AutoReports.RejectedFolder, Path.GetFileName(file));
                result.Rejected++;
            }
            else
            {
                // 429 (too many), 5xx (the relay or GitHub is down), 503 (the relay is not set up): later.
                if (retryAfter is { } wait)
                    nextRetryAfter = wait;
                result.Stopped = code == 429 ? "later" : "offline";
                JoyProLog.Info("Report", "The relay answered " + code.ToString(CultureInfo.InvariantCulture) + "; the reports wait");
                return;
            }
        }
    }

    private static TimeSpan? nextRetryAfter;

    private static async Task<(HttpStatusCode? Status, int Issue, TimeSpan? RetryAfter)> PostAsync(string url, string json, CancellationToken cancel)
    {
        try
        {
            using HttpRequestMessage request = new(HttpMethod.Post, url);
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
            request.Headers.Add("x-joypro-report", "1");
            // The reporter key (ReporterIdentity): the relay gives the issue to this PC's reporter (the Reports page).
            if (ReporterIdentity.Key() is { Length: > 0 } reporter)
                request.Headers.Add(ReporterIdentity.Header, reporter);
            using HttpResponseMessage response = await Client.SendAsync(request, cancel);
            int issue = 0;
            try
            {
                string body = await response.Content.ReadAsStringAsync(cancel);
                using JsonDocument doc = JsonDocument.Parse(body);
                if (doc.RootElement.TryGetProperty("issue", out JsonElement number) && number.ValueKind == JsonValueKind.Number)
                    issue = number.GetInt32();
            }
            catch (JsonException)
            {
            }
            TimeSpan? retryAfter = response.Headers.RetryAfter?.Delta;
            return (response.StatusCode, issue, retryAfter);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            JoyProLog.Info("Report", "The report relay could not be reached: " + ex.Message);
            return (null, 0, null);
        }
    }

    private static HttpClient Client
    {
        get
        {
            if (client != null)
                return client;
            HttpClient made = new() { Timeout = TimeSpan.FromSeconds(20) };
            made.DefaultRequestHeaders.UserAgent.ParseAdd("JoyPro2/" + AppInfo.Version.Split('+')[0]);
            return Interlocked.CompareExchange(ref client, made, null) ?? made;
        }
    }

    // One retry at a time, at most RetryMinutes.Length in a session; the next start sends anyway.
    private static void ScheduleRetry(ReportSendResult result)
    {
        if (retries >= RetryMinutes.Length || Interlocked.Exchange(ref retryScheduled, 1) == 1)
            return;
        TimeSpan delay = RetryDelayOverride?.Invoke(retries) ?? TimeSpan.FromMinutes(RetryMinutes[retries]);
        if (nextRetryAfter is { } asked && asked > delay)
            delay = asked > TimeSpan.FromHours(6) ? TimeSpan.FromHours(6) : asked;
        nextRetryAfter = null;
        retries++;
        JoyProLog.Info("Report", "Problem reports: next try in " + ((int)delay.TotalSeconds).ToString(CultureInfo.InvariantCulture) + " s (" + result.Stopped + ")");
        _ = Task.Delay(delay).ContinueWith(_ =>
        {
            Interlocked.Exchange(ref retryScheduled, 0);
            Kick();
        }, TaskScheduler.Default);
    }

    private static void Move(string file, string folder, string name)
    {
        try
        {
            Directory.CreateDirectory(folder);
            string target = Path.Combine(folder, name);
            if (File.Exists(target))
                target = Path.Combine(folder, Path.GetFileNameWithoutExtension(name) + "-" + DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture) + ".json");
            File.Move(file, target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            JoyProLog.Warn("Report", "A report could not be moved: " + Path.GetFileName(file) + " (" + ex.Message + ")");
        }
    }

    // Tests: back to the start's state.
    internal static void ResetForTests()
    {
        retries = 0;
        retryScheduled = 0;
        rerun = 0;
        nextRetryAfter = null;
    }
}
