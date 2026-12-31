---
title: Virtual Joystick
status: full
summary: The Virtual Joystick page: per game your real devices, your real devices plus virtual functions, one virtual vJoy joystick or a virtual Xbox pad; the fixed mapping table, HidHide, Start / Test / Stop, virtual functions with modes and chaining, the graph of all functions, Joystick Gremlin import and the live test.
---
Some games take only a few joysticks, pick up the wrong ones or mix up their order when you plug in another device.
In virtual mode JoyPro puts every axis, button and hat that a game's binds use onto **one virtual joystick** (vJoy),
or onto a **virtual Xbox 360 pad** for games that only read gamepads. The game sees one device whose inputs never
move; your profile keeps your real devices. On top, **virtual functions** do what Joystick Gremlin does: axis bands
as buttons, toggles, short/long press, shift layers, macros, modes.

Why you would use it:

- **One-device games** read only one or a few joysticks, or the wrong ones: set them to **vJoy** and they see one
  virtual joystick with all your inputs.
- **Xbox-only games** read no joystick at all: the **Xbox pad** turns your stick and throttle into a pretend Xbox
  controller.
- **DCS and other games with many devices**: one virtual stick whose inputs never move when you plug in, unplug or
  swap a device.
- **Keep your sticks as they are and add one virtual function**: **Native + functions** leaves every bind on your real
  devices, exactly as in Native, and adds only what you build on the Functions tab, for example one button that cycles
  through three outputs. Nothing is hidden, nothing else changes.

:::video vjoy-page "Virtual joystick: one device for picky games"
:::

![The Virtual Joystick page, Overview tab](shot:vjoy)

```mermaid
flowchart LR
  D["Your stick, throttle,<br/>pedals, panels"] --> J["JoyPro copies<br/>every input live"]
  J --> V["One vJoy device<br/>or pretend Xbox controller"]
  V --> G["Game set to vJoy<br/>or Xbox pad"]
  D --> O["Every other game<br/>and program:<br/>your real devices"]
%% caption: Through "JoyPro copies every input live": a game set to vJoy or Xbox pad, while Start is on. Straight to "Every other game": everything else. HidHide only for vJoy games; games that read only Xbox controllers need no HidHide.
```

:::layer beginner
## Use it in four steps

1. Under **Games** switch the game to **vJoy** (or **Xbox pad** for games that only take a gamepad, or **Native +
   functions** to keep your real devices and only add virtual functions). Games known to
   read only one device show a suggestion with **Use it**. Games that read only Xbox controllers (ACE COMBAT 8, Hell
   Let Loose: Vietnam) are on the Xbox pad by themselves until you pick another mode; the page says why. The list is
   sorted by name.
2. Export the game again on the [[gui:export|Export]] page. JoyPro writes the binds to the virtual joystick; your
   profile keeps your real devices.
3. Press **Start**. One rule per kind of game, said the same way in the pad tour, the help and the page:
   - **Xbox pad** (ACE COMBAT, Hell Let Loose: Vietnam): start the game first and wait for its title screen, then
     press **Start**. Too early? Press **Stop**, then **Start**. These games get no export and need no switching, so
     steps 1 and 2 are left out for them.
   - **vJoy**: press **Start** before you start the game. JoyPro hides your real devices from that game with HidHide
     (Windows asks once for administrator rights) and copies every input to the virtual joystick live.
4. Press **Stop** when you are done. HidHide gets back exactly the setup it had before; nothing stays hidden.

**What this page needs** shows the free drivers: vJoy (for games set to vJoy), ViGEmBus (Xbox pad) and HidHide (for
vJoy games). They are not part of JoyPro; install the ones you need with one click there. A game that reads only Xbox
controllers (ACE COMBAT 8, Hell Let Loose: Vietnam) needs only ViGEmBus: it never sees your real devices, so HidHide is
not needed and Windows asks for no administrator rights.

:::note Only Xbox-only games?
Then the page is called **Pretend controller** and shows only what these games need: the ViGEmBus card, **Test** and
**Start**. vJoy, HidHide and the mode lists are behind **Show details for experts (vJoy, HidHide, modes)**. See
[[page:how-do-i/xbox-only-games.html|Play an Xbox-only game with a HOTAS]].
:::

