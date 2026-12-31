# Tests with keyboard and mouse

Every function that works with binds is tested with keys and mouse buttons too, not only with controllers. No test reads
the real keyboard or sends a key to Windows: presses are faked, game files are copies of the fixtures.

## Games

Every game the engine handles has a row. `engine\tests\lib\keyboardmouse.ps1` runs the same checks for each one; the game's
entry (its file, four functions, what it cannot take) is in the part named in the second column. `keyboardmouse_1.ps1`
fails when a game has no entry or no row here. "yes" = checked by that part; a letter = not possible, see below.

| Game | Part | Import keys | Import mouse | Export keys | Export mouse | Round trip | Every mode | Ctrl, Shift, Alt | Held with a stick button | Game's own key: keep, replace, move | Other entries stay | Switch off = same file | Stick-only profile unchanged |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Star Citizen `StarCitizen` | keyboardmouse_5 | yes | yes | yes | yes | yes | yes | yes | e | yes | yes | yes | yes |
| DCS World `DCS` | keyboardmouse_5 | yes | a | yes | a | yes | yes | yes | yes | yes (without an answer the profile gets the key) | yes | yes | yes |
| IL-2 Great Battles `IL2Game` | keyboardmouse_5 | yes | yes (only the ones JoyPro wrote, b) | yes | yes; wheel: b | yes | yes | yes | yes | yes | yes | yes | yes |
| Falcon BMS `FalconBMS` | bmskeys | yes | c | yes | c | yes | yes | yes | e | yes | yes | yes | yes |
| Arma 3 `Arma3` | keyboardmouse_4 | yes | yes | yes | yes | yes | yes | yes | e | yes | yes | yes | yes |
| Arma 2 `Arma2` | keyboardmouse_4 | yes | yes | yes | yes | yes | yes | yes | e | yes | yes | yes | yes |
| Arma 2: Operation Arrowhead `Arma2OA` | keyboardmouse_4 | yes | yes | yes | yes | yes | yes | yes | e | yes | yes | yes | yes |
| X-Plane 12 `XPlane12` | keyboardmouse_4 | yes | c | yes | c | yes | yes | yes | e | yes | yes | yes | yes |
| X-Plane 11 `XPlane11` | keyboardmouse_4 | yes | c | yes | c | yes | yes | yes | e | yes | yes | yes | yes |
| Microsoft Flight Simulator 2020 `MSFS2020` | msfsuserprofiles_keys | yes | yes | yes | yes | yes | yes | yes | e | yes | yes | yes | yes |
| Microsoft Flight Simulator 2024 `MSFS2024` | msfsuserprofiles_keys | yes | yes | yes | yes | yes | yes | yes | e | yes | yes | yes | yes |
| Microsoft Flight Simulator X `FSX` | keyboardmouse_1 | yes | a | yes | a | yes | yes | yes | e | yes | yes | yes | yes |
| Flight Simulator X: Steam Edition `FSXSE` | keyboardmouse_1 | yes | a | yes | a | yes | yes | yes | e | yes | yes | yes | yes |
| Prepar3D v4 `P3D4` | keyboardmouse_1 | yes | a | yes | a | yes | yes | yes | e | yes | yes | yes | yes |
| Prepar3D v5 `P3D5` | keyboardmouse_1 | yes | a | yes | a | yes | yes | yes | e | yes | yes | yes | yes |
| Prepar3D v6 `P3D6` | keyboardmouse_1 | yes | a | yes | a | yes | yes | yes | e | yes | yes | yes | yes |
| X4: Foundations `X4` | keyboardmouse_1 | yes | a | yes | a | yes | yes | yes | e | yes | yes | yes | yes |
| Elite Dangerous `EliteDangerous` | keyboardmouse_1 | yes | a | yes | a | yes | yes | yes | e | yes | yes | yes | yes |
| IL-2 Sturmovik: 1946 `IL21946` | keyboardmouse_2 | yes | a | yes | a | yes | yes | yes | e | yes | yes | yes | yes |
| IL-2 Cliffs of Dover Blitz `IL2CoDBlitz` | keyboardmouse_2 | yes | a | yes | a | yes | yes | yes | e | yes | yes | yes | yes |
| IL-2 Cliffs of Dover `IL2CoD` | keyboardmouse_2 | yes | a | yes | a | yes | yes | yes | e | yes | yes | yes | yes |
| IL-2 Korea `IL2Korea` | keyboardmouse_2 | yes | a | yes | a | yes | yes | yes | e | yes | yes | yes | yes |
| VTOL VR (Bring Your Own Joystick) `VTOLVR` | keyboardmouse_2 | yes | a | yes | a | yes | yes | yes | e | yes | yes | yes | yes |
| War Thunder `WarThunder` | keyboardmouse_2 | yes | a | yes | a | yes | yes | yes | e | yes | yes | yes | yes |
| Battlefield 6 `Battlefield6` | keyboardmouse_2 | yes | a | yes | a | yes | yes | d | e | yes | yes | yes | yes |
| Battlefield 2042 `Battlefield2042` | keyboardmouse_2 | yes | a | yes | a | yes | yes | d | e | yes | yes | yes | yes |
| Hell Let Loose: Vietnam `HLLVietnam` | keyboardmouse_2 | yes | a | yes | a | yes | yes | d | e | yes | yes | yes | yes |
| Fate of the Galaxy `FateOfTheGalaxy` | keyboardmouse_2 | yes | a | yes | a | yes | yes | yes (Shift; the game knows no Ctrl) | e | yes | yes | yes | yes |
| Ace Combat 7 `AceCombat7` | keyboardmouse_3 | f | f | f | f | f | yes (names the bind, writes nothing) | f | f | f | yes | yes | yes |
| Ace Combat 8 `AceCombat8` | keyboardmouse_3 | g | g | g | g | g | yes (names the bind, writes nothing) | g | g | g | yes | yes | g (acecombat8) |
| Arma Reforger `ArmaReforger` | keyboardmouse_3 | h | h | h | h | h | yes (names the bind, writes nothing) | h | h | h | yes | yes | yes |
| Project Wingman `ProjectWingman` | keyboardmouse_3 | i | i | i | i | i | yes (names the bind, writes nothing) | i | i | i | yes | yes | yes |
| Nuclear Option `NuclearOption` | keyboardmouse_3 | i | i | i | i | i | yes (names the bind, writes nothing) | i | i | i | yes | yes | yes |
| Tiny Combat Arena `TinyCombatArena` | tinycombatarena | i | i | i | i | i | yes (names the bind, writes nothing) | i | i | i | yes | yes | yes |
| Wardogs `Wardogs` | keyboardmouse_3 | h | h | h | h | h | yes (names the bind, writes nothing) | h | h | h | yes | yes | yes |
| G-Rebels `GRebels` | grebels | h | h | h | h | h | yes (names the bind, writes nothing) | h | h | h | yes | yes | yes |
| VTOL VR (own control setup) `VTOLVRNative` | keyboardmouse_3 | j | j | j | j | j | yes (names the bind, writes nothing) | j | j | j | yes | yes | yes |
| OpenKneeboard `OpenKneeboard` | keyboardmouse_3 | k | k | k | k | k | yes (names the bind, writes nothing) | k | k | k | yes | yes | yes |

