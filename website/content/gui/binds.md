---
title: Binds
status: full
summary: The Binds page: give every relation its button or axis (Record, by hand or on the device picture), modifiers on a bind, axis curves per game and aircraft, detent mode, Auto Assign and Lay out with AI.
---
The Binds page puts each relation on a physical input: a button, a hat direction or an axis of one of your devices.
A relation says **what** happens ("Gear Up/Down" in every game and aircraft); its bind says **where** you press it
("Throttle - HOTAS Warthog, button 22"). Relations are made on the [[gui:relations|Relations]] page; the binds reach
the games when you export ([[page:flows/export.html|Export to your games]]).

:::video binds-page "The Binds page: record a button, add a modifier, shape an axis"
:::

![The Binds page with a selected axis relation](shot:binds)

```mermaid
flowchart LR
  L["Pick a relation<br/>in the list"] --> R["Record input<br/>(or on the picture)"]
  R --> S["Saved at once:<br/>Input 1, with its own<br/>modifiers and curve"]
  S -.-> A["Record another input:<br/>Input 2, with its own<br/>modifiers and curve"]
%% caption: Solid: every bind. Dotted: only when you want a second input, for example a second stick. Export then writes the binds into your games.
```

:::layer beginner
## What you do here

1. **Pick a relation on the left.** Each card shows the relation's name, its button ("Throttle - HOTAS Warthog ·
   BTN 22") and a **not bound** chip when it has none yet.
2. **Press Record input** on the right, then press the button (or move the axis) on your stick. JoyPro waits up to
   6 seconds, takes the first input that changes and binds it at once. The card on the left now shows the new input,
and the line under the buttons names the device as the list does (your name for it, if you gave it one).
3. Optional: a **modifier** (a shift button held at the same time, so one button does two jobs) and, for an axis, its
   **curve** (dead zone, how soft or sharp the stick feels).
4. When everything is bound, go to **Export** and write it into your games. All bound? **Auto Assign**, **Lay out
   with AI** and the **Setup wizard** are then in **More**.

The page knows whether a relation is an axis or a button: an axis relation only takes an axis you move a long way,
a button relation only a button, hat or switch. The line under the title says what it is waiting for
("Looking for: axis").

:::tip Follow input
**Follow input** (on by default) does the opposite: press any button on your devices and the list jumps to the
relation bound to it. Press the same button again for the next relation on it. Handy to answer "what is this button
doing?". It pauses while Record runs, while you type and while the device picture is open.
:::

:::tip A free button: start with the control
Press a button that does nothing yet. A card shows "BTN 7 on your stick: nothing bound". Type what it should do, press
Enter and click **Add**: JoyPro makes the relation on this button. Ctrl+Z undoes it.
:::

![Follow input: a pressed button selects its relation](shot:binds-live)

### Three ways to bind

| Way | When |
|---|---|
| **Record input** | the usual way: press the real button |
| **Bind on the picture** (**Visual assign**) | you see your device drawn with a marker on every button; click a marker, pick the relation, **Bind here** |
| **Pick the input by hand** | the device is not connected, or you want to type the input (`JOY_BTN22`, `JOY_X`) |

![Bind on the picture: the device with its markers, the selected input and its relation](shot:binds-visual-assign)

### Nothing to bind yet?

With no relations the page says **Nothing to bind yet** with **Go to relations**. Import a game on the
[[gui:start|Start]] page or make relations first.

:::ingame What a bind means in the game
After the export, the game's own controls menu shows the bound button on that action, in every aircraft the relation
covers. With a modifier, DCS shows it as a modifier combination (for example "JOY_BTN5 + JOY_BTN22"), IL-2 and Star
Citizen as their own modifier form. The axis curve becomes the game's own axis settings (DCS: Axis Tune; IL-2:
the response curve; Star Citizen: the axis's options), so you see the same curve in the game.
:::
:::

:::layer advanced
## Every part of the page

![The whole Binds page from top to bottom](shot:binds-tall)

**Header tools**

- **Visual assign**: opens the device picture in place of the editor (see below).
- **Unbind selected input** (the bin): takes the selected bind's input off every relation that uses it. It asks first
  and names the input and the relations that lose it.
- **Modifiers**: the modifier library ([[gui:modifiers|Modifiers]] page): rename, delete, see where they are used.
- **Put relations on my buttons automatically...** (Auto Assign): JoyPro places your relations on fitting controls
  (TMS on the TMS hat, gear on the gear lever, trim on the trim hat). Preview first, **Apply** changes, Ctrl+Z
  undoes it. Options: **Keep my layout**, **Re-assign bound relations**, **Only the selected relations**, how many
  modifiers at most, a mode switch for combat phases, devices that are not connected (**Search Catalog**, **Add**).
  A game controller you fly with gets the controller style of [[page:gui/settings.html#game-controllers|Settings > Game
  controllers]]. Reference: [[doc:auto-assign]].