:::note Buttons for OpenKneeboard or VoiceAttack
A button you reserved for another program does not go to the virtual joystick, so your game does not react to it as well.
The page lists these buttons under **Buttons other programs use**. Want both? Press **Pass it on all the same**. JoyPro also
never puts one of your binds on a virtual button that another program listens to.
:::

:::tip Test first
**Test** reads your devices and shows on the **Live test** tab what the game would get, without touching vJoy or
HidHide. Move your stick and watch the bars.
:::

:::ingame What changes in the game
The game's controls menu shows one device, "vJoy Device", with your binds on its buttons and axes. Your real devices
are invisible to that game only while the virtual joystick runs; every other program keeps seeing them. Curves, dead
zones and inverts still come from the game's own settings that JoyPro exports. On the **Xbox pad** it is different:
those games get no export, so JoyPro applies each axis curve itself (Binds page, **Axis response**).
:::
:::

:::layer advanced
## The four tabs

![The whole Virtual Joystick page](shot:vjoy-tall)

**Overview**: what it is and how to use it; **Status** of vJoy (version, devices), HidHide and JoyPro's session
(**Refresh**, **Set up vJoy for the table** when a vJoy device lacks axes, buttons or hats, **Restore HidHide** after
a crash, **Set up vJoy for maximum**: 8 axes, 128 buttons, 4 hats, needs a Windows restart); **What this page needs**;
**Games** (Native / Native + functions / vJoy / Xbox pad per game, what the game reads of one joystick with warnings
above it);
**Options**: hide the real devices (HidHide, recommended), start and stop by itself when a virtual game starts and
ends (JoyPro looks for it every 3 seconds; pressing Start before the game is still the safest for vJoy; the Xbox pad games above want it after their title screen),
and **vJoy devices JoyPro may use** (below).

## Native + functions

Your game keeps your real devices: the export is the same as in **Native**, nothing is hidden and nothing is copied
except what your virtual functions make. Add a function on the **Functions** tab (for example a **Button cycle** on one
stick button), bind the game's relations to the function's vJoy outputs (**Bind relation** in the editor), export the
game and press **Start** (or let it start by itself with the game).

![The Games card: DCS World on Native + functions, with an input that is bound in the game and also feeds a function](shot:vjoy-native-functions)

:::warn One input, two jobs
If the function's input is also bound in the game (the cycle button still drives a relation natively), the game gets
both. The function list, the game's line under **Games** and the status say so ("... is bound in DCS World (Gear) and
also feeds Gear cycle: the game gets both"). Unbind it in the game on the [[gui:binds|Binds]] page, give the function
another input, or set the game to **vJoy**.
:::

## Import into a new profile

You exported a game with the virtual joystick and now import it into an empty profile? JoyPro brings everything back:
the game is on the virtual joystick again, with the same mapping table, virtual functions and modes, and your binds are
on your own devices. A line on the Relations page says so.

- This works for exports made with JoyPro 2.7.16 or newer, on the PC you exported on. For another PC take the profile
  file along: everything is in it.
- A profile that already has the game, or where you set it to **Native**, keeps its choice. Only the binds come in, on
  your real devices.

## More than one vJoy device

A vJoy device has at most 8 axes (DirectInput's maximum), 128 buttons and 4 hats. When one is full, JoyPro moves on to
the next device: **Options** > **vJoy devices JoyPro may use** sets the range (1 to 16 by default, saved in the
profile). With a **vJoy device JoyPro tunnels into** (Settings > Games) the range starts there. The **Mapping** tab shows
the vJoy device of every slot ("vJoy 2  JOY_SLIDER2"); **Set up vJoy for the table** sets up every device the table
needs. Games that tell devices apart only by name cannot tell several vJoy devices apart: keep those within one.

**Mapping**: the table. Each physical input the virtual games use has a fixed place on the virtual joystick: an axis
keeps its own axis where it is free (X stays X), buttons and hats take the next free number. Existing places never
move, so the game's binds stay the same from run to run. **Update mapping** gives new inputs a place and saves the
table in the profile.

**Functions**: virtual functions, their modes, the Gremlin import and the graph (below).

**Live test**: bars for the axes, the pressed buttons and hats of each vJoy device as the forwarder writes them, with
the forwarder's log. **Show the virtual joystick live** (for players whose games are all on the pretend controller:
**Show the pretend controller live**) switches the bars on or off. For the Xbox pad each mapped
control says what it does and where it comes from ("A: Fire machine gun (VKB Gunfighter BTN1)", "LX: Roll (Rhino
X)"), and a pressed button lights up.

