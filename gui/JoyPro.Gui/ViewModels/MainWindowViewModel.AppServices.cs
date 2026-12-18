using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using JoyPro.Logging;

namespace JoyPro.Gui.ViewModels;

// Self-updater, crash notice, problem reporter and the requirements check, all started from the window's Opened event.
public sealed partial class MainWindowViewModel
{
    [ObservableProperty]
    private bool hasCrashReports;

    [ObservableProperty]
    private string crashReportNotice = string.Empty;

    [ObservableProperty]
    private string problemDescription = string.Empty;

    // Settings > Report a problem, "Include my open profile and its history" (ui-settings.json supportIncludeProfile,
    // null: on): the report then also holds the open profile, its history and the games' current bind files. It replaced
    // the report's "Attach my profile" (never saved, off at every start), so there is nothing to carry over.
    [ObservableProperty]
    private bool supportIncludeProfile = true;

    partial void OnSupportIncludeProfileChanged(bool value) => SaveUiSettings();

    [ObservableProperty]
    private string problemReportStatus = string.Empty;

    public ObservableCollection<string> RequirementItems { get; } = [];

    [ObservableProperty]
    private bool hasMissingRequirements;

    // Only a missing component with an installer offers "Install Missing" (an engine that does not start has none).
    [ObservableProperty]
    private bool hasInstallableRequirements;

    [ObservableProperty]
    private string requirementsStatus = string.Empty;

    private List<RequirementStatus> requirements = [];

    // Recent engine commands and output for crash and problem reports.
    public string RecentActivityText
    {
        get
        {
            string[] lines = (OutputText ?? string.Empty).Split('\n');
            return string.Join("\n", lines.Skip(Math.Max(0, lines.Length - 80)));
        }
    }

    private bool startupChecksStarted;

    // Once per run: the window is opened again after "Close to tray" with the same view model.
    public async Task RunStartupChecksAsync()
    {
        if (startupChecksStarted)
            return;
        startupChecksStarted = true;
        CrashReporter.ContextProvider = () => RecentActivityText;
        CheckRequirements();
        // Every folder JoyPro writes (profiles, data, logs, backups, settings): one plain question when Windows refuses
        // one (Controlled folder access, a missing drive), never an error at the first save.
        if (persistUiFiles)
            await CheckJoyProFoldersAsync();
        await CheckEngineStartsAsync();
        await RefreshGameInstallsAsync();
        // A new user sees ONE prompt (docs/ui/first-start.md): the welcome; its answers lead through the games (the
        // setup's first step lists them, "A game is missing?" opens the game setup). Only users who answered the welcome
        // before but never saw the game setup still get the game setup by itself.
        bool setupShown = !ShouldShowWelcome && ShouldShowFirstStartSetup;
        if (setupShown)
            ShowFirstStartSetupIfNeeded();
        // The welcome (once per user, docs/ui/help-and-tours.md).
        ShowWelcomeAfterStartupChecks(setupShown);

        JoyProLog.Info("Startup", "Requirements: " + string.Join(" | ", RequirementItems) + (HasMissingRequirements ? " (something is missing)" : string.Empty));
        List<string> crashes = CrashReporter.UnseenReports();
        if (crashes.Count > 0)
            JoyProLog.Info("Startup", "Unseen crash reports: " + string.Join(", ", crashes.Select(Path.GetFileName)));
        HasCrashReports = crashes.Count > 0;
        CrashReportNotice = CrashNotice(crashes);

        // A new user (the welcome shows, or no profile and no profiles folder yet): the missing and old command lists are
        // brought up to date in the background, with one plain line why (no warning popup). Everyone else: the notice.
        if (persistUiFiles && IsNewUserForUpdates)
            _ = UpdateCommandListsInBackground();
        else
            await CheckDbUpdatesAsync();
        // A DCS update brings DCS's default-bind files back: switch them off again when the user switched that on.
        await AutoApplyDcsDefaultsAsync();
        // The Start page's connected devices (with their pictures).
        await LoadDeviceCardsAsync();
        // Automatic problem reports: the queue, the one question, a send in the background with the user's yes.
        StartAutoReports();
        await StartGameConfigWatcherAsync();
        // The usage recording (always on): catches up with the games' logs, then follows them live.
        _ = StartUsageRecordingAsync();
        if (CheckUpdatesOnStartup)
            await CheckForUpdatesCoreAsync(manual: false);
    }

