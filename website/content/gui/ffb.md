---
title: Force Feedback
status: full
summary: The Force Feedback page: force feedback from the game's telemetry for force feedback sticks (stall buffet, G weight, gear, guns, runway, rotor and more), force feedback pedals, trying every effect without a game, the pause button and the safety stop, the direction test, per game and aircraft settings, the graph editor and the telemetry inspector.
---
JoyPro reads live telemetry from the game you fly (airspeed, angle of attack, G, gear, guns, hits ...) and turns it
into forces on a force feedback stick such as the VPforce Rhino: stall buffet, stick weight under G, gear and flap
rumble, gun bursts, runway rumble, rotor beat, and a centring spring that stiffens with airspeed and follows the trim.
There are 55 effects. You can switch each one, set its strength and try it on the stick without a game.
Force feedback rudder pedals work beside the stick. What the stick does is a graph of nodes that you can change.

It works with DCS World, IL-2 Great Battles, IL-2 Korea, War Thunder, Microsoft Flight Simulator 2020 and 2024,
X-Plane 11 and 12, Falcon BMS and Elite Dangerous.

:::video ffb-page "Force feedback from telemetry: set up, test, tune"
:::

![The Force Feedback page, Settings tab](shot:ffb)

```mermaid
flowchart LR
  G["Your game<br/>sends live data"] --> M["JoyPro reads it:<br/>speed, G, gear ..."]
  M --> GR["The graph turns<br/>it into forces"]
  GR --> D["Your force<br/>feedback stick"]
%% caption: From the game's live data (DCS, IL-2, MSFS ...) to forces on your stick. Every arrow runs all the time while you fly.
```

:::layer beginner
## Get forces in five steps

1. Switch the page's toggle to **On**. JoyPro now looks every 5 seconds for a supported game; nothing runs before.
2. Under **Device and forces** press **Refresh** and pick your force feedback stick. Leave **Strength** and **Max
   force** as they are for a start (the max force caps every effect, 60 % by default).
3. Press **↔ Direction test**. JoyPro gently pushes the stick and asks which way it went: answer with the buttons. It
   sets **Invert X / Y** for you and checks the centring spring and the trim.
4. Under **Game**, pick your game and press **Install** under **Telemetry export** (close the game first). This
   makes DCS or IL-2 send its telemetry to JoyPro. The other games need no install here; MSFS needs
   `SimConnect.dll` on the PC (see [[game:msfs2024|its page]]). Then fly.
5. Under **Effects** press **Try** beside an effect to feel it on your stick without a game.

:::warn Switch the game's own force feedback off
JoyPro drives the stick itself. Switch off the game's force feedback for that stick (DCS: the aircraft's FFB option;
IL-2: Settings > Input devices; War Thunder and Falcon BMS: force feedback off), otherwise the game holds the device and JoyPro
cannot send forces.
:::

:::ingame What you feel
Near the stall the stick shakes; under G it gets heavy; gear and flaps rumble while they move; on the runway it
rumbles with speed; guns kick in bursts; hits (IL-2) jolt sideways. The centring spring gets stiffer the faster you
fly, and trim (the game's, or JoyPro's own trim buttons) moves its centre. In menus or when the game pauses, JoyPro
stops every effect and lets go of the stick (only the centring spring stays when JoyPro provides it).
:::
:::

:::layer advanced
## The Settings tab

**Device and forces**: device, **Strength** (all effects), **Max force** (hard cap per axis: no effect and no sum
of effects goes above it), **Direction** (Invert X / Invert Y, saved per device), **↔ Direction test**, **Centring**
("JoyPro provides the centring spring", needed for trim) and **Spring stiffness** (the plain spring on axes the graph
has no spring for). Further down:

- **Max vibration**: how strong all shaking together may get. When it gets too much, the shaking gives way first and
  the steady forces stay.
- **Weakest push**: for sticks with gears or belts that swallow small forces. Saved per device.
- **Soft start**: how long the forces take to grow to full when they begin or come back after a pause.
- **Safety**: when a stick that nobody holds starts to swing hard, JoyPro stops every force until you press **Start the
  forces again** at the top of the page.
- **Pause button**: a button of any of your devices, or a key, that switches the forces off and on in the game. The page has the
  same as **Pause forces** and **Forces on again**.