## The Xbox pad

- **By itself**: a game that reads no joystick, only Xbox controllers, uses the Xbox pad while you have not chosen a
  mode for it ("On the Xbox pad by itself"). Your choice wins and is kept. Without the ViGEmBus driver the **Games**
  card says so and offers its one-click install.
- **Axis curves**: these games get no export, so JoyPro applies the relation's axis curve (dead zone, saturation,
  curvature or user curve, invert; the game's own curve, else the **Relation curve**) to the pad stick or trigger itself. The
  [[gui:binds|Binds]] page's **Axis response** says so for them. vJoy games keep the raw values, as their curve is in
  the export.
- **Several games on the pad**: each keeps its own pad table; one is live at a time. With auto start the table of the
  game that runs; **Start** and **Test** take the running game's table, else the one picked under **Xbox pad table for
  Start and Test** (kept in the profile).
- **Auto setup** (from the ACE COMBAT 8 live test, for every profile): the throttle drives both triggers (forward RT,
  back LT) and a brake axis does not take LT; yaw on LB/RB comes from your stick twist, else the rudder pedals, at
  about 30 % deflection; ACE COMBAT 8's flares (L3 + R3 together, not confirmed in the game yet) come from your flare /
  CMS forward button; the wingman D-pad from your comm switch or AI-menu hat; a hat direction on Change target drives
  Y; your Cobra button (DCS ASC Direct Control) or a button relation named "High-G" holds both triggers for the High-G
  turn. One input never drives two pad
  controls, and a pad slot no relation feeds any more goes by itself.