- **Lay out with AI...**: say in words how you like your controls ("throttle and left-hand stick, trim on the hat,
  curves softer for helis"); JoyPro shows every change it would make, ticked, before **Apply**. Works without the
  optional AI model for English phrases like the examples. Reference: [[doc:layout-with-ai]].
- **Set up my devices automatically...**: the [[gui:setup-wizard|Setup wizard]].
- These three setup buttons show only while there is something to set up: a new or empty profile, or relations
  without a button. When every relation is bound they leave the top of the page; **More** has them always.
- **More**: the three setup tools, refresh, show the selected bind in the Output panel, replace a device, import and
  export binds as JSON, save, merge another profile.

**The selected bind** (right side): the device picture (small), relation, device, input, axis or button, the
modifiers. **What it does** lists the relation's actions per game: **Add action...** lists suggestions for this relation and,
once you type, searches every game; **Add** puts the action into the relation, the bin **Remove** takes one action out (it asks first; Ctrl+Z undoes it), **Move...** sends
one action to another button and leaves the rest here, **Open in Relations** opens the relation in the editor.

**Bind with your device**: **Record input**, **Cancel Record** (the x: it only stops the recording), **Clear Input** (the relation keeps its modifiers and
curve, only the input goes), **Clear Modifiers**. **Pick the input by hand**: device and input lists, **Set Bind**,
**Refresh Options**, **Clear Bind**. **Recording settings**: timeout (ms), warm-up (ms), axis threshold (% of travel)
and "Also take a button that rests pressed when it is released" (for the middle position of a 3-way switch).

**Modifiers on this bind**: tick modifiers and **Attach Selected To Bind** / **Detach Selected From Bind**, or create
one (**Create a modifier**: name, device and input or **Record Modifier Input**, **Invert** for a switch that is
"on" when released). With more than one input on the bind, pick one in the **Input** list first, or **Every input** for
all of them. Its **x** closes it down to the title line (remembered); **Show** opens it again.

**Axis response: curve, dead zone, saturation** (axis relations only; it opens by itself when you pick an axis, and
stays closed for the next axis once you close it), see below. **Detent mode** (throttles with an
afterburner detent), see below. **Bind behavior (advanced)**: inverted, slider, double tap. **Unbind an input
everywhere (advanced)**: free one physical input in the whole profile.

## Axis curves per game and aircraft

![The axis response panel: Applies to, curve, parameters](shot:binds-axis-tuning)

Four layers: the device axis curve, the relation curve, one per game, or one for the aircraft you tick. An aircraft
uses its own curve, else its game's curve, else the relation curve, else the device axis curve.

```mermaid
flowchart TD
  D["Device axis curve<br/>(the physical axis, e.g. JOY_Z of your throttle)"] --> R["Relation curve<br/>(this relation, every game)"]
  R --> G["Game curve<br/>(DCS, IL-2 Korea ...)"]
  G --> A["Aircraft curve<br/>(DCS: the aircraft you tick)"]
%% caption: The four layers. Each one inherits the one above it until it gets a curve of its own: the aircraft curve wins over the game curve, the game curve over the relation curve, the relation curve over the device axis curve.
```

**Applies to** lists them with checkboxes:

| Row | Example | Used for |
|---|---|---|
| Device axis curve | JOY_Z · Throttle | every relation bound to this physical axis that has no relation curve of its own: set a dead zone for a worn axis once, every relation on it gets it. Dead zone, saturation and curve only; invert and slider stay per relation |
| Relation curve | | every game and aircraft of this relation without its own curve (up to 2.7.9 this row was called "Default curve", up to 2.6.5 "All games") |
| A game | DCS, IL-2 Korea | every aircraft of that game in this relation without its own curve |
| An aircraft (DCS) | AH-64D BLK.II CPG | that aircraft only |
| A game family | MSFS family (MSFS 2024, MSFS 2020) | both games together; shown only when the relation has two of them (or a curve for the family is stored) |

Next to each row stands what it uses today: **own curve**, **same as ...** (aircraft whose own curves are identical),
**inherits from DCS** / **inherits from Relation curve** / **inherits from Device axis curve** (no curve of its own; a
change there changes it too). Its tooltip says the same in a sentence. A relation curve that is a straight line
inherits the device axis curve; the device axis curve row says **none: a straight line** while the axis has none. A mark in front tells at a glance where it comes from:

| Mark | Means |
|---|---|
| **set by you** (blue) | the row has a curve of its own |
| no mark, text in italics | inherited: it uses its game's curve, the relation curve or the device axis curve |
| **detent mode** (green) | detent mode bends the relation curve for this aircraft |
| **blocks detent mode** (orange) | an own curve (its own or its game's) wins, so detent mode is off for it |

The line at the top sums it up for the whole relation, e.g. "Now: F-5E Tiger II: detent mode (bends the relation
curve)"; with the section closed it stands under its title. Only DCS has a row per aircraft: it is the only game whose curves are written per aircraft. The DCS
row means this relation's DCS aircraft listed under it, not all of DCS; with a curve of its own it says **own curve, for
the aircraft below without one**.

**Games on the virtual Xbox pad** (ACE COMBAT 8, Hell Let Loose: Vietnam, any game set to Xbox pad on the
[[gui:vjoy|Virtual Joystick]] page) get no export, so JoyPro applies their curve itself on the pad; the panel says so
in bold. Their invert never comes from DCS: it is the game's own (tick only that game and save), else the game's pad
convention (ACE COMBAT 8's pitch is reversed by default).

**What is ticked when you open a relation:** the aircraft that use DCS's curve (for a fresh relation: all of them).
Aircraft with their own curve stay unticked, so a save does not overwrite them by accident. The rows you last saved
for this relation come back instead, also after a restart, with their curve shown.

**What Save does** is written above the buttons:

- all the aircraft that use DCS's curve ticked (the default): "Save stores it for DCS: all 5 aircraft listed here." The
  curve is stored once for DCS, not once per aircraft, so these aircraft keep following DCS's curve later;
- some of them: "Save stores it for these aircraft (3 of 5): ...". Each ticked aircraft gets this curve as its own,
  in one step;
- an aircraft that has its own curve ticked as well: a line in orange says "This replaces the own curve of ...". With
  DCS's curve it then follows DCS again; ticked among a few aircraft it gets the curve shown;
- the device axis curve, the relation curve, a game without aircraft rows, a family: that one row.

Several aircraft can be ticked together; any other row is ticked alone. Ticking aircraft one by one never ticks DCS by
itself while one of them is left out: one aircraft ticked gets its own curve, even when it is the only one that used
DCS's curve. Only when you tick all of them does the DCS row tick too. When the ticked aircraft have different
curves today, the line above says so and shows the first ticked one's curve; nothing is merged. **Curves now (click to
tick)** groups the aircraft by the curve they share ("AH-64D BLK.II CPG, AH-64D BLK.II Pilot, Ka-50 III: same curve",
"SA342 Copilot, SA342 Pilot: inherits from DCS"); a click ticks that group.

The panel shows the curve in blue and the curve it inherits as a dashed orange line while the curve shown is not its
own. Each game has its own kind of curve (DCS: dead zone, saturation X/Y, curvature or an 11-point user curve; IL-2:
its own sensitivity and dead zones; X-Plane: free curve points), so the sliders on the right change with the row. When
a game falls back to the relation curve, JoyPro fits that game's parameters to it as closely as the game can
express it.

Drag the white points to shape the curve, or use the sliders. Every setting also has a number box with its range
next to it: type the exact value, or press Up / Down (Shift: ten steps) or turn the mouse wheel over the box you are
in. A number outside the range goes back to its nearest end when you press Enter or leave the box, and the line under
the box says so. The **user curve** has 11 number boxes, one per 10 % of stick travel (0 % ... 100 %), in step with
the white points on the curve.

**The numbers are in each game's own units**; the line above the boxes says which. For DCS (and the base) they are the
ones of DCS's own axis tune dialog: dead zone, saturation X/Y and the user curve points 0 .. 100, curvature
-100 .. 100, so you type 8 for a dead zone of 8. Your profile and the export keep what DCS's files keep (0.08), and
a value with more decimals stays exact until you change it. Falcon BMS has the launcher's steps 0 .. 3, FSX 0 .. 127,
and so on.

Edits preview at once (also with the live position of your stick as a dot); **Save** stores them for the ticked rows,
in one step (one Ctrl+Z). **Use the game's curve again** removes the own curve of the ticked aircraft (for a game:
**Use the relation curve again**, for the relation curve: **Use the device axis curve again**), also in one step. **Reload** reads them again.

**When Save is off, the page says why.** The curve of an aircraft that detent mode bends (mark **detent mode**) is
shown as the game gets it and cannot be saved here: a curve saved for it would win over detent mode and switch it off
for that aircraft. An orange line above the buttons says so, with **Edit the relation curve instead**: it ticks
**Relation curve**, the curve detent mode bends, and **Save** stores it. When an own curve keeps detent mode off for the
ticked aircraft (mark **blocks detent mode**), the line offers **Hand ... to detent mode**: it removes that own curve in
one step (one Ctrl+Z), and detent mode bends the relation curve for it again. **Use the game's curve again** only shows
while a ticked row has an own curve to remove.

**Copy to another axis...** puts the same settings on another bound axis in one step, e.g. Thrust Left to Thrust
Right: pick the axis, tick **Copy invert too** only if both should invert alike, then **Copy**. It goes to the same
games or aircraft of the other axis (the ticked ones); one Ctrl+Z takes it back.

**Follow the curve of** keeps two levers on one curve for good, e.g. a dual throttle: pick Thrust Left on Thrust
Right and press **Follow**. Thrust Right then uses Thrust Left's relation, game and aircraft curves and its detent
mode settings; a change saved on either of them changes both. Each lever keeps its own **invert** (left and right
often differ), its own detent calibration and its own device axis curve: when the curve it follows has no relation
curve of its own, each lever inherits its own device axis curve. A box at the top of the panel says "Follows the
curve of Thrust Left", with **Stop following**: Thrust Right keeps a copy of the curves it followed, in one step
(one Ctrl+Z). The lever that is followed says "Followed by Thrust Right". A curve that follows another cannot be
followed itself; if the lever others follow starts to follow another one, they go along. When the curve it follows is removed or renamed away, the box turns orange and the lever
uses its own curves again until you pick another one; an import that brings in only one of the two says so as a
warning. Engine: [[cli:binds tuning link]], [[cli:binds tuning unlink]].

## Detent mode: one throttle for all aircraft