- **Swap X and Y**: for a device whose motors are the other way round. The direction test finds it.
- **Rudder pedals**: a second force feedback device with its own strength and direction. The pedals get stiffer with
  airspeed, follow the rudder trim and shake with the runway, the brakes, a skid, a stall and more. The effect switches
  of the stick count for them too.

**Direction test**, step by step (each step waits for **▶ Ready**; **■ Cancel** stops every force at any time):

1. Press **▶ Start**. JoyPro pushes the stick RIGHT for 2 s (20 %). Answer: which way did it move? When it went forward
   or back, JoyPro swaps the two motors and pushes again.
2. JoyPro pushes it FORWARD for 2 s. Answer: which way did it move?
3. The centring spring. Answer: does it spring back?
4. The trim: the centre moves 35 % forward. Answer: did it move and stay?

After step 4, **Invert X / Y** is saved for this device. **↻ Repeat this step** repeats the current step.

"It did not move" keeps that axis's setting and says what to check (on a VPforce stick: the Configurator's own spring
must be off for trim). **⏮ Start over** begins again. The test needs the stick to itself: it refuses while JoyPro's
force feedback runs for a game.

**Game**: pick a game, **Force feedback for this game**, its **Strength**, its **Graph** (*built-in* or one of your
graph files; **Open in editor**), **Aircraft with their own settings** (graph, strength and feel; **Add aircraft**,
**Remove**) and **Telemetry export** (**Install**, **Remove**, **Dry run**). Strength multiplies: global x game x
aircraft, then the max force cap.

**Feel** of an aircraft: light cables and rods, hydraulics, a fly-by-wire stick or a helicopter. It decides how stiff the
spring gets with airspeed and how much friction there is. JoyPro picks it by the aircraft; change it when it picked
wrong.

**Effects**: under headings (stick feel, trim and autopilot, air, gear and flaps, ground, engine, weapons, helicopter),
each with a switch, a strength and a line that says what it does. **For** picks the whole game or one of your aircraft,
so a Huey can shake more than a Viper. **Try** plays one effect as strong as it will be in flight, **Try all, one after
another** plays every effect that is on, and **Recommended settings** takes every change back.

An effect needs data from the game. Only Microsoft Flight Simulator and X-Plane report the commands of the autopilot.
DCS does not report the afterburner: JoyPro sees it in the fuel flow, which jumps to twice and more at full power. An
effect without data stays still.

Under **Helicopter**, **Hover guide for the cyclic** (off at first) moves the stick's centre a little against the
drift in a hover, towards the cyclic position that holds the helicopter still. A help for learning to hover; JoyPro's
virtual joystick lets this movement through, you are meant to follow it.

## The stick moves with trim and autopilot

Two effects under **Trim and autopilot** move the centre of the stick: **The spring centre follows the game's trim** and
**The stick follows the autopilot**. Both are off at first, because the game would take the moved stick for your hand.

With JoyPro's [[gui:vjoy|virtual joystick]] that problem is gone: JoyPro takes the movement out again before
the game gets the stick position. Hands off means centred for the game; when you push, the game gets your push. Use both
together: set the game to the virtual joystick, then switch the effects on. War Thunder is the exception. It reads the
stick position as the position of the controls, so trim is on there from the start and nothing is taken out.

## The graph editor

![The graph editor: nodes, wires and the curve of a selected node](shot:ffb-editor)

The graph is how telemetry becomes force. Values flow left to right through wires, normalised to 0..1 (-1..1 where a
direction matters):

- **Telemetry** nodes read one key of the game (`ac.ias`, `ac.aoa`, `ac.g` ...) with min/max normalisation.
- **Group**, **Curve** (a Bezier curve you drag), maths and stateful nodes (low pass, slew limit, threshold) shape
  them.
- **Outputs** are the effects: constant force, periodic (sine, square, triangle, saw; strength and frequency mapped
  from the input), spring (stiffness, centre = trim, loose centre), damper, friction, inertia (stick weight). Outputs of one type on the same axis and slot
  compete (the strongest wins); different slots add up.
- **Inputs** from your devices: **Device button / hat** (any device; **⏺ Press the button now...** captures it),
  **Stick position**, **Trim** (**⇕ Assign trim buttons** asks for six buttons: trim to stick position, nose down,
  nose up, left, right, reset).
- **Virtual joystick: movement of the game** tells the virtual joystick how far the game itself moves the stick. The
  built-in graph has it.

