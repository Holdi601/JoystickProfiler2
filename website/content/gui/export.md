---
title: Export
status: full
summary: The Export page: check, choose how JoyPro writes, export the ticked games, undo, game config backups.
---
The Export page writes your profile into the games. It is three numbered steps, then the expert options and the
game config backups. The full story of the modes and what they do in each game is on
[[page:flows/export.html|Export to your games]].

:::video export-page "The Export page"
:::

![The Export page](shot:export)

:::layer beginner
## The page from top to bottom

1. **Check your profile**: **Check now** runs the [[page:flows/check.html|Check]]; its cards appear further down. The
   line under the step counts the same cards, for example "Check done: 0 errors, 12 warnings, 0 notes. 12 buttons
   used twice — see below.", and says "no problems found" only when the list is empty.
2. **How JoyPro writes into the games**: four choices (Replace on my devices, Update keep the game's binds, Update my
   profile wins, Only add) and the tick **Also clear my other devices**.
3. **Export to games**: one card per game with binds in your profile. Tick cards and press **Export ticked games**,
   or **Export now** on one card. **Undo last export** on a card restores that game's files.
4. **Versions: your exports and the way back** (folded): every export of the open profile, newest first. Each row
   says when and to which game, and whether JoyPro kept the game files from before. **Profile back to this export**
   makes the profile exactly what was exported then (Undo brings the later changes back), **Game files back to
   before** puts that game's control files back the way they were before the export, **What changed since** compares
   that export with the profile now. **All versions of this profile** opens the full History.

![Export > Versions: every export of the profile, with the way back](shot:export-versions)

