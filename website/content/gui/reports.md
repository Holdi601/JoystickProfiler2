---
title: Reports
status: full
summary: Report a problem to the developer, see the reports sent from this PC with their state and the developer's answers, and reply to them from inside JoyPro.
---
**Reports** in the bottom bar (the button with the amber outline) is the place to tell the developer about a problem.
You write what happened, JoyPro sends one report, and later you see here whether the developer answered, can reply
to the answer and see when the problem is fixed. A red number on the button counts the answers you have not read yet.

:::video reports-page "The Reports page"
:::

![The Reports page](shot:reports)

```mermaid
flowchart TD
  W["You write what happened<br/>and press Send report"] --> Z["One zip, uploaded<br/>privately (only the<br/>developer opens it)"]
  W --> I["A public GitHub issue<br/>with your text and the versions"]
  I --> A["The developer answers<br/>on the issue"]
  A --> R["Reports page: New reply,<br/>a number on the button"]
  R --> Y["You read it and reply<br/>from inside JoyPro"]
  Y --> A
%% caption: Your name, user folder, e-mail addresses and passwords are removed before anything is sent.
```

:::layer beginner
## New report

1. Write into **What happened?** what you did, what you expected and what happened instead.
2. **Send report**: JoyPro shows what goes in, then makes one zip with your text and what is needed to find the
   problem (JoyPro's logs of at least the last 14 days, errors and crash reports, settings and versions, your devices,
   per game its folders and JoyPro's backups; with **Include my open profile and its history** also your profile, its
   history and the games' current bind files), uploads it privately to the developer and opens a GitHub issue that
   shows only your text and the versions. The status line shows the issue number. Your user name, e-mail addresses and
   passwords are removed. Without a description, JoyPro asks first: **Write a description** or **Send anyway**.
   After a crash it does not ask.
3. **Save only** keeps the zip on your PC instead. **Open GitHub Issue Page** appears when sending did not work (or
   after **Save only**): drag the zip into the issue there, or send it to the developer.

## Your reports

Every report sent from this PC (also the automatic ones) is listed with its state:

| State | What it means |
|---|---|
| Still open | Waiting for the developer. |
| Answered | The developer answered. |
| New reply | The developer or someone else answered since you last looked (the number on the button). |
| Closed | Done: fixed, or nothing to change ("not planned"). You can still read and reply. |
| Deleted | The issue is gone from GitHub. JoyPro keeps its last copy. |

Click a report to read it: first your report, then the answers. The developer's answers have a coloured edge, your
own replies are moved to the right. **Your reply** and **Send reply** post your answer on the issue (only on your own
reports; your user name, e-mail addresses and passwords are removed). **Open on GitHub** shows the issue in your
browser, **Close** goes back to the list.

JoyPro looks for answers when it starts and every 15 minutes while one of your reports is open (or was closed in the
last two weeks). A new answer puts a number on the **Reports** button, also when you hid that page in the bar; it goes
away when you open the report.

## Waiting automatic reports

Crashes, files JoyPro could not write and **Wrong device?** picks wait here when automatic sending is off (or when
JoyPro was offline). **Send now** sends them, **Open Folder** shows them (one JSON file each).
**Automatic reports settings** opens Settings > Report a problem with the switches.

Is only the grip on your base wrong? Press **Wrong device?** and pick your grip: the grips that fit the base are at
the top of the list. JoyPro sets the grip and sends no report.
:::

:::layer advanced
## Details

- The list lives in `Reports\mine.json` in JoyPro's data folder, so it also works offline. JoyPro asks the report
  service for the newest state when you open the page (at most once a minute), when you press **Refresh**, a few seconds
  after the start, and then every 15 minutes while one of your reports is open or was closed in the last two weeks.
  This does not depend on **Send problem reports automatically**. Without such a report, nothing is checked.
- Only you see your reports: JoyPro sends a key of this PC with every report (made from Windows' machine id with a
  one-way function; the machine id itself never leaves the PC). The report service keeps only a salted hash of that
  key. Reports sent before a reinstall of JoyPro on the same Windows come back by themselves.
- A report sent from another PC, or from a JoyPro without the Reports page, is not in the list.
:::

<!-- entry: SendProblemReportCommand -->
Shows what goes into the report first, then makes one zip with your text from **What happened?** and what is needed to
find the problem, uploads it privately to the developer (only the developer can open it) and opens a GitHub issue
that shows only your text and the versions; the status line shows the issue number and the report shows in **Your
reports**. Your user folder and name are replaced, e-mail addresses and passwords removed. Engine: [[cli:support bundle]].
With no description (fewer than 15 letters), JoyPro asks first: a report without words helps hardly at all, unless
JoyPro crashed. **Write a description** puts the cursor into the box; **Send anyway** sends it as it is. After a crash
(**Report it**) it does not ask.

<!-- entry: CreateProblemReportCommand -->
"Save only": shows what goes into the report first, then saves one zip on this PC with your text from **What happened?** and what
is needed to find the problem (logs, errors, settings, devices, the games' folders and JoyPro's backups; the profile
when ticked above) and selects it in Explorer. Your user folder and name are replaced, e-mail addresses and passwords
removed; nothing is sent. Engine: [[cli:support bundle]].

<!-- entry: ShowProblemReportCommand -->
Shows the zip **Send report** or **Save only** made, selected in Explorer, to look into it.

<!-- entry: OpenProblemIssuePageCommand -->
Shown when **Send report** could not send the report, or after **Save only**: opens a new issue on JoyPro's GitHub page in your browser with your description filled in; drag the report zip into the issue's text box there.
JoyPro uploads nothing here.

<!-- entry: bind:SupportIncludeProfile -->
On by default: **Send report** and **Save only** also put your open profile, its history and the games' current bind files (your
binds and device names) into the zip, which helps most to find a problem. Off: the report leaves them out. Kept for
the next start.

<!-- entry: SendReportsNowCommand -->
Sends the waiting automatic problem reports now, also when automatic sending is off. The line below says how many went
and their issue numbers; offline they stay in the list.

<!-- entry: OpenReportQueueFolderCommand -->
Opens the folder of the waiting problem reports (`Reports\pending` in JoyPro's data folder): one JSON file each, the
exact text that would be sent.

<!-- entry: OpenSettingsSectionCommand -->
"Automatic reports settings": opens Settings > Report a problem, where you switch the automatic problem reports on or
off and choose whether the contents of the touched files go with them.

<!-- entry: RefreshMyReportsCommand -->
<!-- easy: Looks for new answers to your reports. -->
Asks the report service for the state of your reports and the developer's answers now. The line below says when the
list was last checked; offline the list shows the last known state.

<!-- entry: OpenMyReportOnGitHubCommand -->
Opens the public GitHub issue of the open report in your browser.

<!-- entry: CloseMyReportCommand -->
Closes the open report and shows only the list again. Nothing is deleted.

<!-- entry: SendMyReportReplyCommand -->
<!-- easy: Sends your answer to the developer. -->
Posts **Your reply** as a comment on the report's public issue, marked as a reply from the reporter. Your user name,
e-mail addresses and passwords are removed first. Only possible on your own reports, and not when the issue is locked
or deleted; at most 4000 characters.
