---
title: Settings
status: full
summary: Every setting of JoyPro in sections that open and close: games, binds, tours, startup, pages, language, appearance, tray, confirmations, updates, privacy, usage, telemetry recording, drawings, problem reports, local AI, components, devices and the expert tools for command lists, DCS defaults and force feedback.
---
The Settings page holds every setting of JoyPro in 26 sections that open and close. A search box finds a setting by a
word ("tray", "update", "photos"), the tabs at the top jump to a section, and you can put the sections in your own
order. Every setting is kept at once and survives a restart; there is no Save button.

:::video settings-page "The Settings page"
:::

![The Settings page with the Games section open](shot:settings)

- **Search the settings**: type a word ("tray"). Only the sections with a matching setting stay, and they open.
- **The tabs at the top** jump to a section.
- **Drag** a section's handle, or a tab, to put the sections in your order.
- **A setting you change** is kept at once, on this PC. A few also change something else: your game folders, DCS files,
  the local AI, the optional components. The force feedback settings go into the open profile.

:::layer beginner
## How the page works

- **Open a section**: click its title. **Open all** / **Close all** at the top right open or close every section;
  the small arrow next to them puts JoyPro's order back with only **Games** open.
- **Find a setting**: type a word into **Search the settings**. Only the sections with a matching setting stay, and
  they open. The x clears the search.
- **Your order**: drag a section by its handle (or a tab at the top) to move it. JoyPro remembers which sections are
  open and their order.
- Settings take effect at once. A few say "at the next start" next to them.

The first start opens **Games** only; everything else is a click away. Most people only ever need **Games**,
**Appearance**, **Language** and **About JoyPro and updates**.

| Section | What you set there |
|---|---|
| Games | Which games you have, linked folders, the game config watcher, the vJoy device JoyPro uses |
| Binds | Follow input, recording of buttons that rest pressed |
| Tours | The welcome, help mode (F1) and every tour, to start again |
| Startup | Open the last profile at start |
| My view | Hide, move and resize single buttons, texts and cards; share your view as a file |
| Pages in the bottom bar | Hide pages, change their order |
| Language | JoyPro's language |
| Appearance | Light, dark or your own colours, text size, UI scale, theme editor |
| Run in the background | The tray helper that keeps watching your games |
| Confirmations | The questions JoyPro asks before a change |
| About JoyPro and updates | Version, project page, updates |
| Privacy | Makers' photos, picture packs, game covers |
| Usage statistics | The Statistics page, the ranking of your most used aircraft |
| Telemetry recording | Record your flights like Tacview |
| Drawings | How JoyPro draws your devices; reset your layout changes |
| Report a problem | The automatic problem reports and the logs (the report itself: the Reports page) |
| Local AI | The optional language model |
| Components | vJoy, HidHide, ViGEmBus and other optional programs |
| Devices | Your devices, their names, replace or remove a device; buttons other programs use |
| Command lists (DB) and game paths | Expert information |
| DCS: default binds | DCS's own default binds in the DCS installation |
| Command lists of DCS, Star Citizen and IL-2 | Expert updates of the command lists |
| Force feedback settings of the games | The games' own force feedback options |
| DCS force feedback: swap and invert | DCS's force feedback direction per device |
:::

## The sections

### Games

![Settings > Games](shot:settings-games)

One card per game JoyPro supports and you have, with its cover, "Installed" or "Not installed", where it is and where
it keeps its controls.

- **Run setup again** opens the [[page:gui/first-start.html|first-start window]] again: tick the games you have, link
  folders, set config locations. **Detect again** looks for the games once more (after you installed or moved one).
- **Watch game configs**: when you change controls JoyPro manages inside a game, JoyPro asks after the game closed
  whether to take the change into your profile ([[page:gui/overlays.html|the game watcher]]).
- **vJoy device JoyPro tunnels into**: None (default) treats every vJoy device as a normal device, for example one
  VoiceAttack drives. A number tells JoyPro that this vJoy device carries JoyPro's own output
  ([[page:gui/vjoy.html|Virtual Joystick]]): imports leave it out and exports never clear it.
- **War Thunder: read the full command list from the game's archives**: on (default), JoyPro unpacks the game's
  `gui.vromfs.bin` and `lang.vromfs.bin` read-only for every aircraft and helicopter action. Off: only JoyPro's own list of
  the War Thunder actions it knows.
- **Hell Let Loose: Vietnam: use the Oodle library of another installed game**: the game's files are compressed and it
  ships no library to read them. With your yes JoyPro uses the one another game on this PC has, where it is. Off:
  JoyPro's own list of the gamepad keys, which is all the Xbox pad mode needs. **Ask again** forgets your answer.
- Per card: **Choose folder...** / **Choose .exe...** link the game's folder (a portable install, another drive); **Use
  detected** forgets the link; **Hide** hides a game you do not have everywhere in JoyPro (your binds for it stay).
  Hidden games are listed at the end with **Show again**.

:::ingame Linked folders and hidden games
Nothing changes in a game here. A linked folder decides where import and export read and write; a hidden game gets no
export card and is not watched.
:::

### Binds

![Settings > Binds](shot:settings-binds)

- **Follow input on the Binds and Relations pages**: press a button (or move an axis a long way) and the page jumps to
  its relation; press it again for the next relation on it. Not while recording or typing.
- **Show the note over the list when follow input jumps** ("BTN 8 on WarBRD: Gear (1/3)"), off by default.
- **Record: also take a button that rests pressed when it is released**: a 3-way switch's middle position or a mode
  switch is pressed all the time; ticked, letting it go during recording counts as that button.

### Game controllers

How the Setup wizard and Auto Assign lay out a game controller (Xbox, PlayStation and similar) that you fly with:

- **Controller style (new)**, the default: the bumpers are two extra layers (RB systems, LB sensors), the triggers the
  rudder, A and B the throttle, X and Y flares and chaff, the D-pad the trim. Every important function is in reach
  without letting go of the sticks.
- **Classic**: the layout of JoyPro 2.7.16 and before; bumpers and triggers are ordinary buttons.

![Settings > Game controllers](shot:settings-pads)

