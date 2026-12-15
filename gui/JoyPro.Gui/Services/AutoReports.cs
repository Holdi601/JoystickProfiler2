using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using JoyPro.Logging;

namespace JoyPro.Gui.Services;

// Automatic problem reports (2.7.7, docs/logging.md "Automatic problem reports"): a crash, an error (a write Windows
// refused) or a "Wrong device?" pick waits as one JSON file in <data>\Reports\pending. With the user's yes (asked once:
// the welcome, or the Start page for users who had answered the welcome before; Settings > Privacy and Settings >
// Report a problem change it) AutoReportSender posts it to JoyPro's report relay, which turns it into a GitHub issue,
// and moves it to <data>\Reports\sent with the issue number. Without the yes nothing leaves the PC; Settings > Report a
// problem lists the queue and sends it on "Send now".
//
// What a report holds (ReportPayload, the relay's schema 1, tools/report-relay/src/logic.js): the error or crash text,
// JoyPro's version, the Windows and .NET version, the connected devices with their USB ids and the files JoyPro touched
// (their paths; their contents only with "Also send the contents of these files"). Every text goes through
// LogScrubber (the user folder becomes %USERPROFILE%, the user name, the PC name, e-mail addresses, passwords and
// tokens are removed); the relay scrubs again.
public sealed class ReportPayload
{
    public int Schema { get; set; } = 1;
    public string Kind { get; set; } = string.Empty;
    public string AppVersion { get; set; } = string.Empty;
    public string? Os { get; set; }
    public string? Dotnet { get; set; }
    public string? Language { get; set; }
    public string? Created { get; set; }
    public string? Context { get; set; }
    public ReportException? Exception { get; set; }
    public ReportProblem? Problem { get; set; }
    public ReportDevice? Device { get; set; }
    public List<ReportDeviceEntry>? Devices { get; set; }
    public List<string>? Files { get; set; }
    public List<ReportFileContent>? FileContents { get; set; }
    public string? Log { get; set; }

    // kind "user" (Settings > Report a problem > Send report): the user's text and the id the relay gave the zip.
    public string? Description { get; set; }
    public string? ReportFile { get; set; }
}

public sealed class ReportException
{
    public string Type { get; set; } = string.Empty;
    public string? Message { get; set; }
    public List<string>? Frames { get; set; }
    public string? Text { get; set; }
}

public sealed class ReportProblem
{
    public string Kind { get; set; } = string.Empty;
    public string? Folder { get; set; }
    public string? Detail { get; set; }
}

public sealed class ReportDevice
{
    public string? VidPid { get; set; }
    public string? HidName { get; set; }
    public int? Axes { get; set; }
    public int? Buttons { get; set; }
    public int? Hats { get; set; }
    public List<string>? AxisNames { get; set; }
    public string? GuessedId { get; set; }
    public string? GuessedName { get; set; }
    public string? PickedId { get; set; }
    public string? PickedName { get; set; }
    public string? Where { get; set; }
}

public sealed class ReportDeviceEntry
{
    public string? Name { get; set; }
    public string? VidPid { get; set; }
    public string? Model { get; set; }
}

public sealed class ReportFileContent
{
    public string Name { get; set; } = string.Empty;
    public string? Text { get; set; }
}

// One waiting report as Settings > Report a problem lists it.
public sealed class PendingReportInfo
{
    public string File { get; init; } = string.Empty;
    public string Kind { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public DateTime Created { get; init; }
}

// The user's answer (ask / yes / no) and "Also send the contents of these files": <data>\Reports\settings.json.
public sealed class AutoReportSettingsData
{
    public string Consent { get; set; } = AutoReportSettings.Ask;
    public bool IncludeFileContents { get; set; }
}

public static class AutoReportSettings
{
    public const string Ask = "ask";
    public const string Yes = "yes";
    public const string No = "no";

    private static readonly object Gate = new();
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static event EventHandler? Changed;

    public static string FilePath => Path.Combine(AutoReports.ReportsFolder, "settings.json");

    public static AutoReportSettingsData Read()
    {
        lock (Gate)
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    AutoReportSettingsData? data = JsonSerializer.Deserialize<AutoReportSettingsData>(File.ReadAllText(FilePath), Options);
                    if (data != null)
                    {
                        if (data.Consent is not (Ask or Yes or No))
                            data.Consent = Ask;
                        return data;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                JoyProLog.Warn("Report", "The report settings could not be read: " + ex.Message);
            }
            return new AutoReportSettingsData();
        }
    }

