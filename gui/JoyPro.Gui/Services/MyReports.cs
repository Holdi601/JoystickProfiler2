using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using JoyPro.Logging;

namespace JoyPro.Gui.Services;

// The Reports page's own reports (docs/logging.md "The Reports page"): every report sent from this PC (Send report and
// the automatic ones) is kept in <data>\Reports\mine.json with its issue number, and the relay's POST /my-reports adds
// the state, the thread and the reports the relay knows from before a reinstall (by the reporter key,
// ReporterIdentity). The page works offline from this copy. POST /reply sends the user's answer to a thread.

// One comment of a thread. Who: "maintainer" (the developer), "reporter" (this user, through JoyPro) or "other".
public sealed class MyReportComment
{
    public long Id { get; set; }
    public DateTime? At { get; set; }
    public string Who { get; set; } = "other";
    public string Text { get; set; } = string.Empty;
}

public sealed class MyReport
{
    public int Issue { get; set; }
    public string Title { get; set; } = string.Empty;

    // "user" (Send report), "crash", "error", "wrong-detection", or "" (known only from the relay).
    public string Kind { get; set; } = string.Empty;
    public DateTime? SentAt { get; set; }
    public string Url { get; set; } = string.Empty;

    // The issue's text (the relay's copy; before the first refresh the user's own description).
    public string Body { get; set; } = string.Empty;

    // "open", "closed", "deleted" (the issue is gone: 404 / 410), "unknown" (never read from the relay yet).
    public string State { get; set; } = "unknown";
    public string? StateReason { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public bool Locked { get; set; }

    // The newest comment of someone else (the developer or another user) the user saw (its id): newer ones are a "New
    // reply". The user's own replies never are.
    public long LastSeenCommentId { get; set; }
    public DateTime? LastSeenAt { get; set; }
    public List<MyReportComment> Comments { get; set; } = [];

    [JsonIgnore]
    public bool HasMaintainerReply => Comments.Any(c => c.Who == MyReports.Maintainer);

    [JsonIgnore]
    public bool HasUnreadReply => State != MyReports.Deleted && Comments.Any(c => c.Who != MyReports.Reporter && c.Id > LastSeenCommentId);

    // The developer is among the unread ones (the tip says who answered).
    [JsonIgnore]
    public bool HasUnreadMaintainerReply => State != MyReports.Deleted && Comments.Any(c => c.Who == MyReports.Maintainer && c.Id > LastSeenCommentId);

    // The newest comment of someone else (what "read" moves to).
    [JsonIgnore]
    public long NewestOthersCommentId => Comments.Where(c => c.Who != MyReports.Reporter).Select(c => c.Id).DefaultIfEmpty(0).Max();

    // Still worth asking the relay about in the background: open, or closed in the last two weeks (an answer can follow).
    [JsonIgnore]
    public bool IsActive => State is MyReports.Open or MyReports.Unknown || (State == MyReports.Closed && (UpdatedAt ?? SentAt ?? DateTime.MinValue) > DateTime.UtcNow.AddDays(-14));

    // What the list shows: deleted, new reply, closed, answered, open (in that order of weight).
    [JsonIgnore]
    public string Status => State == MyReports.Deleted ? MyReports.Deleted
        : HasUnreadReply ? MyReports.NewReply
        : State == MyReports.Closed ? MyReports.Closed
        : HasMaintainerReply ? MyReports.Answered
        : MyReports.Open;
}

public sealed class MyReportsData
{
    public int Version { get; set; } = 1;
    public DateTime? LastRefresh { get; set; }
    public List<MyReport> Reports { get; set; } = [];
}

// The outcome of a refresh or a reply. Stopped: empty (done), "not-set-up" (no relay, or the relay's reporter part is not
// set up: 503 / 404), "offline", "later" (429), "refused" (another 4xx; for a reply 403 "not yours", 410 "gone", 423
// "locked"), "failed" (5xx or an answer JoyPro does not understand).
public sealed class MyReportsResult
{
    public string Stopped { get; set; } = string.Empty;
    public int Status { get; set; }
    public MyReportComment? Comment { get; set; }
    public bool Ok => Stopped.Length == 0;
}

// The relay's answer: the status (null: not reached) and the body.
public sealed record RelayAnswer(int? Status, string Body);

// All network of the Reports page goes through this (tests: a fake; the app: HttpReportRelayTransport).
public interface IReportRelayTransport
{
    Task<RelayAnswer> PostJsonAsync(string url, string json, IReadOnlyDictionary<string, string> headers, CancellationToken cancel);
}

public sealed class HttpReportRelayTransport : IReportRelayTransport
{
    public static readonly HttpReportRelayTransport Shared = new();