Below: **Options and paths (for experts)**, then **Problems found by the check**, **Same button used twice** (after a
check: how many buttons are used twice and how many commands sit on two buttons; the cards to fix them are in the
check's list) and **Game config backups**.
:::

:::layer beginner
## Keys and mouse buttons

Do you have binds on the keyboard or the mouse? JoyPro writes them only when you say so.

1. Tick **Write keyboard and mouse binds** on the game's card.
2. Does the game use one of your keys for something else? Then **Keys the game already uses** lists it.
3. Choose for each one: the game keeps the key, your profile takes it, or the game's action moves to another key.

You choose nothing? Then the game keeps its key and your bind is left out. DCS is the exception: there your bind takes the
key, as always. All your other keys in the game stay.

Mouse buttons go only into Star Citizen, IL-2 Great Battles, Arma 2 and 3, and Microsoft Flight Simulator. In the other
games set them yourself; the export names them.

Some games take no keys from JoyPro. Their card has no such tick; set these keys in the game.
:::

:::layer advanced
## Cards and remembered choices

- A card starts ticked only when the game has bound relations and was started once (its control files exist). A tick
  you change stays, per profile.
- The DCS card has **Aircraft...**: every aircraft (and input layer) of the profile with its picture and how many of
  its relations are bound; only ticked aircraft are written (**All** / **None**).
- Each card shows its last result ("Exported 14:02" or the engine's error).
- Games not installed get no card; the page names them with a link to Settings > Games.
- **Preview** on a card (where offered) runs the export as a dry run and shows what would change.
:::

:::layer technical
## Behind the page

View model: `MainWindowViewModel.ExportGames.cs` (cards, export, undo), `MainWindowViewModel.ExportDefaults.cs`
(mode defaults, marks), `MainWindowViewModel.Backups.cs`. Engine: [[cli:profile games]] fills the cards;
[[cli:dcs export]], [[cli:il2 export]], [[cli:starcitizen export]] and `engine <game> export` write;
[[cli:backups list]] / [[cli:backups restore]] for undo and the backups list; [[cli:profile game-state]] for the
"Import first?" question.
:::

<!-- entry: bind:ExportNukeUntouchedDevices -->
Connected devices that have **no bind in your profile** lose all their binds in the exported aircraft (DCS: their
DCS defaults too). Devices that are not connected, the import's ignored devices and the vJoy device JoyPro tunnels
into are never cleared. Not used with **Only add**. Engine: `--nuke-untouched-devices true`. In the game: a second
stick you never bound in JoyPro is empty in those aircraft after the export.

<!-- entry: bind:ExportKneeboardWithGames -->
<!-- easy: Also puts your layout pictures on the DCS kneeboard. -->
**Kneeboard**: ticked, **Export ticked games** also puts your layout pictures on the kneeboard of every DCS aircraft it
exports (`Saved Games\DCS\Kneeboard\<aircraft>`; DCS and OpenKneeboard show them). It uses the kneeboard options of
the Layout page (DCS or a folder of your choice, the list or the picture, the page height). JoyPro only adds or replaces
its own pages. Kept for the next start.

Only DCS has a kneeboard folder of its own. For every other game (IL-2, Star Citizen, Falcon BMS, MSFS, ...) the pages
go to **A folder of my choice** (Layout page > Kneeboard), one sub folder per game, for a VR kneeboard app such as
OpenKneeboard (its Folder tab). With the DCS kneeboard chosen and no DCS ticked, the box is greyed out and a line below
it says so; with DCS and other games ticked, DCS gets its pages and the line names the games left out. A folder Windows
does not let JoyPro write to is asked about first, nothing is half written.

<!-- entry: ExportKneeboardFromExportPageCommand -->
**Only the kneeboard** writes the kneeboard pages now (for the aircraft ticked on the DCS card, or every ticked game
with a folder of your choice), without exporting your binds. Engine: [[cli:layout kneeboard]].

<!-- entry: ExportSelectedGamesCommand -->
<!-- easy: Sends your buttons into the ticked games. -->
Writes your binds into every ticked game, one after the other, with the way chosen above. JoyPro keeps a backup
first, so **Undo last export** puts each game back. A game exported for the first time by this profile asks "Import
first?" before, and **Replace on my devices** or **Nuke** ask once whether binds may be removed. The
status line ends with "Exported 5 of 6 games, 1 failed: <game> (<reason>)" and notes binds the games did not take.
In the game: the game's control files hold your binds; start the game to see them.

<!-- entry: ExportGameNowCommand -->
Exports only this card's game, with the same questions as **Export ticked games**. In the game: as above, for this
game only.

<!-- entry: UndoLastExportCommand -->
<!-- easy: Puts the game back the way it was before. -->
Puts the game back the way it was before the last export: JoyPro restores the newest backup of this game: every file the last export changed comes back byte for byte, files it
created are removed. The restore itself is backed up first, so it can be undone too. Refused while the game runs.
Engine: `engine backups restore latest --game <id>`. In the game: the controls are exactly as before the export.

<!-- entry: RefreshExportGamesCommand -->
Reads the profile's games and their bound relations again (`engine profile games`) and rebuilds the cards.

<!-- entry: PreviewExportGameCommand -->
Runs this game's export without writing (a dry run) and lists what would change in the Output panel. Nothing is
written and no backup is made.

<!-- entry: ValidateProfileCommand -->
<!-- easy: Looks for mistakes, like two jobs on one button. -->
Looks for mistakes and shows each one as a card. It runs the Check: `engine profile validate`, the duplicate and conflict reports and the export marks; the cards appear
under **Problems found by the check**. Changes nothing.

<!-- entry: OpenAllProfileVersionsCommand -->
In **Versions**: opens the History of the top bar with every version of the profile (every change, not only the
exports): details, compare, roll back, keep.

<!-- entry: CompareExportWithNowCommand -->
In **Versions**: what changed from this export's profile to the profile now, shown in the History panel. Changes
nothing.

<!-- entry: RollBackToExportCommand -->
In **Versions**: the profile becomes exactly what was exported then (asks first). Every later change is taken back in
one step and stays in the History; Undo (Ctrl+Z) brings it back. The game files are not touched: export again, or use
**Game files back to before**.

<!-- entry: RestoreGameFilesBeforeExportCommand -->
In **Versions**: puts the game's control files back the way they were before this export, from the copy the export
took (asks first; close the game). The current files are backed up too, so it can be undone. Greyed out when there is
no copy from then or the game is not installed. Engine: [[cli:backups restore]].

<!-- entry: RestoreGameBackupCommand -->
Puts the selected backup set back (any set, not only the newest). Use **Preview Restore** first to see which files
change. The current files are backed up before the restore.

<!-- entry: bind:ExportDcsCleanAllAircraft -->
DCS only, off by default: with **Replace on my devices**, the written devices also lose their binds and DCS defaults
in **every other installed aircraft**, not only the exported ones (input layers such as UiLayer and Camera are not
touched). Engine: `--clean-all-aircraft true`.

<!-- entry: bind:ExportKeepKeyboardDefaults -->
DCS only, on by default: the keyboard keeps DCS's default keys. Off: the profile's keyboard binds are written and
only the DCS default keys they take are removed. Engine: `--keep-keyboard-defaults`.

<!-- entry: bind:RegistryGameDryRun -->
For the games outside DCS, IL-2 and Star Citizen: the export only shows what would change (`--dry-run`), nothing is
written.

<!-- entry: bind:ProfileOwnPaths -->
Gives the open profile its own game paths and ignored devices instead of the PC's. Opening another profile brings
the PC's paths back.

<!-- entry: OpenMsfsImportFilesFolderCommand -->
Microsoft Flight Simulator 2024 only. Where JoyPro could not write your own MSFS 2024 profile, the export writes your
binds as one file per device and category; this opens that folder in Explorer. In the sim: Settings > Controls, pick
the device and the category (Airplanes or General), the cogwheel of your profile, **Import**, and choose the file of
that device and category. Import a file again only when JoyPro's export says it changed.

<!-- entry: GoSettingsCommand -->
Shown when some games of your profile are not installed (they get no card): opens Settings > Games, where you can
link a portable install or another folder so the game counts as installed.

<!-- entry: SelectNoPlanesCommand -->
In the **Aircraft...** list of the DCS card: unticks every aircraft (**All** ticks them again). Only ticked aircraft are
written by the export; the others keep their DCS files as they are.

<!-- entry: ExportIl2Command -->
Expert option: exports IL-2 Great Battles alone, with the path typed in the box next to it (empty: the detected
installation) and the mode chosen above. The same as **Export now** on the IL-2 card. Engine: [[cli:il2 export]]. In
the game: IL-2 keeps its controls in the installation (`data\input`); start IL-2 to see the binds.

<!-- entry: ExportStarCitizenCommand -->
Expert option: exports Star Citizen alone, with the path and optional source in the boxes above, the mode chosen above
and the two Star Citizen ticks. Engine: [[cli:starcitizen export]]. In the game: the binds are in the game's
`actionmaps.xml`; the game reads it at start.

<!-- entry: ExportRegistryGameCommand -->
Expert option: exports the game picked in **Other Game** (every game outside DCS, IL-2 and Star Citizen), to the file or
folder in the box (empty: the detected one), with the mode chosen above; with **Dry run** ticked it only shows what
would change. Engine: `engine <game> export`.

<!-- entry: bind:ExportStarCitizenKeepKeyboardDefaults -->
Star Citizen only, on by default: the keyboard keeps the game's default keys. Off: the profile's keyboard binds are
written and the default keys they take are released. Engine: `--keep-keyboard-defaults`.

<!-- entry: bind:ExportStarCitizenPreferLocalOrder -->
Star Citizen only, on by default: a device keeps the joystick slot (js1, js2, ...) the game already gave it in its own
file; other devices fill the free slots. Off: the slots follow the order Windows reports the devices in, which can move
every bind of a device to another slot. Engine: `--prefer-local-order`.

<!-- entry: ExportDcsCommand -->
Expert option: exports DCS alone, every aircraft of the profile, to the DCS path in the box (empty: the detected Saved
Games folder), with the mode and the DCS ticks chosen here. **Export now** on the DCS card does the same but only for
the aircraft ticked under **Aircraft...**. Engine: [[cli:dcs export]]. In the game: each aircraft's
`Config\Input\<aircraft>\joystick\<device>.diff.lua` holds your binds; DCS reads them when the aircraft loads.

<!-- entry: OpenIssueContextCommand -->
Opens the relation named in the selected line of the check's issue list ("The Relations it was found in: ...") on the
Relations page.

<!-- entry: RefreshGameBackupsCommand -->
Reads the list of game config backups again ([[cli:backups list]]) for the game picked on the left (or all). Backups
of games you hid in Settings > Games are left out. Also updates which cards offer **Undo last export**.

<!-- entry: ShowGameBackupCommand -->
Lists the files of the selected backup set (what the export changed and where each copy is) below the table.
Engine: [[cli:backups show]].

<!-- entry: PreviewRestoreGameBackupCommand -->
Shows which files **Restore** would put back, without writing anything ([[cli:backups restore]] `--dry-run`). Close the
game before the real restore.

<!-- entry: bind:MsfsWriteUserProfiles -->
Microsoft Flight Simulator 2024 only, on by default: the export writes your binds straight into the profile MSFS 2024
uses for each device and category (Steam or Microsoft Store version), after a backup. The box below the cards then
says per device which profile got them. Off: JoyPro writes only import files (`--user-profiles false`). Remembered for
the next start. In the sim: your own controls profile holds the binds; no import is needed for those devices.

<!-- entry: bind:MsfsAlwaysImportFiles -->
Microsoft Flight Simulator 2024 only, off by default: the export also writes an import file for every device and
category (`--import-files`), not only where JoyPro could not write your profile. **Open folder** in the MSFS box shows
the files. Remembered for the next start.

<!-- entry: bind:IsSelected -->
The tick of a game card: ticked cards are exported by **Export ticked games**. A card starts ticked when the game has
bound relations and was started once; a tick you change is remembered per profile. It cannot be ticked when the game
has no export. Under **Aircraft...**, the same tick on an aircraft decides whether that aircraft is written.

<!-- entry: ToggleExpandedCommand -->
**Aircraft...** / **Hide aircraft** on a card with aircraft (DCS): opens the list of the profile's aircraft with their
pictures and how many of their relations are bound. Only the ticked aircraft are written by the export; your ticks are
remembered per profile.

<!-- entry: SelectAllPlanesCommand -->
In the **Aircraft...** list of a card: ticks every aircraft, so the export writes all of them (**None** unticks them).

<!-- entry: bind:WritesKeys -->
<!-- easy: Tick it to write your keys and mouse buttons too. -->
**Write keyboard and mouse binds** on a game's card: an export then also writes the keys and mouse buttons of your
profile. Your other keys in the game stay. JoyPro remembers it per game. Engine: `--include-keyboard`.

<!-- entry: ChooseGameKeyCommand -->
<!-- easy: Type a new key for the game, then press Move. -->
**Move**: the game's action goes to the key you typed, and your bind gets the old key. A key that is in use already is
refused with the reason. The games change with the next export. Engine: [[cli:keys choose]].

<!-- entry: IgnoreGameKeyCommand -->
Hides this line of the list, or shows it again. The export does the same as before. Engine: [[cli:keys ignore]].

<!-- entry: bind:ShowIgnoredGameKeys -->
Also lists the keys you hid. Hide or show each one with the button on its line; the export stays the same.