A throttle with an afterburner detent used to need one throttle relation per afterburner position. In detent mode
**one** throttle relation serves every aircraft: JoyPro bends the curve per aircraft so your throttle's detent is
exactly where that aircraft's afterburner starts (F-16C at 77 %, F-14 at 70 %, ...). Resting in the detent stays below
the afterburner, also a little past it (the detent band, 2 % of the travel: the yellow strip in the curve); pushing
further lights it. A left and a right lever give the same throttle at the same place relative to their own detent, so
both engines stay out of the afterburner together. The curve never falls while the lever goes forward, even where the
relation's own curve dips.

- **The calibration belongs to the device axis.** Every throttle relation on that axis shares it; a left and a right
  lever are separate axes, each with its own. The line under the buttons says whether this axis is calibrated, and its
  values.
- **Without a calibration** detent mode changes nothing on that axis: every aircraft keeps the relation's curve. The
  calibration is part of the profile, so Undo or a restored version can bring back the state before you made it.
- **Why "full power at the detent" is on by default:** an aircraft without afterburner has nothing behind the detent, so
  it reaches full power there; otherwise you would have to push through the detent for the last part. Untick it and its
  curve runs over the whole travel.

**At a glance:** the section's title line says whether detent mode works and for which aircraft ("Active for F-5E Tiger II",
"Off", "On, not calibrated yet"), also while it is closed. Inside, the line at the top says the same in full: "Active on this axis: 1 (F-5E Tiger II)", with "blocked: 1 (own curve)" and **Hand them to detent mode** when an own curve
keeps an aircraft out. There is no separate apply button: every change here is saved in your profile at once (Ctrl+Z
undoes it), and the next export writes it to the game.

**Two levers** (Thrust Left and Thrust Right): when the other lever has no detent mode yet, the top line offers **Same
for ...** (the other relation's name): it gets the same detent mode in one step, with this lever's calibration until you calibrate
it there. Once both work, the line says "detent mode is on there too".

1. **Step 1: calibrate the detent.** **Calibrate detent...**: move the throttle to idle, then to the detent, then fully
   forward, then (optional) behind the idle detent (cut-off). **Confirm** each position; JoyPro reads the axis live.
   **Save calibration**. The line above the button turns green with the values once the axis is calibrated.
2. **Step 2: switch detent mode on.** Tick **Detent mode on**.
3. Already have one throttle relation per aircraft? **Merge my throttle relations...** shows a plan per device axis
   with every throttle relation of that axis ticked. Untick the ones to keep apart (a helicopter collective, a
   propeller aircraft): they stay as they are, with their own curve and their own detent settings, and the plan is
   made again for the ticked ones. **Merge** joins the ticked ones into one relation in detent mode; **Undo merge**
   takes it back.

The aircraft groups below show where each group's afterburner starts and where that number comes from; type your
own value and **Set**, or **Game data** to go back. **No afterburner** on a group gives those aircraft full power (or
full collective) at your detent. **Copy detent mode to another axis...** gives the other lever (Thrust Left from Thrust
Right) the same detent mode in one step.

- **Where the afterburner starts in the graph:** when detent mode bends the curve shown, the graph marks your device's
  detent as a dashed line and the afterburner range of the game's throttle as an orange band.
- **Dead zone:** a dead zone on the relation curve (or the device axis curve it inherits) works at the idle end of the travel, before the bend. The first part
  of the travel stays at zero, resting in the idle detent always gives the aircraft's idle (never the cut-off), and the
  detent still lights the afterburner at the right point.

:::ingame Detent mode in the game
In every exported aircraft the throttle reaches the afterburner exactly at your device's detent. DCS gets a per
aircraft curve (dead zone and saturation, or the user curve), X-Plane curve points; games with one curve for every
aircraft get what most of the relation's aircraft need, and the export lists the rest.
:::

## Tips

- Ctrl+Z undoes every bind change, also after a restart ([[gui:header|History]]).
- A bind on a device that is not connected stays; the card shows it greyed and the export still writes it.
- **Replace the selected bind's device...** (More) moves every bind of that device to another one, input by input,
  with a preview: for a new stick of the same kind or one that got a new id.
- The same button on two relations is allowed; the [[gui:check|Check]] tells you where that means two jobs in one
  aircraft.

## Same search and filters as Relations

The Binds and Relations pages share what you look at: the search, the filters (groups, games and aircraft, devices,
bound or not, axis or button) and the open relation go along when you switch between the two pages, both ways, also
with another page in between. Each page keeps its own sort.

## JoyPro 1 relation windows

![The Binds page in the JoyPro 1 mode: New relation, Edit relation..., Add action... and Delete relation over the list](shot:binds-jp1)

With **Settings > Simpler views > JoyPro 1 relation windows** the Relations page is gone and the Binds page does it all,
as in JoyPro 1. Over the list:

- **New relation** opens a window for a new relation: type its name, pick Button or Axis, search an action and press
  **Add**. The first action makes the relation.
- **Edit relation...** opens the selected relation in a window of its own: its name, groups, bind and actions, with
  **Remove**, **Aircraft...** (DCS) and the action search. A double-click on a bind does the same. Several windows can
  be open while you keep working in the main window; opening the same relation again brings its window to the front.
- The action search in the window has filters: the game, its aircraft (DCS), the category and **Only free** (actions no
  relation uses yet). With a game chosen and nothing typed, the list shows all of its actions. **Clear filters** goes
  back to every game; a new window starts with the filters you used last.
- A DCS row of the search shows how many aircraft have the action; a click lists them with a tick each (**All**,
  **None** and more). **Add** puts in only the ticked aircraft. **Aircraft...** on an action of the relation shows the
  same ticks, the relation's aircraft ticked; **Apply** keeps the ticked ones.
- **Add action...** opens the relation of the selected bind with the cursor in the action search: the control first,
  then what it does.
- **Delete relation** always asks first ('Delete the relation "X"?': the relation and its bind leave the profile).

![A relation in a window of its own: name, groups, bind, its actions and the action search](shot:relation-window)

The same is in the right-click menu of a bind. Every change is in the profile's history: Ctrl+Z (also in a relation
window) undoes it. The windows follow the profile and close when their relation is deleted or the profile is closed.

## More inputs

A relation can be on more than one input, each with its own device, modifiers and axis curve (the same grip on two
bases, a second fire button). The card shows **+1** (the other inputs in its tooltip), and the selected relation has the
panel **More inputs**:

- **Record another input** / **Add the input picked by hand**: one more input of this relation.
- **Make main**: that input becomes the main input (games that keep one input per action get the main input).
- **Remove**: takes the input off.
- Each input is in a relation only once. If you record one of these inputs as the main input, it leaves this list.
- **Copy every bind of a device to another device**: pick the **First device** and the **Second device**, **Preview**
  shows which input goes where (matched like Replace device), **Copy** adds them in one step (Ctrl+Z undoes it). The
  first device keeps its binds.

Exports write every input where the game can hold several per action and name the relations where it cannot
([[page:flows/export.html|Export]]). Details and the table per game: docs/multi-bind.md. A relation with one input is
exactly as before; there is no setting to switch on (until 2.6.5 it was Settings > Experimental).

Every page finds a relation by any of its inputs: **Follow input** and the HUD on a press of the second stick, the
Layout page's picture and tables, the **Devices** filter of this page and of the Relations page, the search with the scope
**Everything** ("MOZA" finds the relations with an input on it), the Check page and Replace/Remove device. For an axis with several inputs the
section **Axis response** has an **Input** list at the top: each input has its own curve, dead zone and saturation; pick
the one to tune (the main input is input 1).
:::

:::layer technical
## Behind the page

