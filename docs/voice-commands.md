# Voice commands (VoiceAttack)

VoiceAttack listens to the user and presses keys. JoyPro makes the commands from the relations of a profile, writes them
into a file VoiceAttack can import (`.vap`), and reads VoiceAttack's commands back to compare. JoyPro never writes into
VoiceAttack's own data and never starts it.

Page **Voice commands** (in the bar when VoiceAttack is installed, also reachable from Settings > Devices > **Voice
commands...**). CLI: `engine voice ...`.

Code: `engine/VoiceAttack/` (`EngineVoice.cs` list, export, compare; `EngineVoiceCli.cs`; `VoicePhrases.cs`;
`VoiceKeys.cs` key names, Windows key codes, keys of the games, free keys; `VoiceAttackContents.cs` reader;
`VoiceAttackProfileWriter.cs`), `engine/VoiceAttackFile.cs` (database and packed files), GUI
`ViewModels/MainWindowViewModel.VoiceCommands.cs`, `Views/VoiceCommandsView.axaml`, `Services/VoiceAttackInstall.cs`.

## The way there

1. Tick actions. JoyPro proposes a phrase and a key; both can be changed. Several phrases: `gear down; wheels down`.
   VoiceAttack's own forms work too: `[open;] fire`, `flight [1..4]`. A phrase belongs to one command only.
2. Save, then **Make the file for VoiceAttack**. One file per game and aircraft (or "all aircraft together").
3. In VoiceAttack: Edit Profile > **Import Commands** (bottom left) > choose the file > Import > **Done**.
4. When keys were added to the profile: export the profile to the game too.

The trial of VoiceAttack has one profile with 20 commands. Import Commands is there; Import Profile and Export Profile
need the registered version.

## The key

A voice command can only press keys. JoyPro looks for one in this order:

