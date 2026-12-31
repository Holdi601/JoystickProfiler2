# Reserved inputs (buttons other programs listen to)

Programs such as OpenKneeboard or VoiceAttack read the game controllers themselves, all the time, whatever the game
does. JoyPro cannot see that. The user marks such an input as reserved for the program; from then on JoyPro puts nothing
on it by itself, and the check warns when the profile uses it.

Code: `engine/EngineReservedInputs.cs` (list, CLI, uses), `engine/SetupWizard/SetupReserved.cs` (texts and names shared
with the plan), GUI: `Services/ReservedInputs.cs`, `ViewModels/MainWindowViewModel.Reserved.cs`,
`Views/Controls/ReserveInputPanel.axaml` (Layout page, visual bind panel), `Views/Controls/ReservedInputsPanel.axaml`
(Settings > Devices). Reading the other program's file: `engine/EngineReservedImport.cs`, `engine/VoiceAttackFile.cs`,
`ViewModels/MainWindowViewModel.ReservedImport.cs`, `Views/Controls/ReservedImportPanel.axaml`. Virtual joystick:
`engine/VJoy/VJoyReserved.cs`.

## The list

`<data>\reserved-inputs.json` (`<data>` = `Documents\JoyPro2`, or `JOYPRO_DATA_DIR`). It belongs to the PC, not to a
profile:

```json
{ "Version": 1, "Reserved": [ { "Device": "VKB Gladiator {GUID}", "Input": "JOY_BTN17", "Program": "OpenKneeboard",
  "Action": "Next page", "Forward": false, "FromFile": true } ], "VoiceAttackJoysticks": { "1": "VKB Gladiator {GUID}" } }
```

- `Device`: the device's name as profiles have it ("Name {instance GUID}"). `Input`: the profile's input name
  (`JOY_BTN17`, `JOY_BTN_POV1_U`, `JOY_X`). `Program`: free text; "Other program" when none was named.
  `Action`: what the program does with it, empty when not known. `Forward`: the virtual joystick passes the input on all
  the same (below). `FromFile`: JoyPro read the entry from OpenKneeboard's own file; false for entries made by hand.
- `VoiceAttackJoysticks`: the device the user chose for a joystick number of VoiceAttack.
- One entry per input. Written in one step (temporary file, then replace) under a mutex, so two JoyPro processes do not
  lose each other's entries. A missing file is an empty list. A damaged file is an empty list with a warning; the next
  change keeps a copy (`reserved-inputs.json.damaged-<time>`) before it writes a new one.
- The other program reacts to the physical button, whatever JoyPro modifier is held. So an input is reserved with every
  modifier, and it is not chosen as a modifier or mode switch either.
- Removing a device from a profile keeps its reservations.
- OpenKneeboard's buttons need no entry by hand (`engine/Games/OpenKneeboardReserved.cs`): the binds the loaded profile has for
  it count at once. After an import or export of its own file they are also on the list, so they count in every profile. An
  export that takes a button out of OpenKneeboard takes its entry off the list. An import does the same for `FromFile` entries
  the file no longer has, on connected controllers it read. A relation with an OpenKneeboard action is no warning on such a
  button. The CLI list and the app show them (`FromProfile`, `Owners` = those relations; `binds list` answers them as
  `ReservedByProfile`) with "Open the OpenKneeboard bind" instead of Remove, which would do nothing there.
- The app reads the list again with the profile's binds, after every export or import and after each change.

## Read from the other program

**Read from OpenKneeboard** and **Read from VoiceAttack** (Settings > Devices), `devices reserve import`: JoyPro opens the
program's own file for reading, also while the program runs, and never writes it. The result is a list to tick. Nothing is
reserved before the user confirms. Entries that are on the list already say so; a device that is neither connected nor in
the profile is listed with the reason and cannot be ticked. Reading again only proposes: a button given up in the other
program stays reserved until the user removes it, or imports OpenKneeboard's binds (above).

- **OpenKneeboard**: `DirectInput.json` of the profile the program uses
  ([OpenKneeboard](games/openkneeboard.md)), read by the same code as the import of its binds. The file names the devices by
  instance GUID. Each button of a combination is proposed on its own.
- **VoiceAttack**: `%APPDATA%\VoiceAttack2\VoiceAttack.dat`, a LiteDB 5 database with one packed document per profile. The
  layout is not documented; it was worked out from files written by version 2.2 (field list in `VoiceAttackFile.cs`).
  Joysticks count from 1, buttons in the file from 0. Only shortcuts that are switched on count; one or two buttons, on
  press or release. A shortcut that is no plain button (a hat) is counted and left out, and the result says how many.