View model: `MainWindowViewModel.cs` (bind list, record, set/clear, modifiers), `MainWindowViewModel.AxisTuning.cs`
(curve, live preview with the linked `engine/AxisTuning.cs`), `MainWindowViewModel.AxisTuningAppliesTo.cs` (the
"Applies to" ticks, the save plan, groups, remembered ticks), `MainWindowViewModel.Detent.cs`,
`MainWindowViewModel.AutoAssign.cs`, `MainWindowViewModel.LayoutWithAi.cs`, `MainWindowViewModel.LayoutWorkspace.cs`
and `MainWindowViewModel.VisualAssign.cs` (bind on the picture), `MainWindowViewModel.LiveInput.cs` (follow input),
`MainWindowViewModel.BindPeek.cs` (What it does), `MainWindowViewModel.MoveAction.cs`.

**Record input** from the click to the saved bind:

| # | Who | What happens |
|---|---|---|
| 1 | You | Press **Record input**. |
| 2 | Binds page | Starts the capture service (DirectInput, `CaptureNextAsync`): axis or button mode, time limit, warm-up, threshold. |
| 3 | You | Press a button or move an axis. |
| 4 | Capture service | Reports the device and the input (for example `JOY_BTN22`). |
| 5 | Engine | `binds set "Gear Up/Down" --device ... --input JOY_BTN22` saves the bind (profile autosave, history version). |
| 6 | Binds page | `binds list` refreshes the cards. |

- **Capture**: `Services/JoystickCaptureService.cs` polls DirectInput; `Services/RecordButtonTracker.cs` takes only
  transitions, never a button that was already pressed when recording started (unless "Also take a button that rests
  pressed" is ticked). Analog keyboards' axes are ignored unless allowed in Settings > Devices. Details:
  [[doc:ui/live-input|Live input]].
- **Binds**: [[cli:binds list]], [[cli:binds show]], [[cli:binds set]] (device, input, `--inverted`, `--slider`,
  `--curvature`, `--deadzone`, `--saturation-x/-y`, `--double-tap`), [[cli:binds clear]] (`--input-only` for
  Clear Input), [[cli:binds unbind]], [[cli:binds import]] / [[cli:binds export]] (JSON).
- **Modifiers**: [[cli:binds modifier add]], [[cli:binds modifier remove]], [[cli:binds modifier list]].
- **Axis tuning**: [[cli:binds tuning show]], [[cli:binds tuning set]] (`--scope plane:DCS:F-16C_50` |
  `game:IL2Korea` | `family:il2` | `base`, `--param key=value`, `--curve-points`), [[cli:binds tuning clear]]. Stored
  per bind as `TuningOverrides` (scope -> `inv=0;sl=0;dz=0.05;sx=1;sy=1;cv=0.2`). Reference: [[doc:axis-curves]].
- **Detent mode**: [[cli:binds detent show]], [[cli:binds detent set]] (`--on/--off`, `--no-ab full|linear`),
  [[cli:binds detent calibrate]] (`--idle --detent [--full] [--cutoff]`, stored per device axis),
  [[cli:binds detent merge]] (plan; `--apply` merges as one history version). Gate data: `DB\Detents\throttle-gates.json`.
- **Auto Assign**: [[cli:devices kb]] (identify, list, show), [[cli:relations auto-assign]] (`--dry-run` for
  Preview, `--explain`, `--overwrite [--include-missing]`, `--relation`, `--max-modifiers`, `--add-device`,
  `--ignore-device`).
- **Lay out with AI**: [[cli:arrange ask]], [[cli:arrange apply --proposal]], [[cli:arrange prefs]].
- Every changing command runs with the profile, saves it and adds one version to the profile history (Undo).
:::

<!-- entry: GoRelationsCommand -->
Shown when the profile has no relations yet: opens the [[gui:relations|Relations]] page, where you make relations
(or let JoyPro build them) before you can bind anything.

<!-- entry: RefreshBindsCommand -->
Reads the profile's binds again (`engine binds list`, and the relations first when none are loaded) and rebuilds the
cards. Use it after you changed the profile outside this window (engine command, another JoyPro).

<!-- entry: ShowSelectedBindCommand -->
Prints everything about the selected bind into the Output panel: device, input, modifiers, axis settings and the
relation's actions (`engine binds show`; for a relation without a bind `engine relations show`). Changes nothing.

<!-- entry: click:ImportBindsJsonClicked -->
Picks a binds JSON file (made by **Export Binds JSON...** or `engine binds export`) and asks first: the file's binds
replace all binds of the profile, and relations without a bind in the file lose theirs (`engine binds import
--replace`). One undo step. In the game: the imported buttons are written at the next export.

<!-- entry: click:ExportBindsJsonClicked -->
Saves every bind of the profile (relation, device, input, modifiers, axis settings) as a JSON file
(`engine binds export`), for a backup, to share a layout or to edit with other tools. The profile does not change.

<!-- entry: SaveProfileCommand -->
Saves the profile now (Ctrl+S). JoyPro saves by itself after every change; this writes pending edits at once and
writes the file again (`engine profile save`).

<!-- entry: MergeProfileCommand -->
Adds the profile picked under **Add another profile...** in the profile bar to the open one: its relations, binds and
modifiers (`engine profile merge`). Asks first; with the same relation in both, the merge mode decides whose wins. A
copy of your profile is kept next to it before the merge.

<!-- entry: UndoLayoutCommand -->
Shown after **Apply** in Lay out with AI: takes the whole applied layout back in one step (the binds, curves and
settings are as before; the same as one Ctrl+Z).

<!-- entry: bind:IsSelected -->
The tick of one item in a list: in **Lay out with AI** one proposed change (only ticked changes are applied); in the
modifier list of **Modifiers on this bind** one modifier to attach, detach or delete.

<!-- entry: SearchAutoAssignCatalogCommand -->
Searches JoyPro's device catalog (about 320 sim devices) for the text typed next to it, for example "Orion"
(`engine devices kb list <text>`). Pick a result to add it as a device that is not connected.

<!-- entry: AddAutoAssignCatalogDeviceCommand -->
Adds the picked catalog device to Auto Assign as a device that is not connected yet: its binds go on a placeholder
device that you exchange for the real one once it is plugged in (`--add-device`).

<!-- entry: CloseAutoAssignLayoutCommand -->
Closes the device layout shown by **Layout** / **Show Layout** (what JoyPro knows about each input of that device).

<!-- entry: RemoveAutoAssignAddedDeviceCommand -->
Takes an added (not connected) catalog device out of Auto Assign again; nothing is placed on it.

<!-- entry: bind:AutoAssignIncludeMissing -->
With **Re-assign bound relations**: also moves the binds of devices that are not connected now onto the connected
devices. Off (default), binds on unplugged devices stay where they are (`--include-missing`).

<!-- entry: PreviewAutoAssignCommand -->
Shows every assignment Auto Assign would make, in plain words ("Hat 1 down (TMS hat down)"), and what stays free and
why. Nothing changes (`engine relations auto-assign --dry-run`).

<!-- entry: ApplyAutoAssignCommand -->
Makes the assignments (`engine relations auto-assign`) as one undo step and reloads the relations and binds. In the
game: the placed relations are on those buttons after the next export.

<!-- entry: FreeSelectedLayoutMarkerCommand -->
Bind on the picture: frees the selected input under the picked modifier combination, so no relation is bound there
any more (`engine binds clear`). The marker turns grey ("free"). In the game: that button does nothing there after the
next export (with Replace on my devices).

<!-- entry: RecordNextInputCommand -->
<!-- easy: Pick a game control first. Then click this, and press a stick button. -->
Shows once a game control is picked in the list: it waits for the next input on any device (6 s by default) and binds it to the selected relation at once
(`engine binds set`). Press one button; for a stick axis, move it all the way. An axis relation takes only an axis
moved past the threshold (30 %), a button relation only a button or hat that changes state. If you selected another relation while it waited, the input is kept in the fields
and **Set Bind** applies it. In the game: after the export that button does the relation's actions.

<!-- entry: CancelRecordInputCommand -->
Stops a running Record; nothing is bound.

<!-- entry: ClearModifiersFromSelectedBindCommand -->
Removes every modifier from the selected bind (`engine binds modifier remove --all`); the input stays. With several
inputs, the **Input** list says which one. In the game:
the button then works without holding a shift button.

<!-- entry: SetSelectedBindCommand -->
Binds the selected relation to the device and input chosen by hand, with the behaviour flags of **Bind behavior**
(`engine binds set`). One undo step.

<!-- entry: RefreshQuickBindOptionsCommand -->
Reads the connected devices and their inputs again (`engine devices list`, `engine devices inputs`) and refills the
device and input lists, for example after you plugged in a stick.

<!-- entry: ClearSelectedBindCommand -->
Removes the selected relation's bind (`engine binds clear`): input, modifiers and axis settings on it. The relation
and its actions stay. In the game: after the export the relation is on no button.

<!-- entry: OpenModifierManagerCommand -->
Opens the [[gui:modifiers|Modifiers]] page: every modifier of the profile, where it is used, rename and delete.

<!-- entry: ApplySelectedModifiersToBindCommand -->
Attaches the ticked modifiers to the selected bind (`engine binds modifier add`). With several inputs, the **Input**
list says which one, or every input (`--bind <n>|all`). In the game: the button only does
the relation while those modifiers are held (or switched on).

<!-- entry: DetachSelectedModifiersFromBindCommand -->
Takes the ticked modifiers off the selected bind, or off the input picked in the **Input** list (`engine binds modifier
remove`); the modifiers themselves stay in
the profile.

<!-- entry: TakeMainModifiersCommand -->
More inputs: shows when an input works without a modifier the main input needs. Gives this input the main input's
modifiers (`engine binds extra set <relation> <n> --copy-modifiers true`). In the game: that button then needs the same
shift button held, as the main one does.

<!-- entry: RefreshModifiersCommand -->
Reads the profile's modifiers and binds again (`engine binds modifier list`) and refreshes the modifier lists.

<!-- entry: bind:ModifierCreateInverted -->
Makes the new modifier inverted: it counts as held while its input is **released** (for a switch whose resting
position should be the "shifted" state).

<!-- entry: RecordModifierInputCommand -->
Waits for the next button or key (keyboard included) and fills it in as the new modifier's device and input. Nothing
is created until **Create Modifier**.

<!-- entry: CreateModifierOnSelectedBindCommand -->
Creates the modifier (name, device, input, invert) and attaches it to the relation chosen under "On relation" (or
keeps it as a temporary modifier until it is attached). Warns and stops when that input is already another
modifier. Engine: `engine binds modifier add`.

<!-- entry: DeleteSelectedModifiersEverywhereCommand -->
Deletes the ticked modifiers from every bind of the profile (`engine binds modifier remove` per relation). In the
game: those binds work without the shift button after the next export; binds that only differed by the modifier now
share one button (the Check shows it).

<!-- entry: ClearModifierSelectionCommand -->
Unticks every modifier in the list.

<!-- entry: ReloadAxisTuningCommand -->
Reads the selected axis relation's curves again from the profile (`engine binds tuning show`: what each game and
aircraft uses, the curve shown) and drops unsaved edits of the panel.

