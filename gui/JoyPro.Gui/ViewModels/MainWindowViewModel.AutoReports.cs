using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JoyPro.DeviceReference;
using JoyPro.Gui.Services;
using JoyPro.Logging;

namespace JoyPro.Gui.ViewModels;

// One waiting report in Settings > Report a problem.
public sealed class PendingReportItem
{
    public string File { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string When { get; init; } = string.Empty;
}

// Automatic problem reports (Services/AutoReports.cs, docs/logging.md "Automatic problem reports"): the one question
// (the welcome for a new user; the Start page for a user who answered the welcome before 2.7.7), the switch in
// Settings > Privacy and Settings > Report a problem (kept in <data>\Reports\settings.json, it survives a restart),
// the queue with "Send now", and the sends at the start and after each new report.
public sealed partial class MainWindowViewModel
{
    private bool loadingReportSettings;

    // "Send problem reports automatically" (yes / no; ask until answered).
    [ObservableProperty]
    private bool autoSendReports = AutoReportSettings.SendsAutomatically;

    // "Also send the contents of these files (your binds files)": off unless ticked.
    [ObservableProperty]
    private bool reportFileContents = AutoReportSettings.IncludeFileContents;

    // The Start page's question for users who answered the welcome before (once).
    [ObservableProperty]
    private bool needsReportConsent;

    // The welcome asks too (only while the question was never answered).
    [ObservableProperty]
    private bool welcomeAsksReports;

    [ObservableProperty]
    private bool welcomeReportsYes;

    [ObservableProperty]
    private bool welcomeReportsNo;

    [ObservableProperty]
    private string autoReportStatus = string.Empty;

    public ObservableCollection<PendingReportItem> PendingReports { get; } = [];

    public bool HasPendingReports => PendingReports.Count > 0;

    public string PendingReportsSummary
    {
        get
        {
            List<int> sent = AutoReports.SentIssues();
            string waiting = PendingReports.Count == 0
                ? T("No report is waiting.")
                : T("Reports waiting on this PC: {0}.", PendingReports.Count);
            return sent.Count == 0 ? waiting : waiting + " " + T("Sent so far: {0} (issues {1}).", sent.Count, string.Join(", ", sent.Take(5).Select(n => "#" + n.ToString(CultureInfo.InvariantCulture))));
        }
    }

    // What the switch means, in one line under it.
    public string AutoReportModeText => !AutoReportSender.IsSetUp
        ? T("This version has no report address yet: reports stay on this PC until a later version, or until you send them by hand ('Save only' below).")
        : AutoSendReports
            ? T("On: reports are sent in the background when they happen. Nothing else is sent.")
            : T("Off: nothing leaves this PC. Reports wait in the list below until you press 'Send now'.");

    public bool CanSendReportsNow => HasPendingReports && AutoReportSender.IsSetUp;

    partial void OnAutoSendReportsChanged(bool value)
    {
        OnPropertyChanged(nameof(AutoReportModeText));
        if (loadingReportSettings)
            return;
        try
        {
            AutoReportSettings.Consent = value ? AutoReportSettings.Yes : AutoReportSettings.No;
            NeedsReportConsent = false;
            if (value)
                AutoReportSender.Kick();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText = T("The setting could not be saved: {0}", UiErrors.Text(ex));
        }
    }

    partial void OnReportFileContentsChanged(bool value)
    {
        if (loadingReportSettings)
            return;
        try
        {
            AutoReportSettings.IncludeFileContents = value;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText = T("The setting could not be saved: {0}", UiErrors.Text(ex));
        }
    }

    partial void OnWelcomeReportsYesChanged(bool value)
    {
        if (value)
            WelcomeReportsNo = false;
    }

    partial void OnWelcomeReportsNoChanged(bool value)
    {
        if (value)
            WelcomeReportsYes = false;
    }

    // Reads the answer again (start; another JoyPro window changed it).
    internal void LoadReportSettings()
    {
        loadingReportSettings = true;
        try
        {
            AutoReportSettingsData data = AutoReportSettings.Read();
            AutoSendReports = data.Consent == AutoReportSettings.Yes;
            ReportFileContents = data.IncludeFileContents;
        }
        finally
        {
            loadingReportSettings = false;
        }
        OnPropertyChanged(nameof(AutoReportModeText));
    }

    // The question is asked where the user is anyway: in the welcome, else once on the Start page. Not in test runs
    // (the welcome is not shown there either).
    private bool MayAskForReports => persistUiFiles && !IsWelcomeBlockedRun();

    internal void UpdateReportConsentQuestion()
    {
        NeedsReportConsent = MayAskForReports && !IsWelcomeOpen && AutoReportSettings.Consent == AutoReportSettings.Ask;
    }

    // The Start page's Yes / No.
    [RelayCommand]
    private void AnswerReportConsent(string? answer)
    {
        bool yes = string.Equals(answer, "yes", StringComparison.OrdinalIgnoreCase);
        loadingReportSettings = true;
        try
        {
            AutoSendReports = yes;
        }
        finally
        {
            loadingReportSettings = false;
        }
        SaveReportConsent(yes);
        StatusText = yes
            ? T("Problem reports are sent automatically. Change it any time in Settings > Privacy.")
            : T("Problem reports stay on this PC. Change it any time in Settings > Privacy.");
    }