- **Invert on the pad**: DCS's invert never reaches the pad. ACE COMBAT 8's pitch is reversed by default (with the
  game's default Pitch Controls, forward gives nose down). Flip one game's axis in **Axis response** with only that
  game ticked under **Applies to**; DCS keeps its own.
  [[cli:vjoy pad-check]] shows what a profile reaches on the pad.

## Virtual functions

![The graph of all functions of a game, and the editor of one function](shot:vjoy-functions)

Functions run inside the virtual joystick, between your devices and what the game gets. Pick the game, the type,
**Add function**, then set its inputs and outputs in the editor.

| Function | What it does |
|---|---|
| Axis bands | an axis split into up to 16 bands, each band a button (throttle detents) |
| Button cycle | each press steps to the next output |
| Toggle (latch) | a push button that stays on until pressed again |
| Switch to on/off pulses | a maintained switch sends one pulse per position |
| Short / long / double press | three jobs on one button |
| Shift layer | while the shift button is held, inputs go to other outputs |
| Merge / split axes | two pedals into one rudder; one axis into two |
| Axis curve | dead zone, saturation, curvature, invert, slider |
| Axis ends to buttons, axes to hat, buttons to axis, axis to encoder pulses | conversions |
| Turbo, macro | repeat while held; a sequence of presses and keys |
| Hat to buttons, buttons to hat, remap | hats and remaps |
| Mode switch | changes the mode (switch to, hold, toggle, cycle, back) |

The editor: name, **On**, **Keyboard output** (lets outputs and macro steps press keys; only while it runs for real),
a node view (inputs → function → outputs, lit while an output fires), the axis band bar with draggable edges, the
curve, **Works in modes**, **Mode to switch to**, inputs (device and input, **Clear**), outputs (vJoy button or
axis, Xbox control or key; **Bind relation** binds a relation to that output), settings and macro steps. **Try it**
runs the function in the editor with sliders and press buttons; nothing goes to vJoy or the game. **Save** stores it;
a running virtual joystick takes it after Stop and Start.

**Chaining**: an input can read another function's output instead of a device: pick `⚙ f1 ...` in the input's device
list, or drag in the **Graph of all functions** from an output dot (right edge) to an input dot (left edge). Loops are
refused. Click a wire, then its bin to remove it; the bin on a function removes the function. Both ask first.

```mermaid
flowchart LR
  T["Throttle axis"] --> B["f1 Axis bands<br/>band3 = afterburner"]
  B --> TG["f2 Toggle<br/>reads band3"]
  TG --> V1["vJoy button 40"]
  BTN["Stick button 5"] --> M["f3 Mode switch<br/>hold → Landing"]
%% caption: Two chains: the throttle's afterburner band toggles vJoy button 40, and holding stick button 5 switches to the Landing mode.
```

**Modes** (layers): give your inputs another job per situation (Combat, Landing ...). A mode can inherit from
another; a function works in the ticked modes (none = every mode). **Add mode**, **Rename**, the bin
(**Remove mode**: asks first, then functions that worked only in that mode work in every mode and its child modes
inherit from its parent), **At start** (the mode the forwarder starts in). The running mode is marked live.

## Coming from Joystick Gremlin

Pick the game, optionally tick **Replace the game's functions and modes**, press **Import a Gremlin profile...** and
choose the `.xml` (R13 or R14). JoyPro shows a report first: what it makes of it, what it **cannot do** (activation
conditions, mouse actions, Python plugins, sounds ...) and what is **imported, but different**. Nothing is saved until
**Import**. Modes, remaps, curves, macros, merged axes, tempo, chain and toggle containers become functions and modes.
Then set the game to vJoy, keep or bind the relations on the vJoy outputs, export and **Start**: HidHide and the
forwarder replace Gremlin's device hiding and its background program.
:::

:::layer technical
## Behind the page

View models: `MainWindowViewModel.VirtualJoystick.cs` (status, table, Start/Test/Stop, auto start, live view),
`MainWindowViewModel.VirtualFunctions.cs`, `MainWindowViewModel.VirtualModes.cs` (modes, Gremlin import),
`VirtualFunctionEditorViewModel.cs`; views `VirtualJoystickView.axaml`, `VirtualFunctionEditorView.axaml`,
`Views/Controls/VirtualFunctionGraphView.cs`, `VirtualFunctionFlowView.cs`, `AxisBandEditor.cs`.

**Start** of the virtual joystick:

| # | Who | What happens |
|---|---|---|
| 1 | You | Press **Start**. |
| 2 | Engine | `vjoy map`: new inputs get a slot; the table is saved in the profile. |
| 3 | Engine | `vjoy forwarder-config`: the table and the functions, resolved. |
| 4 | Engine | `vjoy apply-hidhide` writes its journal first, then hides the physical devices from the vJoy games (HidHide asks for admin rights once). Games that read only Xbox controllers: "HidHide is not needed", no prompt. |
| 5 | JoyPro.VJoy | `run --sink vjoy --parent-pid N`: every pass (for example 144 times a second) it reads the devices, runs the functions and writes vJoy or the Xbox pad. |

**Stop**:

| # | Who | What happens |
|---|---|---|
| 1 | You | Press **Stop**. |
| 2 | JoyPro.VJoy | Stops: outputs neutral, keys released. |
| 3 | Engine | `vjoy restore-hidhide` puts back exactly the setup from before. |

- **Mapping table**: in the profile (`Pr0file.VirtualJoystick`); [[cli:vjoy map]] (`--prune`, `--reset`),
  [[cli:vjoy mode]] (`native` | `virtual` | `xbox` | `mixed` per game), [[cli:vjoy status]], [[cli:vjoy settings]] (which vJoy
  devices JoyPro uses), [[cli:vjoy configure-vjoy]] (vJoyConfig, never takes anything away except avoided axes),
  [[cli:vjoy limits]].
- **Export, import, sync**: while a virtual game is exported, imported or synced, its binds point at the vJoy slots;
  afterwards the profile has its physical devices back. A missing vJoy device stops the export with a message.
- **HidHide session**: [[cli:vjoy apply-hidhide]], [[cli:vjoy restore-hidhide]], [[cli:vjoy recover]]: a journal is
  written before any change, so a crash can be restored (**Restore HidHide**).
- **Functions and modes**: [[cli:vjoy functions types]], [[cli:vjoy functions list]],
  [[cli:vjoy functions add --game]], [[cli:vjoy functions set --game]], [[cli:vjoy functions remove --game]],
  [[cli:vjoy functions test]] (simulate, nothing goes to vJoy), [[cli:vjoy modes list]]. Stored per game in the
  profile (`VJoySettings.Functions[game]`, `VJoySettings.Modes[game]`); their outputs are reserved in the table.
  The same evaluation code runs in the engine's test, the editor's preview and the forwarder; functions are evaluated
  in dependency order every pass, nothing is allocated per pass (about 10 µs per pass for 50 functions).
- **Gremlin**: [[cli:vjoy import-gremlin]] (`--dry-run` for the report, `--replace`, `--vjoy-device`).
- **Forwarder**: `gui/JoyPro.VJoy` (`JoyPro.VJoy.exe run --config ... --sink vjoy|dry`), non-exclusive DirectInput
  in, `vJoyInterface.dll` / ViGEmBus out. Test uses the dry sink and no HidHide.

Reference: [[doc:virtual-joystick]], drivers: [[doc:components]].
:::

<!-- entry: RemoveBandCommand -->
Axis bands editor: removes the last band (its edge goes away and the band before it grows). Save to keep it.

<!-- entry: bind:CurveInvert -->
Axis curve function: the output axis works the other way round.

<!-- entry: bind:CurveSlider -->
Axis curve function: treats the axis as one-sided (throttle, brake), without a centre and centre dead zone.

<!-- entry: RemoveCountCommand -->
One fewer of the numbered parts of the function: a cycle step, a shift layer input, a macro output (the + button adds
one).

<!-- entry: bind:IsChecked -->
A mode tick in the editor: under **Works in modes** the function works in that mode (none ticked = every mode); under
**Mode to switch to** the mode a mode switch goes to (Cycle goes through every ticked mode in order).

<!-- entry: ClearCommand -->
Clears this input row (device and input), so the function no longer reads anything there.

<!-- entry: label:Remove -->
In the function list: removes the function from the game (inputs of other functions that read it are cleared). In the
editor's macro steps: removes that step.

<!-- entry: AddStepCommand -->
Macro: adds a step (after n ms tap, press or release an output or key, hold n ms). Keys only with **Keyboard output**
on; they type only while the virtual joystick runs for real.

<!-- entry: label:Rename -->
Gives the mode the name typed in its box (`engine vjoy modes set --rename`). Functions that work in it keep it.

<!-- entry: AddVirtualModeCommand -->
Adds a mode with the typed name to the chosen game, inheriting from the mode picked next to it (`engine vjoy modes
add`). In the game: functions limited to that mode only work while it is the current mode.

<!-- entry: bind:GremlinReplace -->
For the Gremlin import: the game's existing functions and modes are replaced by the imported ones. Off: the imported
ones are added (`--replace`).

<!-- entry: click:ImportGremlinClicked -->
Picks a Joystick Gremlin profile (.xml, R13 or R14) and runs the import as a dry run (`engine vjoy import-gremlin
--dry-run`): the report shows the devices it found, the functions and modes it would make, what it cannot import
and what differs. Nothing is saved yet.

<!-- entry: label:Edit -->
Opens the function in the editor on the right (inputs, outputs, settings, modes, preview).

<!-- entry: label:On / off -->
Switches the function on or off. Off: the forwarder skips it, its outputs stay reserved.

<!-- entry: ConfirmGremlinImportCommand -->
Imports the reported Gremlin profile into the game (`engine vjoy import-gremlin`) and shows the graph of its
functions. Then bind the relations to the vJoy outputs (or keep them), export the game and press Start.

<!-- entry: CancelGremlinImportCommand -->
Closes the Gremlin report without importing anything.

<!-- entry: bind:VirtualJoystickShowDetails -->
<!-- easy: Shows the parts for experts. You do not need them. -->
Shows only when all your virtual games are on the pretend controller: shows the parts for experts (vJoy, HidHide, the
forwarding rate, each game's mode and "What this page needs"). Off by default; kept over a restart.

<!-- entry: bind:VirtualJoystickLiveView -->
Live test tab: shows the virtual joystick's axes, buttons and hats live while Test or Start runs (on by default).
Off saves the redraws.

<!-- entry: bind:Enabled -->
Function editor: on by default. Off: the forwarder skips this function, but its virtual outputs stay reserved in the
table, so nothing else takes them. Saved with **Save**.

<!-- entry: bind:Keyboard -->
Function editor, off by default: lets this function's outputs and macro steps press keyboard keys (`KEY_...`). Keys
are sent only while the virtual joystick runs for real (**Start**), never in **Test** or **Try it**. Saved with
**Save**.

<!-- entry: bind:PreviewRunning -->
**Try it**: runs the function right in the editor with the inputs you set in the rows below (sliders, **Press**, hat
directions); the node view and the band bar light up as the outputs fire. Nothing goes to vJoy, the Xbox pad or the
game. While **Test** or **Start** runs on the page, the bars show your real devices instead (LIVE).

<!-- entry: AddBandCommand -->
Axis bands editor: splits the widest band in two, up to 16 bands; the new band gets an output of its own. Drag the
edges on the bar to place them. **Save** keeps it.

<!-- entry: AddCountCommand -->
One more of the function's numbered parts: a cycle step, a shift layer input, a macro output (the - button removes
one). The rows below grow at once; **Save** keeps it.

<!-- entry: bind:PreviewPressed -->
**Press** on a button input of the editor, for **Try it**: holds that button down until you click again, so you see
what the function does with it. Your real device is not involved.

<!-- entry: label:Bind relation -->
On an output that goes to vJoy: binds the relation named under **Bind a relation to an output** to this output, like
any vJoy button or axis ([[cli:binds set]]). Then export the game again so it gets the bind. Disabled for Xbox pad and
keyboard outputs.

<!-- entry: StartVirtualJoystickCommand -->
<!-- easy: Turns on the pretend controller. Your stick then drives it. -->
Turns the virtual devices on: your real stick and throttle drive them live. Pretend controller: start the game, wait
for its title screen, then press it; vJoy: press it before you start the game. Too early for the pretend controller? **Stop**, then
**Start**. For vJoy JoyPro updates the mapping table and hides your real devices from those games with HidHide (Windows
asks once for administrator rights; skipped when hiding is off). If the prompt is declined, nothing starts. Engine: [[cli:vjoy map]],
[[cli:vjoy forwarder-config]], [[cli:vjoy apply-hidhide]].

<!-- entry: TestVirtualJoystickCommand -->
<!-- easy: Shows what the pretend controller gets. Nothing changes. -->
Reads your stick and shows on the **Live test** tab what the pretend controller or the virtual joystick would get.
Nothing is changed: vJoy, the pretend controller and HidHide are not touched, so it also works without the helpers,
and the profile stays as it is (the mapping is only checked; **Start** saves it in the profile). **Stop** ends it.

<!-- entry: StopVirtualJoystickCommand -->
<!-- easy: Turns the pretend controller off. -->
Turns the pretend controller or the virtual joystick off (it goes neutral, held keys are let go); HidHide gets back
exactly the setup it had before. JoyPro does the same by itself when the forwarder ends on its own. Engine: [[cli:vjoy restore-hidhide]].

<!-- entry: RefreshVirtualJoystickCommand -->
<!-- easy: Looks again which helpers are installed. -->
Checks vJoy (version, devices), HidHide, JoyPro's session and the games again and updates the page. Read-only.
Engine: [[cli:vjoy status]].

<!-- entry: ConfigureVJoyCommand -->
Shown when a vJoy device lacks axes, buttons or hats the table needs: runs vJoyConfig once (Windows asks for
administrator rights) and adds what is missing. It never takes anything away from a device. Engine:
[[cli:vjoy configure-vjoy]].

<!-- entry: RestoreHidHideCommand -->
Shown while a HidHide session of JoyPro is open: gives HidHide back the setup it had before JoyPro changed it, for
example after JoyPro or the PC crashed (Windows asks for administrator rights). Engine: [[cli:vjoy restore-hidhide]].

<!-- entry: label:Pass it on all the same -->
<!-- easy: Your game gets this button too. -->
**Pass it on all the same** (Buttons other programs use): the virtual joystick sends this button to your game although
another program listens to it, so one press does both. Switch it off again in Settings > Devices. Engine:
[[cli:devices reserve set]].

<!-- entry: SetUpVJoyMaximumCommand -->
Asks first, then runs vJoyConfig once so each vJoy device JoyPro uses has 8 axes, 128 buttons and 4 hats (one
administrator prompt). Windows must restart before it takes effect; JoyPro never restarts Windows. Export the games in
virtual mode again afterwards. Engine: [[cli:vjoy configure-vjoy]] `--max`.

<!-- entry: RefreshComponentsCommand -->
**What this page needs** > **Check again**: looks again whether vJoy, ViGEmBus and HidHide are installed and running
and updates their cards. Read-only.

<!-- entry: bind:VirtualJoystickXboxPadGame -->
Shown when several games are on the Xbox pad: whose pad table **Start** and **Test** use when none of these games
runs. A running game's table always wins (auto start too). Saved in the profile ([[cli:vjoy settings]]
`--xbox-pad-game`).

