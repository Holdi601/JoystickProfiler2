using System;
using System.Collections.Generic;
using System.Linq;
using JoyPro.Logging;

namespace JoyPro.Gui.Services;

// The text of an error the user reads (status lines, messages): a write Windows refused (Controlled folder access, no
// write permission, a full or missing drive) becomes plain words with the folder, and the app asks where JoyPro should
// keep its files or how to allow it (WriteBlocked: the main window's folder question). Any other error keeps its message.
// Every place that shows an exception's message goes through Text, so no raw "Access to the path ... is denied" or
// "Could not find file" reaches the user (docs/installs.md "When JoyPro cannot write its folders").
internal static class UiErrors
{
    // Set by the app: the folder question for a refused folder (null in tests and while the window is not up).
    public static Action<FolderProbe>? WriteBlocked { get; set; }

    public static string Text(Exception? ex)
    {
        if (ex == null)
            return string.Empty;
        Exception? write = JoyProLocations.WriteFailureIn(ex);
        if (write == null)
            return ex.Message;
        FolderProbe probe = ProbeOf(write);
        JoyProLog.Warn("Folders", "Write refused: " + probe.Problem + " " + probe.Folder + " (" + probe.Detail + ")");
        // Asked once per folder and problem in a session: a cache or a settings file written again and again does not
        // nag (a save or an export asks before it starts anyway: MainWindowViewModel.EnsureCanWriteAsync).
        lock (Told)
        {
            // A folder inside one already asked about (data\CrashReports after data) is the same question.
            string folder = probe.Folder.TrimEnd('\\', '/');
            if (Told.Any(t => SameOrInside(folder, t) || SameOrInside(t, folder)))
                return WriteProblemText(probe);
            Told.Add(folder);
        }
        // An automatic problem report (once per folder and problem, like the question; sent only with the user's yes).
        if (AutoReports.QueueWriteError(probe, write).Length > 0)
            AutoReportSender.Kick();
        try
        {
            WriteBlocked?.Invoke(probe);
        }
        catch (Exception hookError)
        {
            JoyProLog.Debug("Folders", "The folder question could not be shown: " + hookError.Message);
        }
        return WriteProblemText(probe);
    }

    private static readonly HashSet<string> Told = new(StringComparer.OrdinalIgnoreCase);

    private static bool SameOrInside(string folder, string top) =>
        folder.Equals(top, StringComparison.OrdinalIgnoreCase) || folder.StartsWith(top + "\\", StringComparison.OrdinalIgnoreCase);

    // The folder question may come again (tests; after the user picked another folder).
    public static void ForgetTold()
    {
        lock (Told)
            Told.Clear();
    }

    // A write that failed quietly (a settings file, a cache, a picture kept for later): nothing is shown, but a folder
    // Windows refuses gets the folder question once.
    public static void Note(Exception? ex)
    {
        if (IsWriteFailure(ex))
            Text(ex);
    }

    // True when the exception (or one inside it) is a refused write.
    public static bool IsWriteFailure(Exception? ex) => ex != null && JoyProLocations.WriteFailureIn(ex) != null;

    public static FolderProbe ProbeOf(Exception write)
    {
        FolderProbe probe = new() { Folder = JoyProLocations.FolderOf(write) };
        JoyProLocations.Classify(probe, write);
        return probe;
    }

    // "JoyPro could not write to <folder>." and why, in plain words.
    public static string WriteProblemText(FolderProbe probe) =>
        (probe.Folder.Length > 0 ? T("JoyPro could not write to {0}.", probe.Folder) : T("JoyPro could not write a file.")) + " " + Reason(probe);

    // Why Windows refused, in plain words (also the folder question's lines).
    public static string Reason(FolderProbe probe) => probe.Problem switch
    {
        "missing-drive" => T("The drive or folder is not there (a disconnected drive, or OneDrive is not running?)."),
        "blocked" when probe.LikelyControlledFolderAccess => T("Windows did not let JoyPro write there. That is Controlled folder access in Windows Security: it protects Documents and some other folders from unknown programs, even when JoyPro runs as administrator."),
        "blocked" => T("Windows did not let JoyPro write there (security software, or a folder that is not really there)."),
        "access-denied" => T("Your user may not write there (no write permission)."),
        "read-only" => T("The drive is read-only."),
        "full" => T("The drive is full."),
        _ => T("Windows did not let JoyPro write there ({0}).", probe.Detail)
    };
}