The controller style follows the DCS gamepad layouts of **Tuuvas**
([his list of layouts](https://forum.dcs.world/topic/283264-list-of-xbox-and-playstation-gamepad-layouts-for-dcs-world-aircraft/),
[YouTube](https://www.youtube.com/@Tuuvas)). Thank you! JoyPro uses the same idea for every game, not only DCS.

### Looking around: head tracking or VR

Your answer to the Setup wizard's question **Do you use head tracking or VR?** With head tracking (TrackIR, a face
tracking webcam, a Tobii eye tracker) or VR you look around by turning your head.

- **Yes**: the setup puts no view buttons on your HOTAS in the flight sims, only a button to recenter the view.
- **No**: looking around goes on a hat of your stick or throttle, with a high priority.
- After a change, **Set up again** opens the Setup wizard for the sims the answer concerns. See
  [[page:how-do-i/head-tracking.html|Head tracking and looking around]].

### Tours

Every tour of JoyPro in one place ([[page:gui/help.html|Help mode and tours]]):

- **Show the welcome** opens the question of the first start again: what do you want to do, and which tour fits.
- **Help mode (F1)** switches help mode on: click anything to see what it does.
- **Ask again at the next start**: the welcome shows again when JoyPro starts next, and no tour counts as seen.
- **Only the essentials** / **Every feature**: how many steps the tours of the list show (kept after a restart).
- The list: the five tours of the welcome and the **Tour of the ... page** of every page, each with **Start tour** and
  **seen** once you ran it to its end.

### Startup

![Settings > Startup](shot:settings-startup)

**Open the last profile at start** (on by default) opens the profile you had open last; the path is shown below. The
note explains the profile history: every change is saved by itself and every save is a version in **History** (top
bar). Old versions are thinned out: all of the last day, then one per hour for 7 days, one per day for 60 days, one per
week after that; at most 200 MB per profile and 1 GB for all. Versions you keep stay.

### Simpler views

![Settings > Simpler views](shot:settings-views)

Three switches for a calmer JoyPro, all off at first and kept for the next start; they can be on together.

**Minimalist mode** leaves only **Relations**, **Binds**, **Export** and **Settings** in the bottom bar and hides the
explaining texts, hints, tours and the pictures of devices and cockpits. Warnings, errors and the status line stay,
and every input works as before. The color buttons leave the top bar (**Appearance** here has them). The other pages still open from a link; your games (import, export, undo) are in the
top bar under **More > Your games (Start page)**.

![Minimalist mode: the Binds page with four pages in the bottom bar and no explaining texts or pictures](shot:binds-minimalist)

**Check in its own window**: the bottom bar's **Check** shows the problems in a window of its own instead of on the
Export page. Put it next to the main window; **Open** on a problem shows the relation there while the list stays
([[page:gui/check.html|Check]]).

**JoyPro 1 relation windows** works like JoyPro 1: there is no Relations page, and every relation is edited in a window
of its own ([[gui:binds|Binds page > JoyPro 1 relation windows]]). Auto Group, Auto Assign, the Setup wizard, Lay out
with AI and the suggestions are hidden.

### My view

![Settings > My view](shot:settings-myview)

Build JoyPro as you like it. Press **Change my view**: the window stays as it is, but a click now picks a part instead
of running it.

1. Go to the page you want with the buttons at the bottom.
2. Click a part: a button, a field, a text, a card. **Choose the larger part** picks the group around it, for example
   the whole card instead of one button.
3. Then:
   - **Hide** it (or press Del). It stays visible but pale until you are done, so you can pick it and **Show again**.
   - **Drag** it to another place. The thick line shows where it lands: left of, right of, above or below another part.
     Hold it over a page button, a tab or a closed section to open that, so a button can move to another page or into
     the top bar. It does the same there as before.
   - **Resize** it with the round handle at its corner.
4. **Done** ends it. (Esc first drops the chosen part, then ends it.) Everything is saved at once and kept for the
   next start.

![Change my view: a button is dragged, the thick line shows where it lands](shot:myview-drag)

Nothing is lost:

- While you change your view, **Undo** (Ctrl+Z) takes back the last change.
- The list in this section names every change, each with a **Put it back** of its own.
- **Put everything back...** shows every hidden part and returns moved and resized parts. Hidden pages and the simpler
  views have their own sections in Settings.

A warning itself, the Help button, the Settings button and the sections My view, Simpler views and Pages in the bottom
bar cannot be hidden. In a list (for example the relations)
hiding a part hides it in every row; parts of a row cannot be moved.

**Share your view**: **Export my view...** saves a `.joypro-view` file with your changes, the pages of the bottom bar,
the simpler views and the order of the Settings sections. It holds nothing about your devices, binds or profile.
**Import a view...** uses such a file. Your own view is kept: **Back to my earlier view** changes back, also after a
restart and after you tried several imported views. A view works in every language; parts your version of JoyPro does not have are marked in the list and change
nothing.

### Pages in the bottom bar

![Settings > Pages in the bottom bar](shot:settings-pages)

One row per page of the bottom bar. Untick a page you do not use; drag a row by its handle (or use the arrows) to
change the order. A hidden page still opens from other pages (for example **Open the Modifiers page**) and shows in the
bar while it is open. Settings cannot be hidden. **Reset to default** brings JoyPro's order back with every page shown.

### Language

![Settings > Language](shot:settings-language)

**Language of JoyPro**: English and 38 other languages, or **Windows language** (the display language of Windows, or
English when JoyPro does not have it). The translations are made by a machine and may sound odd; game command names
stay as the game names them. The tray helper's menu follows the language.

### Appearance

![Settings > Appearance](shot:settings-appearance)

- **Colours**: **Light**, **Dark** or **System** (follows Windows), and your own themes with **Use** and **Edit**.
- **Text size** (Ctrl+Plus, Ctrl+Minus, Ctrl+0) and **UI scale** (the whole window: texts, buttons, pictures,
  spacing), both on top of Windows' display scaling; **Reset** next to each.
- **Theme editor: your own colours and fonts**: **New theme from Light** / **New theme from Dark** start a theme;
  **Import...** loads a theme file someone shared. Then name it, pick fonts, line spacing, heading size and every colour,
  with a live preview of a small JoyPro page and a contrast check ("Some texts are hard to read" with **Fix the
  contrast**). **Use this theme**, **Save**, **Duplicate**, **Export...**, **Reset colours** and **Delete** are below the
  colours.

### Run in the background (system tray)

![Settings > Run in the background](shot:settings-tray)

JoyPro can only notice that you changed controls in a game while it runs. A tiny helper keeps watching as an icon in
the system tray after you closed JoyPro; it uses no noticeable CPU and a few MB of memory.

- **Start with Windows (in the tray)**: the helper starts when you sign in; JoyPro's window does not open. No
  administrator rights needed.
- **Close to tray**: closing JoyPro (X) leaves the helper watching. Off: closing JoyPro ends the watching too.
- Tray icon: click to open JoyPro (or to review a game's changes); right-click for "Watching game configs" on or off
  and "Exit".

### Confirmations

![Settings > Confirmations](shot:settings-confirmations)

JoyPro asks before a change that is hard to take back. Everything that deletes, removes, clears or unbinds (the bin,
on every page) always asks first and names what goes; that cannot be switched off, and Ctrl+Z still undoes the change.
The x only ever closes a window, panel or hint, or cancels (Cancel Record). An import that drops changes you did not export yet and an export that removes binds always ask too. The questions
you can switch off are listed here: the first export to a game the profile never imported from and the watcher hint in
the import. A question you switched off
with "Do not ask again" shows here unticked; **Ask everything again** turns them all back on.

### About JoyPro and updates

![Settings > About JoyPro and updates](shot:settings-about)

The version, the build and the licence line, **Project page** and **Release page**, the third-party notices, and the
updates: **Check for updates**, **Install update** (downloads the new version, checks it, installs it and restarts
JoyPro), **Check for updates at start**, and **Offer it again** for a version you skipped. "Where updates come from
(for experts)" names the GitHub repository whose releases JoyPro installs.

### Privacy

![Settings > Privacy](shot:settings-privacy)

JoyPro has no account and no telemetry. It goes online only for update checks, makers' product photos (after you said
yes), game covers missing on this PC, the optional AI model download, optional drivers, a missing .NET Framework and,
only with your yes, problem reports.

- **Makers' product photos**: Ask for each device (default), Always download, Never (only JoyPro's drawings). **Ask
  again for every device** forgets your per-device answers.
- **Download reference photos automatically**: a device's reference photos are fetched in the background when it
  appears (from the original address, or the web archive), checked and kept in your data folder. Off: JoyPro offers
  them and waits for your click.
- **Pictures from JoyPro's releases (cockpits, 3D device views)**: Ask, Always download or Never. Used by the
  [[page:gui/cockpits.html|Cockpits]] page and the 3D device views of the Layout page.
- **Game covers from the internet**: covers Steam has no picture of on this PC are downloaded once. Takes effect at the
  next start.
- **Send problem reports automatically (crashes, errors, wrong devices)**: your answer to the question of the first
  start. On: a crash, a file JoyPro could not write, or a device you marked with **Wrong device?** is sent as a short
  report that becomes a public issue on JoyPro's GitHub page. Sent: the error or crash text, the JoyPro and Windows
  version, your devices with their USB ids and the names of the files JoyPro touched. Not sent: your profile and binds,
  your name, e-mail addresses, or folder paths with your user name. Off: nothing leaves this PC; the reports wait on the
  [[page:gui/reports.html|Reports]] page and in **Report a problem**.

### Usage statistics

![Settings > Usage statistics](shot:settings-usage)

JoyPro notes which games, aircraft and ships you use, from the games' own logs and Steam's playtime, and keeps a summary
on this PC.

- **Show the Statistics page in the bottom bar** (off by default): the [[page:gui/statistics.html|Statistics]] page.
- **Lay out new aircraft like my most used one**: Auto Assign, Auto Group, the Setup wizard and Lay out with AI give an
  aircraft you have not flown yet the layout of your most used aircraft of its class (jets, helicopters, spaceships).
- **Read the games' logs now** reads what your games logged since the last time.
- The ranking "Most used aircraft, ships and vehicles" and "Most used games": **Pin** makes an aircraft the model for
  its class; **Exclude** leaves it out of the ranking.

### Telemetry recording

![Settings > Telemetry recording](shot:settings-telemetry-recording)

Records every round, mission or flight with all the telemetry the game sends (position, attitude, speeds, controls,
engines, weapons, events), like Tacview does for DCS, for every game JoyPro reads telemetry of.

- **Record the telemetry of my games** (off by default), the **Folder** (**Choose...**, **Default folder**, **Open
  folder**), **Values per second**, **Space for recordings** (the oldest go first), **Delete recordings after**, and
  **Also keep the raw data as the game sent it** (about twice the size).
- **Games**: tick the games to record.
- **Recorded sessions**: date, game, aircraft, length and size, a small timeline of the selected one, **Show in
  folder**, **Export for Tacview (ACMI)**, **Export CSV**, **Play on the stick** (feel the flight again with the effects of the Force Feedback page) and
  **Delete**.

### Drawings

![Settings > Drawings](shot:settings-drawings)

How JoyPro draws your devices on the Layout page and the device cards (lines or cel-shaded, JoyPro's colours or your
own), separately for the screen and for cheat sheets and exports. **Reset all my layout changes...** puts every
device's picture back to JoyPro's default (your marker positions, tables and lines, renamed parts, photos, own device
definitions and the layout files the profile uses; the files themselves stay); **Undo reset** right after brings them
back. One device alone: the Layout page, its **Model...** menu. The drawing controls are explained on
[[page:gui/layout.html|Layout]].

### Report a problem

![Settings > Report a problem](shot:settings-report)

The report itself (**What happened?**, **Send report**, **Save only**) and the list of your reports with the
developer's answers are on the [[page:gui/reports.html|Reports]] page of the bottom bar; **Open the Reports page**
here goes there. This section keeps the switches of the automatic reports and how long the logs are kept.

**Automatic problem reports**: crashes, files JoyPro could not write and **Wrong device?** picks become short reports.

- **Send problem reports automatically**: the same switch as in Privacy. On: each report is sent in the background
  when it happens (offline it waits and goes later) and becomes a public issue on JoyPro's GitHub page; the same
  problem again only counts on the open issue. Off: nothing leaves this PC.
- **Also send the contents of these files (for example your binds files)**: off by default; then only the names of
  the files JoyPro touched are sent. On: also up to 10,000 characters of each, with your user name and e-mail
  addresses removed.
- The list shows the reports that wait on this PC (**Delete** takes one out), how many were sent and their issue
  numbers. **Send now** sends the list at once, also when the switch is off. **Open Folder** shows the reports: one
  JSON file each, so you can read exactly what would be sent.

**Keep background logs for** n days (default 30; at most 200 MB together) and **Open Log Folder** are below.

### Local AI

![Settings > Local AI](shot:settings-local-ai)

Optional. JoyPro's offline rules always work; a free open-source language model can additionally read free sentences
in Manage with AI, Edit with AI, the JoyPro assistant and Group by description, and JoyPro checks every answer. It runs
on this PC only while you use it.

- **Use the local AI model**, its status (loaded, ready, off, problem), **Start now**, **Stop now**, **Stop after** n
  **idle minutes**, **Refresh**.
- **Download a model**: the model and runtime (auto, cpu, vulkan, cuda), its size and licences, **I accept the size and
  the licenses above**, **Download and switch on**, **Cancel download**, **Remove model**.
- **Already have llama.cpp and a GGUF model?**: the paths to `llama-server.exe` and the `.gguf` file, **Find on this
  PC**, **Use these files**, **Stop using them**.

### Components

![Settings > Components](shot:settings-components)

- **Needed by JoyPro**: the .NET Framework and the engine's files, with **Check Again** and **Install Missing**.
- **Optional**: one card per free program that is not part of JoyPro: vJoy (virtual joystick), HidHide (hides real
  devices from games), ViGEmBus (virtual Xbox pad), BYOJoystick for VTOL VR, and the local AI model. Each card says
  what it is for, its state, **Project page**, **Windows apps** (repair or uninstall), its licence, the tick "I have
  read..." and **Install**. JoyPro downloads the official installer only after your tick, checks it and runs it;
  Windows asks once for administrator rights. Force feedback needs no extra program.

### Devices

![Settings > Devices](shot:settings-devices)

**Look again** shows a card per connected stick, throttle and pedals and per device your profile uses: its picture
(click it to open the device on the Layout page), name, connected or not, and how many binds it has. The connected
devices come first. The devices that are only in your binds (an old stick, a sold device, an unplugged panel) are in the
group **Not connected (only in your binds)** below, closed, with their number; each card says where it comes from
("From your DCS World binds") and how many binds it has.

- **Remove the ones not connected...** (in that group) lists them all, ticked: untick what you want to keep, then
  **Remove ticked**. Their binds and modifiers leave the profile, the relations stay. JoyPro keeps a copy of the
  profile first and it is one step: **Undo** brings them all back. Your game files are not touched until you export.

- **Device names**: show the alias you gave on the Layout page, or the device's real name.
- **Use its axes for follow input and recording**: for analog keyboards, whose keys also report as axes.
- **Replace...** gives a device's binds to another device, input by input, with a preview (a new stick, a profile from
  an old PC); **Move binds** there asks first and keeps a copy of the profile. **Remove** takes a sold device's binds
