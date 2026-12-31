# Setup wizard

The Setup wizard sets up your controls for the games you watch in one go. It looks at your connected devices, gives
each one a role, makes relations for the important functions of your games' aircraft, binds them to your devices and
shows you how it did it. You review everything before your profile changes. It runs without AI: the same choices always
give the same plan.

- GUI: the Start page's auto setup card (below), Start page > `Your games` > **Set up my devices automatically...**, or Binds >
  **Set up my devices automatically...** (a big button while relations are unbound or the profile is empty, always in
  the Binds page's **More** menu). User guide:
  [GUI wiki](../gui/docs/GUI_USER_WIKI.md#setup-wizard).
- CLI: `engine setup devices | aircraft | plan | apply | render` (below; [CLI wiki](../engine/docs/ENGINE_CLI_WIKI.md)).
- Code: `engine/SetupWizard/*.cs` (the planner, plain C# 7.3, compiled into the engine and linked into the GUI),
  `engine/EngineSetupWizard.cs` (devices, catalogs, profile, apply, sheets, the CLI),
  `gui/JoyPro.Gui/ViewModels/SetupWizardViewModel.cs`, `gui/JoyPro.Gui/Views/SetupWizardWindow.axaml`.

![Devices and roles](ui/setup-wizard-2-devices.png)

## Start page

Once the installed games are known, JoyPro reads per game whether the user already has binds there
(`engine setup games`, [CLI wiki](../engine/docs/ENGINE_CLI_WIKI.md); the game's control files are only read, keyboard
and mouse binds do not count). The Start page's auto setup card then says:

- **Set up your devices for X, Y, Z**: the games where nothing is assigned yet (no binds of their own in the game and none
  in the profile). **Set it all up for me** (the blue button) runs it by itself; **Set up step by step...** opens the wizard with exactly these games ticked.
- **Your own binds in A stay**: games with binds of the user's own in the game. **Import, then fill the gaps** starts the
  import of that game; its result offers **Now fill the gaps...**, which opens the wizard for that game. The plan keeps
  every bind the profile has ("Your profile first"), so only free controls get functions.
- **Already in your profile: B**: **Fill the gaps...** opens the wizard for these games.
- **Where is what?** opens the layout window (below).

The look must never be noticed (`MainWindowViewModel.AutoSetupStart.cs`): it starts only while the Start page shows and
once the app has had no engine call for a moment, runs in an engine process of its own in Windows' background mode (not
in the queue of the app's engine calls, no busy state, the engine server keeps running), and stops when the Start page is
left. Its answer is kept until the installed games, the profile (its file or its lists), the connected devices change,
or an import, an export (Refresh), the wizard's Apply or a game's changed control files (game watcher) throw it away.
`--status-only` leaves the control files of a game the profile already has binds for unread (their status is "profile"
either way; DCS reads every aircraft's files), and the connected devices are read once per run instead of once per game.
The quick path asks at once, at normal priority.

## Quick path

For someone who just wants binds: **Done, and set everything up for me** at the end of the first start's game setup
(`GameSetupWindow`), or **Set it all up for me** on the Start page's card. JoyPro asks which games have nothing
assigned (`setup games`; else the games already in the profile), opens the wizard with them ticked and runs every step by
itself with the defaults: detected devices with their proposed roles, every aircraft equal, no modifier wanted, your last
choice of **Where should functions go?** (the middle, 50 %, at first), phase layers automatic (`SetupWizardViewModel.RunQuickAsync`). It stops at the review with a box in plain words
(`QuickSummary`, no JoyPro terms): which devices, which games, how many functions are on the controls, and every device
JoyPro does not know by its exact model ("It is set up like a usual joystick: moving it steers, button 1 fires, the first
hat trims" / "like a usual throttle: its first lever is the throttle"). The buttons say **Use these buttons** (Apply) and
**Write to my game**, which exports exactly these games right away (`MainWindowViewModel.QuickExportAsync`: the Export
page with only them ticked; the usual questions before a first export still come).

A device not in `DB/Devices` (neither its USB id nor its HID product name, exactly or as part of the name) gets a generic
layout from what Windows reports (`EngineDeviceKb.GenericModel`): its kind from the name (stick, throttle, pedals,
collective, panel; "URSA MINOR", "fighter" and "sidestick" count as sticks) or its capabilities, stick X / Y = roll /
pitch, Z = twist when there is no RZ, button 1 = trigger, hat 1 = trim hat; a throttle's lever is Z, else its first other
axis (levers on RX / RY). `SetupRoles.Rules` adds the plain line for each such device.

The named test of this path: IL-2 Great Battles only, a WinWing URSA MINOR stick and throttle
([auto-setup-eval.md](auto-setup-eval.md#novice-case) and `QuickSetupPersonaTests`).

## Layout window

**Where is what?** (Start page card, Layout page, the wizard's review, the tray menu): a window of its own, not owned by
the main window, so it can stay on a second monitor. Pick a game and an aircraft; every device of the setup shows with
JoyPro's drawing and its tables and lines (the Layout page's callout sheets, `CalloutSheetCanvas`) and the function on
each control. **Device** shows all devices or one alone (bigger, readable from a distance).

- Source: before Apply the wizard's plan, else the profile's binds on the connected devices (`engine setup preview
  --plan | --from-profile --live-data`: per device its drawing, callout sheet and row texts).
- **Light up what I press** (on by default): a pressed button, a moved axis or hat lights its row and line up and its
  function is named in big letters at the top. The window reads the devices itself (`IJoystickCaptureService.MonitorAsync`)
  only while it is shown and not minimized; after 1.5 s without input it reads them every 250 ms instead of every 15 ms.
- **Follow the game** (off by default): DCS's hook (UDP 1992, one listener shared with the HUD) names the aircraft; every
  10 s the running game is looked up like the HUD does. Without that the manual choice stays.
- Kept in `ui-settings.json` (`layoutWindow`): game, aircraft, device, both options, position, size, maximized, the
  monitor, and whether it was open when JoyPro closed (then it opens again with the next start; a monitor that is gone
  puts it on the main window's monitor).
- The tray's **Where is what?** starts JoyPro with `--layout-window` (a running JoyPro gets it like a review key).

## The five steps

1. **Games.** The games ticked for watching on the Start page (`Watch for changes`, `watchedGames` in
   ui-settings.json) are ticked. Change them here for this setup; the watching itself stays as it is. A ticked game with
   binds of the user's own ("DCS World already has 57 binds of yours") asks: keep them (imported before the plan, the
   plan fills the gaps), ignore the game, or JoyPro's own layout. DCS keeps binds per aircraft: `engine setup games`
   gives `GameBindsByAircraft` (stick binds per aircraft folder), the wizard folds seats into their aircraft
   (`AircraftGrouping`) and *Change it per aircraft* (closed) lets each aircraft override the game's answer. Keep =
   `engine dcs import --plane <folders>` of only those aircraft; ignore = the aircraft's keys are left out of
   `--only-aircraft` and the write unticks it (and does not clean all aircraft); JoyPro's layout = planned fresh.
2. **Devices and roles.** JoyPro recognises your devices with the device catalog (model, kind, hand, grip; see
   [device-reference.md](device-reference.md#1-identification)) and proposes a role for each one. Change a role in its
   list; pick the grip of a base that takes several grips. Each row shows the device's picture (the user's own, the
   original, else JoyPro's drawing: the same as everywhere). The box on the right says in words what the plan will do.
3. **Priorities.**
   - *What do you fly?*: a tree of the chosen games, their aircraft and the aircraft's seats ([seats](#seats)), with a
     search and `Open all` / `Close all`. It opens closed (DCS alone has 60+ aircraft); a game with a single aircraft
     or seat ticked opens the way to it. A tick puts a
     game, an aircraft or one seat into the priority list as its next row; what is ticked first counts most. A game or
     an aircraft ticked as a whole keeps the rows its children already have (F-16C at priority 1, Mi-24P pilot at
     priority 2, "DCS World (all aircraft)" at priority 3 = the rest of DCS); unticking one seat inside a ticked game
     leaves only that seat out. A half-ticked game or aircraft ticks all of it on a click. Each entry shows its
     priority ("Priority 2", "Priority 1, 3" when its seats differ).
   - *Priority*: the rows. Rows can be dragged up and down, entries can be dragged onto a row; `Up`, `Down`,
     `Equal with above`, `Own row`, `Remove` do the same with buttons. Entries in one row count the same; what is not
     ticked counts least. `engine setup plan --priorities` gets the seats' keys (never the AI menu).
   - *Modifiers*: none, 1, 2, 3 or 4, and `As few as possible`.
   - *Mode switch (phase layers)*: Automatic, Always or Off ([auto-assign.md](auto-assign.md#phase-layers)).
   - *Where should functions go?*: a slider from *Same button for the same job in every aircraft* (0 %) to *Where the
     real aircraft has it* (100 %); internally and on the command line it is the realism (`--placement`, old name
     `--realism`). The choice is kept in the settings and used by every later setup (also the quick setup and the Start
     page, which use it without asking; the default is the middle, 50 %).

   - *Do you use head tracking or VR?* ([below](#head-tracking)): shown when a chosen game is a flight sim that supports
     it.

   The choices of this step are kept in the settings, and the next wizard starts with them.
4. **Plan.** JoyPro makes the plan (`engine setup plan`). The page shows:
   - *How much of each game is covered*: a tree of **every** chosen game -> aircraft -> seats with the important
     functions (flight controls, weapons, countermeasures, sensors used often) and all functions covered in %; a game,
     an aircraft with seats and "Other aircraft" add up their seats. The priority list comes first; in a big game the
     aircraft not listed sit in "Other aircraft" (closed). A chosen game the plan has nothing for (its command list is
     not on this PC yet: it is read from the installed game) is listed with "nothing laid out" and why; the engine says
     it too (`<game>: nothing laid out - ...`).
   - *Cover more*: what 0, 1, 2 and 3 modifiers would cover of the priority list (`engine setup coverage --plan
     <plan.json> --modifiers 0,1,2,3 --json`; an engine without it: `Compare` makes the plan once per number).
     `Use this` makes the plan again with the number the shown plan used (`PlanWith`; as many as help, at most that
     many: `--use-all-modifiers` never adds a modifier beyond `--modifiers`), so the numbers shown are what the plan then
     gives and more modifiers never show less. The plan you have is the row of the modifiers it really uses (a plan that
     asked for none but needed two is the "2 modifiers" row); the comparison stays on the page while it is measured again.
   - *Cover more* says plainly when more modifiers add less than 2 points of the important functions ("Your devices
     already fit almost everything; modifiers add little." from 95 %, else "More modifiers would add little here.").
   - *One button or several per function?*: every function a game offers in several forms (toggle, next / previous,
     one button per position or mode). Automatic (one button when the buttons run short, one per position when there
     is room, never both), One button (toggle or next), Several buttons (one per position); for every such function and,
     under *Per function* (closed), for each family of `DB/Functions/function-variants.json` on its own (`--action-style`,
     `--action-style-for gear=toggle,...`; only a choice other than Automatic is passed). Kept in the settings.
   - *How JoyPro did it*: the plan's "One way per function; <function>; <form>; <reason>" notes as one plain sentence
     per function, its forms together ("Speed brake: separate buttons for each way where the aircraft has them, else one
     toggle button, because your devices have room for it (148 buttons for 71 functions)."; the GUI formats them, the
     engine's note stays as it is). Only what helps to decide, by game and aircraft (a tree): what did not fit per aircraft of
     the priority list and what to do about it (a button in the review, or a modifier), the countermeasures, looking
     around, the throttle, the devices' rules. Left out: counts, internal sources (function map, cockpit database),
     the placement percentage, "no pitch / roll" for a seat that flies nothing (an operator, a gunner, the AI menu).
   - *Modifiers created* and *Pictures of your devices* ([pictures](#pictures)).
5. **Review.** Per device JoyPro's drawing with a numbered mark on every control group that has a function, and the
   list of the device's inputs carrying the same numbers, in the order of the marks (`engine setup render --spots`;
   the marks are drawn by the app at a fixed 13 px, so they stay readable at 1280 x 800; the full sheet with its tables
   opens with **Open the sheet**), for one aircraft or all of them. The aircraft are picked in a tree
   (game -> aircraft -> seats; an aircraft with seats picks its pilot's seat). *All aircraft* lists the relation names;
   one aircraft lists at each input the game's own name of the command and what it does (plan JSON `GameTitle`,
   `GameDescription`; without them the function's name). The first device shown is the one that holds most of the
   shown aircraft. Above the drawing: the device's original picture ([pictures](#pictures)). Select a function
   to move it to a free input, swap it with another one or take it out of the plan; select a function under `Not
   placed` to put it on a free input. `Apply to my profile` writes the relations, binds and modifiers in one step: one
   version in the profile history named "Setup wizard: N relations, M binds" (Undo takes all of it back). `Export to my
   games` opens the Export page.

## Seats

An aircraft with several seats is one aircraft with its seats as children, in every list of the app that shows games
and aircraft (the wizard's priorities, the plan's coverage, "How JoyPro did it", the review's and the layout window's
aircraft, the filters of the Relations and Binds pages, the import's and the DCS refresh's aircraft, the Layout page's
aircraft): Mi-24P (pilot, operator, aiming station, gunner), AH-64D (PLT, CPG), F-15E and F-4E (pilot, WSO), F-14
(pilot, RIO), OH-58D, SA342, the door gunners, the C-130J loadmaster. Menus that are no seat (the AI menus, the C-130J's
interface layer) are never shown as an aircraft: their binds stay, a filter or a pick of the aircraft takes them along.
One implementation: `engine/SetupWizard/AircraftGrouping.cs` (engine: `setup aircraft` lists `Parent`, `SeatName`,
`PseudoSeat` and `Groups`), the GUI reads it through `Models/SeatGroups.cs`; the trees are `Views/Controls/GameTreeView`
and `GameTreePicker` (`Models/GameTreeItems.cs`, `Models/SelectableTagTree.cs`).

## Pictures

The plan page (*Pictures of your devices*) and the review (above the drawing) offer, per device, **Download the
original picture**: the maker's photo of exactly this model from the device catalog (`DB\Devices`, `DB\DevicePhotos`;
never a picture of a look-alike model), with the progress and a result in plain words. The click is the yes for that
model's photos (Settings > Privacy keeps the answer); `Download all pictures` takes every device that has none yet. A
picture downloaded before shows at once. The review then switches between *JoyPro's drawing with the functions* and
*Original picture*; `Open the picture` shows it full size. Where JoyPro knows no photo of the exact model (or the
download fails), the drawing stays and the row says so.

## Roles

| Role | Proposed for | Used by |
|---|---|---|
| `main-stick` | the right-hand stick (or HOTAS, yoke) the profile uses most, else the best known one | the right hand in every aircraft |
| `heli-stick` | never proposed; choose it for a second stick (e.g. a force feedback base) | the right hand in helicopters |
| `left-stick` | a left-hand stick (catalog hand, or "L-" / "LEFT" in its name) | the left hand in space sims; the throttle side when there is no throttle |
| `throttle` | a throttle or quadrant | the left hand in aircraft (and in helicopters without a collective) |
| `collective` | a collective | the left hand in helicopters |
| `pedals` | rudder pedals | yaw / rudder and toe brakes |
| `panel` | panels, button boxes, DIY boards, unknown devices | system switches where their type and label fit |
| `keypad-panel` (UFC / keypad panel) | a panel whose keys are a keypad (ten digit labels or keypad positions; WinWing UFC / ICP, MCDU) | only the cockpit keypads' keys: digits on digits, ENTER, CLEAR ([Keypads](#keypads-and-display-keys)) |
| `mfd-panel` (MFD bezel panel) | MFDs (Cougar MFD, WinWing MFD) | only the displays' keys (OSB) and rockers |
| `numpad` (Numpad for cockpit keypads) | never proposed; `--role Keyboard=numpad` | the keyboard's number block for the cockpit keypads (DCS) |
| `cockpit-keyboard` (Keyboard for cockpit keyboards) | never proposed; `--role Keyboard=cockpit-keyboard` | the number block plus A-Z and the space bar, the letters with `--keyboard-modifier` (DCS) |
| `keyboard-joystick` | Wooting and other keyboards with a joystick mode | nothing: an extra, kept for your keyboard binds |
| `virtual` | vJoy, ViGEm | nothing: its binds stay |
| `unused` | a second stick, throttle or pedals of the same hand (one device per hand), wheels, gamepads | nothing |

The hands per aircraft class:

- **Right hand**: the main stick; helicopters use the `heli-stick` when there is one.
- **Left hand**: helicopters the collective, else the throttle; spaceships the left stick, else the throttle;
  aircraft the throttle, else the left stick.
- **Collective present**: the helicopters' collective (ThrottleLeftNonAB / ThrottleRightNonAB, the collective's buttons)
  goes on the collective, the aircraft's throttle on the throttle. Relations are split where the two classes use
  different devices ("[Helicopters]" / "[Fixed wing]").
- **Left stick present**: the spaceships' translation goes on it: X = strafe left/right, Y = forward/back, twist =
  up/down (a mini-stick Y or slider when there is no twist). Its hats and buttons count as the left hand (throttle
  side), never as the main stick (no pitch on the left stick).
- **No left stick**: translation on the throttle's mini-stick and main axis (the knowledge map's positions).
- **Pedals**: rudder / yaw and the toe brakes.
- **Panels**: a function goes on a panel switch whose printed label names it ("LDG GEAR UP", "ANTI SKID ON"); on/off
  pairs (gear up/down, master arm on/off, lights on/off ...) go on both positions of one toggle switch.

## Keypads and display keys

The cockpit keypads (A-10C UFC / CDU, F-16 ICP, F/A-18 UFC, AV-8B UFC, AH-64 KU, F-15E UFC,
Ka-50 PVI, Mirage PCN, CH-47 CDU ...) and the displays' keys are laid out too, not left out:

- A **UFC / keypad panel** takes only keypad functions. Labelled keys keep their label (a WinWing ICP's "1 T-ILS" is key
  1, "ENTR" is ENTER); a button box without key names given that role stands for the keys in order: 1-9, 0, ENTER,
  CLEAR, point, minus, plus.
- An **MFD bezel panel** takes only display keys; a Cougar MFD's OSB positions are its own, an unlabelled box stands for
  the OSBs in order: top 1-5, right 1-5, bottom 1-5, left 1-5 (the first MFD panel is the left display, the second the
  right).
- **Numpad (for cockpit keypads)**: DCS cannot tell keyboards apart, so this role binds the keypads' digits, ENTER
  (Num Enter), CLEAR (Delete), the point and the sign keys to the number block, per aircraft, in DCS's keyboard column -
  only when the user picks it (`--role Keyboard=numpad`). **Keyboard for cockpit keyboards** adds the letters and the
  space bar on the letter keys with the modifier the user chooses (`--keyboard-modifier none|RCtrl|RAlt|LCtrl|LAlt|RShift|LShift`,
  default RCtrl). A keypad panel goes first: the keyboard only takes the keys no panel key fits. The plan says which
  aircraft got their keypads on the keyboard and how they get into DCS: export with "DCS: keep keyboard defaults" off;
  the export keeps every other DCS default key and removes only the defaults on the keys JoyPro binds (the numpad
  views), for those aircraft only, after its backup.
- **Coverage**: the keypad and display commands count in "all functions" (also the ones left out for want of a keypad or
  MFD device), and each aircraft's quality row says how many of them got a key and where (`KeypadPlaced`,
  `KeypadTotal`, `KeypadWhere`: "a keypad panel", "an MFD bezel panel", "your numpad", "your numpad + keyboard").
- `setup check` / the economy gate: kind `keys` flags a keypad key on an input that names another key.

Panel controls (panel sweep 2026-11-28):

- **Knobs and encoders**: the two turns of one knob hold one function - a pair (brighter / dimmer, next / previous,
  + / -) or one direction alone, never two unrelated functions of one aircraft; increase / next / brighter / + / up go on
  clockwise. Economy / check kind `knob`.
- **Guarded switches** (catalog `"guarded": true`, or a label saying "guard" / "cover"): master arm, jettison, eject,
  emergency functions and fuel dump prefer them; other functions take them last.
- **Flaps lever** with positions: position 1 = flaps up, the last = flaps down, a middle one the middle setting (the
  catalog's `panel.lever.flaps.up / mid / down`); further detents stay free while the games have no more flap settings
  in the catalog. **Gear lever**: up / down (`panel.lever.gear.up / down`), a neutral position stays free.
- **Selectors whose positions are functions** (fuel LEFT / BOTH / RIGHT, a magneto switch) and **spring-loaded ends** of a
  toggle (a momentary position next to latched ones) are matched per position by label and by the position's own type
  (latched / momentary); a toggle's centre position is an input of its own (`panel.toggle3.N.center`).
- **Semantic panel axes**: a trim wheel / "ELEVATOR TRIM" axis takes the elevator trim axis, a flaps lever axis the flaps
  axis (where the game has them: Falcon BMS, IL-2, MSFS, X-Plane ...), rudder / aileron trim knobs theirs.
  A nose wheel steering tiller ("TILLER" / "NWS" axis, or an unknown device whose name says tiller) takes the
  steering axis (catalog slot `nosewheel_steering_axis`: MSFS / P3D steering axis, X-Plane nosewheel tiller, DCS
  C-130J nose wheel steering, CH-47F steering control knob); it springs back to the middle, so never a lever or slider.
- Not covered yet (no catalog data or no functions): dual concentric knobs (coarse / fine pairs), push vs pull of a knob,
  more than three flap settings per game; display / LED outputs (lamps, MCDU screens) are out of scope of the layout.

## How the plan is made

Inputs reserved for another program are no places for the plan, with any modifier, and no modifier or mode switch
([reserved inputs](reserved-inputs.md)). The notes say what was left free.

1. **Relations.** One relation per function of the knowledge map (`DB/Functions`: the catalog rows per aircraft and
   game, plus the function map's actions the catalog does not list, as Auto Group uses them) for the chosen games'
   aircraft. Display keys and keypads only when the setup has such a device.
   - **Your profile first**: a command that is already in one of your relations stays there; a relation with a bind on
     a device of this setup keeps it (it occupies its input for its aircraft). An unbound relation of yours is placed
     like a new one. `--replace-existing` lays your bound relations out again (each on its old control when possible).
     A command you switched off stays off.
   - **Where should functions go?** below 50 %: one relation per function for all aircraft (same function, same button everywhere), split
     only where aircraft classes use different devices.
   - **Where should functions go?** from 50 %: aircraft whose real HOTAS has the function elsewhere get their own relation (by the side
     the catalog gives for each aircraft and, with the cockpit database, the exact position). After placing, parts of
     one function that ended on the same input become one relation again; a function in one piece keeps its plain name.
2. **Importance** of a relation = category weight x frequency weight x priority x flight phase weight for the roles of
   its aircraft x time criticality ([auto-assign.md](auto-assign.md#flight-phases)).
   - Category (from the function map's categories, `relations functions`): flight controls 8 (flight, engine axes),
     weapons / countermeasures / HOTAS switches / sensors 4, systems (nav, lights, aircraft systems, engine buttons) 2,
     views and comms 1, display keys 0.5.
   - Frequency (catalog per aircraft): constant 5, frequent 3, occasional 2, rare 1, last 0.1. A row's `occasional`
     (or none) takes the function's own frequency; `last` stays: a control that only joins the shared relations (Fate
     of the Galaxy's S-foils and forward / reverse thrust) and gets an input only when nothing else wants it.
   - Priority: row 1 weighs 1, each row below 0.6 of the one above, unlisted aircraft half of the last row; without a
     list every aircraft weighs 1. A relation counts its highest aircraft plus a little (0.15 each, up to 5) for the
     others. DCS input layers (Default, NS430, voice) count like the average aircraft.
3. **Score** of a relation on an input = importance x (comfort + realism x 4 x real match): the pull to the real position
   grows evenly with the slider. At every position a helicopter's engine levers never share a relation with a jet's
   throttle, a DCS input layer's throttle never with an aircraft's, and a second trigger stage that drops bombs never with
   one that fires the gun.
   - Comfort: the function's position preference (`slot_controls.tsv`, exact position +0.3), its label on a panel
     (+1.5, a different label -0.6, the label's direction +-0.8), reach (grip > base > panel, more for frequent
     functions), a modifier layer (minus, more with `As few as possible`), a latched switch for a non-pair (minus), your
     own previous control (+4).
   - Real match 0..1, weighted by aircraft priority: the cockpit database's position (exact 1, same hat 0.5, same hand
     0.2); without an entry the knowledge map's position on the side this aircraft has the function (0.8 / 0.5 / 0.25).
4. **Constraints.** Axis on axis, button on button. Only the devices the hands reach for the relation's aircraft
   classes. Trigger, weapon release, pinky, detents and flight axes only take functions made for them (or the real
   aircraft's function there with the slider from 50 %). Cockpit panel functions stay off the grips. An input serves several
   relations only when they have no aircraft in common.
5. **Optimizer.** Kept binds first, then your own previous controls, then rounds of on/off pairs on toggle switches,
   hats as groups (TMS, DMS, CMS, trim ...) and single functions by importance: with the slider from 50 % first only real
   positions, then only strong matches (labels, exact positions, the left stick's translation), then everything.
   Then local search: move a function to a better free input, swap two, let an unplaced function take the input of a
   less valuable one that can move elsewhere; passes in a shuffled order with a fixed seed (`--seed`), so the same
   choices give the same plan.

### Modifier budget

- The modifier buttons: your profile's own modifiers first (most used), then the pinky lever / button, the lower index
  button, the throttle's pinky, other grip buttons; on the main stick before the throttle. Layers copy the grip buttons.
- `As few as possible` (`--prefer-fewer`, default): no modifier while the essential functions (flight controls,
  weapons, countermeasures, sensors used constantly or often) of the top priority row fit; up to your number when they
  do not.
- Otherwise (`--use-all-modifiers`) your number of layers is offered; a layer nobody uses is not made.
- **Too few inputs**: when the essential functions of the top aircraft still do not fit and the hands' grip buttons
  are fewer than those functions, JoyPro adds modifiers beyond your choice (up to 2) and says so: "Only 6 free buttons
  on the sticks for the 14 most important functions of F-16C_50: JoyPro added 1 modifier although you asked for none."

### Quality per aircraft

For each aircraft: the importance-weighted average of (score on its input / best score it could get on any input of
the setup); kept binds count 100 %, unplaced functions 0 %. Also placed / total and the essential ones. An essential
counts as placed when the aircraft can do it another way (only the count; placement and the score are unchanged): a
function dropped as redundant (the gear toggle next to gear up and gear down), an axis whose function is placed in
another form (the wheel brake axes next to the "Wheel brakes" button, the second engine's throttle next to IL-2's one
lever), and an axis named N next to two placed buttons named "N: ..." (the trim axis "Elevator trim" next to "Elevator
trim: nose up / down"). The quick path's calm line ("All important buttons are set ...") reads this count.

## One way per function

Many functions can be mapped several ways: the gear as one toggle or as separate up and down buttons, the flaps as a
toggle, up / down or one button per position (up, manoeuvre, down), the speed brake as a toggle or extend / retract, the
master mode or a radar mode as one button per position or a cycle (next / previous). The catalog of these families is
`DB/Functions/function-variants.json` (built by `tools/function_variants.py` from the function map and the slot ids; per
family `toggle`, `separate`, `cycle`, `positions` and a `rank`: gear 1, flaps 2, speed brake 3 ...). Its `aliases` name
slots that are the same function (the A-10C's "TDC Vertical_inv" is its TDC slew up / down, the F-16's inverted toe
brakes are its toe brakes), so all aircraft share one relation and one input. `tools/function_variants.py --audit
<file>` writes the coverage per game (how many catalog commands are in a family, by form, and which aircraft have a
family only as separate or position buttons; the result: [function-variants-audit.md](function-variants-audit.md)).

Before the demands are made (`SetupVariants.Apply`), every aircraft keeps exactly **one** form per family:

- **Input economy** (the default, `--action-style auto`): every input must earn its place. JoyPro counts the momentary
  buttons and hat directions of the devices that bind and the button functions of the busiest top aircraft (used at
  least occasionally, each family once). Short of buttons, a family takes **one** input: its toggle, else its cycle, else
  the up / down pair (one rocker), else its most important position only. Separate buttons (extend / retract, one per
  position) only when there is room after that count, on a switch printed for the function (a take-off panel's LDG
  GEAR) or on a latched two-way switch (both positions of a pair on one switch), families in rank order: the gear never
  loses its place to forms of the flaps or the speed brake.
- `--action-style toggle | separate`: that form wherever the game has it; `--action-style-for gear=separate,flaps=toggle`
  per family (its id, a slot id or a function of the knowledge map).
- A DCS input layer (Default, ground_unit) gives no gear, flaps or speed brake buttons where the plan's aircraft have
  them themselves.
- The count is an estimate: when the finished plan shows a more important function of an aircraft without an input
  that one of its separate buttons could have had (the economy check, below), the plan is made once more with that
  family on one input for that aircraft (its seats and variants with it; the other aircraft keep their buttons), up
  to three rounds ("Landing gear: one toggle button for F-14; separate buttons would have taken an input a more
  important function needs"). The second plan is kept when it has fewer such findings and leaves no more essentials
  of the picked aircraft without an input (the gaps are compared: a toggle in place of a pair has one essential less
  to place).
- One half of a pair alone is no use: a speed brake retract without extend, lights on without off. The other half gets
  an input, else the half gives its input back; both halves sit on one device.
- The landing gear counts as an essential for the modifier budget: a small stick without a free button for it gets a
  modifier ("No free button for the landing gear of ...").
- The plan names its choices (`Variants`: family, form, style, reason, aircraft, the slots left out) and says them in
  its notes ("Landing gear: one toggle button; inputs are short (16 buttons for 71 functions of
  F-16C_50)").

## Wheel brakes

The wheel brake fits the brake axes of the setup:

- **Two brake axes** (toe brakes on pedals): wheel brake left and right on them. An aircraft with one brake lever only
  (Spitfire, Mi-8: one side in the catalog) keeps that one.
- **One brake axis** (a stick's brake lever): ONE relation "Wheel brake" that brakes both wheels: each aircraft's
  both-brakes axis (`wheelbrakesanalog`: "Wheel Brake", "Wheel Brakes Both (analog)"), else its left and right brake
  axes together in one relation. Never two relations for one lever.
- **No brake axis**: the "Wheel brake" button (held).
- Aircraft that steer on the ground by braking one wheel (taildraggers without nosewheel steering: P-51D, TF-51D,
  Bf 109, Fw 190, F4U, I-16, La-7, P-47 ...; from the data: no nosewheel steering command, left and right brakes) also get
  **left / right brake buttons** (`wheelbrakeleft_button`, `wheelbrakeright_button`, a hat's left / right) next to the
  one brake input when there is room under the input economy.

`tools/brake_catalog.py` added the both-brakes axes and the left / right brake buttons to `DB/Functions/DCS.tsv` from the
DCS command lists.

## One function, one input

Where a function is placed for one aircraft, every other picked aircraft with that function gets the same input
(the A-10C's TDC slew where the F-16's is), unless its real HOTAS has it elsewhere and **Where should functions go?**
points toward the real aircraft. A plan of a few aircraft per game keeps one demand per function (a hangar of four or
more aircraft of one game is split per aircraft, so each finds a free input); the input another part of the function
sits on gets a bonus while placing; a last pass (`UnifyParts`) moves the parts onto one input where it takes all of them.

## Relation names

New relations are named with JoyPro's readable function names (`DB/Functions/function-names.tsv`, `tools/function_names.py`):
"Wheel brake", "Landing gear (toggle)", "TDC slew up/down", "Dogfight switch: middle" - never with the catalog's old
spelling (slot ids, names taken from a user's profile). A relation the profile has under the old spelling ("GearIn
[A-10C II]") still receives its commands. A helicopter's collective is "Collective". Auto Group names new relations the
same way.

## A grip per aircraft

Most people own one grip per base, so nothing is asked per aircraft until **I swap grips on this base between aircraft**
is ticked. The box sits next to the base's grip picker on the Devices step (and on the Layout page of the main window),
only for a base that takes more than one grip, and is unticked by default. Unticked, every aircraft flies the base's
grip, exactly as with a base of one grip: no rows on the Priorities step, no grip question in Expand, no
`--grip "<device>@<aircraft>=..."` in the plan. The box is kept in the profile (`Pr0file.GripSwapBases`,
`engine devices grips swap <device> on|off`) and starts ticked for a base the profile already keeps a grip per aircraft
for (also in a profile from before the box). Unticking it with grips per aircraft kept asks first ("Use one grip for
every aircraft?"); they are forgotten and every aircraft flies the base's grip (Undo brings them back). Without an open
profile the box is kept when Apply makes the profile.

With the box ticked, the Priorities step asks "Which grip for which aircraft?" for every ticked
aircraft (the base's grip, or the one the profile keeps for that aircraft, preselected; "Always this grip" answers it
for every aircraft). Only the answers given in the wizard are passed (`--grip "<device>@<aircraft>=<grip id>"`, `"<device>@*"`
for always), so the quick path never wipes an earlier answer. The plan groups the aircraft by their grips and plans
each group on its grip's inputs; the plan keeps them (`AircraftGrips`, `GripAnswers`) and `setup apply` stores the
answers in the profile (an answer with the base's own grip forgets the aircraft's own one). See
[device-reference.md](device-reference.md#a-grip-per-aircraft).

## Not placed

The list holds only real gaps of the picked aircraft, each function once (its parts' aircraft together): not what the
aircraft have another way (the gear toggle next to gear up / down, slew buttons next to the slew axes, the brake button
next to toe brakes, a both-engines throttle next to the two levers), not functions only a DCS input layer or an AI menu
has.

## Seats and variants

`engine/SetupWizard/AircraftGrouping.cs` folds an aircraft's seats and variants into one entry: Mi-24P (pilot, operator,
aiming station, gunner, AI menu), AH-64D (PLT, CPG, AI menu), F-15E and F-4E (WSO), F-14 (RIO), OH-58D, SA342, the UH-1H
and Mi-8 door gunners, the C-130J's loadmaster and UI, the `_easy` game flight models. AI menus and UI layers are pseudo
seats: listed under their aircraft, never shown as an aircraft. `engine setup aircraft` gives each entry `Parent`,
`SeatName`, `PseudoSeat` and a list `Groups` (`Parent`, `Game`, `Primary`, `Seats` with `Key`, `Seat`, `Primary`, `Pseudo`,
`Variant`); the plan's items carry `Plane` (the folded id) and `Seat`.

## Cockpit database

The slider **Where should functions go?** uses the cockpit database (another part of JoyPro, `engine cockpits get <aircraft> [<variant>]
--json`) when it is there: per control position of the real HOTAS the function ids there. The planner reads (keys in
any case; a list of such entries or `{ "Cockpit": {...} }` work too):

```json
{ "aircraft": "F-16C_50", "variant": "", "game": "DCS",
  "positions": [ { "control": "stick.hat.tms.up", "functions": ["target_management_system_up"] } ] }
```

`control` is the device vocabulary ([devices.md](devices.md#control-vocabulary)); `functions` are the slot ids of
`DB/Functions/slots.json` (`function` for one id; `controls` / `hotas` for `positions`, `position` / `id` for
`control` are accepted). The answer of `engine cockpits get <aircraft> --json` itself (format
`joypro-cockpit-layout`, [cockpits.md](cockpits.md#for-the-setup-wizard-and-scripts-api)) is read as well: its
`Games[].Plane` (else the game) get `Devices[].Controls[].Functions[]` (`Vocabulary` -> `Fn`). `cockpits get` takes the
game's own aircraft name (`F-16C_50`, `FA-18C_hornet`) as well as the database's ids.

Sources, in this order: `--cockpit-file <json>` (the GUI saves the answer of `engine cockpits get` for each aircraft of
the priority list with the slider at 1 % or more), then the cockpit database itself (`DB\Cockpits`, read with the engine's
`CockpitCatalog`: every variant that names a game aircraft gives it its positions; a game-wide entry goes to the game's
key, first variant only). An aircraft a file gave keeps that entry. Without an entry the knowledge map is used (the
plan's notes name the sources). Code: `engine/SetupWizard/SetupCockpits.cs` (`ICockpitPositions`,
`CockpitPositionTable.AddJson` / `AddCatalog`).

## Head tracking

For the sims that support head tracking or VR (DCS, IL-2 Great Battles / Korea / Cliffs of Dover / 1946, Falcon BMS,
MSFS 2020 / 2024, FSX, Prepar3D, X-Plane 11 / 12, War Thunder, Arma, Star Citizen, Elite Dangerous, VTOL VR) the wizard
asks *Do you use head tracking or VR?* with two answers:

- **Yes – I use head tracking, face tracking, Tobii or VR, or I plan to (no view buttons on the HOTAS).** No input is
  spent on looking around in those sims: no snap views, no look hat, no look axes. Only the view recenter (the TrackIR /
  VR centre) is weighted up so it lands on a reachable, low-priority button.
- **No – put looking around on a hat of my stick or throttle.** Looking around ranks right after the fight essentials
  (gun, weapon release, countermeasures, brakes, trim, target) and before gear, flaps, airbrake and comms: the four
  snap views go together on a grip hat without a modifier, or the look axes on a thumb stick (a gamepad's right
  stick). A device without a free hat gets them on the first shift layer instead of none. From the middle of *Where
  should functions go?* a function on its real HOTAS position (the Warthog's DMS in the F-16) keeps it.

The quick path asks the same question as one yes / no in its window and makes the plan again with the answer. The
answer is kept in the settings (`autoPlacement.wizardHeadTracking` in ui-settings.json: `yes`, `no`, empty = not asked
yet, planned like no) and used by every later setup; **Settings > Looking around** changes it and offers **Set up
again** for the installed sims it concerns. On the command line: `engine setup plan --head-tracking yes|no`.

The answer belongs to the **profile** too (`Pr0file.HeadTracking`): `engine setup apply` keeps the answer its plan was
made with, a change in Settings writes it into the open profile, and `engine profile head-tracking [yes|no|clear]`
shows or sets it; `engine setup plan` without `--head-tracking` uses the profile's answer. With *yes*
**[Auto Group](auto-group.md)** makes no look-around relation (snap views, look axes) for the aircraft of those sims
("Left out for head tracking: N"), and the **suggestions** (Suggest, Suggest missing, Fill all) propose no look-around
command of those sims, neither into a look relation nor into another one. The recenter, zoom, padlock and the camera
views stay. Look relations the profile already has are left as they are.

Sims whose camera JoyPro does not manage (MSFS, X-Plane, Falcon BMS, Arma: no look command in their lists) keep one
grip hat free for the game's own look-around when the answer is no and the hands have two or more four-way hats.

## Devices without published numbers, gamepads

- A catalog device whose DirectInput numbers are not published (no `input` in `DB/Devices`) gets the usual order:
  button 1 = the trigger, hat 1 = the first hat, stick X / Y = roll / pitch, twist RZ, pedals X / Y = toe brakes and RZ =
  rudder, a throttle's main lever Z, then the catalog's order (a connected device only numbers it reports). The device
  list says "Button numbers not published for ...: JoyPro assumed the usual order"; the review shows every input.
- A game controller (Xbox, DualSense, DualShock 4) is the main stick when no joystick, HOTAS or yoke is connected, laid
  out in the controller style ([gamepad-layout.md](gamepad-layout.md), from 2.7.17): the bumpers are the two shifts (RB
  systems, LB sensors), A / B throttle down / up, X / Y flares / chaff, D-pad trim, Menu gun, View weapon change, right
  stick press weapon release; RB + left stick press gear, RB + A / B airbrake, RB + X / Y flaps; LB + right stick the
  TDC. Left stick pitch and roll, triggers rudder (two trigger axes and no pedals: the right stick's left / right).
  Without head tracking the right stick looks around where the aircraft has throttle buttons; a game without them keeps
  the throttle on the right stick. A game without modifier binds keeps the bumpers as gun and weapon release.
  `--pad-layout classic` gives the plan before 2.7.17 (the throttle on the D-pad, Menu / View as shifts).
- Two sticks that fit either hand and no throttle (two T.16000M): the second one is the left stick.

## How good the plans are

`engine setup eval` plans 40 device setups for every wizard game and the main DCS families and scores them
([auto-setup-eval.md](auto-setup-eval.md)); the smoke test keeps its thresholds.

## CLI

All print JSON without `--text`. Device and role options are shared by `devices` and `plan`.

- `engine setup devices [--grip <device>=<grip id>]... [--role <device|product|VID:PID>=<role>]... [--add-device <catalog id>]...`:
  devices with `Role`, `ProposedRole`, `Reason`, `Inputs`, grips, and the `Rules` in words.
- `engine setup aircraft --games <g1,g2>`: the aircraft for the priority list (`Key`, `Game`, `Class`).
- `engine setup plan --games <g1,g2> [--priorities "A>B|C>D"] [--priority "B|C"]... [--modifiers 0..8]
  [--prefer-fewer|--use-all-modifiers] [--placement same-button|real-aircraft|0..1|0..100%] (old name --realism) [--seed N] [--replace-existing] [--phase-layers on|off|auto] [--role ...] [--grip ...]
  [--add-device ...] [--cockpit-file <json>]... [--only-aircraft <a1,a2>] [--out-plan <plan.json>]`: `>` separates rows, `|` (or `=`) aircraft
  of one row. Read-only. The plan file has `Devices`, `Rules`, `Inputs` (of the devices with a role that binds),
  `Modifiers` (name, input, `Forced`, reason), `Relations` (name, function, category, nodes to add, aircraft,
  `Overlap` = the aircraft it occupies, device, input, control, label, modifier, score, `RealMatch`, reason, `Kept`,
  `Existing`, `Removed`), `NotPlaced` (with the reason), `Quality`, `Notes`, `Warnings`.
  One way per function: `--action-style auto|toggle|separate` and `--action-style-for <family>=toggle|separate[,...]`
  ([above](#one-way-per-function)). The plan file also has `ActionStyle`, `ActionStyleFor`, `OnlyAircraft`, `Variants`, and
  every relation and not-placed entry has `Items`: per game command `Game`, `Plane` (seats folded), `Seat`, `Function`,
  `RelationName` (readable), `Action`, `GameTitle` (the game's own command name) and `GameDescription` (what it does, where
  JoyPro knows it: the catalog's note on the real control, JoyPro's action texts).
- `engine setup coverage --plan <plan.json> [--modifiers 0,1,2,3] [--json|--text]`: the plan made again with 0, 1, 2 or 3
  JoyPro modifier buttons on the same devices, games, aircraft and choices: per game and aircraft (seats folded) the share
  of the essentials and of all functions placed (`Rows[].Coverage[]`: `Modifiers`, `Essentials`, `All`, the counts and
  `PlanWith`). Per number N the plan with at most N modifiers that reaches most of the picked aircraft's important (then
  all) functions is taken (`PlanWith`, `Overall[]`: `Count`, `PlanWith`, `EssentialsPercent`, `AllPercent`, `Uses`); every
  row shows that plan's numbers. The plan page offers "with 1 modifier: 94 %"; choosing one makes the plan again with
  `--modifiers <PlanWith> --use-all-modifiers`, the same plan.
- `engine setup check --plan <plan.json> [--modifiers N]`: the rules every plan keeps (C1-C11 of the
  [combination matrix](auto-assign.md#combination-matrix)), the input economy and sanity checks E1-E8
  ([auto-setup-eval.md](auto-setup-eval.md#economy)) and its measures; prints JSON, or text with `--text`.
- `engine setup apply --plan <plan.json> [--dry-run] [--force]`: creates or extends the relations (group `Setup`), sets
  the binds and modifiers. Refused when two relations with an aircraft in common share an input (the review's edits are
  checked the same way) unless `--force`. A command that another relation got in the meantime stays there. One
  profile save = one history version "Setup wizard: N relations, M binds".
- `engine setup render --plan <plan.json> --out-dir <folder> [--aircraft <name>] [--light] [--width <px>] [--spots]`: a
  callout sheet (JoyPro's drawing, tables per control group, the layout code of the Layout page) per device with a role
  that binds; with `--aircraft` the function names of that aircraft, else the relation names. `--spots`: per sheet also
  `Numbered` = the picture alone (`<sheet>.spots.png`, up to 2400 px wide), its `Aspect` and `Spots` (`Number`, `Title`,
  `X` / `Y` from 0 to 1 on the picture, `Inputs`): one per control group with a function, top to bottom, left to right.

## Example: a large pit

Fake device set `engine/tests/fixtures/setupwizard/devices.tsv`: VKB Gunfighter with MCG Pro, VPforce Rhino (grip not
picked), Virpil WarBRD with Alpha-L, VPC MT-50CM throttle, MFG Crosswind V2, WinWing F/A-18 takeoff panel, vJoy,
Wooting. Games DCS and Star Citizen, priorities F-16C_50 > FA-18C_hornet = A-10C II > StarCitizen, 1 modifier as few as
possible, **Where should functions go?** at 30 %:

- Roles: VKB main stick, Alpha-L left stick, MT-50 throttle, Crosswind pedals, takeoff panel panel, Wooting keyboard
  joystick, vJoy virtual, Rhino not used (a second right-hand stick; choose "Stick for helicopters" to fly helicopters
  with it).
- About 360 relations; about 310 functions placed, no modifier needed (the essential functions fit), quality around
  85 % for the F-16, F/A-18 and A-10C II.
- Star Citizen: strafe left/right, forward/back, up/down on the Alpha-L's X, Y and twist; shields, missiles and targets
  on its hats; pitch and roll on the VKB.
- The F-16: TMS, DMS and CMS on the VKB's hats, trigger and weapon release on their own, trim on the thumb stick,
  TDC on the throttle's mini-stick, gear, flaps, anti skid, launch bar and the landing / taxi light on the takeoff
  panel's labelled switches.
- Helicopters: no collective, so their collective is on the throttle.

## Tests

- `gui/JoyPro.Gui.Tests/SetupWizardPlannerTests.cs`: roles (the user-like set, collective, left-handed, the user's
  choice), collective and space translation rules, modifier budget (few buttons force a modifier and say why, enough
  buttons need none, the profile's own modifier first), priority weighting (the higher aircraft gets the better input,
  equal rows), realism 0 vs 1 with a fake cockpit database entry, labelled panel switches and pairs, kept binds,
  determinism and the plan file, the review's move / swap / remove with conflicts.
- `gui/JoyPro.Gui.Tests/SetupWizardRenderTests.cs`: the wizard view model through every step with a fake engine (the
  arguments it gives the engine, a move in the review, Apply), and offscreen renders of every step with the real engine
  on the fixture's devices (`JOYPRO_SETUP_WIZARD_PREVIEW=<folder>`; the pictures in `docs/ui/setup-wizard-*.png`).
- `engine/tests/smoke/setupwizard.ps1` (engine smoke test): the fake device set end to end: roles, a role choice, the
  aircraft, a plan (left-stick translation, panel labels, no collective, determinism), a cockpit entry at realism
  100 %, apply with its history version, a refused conflicting plan, the sheets.
- `gui/JoyPro.Gui.Tests/QuickSetupPersonaTests.cs`: the quick path of the novice case with the real engine on
  `engine/tests/fixtures/setupwizard/ursa-minor.tsv` (first start, quick path, IL-2 functions on the right devices, Use
  these binds into a temp profile, Write to my game = the IL-2 export, faked) and `ursa-unknown.tsv` (the same devices
  with a USB id and name JoyPro does not know: set up generically and said so).
- `engine/tests/smoke/autosetup.ps1`: a part of `setup eval` with thresholds, including the novice case.


## More setup commands

- `engine setup games [--games <ids>] [--path <game>=<folder>]... [--status-only]`: per game `empty`, `game` or `profile` (Start page).
- `engine setup preview (--plan <plan.json> | --from-profile) [--game <id>] [--aircraft <key>] [--out-dir <folder>]
  [--live-data]`: the layout window's data.
- `engine setup eval ...`: the evaluation ([auto-setup-eval.md](auto-setup-eval.md)).