1. the keyboard bind of the relation in the profile,
2. the key the game has for the action now (`VoiceGameKeys` on `GameKeyLists`, the same list as the
   keyboard on the Layout page: DCS defaults plus the user's changes, and the games whose settings JoyPro reads),
3. a free key: with Right Ctrl, Right Shift, both, or two left-hand modifiers; never Right Alt (it is AltGr on many
   keyboards) and never a key the profile or the game has.

The page's "Record" button takes the key by pressing it, with Ctrl, Shift or Alt.

A free key becomes a keyboard bind of the relation only when the user says so (saving on the page, which names it;
`--add-key`, `--add-keys`). The joystick bind stays. Such a key is marked as added for the voice command:
`voice remove --remove-key` takes only those away. A game that keeps one input per action is named, and nothing is added
there. When the keys of a game cannot be read, the page says to look in the game.

### Why not a virtual joystick button?

| | Key press | vJoy button by VoiceAttack | JoyPro's command line from VoiceAttack |
|---|---|---|---|
| Needs | nothing | vJoy, and a vJoy device no other program feeds | JoyPro's virtual functions running |
| Works beside JoyPro's virtual joystick | yes | only on another vJoy device: a vJoy device has one feeder at a time | yes |
| Delay | none | none | a program start per command |
| VoiceAttack | imported as is | experimental action, separate press and release; its name in the file is not known, so JoyPro cannot write it | blocked when "Block potentially harmful profile actions" is on |

So JoyPro uses keys. For a game that takes no keyboard, a vJoy button set up by hand in VoiceAttack is the way.

## Compare with VoiceAttack

`voice read` (page: **Compare with VoiceAttack**) reads VoiceAttack's own data (read only, also while it runs) or a file: an
exported profile, compact or XML, or a copy of `VoiceAttack.dat`. Each command JoyPro wrote carries a mark at the end of its
description, `[JoyPro:<id>]`, and the same Id. The profile keeps what was last written (`Sent`), so three states are
compared:

| Found | Shown as | Taking it over |
|---|---|---|
| Phrase, key, hold time, button changed in VoiceAttack | change | puts it into the profile |
| Changed in both | change with a note | VoiceAttack's version wins |
| Changed only in JoyPro | "make a new file" | nothing to take |
| Command gone | change | removes the voice command here; the key stays |
| More steps than one key press | change | JoyPro leaves the command out of its files from then on |
| A command of the user whose key belongs to a relation | proposal | JoyPro takes it into the profile |
| Any other command | not shown, never touched | |

Plain changes are ticked, deleted commands and the user's own ones are not; nothing happens before **Take over**. Commands with a mark from another profile are counted and left alone. When a phrase
changed, VoiceAttack's import may keep the old command beside the new one; the compare then names the old one.

## Buttons

A voice command can also start with a joystick button. JoyPro reserves the button for VoiceAttack
([reserved inputs](reserved-inputs.md)), so nothing else is put on it. VoiceAttack knows joysticks by a number; the
number of a device comes from VoiceAttack's settings on this PC, or the user chooses it once.

`voice move-button` (page: **Another button for a VoiceAttack command**) works for every VoiceAttack command, also ones
JoyPro did not make: it writes `<VoiceAttack profile> - moved button.vap` with the changed commands only, moves the reservation of the new
button, and keeps the old one reserved until the user removes it (VoiceAttack listens to it until the import). Hats and
combinations are not moved.

## In the profile

`VoiceCommands` in the `.pr0file`: one line of JSON per command (game, aircraft, relation, phrase, key, hold, button, Id,
`Added`, `Sent`). Older versions ignore it. Renaming a relation, `devices replace` and auto-remap take it along; undo and
profile history include it.

## File format

Not documented by VoiceAttack. Worked out from its manual (`VoiceAttackHelpV2.pdf`), the sample profiles it
installs (`Plugin Samples`), and public files and generators on GitHub, which were only parsed: whartsell/Target-Profiles,
Penecruz/VAICOM-Community, preginald/iRacingUIVoiceAttack, cevaris/flight-sim-controls,
alisonjenkins/voiceattack-forza-horizon-4, Fondazione-ASPHI/Nose-Drive, Sokren/sc-telemetry-deck,
marcinromanowskilublin/VoiceLoop, TKristof09/Galactapedia-parser, RISCfuture/VoiceRecognitionProfileGenerator,
xilonoide/knobster-voice, Viper-Dude/EliteMining. Nothing of them is in this repository.

- **XML** ("Profile Expanded as XML"): root `Profile`, `Commands/Command`, `ActionSequence/CommandAction`. It is read by
  .NET's XML serializer: an element out of order is ignored without a word. JoyPro writes the field order of 2.1.8.
- `Command`: `Id`, `CommandString` (phrases with `;`), `Description`, `Category`, `Enabled`, `UseSpokenPhrase`,
  `UseJoystick`, `joystickNumber` (from 1), `joystickButton` (from 0; 128 to 131 are hat directions, order unknown),
  `joystickNumber2`, `joystickButton2`.
- `CommandAction`: `ActionType` `PressKey`, `Duration` in seconds, `KeyCodes/unsignedShort` = Windows virtual key codes,
  modifiers first (160 to 165 are the left and right ones).
- **Compact** (the default export): raw deflate of the same ZeroFormatter object the database keeps per profile. Command
  fields: 0 Id, 1 phrase, 2 actions, 3 async, 4 enabled, 6 description, 7 category, 15 spoken phrase on, 24 button on,
  25 to 28 joystick and button pairs, 29 on release. Action fields: 0 Id, 1 type (0 press key, 2 pause, 3 launch, 8 key
  down, 9 key up, 12 mouse, 13 say), 2 duration, 3 delay, 4 keys, 5 context.

Files are untrusted: no DTD, no entities, no external addresses, limits on size, nesting and counts, every offset
checked. A file that does not fit ends in one plain sentence. JoyPro refuses to write into VoiceAttack's folders and
writes only files ending in `.vap`.

## CLI

    engine voice list [--game <game>] [--plane <aircraft>|*]
    engine voice suggest --game <game> [--plane <aircraft>] [--relation <relation>]...
    engine voice add --game <game> [--plane <aircraft>] (--relation <relation>... | --all | --from <rows.json>) [--add-keys]
    engine voice set <relation> --game <game> [--plane <aircraft>] [--phrase <text>] [--key <keys>|auto] [--add-key]
        [--hold <seconds>] [--button <device>§<input> | --no-button] [--from-joypro]
    engine voice remove (<relation>... | --all) [--game <game>] [--plane <aircraft>|*] [--remove-key]
    engine voice export [--game <game>] [--plane <aircraft>|*] [--file <file.vap>] [--changed] [--joystick <n>=<device>]...
    engine voice read [--file <file>] [--game <game>] [--plane <aircraft>|*] [--va-profile <name>] [--take <change>]... [--take-all]
    engine voice move-button --from <device>§<input> --to <device>§<input> [--file <file>] [--folder <folder>]

## To check by hand

VoiceAttack itself is never started by a test. These points are open until somebody tried them:

1. Trial: Edit Profile > Import Commands > JoyPro's file. Phrases, category, key and hold time are right; Done.
2. In JoyPro **Compare with VoiceAttack**: no differences (the mark survives the import).
3. Change a phrase and a key in VoiceAttack, Done, compare: exactly these two changes are shown.
4. Make the file again after changing a phrase in JoyPro, import: is the old command still there?
5. A command with a joystick button: number and button in VoiceAttack are the ones in JoyPro.
6. In a game: a key with Right Ctrl, and Y or Z on a German keyboard, reach the action.
7. Registered: Import Profile (Alt+I) takes the same file; Export Profile, compact and XML, both read back in JoyPro.

## Tests

Smoke part `engine\tests\smoke\voicecommands.ps1` (files built by the test, also damaged, huge, with entities);
`VoiceCommandsTests` (view model with the real engine, the page in English and German;
`JOYPRO_VOICE_RENDER_OUT=<folder>` writes the pictures, light and dark).