    // An error of an older version says so: it may be fixed by now, and a report of it must not read like a new one.
    internal string CrashNotice(IReadOnlyList<string> crashes)
    {
        if (crashes.Count == 0)
            return string.Empty;
        (string version, string time) = CrashReporter.Origin(crashes[0]);
        if (version.Length > 0 && version != AppInfo.Version)
            return T("JoyPro2 {0} ran into an error on {1}. You have {2} now, so it may be fixed. Report it if it happens again.", version, time, AppInfo.Version);
        return T("{0} ({1}). Please report it so it can be fixed.", (crashes.Count == 1 ? T("JoyPro2 ran into an error last time") : T("JoyPro2 ran into {0} errors since the last start", crashes.Count)), Path.GetFileName(crashes[0]));
    }

    // The start of a report about an error: which version had it, and when.
    internal string CrashReportStart(string? reportFile)
    {
        (string version, string time) = reportFile == null ? (string.Empty, string.Empty) : CrashReporter.Origin(reportFile);
        return version.Length == 0
            ? T("JoyPro2 ran into an error. What I was doing:\n")
            : T("JoyPro2 {0} ran into an error on {1}. What I was doing:\n", version, time);
    }

    [RelayCommand]
    private void ReportLastCrash()
    {
        ProblemDescription = CrashReportStart(CrashReporter.UnseenReports().FirstOrDefault());
        problemReportIsCrash = true;
        CurrentStage = UiStage.Reports;
        ProblemReportStatus = T("Describe what you were doing, then press 'Send report'. The crash details are added automatically.");
    }

    [RelayCommand]
    private void DismissCrashReports()
    {
        CrashReporter.MarkSeen();
        HasCrashReports = false;
    }