- The file has joystick numbers, not devices. `user.config` of VoiceAttack (`%LOCALAPPDATA%\VoiceAttack.com`) gives
  number, GUID and name; it is used only for this PC's own `VoiceAttack.dat`. For a number without an entry the user
  picks the device, and JoyPro remembers it.
- Every length and offset is checked against the file. Files over 512 MB, unpacked profiles over 256 MB, damaged files and
  other layouts end in one plain sentence: JoyPro cannot read this file, the buttons can be reserved by hand.
- Voice commands JoyPro made, and moving a button of any VoiceAttack command: [voice commands](voice-commands.md).

## The virtual joystick

The other programs hear the physical devices and the vJoy devices alike ([virtual joystick](virtual-joystick.md)):

- **New slots and function outputs**: a vJoy input that is reserved, or that OpenKneeboard or VoiceAttack uses at this
  moment (their files are read; nothing has to be on the list), is not given to a new slot or an automatic output. The
  next free one is taken. When none is left, the mapping says so and stops there.
- **An existing slot or output** on such an input is never moved. The page, `vjoy status` and the check name both users.
- **A reserved physical input is not passed on**: neither as a slot nor to the Xbox pad nor as a function's input. Otherwise
  the game would react to the button too. Only the reserved direction of a hat is left out (`skip` in the forwarder's
  table). The page lists what is left out, with **Pass it on all the same** per input (`Forward`; CLI `--forward on`).
- **HidHide**: with a list of programs that lose the hidden devices, other programs are not affected. When HidHide is set
  up the other way round (only listed programs see them), JoyPro names the programs that would lose their buttons.
  It does not put them on HidHide's list.
- **Replace a device by the virtual joystick**: the reservations stay on the real device, unless the user says otherwise.

Not checked: the controls of the virtual Xbox pad itself (`XB_A` ...) against other programs.

## Who leaves them free

| Path | How |
|---|---|
| Auto Assign, also for gamepads (`EngineAutoAssign*.cs`) | reserved inputs are no candidates, no new modifier and no mode switch; a control with a reserved position is no mode switch |
| Setup wizard, setup of one aircraft (`SetupPlanner*.cs`) | they are not in `SetupRequest.Inputs`, only in `ReservedInputs` (so existing binds on them still count as used) |
| Expand relations and grips to new aircraft | the plan's slots as above; an existing bind that would land on a reserved input is said |
| Virtual gamepad setup (`XboxPadAutoSetup.cs`) | a hat with a reserved direction is no free hat |
| Suggested additions from usage (`EngineUsage.cs`) | left out of the free inputs |
| Virtual joystick: slots, function outputs (`VJoyMapping.cs`, `EngineVJoyFunctions.cs`) | vJoy inputs other programs use are skipped |
| Replace device | a reserved input of the new device is no target of the layout match |

The plan says once what it left free ("Left free for other programs: ..."). Without a reservation every plan is the same
as before (smoke part `reservedinputs`, checked byte for byte).

What the user does by hand is never blocked: recording, picking, moving, `binds set`. The place that shows "already
used" shows a short note there. Existing binds are never changed because of a reservation.

## The check

`profile validate` lists "Reserved Inputs", `relations duplicates` has `ReservedInputs`; the Check shows a card per input
that a bind or a modifier uses (section "Reserved for another program", a warning). **Ignore** hides it like the other
warnings (`KeptDuplicates`, key `reserved|device§input`); it comes back when something else lands on the input.

## Replace a device

`devices replace` and `devices exchange` move the reservations with the inputs. The automatic remap (`devices auto-remap`,
also when a profile opens) only changes the profile, never the list: the reservations of a device with a new ID are found by
its name, and a warning says so when the name is another one. The steps say which button to choose in the other program too;
when the profile has OpenKneeboard's bind, they say to export instead. An input without a match keeps its reservation on the
old device, and the steps say so. `--reserved move|keep` (the check box in the window) decides; without it they move, except to a vJoy
device: there they stay, because the other program still listens to the real one. Undo takes the binds back, not a moved reservation (the list is not part of the profile).

## CLI

    engine devices reserve [list] [--device <device>]
    engine devices reserve set <device> <input> [--program <name>] [--action <text>] [--forward on|off]
    engine devices reserve import openkneeboard|voiceattack [--file <path>] [--joystick <n>=<device>]...
        [--take <device>§<input>]... [--take-all]
    engine devices reserve remove <device> (<input> | --all)

## Tests

Smoke parts `engine\tests\smoke\reservedinputs.ps1` and `reservedimport.ps1` (reading, virtual joystick, on files built by
the test); `ReservedInputsTests` (view model, real engine, pages;
`JOYPRO_RESERVED_RENDER_OUT=<folder>` writes the pictures, light and dark).