<!-- entry: bind:IsOn -->
A switch among a curve's parameters: **Invert** (the axis works the other way round) or **Slider** / "One-sided axis"
(throttle, brakes: no centre). Saved with **Save** as `--inverted` / `--slider`. In the game: the
axis's invert and slider settings of that game.

<!-- entry: SaveAxisTuningCommand -->
Stores the curve shown for the ticked rows, in one engine run (one Ctrl+Z): the line above the button says what it does.
Not while detent mode makes the curve of the ticked aircraft (the button is off then; the orange line above says why and
offers **Edit the relation curve instead**).
All the aircraft that use DCS's curve ticked: DCS's curve (`engine binds tuning set --scope game:DCS`, ticked aircraft
with an own curve lose it in the same run with `--clear-scope`); some of them: a curve per aircraft (`--scope` once
each). For the relation curve it also updates the bind's own axis values; the device axis curve row stores the curve of
the physical axis (`--scope device`). The ticks are remembered for the relation. In the game:
the next export writes this curve into the game's axis settings for those aircraft, that game or family.

<!-- entry: bind:IsChecked -->
Axis response, **Applies to**: ticks where the curve shown is saved. Several aircraft of a game can be ticked together;
the game's row ticks the aircraft that use its curve (aircraft with an own curve stay unticked); ticking aircraft one by
one ticks the game's row only when all its aircraft are ticked; any other row is ticked alone. In the detent merge
helper the same checkboxes pick the relations to merge. The text next to it says what the row uses today; nothing is stored until **Save**.