    // ---- Problem report and background logs (docs/logging.md) ----

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProblemReport))]
    private string lastProblemReportPath = string.Empty;

    private string lastProblemIssueUrl = string.Empty;

    public bool HasProblemReport => LastProblemReportPath.Length > 0;

    // "Open GitHub Issue Page" (drag the zip into the issue by hand): only when "Send report" could not upload.
    [ObservableProperty]
    private bool showProblemIssueFallback;

    // The issue "Send report" made (0: none yet).
    [ObservableProperty]
    private int sentProblemIssue;

    // Tests: the upload instead of the relay (ProblemReportUpload.SendAsync).
    internal Func<string, string, IProgress<string>, Task<ProblemUploadResult>>? ProblemUploadOverride { get; set; }

    // How many days the background logs are kept (shared by the GUI, the engine and JoyPro.Ffb: <Logs>\log-settings.txt).
    [ObservableProperty]
    private decimal logRetentionDays = JoyProLogSettings.Read(AppInfo.LogFolder).RetentionDays;

    public string LogFolderText => T("Logs: {0}", AppInfo.LogFolder);

    partial void OnLogRetentionDaysChanged(decimal value)
    {
        int days = JoyProLog.ClampDays((int)Math.Round(value));
        try
        {
            JoyProLogSettings settings = JoyProLogSettings.Read(AppInfo.LogFolder);
            if (settings.RetentionDays == days)
                return;
            settings.RetentionDays = days;
            // The user's own choice stays (an older file with the old default 7 reads as the new default 30).
            settings.RetentionChosen = true;
            settings.Write(AppInfo.LogFolder);
            JoyProLog.Info("Settings", "Logs are kept " + days.ToString(System.Globalization.CultureInfo.InvariantCulture) + " day(s) from now on");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText = T("The log setting could not be saved: {0}", UiErrors.Text(ex));
        }
    }

    // Settings > Report a problem (docs/logging.md "Problem report"). The zip: the engine's support file (engine support
    // bundle: logs, errors, JoyPro's settings and state, devices, the games' folders and backups; with the box "Include my
    // open profile and its history" also the open profile, its history and the games' current bind files) gets
    // report.txt with the description and the diagnostics and this session's engine output. The user sees what goes in
    // first (the confirm dialog). The engine runs off the UI thread and reports its progress in the busy area. When the
    // engine cannot run, the GUI's own smaller zip is made instead (without the profile).
    //   "Send report": the zip is uploaded through the report relay into the developer's PRIVATE repository and the
    //                  relay opens the public issue with the text only (ProblemReportUpload).
    //   "Save only":   the zip stays on this PC (shown in Explorer); nothing is sent.
    [RelayCommand]
    private async Task CreateProblemReportAsync()
    {
        ShowProblemIssueFallback = false;
        ProblemReport? report = await MakeProblemReportAsync(send: false);
        if (report == null)
            return;
        FinishProblemReport(report);
        ProblemReportStatus = T("Done. The report is saved as {0} in {1} (Explorer shows it). Nothing was sent. To send it: press 'Open GitHub Issue Page', and drag the zip into the issue text box (or attach it to your message to the developer). You can open the zip first to see what is in it.", Path.GetFileName(report.ZipPath), Path.GetDirectoryName(report.ZipPath));
        ShowProblemIssueFallback = true;
        OpenExternal("explorer.exe", "/select,\"" + report.ZipPath + "\"");
    }

    // Set by "Report it" after a crash: the crash report itself says what went wrong.
    private bool problemReportIsCrash;

    // Raised to put the cursor into the description box (ReportsView).
    public event Action? ProblemDescriptionFocusRequested;

    // Fewer letters than this: the report says nothing about the problem.
    internal const int ProblemDescriptionMinimumLetters = 15;

    // A report without words helps hardly at all, unless JoyPro crashed: then the crash report carries the error.
    internal bool ProblemDescriptionTooThin()
    {
        if (problemReportIsCrash || CrashReporter.UnseenReports().Count > 0)
            return false;
        string text = (ProblemDescription ?? string.Empty).Trim();
        if (text.StartsWith("Watcher:", StringComparison.OrdinalIgnoreCase))
            text = text["Watcher:".Length..]; // nonloc
        return text.Count(char.IsLetterOrDigit) < ProblemDescriptionMinimumLetters;
    }

    [RelayCommand]
    private async Task SendProblemReportAsync()
    {
        ShowProblemIssueFallback = false;
        if (ProblemDescriptionTooThin())
        {
            ConfirmChoice answer = await ConfirmChoiceAsync(T("Describe the problem first?"),
                T("A report without a description helps us hardly at all, unless JoyPro crashed. The logs rarely show what went wrong in your eyes.") + "\n\n" +
                T("Please write in a few words: what did you do, what did you expect, what happened instead? Which game and aircraft?"),
                T("Send anyway"), T("Write a description"), secondaryIsPrimary: true);
            if (answer != ConfirmChoice.Confirm)
            {
                ProblemReportStatus = T("Write what happened in the box above, then press 'Send report' again.");
                ProblemDescriptionFocusRequested?.Invoke();
                return;
            }
        }

        if (!AutoReportSender.IsSetUp)
        {
            // No relay in this version: the zip is saved, the issue page is the way.
            await CreateProblemReportAsync();
            return;
        }
        ProblemReport? report = await MakeProblemReportAsync(send: true);
        if (report == null)
            return;
        FinishProblemReport(report);
        // (the upload's awaits come back to the UI thread: each step's line is set there, in order)
        StatusProgress progress = new(line => ProblemReportStatus = line);
        ProblemUploadResult result;
        try
        {
            string zip = report.ZipPath;
            string description = ProblemDescription;
            result = ProblemUploadOverride != null
                ? await ProblemUploadOverride(zip, description, progress)
                : await ProblemReportUpload.SendAsync(zip, description, progress);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            JoyProLog.Warn("Report", "The problem report could not be uploaded: " + ex.Message);
            result = new ProblemUploadResult { Stopped = "failed" };
        }
        string name = Path.GetFileName(report.ZipPath);
        if (result.Sent)
        {
            SentProblemIssue = result.Issue;
            problemReportIsCrash = false;
            ProblemReportStatus = T("Sent. Issue #{0} was created with your text; the report file (id {1}) is kept private for the developer. A copy is saved as {2}.", result.Issue, result.FileId, name);
            return;
        }
        string reason = result.Stopped switch
        {
            "not-set-up" => T("This version cannot send reports yet."),
            "offline" => T("The report service could not be reached (offline?)."),
            "later" => T("The report service asks to wait a little (too many reports)."),
            "too-large" => T("The report is larger than 50 MB and cannot be sent."),
            _ => T("The report service did not take the report.")
        };
        ProblemReportStatus = reason + " " + T("The report is saved as {0}: try 'Send report' again later, or press 'Open GitHub Issue Page' and drag the zip into the issue.", name);
        ShowProblemIssueFallback = true;
    }

    // The zip (after the confirm dialog that lists what goes in); null: cancelled or not made.
    private async Task<ProblemReport?> MakeProblemReportAsync(bool send)
    {
        ProblemReportStatus = T("Collecting information...");
        if (NeedsAutosaveFlush)
            await FlushAutosaveAsync();
        bool withProfile = SupportIncludeProfile && !string.IsNullOrWhiteSpace(ProfilePath);
        JoyProLog.Info("Report", "Creating a problem report (profile " + (withProfile ? "included" : "not included") + ", " + (send ? "to send" : "saved only") + ")");
        EngineCommandResult? list = await RunEngineAsync(SupportBundleArguments(true, null), includeProfile: withProfile, mutatesProfile: false, busyLabel: T("Checking the support file..."));
        if (list == null || list.ExitCode != 0)
            return await CreateFallbackReportAsync(list, send);
        List<string> parts = SupportFileEntries(list.StandardOutput);
        string contents = "\n" + string.Join("\n", parts.Take(40)) + (parts.Count > 40 ? "\n" + T("... and {0} more", parts.Count - 40) : string.Empty);
        if (!await ConfirmProblemReportAsync(send, contents))
        {
            ProblemReportStatus = string.Empty;
            return null;
        }
        string diagnostics = await BuildDiagnosticsAsync();
        ProblemReporter.MigrateOldFolder();
        string folder = ProblemReporter.FolderOverride ?? ProblemReporter.DefaultFolder;
        string zip = Path.Combine(folder, "JoyPro2-report-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture) + ".zip");
        try
        {
            Directory.CreateDirectory(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ProblemReportStatus = T("The report could not be created: {0}", UiErrors.Text(ex));
            return null;
        }
        EngineCommandResult? made = await RunEngineAsync(SupportBundleArguments(false, zip), includeProfile: withProfile, mutatesProfile: false, busyLabel: T("Saving the support file..."));
        if (made == null || made.ExitCode != 0 || !File.Exists(zip))
            return await CreateFallbackReportAsync(made, send, confirmed: true);
        try
        {
            string description = ProblemDescription;
            string session = SessionLogPath;
            return await Task.Run(() => ProblemReporter.AddReport(zip, description, diagnostics, [session], parts));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            JoyProLog.Error("Report", "The problem report could not be created", ex);
            ProblemReportStatus = T("The report could not be created: {0}", UiErrors.Text(ex));
            return null;
        }
    }

    // What goes in and where it goes, before anything is made. Sending: the zip is uploaded privately to the developer;
    // when the switches of "Automatic problem reports" are off (no reports, no file contents by themselves), this one
    // dialog is the user's yes for this one report.
    private Task<bool> ConfirmProblemReportAsync(bool send, string contents)
    {
        if (!send)
            return ConfirmAsync(T("Save the report"), T("JoyPro saves one zip on this PC; nothing is sent. Your user folder and user name are replaced (%USERPROFILE%), e-mail addresses and passwords are removed. It holds:") + contents, T("Save only"));
        string message = T("JoyPro makes one zip and uploads it privately to the developer: only the developer can open it. The public GitHub issue shows only your text, the JoyPro and Windows version and the report's id. Your user folder and user name are replaced (%USERPROFILE%), e-mail addresses and passwords are removed. It holds:") + contents;
        if (!AutoReportSettings.SendsAutomatically || !AutoReportSettings.IncludeFileContents)
            message += "\n\n" + T("Your settings send no problem reports or file contents by themselves (Automatic problem reports below). Press 'Send report' to send this one report once.");
        return ConfirmAsync(T("Send report"), message, T("Send report"));
    }

    // The engine did not run: the GUI's own zip (description, diagnostics, logs, crash reports, engine output; without
    // the profile, which only the engine can clean). Asks first unless the dialog was already answered.
    private async Task<ProblemReport?> CreateFallbackReportAsync(EngineCommandResult? failed, bool send, bool confirmed = false)
    {
        JoyProLog.Warn("Report", "The support file could not be made (" + (failed == null ? "the engine did not run" : "exit code " + failed.ExitCode.ToString(System.Globalization.CultureInfo.InvariantCulture)) + "); making the GUI's own report");
        if (send && !confirmed && !await ConfirmProblemReportAsync(send, "\n- report.txt\n- logs/\n- crash-reports/")) // nonloc
        {
            ProblemReportStatus = string.Empty;
            return null;
        }
        string diagnostics = await BuildDiagnosticsAsync();
        try
        {
            return ProblemReporter.Create(ProblemDescription, diagnostics, ProfilePath, includeProfile: false, CrashReporter.AllReports(),
                logFolder: AppInfo.LogFolder, extraFiles: [SessionLogPath]);
        }
        catch (Exception ex)
        {
            JoyProLog.Error("Report", "The problem report could not be created", ex);
            ProblemReportStatus = T("The report could not be created: {0}", UiErrors.Text(ex));
            return null;
        }
    }

    // An IProgress that reports at once on the caller's thread (Progress<T> posts, and its lines could come after the result).
    private sealed class StatusProgress(Action<string> report) : IProgress<string>
    {
        public void Report(string value) => report(value);
    }

    private void FinishProblemReport(ProblemReport report)
    {
        CrashReporter.MarkSeen();
        HasCrashReports = false;
        LastProblemReportPath = report.ZipPath;
        lastProblemIssueUrl = report.IssueUrl;
    }

    // engine support bundle with the box "Include my open profile and its history": --list (what it would hold) or
    // --out <zip>. The box off: --include-profile false (the engine then leaves out the profile, its history and the
    // games' bind files).
    internal List<string> SupportBundleArguments(bool listOnly, string? zip)
    {
        List<string> args = listOnly ? ["support", "bundle", "--list"] : ["--out", zip ?? string.Empty, "support", "bundle"];
        args.Add("--include-profile");
        args.Add(SupportIncludeProfile ? "true" : "false");
        return args;
    }

    // What "engine support bundle --list --text" lists: its parts ("  + logs | JoyPro's logs | 15 file(s) | 19.7 MB", as
    // "- JoyPro's logs: 15 file(s), 19.7 MB") and what is trimmed ("  ! ..."); an engine without parts: its entries
    // ("  - logs/engine.log | JoyPro log | 1234 bytes", as "logs/engine.log (JoyPro log)").
    internal static List<string> SupportFileEntries(string? output)
    {
        List<string> parts = [];
        foreach (string line in (output ?? string.Empty).Split('\n'))
        {
            string trimmed = line.TrimEnd('\r');
            if (trimmed.StartsWith("  + ", StringComparison.Ordinal))
            {
                string[] cells = trimmed.Substring(4).Split(" | ");
                parts.Add(cells.Length >= 4 ? "- " + cells[1] + ": " + cells[2] + ", " + cells[3] : "- " + cells[0]); // nonloc
            }
            else if (trimmed.StartsWith("  ! ", StringComparison.Ordinal))
                parts.Add("  " + trimmed.Substring(4)); // nonloc
        }
        return parts.Count > 0 ? parts : SupportFileEntryNames(output);
    }

    // Every entry of the list ("logs/engine.log (JoyPro log)").
    internal static List<string> SupportFileEntryNames(string? output)
    {
        List<string> entries = [];
        foreach (string line in (output ?? string.Empty).Split('\n'))
        {
            string trimmed = line.TrimEnd('\r');
            if (!trimmed.StartsWith("  - ", StringComparison.Ordinal))
                continue;
            string[] cells = trimmed.Substring(4).Split(" | ");
            entries.Add(cells.Length >= 2 ? cells[0] + " (" + cells[1] + ")" : cells[0]); // nonloc
        }
        return entries;
    }

    [RelayCommand]
    private void OpenProblemIssuePage()
    {
        if (lastProblemIssueUrl.Length > 0)
            OpenExternal(lastProblemIssueUrl);
    }

    [RelayCommand]
    private void ShowProblemReport()
    {
        if (LastProblemReportPath.Length > 0)
            OpenExternal("explorer.exe", "/select,\"" + LastProblemReportPath + "\"");
    }

    [RelayCommand]
    private void OpenLogFolder()
    {
        string folder = AppInfo.LogFolder;
        try
        {
            Directory.CreateDirectory(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            JoyPro.Gui.Services.UiErrors.Note(ex);
        }
        OpenExternal(folder);
    }

    private async Task<string> BuildDiagnosticsAsync()
    {
        StringBuilder sb = new();
        sb.AppendLine(T("Install folder: {0}", AppInfo.InstallFolder));
        sb.AppendLine(T("Log folder: {0} (keep {1} days)", AppInfo.LogFolder, JoyProLogSettings.Read(AppInfo.LogFolder).RetentionDays));
        sb.AppendLine(T("Current page: {0}", CurrentStage));
        sb.AppendLine(T("Engine: {0}", ResolveEnginePath()));
        EngineCommandResult? version = await RunEngineAsync(["version"], includeProfile: false, mutatesProfile: false, busyLabel: N("Collecting diagnostics..."));
        sb.AppendLine(T("Engine version: {0}", (version?.StandardOutput.Trim() ?? "(not available)")));
        EngineCommandResult? devices = await RunEngineAsync(["games", "devices"], includeProfile: false, mutatesProfile: false, busyLabel: N("Collecting diagnostics..."));
        sb.AppendLine();
        sb.AppendLine(devices?.StandardOutput.Trim() ?? T("(device list not available)"));
        sb.AppendLine();
        sb.AppendLine(T("Requirements:"));
        foreach (string item in RequirementItems)
            sb.AppendLine("  " + item);
        if (DbUpdateMessages.Count > 0)
        {
            sb.AppendLine(T("DB notices:"));
            foreach (string message in DbUpdateMessages)
                sb.AppendLine("  " + message);
        }
        sb.AppendLine();
        sb.AppendLine(T("Profile: {0}{1}", (string.IsNullOrWhiteSpace(ProfilePath) ? "(none)" : Path.GetFileName(ProfilePath)), (SupportIncludeProfile && !string.IsNullOrWhiteSpace(ProfilePath) ? " (attached)" : " (not attached)")));
        sb.AppendLine();
        sb.AppendLine(T("Recent engine activity:"));
        sb.AppendLine(RecentActivityText);
        return sb.ToString();
    }

    // "Check Again": the components and then whether the engine really starts, as at program start.
    [RelayCommand]
    private async Task CheckRequirementsAsync()
    {
        CheckRequirements();
        await CheckEngineStartsAsync();
    }

    private void CheckRequirements()
    {
        string engine = ResolveEnginePath();
        string engineFolder = string.IsNullOrWhiteSpace(engine) ? AppInfo.InstallFolder : Path.GetDirectoryName(engine) ?? AppInfo.InstallFolder;
        requirements = RequirementsChecker.Check(engineFolder);
        ShowRequirements();
        RequirementsStatus = HasMissingRequirements
            ? T("Some components the JoyPro engine needs are missing. 'Install Missing' installs them (Windows asks for permission).")
            : T("All required components are installed.");
    }

    private void ShowRequirements()
    {
        RequirementItems.Clear();
        foreach (RequirementStatus item in requirements)
            RequirementItems.Add(item.Display);
        HasMissingRequirements = requirements.Any(r => !r.Ok);
        HasInstallableRequirements = requirements.Any(r => !r.Ok && (r.DownloadUrl.Length > 0 || r.BundledInstaller.Length > 0));
    }

    // The engine is a .NET Framework 4.8 program: if it does not start, nothing else works.
    private async Task CheckEngineStartsAsync()
    {
        if (requirements.Any(r => !r.Ok))
            return;
        EngineCommandResult? result = await RunEngineAsync(["version"], includeProfile: false, mutatesProfile: false, busyLabel: N("Checking the engine..."));
        bool ok = result != null && result.ExitCode == 0;
        requirements.Add(new RequirementStatus
        {
            Name = "JoyPro engine starts",
            Ok = ok,
            Details = ok ? "version " + result!.StandardOutput.Trim() : (result?.StandardError.Trim() is { Length: > 0 } error ? error : "the engine did not run; check antivirus blocking or reinstall JoyPro2")
        });
        ShowRequirements();
        if (!ok)
            RequirementsStatus = T("The JoyPro engine does not start. Details below; 'Report a Problem' in Settings helps if it stays like this.");
    }

    [RelayCommand]
    private async Task InstallMissingRequirementsAsync()
    {
        string engine = ResolveEnginePath();
        string engineFolder = string.IsNullOrWhiteSpace(engine) ? AppInfo.InstallFolder : Path.GetDirectoryName(engine) ?? AppInfo.InstallFolder;
        Progress<string> progress = new(text => RequirementsStatus = text);
        List<string> errors = [];
        foreach (RequirementStatus requirement in requirements.Where(r => !r.Ok && (r.DownloadUrl.Length > 0 || r.BundledInstaller.Length > 0)).ToList())
        {
            string error = await RequirementsChecker.InstallAsync(requirement, engineFolder, progress);
            if (error.Length > 0)
                errors.Add(error);
        }
        CheckRequirements();
        await CheckEngineStartsAsync();
        if (errors.Count > 0)
            RequirementsStatus = string.Join(" ", errors);
    }

    private void OpenExternal(string target, string? arguments = null)
    {
        try
        {
            ExternalProcess.Start(new ProcessStartInfo { FileName = target, Arguments = arguments ?? string.Empty, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            StatusText = T("Could not open {0}: {1}", target, UiErrors.Text(ex));
        }
    }
}
