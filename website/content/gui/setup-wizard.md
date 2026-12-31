---
title: Setup wizard
status: full
summary: Set up my controls in five steps: relations and binds for your games from your devices, their roles and your aircraft priorities, reviewed before anything changes.
---
The Setup wizard sets up your controls for your games in one go. It looks at your connected devices, gives each one a
role (main stick, throttle, pedals, panel ...), makes relations for the important functions of your games' aircraft,
binds them to your devices and shows you the result as cheat sheets. You review everything before your profile
changes, and one **Undo** takes it all back. It runs without AI: the same choices always give the same plan.

Open it from the Start page. Its card "Set up your devices" has two buttons:

- **Set it all up for me** (the blue one): the quick setup. It is this wizard with every answer already filled in:
  press **Next** on each page. See [[page:getting-started/quick-start.html|Quick start]].
- **Set up step by step...**: this wizard with all five steps, so you choose each one yourself.

Without that card (every game is set up already), press **Set up my devices automatically...** under **Your games** on
the Start page, or on the Binds page.

:::video setup-wizard "The Setup wizard, step by step"
:::

![Step 2 of the Setup wizard: your devices and their roles](shot:wizard-devices)

:::steps
1. **Games**<br>which games to set up
2. **Devices**<br>what each device is for
3. **Priorities**<br>what you fly, modifiers, where functions go
4. **Plan**<br>how much of each game is covered
5. **Review**<br>check, then **Apply to my profile**
:::

The quick setup (**Set it all up for me**) is this same wizard, filled in with its usual answers. After its first card
(where to save, what to do with binds your games already have) it shows your devices, then **What matters most to you**
(your aircraft and their priority, modifiers, **Do you use head tracking or VR?**, **Where should functions go?**), the
plan, the review and the last screen. Press **Next** on each page to keep JoyPro's answers, or change any of them. Both
ways keep the same answers for next time.

:::layer beginner
## The five steps

The steps are shown at the top; **Back** and **Next** at the bottom move between them. Close the window at any time:
a wizard you close before **Apply** comes back as you left it.

### 1. Games

![Step 1: the games](shot:wizard-games)

The games you watch on the Start page are ticked. Tick the games this setup should cover. This does not change which
games JoyPro watches.

No profile open yet? Step 1 also asks **Where should JoyPro save your profile?** The suggestion is
Documents\JoyPro2\profiles\My profile.pr0file; change the name or the folder, or press **Browse...**. JoyPro makes
the profile when you press **Next**, before anything else.

A ticked game that already has binds of yours asks what to do with them:

| Answer | What happens |
|---|---|
| **Keep my binds** (preselected) | JoyPro reads the binds you made into your profile as they are (not the game's own default binds). The layout only fills the gaps. |
| **Ignore this game for the layout** | The game and its binds stay as they are; this setup leaves it out. |
| **Let JoyPro propose its own layout for it** | The game gets JoyPro's layout. When you write it into the game, it replaces your binds there; JoyPro keeps a backup. |

DCS keeps your binds per aircraft. Then **Change it per aircraft** (closed at first) lists each aircraft with your
binds and how many. The answer above holds for every aircraft; give one its own answer, for example keep your F-16
binds, let JoyPro propose a layout for the A-10C and ignore the Mi-24P. JoyPro takes in only the binds you keep; an
ignored aircraft is left out of the plan and is not written into the game.

The quick way (**Lay it out for me**) asks the same two questions on its first card, **Before JoyPro starts**, and
only when there is something to ask.

### 2. Devices

JoyPro recognises your sticks, throttles, pedals and panels and proposes a role for each one: "What this device is
for". Change a role in its list. The box on the right says in words how JoyPro will use them.

- **One device per hand**: a second stick for the same hand gets "unused" unless you choose otherwise.
- **Grip:** a base that takes several grips asks for the grip (a MOZA AB9 lists MOZA's grips first, then the WinWing,
  Virpil and Thrustmaster grips that fit it on MOZA's adapters). When JoyPro cannot see the grip, it first offers grips
  from the maker of your other devices. The grip you pick is used everywhere in JoyPro.
- **I swap grips on this base between aircraft**: tick it only if you change grips on that base between aircraft
  (unticked at first; most people own one grip). Only then the Priorities step asks which grip each aircraft is flown
  with. See [[page:how-do-i/grip-per-aircraft.html|Fly each aircraft with its own grip]].
- **Second throttle / quadrant**: a second throttle or throttle quadrant gets this role; the main throttle keeps the
  throttle and the helicopter collective.
- Rudder pedals JoyPro cannot name show as "Rudder pedals (model unknown)" and still get the rudder.
- **Wrong device?** under a device: JoyPro took it for the wrong model. Pick the real one.
- Is only the grip on your base wrong? Press **Wrong device?** and pick your grip: the grips that fit the base are at
  the top of the list. JoyPro sets the grip and sends no report.
- Does another program such as OpenKneeboard listen to some of your buttons? Reserve them first in **Settings >
  Devices** ("Buttons used by other programs"). The wizard then leaves them free.
- **Detect again** reads the devices again (plug in a device first).

### 3. Priorities

![Step 3: aircraft priorities, modifiers and where functions go](shot:wizard-priorities)

- **What do you fly?**: a tree of your games, their aircraft and the aircraft's seats. Open a game (the arrow) for its
  aircraft and an aircraft with several seats (Mi-24P, AH-64D, F-15E ...) for its seats; search with the box above it
  ("F-16", "helicopter", "gunner"). Tick what you fly: each tick becomes the next row of the priority list, so what you
  tick first counts most. Tick a whole game too: the aircraft you ticked before keep their rows, the rest of the game
  comes after them. Untick one seat and only that seat is left out. Each entry shows its priority.
- **Priority**: the rows, top = most important. Drag an entry onto another row, or drag rows; **Up**, **Down**,
  **Equal with above**, **Own row** and **Remove** do the same. Entries in one row count the same; what you do not tick
  counts least.
- **Modifiers**: a modifier is a button you hold (like Shift) so every other button does a second thing. Choose how
  many; **As few as possible** uses one only when your buttons run out.
- **Mode switch (phase layers)**: a latched switch can change what your buttons do per combat phase.
- **Where should functions go?**: a slider. Left end: *Same button for the same job in every aircraft*. Right end:
  *Where the real aircraft has it*. The middle is the start. The gun and the throttle never move. See
  [[page:how-do-i/where-functions-go.html|Where should functions go?]].
- **Which grip for which aircraft?** Only when **I swap grips on this base between aircraft** is ticked on the Devices
  step, for a stick base that takes several grips (a Warthog base with the F-16C and the F/A-18C add-on grips): for
  each aircraft you ticked, the grip you fly it with. The grip on the base is picked
  already (or the one your profile keeps for that aircraft). **Always this grip** uses that grip for every aircraft and
  stops asking; **Ask per aircraft** asks again. Each aircraft is planned for its grip, and the profile keeps the answer
  (the Layout page, the cheat sheets, the kneeboard and the HUD show that grip when you fly that aircraft).
- **Do you use head tracking or VR?** Only for flight sims. **Yes** if you look around by moving your head (TrackIR,
  a face tracking webcam, Tobii or VR), or plan to: no look buttons on your devices, only "recenter the view". **No**:
  looking around goes on a hat of your stick or throttle, right after the most important buttons. See
  [[page:how-do-i/head-tracking.html|Head tracking and looking around]].

### 4. Plan

![Step 4: the plan](shot:wizard-plan)

JoyPro makes the plan. The page shows:

- **How much of each game is covered**: every game you picked, its aircraft and their seats, each with the important
  functions (flight controls, weapons, countermeasures, sensors you use often) and all functions covered in %. Your
  priorities come first; in a big game the aircraft you did not tick sit in **Other aircraft**. A game JoyPro cannot lay
  out yet (it has not read the game's commands on this PC) says so and why.
- **Cover more**: what 0, 1, 2 or 3 modifier buttons would cover of the aircraft you fly most. **Use this** makes the
  plan again with that many. When more modifiers add almost nothing, it says so: "Your devices already fit almost
  everything; modifiers add little."
- **One button or several per function?**: for every function a game offers in several forms (a toggle or next /
  previous, or one button per position or mode: landing gear, flaps, speed brake, master modes, radar modes, lights
  ...). **Every function like this**: **Automatic** (one button when your buttons run short, one per position when
  there is room; never both), **One button (toggle or next)** or **Several buttons (one per position)**; **Per
  function** gives single functions an answer of their own. A change takes effect with **Make the plan again**.
  Aircraft outside your list get the one-button gear or flaps toggle when that frees a button for a more important
  function of theirs; the aircraft on your list keep every place.
- **How JoyPro did it**: what did not fit for your aircraft and what you can do about it, by game and aircraft.
- **Pictures of your devices**: **Download the original picture** of each device or **Use my own picture...** (see
  step 5).

### 5. Review

![Step 5: review the cheat sheet of each device](shot:wizard-review)

Pick a **Device** and an **Aircraft** to see JoyPro's drawing of the device with what is bound where. The aircraft are a
tree too; **All aircraft** lists the relation names, one aircraft shows at each button the game's own name of the
command and what it does. Select a function in the list to move it to a free input, swap it with another one or take
it out of the plan. **Not placed** lists what did not fit, most important first.

The device is shown big with a **numbered mark** on every control that has a function; the list next to it carries the
same numbers in the same order, and the selected row's mark is ringed. **Open the sheet** shows the full printable
sheet.

Above the drawing: **Download the original picture** fetches the maker's photo of exactly your device model from the
internet (it stays on this PC), with its progress and a clear result; **Use my own picture...** takes a picture file of
yours. Then switch between **JoyPro's drawing**, **Original picture** and **My own picture**. Where JoyPro knows no
photo of your model, the button says **No original picture known**. The choice counts for the model everywhere in
JoyPro (see [[page:gui/layout.html|Layout]]).

When you like it: **Apply to my profile**.

### Done! What next?

After **Apply** the wizard shows one last screen:

- **Your profile**: where it is saved. JoyPro saves every change by itself. **Save a copy as...** saves it under
  another name.
- **Write it into your games now**: one **Write to ...** button per game. Your games change only with this. JoyPro
  backs up each game's control files first; **Undo export** on the game's card (Start page) puts them back.
- **Pictures of your layout**: **PNG pictures** (one per device, and one per device for your main aircraft) or **One
  PDF** with the same pictures, saved next to your profile. **Open the folder** shows them.
- **Done** closes the wizard. **Show the list again** goes back to the review; **Open the Export page** opens the
  Export page instead.

## Game controllers and small sticks

Few buttons? The plan still fits the important functions on them:

- **A game controller** (Xbox, PlayStation and similar) that you fly with gets the controller style: the bumpers are
  two extra layers (RB the aircraft's systems, LB the sensors), the triggers the rudder, A and B the throttle, X and Y
  flares and chaff, the D-pad the trim. The style follows the DCS gamepad layouts of **Tuuvas**; the plan names him,
  and **Tuuvas's layouts** opens his list. [[page:gui/settings.html#game-controllers|Settings > Game controllers]]
  switches back to the classic layout. Auto Assign on the Binds page uses the same style.
- **A small stick or HOTAS** (a stick alone such as a T.16000M or an Extreme 3D Pro, a T.Flight HOTAS, a Saitek X45):
  gear, flaps, airbrake, targeting and radio go behind a shift button you hold, grouped by system. The gun, the weapon
  release, the countermeasures, the wheel brake and the throttle buttons stay without a shift. Bigger setups are laid
  out as before.
- **A stick without a throttle lever**: the throttle (or the collective) goes on two buttons, up and down.
:::

:::layer advanced
## Details

- **Roles**: main stick (right hand in every aircraft), heli stick (right hand in helicopters, for a second stick such as
  a force feedback base), left stick (left hand in space games; the throttle side without a throttle), throttle,
  second throttle / quadrant (its levers and switches take extra functions where they fit), collective (left hand in helicopters), pedals (rudder and toe brakes), panel (system switches whose printed label
  fits: "LDG GEAR UP" gets the gear), keyboard joystick and virtual (kept, nothing new bound), unused.
- **Your profile first**: a command that is already in one of your relations stays there, and a relation already bound
  on a device of this setup keeps its input. A command you switched off stays off.
- **Where should functions go?** The slider runs from **Same button for the same job in every aircraft** to **Where the
  real aircraft has it**. Below the middle there is one relation per function for all aircraft; from the middle on,
  aircraft whose real HOTAS has the function elsewhere get their own relation, and the further right, the stronger the
  real position pulls. The quick setup and the Start page use your last choice (the middle at first).
- The choices of step 3 are remembered; the next wizard starts with them.
- **Apply** writes everything as one change: one version in the profile History named "Setup wizard: N relations, M
  binds". **Undo** (Ctrl+Z) takes all of it back.
- **Open the sheet** shows the cheat sheet full size in your picture viewer, to print it.
- The new layout follows your most used aircraft of its class when Settings > Usage statistics > **Lay out new
  aircraft like my most used one** is on.
:::

:::ingame After Apply and an export
Nothing until you export. After **Apply** and an export, each game's control files hold the wizard's binds: in DCS
every chosen aircraft has the same function on the same button when the slider is near *Same button for the same job
in every aircraft*, Star Citizen gets
the ship controls on the stick and the strafe axes on a left stick, panels get the systems their labels name. Export
with **Replace on my devices** if the devices should lose the binds the game had before.
:::

:::layer technical
## Behind the wizard

Window `Views/SetupWizardWindow.axaml`, view model `ViewModels/SetupWizardViewModel.cs` (its own view model, created by
`MainWindowViewModel.SetupWizard.cs` with the watched games), planner `engine/SetupWizard/*.cs`. Every step is an
engine command, so the CLI makes the same plan: [[cli:setup devices]] (recognition and roles, `--role`, `--grip`),
[[cli:setup aircraft]] (the priority list), [[cli:setup plan]] (`--games`, `--priorities "A>B|C"`, `--modifiers`,
`--prefer-fewer` or `--use-all-modifiers`, `--placement` (old name `--realism`), `--phase-layers`, cockpit entries of [[cli:cockpits]] as
`--cockpit-file`; writes the plan JSON), [[cli:setup render]] (a callout sheet per device), [[cli:setup apply]]
(`--plan`, one profile version). Move, swap, remove and put back edit the plan in the GUI (`SetupPlanEdit`) and are
checked again before Apply. Reference: [[doc:setup-wizard|Setup wizard]].
:::

<!-- entry: bind:IsChosen -->
Step 1: tick the games this setup covers. The games you watch on the Start page (and started once) are ticked at the
start. Changing it here does not change which games JoyPro watches.

<!-- entry: label:Wrong device? -->
Step 2, **Wrong device?** under a device: JoyPro took it for the wrong model. Search the device list and pick yours;
JoyPro remembers it for this device and reads the devices again. A short report (USB id, name, inputs, what JoyPro
guessed and what you picked; nothing else) is kept so a later version recognises the device for everyone.

Is only the grip on your base wrong? Press **Wrong device?** and pick your grip: the grips that fit the base are at
the top of the list. JoyPro sets the grip and sends no report.

<!-- entry: bind:SwapsGrips -->
<!-- easy: Tick it only if you change grips between aircraft. -->
Step 2, **I swap grips on this base between aircraft** (next to the grip of a base that takes more than one grip):
tick it only if you own several grips for this base and change them depending on the aircraft. Then the Priorities
step asks **Which grip for which aircraft?**, and Expand asks for the grip of a new aircraft. Unticked (the start),
every aircraft flies the grip picked for the base and nothing is asked. Kept in your profile; it is ticked already when
your profile keeps a grip for an aircraft. Engine: [[cli:devices grips]] `swap <device> on|off`.

<!-- entry: label:Always this grip -->
Step 3, **Which grip for which aircraft?**: **Always this grip** uses the grip of this row for every aircraft on this
base and stops asking per aircraft. The profile keeps the answer.

<!-- entry: label:Ask per aircraft -->
Step 3, **Which grip for which aircraft?**: **Ask per aircraft** (shown after **Always this grip**) asks for the grip of
each aircraft again.

<!-- entry: DetectDevicesCommand -->
Step 2: reads your connected devices again and proposes a role for each one (plug a device in first). Roles you
chose stay chosen. Engine: [[cli:setup devices]].

<!-- entry: PriorityUpCommand -->
Step 3: moves the selected row of the priority list one place up (more important). You can also drag rows.

<!-- entry: PriorityDownCommand -->
Step 3: moves the selected row one place down (less important).

<!-- entry: RemovePriorityCommand -->
Step 3: takes the selected aircraft out of the priority list (or the whole row when no aircraft of it is selected).
An aircraft you do not list still gets functions; it counts least.

<!-- entry: bind:PreferFewer -->
Step 3, on by default: JoyPro adds a modifier only when your devices have too few buttons for the most important
functions, up to the number you chose, and tells you. Off: it uses every modifier you allowed. Engine:
`--prefer-fewer` / `--use-all-modifiers` of [[cli:setup plan]].

<!-- entry: MakePlanCommand -->
Step 4: makes the plan again with the current games, devices, priorities, modifiers and where functions go, for example after
going back and changing something. Edits made in the review are dropped. Engine: [[cli:setup plan]].

<!-- entry: MoveSelectedCommand -->
Step 5: moves the selected function (or a function of **Not placed**) to the free input picked in **Move to a free
input**. The sheet redraws. Only the plan changes; your profile changes with **Apply**.

<!-- entry: SwapSelectedCommand -->
Step 5: swaps the inputs of the selected function and the one picked in **Swap with** (buttons with buttons, axes with
axes). The sheet redraws.

<!-- entry: RemoveSelectedCommand -->
Step 5: takes the selected function out of the plan: **Apply** will not create or bind it. **Put back** undoes it.

<!-- entry: RestoreSelectedCommand -->
Step 5: puts a function you removed back into the plan, on its place.

<!-- entry: BackCommand -->
Goes to the previous step. Your choices stay; a changed choice makes a new plan at step 4.

<!-- entry: NextCommand -->
Goes to the next step and runs its engine command: detecting the devices (step 2, [[cli:setup devices]]), reading the
aircraft (step 3, [[cli:setup aircraft]]), making the plan (step 4, [[cli:setup plan]]) and drawing the sheets (step 5).
Refuses with a hint when no game is ticked or no device has a role.

<!-- entry: ExportCommand -->
<!-- easy: Sends the buttons to your game. -->
After **Apply**: opens the Export page, where you export the games as usual. In the game: the wizard's binds arrive
with that export.

<!-- entry: click:CloseClicked -->
<!-- easy: Closes this window. -->
Closes the wizard window. Before **Apply** nothing has changed, and the wizard comes back as you left it the next time
you open it; after **Apply** the next one starts fresh.

<!-- entry: CompareCoverageCommand -->
Step 4, **Cover more**: shows what 0, 1, 2 and 3 modifiers would cover of the aircraft you fly most. With an engine
that cannot measure it by itself, JoyPro makes the plan once per number (about a minute). Nothing changes yet.

<!-- entry: UseCommand -->
Step 4, **Cover more**: makes the plan again with this many modifiers (as many as help). Engine: `--modifiers` and
`--use-all-modifiers` of [[cli:setup plan]].

<!-- entry: DownloadAllPicturesCommand -->
Step 4: downloads the original picture of every device that has none yet: the maker's photo of exactly that model,
kept on this PC. Settings > Privacy keeps your yes.

<!-- entry: MergeWithAboveCommand -->
Step 3: the aircraft of the selected row join the row above it, so they count the same as those aircraft. Does nothing
on the first row.

<!-- entry: SplitFromRowCommand -->
Step 3: takes the aircraft selected inside a row out of it and gives it a row of its own right below, so it counts a
little less than the others. Works only on a row with two or more aircraft.

<!-- entry: OpenSheetCommand -->
<!-- easy: Shows the picture of your stick big. -->
Step 5: opens the cheat sheet shown for the chosen device and aircraft full size in your picture viewer, to print it
and keep it next to the sim. The file is JoyPro's drawing from the review; nothing in your profile changes.

<!-- entry: bind:QuickSummary -->
Only on the quick path (**Set it all up for me**): what JoyPro set up by itself, for which games, and how many
functions are on your controls; below it, every device JoyPro does not know by its exact model (set up like a usual
joystick or throttle: moving the stick steers, button 1 fires, the first hat trims, the first lever is the throttle).
The buttons say **Use these buttons** (Apply) and **Write to my game** (exports these games right away), or **Set up the pretend controller** for games that only know an Xbox controller.

<!-- entry: ZoomSheetInCommand -->
<!-- easy: Makes the drawing bigger, to read the labels. -->
Step 5: the plus button shows the drawing of the device larger, to read its labels; the scroll bars move it, Ctrl +
mouse wheel does the same.

<!-- entry: ZoomSheetFitCommand -->
<!-- easy: Shows the whole device again. -->
Step 5: the button with the percentage fits the drawing into the panel again: the whole device with all its labels.
A new device or aircraft starts fitted.

<!-- entry: ZoomSheetOutCommand -->
<!-- easy: Makes the drawing smaller again. -->
Step 5: the minus button shows the drawing of the device smaller again, so more of it fits into the panel.

<!-- entry: ShowLayoutPreviewCommand -->
<!-- easy: Shows your stick with the job of every button. -->
Step 5: **Where is what?** opens the layout window with this plan: every device with the function on each control for
the game and aircraft you choose, before anything changes (after **Apply**: your profile). See the Layout page.

<!-- entry: ApplyCommand -->
<!-- easy: Puts these buttons into JoyPro. The game does not change yet. -->
Step 5: writes the plan's relations, binds and modifiers into your profile in one step: one version in the profile
History, and one **Undo** (Ctrl+Z) takes all of it back. The plan is checked first; a problem stops it with a hint.
Your games change only with the export (**Export to my games**). Engine: [[cli:setup apply]].

<!-- entry: QuickTryAgainCommand -->
<!-- easy: Tries again, from the start. -->
**Try again** runs the quick setup once more: JoyPro looks for your games and devices again and goes on to the review.
Fix what the line above says first, for example plug in your stick or start the game once.

<!-- entry: QuickStepByStepCommand -->
<!-- easy: Lets you choose every step yourself. -->
**Set it up step by step** leaves the quick setup and shows the wizard's first step. There you choose the games, your
devices' roles and your priorities yourself.

<!-- entry: ToggleChangeSomethingCommand -->
<!-- easy: Shows the tools to move or remove a button. -->
Quick setup only: **Change something** shows the tools to change the plan (move, swap, leave out a function, put it back), why each function sits where it is, and what did not fit. Press it again to hide them.

<!-- entry: bind:HeadTrackingYes -->
<!-- easy: Pick this if you look around by moving your head. -->
Step 3 and the quick setup, for flight sims: pick this when you look around with head tracking (TrackIR, a face tracking
webcam), a Tobii eye tracker or VR, or when you plan to get one. The plan then puts no view or look buttons on your
HOTAS, only a button to recenter the view, so your buttons stay free for other functions. Your answer is kept; change
it later in Settings > Looking around.

<!-- entry: bind:HeadTrackingNo -->
<!-- easy: Pick this if you look around with a hat on your stick. -->
Step 3 and the quick setup, for flight sims: pick this when you look around with your stick or throttle. The plan puts
looking around on a hat (forward, back, left, right) or a thumb stick, with a high priority: right after the gun,
weapon release, countermeasures, brakes, trim and target. A device without a free hat gets it behind a shift button.

<!-- entry: QuickPlayAsIsCommand -->
<!-- easy: Closes the window. Your controller already works. Go play! -->
Quick setup only, when an Xbox controller is your only device and every game reads it (ACE COMBAT): **Close and play**
closes the window. The controller already works in the game as it is: nothing is set up, no driver is installed.

<!-- entry: QuickPadExtrasCommand -->
<!-- easy: Optional. Other buttons for your controller. Not needed to play. -->
Quick setup only, next to **Close and play**: **Make it feel better (optional)** sets up the controller anyway, with
other buttons and stick curves, through the pretend controller (it needs the small ViGEmBus driver). Not needed to play.

<!-- entry: QuickAircraftNextCommand -->
<!-- easy: JoyPro sets up the planes you ticked. -->
Quick setup for DCS World: after **Which aircraft do you fly?** (the aircraft on this PC are ticked, the most popular
first), **Next** sets up the buttons of the ticked aircraft only and shows the review. **Back** on the review brings the
question again.

**Priority** on each aircraft row: give your favourite a 1, it gets the best spots on your stick and throttle; the next
one a 2, and so on (the same number = equally important). Ticked aircraft without a number come last; no numbers at all =
all equal.

<!-- entry: bind:KeepsBinds -->
<!-- easy: Your binds stay. JoyPro fills only the gaps. -->
For a game that already has binds of yours: **Keep my binds** (preselected) reads them into your profile as they are
(the import, added to the profile) before the plan: only the binds you made yourself, never the game's own default
binds, each under the game's name of the command. The plan keeps them and only uses the controls that are still free.

<!-- entry: bind:IgnoresGame -->
<!-- easy: This setup leaves the game out. -->
For a game that already has binds of yours: **Ignore this game for the layout** leaves the game out of this setup. Its
binds and its files stay as they are; nothing of it is planned or written.

<!-- entry: bind:ProposesLayout -->
<!-- easy: JoyPro makes a new layout for this game. -->
For a game that already has binds of yours: **Let JoyPro propose its own layout for it** plans the game as if it had no
binds. When you write it into the game, JoyPro asks once and keeps a backup of the game's files before it replaces your
binds there.

<!-- entry: click:BrowseProfileTargetClicked -->
<!-- easy: Pick the folder and the name in a Windows window. -->
**Browse...** next to **Where should JoyPro save your profile?** (only when no profile is open): a Windows save dialog;
the file you pick goes into the box. The profile is made when you go on.

<!-- entry: QuickStartNextCommand -->
<!-- easy: JoyPro makes your profile and goes on. -->
Quick setup, **Before JoyPro starts**: **Go on** makes your profile where the box says, reads the binds of the games you
keep, then runs the setup by itself up to its review.

<!-- entry: click:SaveCopyClicked -->
<!-- easy: Saves your profile under another name. -->
The last screen: **Save a copy as...** saves the profile under another name or in another folder; JoyPro then works on
the copy (the same as More > **Save as...** in the top bar).

<!-- entry: MakePicturesCommand -->
<!-- easy: Makes pictures of your layout to print. -->
The last screen: **PNG pictures** makes one picture per device with what every control does, and one per device for up
to six main aircraft, into a folder next to the profile (`My profile - pictures` for `My profile`). **One PDF** puts the same pictures into
one PDF, one per page. Engine: [[cli:setup render]].

<!-- entry: OpenPicturesFolderCommand -->
<!-- easy: Shows the pictures in their folder. -->
The last screen: **Open the folder** opens the folder with the pictures of your layout in Windows Explorer.

<!-- entry: ToggleReviewAgainCommand -->
<!-- easy: Shows the list of what goes where again. -->
The last screen: **Show the list again** goes back to the review (what goes where); **Back to: what next?** returns to
the last screen.

<!-- entry: FinishCommand -->
<!-- easy: Closes this window. Everything is saved. -->
The last screen: **Done** closes the wizard and shows the Start page. Everything is in your profile already.

<!-- entry: ExpandAllCommand -->
Every tree of games and aircraft (the wizard's **What do you fly?**, the plan's coverage, the import's and the Layout
page's aircraft): **Open all** shows every aircraft and seat.

<!-- entry: CollapseAllCommand -->
Every tree of games and aircraft: **Close all** shows only the games (or only the aircraft); open one with its arrow.

<!-- entry: bind:IsChecked -->
A tick in a tree of games and aircraft: a game or an aircraft ticks all of its aircraft and seats at once; half ticked
means only some of them are. In the wizard's **What do you fly?** each tick becomes the next priority row.

<!-- entry: OpenTuuvasLayoutsCommand -->
In the plan, when it lays out a game controller in the controller style (Settings > Game controllers): the line under the
headline names Tuuvas, whose DCS gamepad layouts the style follows; **Tuuvas's layouts** opens his list of layouts in the
DCS forum in your browser.
