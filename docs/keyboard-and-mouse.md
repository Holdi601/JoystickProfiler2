# Keyboard and mouse binds

A bind can be on a key or a mouse button instead of a stick, or in addition to one. Whoever uses only controllers
notices nothing: no key is recorded and no key is written until it is switched on.

## Devices, keys, mouse buttons
- Two devices without a GUID exist on every PC: `Keyboard` and `Mouse` (`engine\DeviceKinds.cs`; never compare the names by
  hand). They are never missing, never replaced and have no controller drawing.
- One key is one **place** on the keyboard, whatever the Windows layout prints on it. Between the parts of JoyPro a key
  has DirectInput's name (`NumberPad1`, `LeftControl`, `D5`, `Oem102`). A profile may hold any spelling: DirectInput's, DCS's
  (`Num1`, `LCtrl`, `5`) or an old recorder's (`NumPad1`, `LControl`). `engine\KeyboardKeyNames.cs` knows them all; every
  reader, check and exporter goes through it, so all three give the same game file.
- The character printed on the key is shown only ("Y (on your keyboard: Z)") and never stored.
- Mouse: `MOUSE_BTN1` (left), `MOUSE_BTN2` (right), `MOUSE_BTN3` (middle), `MOUSE_BTN4` ..., `MOUSE_WHEEL_UP`,
  `MOUSE_WHEEL_DOWN`, axes `MOUSE_X`, `MOUSE_Y`, `MOUSE_WHEEL`. A game that cannot take them names each bind it leaves out.
- A relation can hold a stick button **and** a key or mouse button ([multi-bind](multi-bind.md)): games with one place per
  kind of device get both.

## Record
Binds page, "Record keys and mouse buttons too" (off by default, remembered). `Services\KeyRecording.cs`:
- keys come from Windows raw input with their scan code, only while a recording runs; other programs still get them;
- AltGr is the right Alt key: the left Ctrl some layouts (German, French) report with it in the same instant is dropped;
- Ctrl, Shift and Alt held with a key or mouse button become its modifiers; one of them alone counts when it is let go;
- keys do not count while a text box has the focus or another program is in front; while recording, a key does nothing
  else in the window;
- the left and right mouse button and the wheel count only over the field shown while recording, so a click on "Cancel
  Record" is never recorded.

## Export: a switch per game
"Write keyboard and mouse binds" on the game's tile (`--include-keyboard`; remembered in `export-settings.json`
`writeKeys`). It no longer hangs on the import's keyboard box; at the first start it takes over that box's state, so
nothing changes by itself. IL-2 Great Battles writes its keys as ever until it is switched off. For DCS it is the same
setting as "DCS: keep keyboard defaults".

What an export does with the keyboard and mouse, in every game and mode (also clean and nuke):
- only keys and buttons the profile binds are touched; the game's other keys stay;
- when the profile moves an action to another key, the key JoyPro itself wrote for it before goes (clean, merge-overwrite);
- a profile without any key for the game changes none of its keys, also those another profile exported before;
- a key the game uses for another function is the user's to decide, below.
- a key held with a stick button goes only into games that can hold both (IL-2 Great Battles, DCS); elsewhere the bind is
  named and left out, never written without the button;
- DCS has a few rules more for the user's keyboard file ([DCS](games/dcs.md#keyboard)).

## Keys the game already uses
`engine\GameKeyCheck.cs` compares each key and mouse button of the profile with the game's own: the user's file, else the
known defaults; only functions that work in the same situation (context) meet. For each one the user chooses:

| Choice | The export |
|---|---|
| keep | the game keeps its function, the bind is not written and listed |
| replace | the profile gets the key, the game's function loses it (listed) |
| move | the profile gets the key, the game's function gets the new one; refused when that key is in use too |

Without a choice the game keeps its key; DCS replaces its default as it always did. "Only add" never takes a key from the
game. The choices are kept in the profile (`GameKeyChoices`). The Export page shows them before the export ("Keys the game
already uses"); they never stop an export and can be ignored.

Command line: `engine keys check | choose | ignore | show`; `--replace-game-keys` on an export answers "replace" for every
key without a choice. `engine keys uses --game <id>` lists every key and mouse button the game uses now, with the
aircraft and whether it is a default. `engine\GameKeyLists.cs` reads them, for this list, the check, the keyboard on the
Layout page and the voice commands.

## The keyboard on the Layout page
"Keyboard" and "Mouse" are picked like a device. The view shows the profile's binds and, in another colour, what the game
uses each key for (`MainWindowViewModel.KeyboardView.cs`). The game's keys are read in the background, only while the view
is open, and again after a change of the profile or of a choice above. A key both use is marked; its panel says who gets
it and leads to the Export page, where that is decided.

For a new exporter: hand over the game's keys through `IGameKeyList` (or `IGameKeyReader` when only the import can read
them; `IGameKeyContext` when functions belong to situations) and mouse buttons through `IGameMouseBinds`. The export
command makes the plan, takes left-out binds away before `Write` and asks `Write` a second time for moved functions; the
writer frees a key only when `GameExportRequest.ReleasesKey` says so.

The import takes keys and mouse buttons only when "keyboard" is ticked there (`--include-keyboard`). A game whose import
does not make binds of its keys but reads them (War Thunder) gets them through `IGameKeyReader`, also for the watcher.

Tests: every game and every function with keys and mouse buttons: [keyboard-and-mouse-tests.md](keyboard-and-mouse-tests.md);
`engine\tests\smoke\keyspelling.ps1` (spellings), `gamekeys.ps1` (check, choices, export rule),
`gui\JoyPro.Gui.Tests\KeyRecordingTests.cs`.