- **a** JoyPro does not write mouse binds for this game; the export names the bind and changes nothing for it (checked). The
  game's own mouse binds stay.
- **b** IL-2 cannot bind the wheel to a function; the export names it (checked). Its own mouse binds are not imported; they
  stay in the game.
- **c** The game's key file holds no mouse buttons; the export names the bind (checked).
- **d** The game knows no key held with another key; the export names the bind (checked).
- **e** The game cannot hold a stick button with a key; the export names the bind and never writes the key alone (checked).
- **f** The game's file holds joystick binds only.
- **g** The game has fixed pad layouts, its keys lie in a save file JoyPro only reads.
- **h** How the game stores or reads its keys is not known well enough to write them.
- **i** The keys stay the game's and are set there.
- **j** The file holds pedal axes only.
- **k** Keys and mouse buttons are set in OpenKneeboard; JoyPro leaves them alone.

The checks behind the columns: a key, a key held with Ctrl, a mouse button and a wheel step are written in all four modes
(only add, update, update with my profile first, clean), a second export changes nothing, the import brings them back only
when keys are asked for. A key the game uses stays the game's without an answer, goes to the profile with "replace", and the
game's function goes to another key with "move"; "only add" never takes one.

## Everything else

| What | Test |
|---|---|
| Record: scan codes, German, French and US layout | `KeyRecordingTests` (Keyboard_NamesTheKeyByItsPlace), `KeyboardBoardTests` (KeysHaveTheLabelsOfTheLayout) |
| Record: AltGr, held Ctrl/Shift/Alt, one of them alone | `KeyRecordingTests` (Tracker_AltGr..., Tracker_HeldModifiers...) |
| Record: left and right button and the wheel only over the field, side buttons anywhere | `KeyRecordingTests` (Record_ClicksAndTheWheel...) |
| Record: focus lost while a key is held, key down before, typing in a text field | `KeyRecordingTests` (Tracker_AKeyHeldWhileTheFocusLeaves..., Tracker_KeysFromBefore..., Record_KeysAreOffUntilTicked...) |
| Record: the bind, also as one more input | `KeyRecordingTests` (Record_BindsTheKeyWithTheKeysHeld...) |
| Pick by hand | `JourneyFindingsTests`, `KeyboardViewTests` (AFreeKeyIsBound...) |
| Layout page: keyboard and mouse view, the games' own keys, search | `KeyboardViewTests`, `KeyboardBoardTests` |
| Setup wizard | `SetupPlannerKeypadTests` (the keyboard only with a role the user gives it) |
| Save and load, JSON export and import, profile merge | `keyboardmouse_profile` |
| Old spellings of keys | `keyspelling`, `keyboardnames` |
| Import of `.jp` files (DCS) | `dcskeyboard` |
| Import again: names and held keys | `keyboardmouse_profile`, round trip above |
| Watcher (changes made in the game) | `keyboardmouse_profile`, `sync` |
| Backups, undo export | `keyboardmouse_profile`, `dcskeyboard` |
| Undo, redo, history | `keyboardmouse_profile` |
| Check: the same key or mouse button twice | `keyboardmouse_profile`, `keyspelling` |
| Replace, exchange and remove a device | `keyboardmouse_profile` |
| Several inputs for one relation | `keyboardmouse_profile`, `KeyboardViewTests` (AKeyJoinsARelation...) |
| Auto Assign and Expand use no key and move none | `keyboardmouse_profile` |
| Cheat sheets and kneeboard pages | `KeyboardSheetEngineTests` |
| Search by key in the lists | `keyboardmouse_profile`, `KeyboardViewTests` |
| HUD and overlay | `keyboardmouse_profile` (the list of binds). A pressed key is not shown: JoyPro reads no keys while a game runs. |
| Virtual joystick | `keyboardmouse_profile` (takes no key), `VirtualFunctionRuntimeTests` (macro keys only when switched on) |
| Joystick Gremlin import | `GremlinImportTests` |
| VoiceAttack: write, read back, record a key | `voicecommands`, `VoiceCommandsTests` |
| OpenKneeboard: its keyboard and mouse entries stay | `keyboardmouse_3`, `openkneeboard` |

## Sum

38 games with 12 columns: 304 of 456 cells tested, 152 not possible in the game (reasons above), 0 open.
26 other functions: all tested.

Not covered by a test, because it needs the real thing: the raw input of a real keyboard with AltGr, and whether a running
game reads the written keys as expected.
