using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace JoyPro.Gui.Services;

// Writes a report for every unhandled exception of the GUI (UI thread, tasks, other threads) and for engine crashes
// (the engine writes "engine-*.txt" into the same folder). On the next start the GUI offers to report them. Each one is
// also queued as an automatic problem report (AutoReports; sent only with the user's yes, AutoReportSender).
public static class CrashReporter
{
    private const string SeenMarker = ".seen";

    // Recent engine commands and output, set by the main view model.
    public static Func<string>? ContextProvider { get; set; }

    public static void Install()
    {
        // A crash that ends the process: the report is written now and sent at the next start (a send cut off halfway
        // would come twice).
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Write(e.ExceptionObject as Exception, "unhandled exception (terminating: " + e.IsTerminating + ")", sendNow: !e.IsTerminating);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            e.SetObserved();
            // A refused write in a background task (a cache, a settings file): the folder question, no crash report.
            if (UiErrors.IsWriteFailure(e.Exception))
            {
                UiErrors.Text(e.Exception);
                return;
            }
            Write(e.Exception, "unobserved task exception");
        };
    }

    public static string Write(Exception? exception, string context, bool sendNow = true)
    {
        JoyPro.Logging.JoyProLog.Error("Crash", "Crash (" + context + ")", exception);
        JoyPro.Logging.JoyProLog.Flush();
        try
        {
            string path = Path.Combine(AppInfo.CrashReportFolder, "gui-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + ".txt");
            StringBuilder sb = new();
            sb.AppendLine("JoyPro2 crash report");
            sb.AppendLine("Time: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            sb.AppendLine("Version: " + AppInfo.Version);
            sb.AppendLine("OS: " + AppInfo.OsDescription);
            sb.AppendLine(".NET: " + Environment.Version);
            sb.AppendLine("Context: " + context);
            sb.AppendLine("Log: " + AppInfo.LogFolder + " (session " + JoyPro.Logging.JoyProLog.SessionId + ")");
            sb.AppendLine();
            sb.AppendLine(exception?.ToString() ?? "(no exception object)");
            string recent = SafeContext();
            if (recent.Length > 0)
            {
                sb.AppendLine();
                sb.AppendLine("Recent engine activity:");
                sb.AppendLine(recent);
            }
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            Queue(exception, context, sendNow);
            return path;
        }
        catch (Exception writeError)
        {
            Queue(exception, context, sendNow);
            JoyPro.Gui.Services.UiErrors.Note(writeError);
            return string.Empty;
        }
    }

    // The automatic problem report (synchronous: the process may be about to end).
    private static void Queue(Exception? exception, string context, bool sendNow)
    {
        if (AutoReports.QueueCrash(exception, context).Length > 0 && sendNow)
            AutoReportSender.Kick();
    }

    private static string SafeContext()
    {
        try
        {
            return ContextProvider?.Invoke() ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    public static List<string> AllReports()
    {
        return Directory.GetFiles(AppInfo.CrashReportFolder, "*.txt")
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .ToList();
    }

    // The version and the time a report was written with ("2.7.9", "2026-12-08 21:14"); empty when the file does not say.
    public static (string Version, string Time) Origin(string reportFile)
    {
        try
        {
            string version = string.Empty, time = string.Empty;
            foreach (string line in File.ReadLines(reportFile).Take(12))
            {
                if (line.StartsWith("Version: ", StringComparison.Ordinal))
                    version = line["Version: ".Length..].Trim();
                else if (line.StartsWith("Time: ", StringComparison.Ordinal))
                    time = line["Time: ".Length..].Trim();
            }
            return (version, time.Length > 16 ? time[..16] : time);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (string.Empty, string.Empty);
        }
    }

    // Reports the user has not been told about yet.
    public static List<string> UnseenReports()
    {
        string marker = Path.Combine(AppInfo.CrashReportFolder, SeenMarker);
        DateTime seen = File.Exists(marker) ? File.GetLastWriteTimeUtc(marker) : DateTime.MinValue;
        return AllReports().Where(f => File.GetLastWriteTimeUtc(f) > seen).ToList();
    }

    public static void MarkSeen()
    {
        string marker = Path.Combine(AppInfo.CrashReportFolder, SeenMarker);
        File.WriteAllText(marker, DateTime.Now.ToString("o", CultureInfo.InvariantCulture));
        File.SetLastWriteTimeUtc(marker, DateTime.UtcNow);
    }
}