<!-- entry: TickAxisTuningGroupCommand -->
Axis response, **Curves now**: ticks the aircraft that share this curve (or the ones that use the game's curve) and
shows their curve. Nothing is stored until **Save**.

<!-- entry: bind:DetentOn -->
Switches detent mode on or off for this throttle relation (`engine binds detent set --on/--off`). On: per aircraft
the curve is bent so your device's detent is where that aircraft's afterburner starts. In the game: after the
export, the afterburner starts exactly at the detent in every aircraft.

<!-- entry: EditDefaultCurveInsteadCommand -->
**Edit the relation curve instead** (the orange line above a greyed **Save**): ticks **Relation curve**, the curve detent
mode bends for these aircraft, so you can change it and save it. Nothing is stored before **Save**.

<!-- entry: HandAxisTuningToDetentCommand -->
**Hand ... to detent mode** (the orange line above **Save**): removes the own curve that keeps detent mode off for the
ticked aircraft, in one step that one Ctrl+Z takes back ([[cli:binds tuning clear]]). In the game: after the next
export detent mode bends their curve again.

<!-- entry: HandDetentAircraftCommand -->
**Hand them to detent mode** (detent mode's top line): removes the own curves that keep detent mode off for the aircraft
counted as "blocked", in one step that one Ctrl+Z takes back ([[cli:binds tuning clear]]). In the game: after the next
export the afterburner starts at your detent for them as well.

<!-- entry: CopyDetentToPairCommand -->
**Same for ...** (detent mode's top line, a left and a right lever): the other lever gets the same detent mode in one
step, with this lever's calibration until you calibrate it there ([[cli:binds detent copy]] `--calibration`). One Ctrl+Z
takes it back.

<!-- entry: ReloadDetentCommand -->
Reads the relation's detent settings, calibration and aircraft groups again (`engine binds detent show`).

<!-- entry: ConfirmDetentWizardStepCommand -->
Calibration: takes the throttle's live position for the shown step (idle, detent, full, cut-off) and goes to the
next step. Refuses positions that cannot be right (the detent at idle, "full" not beyond the detent).

<!-- entry: SkipDetentWizardStepCommand -->
Calibration: skips the optional step (full travel, or the cut-off behind idle for a throttle without one).

<!-- entry: SaveDetentWizardCommand -->
Stores the calibration for this device axis (`engine binds detent calibrate --idle --detent ...`). Every throttle
relation on that axis uses it.

<!-- entry: BackDetentWizardStepCommand -->
Calibration: back to the previous step to take that position again.

<!-- entry: CancelDetentWizardCommand -->
Closes the calibration without saving; the old calibration stays.

<!-- entry: ApplyDetentMergeCommand -->
Merges the ticked throttle relations of this proposal into one relation in detent mode (`engine binds detent merge
--relations ... --apply`); unticked ones stay apart:
the first relation keeps its bind and curve, gets the other relations' aircraft (each with its old afterburner point)
and the others are removed. One history version.

<!-- entry: UndoDetentMergeCommand -->
Puts the profile back to the version the merge was made on: the throttle relations are as before (Redo or the
history brings the merge back).

<!-- entry: CloseDetentMergeCommand -->
Closes the merge helper; merges already made stay.

<!-- entry: bind:BindInverted -->
Axis only: the axis works the other way round. Saved with **Set Bind** (`--inverted`). DCS and IL-2 store it per
axis bind; other games get it through the axis tuning. Set it as DCS needs it: JoyPro turns it into each game's own
direction, so one throttle relation gives more thrust with the lever forward in every game. A game's export says when
a throttle has its lever the other way round than your other throttle relations on it.

<!-- entry: bind:BindSlider -->
Axis only: a one-sided axis without a centre (throttle, brake, slider). Saved with **Set Bind** (`--slider`). In the
game: DCS's "Slider" option, IL-2's one-sided axis.

<!-- entry: bind:BindDoubleTap -->
Marks the bind as a double tap. Kept in the profile only (no game reads it from JoyPro's export); useful as a note
for cheat sheets and for virtual functions.

<!-- entry: bind:UnbindAll -->
With **Unbind**: frees the input in every relation that uses it. Off: only when exactly one relation uses it, so
nothing shared is removed by accident (`--all`).

<!-- entry: UnbindInputCommand -->
Frees the typed physical input (device optional: empty = that input on any device; game optional) in the whole
profile (`engine binds unbind`). In the game: no relation is on that button after the next export.

<!-- entry: bind:FollowInputOnBinds -->
**Follow input**: press a button or move an axis a long way and the list jumps to its relation; press it again for the
next relation on it (without modifiers first). Not while recording or typing. On by default; the same setting as on
the Relations page and in Settings > Binds, kept across restarts.

<!-- entry: SearchIdleInputCommand -->
The card of a pressed control that nothing is bound to (**Follow input** on): type what the control should do; Enter or
**Search** looks in every game, for buttons or axes as the control is one. Engine: [[cli:relations search]].

<!-- entry: AddIdleInputActionCommand -->
The card of a free control: **Add** makes a relation named after the action, with this action, bound to the pressed
control, and selects it; **What it does** then takes more actions, **Modifiers** the modifiers. One undo step. Engine:
[[cli:relations add]]. In the game: after the next export the control does this action.

<!-- entry: CloseIdleInputCommand -->
The card of a free control: **Close** takes the card away; the control stays free. It also goes when you press a control
that is bound, unless you typed something into its search.

<!-- entry: OpenMoveActionForBindCommand -->
Right-click on a bind card: opens **Move to another button** with every action of the relation to pick from. Only the
picked action (with its aircraft) moves to the new input you press or pick; the other actions stay on this one. One
undo step. Engine: [[cli:relations item move-to-input]].

<!-- entry: ToggleVisualAssignModeCommand -->
**Visual assign**: shows the picture of your device with a marker on every button and axis in place of the editor, to
pick relations on it; the x on the picture closes it again.

<!-- entry: UnbindSelectedInputCommand -->
Takes the selected bind's input (device and input) off every relation that uses it, without a question first. The
relations and their actions stay; Ctrl+Z undoes it. Engine: [[cli:binds unbind]] `--all`. In the game: after the next
export that button does none of these actions.

<!-- entry: GoModifiersCommand -->
Opens the [[gui:modifiers|Modifiers]] page: the modifier library, where you rename and delete modifiers and see where
they are used.

<!-- entry: ToggleAutoAssignPanelCommand -->
Opens or closes **Put relations on my buttons automatically** (Auto Assign) on the Binds page; the first time it
detects your devices from the device catalog. Nothing changes before **Apply**. Engine: [[cli:devices kb]] `identify`.

<!-- entry: ToggleLayoutPanelCommand -->
Opens or closes **Lay out with AI** on the Binds page and reads the preferences this profile keeps
([[cli:arrange prefs]]). Say how you like your controls; JoyPro shows every change to binds, curves, force feedback
and vJoy before anything is applied.

<!-- entry: OpenSetupWizardCommand -->
<!-- easy: Sets up your stick, and you can choose every step. -->
Opens the [[gui:setup-wizard|Setup wizard]]: relations and binds for the games you watch in one go (device roles,
aircraft priorities, modifiers, how real), reviewed before anything changes. A wizard you closed before **Apply**
comes back as you left it.

<!-- entry: label:More -->
Opens the **More** menu: the three setup tools (Auto Assign, Lay out with AI, the Setup wizard), refresh the binds,
show the selected bind in the Output panel, replace the selected bind's device, import or export binds as JSON, save
and merge the profile.

<!-- entry: StartAutoAssignCommand -->
More menu: opens **Put relations on my buttons automatically** (Auto Assign) on the Binds page, also when every
relation is bound and its big button is hidden. Nothing changes before **Apply**.

<!-- entry: OpenLayoutPanelCommand -->
More menu: opens **Lay out with AI** on the Binds page, also when every relation is bound and its big button is
hidden. JoyPro shows every change before anything is applied.

<!-- entry: OpenReplaceDeviceCommand -->
More menu: opens the **Replace device** window with the selected bind's device as the old device. Pick the new one;
every bind moves input by input, with a preview you can change per input. **Move binds** asks first and keeps a copy
of the profile next to it; the move is one undo step.

<!-- entry: UseLayoutExampleCommand -->
Lay out with AI: adds this example to your text (after a comma when there is text already); edit it before
**Preview**.

<!-- entry: bind:LayoutAddMissing -->
Lay out with AI: also makes relations for the important functions of your games that the profile does not have yet,
placed with the rest, like the Setup wizard (`--add-missing`). Remembered.

<!-- entry: AskLayoutCommand -->
Lay out with AI: **Preview** shows what JoyPro understood (your preferences, and what it did not understand) and every
change, grouped and ticked. Without the local AI it reads English phrases like the examples. Nothing changes yet.
Engine: [[cli:arrange ask]].

<!-- entry: ApplyLayoutCommand -->
Lay out with AI: applies the ticked changes in one engine call, so one Undo (Ctrl+Z) takes all of them back; your
preferences are kept in the profile. Engine: [[cli:arrange apply]]. In the game: the new binds and curves are written
at the next export.

<!-- entry: DiscardLayoutCommand -->
Lay out with AI: forgets the preview; nothing changes. Your kept preferences stay.

<!-- entry: ClearLayoutPreferencesCommand -->
Lay out with AI: **Forget all** removes every preference this profile keeps and discards the preview. Your binds stay
as they are. Engine: [[cli:arrange prefs]] `clear`.

<!-- entry: RemoveLayoutPreferenceCommand -->
Lay out with AI: **Forget** removes this one preference (a kept one also from the profile) and discards the shown
preview; press **Preview** again for a new one. Engine: [[cli:arrange prefs]] `remove`.

<!-- entry: bind:AllSelected -->
Lay out with AI: ticks or unticks every change of this group of the preview; only ticked changes are applied.

<!-- entry: DetectAutoAssignDevicesCommand -->
Auto Assign: recognises the connected devices from JoyPro's device catalog again and lists them (with the grips to
pick where several fit a base). Your picked grips and **Leave out** ticks stay. Engine: [[cli:devices kb]] `identify`.

<!-- entry: bind:IsIgnored -->
Auto Assign: **Leave out** keeps this device out, so nothing is assigned to it (`--ignore-device`).

<!-- entry: ShowAutoAssignDeviceLayoutCommand -->
Auto Assign: **Layout** shows what JoyPro knows about each input of this device from the catalog (its grip when one is
picked), with its picture. Changes nothing. Engine: [[cli:devices kb]] `show`.

<!-- entry: ShowAutoAssignCatalogLayoutCommand -->
Auto Assign: **Show Layout** shows what JoyPro knows about each input of the catalog device picked in the search.
Changes nothing. Engine: [[cli:devices kb]] `show`.

<!-- entry: bind:AutoAssignKeepMyLayout -->
Auto Assign (on by default): relations go back on the control they had before, also after a device got a new id. Off:
JoyPro places them without your layout as a guide (`--no-style`). Remembered.

<!-- entry: bind:AutoAssignOverwrite -->
Auto Assign: lays out the binds on these devices again, also of relations that are bound already (`--overwrite`).
Keyboard, vJoy and disconnected devices stay unless you tick **Also move binds of devices that are not connected**.
Remembered.

<!-- entry: bind:AutoAssignOnlySelected -->
Auto Assign: assigns only the relations selected in the list (`--relation`); the others keep their binds and their
controls stay taken. Remembered.

<!-- entry: ExplainAutoAssignCommand -->
Auto Assign: **Explain Selected** shows why the selected relations get their control: their slot, their previous
control and the best candidates with their score and what occupies them. A preview: nothing changes. Engine:
[[cli:relations auto-assign]] `--explain --dry-run`.

<!-- entry: OpenVisualAssignInLayoutCommand -->
Visual assign: **Edit markers** opens this device on the Layout page in marker editing: move the markers onto the real
parts, use your own photo or the marker assistant.

<!-- entry: bind:WorkspaceShows3D -->
Visual assign, for devices with a 3D view: shows the device in 3D. Drag to turn it, the wheel zooms, a double click
resets; drop a relation on a part to bind it.

<!-- entry: SelectVisualAssignComboCommand -->
Visual assign: picks this modifier combination (none, one modifier, several) for the selected input; **Bind here**
then binds with it. Each row shows what the input does under exactly those modifiers.

<!-- entry: BindSelectedLayoutMarkerCommand -->
Visual assign: **Bind here** binds the relation picked in the side list (or on the left) to the selected input, with
the picked modifier combination. A relation that had this input loses it first. Axes go only on axes, buttons on
buttons. Engine: [[cli:binds clear]] `--input-only`, [[cli:binds set]]. In the game: after the next export that input
does the relation's actions.

<!-- entry: OpenBindPeekInRelationsCommand -->
What it does: **Open in Relations** opens this relation in the relation editor on the [[gui:relations|Relations]]
page, where you change its actions.

<!-- entry: ToggleBindPeekCommand -->
What it does: **Show** / **Hide** the relation's actions per game (title, aircraft, axis or button).

<!-- entry: ToggleBindPeekAddCommand -->
What it does: **Add action...** opens a search under the list, the same as in a relation window. While nothing is typed it
lists suggestions that fit this relation; type what the action does and press Enter or **Search** to look in every game.
**Close** hides the search again.

<!-- entry: SearchBindPeekActionsCommand -->
What it does: searches every game for actions of the relation's kind (button or axis) that fit the typed words; Enter
does the same. Engine: [[cli:relations search]].

<!-- entry: AddBindPeekActionCommand -->
What it does: **Add** puts the found action into the selected bind's relation; the list above shows it at once. One
undo step. Engine: [[cli:relations item add]]. In the game: after the next export that action is on this input too.

<!-- entry: RemoveBindPeekActionCommand -->
What it does: the bin **Remove** takes this action out of the relation. It asks first and names the action and the
relation; Ctrl+Z undoes it. Engine: [[cli:relations item remove]]. In the game: after the next export that action is no
longer on this input.

<!-- entry: ToggleExpandedCommand -->
What it does: the aircraft count of an action ("12 aircraft") shows or hides the names of its aircraft.

<!-- entry: OpenMoveActionForPeekCommand -->
What it does: **Move...** sends only this action (with its aircraft) to another input you press or pick; the
relation's other actions stay here. One undo step. Engine: [[cli:relations item move-to-input]]. In the game: after
the next export that action is on the new input.

<!-- entry: ClearSelectedInputCommand -->
**Clear Input** takes the input off the selected relation; the relation keeps its modifiers and axis curve. It asks
first and names the input. Ctrl+Z undoes it. Engine: [[cli:binds clear]] `--input-only`. In the game: after the next export the relation is on no
button.

<!-- entry: bind:RecordReleaseOfHeldButtons -->
Recording settings: Record only takes a button that changes state, so a button already pressed when recording starts
(the middle of a 3-way switch, a mode switch) never counts. Ticked, letting it go counts as that button. Kept across
restarts.

<!-- entry: bind:AxisTuningUseControlPoints -->
Axis response, for games with free curve points (X-Plane): replaces dead zone, saturation and curvature with a curve
of any number of stops: x = axis travel, y = output, both 0..1, x increasing. Stored with **Save**
(`--curve-points`).

<!-- entry: RemoveAxisTuningControlPointCommand -->
Curve points: removes this stop from the curve; at least two stops stay. Nothing is stored until
**Save**.

<!-- entry: AddAxisTuningControlPointCommand -->
Curve points: adds a stop in the middle of the widest gap, between its two neighbours. Nothing is stored until
**Save**.

<!-- entry: ClearAxisTuningCommand -->
**Use the game's curve again** (for a game: **Use the relation curve again**; for the relation curve: **Use the device
axis curve again**; for the device axis curve: **Remove the device axis curve**) removes the own curve of the ticked
rows without a question, all in one step: an aircraft then uses its game's curve, a game its family's or the relation
curve, the relation curve the device axis curve. The relation curve can only be cleared while the axis has a device axis
curve to inherit. Ctrl+Z undoes it. Engine: [[cli:binds tuning clear]] with `--scope` per row. In the game:
the next export writes the curve they use then.

<!-- entry: bind:DetentNoAbFull -->
Detent mode: ticked (the default), aircraft without afterburner get full power at the detent: they have nothing behind
it, and otherwise you would have to push through the detent for the last part. Off: their curve runs over the whole
travel. Saved in the profile at once (`--no-ab full|linear`). In the game: how far you
push those aircraft's throttle for full power.

<!-- entry: StartDetentWizardCommand -->
**Calibrate detent...** walks you through idle, the detent, full and (optional) the cut-off behind idle while JoyPro
reads the throttle axis live. Needs the relation bound to a device axis. Nothing is stored until **Save calibration**.

<!-- entry: OpenDetentMergeCommand -->
**Merge my throttle relations...** looks for per-aircraft throttle relations on one device axis and shows a merge plan
per axis. Untick relations to keep them apart. Nothing changes until **Merge**; **Undo merge** takes it back. Engine: [[cli:binds detent merge]].

<!-- entry: SetDetentGroupAbCommand -->
Detent mode, an aircraft group: **Set** gives every aircraft of the group the afterburner start you typed, in % of the
game's throttle (1..100); empty goes back to the game data. Engine: [[cli:binds detent set]] `--target`. In the game:
the afterburner starts at your detent for these aircraft.

<!-- entry: ResetDetentGroupCommand -->
Detent mode, an aircraft group: **Game data** removes your own afterburner values of these aircraft; they use the
start JoyPro's game data has. Engine: [[cli:binds detent set]].

<!-- entry: SetDetentGroupNoAfterburnerCommand -->
Detent mode, an aircraft group: **No afterburner** marks these aircraft as having none (a helicopter, a prop, a jet
without afterburner): they get full power, or full collective, at your device's detent. Engine: [[cli:binds detent set]]
`--target <game>:<plane>=full`; **Game data** takes it back. JoyPro's game data already knows the DCS helicopters.

<!-- entry: PrepareDetentCopyCommand -->
**Copy detent mode to another axis...** opens a small panel to pick another bound axis (Thrust Right offers Thrust Left
first). It copies detent mode itself: on/off, what aircraft without afterburner get, the margin and your own
afterburner values per aircraft. The other relation's curves stay as they are; its own curves for a game still win over
detent mode there. Use this rather than **Copy to another axis...** of the curve, which is off while detent mode makes
the curve shown.

<!-- entry: bind:DetentCopyCalibration -->
**Use this axis's calibration there until you calibrate it** (Copy detent mode): the calibration belongs to the device
axis, so a second lever needs its own. Ticked, the other axis borrows this one's while it has none; run **Calibrate
detent...** on it later for its exact detent. A calibration it already has stays.

<!-- entry: CopyDetentToAxisCommand -->
**Copy** in Copy detent mode to another axis: one step that one Ctrl+Z takes back. Engine: [[cli:binds detent copy]].
The status line says what the other axis still needs (a calibration, or an own curve that wins there).

<!-- entry: CloseBindModifiersCommand -->
The **x** of **Modifiers on this bind**: closes the panel down to its title line, so the axis response and the rest
of the page move up. JoyPro remembers it (also after a restart); **Show** opens it again.

<!-- entry: OpenBindModifiersCommand -->
**Show** on the closed **Modifiers on this bind** line: opens the modifier list of the bind again (remembered).

<!-- entry: PrepareAxisTuningCopyCommand -->
**Copy to another axis...** in the axis response: opens a small panel to pick another bound axis (the other side
first: Thrust Left offers Thrust Right). It copies the settings shown (dead zone, saturation X/Y, curvature or
the user curve, slider and the game's own settings) to the same games or aircraft of that axis (the ticked ones).

<!-- entry: FollowAxisTuningCurveCommand -->
**Follow** next to **Follow the curve of** in the axis response: this relation then uses the curve of the relation
picked (e.g. Throttle Right follows Throttle Left): its relation, game and aircraft curves and detent mode settings.
Invert, the device axis curve and the detent calibration stay this relation's own. One Ctrl+Z takes it back.
Engine: [[cli:binds tuning link]]. In the game: the next export writes the followed curve for both levers.

<!-- entry: StopFollowingAxisTuningCurveCommand -->
**Stop following** in the box "Follows the curve of ...": this relation keeps a copy of the curves it followed and
gets its own again, in one step (one Ctrl+Z). Engine: [[cli:binds tuning unlink]]. In the game: nothing changes
until you change one of the two curves.

<!-- entry: bind:AxisTuningCopyInvert -->
**Copy invert too** in Copy to another axis: off, the other axis keeps its own invert (left and right often differ
there); on, it gets this axis's invert as well.

<!-- entry: MakeExtraBindMainCommand -->
**Make main** (More inputs): this input becomes the relation's main input and the old main input becomes
an extra one. Games that keep only one input per action get the main input, so this decides which one they use. One
Ctrl+Z takes it back.

<!-- entry: RemoveExtraBindCommand -->
**Remove** (More inputs): takes this extra input off the relation, with its modifiers and its axis curve.
The main input and the relation's actions stay. One Ctrl+Z puts it back.

<!-- entry: RecordExtraInputCommand -->
**Record another input** (More inputs): press or move the input on any device; it becomes one more input
of the selected relation, next to the main one. If that input already carries another relation, the Check page lists it
as an input that does two things.

<!-- entry: AddPickedExtraInputCommand -->
**Add the input picked by hand** (More inputs): adds the device and input chosen in the pickers above as
one more input of the selected relation, for an input that is hard to record (a detent, a very light axis).

<!-- entry: bind:SelectedAxisTuningInput -->
**Input** (Axis response, shown for an axis relation with more than one input): which input the curve, dead zone and
saturation below belong to. Input 1 is the main input; each other input has its own curve per game and aircraft
(engine [[cli:binds tuning set]] with `--bind <n>`). Save, Clear and Reload act on the input picked here.

<!-- entry: RefreshCopyDevicesCommand -->
**Refresh Options** (Copy every bind of a device to another device): builds the two device lists again from the devices
of the profile's binds and the devices in the input picker, e.g. after a new bind.

<!-- entry: PreviewCopyToDeviceCommand -->
**Preview** (Copy every bind of a device to another device): lists every bind of the first device and the input of the
second device it would get, matched like Replace device (the same input ids for the same product, else by the part on
the device). Nothing changes yet; inputs that have no match are named.

<!-- entry: ApplyCopyToDeviceCommand -->
**Copy** (Copy every bind of a device to another device): adds the matched inputs of the second device as extra inputs
of the same relations, in one step that one Ctrl+Z takes back. The first device keeps all its binds.

<!-- entry: CopyAxisTuningToAxisCommand -->
**Copy** in Copy to another axis: writes the settings to the picked axis in one step, [[cli:binds tuning set]] for
the other relation with the same `--scope`s. One Ctrl+Z takes it back; this axis keeps its values.

<!-- entry: NewSimpleRelationCommand -->
JoyPro 1 relation windows only: opens a window for a new relation. Type its name, pick Button or Axis, search an
action and press **Add**: the first action makes the relation ([[cli:relations add]]).

<!-- entry: EditBindRelationCommand -->
JoyPro 1 relation windows only: opens the relation of the selected bind in a window of its own (a double-click on the
bind does the same). When it is open already, its window comes to the front.

<!-- entry: AddActionToBindRelationCommand -->
JoyPro 1 relation windows only: opens the relation of the selected bind with the cursor in its action search, to give
the control another action.

<!-- entry: DeleteBindRelationCommand -->
JoyPro 1 relation windows only: deletes the relation of the selected bind and its binds, always after a question.
Ctrl+Z brings it back. Engine: [[cli:relations mass delete]].

<!-- entry: bind:OnlyUnused -->
**Only free**, in a relation's window: the action search lists only actions no relation of the profile uses yet.

<!-- entry: ClearFiltersCommand -->
In a relation's window (JoyPro 1 relation windows): sets the action search back to every game, every aircraft and every
category and turns **Only free** off. Nothing in the relation changes.

<!-- entry: RenameCommand -->
Relation window: saves the typed name as the relation's new name ([[cli:relations rename]]).

<!-- entry: UndoCommand -->
Relation window: undoes the last change of the profile, the same as Ctrl+Z in the main window.

<!-- entry: RedoCommand -->
Relation window: does the last undone change again (Ctrl+Y).

<!-- entry: DeleteCommand -->
Relation window: deletes this relation and its binds after a question; the window closes. Ctrl+Z brings it back.

<!-- entry: SaveGroupsCommand -->
Relation window: saves the groups typed in the box (separated by commas) for this relation.

<!-- entry: ShowOnBindsCommand -->
Relation window: selects this relation on the Binds page of the main window, to record or change its bind there.

<!-- entry: OpenTuningCommand -->
Relation window, axis only: opens the axis tuning of this relation on the Binds page.

<!-- entry: UnbindCommand -->
Relation window: takes the bind off this relation after a question; the relation and its actions stay.

<!-- entry: label:Aircraft... -->
Relation window, DCS actions: shows the aircraft this action is for, to change them; **Apply** saves the list.

<!-- entry: label:Remove -->
Relation window: takes this action out of the relation (asks first). The last action cannot go: delete the relation
instead.

<!-- entry: label:Apply -->
Relation window: saves the changed aircraft list of a DCS action. At least one aircraft must stay ticked; to take
the action out for every aircraft, use **Remove**.

<!-- entry: SearchCommand -->
Relation window: searches the game commands that fit the relation (button or axis) for the typed words; Enter does
the same.

<!-- entry: label:Add -->
Relation window: adds the found action to the relation. In a new relation, the first **Add** makes the relation.

<!-- entry: CloseCommand -->
Relation window: closes the window. Every change is saved already.

<!-- entry: bind:RecordKeysAndMouse -->
<!-- easy: Tick it to record keys and mouse buttons too. -->
**Record keys and mouse buttons too** (off by default): Record then also takes a key or a mouse button, with the Ctrl,
Shift or Alt you hold. Left click, right click and the wheel count only on the field that appears. Whether a game gets your
keys is set per game on the Export page. JoyPro remembers the tick.