    private HttpClient? client;

    public async Task<RelayAnswer> PostJsonAsync(string url, string json, IReadOnlyDictionary<string, string> headers, CancellationToken cancel)
    {
        try
        {
            using HttpRequestMessage request = new(HttpMethod.Post, url);
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
            foreach ((string name, string value) in headers)
                request.Headers.TryAddWithoutValidation(name, value);
            using HttpResponseMessage response = await Client.SendAsync(request, cancel);
            return new RelayAnswer((int)response.StatusCode, await response.Content.ReadAsStringAsync(cancel));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException or IOException)
        {
            JoyProLog.Info("Report", "The report relay could not be reached: " + ex.Message);
            return new RelayAnswer(null, string.Empty);
        }
    }

    private HttpClient Client
    {
        get
        {
            if (client != null)
                return client;
            HttpClient made = new() { Timeout = TimeSpan.FromSeconds(30) };
            made.DefaultRequestHeaders.UserAgent.ParseAdd("JoyPro2/" + AppInfo.Version.Split('+')[0]);
            return Interlocked.CompareExchange(ref client, made, null) ?? made;
        }
    }
}

public static class MyReports
{
    public const string Open = "open";
    public const string Closed = "closed";
    public const string Deleted = "deleted";
    public const string Answered = "answered";
    public const string NewReply = "new-reply";
    public const string Unknown = "unknown";
    public const string Maintainer = "maintainer";
    public const string Reporter = "reporter";
    public const int MaxReplyChars = 4000;

    private static readonly object Gate = new();

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    // Raised when mine.json changed (a report was sent, a refresh, a reply): the page and the badge update.
    public static event EventHandler? Changed;

    public static string FilePath => Path.Combine(AutoReports.ReportsFolder, "mine.json");

    // ---- the local copy ----

    public static MyReportsData Read()
    {
        lock (Gate)
        {
            try
            {
                if (File.Exists(FilePath))
                    return JsonSerializer.Deserialize<MyReportsData>(File.ReadAllText(FilePath), Options) ?? new MyReportsData();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                JoyProLog.Warn("Report", "The list of sent reports could not be read: " + ex.Message);
            }
            return new MyReportsData();
        }
    }

    public static void Write(MyReportsData data)
    {
        lock (Gate)
        {
            data.Reports = data.Reports.OrderByDescending(r => r.SentAt ?? DateTime.MinValue).ThenByDescending(r => r.Issue).ToList();
            Directory.CreateDirectory(AutoReports.ReportsFolder);
            string temp = FilePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(data, Options), new UTF8Encoding(false));
            File.Move(temp, FilePath, overwrite: true);
        }
        Changed?.Invoke(null, EventArgs.Empty);
    }

    // Change the copy under the lock and write it (never throws: a full disk only loses this change).
    public static MyReportsData Update(Action<MyReportsData> change)
    {
        MyReportsData data;
        lock (Gate)
        {
            data = Read();
            change(data);
            try
            {
                Write(data);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                JoyProLog.Warn("Report", "The list of sent reports could not be saved: " + ex.Message);
            }
        }
        return data;
    }

    public static bool HasAny() => File.Exists(FilePath) && Read().Reports.Count > 0;

    // A report the relay took (the issue it answered): Send report and the automatic ones.
    public static void Record(int issue, string title, string kind, string? text = null, DateTime? sentAt = null)
    {
        if (issue <= 0)
            return;
        Update(data =>
        {
            MyReport? known = data.Reports.FirstOrDefault(r => r.Issue == issue);
            if (known == null)
            {
                data.Reports.Add(new MyReport
                {
                    Issue = issue,
                    Title = Clip(title, 200),
                    Kind = kind,
                    SentAt = sentAt ?? DateTime.UtcNow,
                    Body = Clip(text ?? string.Empty, 20000),
                    Url = IssueUrl(issue),
                    State = Open
                });
            }
            else if (known.Kind.Length == 0)
            {
                known.Kind = kind;
            }
        });
    }