<!-- entry: ApplySuggestionCommand -->
**Use it** on a game known to read only one device: switches the game to the suggested mode (vJoy or Xbox pad). Export
the game again afterwards so its binds go to the virtual device.

<!-- entry: bind:VirtualJoystickHideDevices -->
On by default (recommended): **Start** hides your real devices from the games set to Virtual with HidHide, so they
see only the virtual device. Off: those games see your real devices and the virtual one, which can give double input.
Saved in the profile ([[cli:vjoy settings]]).

<!-- entry: bind:VirtualJoystickFirstDevice -->
The first vJoy device JoyPro uses (1-16, default 1). The table and the virtual functions start on it and move on to
the next device of the range when one is full (8 axes, 128 buttons, 4 hats). Fixed to the **vJoy device JoyPro
tunnels into** when Settings > Games names one. Saved in the profile ([[cli:vjoy settings]] `--first-device`).

<!-- entry: bind:VirtualJoystickLastDevice -->
The last vJoy device JoyPro uses (1-16, default 16, never below the first). With 1 here JoyPro stays on one vJoy
device and says when it is full. Saved in the profile ([[cli:vjoy settings]] `--last-device`).

<!-- entry: bind:VirtualJoystickAutoStart -->
Off by default. On: JoyPro looks for a game set to Virtual every 3 seconds, starts the virtual joystick when the game
starts and stops it when the game ends. Pressing **Start** before the game is still the safest, as some games only
look for devices when they start. Not for the Xbox pad of Hell Let Loose: Vietnam and ACE COMBAT 8: the auto start
creates the pad within about 3 seconds of the game's start, before its title screen; if the game does not react to
the pad, press **Stop** and **Start** once the title screen shows. Saved in the profile ([[cli:vjoy settings]]).

