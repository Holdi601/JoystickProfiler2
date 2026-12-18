using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using JoyPro.Logging;

namespace JoyPro.Gui.ViewModels;

// One of the user's reports in the Reports page's list.
public sealed class MyReportItem
{
    public MyReportItem(MyReport report)
    {
        Report = report;
    }

    public MyReport Report { get; }

    public int Issue => Report.Issue;

    public string Title => Report.Title.Length > 0 ? Report.Title : T("Report #{0}", Report.Issue);

    public string IssueText => "#" + Report.Issue.ToString(CultureInfo.InvariantCulture);

    public string Status => Report.Status;

    public string StatusText => Report.Status switch
    {
        MyReports.Deleted => T("Deleted"),
        MyReports.NewReply => T("New reply"),
        MyReports.Closed => Report.StateReason == "not_planned" ? T("Closed (not planned)") : T("Closed"),
        MyReports.Answered => T("Answered"),
        _ => T("Still open")
    };

    public bool IsNewReply => Status == MyReports.NewReply;
    public bool IsAnswered => Status == MyReports.Answered;
    public bool IsClosed => Status == MyReports.Closed;
    public bool IsDeleted => Status == MyReports.Deleted;

    // A deleted report's chip is greyed.
    public double ChipOpacity => IsDeleted ? 0.6 : 1.0;

    public string KindText => Report.Kind switch
    {
        "user" => T("Your report"),
        "crash" => T("Crash"),
        "error" => T("Error"),
        "wrong-detection" => T("Wrong device"),
        _ => T("Report")
    };

    // "#123 · Your report · sent 12.12.2026 10:00"
    public string Line => IssueText + " · " + KindText + (Report.SentAt is { } at ? " · " + T("sent {0}", at.ToLocalTime().ToString("g", Localization.Loc.Culture)) : string.Empty);

    public string StateTip => Report.Status switch
    {
        MyReports.Deleted => T("The issue is gone from GitHub (deleted or moved). JoyPro keeps its last copy here."),
        MyReports.NewReply => Report.HasUnreadMaintainerReply
            ? T("The developer answered since you last looked. Open it to read the answer.")
            : T("Someone answered since you last looked. Open it to read the answer."),
        MyReports.Closed => T("The developer closed it (fixed, or nothing to change). You can still read it and reply."),
        MyReports.Answered => T("The developer answered. Open it to read the answer."),
        _ => T("Waiting for the developer.")
    };
}

// One message of a report's thread: the report itself, the developer's answers, the user's own replies.
public sealed class MyReportMessage
{
    public string Who { get; init; } = string.Empty;
    public string When { get; init; } = string.Empty;
    public string Text { get; init; } = string.Empty;
    public bool IsMaintainer { get; init; }
    public bool IsMine { get; init; }
}

// The Reports page (docs/logging.md "The Reports page"): a new report (Send report, Save only), the reports sent from
// this PC with their state and threads (Services/MyReports.cs, <data>\Reports\mine.json), a reply from inside JoyPro
// and the waiting automatic reports. The relay is asked when the page opens (at most once a minute), on Refresh, a few
// seconds after the start and then every 15 minutes in the background, only while a report sent from this PC is open
// or was closed in the last two weeks (one small request; nothing else runs).
public sealed partial class MainWindowViewModel
{
    // Tests: a fake relay. The app: HTTPS through HttpClient.
    internal IReportRelayTransport ReportRelayTransport { get; set; } = HttpReportRelayTransport.Shared;

    // Tests: the background refresh's wait after the start.
    internal TimeSpan MyReportsStartDelay { get; set; } = TimeSpan.FromSeconds(8);

    private DateTime lastMyReportsRefresh = DateTime.MinValue;
    private Avalonia.Threading.DispatcherTimer? myReportsTimer;

    // How often the background looks for answers.
    internal static readonly TimeSpan MyReportsCheckInterval = TimeSpan.FromMinutes(15);
    private bool myReportsHooked;

    public ObservableCollection<MyReportItem> MyReportItems { get; } = [];