    // The public issue's page (the relay answers it too; this is the one before the first refresh).
    public static string IssueUrl(int issue) => "https://github.com/Holdi601/JoystickProfiler2/issues/" + issue.ToString(CultureInfo.InvariantCulture);

    public static int UnreadCount(MyReportsData data) => data.Reports.Count(r => r.HasUnreadReply);

    // The user opened the thread: the comments of others count as read.
    public static void MarkSeen(int issue)
    {
        Update(data =>
        {
            if (data.Reports.FirstOrDefault(r => r.Issue == issue) is not { } report)
                return;
            report.LastSeenCommentId = Math.Max(report.LastSeenCommentId, report.NewestOthersCommentId);
            report.LastSeenAt = DateTime.UtcNow;
        });
    }

    // The relay's /my-reports answer onto the copy: new reports are added, known ones get state and thread. "unknown"
    // (the relay did not read that issue this time) and a missing comment list keep what the copy had. A report the
    // relay does not list stays as it is (sent before the relay kept owners, or the relay lost it).
    public static void Merge(MyReportsData data, JsonElement answer, DateTime now)
    {
        if (!answer.TryGetProperty("reports", out JsonElement reports) || reports.ValueKind != JsonValueKind.Array)
            return;
        foreach (JsonElement row in reports.EnumerateArray())
        {
            int issue = row.TryGetProperty("issue", out JsonElement n) && n.ValueKind == JsonValueKind.Number && n.TryGetInt32(out int i) ? i : 0;
            if (issue <= 0)
                continue;
            MyReport? report = data.Reports.FirstOrDefault(r => r.Issue == issue);
            if (report == null)
            {
                report = new MyReport { Issue = issue, SentAt = Date(row, "createdAt") };
                data.Reports.Add(report);
            }
            string title = Str(row, "title");
            if (title.Length > 0)
                report.Title = Clip(title, 200);
            string url = Str(row, "url");
            if (url.StartsWith("https://github.com/", StringComparison.Ordinal))
                report.Url = url;
            else if (report.Url.Length == 0)
                report.Url = IssueUrl(issue);
            string state = Str(row, "state");
            if (state is Open or Closed or Deleted)
            {
                report.State = state;
                if (state != Deleted)
                {
                    report.StateReason = Str(row, "stateReason") is { Length: > 0 } reason ? reason : null;
                    report.Locked = row.TryGetProperty("locked", out JsonElement locked) && locked.ValueKind == JsonValueKind.True;
                    report.UpdatedAt = Date(row, "updatedAt") ?? report.UpdatedAt;
                    string body = Str(row, "body");
                    if (body.Length > 0)
                        report.Body = Clip(body, 20000);
                }
            }
            if (state != Unknown && row.TryGetProperty("comments", out JsonElement comments) && comments.ValueKind == JsonValueKind.Array)
            {
                report.Comments = comments.EnumerateArray().Select(c => new MyReportComment
                {
                    Id = c.TryGetProperty("id", out JsonElement id) && id.ValueKind == JsonValueKind.Number && id.TryGetInt64(out long v) ? v : 0,
                    At = Date(c, "at"),
                    Who = Str(c, "who") is Maintainer or Reporter ? Str(c, "who") : "other",
                    Text = Clip(Str(c, "text"), 8000)
                }).ToList();
            }
        }
        data.LastRefresh = now;
    }

    // ---- the relay ----

    // The endpoints next to the report address: ".../report" -> ".../my-reports", ".../reply".
    public static string EndpointUrl(string relayUrl, string name)
    {
        if (!Uri.TryCreate(relayUrl, UriKind.Absolute, out Uri? uri))
            return string.Empty;
        string path = uri.AbsolutePath;
        if (path.EndsWith("/report", StringComparison.Ordinal))
            path = path[..^"/report".Length];
        UriBuilder builder = new(uri) { Path = path.TrimEnd('/') + "/" + name, Query = string.Empty };
        return builder.Uri.ToString();
    }

