# First start and the way in without a profile

What a new user (no JoyPro data, no profile) sees, and why.

## One prompt at the first start

- The welcome (HelpLayer `WelcomePanel`, `MainWindowViewModel.Tours.cs`) is the only prompt. It has three answers:
  **Take the tour** (the tour that fits the PC: DCS / pad / JoyPro 1 way, else the newcomer's tour),
  **Get me going as quickly as possible** (the quick setup = "Lay it out for me"), **I know JoyPro: just open it**.
- The old first-start game setup window is not shown next to it any more: the setup's first step lists the games, and
  **A game is missing?** in the welcome opens the game setup (portable installs). Answering the welcome counts as the
  game setup being done. Users who answered the welcome before but never saw the game setup still get it.
- The welcome also asks once **Send problem reports automatically?** (Yes / No, no answer = No; only while it was
  never answered, `<data>\Reports\settings.json`). A user who answered the welcome before 2.7.7 gets the same question
  once as a notice on the Start page (Yes / No), not as a window. Settings > Privacy changes it (docs/privacy.md).
- Command lists: for a new user (welcome shown, or no profile and no profiles folder) the missing and outdated command
  lists are built in the background (`UpdateCommandListsInBackground`, `MainWindowViewModel.Onboarding.cs`): `db
  check-updates`, then each game's refresh, each in an engine process of its own below normal priority, outside the
  queue of the app's engine calls (the app never shows busy for it, no window comes to the front, no warning popup).
  The welcome and the Start page show one line why ("so JoyPro knows your games' current controls") and the progress.
  The setup's steps that read the lists (`setup aircraft | plan`) wait for it and say so.

## No profile open: the Start page

Three big cards at the top (`NoProfileChoice`): **Open a profile** (file picker), **Create a new profile** (asks where:
the suggestion `Documents\JoyPro2\profiles\My profile.pr0file` stays editable, a bare name goes into that folder),
**Lay it out for me** (recommended for new users; the quick setup). The auto-setup card and the small "Set up my devices
automatically..." button are hidden meanwhile (one way in, not two). The header's New profile asks the same way.

A profile command without a profile no longer ends in "Profile path required for this command.": the status line says
what to do ("No profile is open yet. On the Start page: open a profile, create a new one, or let JoyPro lay it out for
you.").

## Root cause of "Für diesen Befehl ist ein Profilpfad erforderlich" after the wizard

The wizard never made a profile before its work: it relied on the engine call gate silently creating
`My profile.pr0file` at the moment of `setup apply`. Until Apply succeeded there was no profile; a user who left the
wizard at its review (it ended there with Apply and Close, nothing said a profile was needed) or whose Apply did not run
had no profile, while the main window behind the wizard stayed usable: Refresh binds, Export, Layout render, Validate,
Auto group preview ... all ran profile commands and only said "Profile path required for this command.", Save said "Set
profile path before saving.", nothing offered to make one. Now the profile is made where the user chose on the
wizard's first screen, before any work, and the wizard ends on a last screen.

## The setup's start and end (`SetupWizardViewModel.Onboarding.cs`)

- Start (full wizard: step 1; quick path: its first card "Before JoyPro starts", shown only when there is a question):
  where the profile is saved (no profile open), and for every picked game with binds of the user's own (`engine setup
  games`: status `game`): **Keep my binds** (default; the import wizard's import, added to the profile, before the plan,
  always without the game's defaults: only the binds the user made, on the devices they are on - DCS `--include-defaults`
  off whatever the import wizard's setting is; imported relations carry the game's readable command title; the plan
  counts them per command and aircraft, `SetupPlanRelation.OwnBinds`, so "N of your binds kept" = the question's N;
  the planner keeps every bind of the profile and only fills the gaps), **Ignore this game for the layout** (the game
  leaves `ChosenGames`, nothing of it is read or planned), **Let JoyPro propose its own layout for it** (planned like a
  game without binds; the export's one plain question asks before the game's binds are replaced, with a backup).
  No new planner option was needed.
- End (after Apply, both paths): where the profile is saved (+ **Save a copy as...**), **Write it into your games now**
  per game (full wizard; the quick path keeps its one blue **Write to my game**), **Pictures of your layout** as PNG
  files or one PDF (`engine setup render` per device, and per device for up to six main aircraft, into
  `<profile folder>\<profile> - pictures`), **Done**. **Show the list again** returns to the review.

Tests: `OnboardingFlowTests` (real engine, fake DCS + Elite installs with DCS binds, stick + throttle + pedals).
