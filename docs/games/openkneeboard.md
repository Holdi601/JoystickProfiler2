# OpenKneeboard (a program next to the games)

Tags: **[SRC]** OpenKneeboard's public source (github.com/OpenKneeboard/OpenKneeboard: `DirectInputDevice.cpp`,
`UserAction.hpp`, `Settings.cpp`, `ProfileSettings.cpp`) · **[OBS]** seen with version 1.12.16 · **[UNVERIFIED]** needs a
check in the running program.

OpenKneeboard shows kneeboard pages over flight sims. It has buttons of its own for turning pages, showing and hiding, and
so on. JoyPro treats it like a game with one small command list: import, relations, recording, search and export work the
same. CLI area `engine openkneeboard` (alias `okb`), game id `OpenKneeboard`, code `engine/Games/OpenKneeboardIntegration.cs`,
`OpenKneeboardProfiles.cs` (which file), `OpenKneeboardDocument.cs` (edits the JSON text in place).

## Not a game

The integration is an `IGameCompanion`: a program that runs next to every game. `GameRegistry.All` is only the games;
`AllWithCompanions` has the companions too, `Offered` the companions that are installed. So OpenKneeboard has no part in the
watcher, Auto Group, Auto Assign's essentials, the setup, expand, suggestions, cockpits, the HUD, statistics, the ranking,
axis tuning, force feedback and the virtual joystick. It is offered only when it is found or its folder is set in
Settings > Games. A relation JoyPro makes on import ends in "(OpenKneeboard)", and a button that a game uses too stays in
its own relation.

## The file

| What | Where |
|---|---|
| Program | `%ProgramFiles%\OpenKneeboard\bin\OpenKneeboardApp.exe` [OBS] |
| Settings | `%LOCALAPPDATA%\OpenKneeboard\Settings\` [OBS] |
| Profiles | `Settings\Profiles.json`: `ActiveProfile`, `DefaultProfile`, `Enabled`, `Profiles` (`Guid`, `Name`) [OBS, SRC] |
| Buttons | `Settings\Profiles\<guid>\DirectInput.json`, one per profile [OBS, SRC] |
| Older versions | `Settings\DirectInput.json`, before that `Saved Games\OpenKneeboard\DirectInput.json`; read only [SRC] |

- JoyPro uses the active profile: `ActiveProfile`, or `DefaultProfile` when profiles are switched off (`Enabled` false) [SRC].
  With several profiles the card, Settings > Games, the export and `openkneeboard paths` name it.
- A profile stores only what differs from the default one. If its `DirectInput.json` has `Devices`, that replaces the
  default's whole device list; without it the default's buttons count [SRC]. JoyPro reads the same way. The first export into a
  profile that follows the default writes the complete list, so no button is lost.
- An older location is read, never written: update OpenKneeboard and start it once, it moves the file itself [SRC].

## The format

```json
{ "Devices": { "{GUID}": {
    "ButtonBindings": [ { "Action": "NEXT_PAGE", "Buttons": [ 9 ] } ],
    "ID": "{GUID}", "Kind": "GameController", "Name": "My Stick" } } }
```

- The key is the DirectInput instance GUID. A device without `ButtonBindings` has none [OBS].
- Buttons count from 0: 9 is button 10 (`JOY_BTN10`). Several numbers are pressed together [SRC].
- A hat direction is a 64-bit value: hat and direction are packed (`EncodeHat` / `DecodeHat`) [SRC]. JoyPro reads and writes
  buttons 1 to 128 and hats 1 to 4 in eight directions. The mouse wheel is left alone.
- Buttons pressed together become the bind and its modifiers. The button that takes part in most combinations of the device is
  read as the modifier. On export all of them go into one entry. They must be on the same device; a modifier that stays on
  after a press does not exist there. Such binds are skipped with a reason.
- `SWITCH_KNEEBOARDS` is the old name of `SWAP_FIRST_TWO_VIEWS` [SRC].
- There are no axes.

## Export

Close OpenKneeboard first (`OpenKneeboardApp.exe`): JoyPro refuses while it runs. The program reads its buttons when it
starts; closing it left a changed file as it was [OBS]. JoyPro assumes that it does not notice a change while it runs, and
that it writes its own buttons over the file when the user edits them in its window [UNVERIFIED].

| Mode | What happens |
|---|---|
| `add` | nothing is removed; a bind whose button already does something else is not written and is marked |
| `merge` | another action on the same button is removed |
| `merge-overwrite` | as `merge`, and an action of the profile loses its other buttons on connected devices |
| `clean` | the written devices keep only the actions the profile has |
| `--nuke-untouched-devices` | `clean` also for connected devices the profile does not use |

Never changed: devices that are not connected or are kept, keyboard and mouse entries, actions and buttons JoyPro does not
know, every unknown field, `ID`, `Kind`, `Name`, the order and the layout of the text. When nothing changes, the file is not
written. The file is backed up first, written to a temporary file and then swapped in. A damaged file is never written over.

## Reserved buttons

Its buttons are reserved inputs ([../reserved-inputs.md](../reserved-inputs.md)): Auto Assign and the setup leave them free, and
the check warns when a game's relation uses one. Of buttons pressed together only the bind's own button is reserved, not the
modifier. One relation with a game's action and OpenKneeboard's (both kneeboards on one button) is no warning.

A relation with an OpenKneeboard action keeps its button when Auto Assign (`--overwrite`) or the setup (`--replace-existing`)
lays out the others again. Without a button it gets one that nothing uses: in no game, with no modifier, and not as a
modifier. An import takes buttons off the list that the file no longer has. This counts only for connected controllers that
were read, and only for entries JoyPro read from the file; entries made by hand stay.

## Open points

- Checked with 1.12.16 on 2026-12-30: "next tab" exported to a button switched exactly one tab per press, the button beside it
  did nothing, entries JoyPro does not know stayed, and the export was refused while the program ran [OBS].
- Not checked there: hats and buttons pressed together, and what the program does with a file that changes while it runs
  [UNVERIFIED].
- The layout before version 1.9 (profiles as a map of folder names) is known only from the source.
