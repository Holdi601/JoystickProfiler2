---
title: First start
status: full
order: 3
summary: The welcome of the first start and its three answers, the command lists JoyPro reads meanwhile, the Start page without a profile, and linking a game in another folder.
---
The first time JoyPro starts, it looks for your games and asks one question: what do you want to do? Meanwhile it
reads the controls of your games in the background.

:::steps
1. **The welcome**<br>pick one of three answers
2. **Get me going as quickly as possible**<br>or the tour, or just open JoyPro
3. **Write to my game**<br>your stick works in the game
:::

:::video first-start "The first start"
:::

:::layer beginner
## The welcome

![The welcome: three answers](shot:welcome)

| Answer | What starts |
|---|---|
| **Take the tour** | The tour that fits your games: the DCS way, the ACE COMBAT way, the JoyPro 1 way, or a calm tour of JoyPro. |
| **Get me going as quickly as possible** | JoyPro lays out your stick, throttle and pedals for your games by itself. First it asks where to save your profile. You look at the result, say yes, and it writes it into your games. |
| **I know JoyPro: just open it** | Nothing. JoyPro opens. |

JoyPro marks the answer that fits your games as **suggested**: with games and a stick on this PC that is **Get me
going as quickly as possible**, the same as **Lay it out for me** on the Start page. The tour stays one click away.
Press **Start**.

The welcome also asks once: **Send problem reports automatically?** **Yes, send them** lets JoyPro report a crash or
a wrongly detected device by itself; **No, keep them on this PC** sends nothing. See
[[page:faq.html#automatic-problem-reports|Automatic problem reports]].

**A game is missing?** opens the list of games JoyPro found. There you can link a game that is installed somewhere
else (a portable copy, another drive). The same list: Settings > Games > **Run setup again**.

## JoyPro reads the controls of your games

JoyPro needs to know the controls of each game. At the first start it reads them from your installation, in the
background. The welcome and the Start page show a progress bar and say which game it reads. You can go on meanwhile;
the setup waits for it where it needs it.

## No profile yet: the Start page

A profile keeps your controls for all your games. Without one, the Start page shows three big cards on top:

| Card | What happens |
|---|---|
| **Open a profile** | Pick your .pr0file. |
| **Create a new profile** | JoyPro asks where to save it. A name is enough: it goes into Documents\JoyPro2\profiles. |
| **Lay it out for me** (recommended for new users) | The same as **Get me going as quickly as possible**. |
## There is no Save button

JoyPro saves your profile after every change ("Saved" in the top bar). **Undo** and **Redo** work, even after a restart.
:::

:::layer advanced
## Details

- **A game somewhere else** (a portable install, another drive): tick it and press **Browse...** next to
  **Installation**, or **.exe...** to pick the game's program.
- The folder you link is checked at once: "Marker found" or "Marker not found, but the folder is kept as you chose
  it". **Use detected** forgets the link.
- Games that keep their controls in the installation (IL-2, IL-2 Korea, IL-2 1946, Falcon BMS, X-Plane, VTOL VR with
  BYOJoystick) show the location read-only; registry games (Nuclear Option) too.
- A hidden game counts as not installed everywhere (export cards, watcher, filters, the HUD ...); your relations for it
  stay in the profile. Settings > Games lists hidden games with **Show again**.

## The command lists

JoyPro needs each game's list of commands (their names and ids). It builds the list once from your installation.
The Start page shows a notice with **Build List** per game or **Build All Missing Lists**. After a game update a card
says "Game updated: update its command list" with **Update**.

- DCS builds it with the installed modules, without a game window. IL-2 reads the key mapping files the game writes.
  Other games read their own files ([[game:README|command lists on a fresh install]]).
- Ctrl+S saves the profile at once. **History** lists every version.
:::

:::layer technical
## How it works inside

- The GUI runs one [[cli:games installs]] at start (no polling) and shows the window once (`gameSetupDone` in
  `%APPDATA%\JoyPro2\ui-settings.json`). View model: `MainWindowViewModel.GameSetup.cs`, window
  `Views/GameSetupWindow.axaml`.
- **Done** writes everything through the engine: [[cli:games install set]] / `clear`, [[cli:games config set]] /
  `clear`, [[cli:games install disable]] / `enable`, then detects again.
- The marker files of a linked folder: `bin\DCS.exe`, `bin\game\Il-2.exe`, `X4.exe` ...
- Detection per game (`engine\GameInstalls.cs` and each `GameIntegration`): Steam library folders and app ids, known
  install places, the Windows uninstall and apps lists, and the user's own link, which detection never replaces.
- Command lists: [[cli:db check-updates]] reports `no-catalog` for a game without a list; the build runs the game's
  `refresh-db` ([[cli:dcs refresh id]] + [[cli:dcs refresh clean]] for DCS, [[cli:db refresh-il2]],
  [[cli:db refresh-starcitizen]], `engine <game> refresh-db`) and writes only into `%LOCALAPPDATA%\JoyPro2\GameData`.
:::

## Related

- [[page:gui/first-start.html|The first-start window]], every control in it
- [[page:getting-started/quick-start.html|Quick start: make my stick work]]
- [[page:gui/help.html|Help mode and tours]]