<!-- entry: UpdateVirtualJoystickMappingCommand -->
**Mapping** tab: gives every new input the virtual games use a slot on the virtual joystick and saves the table in the
profile. Inputs that already have a slot never move, so the game's binds stay the same. Engine: [[cli:vjoy map]].

<!-- entry: AddVirtualFunctionCommand -->
Adds a function of the chosen type to the chosen game, with free virtual outputs, and opens it in the editor; then
choose its inputs there and press **Save**. Engine: [[cli:vjoy functions add --game]].

<!-- entry: label:Remove mode -->
The bin on a mode: removes it after a question.
 Functions that worked only in it then work in every mode, mode switches lose
it as a target, and modes that inherited from it inherit from its parent. Engine: `engine vjoy modes remove`.

<!-- entry: label:At start -->
On a mode: the forwarder starts in this mode when the virtual joystick starts. The mode at start shows a label instead
of the button. Engine: `engine vjoy modes start`.

<!-- entry: bind:VirtualFunctionShowGraph -->
**Graph of all functions** / **Editor**: switches the right side between the graph of every function of the game
(drag from an output dot to an input dot to chain functions; loops are refused) and the editor of the function you
opened with **Edit**. Switching keeps unsaved edits in the editor.

<!-- entry: SaveVirtualFunctionCommand -->
Saves the function from the editor in the profile. A running virtual joystick takes it only after **Stop** and
**Start** (or **Test**); the message says so. Engine: [[cli:vjoy functions set --game]].

<!-- entry: CloseVirtualFunctionEditorCommand -->
Closes the editor without saving and shows the graph of all functions again. Unsaved changes are dropped.