out of the profile; it asks first and keeps a copy of the profile too.
- "Device lists and names (for experts)": **List Devices**, **Input Catalog**, **Device Details**, and the old
  **Exchange Device** / **Remove Device Refs** by typed names.

#### Buttons used by other programs

Programs like OpenKneeboard or VoiceAttack listen to your buttons all the time. JoyPro cannot see that. So tell it:

1. Press **Press the button**, then the button on your device. Or pick the device and the button in the lists.
2. Pick the program or type its name.
3. Press **Reserve it**.

You have many buttons in OpenKneeboard or VoiceAttack? Press **Read from OpenKneeboard** or **Read from VoiceAttack**.
JoyPro shows the buttons it finds there. Untick the ones you do not want, then press **Reserve ... buttons**. JoyPro only
reads the other program's file and never changes it.

JoyPro then puts nothing on that button by itself, not even as a shift button. **Check** warns you when your profile uses
it. You can still use the button by hand. The list is for this PC and every profile.

### Command lists (DB) and game paths: information for experts

![Settings > Command lists and game paths](shot:settings-db-expert)

Read-only answers in the Output panel about what JoyPro knows of each game: **DB Summary**, **DB Check**, **DB List**,
**DB Games**, **DB Planes**, **DB Fingerprint**, **Game Paths**, **Games List**, **Games Detect**, with filters for a
game and an aircraft. To read a game's new commands after an update, use **Update** on the game's card on the Start
page.

### DCS: default binds

![Settings > DCS: default binds](shot:settings-dcs-defaults)

DCS puts its own default binds on every device. JoyPro's DCS export already removes them from every device it writes,
in every aircraft. The two options here change the DCS installation itself, for **all** devices; both are off unless
you switch them on.

- **Strip DCS default binds in the DCS install**: every joystick input file of DCS gets its default binds switched off;
  each original is kept as `<file>.nocombo.bak`. **Keep the UI layer's default binds (menus, VR)** leaves the UI layer
  as it is.
- **Remove DCS's device-specific default files from the install**: files such as "Joystick - HOTAS Warthog.lua" move
  into JoyPro's backup folder, so DCS uses its plain default for every device.
- **Preview files**, **Preview device files**, **Apply now** (again after a DCS update), **Restore DCS files**, **Check
  again**; the folders and **Find the folders**; under "Folders and older JoyPro backups": **Put back files an older
  JoyPro moved**.

:::warn
These options change DCS's own files. Some multiplayer servers do not let you in while they are on; **Restore DCS
files** puts DCS's files back. A DCS update or repair brings the original files back; JoyPro switches the option on
again at its next start.
:::

### Command lists of DCS, Star Citizen and IL-2 (for experts)

![Settings > Command lists of DCS, Star Citizen and IL-2](shot:settings-command-lists)

Normally a game's list is built with **Update** on its card on the Start page. Here: only some DCS aircraft, a test run
without writing, and the old click mode.

- **DCS**: pick aircraft (**All** / **None**), **Headless** (recommended: DCS stays closed and JoyPro uses DCS's own
  Lua), **Dry Run**, **Refresh ID DB**, **Refresh Clean DB**; without Headless the legacy click mode with **OCR**,
  **Launch**, **Keep Running** and **Preview Clicks**.
- **Star Citizen DB**: the game branch (LIVE, PTU, ...), **Dry Run**, **Refresh Star Citizen DB**.
- **IL-2 Great Battles DB**: **Dry Run**, **Refresh IL-2 DB**.

### Force feedback settings of the games

![Settings > Force feedback settings of the games](shot:settings-ffb-games)

Every force feedback setting a game offers (strength, effects, per device and, in DCS, per aircraft). JoyPro stores the
values you set in the profile and writes them into the game on export; settings you do not store stay as the game has
them. Pick the **Game**, the **Device** and the **Aircraft** (All aircraft, or one aircraft whose values win), change
values, then **Apply**. **Revert** drops unapplied changes, **Unset** on a row stops storing one setting, **Clear**
removes every stored setting shown. The telemetry force feedback of JoyPro itself is on the
[[page:gui/ffb.html|Force Feedback]] page.

### DCS force feedback: swap and invert per device

![Settings > DCS force feedback](shot:settings-dcs-ffb)

If your force feedback stick pushes the wrong way in DCS: tick **Swap Axis**, **Invert X** or **Invert Y** for it,
then **Apply**. **Clear** gives the device DCS's defaults back. A table of devices with filters (**Connected only**,
**Profile only**), selection buttons and **Apply Selected** / **Clear Selected** / **Clear All**; "Manual single-device
(advanced)" sets one device by name.

:::ingame Swap and invert
DCS reads the force feedback direction per device at start: a swapped or inverted device pushes the other way in every
aircraft.
:::

:::layer advanced
## Tips and interactions

- **Games** and the **first-start window** are two views of the same data: a link set in one shows in the other.
- A game hidden in **Games** disappears from the Start page, the Export cards, the watcher, the game backups and every
  game list; its relations stay in the profile and come back with **Show again**.
- **Watch game configs** and the **tray** options work together: with **Close to tray** the helper keeps watching after
  JoyPro closed and opens JoyPro on the game's changes.
- The **vJoy tunnel** device should match the device chosen on the [[page:gui/vjoy.html|Virtual Joystick]] page; then
  imports never pick up JoyPro's own output as binds and **Also clear my other devices** never empties it.
- **Send report** on the Reports page replaces copying logs by hand: the zip has the session log of the
  [[page:gui/output.html|Output]] panel, the engine's logs and, when you allow it, the profile and its history.
- **Confirmations** that matter most for safety are the export ones; switching them off makes Replace and nuke exports
  run without a question (the game files are still backed up; **Undo last export** on the Export page restores them).
- The **Local AI** status is the same line every AI action of JoyPro shows (the chip "Local AI: off - Turn on" next to
  Manage with AI, the assistant, Fix with AI on the Check).
- **Force feedback settings of the games** and **DCS force feedback** both end up in DCS: invert and swap fall back to
  the per-device values of the DCS table when no game setting stores them.
:::

:::layer technical
## Where the settings live

- PC settings: `%APPDATA%\JoyPro2\ui-settings.json` (window, pages, open sections and their order, theme, language,
  confirmations, privacy answers, tray, local AI choices ...), written at once on every change; themes as JSON files next
  to it. View model: `MainWindowViewModel.SettingsPage.cs` (sections, search, order; `SettingsSectionDefaults` holds the
  ids, titles and search keywords), controls `Views/Controls/SettingsSection.cs`, `SettingsSectionsPanel.cs`,
  `SettingsTabStrip.cs`.
- Game installs and config links: the engine's own settings, through [[cli:games installs]], [[cli:games install set]],
  [[cli:games install disable]], [[cli:games config set]] (`MainWindowViewModel.GameInstalls.cs`, `GameSetup.cs`).
- Pages: `MainWindowViewModel.NavPages.cs`; appearance: `MainWindowViewModel.Appearance.cs`, `Services/ThemeService.cs`;
  language: `MainWindowViewModel.Language.cs` ([[doc:localization|Localization]]).
- Updates: `MainWindowViewModel.Updates.cs` ([[doc:updates|Updates]]); report: `MainWindowViewModel.AppServices.cs`,
  [[cli:support bundle]] ([[doc:logging|Logging]]).
- Usage: [[cli:usage harvest]], [[cli:usage ranking]], [[cli:usage pin]] ([[doc:usage-statistics|Usage statistics]]);
  telemetry recording: `MainWindowViewModel.TelemetryRecording.cs`, [[cli:telemetry sessions]],
  [[cli:telemetry export]] ([[doc:telemetry-recording|Telemetry recording]]).
- Local AI: [[cli:llm status]], [[cli:llm download]], [[cli:llm use-local]], [[cli:llm start]]
  ([[doc:natural-language-grouping|Natural-language grouping]]); components: `MainWindowViewModel.Components.cs`
  ([[doc:components|Components]]).
- Devices: [[cli:devices list]], [[cli:devices inputs]], [[cli:devices exchange]], [[cli:devices remove]],
  [[cli:games devices]] ([[doc:devices|Devices]]).
- DCS defaults: [[cli:dcs strip-defaults]], [[cli:dcs device-luas]], [[cli:dcs defaults restore]]
  (`MainWindowViewModel.DcsDefaults.cs`); command lists: [[cli:dcs refresh id]], [[cli:dcs refresh clean]],
  [[cli:db refresh-starcitizen]], [[cli:db refresh-il2]]; the expert DB answers: [[cli:db summary]], [[cli:db check]],
  [[cli:db list]], [[cli:db games]], [[cli:db planes]], [[cli:db fingerprint]], [[cli:games paths]],
  `engine games list`, `engine games detect`.
- Force feedback of the games: [[cli:ffb models]], [[cli:ffb show]], [[cli:ffb set]], [[cli:ffb clear]] (stored in the
  profile, written on export; `MainWindowViewModel.FfbSettings.cs`); DCS swap/invert: [[cli:dcs ffb list]],
  [[cli:dcs ffb set]], [[cli:dcs ffb clear]].
:::

<!-- entry: ExpandAllSettingsCommand -->
Opens every section of the Settings page. Which sections are open is remembered for the next start.