    private static void Write(Action<AutoReportSettingsData> change)
    {
        lock (Gate)
        {
            AutoReportSettingsData data = Read();
            change(data);
            Directory.CreateDirectory(AutoReports.ReportsFolder);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(data, Options), new UTF8Encoding(false));
        }
        Changed?.Invoke(null, EventArgs.Empty);
    }

    // ask (never answered), yes or no.
    public static string Consent
    {
        get => Read().Consent;
        set
        {
            string consent = value is Yes or No ? value : Ask;
            Write(d => d.Consent = consent);
            JoyProLog.Info("Report", "Automatic problem reports: " + consent);
        }
    }

    public static bool SendsAutomatically => Consent == Yes;

    public static bool IncludeFileContents
    {
        get => Read().IncludeFileContents;
        set => Write(d => d.IncludeFileContents = value);
    }
}

public static class AutoReports
{
    public const int MaxPending = 50;
    public const int MaxBytes = 60 * 1024;

    private static readonly JsonSerializerOptions WireOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true
    };

    private static readonly object Gate = new();
    private static readonly HashSet<string> QueuedThisSession = new(StringComparer.Ordinal);

    // The connected devices as the app knows them (set when the Start page's devices are loaded): name, VID:PID, model.
    public static IReadOnlyList<ReportDeviceEntry> Devices { get; set; } = [];

    // Raised when a report was queued, sent or removed (Settings > Report a problem refreshes its list).
    public static event EventHandler? QueueChanged;

    internal static void RaiseQueueChanged() => QueueChanged?.Invoke(null, EventArgs.Empty);

    public static string ReportsFolder => Path.Combine(JoyProDataFolder.Root(), "Reports");

    public static string PendingFolder => Path.Combine(ReportsFolder, "pending");

    public static string SentFolder => Path.Combine(ReportsFolder, "sent");

    // Reports the relay refused for good (does not fit its schema): kept for a look, never sent again.
    public static string RejectedFolder => Path.Combine(ReportsFolder, "rejected");

    // ---- queue ----

    // A crash or an unexpected error of the GUI: written at once (the process may be about to end), sent later.
    // Returns the file (empty when it was not queued). Never throws.
    public static string QueueCrash(Exception? exception, string context, string kind = "crash")
    {
        try
        {
            Exception? root = Unwrap(exception);
            ReportPayload report = NewReport(kind, context);
            report.Exception = ExceptionOf(root, exception);
            string activity = SafeActivity();
            report.Files = TouchedFiles(activity, root);
            report.Log = Tail(activity, 6000);
            return Save(report, kind);
        }
        catch (Exception ex)
        {
            JoyProLog.Warn("Report", "The crash report could not be queued: " + ex.Message);
            return string.Empty;
        }
    }

    // A write Windows refused (UiErrors: Controlled folder access, no permission, a full or missing drive), once per
    // folder and problem in a session.
    public static string QueueWriteError(FolderProbe probe, Exception? write)
    {
        try
        {
            ReportPayload report = NewReport("error", "write refused");
            report.Problem = new ReportProblem { Kind = probe.Problem ?? string.Empty, Folder = probe.Folder, Detail = probe.Detail };
            Exception? root = Unwrap(write);
            if (root != null)
                report.Exception = ExceptionOf(root, write);
            string activity = SafeActivity();
            List<string> files = TouchedFiles(activity, root);
            if (!string.IsNullOrWhiteSpace(probe.Folder))
                files.Insert(0, probe.Folder);
            report.Files = files.Distinct(StringComparer.OrdinalIgnoreCase).Take(100).ToList();
            report.Log = Tail(activity, 4000);
            return Save(report, "error");
        }
        catch (Exception ex)
        {
            JoyProLog.Warn("Report", "The error report could not be queued: " + ex.Message);
            return string.Empty;
        }
    }

    // Engine crash reports (CrashReports\engine-*.txt, written by the engine the app started) become pending reports
    // once. The first time (no list yet) the reports already there are only noted: older crashes are not sent.
    public static int ImportEngineCrashes(string? crashFolder = null)
    {
        int added = 0;
        try
        {
            string folder = crashFolder ?? Path.Combine(JoyProDataFolder.Root(), "CrashReports");
            string ledger = Path.Combine(ReportsFolder, "engine-crashes-queued.txt");
            if (!Directory.Exists(folder))
                return 0;
            List<string> files = Directory.GetFiles(folder, "engine-*.txt").OrderBy(f => f, StringComparer.Ordinal).ToList();
            Directory.CreateDirectory(ReportsFolder);
            if (!File.Exists(ledger))
            {
                File.WriteAllLines(ledger, files.Select(Path.GetFileName).OfType<string>());
                return 0;
            }
            HashSet<string> known = new(File.ReadAllLines(ledger), StringComparer.OrdinalIgnoreCase);
            foreach (string file in files.Where(f => !known.Contains(Path.GetFileName(f))))
            {
                ReportPayload? report = FromEngineCrashText(File.ReadAllText(file));
                if (report != null && Save(report, "crash").Length > 0)
                    added++;
                File.AppendAllLines(ledger, [Path.GetFileName(file)]);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            JoyProLog.Warn("Report", "Engine crash reports could not be read: " + ex.Message);
        }
        return added;
    }

    // An engine crash report (Program.WriteCrashReport) as a report: version, Windows, the command (its first words,
    // no paths), the exception and the files of the run.
    internal static ReportPayload? FromEngineCrashText(string text)
    {
        string[] lines = (text ?? string.Empty).Replace("\r", string.Empty).Split('\n');
        string Field(string name) => lines.FirstOrDefault(l => l.StartsWith(name + ": ", StringComparison.Ordinal))?[(name.Length + 2)..].Trim() ?? string.Empty;
        int start = Array.FindIndex(lines, l => l.StartsWith("Log: ", StringComparison.Ordinal));
        if (start < 0)
            return null;
        int end = Array.FindIndex(lines, start, l => l.StartsWith("Environment and files of this run:", StringComparison.Ordinal));
        string exceptionText = string.Join("\n", lines.Skip(start + 1).Take((end < 0 ? lines.Length : end) - start - 1)).Trim();
        if (exceptionText.Length == 0)
            return null;
        string firstLine = exceptionText.Split('\n')[0];
        int colon = firstLine.IndexOf(": ", StringComparison.Ordinal);
        // (only the command's plain words, "export", "setup apply": no option values, no paths, no names)
        string command = string.Join(" ", Field("Command").Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1).Where(a => Regex.IsMatch(a, "^[a-z][a-z0-9-]*$")).Take(3));
        ReportPayload report = NewReport("crash", "engine" + (command.Length > 0 ? " " + command : string.Empty));
        string engine = Field("Engine");
        if (engine.Length > 0)
            report.AppVersion = ClipS(StripCommit(engine), 40);
        report.Exception = new ReportException
        {
            Type = ClipS(colon > 0 ? firstLine[..colon].Trim() : firstLine.Trim(), 200),
            Message = Clip(colon > 0 ? firstLine[(colon + 2)..].Trim() : string.Empty, 2000),
            Frames = exceptionText.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("at ", StringComparison.Ordinal)).Take(40).Select(l => ClipS(l, 400)).ToList(),
            Text = Clip(exceptionText, 16000)
        };
        string files = end < 0 ? string.Empty : string.Join("\n", lines.Skip(end + 1));
        report.Files = TouchedFiles(files, null);
        return report;
    }

    // The waiting reports, oldest first (crashes, errors and "Wrong device?" picks).
    public static List<string> PendingFiles()
    {
        try
        {
            return Directory.Exists(PendingFolder)
                ? new DirectoryInfo(PendingFolder).GetFiles("*.json").OrderBy(f => f.LastWriteTimeUtc).ThenBy(f => f.Name, StringComparer.Ordinal).Select(f => f.FullName).ToList()
                : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    public static List<PendingReportInfo> Pending()
    {
        List<PendingReportInfo> list = [];
        foreach (string file in PendingFiles())
        {
            ReportPayload? payload = Load(file);
            if (payload == null)
                continue;
            list.Add(new PendingReportInfo
            {
                File = file,
                Kind = payload.Kind,
                Title = TitleOf(payload),
                Created = DateTime.TryParse(payload.Created, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime when) ? when : File.GetLastWriteTimeUtc(file)
            });
        }
        return list;
    }

    // The sent reports' issue numbers, newest first (file names "<stem>-issue-<n>.json").
    public static List<int> SentIssues()
    {
        try
        {
            if (!Directory.Exists(SentFolder))
                return [];
            return new DirectoryInfo(SentFolder).GetFiles("*-issue-*.json").OrderByDescending(f => f.LastWriteTimeUtc)
                .Select(f => Regex.Match(f.Name, @"-issue-(\d+)\.json$")).Where(m => m.Success)
                .Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    // ---- the payload ----

    // The report as the relay takes it: a pending file (a crash, an error, or the "Wrong device?" report with its own
    // field names), scrubbed, with the devices and the touched files' contents when the user wants them, at most 60 KB.
    public static ReportPayload? Load(string file)
    {
        try
        {
            string json = File.ReadAllText(file);
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;
            // "Wrong device?" (WrongDetectionReport: "Kind", "VidPid", ...).
            if (root.TryGetProperty("VidPid", out _))
            {
                WrongDetectionReport? wrong = JsonSerializer.Deserialize<WrongDetectionReport>(json);
                return wrong == null ? null : FromWrongDetection(wrong);
            }
            return JsonSerializer.Deserialize<ReportPayload>(json, WireOptions);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            JoyProLog.Warn("Report", "A queued report could not be read: " + Path.GetFileName(file) + " (" + ex.Message + ")");
            return null;
        }
    }

    internal static ReportPayload FromWrongDetection(WrongDetectionReport wrong)
    {
        ReportPayload report = NewReport("wrong-detection", "Wrong device? (" + wrong.Where + ")");
        report.AppVersion = ClipS(StripCommit(wrong.AppVersion.Length > 0 ? wrong.AppVersion : AppInfo.Version), 40);
        report.Created = wrong.Created;
        report.Device = new ReportDevice
        {
            VidPid = Clip(wrong.VidPid, 20),
            HidName = Clip(wrong.HidName, 200),
            Axes = Math.Clamp(wrong.Axes, 0, 64),
            Buttons = Math.Clamp(wrong.Buttons, 0, 256),
            Hats = Math.Clamp(wrong.Hats, 0, 8),
            AxisNames = wrong.AxisNames.Take(16).Select(a => ClipS(a, 40)).ToList(),
            GuessedId = Clip(wrong.GuessedId, 120),
            GuessedName = Clip(wrong.GuessedName, 200),
            PickedId = Clip(wrong.PickedId, 120),
            PickedName = Clip(wrong.PickedName, 200),
            Where = Clip(wrong.Where, 60)
        };
        return report;
    }

    // The JSON the relay gets: scrubbed, devices filled in, file contents only with the box on, cut to MaxBytes.
    public static string BuildPayload(ReportPayload report, bool includeFileContents)
    {
        if (report.Devices == null || report.Devices.Count == 0)
            report.Devices = DeviceList();
        report.FileContents = includeFileContents ? FileContents(report.Files) : null;
        report.Language ??= Clip(Localization.Loc.Current.Code, 20);
        Scrub(report);
        string json = JsonSerializer.Serialize(report, WireOptions);
        // Too big: the file contents go first, then the activity, then the long exception text.
        if (Encoding.UTF8.GetByteCount(json) > MaxBytes && report.FileContents != null)
        {
            report.FileContents = null;
            json = JsonSerializer.Serialize(report, WireOptions);
        }
        if (Encoding.UTF8.GetByteCount(json) > MaxBytes)
        {
            report.Log = null;
            json = JsonSerializer.Serialize(report, WireOptions);
        }
        if (Encoding.UTF8.GetByteCount(json) > MaxBytes && report.Exception != null)
        {
            report.Exception.Text = Clip(report.Exception.Text, 4000);
            report.Files = report.Files?.Take(20).ToList();
            json = JsonSerializer.Serialize(report, WireOptions);
        }
        return json;
    }

    // A user's report (kind "user"): the text (scrubbed, at most 8000 characters), the versions and the id of the zip
    // the relay keeps privately (POST /report-file); no devices or files (they are in the zip).
    public static string BuildUserPayload(string? description, string? reportFile)
    {
        ReportPayload report = NewReport("user", "Reports page"); // nonloc: the source the relay names in the issue
        report.Devices = null;
        report.Language = Clip(Localization.Loc.Current.Code, 20);
        string text = (description ?? string.Empty).Trim();
        report.Description = text.Length == 0 ? "(no description)" : Clip(LogScrubber.Scrub(text), 8000);
        report.ReportFile = string.IsNullOrEmpty(reportFile) ? null : reportFile;
        Scrub(report);
        return JsonSerializer.Serialize(report, WireOptions);
    }

    internal static void Scrub(ReportPayload r)
    {
        static string? S(string? text) => string.IsNullOrEmpty(text) ? text : LogScrubber.Scrub(text);
        r.Os = Clip(S(r.Os), 200);
        r.Context = Clip(S(r.Context), 300);
        r.Log = Clip(S(r.Log), 12000);
        if (r.Exception != null)
        {
            r.Exception.Type = Clip(S(r.Exception.Type), 200) ?? string.Empty;
            r.Exception.Message = Clip(S(r.Exception.Message), 2000);
            r.Exception.Frames = r.Exception.Frames?.Take(40).Select(f => Clip(S(f), 400) ?? string.Empty).ToList();
            r.Exception.Text = Clip(S(r.Exception.Text), 16000);
        }
        if (r.Problem != null)
        {
            r.Problem.Folder = Clip(S(r.Problem.Folder), 400);
            r.Problem.Detail = Clip(S(r.Problem.Detail), 400);
            r.Problem.Kind = Clip(r.Problem.Kind.Length == 0 ? "unknown" : r.Problem.Kind, 40) ?? "unknown";
        }
        if (r.Device != null)
            r.Device.HidName = Clip(S(r.Device.HidName), 200);
        r.Devices = r.Devices?.Take(40).Select(d => new ReportDeviceEntry { Name = Clip(S(d.Name), 200), VidPid = Clip(d.VidPid, 20), Model = Clip(d.Model, 200) }).ToList();
        r.Files = r.Files?.Take(100).Select(f => Clip(S(f), 400) ?? string.Empty).ToList();
        r.FileContents = r.FileContents?.Take(10).Select(f => new ReportFileContent { Name = Clip(S(f.Name), 400) ?? string.Empty, Text = Clip(S(f.Text), 12000) }).ToList();
    }

    // ---- parts ----

    private static ReportPayload NewReport(string kind, string context) => new()
    {
        Kind = kind,
        AppVersion = Clip(StripCommit(AppInfo.Version), 40) ?? "0.0.0",
        Os = Clip(AppInfo.OsDescription, 200),
        Dotnet = Environment.Version.ToString(3),
        Created = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
        Context = Clip(context, 300),
        Devices = DeviceList()
    };

    private static string StripCommit(string version)
    {
        int plus = (version ?? string.Empty).IndexOf('+');
        return plus > 0 ? version![..plus] : version ?? string.Empty;
    }

    private static List<ReportDeviceEntry> DeviceList() =>
        Devices.Take(40).Select(d => new ReportDeviceEntry { Name = d.Name, VidPid = d.VidPid, Model = d.Model }).ToList();

    // The exception that tells what went wrong: an AggregateException or TargetInvocationException with one inner one
    // is that inner one.
    internal static Exception? Unwrap(Exception? exception)
    {
        Exception? current = exception;
        for (int i = 0; i < 5 && current != null; i++)
        {
            if (current is AggregateException { InnerExceptions.Count: 1 } aggregate)
                current = aggregate.InnerExceptions[0];
            else if (current is System.Reflection.TargetInvocationException { InnerException: { } inner })
                current = inner;
            else
                break;
        }
        return current;
    }

    internal static ReportException ExceptionOf(Exception? root, Exception? whole)
    {
        if (root == null)
            return new ReportException { Type = "(no exception object)" };
        return new ReportException
        {
            Type = root.GetType().FullName ?? root.GetType().Name,
            Message = Clip(root.Message, 2000),
            Frames = (root.StackTrace ?? string.Empty).Replace("\r", string.Empty).Split('\n').Select(l => l.Trim())
                .Where(l => l.StartsWith("at ", StringComparison.Ordinal)).Take(40).Select(l => Clip(l, 400) ?? string.Empty).ToList(),
            Text = Clip((whole ?? root).ToString(), 16000)
        };
    }

    private static string SafeActivity()
    {
        try
        {
            return CrashReporter.ContextProvider?.Invoke() ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static readonly Regex FileLine = new(@"(?m)^\s*(?:read|written|Before write|After write|Read):\s+(?<path>[^|\r\n]+?)\s*(?:\||$)", RegexOptions.CultureInvariant);

    // The files JoyPro touched: the engine's lines of the run ("read: <path> | ...", "written: <path> | ..."), the file
    // of the exception (FileNotFoundException, a refused write).
    internal static List<string> TouchedFiles(string? text, Exception? exception)
    {
        List<string> files = [];
        if (exception is FileNotFoundException { FileName: { Length: > 0 } missing })
            files.Add(missing);
        if (exception != null && JoyProLocations.WriteFailureIn(exception) is { } write && JoyProLocations.FolderOf(write) is { Length: > 0 } folder)
            files.Add(folder);
        foreach (Match match in FileLine.Matches(text ?? string.Empty))
            files.Add(match.Groups["path"].Value.Trim());
        return files.Where(f => f.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Take(100).ToList();
    }

    // The contents of the touched files (only with the user's box on): text files, at most 10,000 characters each and
    // 30,000 together, scrubbed.
    private static List<ReportFileContent>? FileContents(List<string>? files)
    {
        if (files == null || files.Count == 0)
            return null;
        List<ReportFileContent> contents = [];
        int total = 0;
        foreach (string file in files)
        {
            if (contents.Count >= 10 || total >= 30000)
                break;
            try
            {
                // (the paths were scrubbed when the report was queued: %USERPROFILE% back to the folder to read it)
                FileInfo info = new(Environment.ExpandEnvironmentVariables(file));
                if (!info.Exists || info.Length > 4 * 1024 * 1024)
                    continue;
                using FileStream stream = new(info.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using StreamReader reader = new(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                char[] buffer = new char[Math.Min(10000, 30000 - total)];
                int read = reader.ReadBlock(buffer, 0, buffer.Length);
                string text = new(buffer, 0, read);
                if (text.Contains('\0'))
                    continue;
                contents.Add(new ReportFileContent { Name = file, Text = text + (reader.EndOfStream ? string.Empty : "\n... (cut)") });
                total += read;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                // A file that is gone or locked is left out.
            }
        }
        return contents.Count == 0 ? null : contents;
    }

    private static string Tail(string? text, int max)
    {
        string value = text ?? string.Empty;
        return value.Length <= max ? value : value[^max..];
    }

    private static string? Clip(string? text, int max) => text == null ? null : text.Length <= max ? text : text[..max];

    private static string ClipS(string? text, int max) => Clip(text, max) ?? string.Empty;

    // A short line for the queue: "Crash: NullReferenceException (UI thread)", "Wrong device: Rudder Pedals (4098:BEF1)".
    public static string TitleOf(ReportPayload report) => report.Kind switch
    {
        "wrong-detection" => T("Wrong device: {0} ({1}) is {2}", report.Device?.HidName ?? "?", report.Device?.VidPid ?? "?", report.Device?.PickedName ?? report.Device?.PickedId ?? "?"),
        "error" => T("Error: {0}", report.Problem != null ? T("JoyPro could not write to {0}", LogScrubber.Scrub(report.Problem.Folder ?? "?")) : ShortType(report.Exception?.Type)),
        _ => T("Crash: {0} ({1})", ShortType(report.Exception?.Type), report.Context ?? string.Empty)
    };

    private static string ShortType(string? type) => (type ?? "?").Split('.').Last();

    // The same problem twice in one session is queued once (an error in a loop does not fill the folder).
    internal static string LocalFingerprint(ReportPayload report)
    {
        StringBuilder sb = new(report.Kind);
        sb.Append('|').Append(report.Exception?.Type).Append('|').Append(report.Problem?.Kind).Append('|').Append(report.Problem?.Folder);
        foreach (string frame in (report.Exception?.Frames ?? []).Take(5))
            sb.Append('|').Append(Regex.Replace(frame, @"\s+in\s+.*$", string.Empty));
        return sb.ToString();
    }

    private static string Save(ReportPayload report, string kind)
    {
        string key = LocalFingerprint(report);
        lock (Gate)
        {
            if (!QueuedThisSession.Add(key))
                return string.Empty;
        }
        Directory.CreateDirectory(PendingFolder);
        if (Directory.GetFiles(PendingFolder, "*.json").Length >= MaxPending)
        {
            JoyProLog.Warn("Report", "Not queued: " + MaxPending + " reports are waiting already");
            return string.Empty;
        }
        string stem = kind + "-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
        string file = Path.Combine(PendingFolder, stem + ".json");
        for (int n = 2; File.Exists(file); n++)
            file = Path.Combine(PendingFolder, stem + "-" + n.ToString(CultureInfo.InvariantCulture) + ".json");
        // Scrubbed already on disk: the folder holds no user name either.
        Scrub(report);
        File.WriteAllText(file, JsonSerializer.Serialize(report, WireOptions), new UTF8Encoding(false));
        JoyProLog.Info("Report", "Problem report queued: " + Path.GetFileName(file));
        RaiseQueueChanged();
        return file;
    }

    // Tests: the session's "queued once" list.
    internal static void ForgetSession()
    {
        lock (Gate)
            QueuedThisSession.Clear();
    }
}