Pick a node type and **Add to the graph**, drag from a port to another to wire them, select and **Delete selected**.
**New from built-in** starts from a copy of JoyPro's flight graph; **Save** / **Save as** write a graph file,
**Load** / **Rescan** read them. Then pick that graph for a game or aircraft on the Settings tab.

## The telemetry inspector

![The telemetry inspector: every key of the running game live](shot:ffb-inspector)

Every telemetry key of the running game with its value, title and unit, live. Filter by key or title. Use it to see
which key to put into a Telemetry node and what range it has.
:::

:::layer technical
## Behind the page

View model: `MainWindowViewModel.FfbTelemetry.cs` (settings, games, aircraft, setup, the process),
`MainWindowViewModel.FfbEffects.cs` (effect list, Try, safety, pedals), `MainWindowViewModel.FfbDirectionTest.cs` (the test wizard), `FfbGraphEditorViewModel.cs` (the editor);
`Views/Controls/FfbGraphCanvas.cs`, `FfbCurveEditor.cs`. The force feedback runs in its own process,
`JoyPro.Ffb.exe` (`gui/JoyPro.Ffb`, graph engine in `gui/JoyPro.Ffb.Core`).

The force feedback process from the game start to the release of the stick:

| # | Who | What happens |
|---|---|---|
| 1 | JoyPro | Every 5 seconds while the page is On: is a supported game running? |
| 2 | JoyPro | Starts the force feedback process: `JoyPro.Ffb run --game DCS --game-pid N --parent-pid M --protocol`. |
| 3 | Game | Sends telemetry (UDP port 41992 for DCS). |
| 4 | Force feedback process | Takes the stick (exclusive) at the first force. Then, 50 times a second while telemetry arrives, it sends only the effect values that changed. |
| 5 | Force feedback process | Telemetry stops (menu, pause): STOP ALL, and the stick is released (springs stay with "centring spring"). |

- **Lifecycle**: the process follows the game through its process handle and ends with the game or JoyPro. Every
  constant and periodic force has a duration of 0.3 s and is restarted, so a hung or killed process cannot leave a
  force on the stick. STOP ALL on telemetry timeout (0.5 s), game exit, JoyPro exit and any error.
- **Settings**: `<data>\Ffb\Telemetry\telemetry-ffb.json` (`<data>` = `%LOCALAPPDATA%\JoyPro2`); graphs in
  `<data>\Ffb\Telemetry\Graphs\*.jpffb.json` (format `joypro-ffb-graph`); last status in `status.json`.
- **Engine**: [[cli:ffb telemetry status]] (the page's state), [[cli:ffb telemetry config set]] /
  [[cli:ffb telemetry config clear]] (`--game`, `--plane`: per game and aircraft), [[cli:ffb telemetry effects]],
  [[cli:ffb telemetry setup dcs]] and the other games' setup (install, remove, `--dry-run`; the game file is backed up
  first).