<!-- entry: CollapseAllSettingsCommand -->
Closes every section, so the page shows only their titles; open the one you need by clicking it.

<!-- entry: NewThemeFromLightCommand -->
Theme editor: starts a new theme ("My light theme") from JoyPro's light colours and opens it in the editor with a live
preview. It is saved as a file only with **Save** or **Use this theme**.

<!-- entry: NewThemeFromDarkCommand -->
Theme editor: starts a new theme ("My dark theme") from JoyPro's dark colours and opens it in the editor.

<!-- entry: label:Open profile... -->
Part of the theme editor's live preview: a sample button that shows how buttons look in the edited theme. It does
nothing.

<!-- entry: label:Save -->
Part of the theme editor's live preview: a sample accent button. It does nothing.

<!-- entry: label:Delete -->
Part of the theme editor's live preview: a sample disabled button. It does nothing.

<!-- entry: label:Start -->
Part of the theme editor's live preview: a sample page button of the bottom bar. It does nothing.

<!-- entry: label:Relations -->
Part of the theme editor's live preview: the sample page button shown as selected. It does nothing.

<!-- entry: label:Binds -->
Part of the theme editor's live preview: a sample page button of the bottom bar. It does nothing.

<!-- entry: SaveEditingThemeCommand -->
Saves the edited theme as a file in JoyPro's settings folder (a name another theme has gets a number). When it is the
theme in use, the window shows the change at once.

<!-- entry: DuplicateEditingThemeCommand -->
Makes a copy of the edited theme ("<name> copy") and opens the copy in the editor, for a variant of a theme you like.

<!-- entry: DeleteEditingThemeCommand -->
Deletes the edited theme's file (asks first; **Export...** it before to keep a copy). When it was the theme in use,
JoyPro goes back to a built-in theme.

<!-- entry: RefreshGameInstallsCommand -->
Looks for your games again (Steam, launchers, the Windows apps list, your links), for example after you installed or
moved a game, and updates the cards here, the Start page and the Export page. Engine: [[cli:games installs]].

<!-- entry: AskHllvOodleAgainCommand -->
Forgets your answer about Hell Let Loose: Vietnam's files; JoyPro asks again the next time it builds that game's
command list.

<!-- entry: bind:MinimalistMode -->
**Minimalist mode**: only Relations, Binds, Export and Settings in the bottom bar; no explaining texts, tours or
pictures of devices and cockpits. Warnings, errors, the status line and every input stay. Off by default, kept across
restarts.

<!-- entry: bind:CheckInOwnWindow -->
**Check in its own window**: the bottom bar's **Check** shows the problems in a window of its own instead of on the
Export page; **Open** on a problem shows the relation in the main window while the list stays. Off by default, kept
across restarts.

<!-- entry: bind:RelationWindowsMode -->
**JoyPro 1 relation windows**: hides the Relations page and the automatic tools; relations are made, edited and
deleted from the Binds page, each in a window of its own. Off by default, kept across restarts.

<!-- entry: StartViewEditingCommand -->
<!-- easy: Hide, move and resize parts of JoyPro with your mouse. -->
**Change my view**: a click picks a part of the window instead of running it. Hide it, drag it to another place or
page, or resize it. Esc or **Done** ends it; everything is kept for the next start.

<!-- entry: click:ExportViewClicked -->
<!-- easy: Saves your view as a file for a friend. -->
**Export my view...** saves your view as a `.joypro-view` file to share: the hidden, moved and resized parts, the pages
of the bottom bar, the simpler views and the order of the Settings sections. Nothing about your devices, binds or
profile is in it.

<!-- entry: click:ImportViewClicked -->
<!-- easy: Uses the view a friend gave you. -->
**Import a view...** uses the view of a file someone shared. Your own view is kept; **Back to my earlier view** brings
it back.

<!-- entry: RestorePreviousViewCommand -->
<!-- easy: Brings back the view you had before. -->
**Back to my earlier view**: the view you had before the last import or reset. Press it again to change back.

<!-- entry: ResetMyViewCommand -->
<!-- easy: Puts every button back where it was. -->
**Put everything back...** shows every hidden part again and puts moved and resized parts back to where JoyPro has them.
Asks first; **Back to my earlier view** undoes it.

<!-- entry: RemoveViewChangeCommand -->
<!-- easy: Takes this one change back. -->
**Put it back** on a line of the list: this one change is gone, the others stay.

<!-- entry: bind:IsVisible -->
Shows (ticked) or hides (unticked) this page in the bottom bar. A hidden page still opens from other pages and shows
while it is open. Settings cannot be hidden.

<!-- entry: ClearSkippedUpdateCommand -->
You chose "Skip this version" in an update offer: this forgets that, so the next check offers the version again.