    // The welcome's answer, when the welcome closes (no answer picked: no).
    private void SaveWelcomeReportAnswer()
    {
        if (!WelcomeAsksReports)
            return;
        WelcomeAsksReports = false;
        if (!persistUiFiles)
            return;
        loadingReportSettings = true;
        try
        {
            AutoSendReports = WelcomeReportsYes;
        }
        finally
        {
            loadingReportSettings = false;
        }
        SaveReportConsent(WelcomeReportsYes);
    }

    private void SaveReportConsent(bool yes)
    {
        try
        {
            AutoReportSettings.Consent = yes ? AutoReportSettings.Yes : AutoReportSettings.No;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText = T("The setting could not be saved: {0}", UiErrors.Text(ex));
        }
        NeedsReportConsent = false;
        OnPropertyChanged(nameof(AutoReportModeText));
        if (yes)
            AutoReportSender.Kick();
    }

    // The welcome opens: the question is in it while it was never answered.
    private void PrepareWelcomeReportQuestion()
    {
        WelcomeAsksReports = AutoReportSettings.Consent == AutoReportSettings.Ask;
        NeedsReportConsent = false;
    }

    // ---- the queue ----

    private bool reportQueueHooked;

    internal void RefreshPendingReports()
    {
        if (!Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(RefreshPendingReports);
            return;
        }
        PendingReports.Clear();
        foreach (PendingReportInfo info in AutoReports.Pending())
        {
            PendingReports.Add(new PendingReportItem
            {
                File = info.File,
                Title = info.Title,
                When = info.Created.ToLocalTime().ToString("g", Localization.Loc.Culture)
            });
        }
        OnPropertyChanged(nameof(HasPendingReports));
        OnPropertyChanged(nameof(PendingReportsSummary));
        OnPropertyChanged(nameof(CanSendReportsNow));
    }

    // At the start (after the devices are known): the queue, the question, and a send when the user said yes.
    private void StartAutoReports()
    {
        LoadReportSettings();
        StartMyReports();
        UpdateReportConsentQuestion();
        if (!reportQueueHooked)
        {
            reportQueueHooked = true;
            AutoReports.QueueChanged += (_, _) => RefreshPendingReports();
        }
        AutoReports.Devices = lastHudDevices.Select(d => new ReportDeviceEntry
        {
            Name = DeviceProbe.RemoveGuid(d.Name.Length > 0 ? d.Name : d.Device).Trim(),
            VidPid = d.VidPid,
            Model = d.ModelId
        }).ToList();
        _ = Task.Run(async () =>
        {
            if (AutoReportSettings.SendsAutomatically)
                await AutoReportSender.SendAsync(userAsked: false);
            else
                AutoReports.ImportEngineCrashes();
            RefreshPendingReports();
        });
    }

    [RelayCommand]
    private async Task SendReportsNowAsync()
    {
        AutoReportStatus = T("Sending...");
        ReportSendResult result = await Task.Run(() => AutoReportSender.SendAsync(userAsked: true));
        RefreshPendingReports();
        AutoReportStatus = result.Stopped switch
        {
            "not-set-up" => T("This version has no report address yet; the reports stay on this PC. 'Save only' below makes a zip you can send by hand."),
            "offline" => T("The report service could not be reached (offline?). The reports wait; try again later."),
            "later" => T("The report service asks to wait a little (too many reports). The reports wait; try again later."),
            "busy" => T("Reports are being sent right now."),
            _ when result.Sent == 0 && result.Rejected == 0 => T("Nothing to send."),
            _ => T("Sent: {0}. Issues: {1}.", result.Sent, string.Join(", ", result.Issues.Select(n => "#" + n.ToString(CultureInfo.InvariantCulture)))) +
                 (result.Rejected > 0 ? " " + T("Reports the report service did not take: {0} (kept in {1}).", result.Rejected, AutoReports.RejectedFolder) : string.Empty)
        };
    }

    [RelayCommand]
    private void OpenReportQueueFolder()
    {
        try
        {
            Directory.CreateDirectory(AutoReports.PendingFolder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            UiErrors.Note(ex);
        }
        OpenExternal(AutoReports.PendingFolder);
    }

    [RelayCommand]
    private async System.Threading.Tasks.Task DeletePendingReportAsync(PendingReportItem? item)
    {
        if (item == null)
            return;
        if (!await ConfirmDeleteAsync(T("Delete this report?"), T("It leaves the list and is never sent: {0}", Path.GetFileName(item.File)), "Delete report"))
            return;

        try
        {
            File.Delete(item.File);
            JoyProLog.Info("Report", "Queued report deleted by the user: " + Path.GetFileName(item.File));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AutoReportStatus = UiErrors.Text(ex);
        }
        RefreshPendingReports();
    }
}