- **Games**: DCS (a script of its own, `Scripts\Hooks\JoyProFfb.lua`, UDP), IL-2 Great Battles and Korea (the game's telemetry device output, UDP),
  War Thunder (the game's local web server on port 8111), MSFS (SimConnect), X-Plane (UDP data references), Falcon BMS
  (shared memory), Elite Dangerous (`Status.json` and journal). Only DCS and IL-2 need **Install**; MSFS 2024 needs a
  `SimConnect.dll` on the PC (MSFS 2020 or the MSFS 2024 SDK, see [[game:msfs2024|its page]]). Games hidden in Settings > Games are not shown and not looked for.
- **Direction**: positive force pushes right on X and towards the pilot on Y; invert X / Y per device (by instance
  GUID) flips forces and the spring centre.
- **Trim and autopilot for the virtual joystick**: the force feedback process writes the game's part of the spring centre
  into a named block of shared memory; the forwarder subtracts it. The block has an end time, so a process that ended
  leaves nothing behind.

Reference: [[doc:ffb-telemetry]], recording the same telemetry: [[doc:telemetry-recording]].
:::

<!-- entry: FfbWizardReadyCommand -->
Direction test: starts the announced step (the push, the spring check or the trim move). Each step waits for this
button, so you can hold the stick loosely first. The stick moves gently (20 % for the pushes).

<!-- entry: FfbWizardAnswerCommand -->
Direction test: your answer to the shown question (right / left / it did not move; springs back or not; moved and
stayed or not). The answer to a push decides Invert X or Invert Y; at the end the found settings are saved for the
device.

<!-- entry: FfbWizardCancelCommand -->
Direction test: stops every force at once and ends the test without saving.

<!-- entry: FfbWizardCloseCommand -->
Closes the direction test panel (a running step is stopped first; the stick is released).

<!-- entry: RefreshFfbTelemetryStatusCommand -->
Saves changes still waiting, then reads the settings and the process state again (`engine ffb telemetry status`):
games, graphs, aircraft, the telemetry export state.

<!-- entry: bind:Enabled -->
Force feedback for the selected game on or off (saved in the settings file through `engine ffb telemetry config set`).
Off: JoyPro.Ffb does not drive the stick in that game.

<!-- entry: RemoveFfbTelemetryAircraftCommand -->
Removes the aircraft's own graph and strength (`engine ffb telemetry config clear --plane`); it uses the game's
settings again. A running force feedback reloads them.

<!-- entry: AddFfbTelemetryAircraftCommand -->
Adds the typed aircraft (as the game names it, for example F-16C_50; empty = the one flying now) with its own strength
and graph. In the game: that aircraft gets its own forces from the next reload.

<!-- entry: AddSelectedPaletteNodeCommand -->
Adds a node of the type picked in the list to the graph (telemetry, curve, maths, effect output, device button,
trim ...). Wire it up and save the graph.

<!-- entry: NewFromBuiltInCommand -->
Starts a new graph from a copy of JoyPro's built-in flight graph (buffet, G weight, gear, flaps, speed brake, runway,
shake, guns, hits, the spring with trim). Save it under a name to use it for a game or aircraft.

<!-- entry: LoadSelectedGraphCommand -->
Opens the picked graph file of the Graphs folder in the editor. Loading never switches force output on.

<!-- entry: SaveCommand -->
Saves the graph into its file (asks for a name the first time, like **Save as**). A game or aircraft that uses this
graph gets it at the next reload.

<!-- entry: SaveAsCommand -->
Saves the graph under the typed file name in the Graphs folder (`*.jpffb.json`).

<!-- entry: bind:IsOn -->
A switch among the selected node's settings, for example a Constant node's **Active**, **Invert**, a constant force's
"Invert direction" or a spring's "Invert centre". Changes what that node or effect does; saved with the graph.

<!-- entry: CancelCaptureCommand -->
Stops waiting for a button press (**Press the button now...** or **Assign trim buttons**); nothing is assigned.

<!-- entry: RemoveSelectedCurvePointCommand -->
Removes the selected middle point of the Curve node (the end points stay). Also: right-click a point or Delete.

<!-- entry: ResetCurveLinearCommand -->
Makes the selected Curve node a straight line again (output = input).

<!-- entry: bind:FfbTelemetryEnabled -->
The page's main switch (saved in the settings file). On: JoyPro checks every 5 seconds for a supported game and starts
its force feedback process while one runs. Off: nothing runs or polls. In the game: with On, your force feedback stick
gets JoyPro's forces while you fly.

<!-- entry: RefreshFfbTelemetryDevicesCommand -->
Lists the force feedback devices connected now so you can pick yours in **Device**. Read-only: nothing moves.

<!-- entry: bind:FfbTelemetryInvertX -->
Flips left and right for the forces (and the spring centre) of this device; saved per device. The **↔ Direction test**
sets it for you. In the game: a push to the right is felt to the right.

<!-- entry: bind:FfbTelemetryInvertY -->
Flips forward and back for the forces (and the spring centre) of this device; saved per device. The
**↔ Direction test** sets it for you.

<!-- entry: StartFfbDirectionTestCommand -->
Starts the direction test: JoyPro gently pushes the stick (20 %), asks which way it went and sets **Invert X / Y**; it
also checks the centring spring and the trim. It needs the stick to itself, so it refuses while JoyPro's force
feedback runs for a game.

<!-- entry: bind:FfbTelemetrySwapAxes -->
**Swap X and Y**: for a device whose two motors are the other way round, so a push to the right moves it forward or
back. Saved per device; the **↔ Direction test** finds it for you.

<!-- entry: bind:FfbTelemetrySafetyStop -->
**Switch every force off when the stick swings by itself** (on at first). A stick nobody holds can start to swing hard.
JoyPro then stops every force until you press **Start the forces again**. Saved in the settings file.

<!-- entry: OpenSettingsSectionCommand -->
**Play a recorded flight**: opens your recorded flights in the settings. Pick one and press **Play on the stick**: you
feel the whole flight again without the game.

<!-- entry: CaptureFfbPauseButtonCommand -->
**Choose a button**: press it, then press a button of your stick, throttle or button box, or a key, within ten seconds. In the
game it switches the forces off and on. It works while the game has the focus.

<!-- entry: ClearFfbPauseButtonCommand -->
**No button**: takes the pause button away again.

<!-- entry: bind:FfbPedalInvert -->
**Invert the pedals**: for pedals that push away from the middle instead of back to it. Saved for these pedals.

<!-- entry: PauseFfbForcesCommand -->
**Pause forces**: the stick goes slack at once. JoyPro keeps reading the game, so **Forces on again** brings them back.

<!-- entry: ResumeFfbForcesCommand -->
**Forces on again**: ends the pause. The forces grow back over the time set under **Soft start**.

<!-- entry: RearmFfbForcesCommand -->
**Start the forces again**: after a safety stop. Lower the strength or raise **Damping** first when the stick swung more
than once.

<!-- entry: TryAllFfbEffectsCommand -->
**Try all, one after another**: plays every effect that is switched on for three seconds each, without a game. The page
says which one you feel. Hold the stick loosely.

<!-- entry: StopFfbTryCommand -->
**Stop**: every force of the trial off at once.

<!-- entry: label:Stop -->
**Stop** beside an effect: ends its trial; every force is off at once.

<!-- entry: ResetFfbEffectsCommand -->
**Recommended settings**: takes back every change in the effect list of the game or aircraft picked under **For**. It
asks first; everything else stays.

<!-- entry: label:Try -->
**Try**: plays this effect on your stick for a few seconds, as strong as it will be in flight. Close the game first: the
trial needs the stick to itself.

<!-- entry: label:Reset -->
**Reset**: this effect goes back to the recommended setting; for an aircraft, back to the setting of its game.

<!-- entry: bind:FfbTelemetryCentringSpring -->
On (the default): while JoyPro drives the stick it keeps a centring spring, also while the game pauses, and trim moves
its centre. Off: JoyPro sends no spring; the stick's own centring acts and there is no trim from JoyPro. Saved in the
settings file.

<!-- entry: FfbWizardRetryCommand -->
Direction test: **↻ Repeat this step** does the same push, spring check or trim move once more, for example when you
did not hold the stick loosely.

<!-- entry: FfbWizardStartOverCommand -->
Direction test: **⏮ Start over** stops every force and begins the test again from the first step (after a finished
test it starts a new one).

<!-- entry: EditFfbTelemetryGameGraphCommand -->
**Open in editor**: opens the graph the selected game uses in the graph editor tab; the built-in graph opens as a copy
to save under your own name.

<!-- entry: FfbTelemetrySetupCommand -->
**Telemetry export** of the selected game: **Install** adds JoyPro's telemetry export to the game (the game file is
backed up first; other exports keep working), **Remove** (the bin) asks first, then takes it out again, **Dry run**
shows what Install would change. Close the game first. War Thunder needs none. Engine: [[cli:ffb telemetry setup]].

<!-- entry: RefreshGraphFilesCommand -->
Graph editor: **Rescan** reads the Graphs folder again, for example after you copied a graph file into it.

<!-- entry: FitCommand -->
Graph editor: **Fit** zooms so the whole graph is visible.

<!-- entry: DeleteSelectedCommand -->
Graph editor: deletes the selected wire, or else the selected node (also the Delete key). Save the graph to keep
the change.

<!-- entry: CaptureSelectedInputCommand -->
Graph editor, a selected device button node: **⏺ Press the button now...** waits for the next button or hat press on
any device (stick, throttle, panel); it becomes the node's input. Save the graph to keep it.

<!-- entry: AssignTrimButtonsCommand -->
Graph editor, a selected Trim node: asks for six buttons in turn (trim to stick position, nose down, nose up, left,
right, reset); wait to skip one. A button node is added for an input without one. Save the graph to keep them. In the
game: these buttons trim the stick's centring spring.