<!-- entry: ReadUsageNowCommand -->
Reads what your games logged since the last time (logs, journals, logbooks, replays, Steam's playtime) and updates the
ranking and the Statistics page. Normally this happens at start and after a game closed. Engine:
[[cli:usage harvest]], then [[cli:usage ranking]].

<!-- entry: ToggleUsagePinCommand -->
**Pin** / **Unpin** on a row of the ranking: a pinned aircraft is the model for new aircraft of its class (jets,
helicopters, spaceships) when Auto Assign, Auto Group, the Setup wizard or Lay out with AI lay one out. Engine:
[[cli:usage pin]] / `unpin`. In the game: aircraft laid out after that get the pinned aircraft's button layout.

<!-- entry: ToggleUsageExcludeCommand -->
**Exclude** / **Include** on a row: an excluded aircraft or game no longer counts in the ranking (for example one you
only tried). Engine: `engine usage exclude` / `include`.

<!-- entry: ResetAllLayoutChangesCommand -->
Puts every device's picture back to JoyPro's default: your marker positions, tables and lines, renamed parts, photos,
own device definitions and the layout files the profile uses (the files themselves stay). Asks first; **Undo reset**
right after brings everything back. Engine: [[cli:layout image]] `--clear`.

<!-- entry: UndoLayoutResetCommand -->
"Undo reset": puts back the layout changes the last reset took away (marker positions, tables, photos, layout files of
the devices). Shown only right after a reset.

<!-- entry: GoReportsCommand -->
"Open the Reports page": opens the [[page:gui/reports.html|Reports]] page, where you write a report, see your reports
with the developer's answers and reply to them.

<!-- entry: OpenLogFolderCommand -->
Opens JoyPro's log folder in Explorer: the background logs of the GUI and the engine and the session log of the Output
panel.


<!-- entry: bind:LlmEnabled -->
Switches the optional local AI model on or off for every AI action (Manage with AI, Edit with AI, the JoyPro assistant,
Group by description, Fix with AI). Off: JoyPro's offline rules only, which always work. The model loads at the first
request and stops after the idle minutes. Engine: `engine llm enable` / `disable`.

<!-- entry: RefreshLlmStatusCommand -->
Asks the engine again what is set up and running (model, runtime, loaded or not) and updates the status lines. Engine:
[[cli:llm status]].

<!-- entry: bind:LlmLicenseAccepted -->
Your yes to the download size and the licences shown above for the chosen model and llama.cpp. **Download and switch
on** works only with this ticked.

<!-- entry: CancelLlmDownloadCommand -->
Stops a running model download. The part already downloaded is kept; **Download and switch on** resumes it.

<!-- entry: RemoveLlmModelCommand -->
Deletes the chosen downloaded model from this PC to free the space. Engine: [[cli:llm remove]].

<!-- entry: click:BrowseLlmServerClicked -->
Picks your own `llama-server.exe` (from a llama.cpp you already have). Then press **Use these files**.

<!-- entry: click:BrowseLlmModelClicked -->
Picks your own `.gguf` model file. Then press **Use these files**.

<!-- entry: ClearLocalLlmCommand -->
Stops using your own llama.cpp and GGUF file; the local AI uses the downloaded model again (or is off when there is
none). Your files stay where they are. Engine: [[cli:llm use-local]] `--clear`.

<!-- entry: InstallMissingRequirementsCommand -->
Installs what JoyPro itself needs and lacks (for example the .NET Framework the engine needs) from the official
source, then checks again whether the engine starts.

<!-- entry: OpenDeviceCardInLayoutCommand -->
The picture of a device card: opens the device on the Layout page with its picture, markers and binds. Engine:
[[cli:layout suggest]].

<!-- entry: RefreshDevicesCommand -->
Fills the lists **Connected Devices** and **Profile Devices** below with the device names as the engine sees them.
Engine: [[cli:devices list]] `--connected --profile-devices`.

<!-- entry: RefreshDeviceInputCatalogCommand -->
Fills **Input Catalog** with every input name JoyPro knows (JOY_BTN1, JOY_X, keyboard keys ...). Engine:
[[cli:devices inputs]].

<!-- entry: ExchangeDeviceCommand -->
Moves every bind and modifier of the device typed in **Exchange Old** to the one in **Exchange New**, input names
unchanged (asks first and keeps a copy of the profile). For a guided move with a preview use **Replace device...**.
Engine: [[cli:devices exchange]]. In the game: after the next export the binds are on the new device.

<!-- entry: RemoveDeviceFromProfileCommand -->
Removes every bind and modifier of the device typed in the box from the profile; the relations stay (asks first and
keeps a copy). Engine: [[cli:devices remove]]. In the game: after the next export the device has no binds from
JoyPro.

<!-- entry: RefreshDbSummaryCommand -->
Compares each DCS aircraft command list with its DCS clean profile and shows the counts in the Output panel: aircraft
lists, missing clean profiles, names matched only by alias. Other games are not checked. Read-only. Engine:
[[cli:db summary]].

<!-- entry: RefreshDbCheckCommand -->
The same comparison as **DB Summary** (each DCS aircraft command list with its clean profiles), plus the list of DCS
aircraft without a clean profile in the Output panel; it reports a failure when one is missing. Read-only. Engine:
[[cli:db check]].

<!-- entry: RefreshDbListCommand -->
Lists the command list entries matching **Plane Filter** in the Output panel. Read-only. Engine: [[cli:db list]].

<!-- entry: RefreshDbGamesCommand -->
Lists the games JoyPro has command lists for (filtered by **Game Filter**) into **DB Games**. Read-only. Engine:
[[cli:db games]].

<!-- entry: RefreshDbPlanesCommand -->
Lists the aircraft of the game in **Planes Game** (filtered by **Plane Filter**) into **DB Planes**. Read-only.
Engine: [[cli:db planes]].

<!-- entry: RefreshDbFingerprintCommand -->
Shows a fingerprint of the command lists in the Output panel, to compare two PCs or two versions. Read-only. Engine:
[[cli:db fingerprint]].

<!-- entry: RefreshGamePathsCommand -->
Shows in the Output panel where JoyPro found each game and its config folders. Read-only. Engine:
[[cli:games paths]].

<!-- entry: RefreshGamesListCommand -->
Lists every game JoyPro supports (or the one in **Game Filter**) in the Output panel. Read-only. Engine:
`engine games list`.

<!-- entry: DetectGamesCommand -->
Runs the game detection and shows what it found and how, in the Output panel. Read-only. Engine:
`engine games detect`.

<!-- entry: AutoDetectSettingsPathsCommand -->
Fills the DCS Saved Games and install folders (and the Star Citizen paths) that are empty or wrong with the folders
JoyPro finds on this PC. Folders you set that exist are kept.

<!-- entry: PreviewDcsDeviceFilesCommand -->
Lists the device-specific default files of the DCS installation that **Remove DCS's device-specific default files**
would move into JoyPro's backup folder. Nothing is written. Engine: [[cli:dcs device-luas]] `list`.

<!-- entry: RestoreDcsInstallDefaultsCommand -->
Puts DCS's original input files back (from the `.nocombo.bak` copies) and the device default files JoyPro moved, and
stops switching them off after DCS updates. Asks first; close DCS before. Engine: [[cli:dcs strip-defaults]]
`restore`, [[cli:dcs device-luas]] `restore`. In the game: DCS's own default binds are back for devices JoyPro does not
write.

<!-- entry: RefreshDcsDefaultsStatusCommand -->
Looks at the DCS installation again and updates the status line (how many input files are without default binds, how
many device files are moved). Read-only. Engine: [[cli:dcs strip-defaults]] `status`.

<!-- entry: bind:DcsRefreshSelectAllPlanes -->
Ticks every DCS aircraft in the list below for **Refresh ID DB** / **Refresh Clean DB**.

<!-- entry: bind:DcsRefreshSelectNonePlanes -->
Unticks every DCS aircraft in the list. With none ticked, a refresh covers every installed aircraft.

<!-- entry: bind:IsSelected -->
One DCS aircraft of the list: ticked aircraft are the only ones **Refresh ID DB** and **Refresh Clean DB** read
(`--plane`).

<!-- entry: bind:DcsRefreshHeadlessLua -->
On (recommended): DCS stays closed; JoyPro reads the command lists with DCS's own Lua from your installation. Off: the
legacy click mode, which starts DCS and clicks through its controls menu. Engine: `--headless-lua`.

<!-- entry: bind:DcsRefreshDryRun -->
The refresh reads and reports but writes no command list. Engine: `--dry-run`.

<!-- entry: bind:DcsRefreshUseOcr -->
Legacy click mode only: reads the controls menu's text from the screen (OCR) to find the entries. Engine: `--ocr`.

<!-- entry: bind:DcsRefreshLaunch -->
Legacy click mode only: JoyPro starts DCS itself for the clicks (on by default). Engine: `--launch`.

<!-- entry: bind:DcsRefreshKeepRunning -->
Legacy click mode only: DCS stays open after the clicks. Engine: `--keep-running`.

<!-- entry: DcsRefreshIdCommand -->
Rebuilds the DCS command list with every action's id and name for the ticked aircraft (all when none is ticked), from
your DCS installation. Engine: [[cli:dcs refresh id]]. Normally **Update** on the DCS card of the Start page does this.

<!-- entry: DcsRefreshCleanCommand -->
Rebuilds the DCS "clean" list: the default binds DCS puts on devices, which the export removes from the devices it
writes. Engine: [[cli:dcs refresh clean]]. In the game: the next export removes exactly the defaults of the current
DCS version.

<!-- entry: DcsPreviewClicksCommand -->
Legacy click mode only: shows where the clicks would go in the controls menu (a picture with the click map), without
clicking. Engine: [[cli:dcs refresh preview-clicks]].

<!-- entry: RefreshStarCitizenDbCommand -->
Rebuilds the Star Citizen action list from the installed game (Data.p4k) or the source path set on the Export page:
actions, option groups, the joystick option tree and the game's default joystick binds. With **Dry Run** it only
reports. Engine: [[cli:db refresh-starcitizen]].

<!-- entry: RefreshIl2DbCommand -->
Adds the actions of IL-2's key mapping files (`data\input\*.actions`, or the IL-2 export path) that JoyPro's IL-2 list
lacks; known actions keep their titles. With **Dry Run** it only reports. Engine: [[cli:db refresh-il2]].

<!-- entry: bind:IsOn -->
An on/off force feedback setting of the game (for example an effect). Ticking it marks it changed; **Apply** stores it
in the profile and the export writes it into the game.

<!-- entry: RevertFfbEditsCommand -->
Drops the force feedback changes you made but did not apply yet; the rows show the stored or game values again.

<!-- entry: bind:DcsFfbShowConnectedOnly -->
Shows only the devices that are connected now in the DCS force feedback table.

<!-- entry: bind:DcsFfbShowProfileOnly -->
Shows only the devices your profile uses in the table.

<!-- entry: bind:DcsFfbAutoApplyOnToggle -->
When on, ticking Swap Axis, Invert X or Invert Y in the table stores that device in your profile at once, without
pressing **Apply** (DCS gets it at the next DCS export).

<!-- entry: DcsFfbListCommand -->
Reads the DCS force feedback settings of every known device again and fills the table. Engine: [[cli:dcs ffb list]].

<!-- entry: SelectAllDcsFfbDevicesCommand -->
Ticks **Sel** on every device of the table (for **Apply Selected** / **Clear Selected**).

<!-- entry: ClearDcsFfbDeviceSelectionCommand -->
Unticks **Sel** on every device of the table.

<!-- entry: SelectConnectedDcsFfbDevicesCommand -->
Ticks **Sel** on the connected devices only.

<!-- entry: SelectProfileDcsFfbDevicesCommand -->
Ticks **Sel** on the devices your profile uses only.

<!-- entry: DcsFfbApplySelectedCommand -->
Stores Swap Axis, Invert X and Invert Y of every selected device in your profile; DCS gets them at the next DCS export.
Engine: [[cli:dcs ffb set]]. In the game: those devices push the other way after the next export and DCS start.

<!-- entry: DcsFfbClearSelectedCommand -->
Removes the stored force feedback settings of the selected devices from your profile: from the next DCS export DCS
uses its defaults for them again. Engine: [[cli:dcs ffb clear]].

<!-- entry: DcsFfbClearAllCommand -->
Removes the stored force feedback settings of every device from your profile: DCS's defaults everywhere from the next
DCS export. Engine: [[cli:dcs ffb clear]] `--all`.

<!-- entry: DcsFfbApplyDeviceCommand -->
**Apply** on a row: stores that device's Swap Axis, Invert X and Invert Y in your profile; DCS gets them at the next DCS
export. Engine: [[cli:dcs ffb set]]. In the game: after the next export and DCS start.

<!-- entry: DcsFfbClearDeviceCommand -->
**Clear** on a row: removes that device's stored settings from your profile, so the next DCS export gives it DCS's
default force feedback direction back. Engine: [[cli:dcs ffb clear]].

<!-- entry: bind:DcsFfbInvertX -->
Manual single device: invert the force feedback on the X axis (left/right) of the device named above.

<!-- entry: bind:DcsFfbInvertY -->
Manual single device: invert the force feedback on the Y axis (forward/back).

<!-- entry: bind:DcsFfbSwapAxis -->
Manual single device: swap the X and Y force feedback axes (for a base mounted turned by 90 degrees or a stick that
reports them the other way round).

<!-- entry: DcsFfbSetCommand -->
Manual single device: stores the three ticks in your profile for the device named above (or for the selected rows of
the table, when any is selected); DCS gets them at the next DCS export. Engine: [[cli:dcs ffb set]].

<!-- entry: DcsFfbClearCommand -->
Manual single device: removes the stored settings of the device named above from your profile (the selected rows when
any; every device when the name is empty); the next DCS export applies it. Engine: [[cli:dcs ffb clear]].

<!-- entry: OpenLicenseCommand -->
On a component card: opens the component's licence on its official project page in your browser.

<!-- entry: bind:Consent -->
<!-- easy: Tick this to say yes. Then JoyPro may install the helper. -->
Tick this to say yes: JoyPro may download and install this free helper. **Install** works only with this ticked (the
helper's size, source and licence are on the card, the box says "I have read ...").

<!-- entry: bind:AskBeforeFirstExport -->
On: the first export of a game this profile never imported from asks "Import first?", so the game's own binds are not
lost by surprise. Off: it exports at once.

<!-- entry: bind:AskBeforeExportRemoves -->
On: an export that removes binds (**Replace on my devices**, **Also clear my other devices**) asks once before it
writes. Off: it writes at once (the game files are still backed up; **Undo last export** restores them).

<!-- entry: bind:ShowWatcherHintInImport -->
On: the import shows the hint that JoyPro can watch the game for control changes you make in the game. Off: the hint
is hidden.

<!-- entry: OpenTelemetryFolderCommand -->
Opens the recordings folder in Explorer (**Show in folder**: with the selected recording selected).

<!-- entry: bind:Enabled -->
One game of the telemetry recording: ticked games are recorded while they run and send telemetry (when **Record the
telemetry of my games** is on). The line below says what JoyPro listens to for that game.

<!-- entry: RefreshTelemetrySessionsCommand -->
Reads the list of recorded sessions from the recordings folder again (newest first).

<!-- entry: PlayTelemetrySessionOnStickCommand -->
**Play on the stick**: plays the force feedback of the selected recording on your stick, without the game. The effects
and strengths are those of the **Force Feedback** page for that game and aircraft. Pauses in the recording are cut
short. Hold the stick loosely.

<!-- entry: StopFfbTryCommand -->
**Stop**: ends the recorded flight and switches every force off at once.

<!-- entry: DeleteTelemetrySessionCommand -->
Deletes the selected recording (asks first; the file is deleted, not moved to the recycle bin).

<!-- entry: OpenProjectCommand -->
On a component card: opens the component's official release page in your browser, where its own project describes it
and offers its downloads.

<!-- entry: OpenAppsSettingsCommand -->
On a component card that is installed: opens Windows' **Installed apps** list. Repair or uninstall the component there
with its own uninstaller; JoyPro does not remove components itself.

<!-- entry: InstallCommand -->
<!-- easy: Downloads and installs this free helper. Tick the box first. -->
Downloads and installs this free helper: **Install** with the component's name (**Update to** a version when an older
one is installed). It works only after the tick "I have read ...", so tick that box first. JoyPro downloads the official installer, checks its SHA-256 checksum and
digital signature, then runs it; Windows asks once for administrator rights. One component installs at a time; a
driver may need a restart of Windows afterwards, which the card then says.

<!-- entry: CancelCommand -->
Shown while a component downloads: stops the download. An installer that already runs is not stopped by JoyPro; use
**Cancel** in its own window.

<!-- entry: AskAllConfirmationsAgainCommand -->
Ticks every question of this section again, so JoyPro asks each one again from now on. Only enabled while at least
one question is switched off.

<!-- entry: TurnOnLocalAiCommand -->
On the "Local AI" chip next to AI actions, shown when a model is set up but switched off: switches the local AI on
with that model in one click ([[cli:llm enable]]); it loads with your next request. Without a model it opens
Settings > Local AI instead.

<!-- entry: OpenLocalAiSettingsCommand -->
**Set up the local AI** (and **Settings**) on the "Local AI" chip: opens Settings > Local AI and scrolls to it, where
you download a model (size and licence first) or point JoyPro to your own llama.cpp. Changes nothing by itself.

<!-- entry: StopLlmServerCommand -->
**Stop now**, shown while the local AI model is loaded: ends the model at once and frees its memory. The local AI
stays switched on; the next AI request loads the model again.

<!-- entry: bind:TelemetryRecordingEnabled -->
Off by default. On: while a ticked game runs and sends telemetry, JoyPro writes one recording per round, mission or
flight into the folder below. Off: nothing is recorded and JoyPro does not look for running games. Saved in the
telemetry recording settings; everything stays on this PC.

<!-- entry: click:ChooseFolderClicked -->
**Folder** > **Choose...**: picks where new recordings go, on any drive (an hour takes about 10 to 50 MB). The list of
**Recorded sessions** then shows the recordings of that folder; existing recordings are not moved.

<!-- entry: UseDefaultTelemetryFolderCommand -->
Shown when you chose your own folder: new recordings go to JoyPro's data folder again, and the list shows the
recordings there. Recordings in your folder stay where they are.

<!-- entry: bind:TelemetryRecordingKeepRaw -->
On by default: each recording also keeps the game's own packets, answers and files next to the values, for tools that
read them. A recording is then about twice the size. Off: only the values and events.

<!-- entry: ExportTelemetryAcmiCommand -->
Writes the selected recording as a `.zip.acmi` file that Tacview opens (track, attitude, speeds and the other objects
the game reported) into the `Exports` folder next to the recordings, and shows it in Explorer. Only for games whose
telemetry has a position. The recording itself stays as it is.

<!-- entry: ExportTelemetryCsvCommand -->
Writes the selected recording as a folder of CSV files (comma separated, decimal point) into the `Exports` folder next
to the recordings: one table of every value per moment, the events, the channel list and one small file per channel.
Explorer opens the folder.

<!-- entry: ClearSettingsSearchCommand -->
The x in **Search the settings**: clears the search, so every section shows again.

<!-- entry: ResetSettingsLayoutCommand -->
The small arrow next to **Open all** / **Close all**: puts the sections back in JoyPro's order with only **Games**
open. The new order is kept for the next start.

<!-- entry: SetThemeLightCommand -->
Shows JoyPro in its light colours at once. Kept for the next start.

<!-- entry: SetThemeDarkCommand -->
Shows JoyPro in its dark colours at once. Kept for the next start.

<!-- entry: SetThemeSystemCommand -->
JoyPro follows the Windows setting for apps (light or dark). Kept for the next start.

<!-- entry: UseCustomThemeCommand -->
**Use** on one of your own themes: shows JoyPro in that theme at once. Kept for the next start.

<!-- entry: EditCustomThemeCommand -->
**Edit** on one of your own themes: opens a copy of it in the theme editor below. Nothing changes until you press
**Save** or **Use this theme**.

<!-- entry: ResetTextScaleCommand -->
**Reset** next to **Text size** (Ctrl+0): drops the text size you chose, so the text size of the theme in use applies
again, or 100 % when it has none.

<!-- entry: ResetUiScaleCommand -->
**Reset** next to **UI scale**: the whole window goes back to 100 % (on top of Windows' display scaling).

<!-- entry: click:ImportThemeClicked -->
Theme editor: picks a theme file (`.json`) someone shared with you. JoyPro checks it, copies it into its themes folder
and opens it in the editor; the line above the editor says what was imported or why not. Press **Use this theme** to
show JoyPro in it.

<!-- entry: AutoFixThemeContrastCommand -->
Shown when the contrast check finds texts that are hard to read: makes the text colours of the edited theme lighter or
darker until every text is readable and says how many colours changed. Saved only with **Save** or **Use this theme**.

<!-- entry: UseEditingThemeCommand -->
Saves the edited theme (like **Save**) and shows JoyPro in it at once. Kept for the next start.

<!-- entry: click:ExportThemeClicked -->
Saves the edited theme as a `.json` file where you choose, to keep a copy or share it; others load it with
**Import...**.

<!-- entry: ResetEditingThemeCommand -->
Puts every colour of the edited theme back to the theme it is based on (Light or Dark); the fonts go back to JoyPro's
too. The name stays, and the theme file changes only with **Save** or **Use this theme**.

<!-- entry: RunGameSetupAgainCommand -->
Looks for your games again ([[cli:games installs]]) and opens the [[page:gui/first-start.html|first-start window]]:
tick the games you have, link folders of portable installs and set other config locations. Nothing changes until you
press **Done** there.

<!-- entry: bind:WatchGameConfigs -->
On by default: when you change controls JoyPro manages inside a game, JoyPro notices it after the game closed and asks
whether to take the changes into your profile ([[page:gui/overlays.html|the game watcher]]). Watched are the games you
exported to or imported from and ticked for watching on the Start page. Off: no game is watched. Kept for the next
start.

<!-- entry: bind:AutoExpandNew -->
<!-- easy: New aircraft get your buttons by themselves. -->
**Automatically expand new aircraft and new commands**: off until you switch it on (the same tick as in the Expand
window; kept for the next start). When a new aircraft, module or game is installed, or a game update gives one of your
aircraft new commands, JoyPro prepares the [[page:how-do-i/expand-to-new-aircraft.html|Expand]] plan by itself. Nothing
changes yet: a notice says what it would add ("F-4E Phantom II: 41 commands ready to place, 3 to check") with
**Insert into profile** (the sure lines in one step, then **Undo**), **Review** and **Not now**. Switching it on makes
what is installed now the start. In the game: nothing changes before you export on the Export page.

<!-- entry: bind:ReadWarThunderArchives -->
On by default: when JoyPro builds the War Thunder command list, it unpacks the game's `gui.vromfs.bin` and
`lang.vromfs.bin` (read-only) for every aircraft and helicopter action. Off: JoyPro uses only its own list of the War
Thunder actions it knows. Takes effect at the next build of the list (**Update** on the game's card).

<!-- entry: bind:HllvOodleAllowed -->
Your answer to the question JoyPro asks when it builds the Hell Let Loose: Vietnam command list: ticked, JoyPro reads
the game's compressed files with the Oodle library another installed game ships, from where it is (it is never
copied). Unticked: JoyPro's own list of the gamepad keys, which is all the Xbox pad mode needs. The line below shows
the answer.

<!-- entry: click:ChooseGameInstallFolderClicked -->
**Choose folder...** on a game card: links the game's folder (a portable install, another drive). A launcher or `bin`
folder works too; JoyPro links the game's folder for it. The folder then counts as the installation for import, export
and the command list, and detection never replaces it. Engine: [[cli:games install set]].

<!-- entry: click:ChooseGameInstallExeClicked -->
**Choose .exe...** on a game card: pick the game's program or its launcher; JoyPro links the game's folder for it,
like **Choose folder...**. Engine: [[cli:games install set]].

<!-- entry: ClearGameInstallFolderCommand -->
**Use detected** on a game card with your own folder: forgets the link, so JoyPro detects the game again by itself
(`engine games install clear`). The game's files are not touched.

<!-- entry: ToggleGameOwnedCommand -->
**Hide** on a game card: for a game you do not have or do not care about. It is hidden everywhere in JoyPro (game
cards, export cards, the watcher, game lists) and counts as not installed; your binds for it stay in the profile.
Hidden games are listed at the end of the section, where **Show again** brings one back. Engine:
[[cli:games install disable]] / `enable`.

<!-- entry: bind:FollowInputOnBinds -->
On by default: press a button (or move an axis a long way) and the Binds or Relations page jumps to its relation;
press it again for the next relation on it, those without modifiers first. Not while recording or typing in a box, and
only while JoyPro's window is in front. The same switch is on the Binds and Relations pages. Kept for the next start.

<!-- entry: bind:ShowFollowInputNote -->
Off by default: after follow input jumped, a short note at the bottom of the list says what was pressed ("BTN 8 on
WarBRD: Gear (1/3)"). The list jumps with or without it.

<!-- entry: bind:RecordReleaseOfHeldButtons -->
Off by default: recording only takes a button that changes state, so a button already pressed when recording starts (a
3-way switch's middle position, a mode switch) never counts. Ticked: letting such a button go counts as that button.
Used by every recording, also **Move to another button**.

<!-- entry: bind:BuilderShowSameMeaning -->
Settings > Relations, on by default: the Add actions search also lists the actions that do what your words mean
(**Same function**: the same function, found by a synonym or a description) and the looser ones (**Related**, folded),
below the actions whose name has every word you typed. Off: only those name matches. The same switch is **Same meaning**
next to All / Axes / Buttons on the Relations page. Kept for the next start. The Catalog's filter follows it too.

<!-- entry: MoveNavPageUpCommand -->
Moves this page one place up in the list, which is one place to the left in the bottom bar. The order is kept for the
next start.

<!-- entry: MoveNavPageDownCommand -->
Moves this page one place down in the list, which is one place to the right in the bottom bar.

<!-- entry: ResetNavPagesCommand -->
Puts the pages of the bottom bar back in JoyPro's order and shows every page again.

<!-- entry: bind:LoadLastProfileOnStartup -->
On by default: JoyPro opens the profile you had open last, right after its window shows; its path is shown below.
Unticked: JoyPro starts with no profile open. Kept for the next start.

<!-- entry: ChangeJoyProFilesFolderCommand -->
<!-- easy: Puts your profiles into another folder. -->
Picks the folder for your profiles, problem reports and cockpit pages (the default is `JoyPro2` in your Documents
folder). What is in the old folder moves along, and the open profile follows. Useful when Windows does not let JoyPro
write to Documents (Controlled folder access). The choice is kept in `location.json` ([[doc:installs]]).

<!-- entry: OpenJoyProFilesFolderCommand -->
Opens the folder with your profiles and JoyPro's files in Explorer.

<!-- entry: bind:StartWithWindows -->
Off by default. On: the small tray helper starts by itself when you sign in to Windows and keeps watching your games;
JoyPro's window does not open. Ticking it also ticks **Close to tray**. No administrator rights are needed; unticking
it removes the entry from Windows' startup again.

<!-- entry: bind:CloseToTray -->
Closing JoyPro (X) hands the game watching to the tray helper, which stays in the system tray with a few MB of memory.
Ticking it starts the helper at once. Off: closing JoyPro ends the watching too. Kept for the next start.

<!-- entry: OpenProjectPageCommand -->
Opens JoyPro's project page on GitHub in your browser: the source, the releases and the problem reports.

<!-- entry: OpenReleasePageCommand -->
Opens JoyPro's releases on GitHub in your browser (the page of an offered new version, when there is one): every
release with what changed.

<!-- entry: CheckForUpdatesCommand -->
Asks GitHub for the latest release of JoyPro and always says what it found: a newer version is offered with what
changed (**Update now**, **Later**, **Skip this version**), otherwise "JoyPro2 is up to date". A version you skipped
is offered here too. Nothing is downloaded without your click.

<!-- entry: InstallUpdateCommand -->
After a check found a newer version: downloads it, checks the download, closes JoyPro, installs the new version and
starts JoyPro again, with the progress in the update window. Your profiles and settings stay. Without a newer version
it only says "No update to install."

<!-- entry: bind:CheckUpdatesOnStartup -->
On by default: at every start JoyPro asks GitHub once whether there is a newer version and shows the offer only when
there is one (not for a version you skipped). It never updates without your click. Kept for the next start.

<!-- entry: ForgetPhotoAnswersCommand -->
Forgets the yes or no you gave per device for the maker's product photo, so JoyPro asks again before it downloads one.
The line next to it counts your answers.

<!-- entry: bind:AutoDownloadReferencePhotos -->
On: when a device appears whose reference photos are not on this PC, JoyPro downloads them in the background from the
original address (or the web archive when it is gone), checks each one and keeps it in your data folder. Off: JoyPro
offers them and waits for your click. Ticking it starts the check for the connected devices at once.

<!-- entry: bind:GameCoverDownloads -->
Covers of games Steam has no picture of on this PC are downloaded once from Steam's store or the publisher's site.
Off: JoyPro's badges and the pictures already on this PC. Takes effect at the next start.

<!-- entry: bind:ShowStatisticsPage -->
Off by default: shows the [[page:gui/statistics.html|Statistics]] page in the bottom bar, with hours per game,
aircraft and ship, top 10, streaks, kills, landings, jumps, your profile over time and fun facts. Kept for the next
start.

<!-- entry: bind:UseUsageStyle -->
On by default: Auto Assign, Auto Group, the Setup wizard and Lay out with AI give an aircraft you have not flown yet
the layout of your most used aircraft of its class (jets, helicopters, spaceships); **Pin** below picks the model.
Off: they lay it out without that model (`--usage-style off`). Kept for the next start.

<!-- entry: bind:AutoSendReports -->
<!-- easy: On: problem reports are sent by themselves. Off: they stay on this PC. -->
**Send problem reports automatically (crashes, errors, wrong devices)**: on, a crash, a file JoyPro could not write or a
**Wrong device?** pick is sent as a short report and becomes a public issue on JoyPro's GitHub page (the error text,
versions, your devices with their USB ids and the names of the touched files; never your profile, binds, name or user
folder). Off: nothing leaves this PC; the reports wait in the list of the Reports page and of Settings > Report a problem.
Kept for the next start.

<!-- entry: bind:ReportFileContents -->
Off by default: a problem report names the files JoyPro touched but holds nothing of them. On: it also holds up to
10,000 characters of each (for example the game's binds file), with your user name and e-mail addresses removed.

<!-- entry: SendReportsNowCommand -->
Sends the waiting problem reports now, also when automatic sending is off. The line below says how many went and
their issue numbers; offline they stay in the list.

<!-- entry: OpenReportQueueFolderCommand -->
Opens the folder of the waiting problem reports (`Reports\pending` in JoyPro's data folder): one JSON file each, the
exact text that would be sent.

<!-- entry: DeletePendingReportCommand -->
Takes this report out of the list; it is not sent.

<!-- entry: StartLlmServerCommand -->
Loads the local AI model now, so your next AI request answers at once; it stops again after the idle minutes. Needs
the local AI switched on and ready; otherwise the status line says why. Engine: [[cli:llm start]].

<!-- entry: DownloadLlmModelCommand -->
Downloads llama.cpp (in the chosen runtime) and the chosen model, checks their SHA-256 checksums and switches the
local AI on, with the progress below. Works only with **I accept the size and the licenses above** ticked. Engine:
[[cli:llm download]].

<!-- entry: FindLocalLlmCommand -->
Looks for `llama-server.exe` and GGUF models already on this PC in the usual folders (read-only) and fills in the pair
that suits this PC. Then press **Use these files**. Engine: [[cli:llm find-local]].

<!-- entry: UseLocalLlmCommand -->
From now on the local AI runs your own `llama-server.exe` with the chosen GGUF file and is switched on; nothing is
downloaded. **Stop using them** goes back to the downloaded model. Engine: [[cli:llm use-local]].

<!-- entry: CheckRequirementsCommand -->
**Needed by JoyPro** > **Check Again**: checks again whether the components the engine needs are installed and then
whether the engine really starts, as at program start. **Install Missing** is enabled when something it can install
is missing.

<!-- entry: RefreshComponentsCommand -->
**Optional** > **Check again**: looks at which optional programs (vJoy, HidHide, ViGEmBus ...) are installed, in which
version and whether their drivers run, and updates the cards. Read-only.

<!-- entry: OpenLlmSetupCommand -->
**Set up** on the local AI card of the Components section: opens Settings > Local AI, where the model has its own
download with size, licence and checksum.

<!-- entry: LoadDeviceCardsCommand -->
Reads your connected sticks, throttles and pedals and the devices your profile uses, and shows a card for each: its
picture, name, connected or not, and how many binds it has. Read-only. Engine: [[cli:devices list]],
[[cli:hud devices]].

<!-- entry: bind:ShowDeviceAliases -->
Device names: devices you named on the Layout page are shown in JoyPro by that name; the real name is in the tooltip.
Exports always use the real device. Kept for the next start.

<!-- entry: bind:ShowDeviceRealNames -->
Device names: every device is shown by the name Windows gives it, even when you gave it a name on the Layout page.

<!-- entry: ToggleDeviceAxesInputCommand -->
On the card of an analog keyboard: its keys also report as axes, so typing would move them. JoyPro leaves those axes
out of follow input and axis recording unless this is ticked; the keys and buttons always count. Kept for the next
start.

<!-- entry: OpenRemoveOldDevicesCommand -->
**Remove the ones not connected...** (in the group **Not connected (only in your binds)**): shows the list of these
devices first, each one ticked. Untick what you want to keep, then press **Remove ticked: n**. Nothing changes before
that.

<!-- entry: bind:IsChecked -->
A device in the list of **Remove the ones not connected...**: ticked, it leaves your profile with **Remove ticked: n**;
untick a device you want to keep (a device you only unplugged). Under its name: where its binds come from and how many
there are.

<!-- entry: RemoveOldDevicesCommand -->
**Remove ticked: n**: the ticked devices leave your profile in one step: their binds and modifiers go, the relations
stay. JoyPro keeps a copy of your profile first, and Undo (Ctrl+Z) brings them back. Engine: [[cli:devices remove]]. In
the game: nothing changes until you export.

<!-- entry: CancelRemoveOldDevicesCommand -->
**Cancel** (under the list of **Remove the ones not connected...**): closes the list; nothing is removed.

<!-- entry: RecordReservedInputCommand -->
<!-- easy: Click it, then press the button on your device. -->
**Press the button** (Buttons used by other programs): press it, then the button, hat or axis on your device, and JoyPro
fills in the device and the button. **Stop** ends it without a change; nothing is reserved until you press **Reserve it**.

<!-- entry: SaveReservedInputCommand -->
<!-- easy: JoyPro leaves this button free for the other program. -->
**Reserve it**: marks the button as used by the other program, so Auto Assign and the Setup wizard leave it free. Your
binds stay as they are; the check warns when one of them uses the button. Engine: [[cli:devices reserve set]].

<!-- entry: OpenReservedRowBindButton -->
<!-- easy: Shows the bind that gives this button to the other program. -->
**Open the OpenKneeboard bind** on a line of the list: your profile itself gives this button to OpenKneeboard. It opens that
bind on the Relations page; put it on another button there and this line goes away.

<!-- entry: ReadReservedFromCommand -->
<!-- easy: Lists the buttons you set in the other program. -->
**Read from OpenKneeboard** / **Read from VoiceAttack**: reads the program's own button file and shows what it finds, with
what each button does there. Nothing is reserved yet and the other program does not change. Buttons that are on your list
already, or on a device that is not connected, cannot be ticked; the line says why. Engine:
[[cli:devices reserve import]].

<!-- entry: bind:IsChosen -->
The tick in front of a found button: ticked ones are reserved when you press **Reserve ... buttons**.

<!-- entry: bind:Selected -->
**Joystick 1, 2 ...** (VoiceAttack): VoiceAttack only numbers your devices. When its settings do not say which device a
number is, pick it here once; JoyPro remembers it.

<!-- entry: TakeReservedImportCommand -->
<!-- easy: Puts the ticked buttons on the list. -->
**Reserve ... buttons**: puts the ticked buttons on the list of buttons used by other programs. Your binds stay as they
are. Engine: [[cli:devices reserve import]].

<!-- entry: TickReservedImportCommand -->
**Tick all** / **Tick none**: ticks or unticks every found button that can be reserved.

<!-- entry: click:ChooseFileClicked -->
**Choose another file...**: reads another button file, for example a copy or the one of another OpenKneeboard profile. The
file is only read.

<!-- entry: CloseReservedImportCommand -->
**X** on the list of found buttons: closes it without reserving anything.

<!-- entry: bind:Item.Forward -->
<!-- easy: Ticked: your game gets this button too. -->
**Also pass it on to the virtual joystick** on a reserved button (only when a game uses the virtual joystick): off, only
the other program reacts to the button. On, your game gets it too. Engine: [[cli:devices reserve set]].

<!-- entry: label:Change... -->
**Change...** on a reserved button: puts it into the boxes below, so you can name another program. Nothing changes until
you press **Change the program**. Engine: [[cli:devices reserve set]].

<!-- entry: label:Remove -->
**Remove** on a reserved button: the other program does not use it any more, so JoyPro may put a function on it again
(asks first). Your binds do not change. Engine: [[cli:devices reserve remove]].

<!-- entry: OpenReplaceDeviceCommand -->
**Replace...** on a card (and **Replace device...** below): opens the window that gives every bind and modifier of a
device to another device, input by input, with a preview, for example a new stick or a profile from an old PC.
Nothing moves until **Move binds** there, which asks first and keeps a copy of the profile next to it; Undo (Ctrl+Z)
takes the move back.

<!-- entry: ReportWrongDeviceCardCommand -->
**Wrong device?** on a card: JoyPro took the device for the wrong model. Search the device list and pick yours; JoyPro
remembers it for this device and shows the card again. A short report (USB id, name, inputs, what JoyPro guessed and
what you picked; nothing else) is kept so a later version recognises the device for everyone.

Is only the grip on your base wrong? Press **Wrong device?** and pick your grip: the grips that fit the base are at
the top of the list. JoyPro sets the grip and sends no report.

<!-- entry: RemoveDeviceCardCommand -->
**Remove** on a card of a device your profile uses: removes every bind and modifier of that device from the profile;
the relations stay. Asks first and keeps a copy of the profile next to it. Engine:
[[cli:devices remove]]. In the game: after the next export the device has no binds from JoyPro.

<!-- entry: ShowDeviceDetailsCommand -->
Lists the connected devices with VID:PID, HID name and their DirectInput axes, buttons and hats in the Output panel.
Read-only; useful for a problem report about a device. Engine: [[cli:games devices]].

<!-- entry: bind:DcsStripDefaults -->
Off by default. On: every joystick input file of the DCS installation gets its default binds switched off, for all
devices (also those JoyPro does not write); each original is kept as `<file>.nocombo.bak`. Asks first; close DCS
before. Unticking puts the originals back. Engine: [[cli:dcs strip-defaults]]. In the game: no device has DCS's
default binds.

<!-- entry: bind:DcsStripSkipUiLayer -->
Used when **Strip DCS default binds** is switched on (and by **Preview files**): the UI layer (Config > Input >
UiLayer, the menu and VR controls) keeps its default binds as DCS ships them. Changed while stripping is on, DCS's input
files are made again with the new choice (put back, then stripped again; close DCS before). Kept for the next start.
Engine: `--skip-ui-layer` of [[cli:dcs strip-defaults]].

<!-- entry: bind:DcsRemoveDeviceFiles -->
Off by default. On: DCS's default files for single devices (such as "Joystick - HOTAS Warthog.lua") move into JoyPro's
backup folder, so DCS uses its plain default for every device; files another DCS file uses stay. Asks first; JoyPro
then rebuilds its DCS clean list once. Unticking puts the files back. Engine: [[cli:dcs device-luas]].

<!-- entry: PreviewDcsStripDefaultsCommand -->
Lists the DCS input files that **Strip DCS default binds** would change (and how many are done already) below the
buttons. Nothing is written. Engine: [[cli:dcs strip-defaults]] `apply --dry-run`.

<!-- entry: ApplyDcsInstallDefaultsNowCommand -->
Does again what is switched on in this section, for example right after a DCS update or repair brought the original
files back, and rebuilds the DCS clean list when it no longer matches. JoyPro also does this by itself at start.
Engine: [[cli:dcs strip-defaults]] `auto`.

<!-- entry: DcsDefaultsRestoreCommand -->
Under "Folders and older JoyPro backups": puts the device default files an older JoyPro moved into
`Saved Games\DCS\BACKUP_JOYSTICK_DEFAULTS` back into DCS. Asks first; close DCS before. Engine:
[[cli:dcs defaults restore]].

<!-- entry: bind:StarCitizenRefreshDryRun -->
With **Refresh Star Citizen DB**: reads the game and reports what would change, but writes no command list. Engine:
`--dry-run` of [[cli:db refresh-starcitizen]].

<!-- entry: bind:Il2RefreshDryRun -->
With **Refresh IL-2 DB**: reports which actions of IL-2's key mapping files would be added, but writes nothing.
Engine: `--dry-run` of [[cli:db refresh-il2]].

<!-- entry: RefreshFfbSettingsCommand -->
**Reload**: reads again which force feedback settings each game offers and which values your profile stores, and
fills the rows. Changes nothing in the profile. Engine: [[cli:ffb models]], [[cli:ffb show]].

<!-- entry: UnsetFfbParameterCommand -->
**Unset** on a stored row: the profile stops storing this one setting for the shown device and aircraft, so the game
keeps its own value again (or the aircraft takes the value set for all aircraft). Changes the profile. Engine:
[[cli:ffb clear]] `--param`.

<!-- entry: ApplyFfbSettingsCommand -->
Stores the changed rows in your profile for the chosen game, device and aircraft. The export writes them into the
game; settings you never stored stay as the game has them. Engine: [[cli:ffb set]]. In the game: the force feedback
values apply after the next export.

<!-- entry: ClearFfbSettingsCommand -->
Removes every stored setting shown here from your profile (for the chosen device and aircraft scope); the game keeps
its own values again from the next export. Does not ask first. Engine: [[cli:ffb clear]].

<!-- entry: OpenWelcomeCommand -->
<!-- easy: Shows the welcome again, with all the tours. -->
**Show the welcome** opens the question of the first start again: what do you want to do? Pick an answer and JoyPro
starts the tour or the quick setup that fits you.

<!-- entry: ToggleHelpModeCommand -->
<!-- easy: Click this, then click any button to learn what it does. -->
**Help mode (F1)** switches help mode on: a click on any button, field, list row or tab no longer runs it but shows
what it does. F1, Esc or **End help mode** at the top ends it.

<!-- entry: ResetToursCommand -->
<!-- easy: The welcome comes back at the next start. -->
**Ask again at the next start** makes the welcome show again the next time JoyPro starts. Every tour counts as not
seen again; your profile and your other settings stay as they are.

<!-- entry: bind:ToursEssentials -->
**Only the essentials**: a tour started from the list below shows only the steps you need. The extras, like detent
mode in the DCS tour, are left out.

<!-- entry: bind:ToursEveryFeature -->
**Every feature**: a tour started from the list below shows every step, also the extras. Your choice stays after a restart.

<!-- entry: StartTourByIdCommand -->
<!-- easy: Starts this tour. -->
**Start tour** starts this tour: it dims the window, makes the button it talks about glow and waits for your click.
The quick tour shows where to change a button later; the quick setup itself is **Set it all up for me** on the Start
page.

<!-- entry: bind:EasyWords -->
<!-- easy: Big text and short sentences in tours and help. -->
**Easy words**: big cards and the shortest texts in the tours (German says "du"), and F1's help leads with one plain sentence with the details behind **More details**. Saved at once; it stays after a restart.

<!-- entry: bind:PadLayoutControllerStyle -->
The default: a game controller that flies gets the controller style (docs: gamepad layout). The bumpers are two extra
layers (RB systems, LB sensors), the triggers the rudder, A and B the throttle, X and Y flares and chaff, Menu the gun,
R3 the weapon release, the D-pad the trim. Used by the Setup wizard, the Start page's auto setup and Auto Assign, in
every game. Kept for the next start.

<!-- entry: bind:PadLayoutClassic -->
The layout of JoyPro 2.7.16 and before: bumpers and triggers are ordinary buttons and the plan chooses what goes where
(the engine gets `--pad-layout classic`). Kept for the next start.

<!-- entry: OpenTuuvasLayoutsCommand -->
Opens the DCS forum list of Tuuvas's gamepad layouts in your browser. The controller style follows his layouts.

<!-- entry: OpenTuuvasChannelCommand -->
Opens Tuuvas's YouTube channel in your browser.

<!-- entry: bind:HeadTrackingYes -->
<!-- easy: Pick this if you look around by moving your head. -->
Pick this when you look around with head tracking (TrackIR, a face tracking webcam), a Tobii eye tracker or VR, or
when you plan to get one. Every later setup then puts no view or look buttons on your HOTAS in the flight sims, only a
button to recenter the view, so your buttons stay free for other functions.

<!-- entry: bind:HeadTrackingNo -->
<!-- easy: Pick this if you look around with a hat on your stick. -->
Pick this when you look around with your stick or throttle. Every later setup puts looking around on a hat (forward,
back, left, right) or a thumb stick, with a high priority: right after the gun, weapon release, countermeasures,
brakes, trim and target.

<!-- entry: SetUpAgainForHeadTrackingCommand -->
<!-- easy: Sets up your sims again with your new answer. -->
Shown after you changed your answer: opens the Setup wizard for the installed sims the answer concerns, so looking
around is set up again there. Your profile changes only when you apply the new plan.

<!-- entry: GoVoiceCommandsCommand -->
**Voice commands...**: opens the page that makes commands for the program VoiceAttack from your profile. Nothing changes
by opening it.