    public ObservableCollection<MyReportMessage> MyReportThread { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedMyReport), nameof(CanReplyToMyReport), nameof(MyReportReplyNote), nameof(HasMyReportReplyNote))]
    private MyReportItem? selectedMyReport;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanReplyToMyReport))]
    private string myReportReplyText = string.Empty;

    [ObservableProperty]
    private string myReportReplyStatus = string.Empty;

    [ObservableProperty]
    private string myReportsStatus = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanReplyToMyReport))]
    [NotifyCanExecuteChangedFor(nameof(RefreshMyReportsCommand))]
    private bool myReportsBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnreadReports), nameof(ReportsBadgeText), nameof(ReportsNavTip))]
    private int reportsUnreadCount;

    public bool IsReportsStage => CurrentStage == UiStage.Reports;

    public bool HasMyReports => MyReportItems.Count > 0;

    public bool HasSelectedMyReport => SelectedMyReport != null;

    public bool HasUnreadReports => ReportsUnreadCount > 0;

    // A new answer brings the Reports button back into the bar even when the user hid the page (until it is read).
    partial void OnReportsUnreadCountChanged(int value) => UpdateTemporaryNavPages();

    public string ReportsBadgeText => ReportsUnreadCount > 9 ? "9+" : ReportsUnreadCount.ToString(CultureInfo.InvariantCulture);

    public string ReportsNavTip => ReportsUnreadCount > 0
        ? Plural("Report a problem, see your reports and the answers: {0} new reply", "Report a problem, see your reports and the answers: {0} new replies", ReportsUnreadCount)
        : T("Report a problem, see your reports and the developer's answers, reply to them");

    public bool CanReplyToMyReport => SelectedMyReport is { IsDeleted: false } item && !item.Report.Locked && !MyReportsBusy && AutoReportSender.IsSetUp;

    // Why there is no reply box (deleted, locked, no relay).
    public string MyReportReplyNote => SelectedMyReport switch
    {
        null => string.Empty,
        { IsDeleted: true } => T("This issue is gone from GitHub: no more replies."),
        { Report.Locked: true } => T("The developer locked this issue: no more replies."),
        _ when !AutoReportSender.IsSetUp => T("This version has no report address: replies cannot be sent."),
        _ => string.Empty
    };

    public bool HasMyReportReplyNote => MyReportReplyNote.Length > 0;

    [RelayCommand]
    private void GoReports() => CurrentStage = UiStage.Reports;

    // Called when the stage changes (OnCurrentStageChanged).
    private void OnReportsStageChanged(bool shown)
    {
        OnPropertyChanged(nameof(IsReportsStage));
        if (!shown)
            return;
        HookMyReports();
        LoadMyReports();
        RefreshPendingReports();
        // (only when there is something to ask about, and not more than once a minute)
        if (AutoReportSender.IsSetUp && (HasMyReports || AutoReportSettings.SendsAutomatically) && DateTime.UtcNow - lastMyReportsRefresh > TimeSpan.FromMinutes(1))
            _ = RefreshMyReportsAsync();
    }

    private void HookMyReports()
    {
        if (myReportsHooked)
            return;
        myReportsHooked = true;
        // (always posted: a change made while the list is being built, such as "read now", reloads after it)
        MyReports.Changed += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(LoadMyReports);
    }

    // mine.json into the list and the badge (the selection stays on its issue).
    internal void LoadMyReports()
    {
        MyReportsData data = MyReports.Read();
        int? selected = SelectedMyReport?.Issue;
        MyReportItems.Clear();
        foreach (MyReport report in data.Reports)
            MyReportItems.Add(new MyReportItem(report));
        ReportsUnreadCount = MyReports.UnreadCount(data);
        OnPropertyChanged(nameof(HasMyReports));
        MyReportItem? again = selected is int issue ? MyReportItems.FirstOrDefault(i => i.Issue == issue) : null;
        if (!ReferenceEquals(again, SelectedMyReport))
            SelectedMyReport = again;
        else if (again == null)
            MyReportThread.Clear();
        if (MyReportsStatus.Length == 0 && data.LastRefresh is { } at)
            MyReportsStatus = T("Last checked {0}.", at.ToLocalTime().ToString("g", Localization.Loc.Culture));
    }

    partial void OnSelectedMyReportChanged(MyReportItem? oldValue, MyReportItem? value)
    {
        MyReportThread.Clear();
        // (a reload keeps the same issue selected: its reply line and text stay; another report starts empty, so a text
        // meant for one report never goes to another)
        if (oldValue?.Issue != value?.Issue)
        {
            MyReportReplyStatus = string.Empty;
            MyReportReplyText = string.Empty;
        }
        if (value == null)
            return;
        MyReport report = value.Report;
        string body = report.Body.Length > 3000 ? report.Body[..3000] + "\n" + T("(more on GitHub)") : report.Body;
        MyReportThread.Add(new MyReportMessage
        {
            Who = value.KindText,
            When = report.SentAt is { } sent ? sent.ToLocalTime().ToString("g", Localization.Loc.Culture) : string.Empty,
            Text = body.Length > 0 ? body : value.Title,
            IsMine = true
        });
        foreach (MyReportComment comment in report.Comments)
        {
            MyReportThread.Add(new MyReportMessage
            {
                Who = comment.Who == MyReports.Maintainer ? T("Developer") : comment.Who == MyReports.Reporter ? T("You") : T("Someone else"),
                When = comment.At is { } at ? at.ToLocalTime().ToString("g", Localization.Loc.Culture) : string.Empty,
                Text = comment.Text,
                IsMaintainer = comment.Who == MyReports.Maintainer,
                IsMine = comment.Who == MyReports.Reporter
            });
        }
        if (report.HasUnreadReply)
        {
            // Read now: the badge goes down (mine.json keeps it, the list reloads through MyReports.Changed).
            MyReports.MarkSeen(report.Issue);
            report.LastSeenCommentId = Math.Max(report.LastSeenCommentId, report.NewestOthersCommentId);
            ReportsUnreadCount = MyReportItems.Count(i => i.Report.HasUnreadReply);
        }
    }

    [RelayCommand(CanExecute = nameof(CanRefreshMyReports))]
    private async Task RefreshMyReportsAsync()
    {
        if (!AutoReportSender.IsSetUp)
        {
            MyReportsStatus = T("This version has no report address: the list shows what this PC sent, without the answers.");
            return;
        }
        MyReportsBusy = true;
        MyReportsStatus = T("Asking for your reports...");
        lastMyReportsRefresh = DateTime.UtcNow;
        try
        {
            IReportRelayTransport transport = ReportRelayTransport;
            MyReportsResult result = await Task.Run(() => MyReports.RefreshAsync(transport));
            LoadMyReports();
            MyReportsStatus = result.Stopped switch
            {
                "" => T("Up to date ({0}).", DateTime.Now.ToString("t", Localization.Loc.Culture)),
                "not-set-up" => T("The report service does not offer your reports yet: the list shows what this PC sent."),
                "offline" => T("The report service could not be reached (offline?). The list shows the last known state."),
                "later" => T("The report service asks to wait a little. The list shows the last known state."),
                _ => T("The report service did not answer as expected. The list shows the last known state.")
            };
        }
        finally
        {
            MyReportsBusy = false;
        }
    }

    private bool CanRefreshMyReports() => !MyReportsBusy;

    // The x of the open thread: back to the list (nothing is deleted).
    [RelayCommand]
    private void CloseMyReport() => SelectedMyReport = null;

    [RelayCommand]
    private void OpenMyReportOnGitHub()
    {
        if (SelectedMyReport is { } item)
            OpenExternal(item.Report.Url.Length > 0 ? item.Report.Url : MyReports.IssueUrl(item.Issue));
    }

    [RelayCommand]
    private async Task SendMyReportReplyAsync()
    {
        if (SelectedMyReport is not { } item || !CanReplyToMyReport)
            return;
        string text = (MyReportReplyText ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            MyReportReplyStatus = T("Write your reply first.");
            return;
        }
        if (text.Length > MyReports.MaxReplyChars)
        {
            MyReportReplyStatus = T("The reply is too long ({0} characters, at most {1}).", text.Length, MyReports.MaxReplyChars);
            return;
        }
        MyReportsBusy = true;
        MyReportReplyStatus = T("Sending...");
        try
        {
            IReportRelayTransport transport = ReportRelayTransport;
            int issue = item.Issue;
            MyReportsResult result = await Task.Run(() => MyReports.ReplyAsync(transport, issue, text));
            if (result.Ok)
            {
                MyReportReplyText = string.Empty;
                LoadMyReports();
                MyReportReplyStatus = T("Sent: your reply is on issue #{0}.", issue);
                return;
            }
            MyReportReplyStatus = (result.Stopped, result.Status) switch
            {
                (_, 403) => T("The report service says this report is not yours (it was sent from another PC, or before JoyPro kept who sent it)."),
                (_, 410) => T("This issue is gone from GitHub: no more replies."),
                (_, 423) => T("The developer locked this issue: no more replies."),
                ("not-set-up", _) => T("The report service does not take replies yet."),
                ("offline", _) => T("The report service could not be reached (offline?). Your text stays here; try again later."),
                ("later", _) => T("Too many replies in a short time. Your text stays here; try again later."),
                _ => T("The report service did not take the reply. Your text stays here; try again later.")
            };
        }
        finally
        {
            MyReportsBusy = false;
        }
    }

    // The start (StartAutoReports): the badge from mine.json, one look at the relay a few seconds later and then one every
    // 15 minutes, only while this PC has a report worth asking about (MyReport.IsActive). The user sent those reports, so
    // asking for their answers needs no further yes; a new answer shows as the badge on Reports (MyReports.Changed).
    private void StartMyReports()
    {
        HookMyReports();
        LoadMyReports();
        if (!persistUiFiles || !AutoReportSender.IsSetUp)
            return;
        TimeSpan delay = MyReportsStartDelay;
        _ = Task.Run(async () =>
        {
            await Task.Delay(delay);
            await CheckMyReportsInBackgroundAsync();
        });
        myReportsTimer ??= new Avalonia.Threading.DispatcherTimer { Interval = MyReportsCheckInterval };
        myReportsTimer.Tick -= OnMyReportsTimer;
        myReportsTimer.Tick += OnMyReportsTimer;
        myReportsTimer.Start();
    }

    private void OnMyReportsTimer(object? sender, EventArgs e)
    {
        // (the page or Refresh asked a moment ago: no second request)
        if (DateTime.UtcNow - lastMyReportsRefresh > TimeSpan.FromMinutes(5))
            _ = Task.Run(CheckMyReportsInBackgroundAsync);
    }

    // One quiet request when a report is still active; nothing when none is.
    internal async Task<bool> CheckMyReportsInBackgroundAsync()
    {
        if (!MyReports.Read().Reports.Any(r => r.IsActive))
            return false;
        MyReportsResult result = await MyReports.RefreshAsync(ReportRelayTransport);
        if (result.Ok)
            lastMyReportsRefresh = DateTime.UtcNow;
        JoyProLog.Info("Report", "Reports page: background check " + (result.Ok ? "done" : result.Stopped));
        return result.Ok;
    }
}
