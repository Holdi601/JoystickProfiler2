# Gamepad layout (controller style)

How JoyPro lays out a physical game controller (Xbox, DualSense, DualShock 4) when it is the flying device, that is when no
joystick, HOTAS or yoke is connected. It applies to the Setup wizard's "Set it all up for me", Expand / fill the gaps
and Lay out (all three use the setup planner, `SetupPlanner.Plan`), and to Auto Assign (`engine relations auto-assign`).
The virtual Xbox pad that JoyPro outputs for ACE COMBAT 8 and HLL Vietnam (`engine vjoy mode <game> xbox`,
`XboxPadAutoSetup`) is a different feature, and this layout does not change it.

Code: `engine/SetupWizard/SetupPlannerPad.cs` (the table and the planner pass) and `engine/EngineAutoAssignPad.cs` (the
same table in Auto Assign). Option: `--pad-layout controller|classic` on `engine setup plan`, `engine relations
auto-assign` and `engine setup eval`, and `SetupOptions.PadLayout`. The default is `controller`; `classic` gives the plan
from before 2.7.17, which uses Menu / View as shifts and no table.

## Where it comes from

The scheme is distilled from the DCS gamepad layouts of the YouTuber **Tuuvas**: 35 module layouts with 42
`diff.lua` files, from the DCS User Files and [forum thread 283264](https://forum.dcs.world/topic/283264-list-of-xbox-and-playstation-gamepad-layouts-for-dcs-world-aircraft/)
([his channel](https://www.youtube.com/@Tuuvas)), read as data only. The app names him with these links in Settings > Game
controllers and in the Setup wizard's plan when it lays out a game controller in his style (Settings > Game controllers >
Classic switches the style off, `--pad-layout classic`). His layouts are always usable: every
important function of a module is reachable without leaving the controller. He gets there with Steam Input:

- The right stick is the mouse.
- The triggers are mouse scroll (zoom) under LB.
- LB and RB are mouse clicks and also Left ALT / Right ALT.

That gives every face button, the D-pad, View / Menu and both stick presses four meanings: base, RB held, LB held and
LB+RB held. An LShift layer holds the camera views (F1 cockpit, F2 external, F6 weapon, F10 map, kneeboard). JoyPro
works without Steam Input, so the layout uses DirectInput buttons and JoyPro modifiers. The comparison with his files was
done per module (counts out of 33 aircraft modules).

| Layer | What Tuuvas puts there (most modules) |
|---|---|
| base | left stick pitch / roll; triggers (one axis) rudder (33 / 33); A / B throttle or collective down / up; X / Y flares / chaff (Y = force trim on helicopters); View weapon change; Menu gun (trigger 1st stage 16, 2nd stage 7); right stick press weapon release (17); left stick press nose wheel steering (16); D-pad trim (up = nose down) |
| RB | A / B airbrake out / in; X / Y flaps down / up; View / Menu autopilot; D-pad navigation (mode, route, waypoints), the DMS or rudder trim; left stick press lights; right stick press cursor / flood lights |
| LB | right stick = TDC slew (21 / 20); right stick press lock (17); left stick press HMD mode / unlock; A / B radar range / zoom; X / Y radar elevation; View radar / ELINT / uncage; Menu EO / TGP; D-pad master modes or TMS (F-16) |
| LB+RB | left stick press gear (22); right stick press canopy (20); A wheel brake (25); B / X NVG gain / drag chute; Y NVG / ECM; View jettison; Menu refuel; D-pad up / down comms (13), left / right engine stop / start |

## The rules JoyPro keeps

1. **The bumpers are the shift buttons.** RB = JoyPro Shift 1 (systems), LB = JoyPro Shift 2 (sensors and weapons). This
   happens in every plan with a game that accepts modifier binds. The planner then plans at least two layers.
2. **Base layer: flying and fighting.**
   - Left stick: pitch / roll.
   - Triggers: rudder.
   - A / B: throttle down / up. The game's throttle buttons are used; DCS FC3 modules catalogue them as RPM down / up.
   - X / Y: flares / chaff (CMS forward / aft). Y is force trim where there is no chaff.
   - Menu: gun. View: weapon change.
   - Right stick press: weapon release. Left stick press: nose wheel steering.
   - D-pad: trim (up = nose down).
   - Right stick: looking around, if the aircraft has throttle buttons. Otherwise it is the throttle.
3. **RB layer: the aircraft's systems.**
   - A / B: airbrake out / in. X / Y: flaps down / up.
   - Left stick press: gear. Menu: wheel brake. View: autopilot.
   - Right stick press: comm menu / radio.
   - D-pad: sensor select (DMS) or navigation. This applies only to aircraft whose right stick looks around. Otherwise the
     RB D-pad stays free for the snap views.
4. **LB layer: sensors.**
   - Right stick: TDC slew. This is a shifted axis; only DCS writes a modifier on an axis.
   - Right stick press: lock / TDC press. Left stick press: HMD mode / unlock.
   - A / B: radar range / field of view. X / Y: radar elevation.
   - View: radar / ELINT. Menu: TGP / EO.
   - D-pad: TMS or master modes.
5. **Deterministic table, first function wins.** Each control lists its functions in order. For each aircraft, the first
   function that aircraft has takes the control. An input serves several functions only for aircraft that have nothing in
   common. The planner's hard rules still decide (a veto skips the entry). What the table placed stays like the user's own
   controls. The planner fills the rest with its usual rules. There is no LLM at runtime.
6. **Behind a bumper is reachable.** A bumper is under the index finger while the thumbs stay on the sticks. On a pad the
   wheel brake and the comm menu (`wheelbrakes_button`, `comm1..4`, `easycomms`) may sit behind a bumper, although JoyPro
   keeps them unshifted on a HOTAS. The gun, the weapon release and the countermeasures always stay unshifted.
7. **Games without modifier binds** (X-Plane, Arma, Wardogs, Fate of the Galaxy and others): the bumpers stay buttons.
   RB is the gun and LB the weapon release, under the index fingers like a stick's trigger and pickle. Only the core of
   the table is fixed (throttle buttons, gun, release, trim); the planner's importance order places the rest. View / Menu
   stay base buttons there.
8. **Two trigger axes** (DualSense / DualShock 4 in DirectInput, without Steam Input or DS4Windows) and no pedals, twist
   or rocker in the setup: the rudder goes on the right stick's left / right. No look axis goes on that stick, because a
   diagonal push would yaw and look at once. Looking around goes to the snap views on the RB D-pad. L2 / R2 become the toe
   brakes.
9. **Labels.** Pad button names ("Menu / Start", "View / Back", "PS button", "create button") are button names, not
   cockpit labels. Menu is not an engine start button.

What JoyPro does not do like Tuuvas:

- There is no combined LB+RB layer: a plan relation carries one modifier. Its items are folded in:
  - gear → RB + left stick press
  - wheel brake → RB + Menu
  - comms → RB + right stick press
  - canopy, NVG, jettison, refuel → left to the planner
- The right stick is not the mouse. It looks around (or is the throttle), and it is the TDC behind LB.
- There is no LShift camera layer. The views go wherever the planner finds room.

## Small sticks and HOTAS (Tuuvas's lesson on sticks)

What Tuuvas does on a pad - a lot on few buttons, held layers grouped by task - applies to small sticks too
(`SetupPlanner.SmallHands`, since 2.7.17). A setup is "small" when it has no game controller and at most 16 push
buttons on the hands' devices (stick, throttle, collective): an Extreme 3D Pro or T.16000M alone, a T.Flight HOTAS 4 / X,
a Saitek X45. There:

- A held JoyPro shift is worked like a pad bumper. The systems (gear, flaps, airbrake), the radios / PTT and the sensors
  (TMS, radar, views) may go behind it.
- The gun, the weapon release, the countermeasures, the wheel brake and the trim never go behind a shift.
- A stick without a throttle device keeps its base under the free left hand (the throttle slider is there): its base
  buttons count as in reach.
- A stick grip alone without a lever or slider (VKB Gladiator, Virpil Alpha): the throttle step buttons are the throttle,
  rank above the weapons and stay unshifted.
- The snap views keep their hat: a TMS or CMS set that is behind a shift only by this rule never takes the look-around's
  hat layer from some aircraft of a hangar, and the snap views take such a hat back (look is a hard gate; placement sweep
  2026-12-23, T.Flight HOTAS 4 in the typical DCS hangar).
- The layers apply up to the middle of "Where should functions go?" (the default). Past it the real aircraft's positions
  win and the plan is the old one: the layers moved functions off their real HOTAS places and flattened the slider's
  fidelity curve.
- Rich setups (Warthog, VKB + STECS, Virpil, Orion, T.16000M + TWCS: more than 16 buttons) are not touched; the smoke's
  per-gate baseline of the popular setups guards that.

`engine setup eval --setups small` adds the small setups (T.16000M, VKB Gladiator NXT and Virpil Alpha alone, T.Flight
HOTAS X, X52, X45, T.Flight HOTAS 4 + TFRP pedals); `--no-small-layers` plans them the old way for before / after numbers.
The T.Flight Stick X, HOTAS One and HOTAS 5 are left out: their catalog entries are incomplete (no published button
numbers).

Measured 2026-12-22 (after side re-measured 2026-12-23 with the snap-view rule) on all 125 audit targets (every DCS module, every wizard game), the small setups and the Extreme 3D /
T.Flight HOTAS 4 rows, without (`--no-small-layers`) and with the held-shift layers. Same eval rules on both sides. Hard
pass = rows passing every hard gate; time-critical complete = rows where every time-critical essential is reached.
"Push buttons" counts buttons, not hat directions, so a VKB Gladiator NXT alone (15 buttons, three hats) is small too.

| Group | Class | Rows | Hard pass before -> after | Essentials % before -> after | Time-critical complete % before -> after |
|---|---|---|---|---|---|
| DCS jet | stick alone | 102 | 102 -> 102 | 89.6 -> 95.3 | 13.7 -> 45.1 |
| DCS jet | cheap HOTAS | 204 | 203 -> 204 | 92.0 -> 96.4 | 17.2 -> 71.6 |
| DCS jet | small + pedals | 51 | 51 -> 51 | 93.2 -> 99.7 | 17.6 -> 96.1 |
| DCS jet | grip alone | 102 | 99 -> 100 | 87.7 -> 89.4 | 29.4 -> 50.0 |
| DCS prop | stick alone | 50 | 50 -> 50 | 93.2 -> 99.0 | 20.0 -> 88.0 |
| DCS prop | cheap HOTAS | 100 | 100 -> 100 | 92.8 -> 96.7 | 29.0 -> 75.0 |
| DCS prop | small + pedals | 25 | 25 -> 25 | 92.9 -> 100.0 | 16.0 -> 100.0 |
| DCS prop | grip alone | 50 | 50 -> 50 | 90.1 -> 90.1 | 52.0 -> 52.0 |
| DCS heli | stick alone | 26 | 26 -> 26 | 95.4 -> 100.0 | 50.0 -> 100.0 |
| DCS heli | cheap HOTAS | 52 | 52 -> 52 | 95.6 -> 97.8 | 57.7 -> 80.8 |
| DCS heli | small + pedals | 13 | 13 -> 13 | 95.6 -> 100.0 | 53.8 -> 100.0 |
| DCS heli | grip alone | 26 | 25 -> 25 | 94.2 -> 95.3 | 53.8 -> 65.4 |
| other games | stick alone | 70 | 70 -> 70 | 97.7 -> 98.3 | 78.6 -> 82.9 |
| other games | cheap HOTAS | 140 | 140 -> 140 | 97.3 -> 97.6 | 73.6 -> 76.4 |
| other games | small + pedals | 36 | 36 -> 36 | 98.6 -> 98.9 | 86.1 -> 88.9 |
| other games | grip alone | 70 | 36 -> 36 | 87.8 -> 88.1 | 61.4 -> 61.4 |
| all | stick alone | 248 | 248 -> 248 | 93.2 -> 97.4 | 37.1 -> 70.2 |
| all | cheap HOTAS | 496 | 495 -> 496 | 94.0 -> 97.0 | 39.7 -> 74.6 |
| all | small + pedals | 125 | 125 -> 125 | 95.0 -> 99.6 | 40.8 -> 95.2 |
| all | grip alone | 248 | 210 -> 211 | 88.9 -> 89.8 | 45.6 -> 55.2 |

The DCS modules gain most. Many other games have no modifier binds (X-Plane, Arma, FSX / P3D, Fate of the Galaxy), so a
shift layer cannot help there. A grip alone stays weak outside DCS: those games have no throttle step command in their
catalogs, so the grip has no throttle (reported in its own audit class, not part of a target's pass).

## Auto Assign

Auto Assign (relations of the profile onto the devices) uses the same table when a gamepad is the only flying device:

- The bumpers are the shifts, as many as `--max-modifiers` allows. A profile modifier that is already on a bumper keeps
  its name.
- The table runs right after the user's own controls (`--no-style` skips those).
- The TDC copy of the right stick behind LB is offered to the table's functions only, and only for DCS relations.
- With `--max-modifiers 0`, or when no relation's game takes modifiers, RB is the gun and LB the release, and only the
  core is fixed.
- `--pad-layout classic` gives the earlier result.

## Quality bar: the gamepad stage of `engine setup eval`

`engine setup eval` has a gamepad stage (`EngineSetupEvalGamepad.cs`). It runs by default when no `--setups` filter is
given, or with `--setups gamepad`. Its setups:

- Fixed setups: Xbox alone, DualSense alone, DualShock 4 alone, Xbox + Thrustmaster TFRP pedals, Xbox + Leo Bodnar BBI-32
  button box.
- `--gamepad-random N` (default 4) random gamepad setups from the run's seed: a catalog gamepad plus none, one or two of
  pedals / panels / button boxes.
- The regression set `engine/tests/fixtures/setup-eval-gamepad-regression.tsv`. With `--gamepad-regression-file <file>`,
  new failing random setups are saved to it.

Every target of the run is planned for every setup, setup alone. The rows are kept apart from the main rows: the main
counts and thresholds do not change. The stage writes:

- `gamepad.md`: the setups, the per-game table (pad alone and pad + other devices: rows, hard-gate pass rate, coverage,
  in-flight essentials) and every failing row.
- `gamepad.json`, plus `GamepadRows` in `results.json`.
- One summary line: `Gamepad (seed N, ...)`.

Further options: `--min-gamepad-hard-pass <pct>` (the autosetup smoke uses 95) and `--no-gamepad`. With
`--pad-layout classic`, the stage scores the old layout for comparison.

Eval rules for a flying pad (`EngineSetupEvalGates.cs`, `EngineSetupEvalEssentials.cs`):

- A JoyPro shift on the pad's RB / LB counts as reachable for the non-core essentials.
- The pad's View / Menu count as grip buttons.
- A bumper that is a plan modifier is not a trigger for the fire gate.
- A throttle on the right stick's Y is accepted on any gamepad, not only on the Xbox. This is the gamepad default in
  every game without throttle buttons.

### Coverage per game (2026-12-22)

Run: `engine setup eval --setups gamepad --random 0 --gamepad-random 6 --no-pipeline --no-persona --no-typical
--no-pad-alone --no-fill` on all 53 targets (52 games / DCS families plus the all-modules stress row). Setups: the five
fixed ones and six random ones. The run's seed is in the summary line.

Seed 279383120, 11 setups (Xbox, DualSense and DualShock 4 alone, Xbox + TFRP pedals, Xbox + BBI-32, random: Xbox + VPforce pedal conversion, Xbox + Logitech Cessna pedals + Arduino Leonardo board, 2 x Xbox alone, 2 x DualShock 4 alone), 579 rows. Pad alone: hard gates 100 %, coverage 90.9 %, in-flight essentials 99.6 %, rows with every time-critical essential unshifted 97.4 %. Pad + other devices: hard gates 100 %, coverage 92.6 %, essentials 96.6 %, time-critical complete 68.6 % (the comm menu / PTT and the target hat behind a bumper, by design). The same seed with `--pad-layout classic` (the plan before 2.7.17, 52 targets without the stress row): pad alone hard gates 75.8 % (DualSense / DualShock 4: no rudder, throttle-on-stick gate), coverage 83.4 %, essentials 90.7 %, time-critical complete 54.0 %; pad + other devices hard gates 100 %, coverage 88.1 %, essentials 88.2 %, time-critical complete 40.4 %.

| Game | Targets | Pad alone: rows | hard pass % | coverage % | essentials % | Pad + others: rows | hard pass % | coverage % | essentials % | Failing gates |
|---|---|---|---|---|---|---|---|---|---|---|
| AceCombat7 | 1 | 7 | 100.0 | 100.0 | 100.0 | 4 | 100.0 | 100.0 | 100.0 | - |
| Arma2 | 1 | 7 | 100.0 | 92.2 | 90.5 | 4 | 100.0 | 90.9 | 83.3 | - |
| Arma2OA | 1 | 7 | 100.0 | 82.4 | 87.1 | 4 | 100.0 | 88.5 | 85.0 | - |
| Arma3 | 2 | 14 | 100.0 | 82.6 | 94.4 | 8 | 100.0 | 86.5 | 85.8 | - |
| ArmaReforger | 1 | 7 | 100.0 | 100.0 | 100.0 | 4 | 100.0 | 100.0 | 100.0 | - |
| Battlefield2042 | 1 | 7 | 100.0 | 100.0 | 100.0 | 4 | 100.0 | 100.0 | 100.0 | - |
| Battlefield6 | 1 | 7 | 100.0 | 100.0 | 100.0 | 4 | 100.0 | 100.0 | 100.0 | - |
| DCS | 17 | 119 | 100.0 | 96.4 | 100.0 | 68 | 100.0 | 96.8 | 96.2 | - |
| EliteDangerous | 1 | 7 | 100.0 | 82.4 | 100.0 | 4 | 100.0 | 83.9 | 100.0 | - |
| FalconBMS | 1 | 7 | 100.0 | 96.6 | 100.0 | 4 | 100.0 | 100.0 | 100.0 | - |
| FateOfTheGalaxy | 1 | 7 | 100.0 | 71.4 | 100.0 | 4 | 100.0 | 75.0 | 100.0 | - |
| FSX | 1 | 7 | 100.0 | 84.6 | 100.0 | 4 | 100.0 | 88.5 | 95.0 | - |
| FSXSE | 1 | 7 | 100.0 | 84.6 | 100.0 | 4 | 100.0 | 88.5 | 95.0 | - |
| GRebels | 1 | 7 | 100.0 | 100.0 | 100.0 | 4 | 100.0 | 100.0 | 100.0 | - |
| HLLVietnam | 1 | 7 | 100.0 | 100.0 | 100.0 | 4 | 100.0 | 100.0 | 100.0 | - |
| IL21946 | 1 | 7 | 100.0 | 78.6 | 100.0 | 4 | 100.0 | 82.2 | 95.5 | - |
| IL2CoD | 1 | 7 | 100.0 | 78.6 | 100.0 | 4 | 100.0 | 82.2 | 100.0 | - |
| IL2CoDBlitz | 1 | 7 | 100.0 | 78.6 | 100.0 | 4 | 100.0 | 82.2 | 100.0 | - |
| IL2Game | 1 | 7 | 100.0 | 91.1 | 100.0 | 4 | 100.0 | 92.2 | 95.8 | - |
| IL2Korea | 1 | 7 | 100.0 | 87.5 | 100.0 | 4 | 100.0 | 90.6 | 96.2 | - |
| MSFS2020 | 1 | 7 | 100.0 | 80.8 | 100.0 | 4 | 100.0 | 86.6 | 94.4 | - |
| MSFS2024 | 1 | 7 | 100.0 | 78.0 | 100.0 | 4 | 100.0 | 80.8 | 94.4 | - |
| NuclearOption | 1 | 7 | 100.0 | 91.7 | 100.0 | 4 | 100.0 | 93.8 | 100.0 | - |
| P3D4 | 1 | 7 | 100.0 | 84.6 | 100.0 | 4 | 100.0 | 88.5 | 95.0 | - |
| P3D5 | 1 | 7 | 100.0 | 84.6 | 100.0 | 4 | 100.0 | 88.5 | 95.0 | - |
| P3D6 | 1 | 7 | 100.0 | 84.6 | 100.0 | 4 | 100.0 | 88.5 | 95.0 | - |
| ProjectWingman | 1 | 7 | 100.0 | 92.9 | 100.0 | 4 | 100.0 | 100.0 | 100.0 | - |
| StarCitizen | 1 | 7 | 100.0 | 77.8 | 100.0 | 4 | 100.0 | 80.6 | 100.0 | - |
| TinyCombatArena | 1 | 7 | 100.0 | 80.2 | 100.0 | 4 | 100.0 | 88.5 | 90.9 | - |
| VTOLVR | 1 | 7 | 100.0 | 76.0 | 100.0 | 4 | 100.0 | 85.7 | 95.0 | - |
| VTOLVRNative | 1 | 4 | 100.0 | 100.0 | 100.0 | 3 | 100.0 | 83.3 | 100.0 | - |
| Wardogs | 1 | 7 | 100.0 | 100.0 | 100.0 | 4 | 100.0 | 100.0 | 100.0 | - |
| WarThunder | 1 | 7 | 100.0 | 82.1 | 100.0 | 4 | 100.0 | 87.5 | 100.0 | - |
| X4 | 1 | 7 | 100.0 | 89.5 | 100.0 | 4 | 100.0 | 93.3 | 100.0 | - |
| XPlane11 | 1 | 7 | 100.0 | 69.8 | 100.0 | 4 | 100.0 | 72.2 | 86.1 | - |
| XPlane12 | 1 | 7 | 100.0 | 69.8 | 100.0 | 4 | 100.0 | 73.6 | 88.9 | - |
| **all** | 53 | 368 | 100.0 | 89.7 | 99.4 | 211 | 100.0 | 91.6 | 96.0 | |

### Per-target audit (2026-12-22)

`engine setup eval --dcs-modules all --audit` ([auto-setup-eval.md](auto-setup-eval.md#per-target-audit)) on every DCS
module (89 hangars, crew seats folded in) and every wizard game (36 targets): the five fixed pads plus four random pads
of seed 922261, Extreme 3D, T.16000M alone, T.Flight HOTAS 4 / X, X52, X45, T.Flight HOTAS 4 + TFRP, Warthog + TFRP,
T.16000M FCS, VKB EVO + STECS, four random setups of seed 922261 and the regression set. The full table is the
`audit.md` / `audit.json` that `--audit` writes.

**All 125 targets pass every hard gate on every fixed setup** (the first run, on the pads and five stick setups before the fixes: 99 of 125). Cell = hard-gate passes /
rows, essentials % / time-critical complete %. "Cheap HOTAS" includes T.Flight HOTAS 4 + TFRP. The random column is the
four random setups of the seed (reported, not part of the pass); the regression set (48 deliberately hard setups from
earlier failures) passes 65 % of its rows and is in the full table.

| Game | Targets | Pass | pad alone | pad + devices | stick alone | cheap HOTAS | stick + throttle | random |
|---|---|---|---|---|---|---|---|---|
| DCS heli | 13 | 13 | 39/39, 100 / 100 | 91/91, 98 / 78 | 26/26, 100 / 100 | 65/65, 98 / 85 | 39/39, 98 / 82 | 51/52, 97 / 75 |
| DCS jet | 51 | 51 | 153/153, 100 / 98 | 357/357, 97 / 70 | 102/102, 95 / 44 | 255/255, 97 / 75 | 153/153, 98 / 78 | 204/204, 97 / 74 |
| DCS prop | 25 | 25 | 75/75, 100 / 100 | 175/175, 96 / 64 | 50/50, 99 / 88 | 125/125, 97 / 80 | 75/75, 99 / 87 | 100/100, 98 / 75 |
| AceCombat7 | 1 | 1 | 3/3, 100 / 100 | 7/7, 100 / 100 | 2/2, 100 / 100 | 5/5, 100 / 100 | 3/3, 100 / 100 | 4/4, 100 / 100 |
| Arma2 | 1 | 1 | 3/3, 93 / 67 | 7/7, 92 / 43 | 2/2, 100 / 100 | 5/5, 91 / 20 | 3/3, 100 / 100 | 4/4, 100 / 100 |
| Arma2OA | 1 | 1 | 3/3, 90 / 33 | 7/7, 91 / 29 | 2/2, 95 / 50 | 5/5, 92 / 20 | 3/3, 100 / 100 | 4/4, 100 / 100 |
| Arma3 | 2 | 2 | 6/6, 94 / 50 | 14/14, 87 / 29 | 4/4, 94 / 50 | 10/10, 93 / 40 | 6/6, 95 / 50 | 8/8, 95 / 50 |
| ArmaReforger | 1 | 1 | 3/3, 100 / 100 | 7/7, 100 / 100 | 2/2, 100 / 100 | 5/5, 100 / 100 | 3/3, 100 / 100 | 4/4, 100 / 100 |
| Battlefield2042 | 1 | 1 | 3/3, 100 / 100 | 7/7, 100 / 100 | 2/2, 100 / 100 | 5/5, 100 / 100 | 3/3, 100 / 100 | 4/4, 100 / 100 |
| Battlefield6 | 1 | 1 | 3/3, 100 / 100 | 7/7, 100 / 100 | 2/2, 100 / 100 | 5/5, 100 / 100 | 3/3, 100 / 100 | 4/4, 100 / 100 |
| EliteDangerous | 1 | 1 | 3/3, 100 / 100 | 7/7, 100 / 100 | 2/2, 100 / 100 | 5/5, 100 / 100 | 3/3, 100 / 100 | 4/4, 100 / 100 |
| FalconBMS | 1 | 1 | 3/3, 100 / 100 | 7/7, 100 / 100 | 2/2, 89 / 0 | 5/5, 92 / 20 | 3/3, 91 / 67 | 3/4, 95 / 50 |
| FateOfTheGalaxy | 1 | 1 | 3/3, 100 / 100 | 7/7, 100 / 100 | 2/2, 100 / 100 | 5/5, 100 / 100 | 3/3, 100 / 100 | 4/4, 100 / 100 |
| FSX | 1 | 1 | 3/3, 100 / 100 | 7/7, 96 / 57 | 2/2, 90 / 0 | 5/5, 98 / 80 | 3/3, 100 / 100 | 4/4, 100 / 100 |
| FSXSE | 1 | 1 | 3/3, 100 / 100 | 7/7, 96 / 57 | 2/2, 100 / 100 | 5/5, 98 / 80 | 3/3, 100 / 100 | 4/4, 100 / 100 |
| GRebels | 1 | 1 | 3/3, 100 / 100 | 7/7, 100 / 100 | 2/2, 100 / 100 | 5/5, 100 / 100 | 3/3, 100 / 100 | 4/4, 100 / 100 |
| HLLVietnam | 1 | 1 | 3/3, 100 / 100 | 7/7, 100 / 100 | 2/2, 100 / 100 | 5/5, 100 / 100 | 3/3, 100 / 100 | 4/4, 100 / 100 |
| IL21946 | 1 | 1 | 3/3, 100 / 100 | 7/7, 95 / 43 | 2/2, 96 / 50 | 5/5, 91 / 20 | 3/3, 94 / 33 | 4/4, 98 / 75 |
| IL2CoD | 1 | 1 | 3/3, 100 / 100 | 7/7, 100 / 100 | 2/2, 100 / 100 | 5/5, 98 / 80 | 3/3, 100 / 100 | 4/4, 100 / 100 |
| IL2CoDBlitz | 1 | 1 | 3/3, 100 / 100 | 7/7, 100 / 100 | 2/2, 100 / 100 | 5/5, 98 / 80 | 3/3, 100 / 100 | 4/4, 100 / 100 |
| IL2Game | 1 | 1 | 3/3, 100 / 100 | 7/7, 96 / 57 | 2/2, 100 / 100 | 5/5, 97 / 60 | 3/3, 97 / 67 | 4/4, 98 / 75 |
| IL2Korea | 1 | 1 | 3/3, 100 / 100 | 7/7, 97 / 57 | 2/2, 100 / 100 | 5/5, 97 / 60 | 3/3, 97 / 67 | 4/4, 98 / 75 |
| MSFS2020 | 1 | 1 | 3/3, 100 / 100 | 7/7, 95 / 57 | 2/2, 94 / 50 | 5/5, 98 / 80 | 3/3, 100 / 100 | 4/4, 100 / 100 |
| MSFS2024 | 1 | 1 | 3/3, 100 / 100 | 7/7, 97 / 71 | 2/2, 94 / 50 | 5/5, 98 / 80 | 3/3, 100 / 100 | 4/4, 100 / 100 |
| NuclearOption | 1 | 1 | 3/3, 100 / 100 | 7/7, 100 / 100 | 2/2, 100 / 100 | 5/5, 98 / 80 | 3/3, 93 / 33 | 4/4, 97 / 75 |
| P3D4 | 1 | 1 | 3/3, 100 / 100 | 7/7, 96 / 57 | 2/2, 100 / 100 | 5/5, 98 / 80 | 3/3, 100 / 100 | 4/4, 100 / 100 |
| P3D5 | 1 | 1 | 3/3, 100 / 100 | 7/7, 96 / 57 | 2/2, 90 / 0 | 5/5, 98 / 80 | 3/3, 100 / 100 | 4/4, 100 / 100 |
| P3D6 | 1 | 1 | 3/3, 100 / 100 | 7/7, 96 / 57 | 2/2, 100 / 100 | 5/5, 98 / 80 | 3/3, 100 / 100 | 4/4, 100 / 100 |
| ProjectWingman | 1 | 1 | 3/3, 100 / 100 | 7/7, 100 / 100 | 2/2, 100 / 100 | 5/5, 100 / 100 | 3/3, 100 / 100 | 4/4, 100 / 100 |
| StarCitizen | 1 | 1 | 3/3, 100 / 100 | 7/7, 100 / 100 | 2/2, 100 / 100 | 5/5, 100 / 100 | 3/3, 96 / 67 | 4/4, 100 / 100 |
| TinyCombatArena | 1 | 1 | 3/3, 100 / 100 | 7/7, 92 / 57 | 2/2, 100 / 100 | 5/5, 100 / 100 | 3/3, 100 / 100 | 4/4, 100 / 100 |
| VTOLVR | 1 | 1 | 3/3, 100 / 100 | 7/7, 96 / 57 | 2/2, 100 / 100 | 5/5, 92 / 20 | 3/3, 100 / 100 | 4/4, 98 / 75 |
| VTOLVRNative | 1 | 1 | 2/2, 100 / 100 | 6/6, 100 / 100 | - | 1/1, 100 / 100 | 3/3, 100 / 100 | 4/4, 100 / 100 |
| Wardogs | 1 | 1 | 3/3, 100 / 100 | 7/7, 100 / 100 | 2/2, 100 / 100 | 5/5, 100 / 100 | 3/3, 100 / 100 | 4/4, 100 / 100 |
| WarThunder | 1 | 1 | 3/3, 100 / 100 | 7/7, 100 / 100 | 2/2, 92 / 0 | 5/5, 98 / 80 | 3/3, 100 / 100 | 4/4, 98 / 75 |
| X4 | 1 | 1 | 3/3, 100 / 100 | 7/7, 100 / 100 | 2/2, 100 / 100 | 5/5, 100 / 100 | 3/3, 100 / 100 | 4/4, 100 / 100 |
| XPlane11 | 1 | 1 | 3/3, 100 / 100 | 7/7, 87 / 43 | 2/2, 100 / 100 | 5/5, 100 / 100 | 3/3, 100 / 100 | 4/4, 97 / 75 |
| XPlane12 | 1 | 1 | 3/3, 100 / 100 | 7/7, 89 / 43 | 2/2, 100 / 100 | 5/5, 100 / 100 | 3/3, 100 / 100 | 4/4, 97 / 75 |
| **all** | 125 | 125 | 374/374, 100 / 98 | 874/874, 97 / 71 | 248/248, 97 / 69 | 621/621, 97 / 77 | 375/375, 98 / 84 | 498/500, 98 / 79 |

Weakest targets (essentials / time-critical on the fixed setups): Arma 3 planes (85 % / 0 %: Arma has no modifier binds,
and its gear / flaps / brake need more buttons than a small stick has), MiG-29 Fulcrum (92 % / 0 %: its only airbrake
command is a held switch; the eval now accepts it, after this run), Arma 2 / 2 OA helicopters, IL-2 1946. In DCS, the
F-16C, F-14 and A-10C have the lowest time-critical share on small sticks: they have the most grip functions.

Fixed by the audit:

- Fire gate on single-stage triggers (F-86F, Su-25 / 25T, SA342, A-4E-C, I-16, Mi-24P, Mi-8 game mode): a "gun / rocket"
  trigger row was read as a separate bomb-release stage; the gun now takes the single-stage trigger.
- Wheel brake of the MiG-15bis / MiG-19P game modes: a nose-wheel style row took the "Wheel Brake On" command.
- Stick alone with a twin (Mosquito) or a boost lever (P-47): both throttles now share the one slider.
- Star Citizen on an Xbox pad: its forward / aft thrust lost the right stick to looking around.
- F-14 on a pad: the RIO seat reserved the right stick's Y for a throttle it does not have.
- X-Plane on an X52: its own look-around now gets a hat (the TMS-like commands are no civil essential).
- Catalog: throttle step commands (82 modules), A-4E-C essentials, F-100D, F-14BU, OH-58D collective, L-39 / La-7 brake
  lever, L-39 / MB-339 RPM duplicates.
- F-16C / F/A-18C game modes have no wheel brake command in DCS: the gate says "game limit" (n/a).

Not covered, or open:

- **Throttle buttons in the function catalog: done (2026-12-22).** `DB/Functions/DCS.tsv` now maps the throttle or
  collective step commands of 82 modules to `throttle_up_button` / `throttle_down_button` (status `new`), Tuuvas's
  command where he used one (F-14, JF-17, AJS37, F4U-1D, MiG-21bis, F-4E, A-4E-C), the collective up / down for the
  helicopters (CH-47F: "Flight COLLECTIVE UP / DOWN"). They are planned only where no lever, slider or collective axis
  exists (a pad, a stick grip alone), so HOTAS plans do not change. F-16C and F/A-18C game modes (`_easy`) have no step
  command in DCS.
- **Time-critical essentials behind a bumper.** The PTT / comm menu and the target hat sit behind a bumper by design (as
  in Tuuvas's files). The eval's "every time-critical essential without a modifier" share is therefore lower than on a
  HOTAS. The hard gates pass.
- **Combo layer (LB+RB).** Not supported by the plan model; see above.
- **Settings page.** There is no GUI toggle for controller / classic yet. The engine option defaults to the controller
  layout.
