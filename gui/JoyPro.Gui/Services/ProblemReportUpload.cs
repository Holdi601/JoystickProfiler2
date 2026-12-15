using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using JoyPro.Logging;

namespace JoyPro.Gui.Services;

// The outcome of Settings > Report a problem > "Send report".
public sealed class ProblemUploadResult
{
    // 0 when no issue was made.
    public int Issue { get; set; }

    // The id the relay gave the zip ("r-20261207-0123456789ab"); empty when the zip was not taken.
    public string FileId { get; set; } = string.Empty;

    // empty: sent; "not-set-up": no relay address, or the relay keeps no files yet (503); "offline"; "later" (429);
    // "too-large" (over MaxZipBytes); "refused" (another 4xx); "failed" (5xx).
    public string Stopped { get; set; } = string.Empty;

    public bool Sent => Stopped.Length == 0 && Issue > 0;
}

// Settings > Report a problem > "Send report" (docs/logging.md "Problem report"): the zip goes to the report relay's
// POST /report-file, which keeps it in the developer's PRIVATE repository (never public), and answers its id; then the
// issue is made through the relay's POST /report (kind "user": the user's text, the versions and "Report file received
// (id ...), kept private"). Only on the user's press and after the confirm dialog. JoyPro holds no token.
public static class ProblemReportUpload
{
    // The relay's limit (tools/report-relay/src/logic.js MAX_FILE_BYTES).
    public const long MaxZipBytes = 50L * 1024 * 1024;

    private static HttpClient? client;

    // The zip's address next to the report address: ".../report" -> ".../report-file", ".../" -> ".../report-file".
    public static string FileUrl(string relayUrl)
    {
        if (!Uri.TryCreate(relayUrl, UriKind.Absolute, out Uri? uri))
            return string.Empty;
        string path = uri.AbsolutePath;
        if (path.EndsWith("/report", StringComparison.Ordinal))
            path = path[..^"/report".Length];
        UriBuilder builder = new(uri) { Path = path.TrimEnd('/') + "/report-file", Query = string.Empty };
        return builder.Uri.ToString();
    }

    // progress: one line per step (the Settings page shows it under the buttons).
    public static async Task<ProblemUploadResult> SendAsync(string zipPath, string description, IProgress<string>? progress = null, CancellationToken cancel = default)
    {
        ProblemUploadResult result = new();
        string url = AutoReportSender.RelayUrl();
        if (url.Length == 0)
        {
            result.Stopped = "not-set-up";
            return result;
        }
        long size = new FileInfo(zipPath).Length;
        if (size > MaxZipBytes)
        {
            result.Stopped = "too-large";
            JoyProLog.Info("Report", "Problem report not uploaded: " + size.ToString(CultureInfo.InvariantCulture) + " bytes is over the relay's limit");
            return result;
        }

        progress?.Report(T("Uploading the report ({0} MB, kept private)...", (size / 1024.0 / 1024.0).ToString("0.0", Localization.Loc.Culture)));
        (HttpStatusCode? status, JsonElement? answer) = await PostAsync(FileUrl(url), () =>
        {
            StreamContent content = new(new FileStream(zipPath, FileMode.Open, FileAccess.Read, FileShare.Read));
            content.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
            content.Headers.ContentLength = size;
            return content;
        }, TimeSpan.FromMinutes(10), cancel);
        // (a relay of 2.7.7 has no /report-file yet: 404 means the same as 503)
        if (status == HttpStatusCode.NotFound)
            status = HttpStatusCode.ServiceUnavailable;
        if (Stop(result, status))
            return result;
        string id = answer is { } a && a.TryGetProperty("id", out JsonElement idElement) && idElement.ValueKind == JsonValueKind.String ? idElement.GetString() ?? string.Empty : string.Empty;
        if (id.Length == 0)
        {
            result.Stopped = "failed";
            return result;
        }
        result.FileId = id;

        progress?.Report(T("Creating the issue..."));
        string json = AutoReports.BuildUserPayload(description, id);
        (status, answer) = await PostAsync(url, () => new StringContent(json, Encoding.UTF8, "application/json"), TimeSpan.FromSeconds(30), cancel);
        if (Stop(result, status))
            return result;
        if (answer is { } b && b.TryGetProperty("issue", out JsonElement number) && number.ValueKind == JsonValueKind.Number)
            result.Issue = number.GetInt32();
        if (result.Issue <= 0)
            result.Stopped = "failed";
        else
        {
            JoyProLog.Info("Report", "Problem report sent: issue #" + result.Issue.ToString(CultureInfo.InvariantCulture) + ", file " + id + " (kept private)");
            // The Reports page lists it (offline too) with the text the user wrote, scrubbed like the issue.
            string text = LogScrubber.Scrub((description ?? string.Empty).Trim());
            string first = text.Split('\n')[0].Trim();
            MyReports.Record(result.Issue, T("Problem: {0}", first.Length > 80 ? first[..80] + "..." : first.Length > 0 ? first : T("(no description)")), "user", text);
        }
        return result;
    }

    // A status that is no success sets Stopped (true: stop).
    private static bool Stop(ProblemUploadResult result, HttpStatusCode? status)
    {
        if (status == null)
        {
            result.Stopped = "offline";
            return true;
        }
        int code = (int)status.Value;
        if (code is >= 200 and < 300)
            return false;
        result.Stopped = code switch
        {
            503 => "not-set-up",
            429 => "later",
            413 => "too-large",
            >= 400 and < 500 => "refused",
            _ => "failed"
        };
        JoyProLog.Info("Report", "The report relay answered " + code.ToString(CultureInfo.InvariantCulture) + " to the problem report (" + result.Stopped + ")");
        return true;
    }

    private static async Task<(HttpStatusCode? Status, JsonElement? Answer)> PostAsync(string url, Func<HttpContent> content, TimeSpan timeout, CancellationToken cancel)
    {
        try
        {
            using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            limit.CancelAfter(timeout);
            using HttpRequestMessage request = new(HttpMethod.Post, url);
            request.Content = content();
            request.Headers.Add("x-joypro-report", "1");
            // The reporter key (ReporterIdentity): the relay gives the issue to this PC's reporter (the Reports page).
            if (ReporterIdentity.Key() is { Length: > 0 } reporter)
                request.Headers.Add(ReporterIdentity.Header, reporter);
            using HttpResponseMessage response = await Client.SendAsync(request, limit.Token);
            JsonElement? answer = null;
            try
            {
                string body = await response.Content.ReadAsStringAsync(limit.Token);
                using JsonDocument doc = JsonDocument.Parse(body);
                answer = doc.RootElement.Clone();
            }
            catch (JsonException)
            {
            }
            return (response.StatusCode, answer);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException or IOException)
        {
            JoyProLog.Info("Report", "The report relay could not be reached: " + ex.Message);
            return (null, null);
        }
    }

    private static HttpClient Client
    {
        get
        {
            if (client != null)
                return client;
            // (the per-request limit above: a 50 MB upload on a slow line takes minutes)
            HttpClient made = new() { Timeout = Timeout.InfiniteTimeSpan };
            made.DefaultRequestHeaders.UserAgent.ParseAdd("JoyPro2/" + AppInfo.Version.Split('+')[0]);
            return Interlocked.CompareExchange(ref client, made, null) ?? made;
        }
    }
}