    private static Dictionary<string, string> Headers()
    {
        Dictionary<string, string> headers = new(StringComparer.OrdinalIgnoreCase) { ["x-joypro-report"] = "1" };
        string key = ReporterIdentity.Key();
        if (key.Length > 0)
            headers[ReporterIdentity.Header] = key;
        return headers;
    }

    // Asks the relay for this reporter's reports and merges them into mine.json.
    public static async Task<MyReportsResult> RefreshAsync(IReportRelayTransport transport, CancellationToken cancel = default)
    {
        MyReportsResult result = new();
        string relay = AutoReportSender.RelayUrl();
        if (relay.Length == 0 || ReporterIdentity.Key().Length == 0)
        {
            result.Stopped = "not-set-up";
            return result;
        }
        RelayAnswer answer = await transport.PostJsonAsync(EndpointUrl(relay, "my-reports"), "{}", Headers(), cancel);
        if (Stop(result, answer))
            return result;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(answer.Body);
            JsonElement root = doc.RootElement.Clone();
            Update(data => Merge(data, root, DateTime.UtcNow));
        }
        catch (JsonException)
        {
            result.Stopped = "failed";
        }
        return result;
    }

    // Sends the user's reply to his report (the relay scrubs again and posts it as a comment). The text is scrubbed here
    // first, like the reports: the user folder, names, e-mail addresses and passwords never leave the PC.
    public static async Task<MyReportsResult> ReplyAsync(IReportRelayTransport transport, int issue, string text, CancellationToken cancel = default)
    {
        MyReportsResult result = new();
        string clean = LogScrubber.Scrub((text ?? string.Empty).Trim());
        if (clean.Length == 0 || clean.Length > MaxReplyChars)
        {
            result.Stopped = "refused";
            return result;
        }
        string relay = AutoReportSender.RelayUrl();
        if (relay.Length == 0 || ReporterIdentity.Key().Length == 0)
        {
            result.Stopped = "not-set-up";
            return result;
        }
        string json = JsonSerializer.Serialize(new { issue, text = clean, appVersion = AppInfo.Version.Split('+')[0] });
        RelayAnswer answer = await transport.PostJsonAsync(EndpointUrl(relay, "reply"), json, Headers(), cancel);
        if (Stop(result, answer))
            return result;
        MyReportComment comment = new() { Who = Reporter, Text = clean, At = DateTime.UtcNow };
        try
        {
            using JsonDocument doc = JsonDocument.Parse(answer.Body);
            if (doc.RootElement.TryGetProperty("comment", out JsonElement c) && c.ValueKind == JsonValueKind.Object)
            {
                comment.Id = c.TryGetProperty("id", out JsonElement id) && id.ValueKind == JsonValueKind.Number && id.TryGetInt64(out long v) ? v : 0;
                comment.At = Date(c, "at") ?? comment.At;
                if (Str(c, "text") is { Length: > 0 } sent)
                    comment.Text = sent;
            }
        }
        catch (JsonException)
        {
        }
        result.Comment = comment;
        Update(data =>
        {
            if (data.Reports.FirstOrDefault(r => r.Issue == issue) is { } report)
                report.Comments.Add(comment);
        });
        JoyProLog.Info("Report", "Reply sent to issue #" + issue.ToString(CultureInfo.InvariantCulture));
        return result;
    }

    private static bool Stop(MyReportsResult result, RelayAnswer answer)
    {
        if (answer.Status is not int code)
        {
            result.Stopped = "offline";
            return true;
        }
        result.Status = code;
        if (code is >= 200 and < 300)
            return false;
        result.Stopped = code switch
        {
            503 or 404 => "not-set-up",
            429 => "later",
            >= 400 and < 500 => "refused",
            _ => "failed"
        };
        JoyProLog.Info("Report", "The report relay answered " + code.ToString(CultureInfo.InvariantCulture) + " (" + result.Stopped + ")");
        return true;
    }

    private static string Str(JsonElement row, string name) =>
        row.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;

    private static DateTime? Date(JsonElement row, string name) =>
        DateTime.TryParse(Str(row, name), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime at) ? at : null;

    private static string Clip(string text, int max) => text.Length > max ? text[..max] : text;
}
