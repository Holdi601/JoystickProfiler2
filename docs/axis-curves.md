# Axis curve manager

Every axis relation has one set of axis values that all games get, the **base** (the row **Relation curve** on the
Binds page, up to 2.7.9 "Default curve", up to 2.6.5 "All games"): invert, slider, dead zone,
saturation X/Y and curvature (one value) or an 11-point user curve. These are DCS's filter parameters and what JoyPro
has always stored on the bind. On top of the base a relation can hold **tuning per scope**:

| Scope | Example | Used for |
|---|---|---|
| `plane:<game>:<plane>` | `plane:DCS:F-16C_50` | one aircraft of one game |
| `game:<game>` | `game:IL2Korea` | every aircraft of a game |
| `family:<family>` | `family:il2` | games with the same response model and files (il2 = Great Battles + Korea, vtolvr, arma2 = Arma 2 + OA, xplane = X-Plane 11 + 12, msfs = MSFS 2020 + 2024) |
| `base` | | every game without its own tuning (the relation curve) |
| `device` | `JOY_Z` of a throttle | every relation bound to that physical axis without a relation curve of its own |

A game looks for the most specific scope: plane, then game, then family, then base, then the device axis curve. When it falls back to the base and
its response model has parameters of its own (IL-2 Korea's exponent), JoyPro **fits** them to the base curve: the
model's parameters that reproduce the base curve best (least squares on 20 points of the stick travel). So one curve
set once is carried to every game as closely as each game can express it, and any game or aircraft can still get its
own values.

## Four layers (2.7.10)

```
Device axis curve   (profile DeviceAxisCurves["device|axis"], devices axis-curve / binds tuning set --scope device)
  -> Relation curve (the bind's own values = base)
    -> Game curve   (TuningOverrides game:/family:)
      -> Aircraft curve (TuningOverrides plane:)
Resolve: aircraft > game > family > relation > device > straight line
```

- **Device axis curve** (`BindTuning.DeviceCurve`, `CoreProfile.DeviceAxisCurves`, `[OptionalField]`, a
  `Dictionary<string,string>` so JoyPro 1 skips it): dead zone, saturation X/Y and curvature / user curve per
  "device|axis". Invert, slider, model parameters and curve points stay per relation (the device row hides invert and
  slider). Undo/history: `CurrentItems` / the "Device axis curves" section; device rename and `devices replace` move the
  curves (`BindTuning.RenameDevice`).
- **The relation curve inherits** when its shape (dz, sx, sy, cv) is a straight line and the bind has no
  `TuningOverrides["own-curve"]` marker: `BindTuning.RelationLevel(bind, out source)` gives `device` (the device curve
  with the bind's invert/slider) or `base`. A relation curve saved with the same shape as the device curve is stored as a
  straight line (stays inherited; an invert-only change keeps inheriting); a straight line saved over a device curve
  sets `own-curve`. `binds tuning clear --scope base` removes the own relation curve (only while a device curve exists).
- Without device curves every path is the old one: `RelationLevel` returns the bind (`base`), the DCS export only
  resolves per aircraft when a scope or a device curve exists, so profiles without device curves export byte-identical.
- `binds tuning show`: `RelationSource` (`base` / `device` / `none`), `RelationCurve`, `Device`, `Axis`, text lines
  "Device axis curve: ...", "Relation curve: inherits from the device axis curve".
- GUI: the rows **Device axis curve** and **Relation curve** come first in **Applies to**; an inherited row says
  "inherits from <layer>"; the dashed orange line is the curve it inherits.

## Follow the curve of (2.7.10)

Dual throttles: `binds tuning link "Thrust Right" --to "Thrust Left"` stores `TuningOverrides["link"] = "Thrust Left"`
on the follower (`IsTuningScopeKey` skips `link`, `detent` and `own-curve`). `BindTuning.Effective(bind)` builds the
view the resolve uses: the leader's slider, shape, scopes and detent settings with the follower's relation, device,
axis and invert (`ResolveWithoutDetent` / `ResolveBase` patch `Inverted` from the follower's own resolution, so each
lever keeps its invert per scope); `EngineAxisDetents.Resolve` takes `SettingsOf(Effective(bind))`, the calibration
stays the follower's per device axis. With a leader without a relation curve each lever inherits its own device axis
curve. Rules:
- no chains or cycles (`LinkProblem`: itself, a follower as leader); `link` refuses them. A relation others follow may
  follow another one: its followers are linked to the new leader with it;
- leader missing (removed, renamed away, no axis relation): `LeaderOf` gives null, the follower resolves its own
  stored curves, `binds tuning show` warns ("Warning: follows the curve of 'X', but ...: it uses its own curves.");
- `binds tuning set` / `binds detent set` on a follower write to the leader ("Stored on '...'"); `--inverted` goes to
  the follower's own scope (`SetOwnInvert`);
- relation rename keeps links (`BindTuning.RenameLinks`); an import whose tuning carries a link to a relation that is
  not in the profile warns (`WarnLinkedImport`) instead of silently splitting the pair;
- `unlink` copies the leader's scopes, shape and slider with the follower's own invert per scope (one undo step);
  `--keep-own` drops the link only.
GUI: **Follow the curve of** [relation] **Follow** above the Applies-to list; while following a callout "Follows the
curve of X" with **Stop following** (orange with the problem when the leader is missing); the leader says "Followed
by ...". Smoke: `engine/tests/smoke/axislayers.ps1`.

## Applies to: the GUI's checkboxes (2.6.5)
The Binds page's axis response has no scope dropdown any more (users did not understand it). **Applies to** lists the
**Device axis curve** (`device`, 2.7.10), the **Relation curve** (`base`), each game of the relation (`game:<g>`), under DCS each active aircraft (`plane:DCS:<p>`, display names
from the media index with the seat: "AH-64D BLK.II CPG"; two rows with one name show the id) and a family row where it
applies (two of its games in the relation, or a `family:` tuning stored). Only DCS has aircraft rows: it is the only game
whose export resolves per aircraft (`EngineSync`: `plane` only for `Kind == "dcs"`; MSFS 2024's per-aircraft input
records share the device's Sensitivity page, written per device axis). Next to each row: "own curve", "same as A, B"
(aircraft of the game with an identical own curve, compared as `AxisTuning.Parse(..).Format()`), "inherits from DCS" / "inherits
from Relation curve" (2.7.10; before "uses DCS" / "uses the default curve"), from `binds tuning show`'s `Uses`.

Where it comes from (2.7.5, `AxisTuningScopeItem.StatusKind`): a mark before the text tells set from inherited at a
glance: **set by you** (blue, an own curve), **detent mode** (green, "bends the relation curve": `Uses.Detent`),
**blocks detent mode** (orange: an own curve, the row's or its game's, keeps detent mode off, `Uses.Blocked`; the game
row then says "own curve, wins over detent mode for the aircraft below"); an inherited curve has no mark and is in
italics. One line above the list sums up the relation ("Now: F-5E Tiger II: detent mode (bends the relation curve)";
grouped by what they get, at most three names then "and N more"); with the section closed it is the header's second
line. When Save is off or detent mode is kept off for the ticked rows, an orange notice above the buttons says why in
one line with the one click out: **Edit the relation curve instead** (ticks the **Relation curve**: the curve detent mode
bends; no save plan line is shown next to the greyed Save then) or **Hand <aircraft> to detent mode** (`binds tuning
clear` of the blocking scopes, one run, one Ctrl+Z). "Use the game's curve again" only shows while a ticked row has an
own curve to remove.

Ticking (`MainWindowViewModel.AxisTuningAppliesTo.cs`): aircraft of one game can be ticked together; the game row ticks
its **default set**, the aircraft without an own curve (on a fresh relation all of them); any other row is ticked alone.
The save plan (said above the buttons):
- the default set or more ticked: `binds tuning set --scope game:DCS` (one curve the aircraft keep following, not a copy
  per aircraft); ticked aircraft with an own curve get `--clear-scope plane:DCS:<p>` in the same run and the page says
  "This replaces the own curve of ..." before;
- a real subset: `--scope plane:DCS:<p>` per ticked aircraft (curves differing today: said, the first ticked one's
  shown, never merged);
- the **Device axis curve** / the **Relation curve** / a game without aircraft / a family: that scope.
One engine run each, so one history version (Ctrl+Z). "Use the game's curve again" = `binds tuning clear` with a
`--scope` per ticked row that has an own curve. Copy to another axis sends the plan's `--scope`s (no `--clear-scope`) to
the other relation. The ticks last saved are kept per relation in `list-preferences.json` (`AxisCurveTicks`: `game:DCS`
for the default set, else the scopes) and ticked again when the relation opens; without one the game with aircraft rows
starts on its default set, else the **Relation curve**. **Curves now** groups the aircraft by shared curve; a click ticks the group.

Storage: `Bind.TuningOverrides` (`[OptionalField] Dictionary<string, string>`), scope -> `AxisTuning.Format()`
(`inv=0;sl=0;dz=0.05;sx=1;sy=1;cv=0.2;n.sensitivity=22`). Framework types only, so JoyPro 1 still opens the profile
(binary formatter version tolerance skips the unknown member).

## Units: what the number boxes show (`AxisModel.Units`, `AxisParameter.DisplayScale`)
Min, Max, Step and Default of a parameter, the profile, the export and the engine's `binds tuning` options are always in
the stored unit. Only the GUI's number boxes, the range next to them, the curve's labels and the live line follow
`DisplayScale`.

- **DCS** (scale 100, also the base scope, which uses DCS's model): `Scripts\Input\AxesTuneDialog.lua` shows
  `value * 100` in its edit boxes and reads `text / 100`, kept in the slider's range. Dead zone, saturation X/Y and the 11
  user curve points run 0..100 there (stored 0..1, step 0.01, page step 0.1), curvature -100..100 (stored -1..1; the
  dialog's tooltip says "between 0 and 100" also for this box, but its slider's range is -1..1). In and Out show
  `value * 100`, on a slider axis `(value * 100 + 100) / 2`; JoyPro's curve and live line do the same (`in 50 -> out 40`).
- **Precision**: the dialog's boxes take whole numbers (`acceptDecimalPoint = false`), so its files normally have two
  decimals; its float slider can leave more. JoyPro steps by 1 (Shift 10) as the dialog does and also takes decimals in
  the box (8.5 is 0.085). A loaded value is never parsed back from what the box shows: `AxisParameterEditor.Value` keeps it,
  `binds tuning show` gives the base scope with every digit (`AxisTuning.FormatExact`) and Save sends every digit, so a
  load and a save change nothing. Scopes keep six decimals as they always did (`AxisTuning.Format`): four of a shown
  0..100. The white points on the curve move in whole numbers on DCS.
- **Outside the range**: while typed, a message and no save; Enter or leaving the box puts it back to the nearest end and
  a line under the box says so (`INumberBoxOwner`). 0 < |x| < 1 typed in a box of 0..100 is valid but asks "Did you mean
  8?" (0..1 was the unit up to 2.6.3).
- **Every other model** keeps its game's unit (scale 1) and says it in `AxisModel.Units` (`binds tuning models`, the line
  above the boxes): Falcon BMS's steps 0..3, FSX's 0..127, MSFS's %, Arma 3's dead zone 0..0.1, War Thunder's file units...

## Response models (`engine/AxisTuning.cs`)
The file is plain math with no engine dependencies; the GUI links it for the live preview.

- **DCS** (`dcs`), the formula of DCS's axis-tune widget (`bin\lua-gui_axes_tune.dll`; the widget only returns 0
  without a GUI, so JoyPro computes the curve itself):
  - centred axis: u = |x|; u <= dead zone -> 0; u >= saturation X -> saturation Y; else t = (u - dz) / (sx - dz),
    curvature k != 0: t = expm1(10 k t) / expm1(10 k); output = sy * t with the sign of x (invert flips it);
  - user curve (11 values): natural cubic spline through the points at 0, 0.1, .. 1 instead of the curvature
    (output not scaled by saturation Y);
  - slider: u = (x + 1) / 2, output = 2 f(u) - 1.
- **IL-2 Series: Korea** (`il2korea`), fitted to the tables the game compiles (see `docs/games/il2-korea.md`): dead
  zones, quadratic Bezier exponent, centre offset; matches the game to 1e-6 except the flat side of a centre offset
  (interpolated from measurements, < 0.005).
- **IL-2 Great Battles** (`il2`), fitted to 12 tables the game compiled into `current.map`
  (`tools\e2e\research\Il2GbCurves.ps1`): Korea's curve with exponent = 200 x `sensitivityBallance`; the dead
  zones (`centerDeadZone`, `sideDeadZone`, fractions of the half travel) snap to a 0.02 grid, towards the centre on the
  positive side and away from it on the negative side; error below 1e-4 (0.001 with all three set). The game shows
  0.5 balance and 0.25 dead zone as 100 %. Its "fit" of the base is what JoyPro has always written for centred axes:
  balance = curvature / 2, centre dead zone = dead zone / 4. Korea and Great Battles read each other's keys
  (`family:il2` may hold either; Korea's offset = 100 x `pitchShift`, its one-sided Low/High = 100 x low/high).
  - Pitch `pitchShift` (`global.pitch`): the output at the stick centre, Korea's curve with offset. Matches the game to
    1e-5 with a shift and a balance; with a shift and no balance, or with dead zones on the long side, the game's table
    deviates up to 0.008 / 0.019 (its points snap to round tenths; not modelled).
  - One-sided axes (Slider; `highValuesDeadZone`, `lowValuesDeadZone`, shares of the whole travel): linear over the
    whole travel between the two dead zones, no curve, no grid (error 1e-5). The base's slider becomes low = dead zone,
    high = 1 - saturation X.
- **War Thunder** (`warthunder`, `engine\AxisModels\WarThunder.cs`): the Axis setup dialog's own preview formula
  (`axiscontrols.nut`): `v = x*kMul + kAdd` (after invert), sign taken before clamping to -1..1, dead zone
  `(|v| - innerDeadzone) / (1 - innerDeadzone)`, `y = sign * |v|^(1 + nonlinearity)`; then spread over
  rangeMin..rangeMax (inferred; a one-sided axis shows its 0..1 as -1..1). Also relative control (sensitivity, step) and
  keep value, which do not change the curve. Fit of the base: multiplier = 1 / saturation X, dead zone x multiplier
  (exact for the linear part), nonlinearity 0..3 by least squares; sliders get dead zone 0 and multiplier/correction
  that map the base's travel onto the whole range. Unverified in game (no machine.blk on this PC yet).
- **Microsoft Flight Simulator 2020/2024** (`msfs`, `engine\AxisModels\Msfs.cs`): the device's Sensitivity page
  (sensitivity -/+, neutral, dead zone, extremity dead zone, reactivity; one set per physical axis) and per action no
  sensitivity curve (flag 1024) and axis override (flag 4096 + `<Axis/>`), in the file's units. The curve was measured in
  MSFS 2020 (2026-10-10, exact to 3e-4 on 84 points): the axis is evaluated mirrored (Sensitivity - on the positive stick
  half, zero point at -neutral), dead zone in stick units from that point, then v(1+s)/(1-s+2sv) with s = sensitivity/100
  (at most 0.99), the extremity dead zone caps the output at 1 - e; flag 1024 keeps the dead zone (not rescaled). Fit from
  the base: dead zone, extremity = 1 - saturation Y, one sensitivity for both halves (least squares); a slider base gives
  a linear page. Details: `docs/games/msfs.md`. `AxisModel.SharedPerAxisKeys`
  marks the per-device-axis keys: `binds tuning set` warns when another relation on the same device axis differs.
- **Falcon BMS** (`bms`, `engine\AxisModels\FalconBMS.cs`): the launcher's dead zone and saturation steps (0-3) per
  physical axis, invert, one-sided axes without dead zone, and User.cfg's `g_nAxisExp_AXIS_*` / `g_nAxisSat_AXIS_*` for
  pitch, roll, yaw and cursor X/Y. Preview from the documented ints (DirectInput dead zone/saturation of the half
  travel) and the BMS forum's description of the curve (linear-to-cubic blend, less travel to full output): UNVERIFIED
  in game (`tools\e2e\games\BmsSettings.ps1`, 2026-10-09: 20/21, the launcher's files and Setup checked, entering the
  cockpit for the sweeps failed). The fit from the base takes the nearest steps only, no exponent.
  Game settings: `engine\FfbModels\FalconBMS.cs` (see `docs/games/falcon-bms.md`).
- **Star Citizen** (`starcitizen`, `engine\AxisModels\StarCitizen.cs`): dead zone and saturation per device axis
  (`deviceoptions`), then per joystick slot and option group invert, exponent (1..3) or a 9-point curve (10..90 %,
  ends fixed), sensitivity; linear between dead zone and saturation, curve points joined by straight lines. Documented
  behaviour, not measured (unverified). Fit from the base: best exponent, else the curve; sliders fit to neutral. See
  `docs/games/starcitizen.md`.
- **Elite Dangerous** (`elite`, `engine\AxisModels\EliteDangerous.cs`): per axis element invert and dead zone (0..1,
  file units; `platformDeadzone` = the game's `DefaultPlatformDeadzone` symbol); Slider on the throttle = Throttle Axis
  Range forward only. Invert is written XOR the element's stock direction (docs/games/elite-dangerous.md).
- **X-Plane 11/12** (`xplane`, `engine\AxisModels\XPlane.cs`): X-Plane's per-axis response curve, stops (x, y) in 0..1
  with LINEAR (exact), CATMULL_ROM or CUBIC_AVG interpolation (all three measured in X-Plane 12.4), x = deflection magnitude on
  centred axes and travel on one-sided ones. The stops are explicit control points (`AxisTuning.ControlPoints`,
  Native `cpN`/`cpx<i>`/`cpy<i>`; imported curves, `--curve-points`) or come from dead zone (flat first stop),
  saturation, curvature or the 11-point user curve (11 equally spaced stops). The fit of the base samples the DCS
  curve into LINEAR stops (adaptive, error below 0.001). Also `interp`, `rangeType`/`rangePt0..2` (throttle/prop/mixture
  fixed ranges). Details: `docs/games/xplane.md`.
- **Arma 3** (`arma3`, `engine\AxisModels\Arma3.cs`), read from arma3_x64.exe (see `docs/games/arma3.md`): per device
  and physical axis, DirectInput dead zone `deadZone` (0..0.1), then per half s = `sensitivityPos` / `sensitivityNeg`:
  s >= 0: s v^(1/3) + (1 - s) v, s < 0: |s| v^3 + (1 - |s|) v, times `steepness` (1.0/1.2/1.5/1.9/2.4/3.0), clamped
  to 1. No fit: the base is not written to Arma 3.
- **Arma 2 / OA** (`arma2`, `engine\AxisModels\Arma2.cs`), from ArmA2OA.exe: v^(10^-p) per half after the fixed 7 %
  dead zone, p = `sensitivity` (the Customize slider as shown in game, file value 10^p, both halves). No fit.
- **Arma Reforger** (`reforger`, `engine\AxisModels\ArmaReforger.cs`): the per-bind `InputFilterValue` `multiplier`
  (and `useInvert`); preview x * multiplier (not verified in the game).
- **WARDOGS** (`wardogs`, `engine\AxisModels\Wardogs.cs`): per axis Sensitivity (0.1..2, 1 = unchanged) and DeadZone
  (0..0.5) in the HOTAS page's units, invert. Formula **unverified** (packed code, no preview in the game): invert,
  rescaled dead zone, times sensitivity, clipped at 1. Fit: base dead zone (not for sliders), sensitivity = slope from
  saturation; no curvature. See `docs/games/wardogs.md`.
- **VTOL VR BYOJoystick** (`byoj`, `engine\AxisModels\VtolVr.cs`): invert and the mod's one `Deadzone` number, which is
  the multi-crew takeover threshold on stick/throttles (`takeover`, no effect on the response) and a cut without rescale
  on SOI slew / Articulate Tilt (`cut`); linear otherwise. **VTOL VR native** (`vtolnative`): invert and the toe brakes'
  Rewired `axisRange`. See `docs/games/vtol-vr.md`.
- **Generic** (`generic`): invert and a linear dead zone, for games whose response JoyPro does not model yet.

Arma's curves are per device axis, not per action: every relation exported to the same physical axis must agree; the
export writes the first relation's values (by name) and warns about the others.

Split games (2026-10-11): MSFS and X-Plane are one game per version now (`MSFS2020`/`MSFS2024`, `XPlane11`/`XPlane12`). A
tuning stored for the single game (`game:MSFS`, `game:XPlane`) is moved to the new family (`family:msfs`, `family:xplane`)
when the profile is loaded, so both versions keep using it; `plane:MSFS:<p>` goes to each version's plane scope
(`engine\Games\LegacyGameIds.cs`).

Split family `arma`: until 2026-10-05 `family:arma` held Arma 3, Arma 2 and OA together (generic model: only invert
reached the files). Now Arma 3 has no family and Arma 2 / OA have `family:arma2`; a stored `family:arma` tuning is not
migrated but still read as the last scope for all three games (after the game and the new family), so its invert keeps
working; it has none of the new parameters, so it writes no curve. The GUI no longer offers it.

## Games
- DCS: `plane:DCS:<plane>` -> `game:DCS` -> base, written per aircraft as the diff.lua `filter`. The import keeps a
  second aircraft's different filter as its plane tuning (it used to be dropped).
- IL-2 Korea: `general.pitch` (pitch) and `shared.responses` (other axes); imported as `game:IL2Korea` tuning.
- IL-2 Great Battles: `current.responses` (one row per action, all aircraft), from `game:IL2Game` -> `family:il2` ->
  base. The file has sections `type4Devices`, `type2Devices` (one-sided: actionId, highValuesDeadZone,
  lowValuesDeadZone) and `type1Devices` (centred: actionId, centerDeadZone, sensitivityBallance, sideDeadZone); the
  pitch file `global.pitch` has `type3Devices` (actionId, centerDeadZone, pitchShift, sensitivityBallance,
  sideDeadZone). Survey (`tools\e2e\research\Il2GbAxesSurvey.ps1`, every curve action of `[axiscurves]` in each section,
  compiled by the game): the game applies a row to its action whatever the section (the sections only tell its editor
  which form to show); type2 and type4 compile the same; a type2/type4 row wins over a type1 row; a `global.pitch` row
  wins over `current.responses`; a type3 row in `current.responses` does nothing. JoyPro writes a slider as a type2 row
  (type4 when the action already has one), pitch with a shift to `global.pitch` (only created then), everything else as
  type1, and each action in one section only: the game's own `type2` row `rpc_all_engines_throttles,0,0` used to stay
  in the file and override any throttle setting JoyPro wrote in type1; it is now left out when JoyPro writes the
  throttle (old-vs-new: that line is the only difference, same compiled result). Import reads all sections; a
  type2/type4 row is a slider. The import keeps a row in the base when the base reproduces it (as before) and as `game:IL2Game` tuning when
  it does not (both dead zones set, values beyond the base's range); re-importing a reproducible row drops that tuning.
  Settings > Input devices (UI survey 2026-10-05: Control Mode, Tank Turret Control, mouse Sensitivity/Acceleration/
  Tank aim amplifier/Invert Y, Joystick Noise filter 0..1, Force Feedback Shaking/Feedback power in %, Enable) is
  saved on ACCEPT to `data\input\current.devices`, one URL query line (`ffEnabled=1&ffShaking=1&mouseAcceleration=0&
  ffForce=1&mouseSensitivity=4&mouseInvertYAxis=0&joystickFilter=0.13`), not to `startup.cfg` (unchanged by ACCEPT);
  `current.map` then compiles `use joy(1000.00,0.13);`. `engine ffb set --device * --game IL2Game` (enabled, force,
  amplitude = Shaking, joystickFilter; 0..1) edits that line in place and still writes `startup.cfg` [force_feedback];
  it does not create `current.devices` (the mouse keys have no known defaults) and warns instead. The game also
  rewrites `global.actions` on that ACCEPT. Checked in the game (2026-10-05): with `current.devices` from JoyPro
  (Shaking 0.6, power 0.7, filter 0.25) and `startup.cfg` at 1.0, the recompiled `current.map` had `use joy(1000.00,0.25)`
  and `[force_feedback]` force 0.7 / amplitude 0.6, and the page showed 0.25 / 60 % / 70 %: the game reads
  `current.devices`. An export without IL-2 binds still writes these settings.
- War Thunder: `game:WarThunder` -> base (fitted), written to machine.blk `axes{}` as the game's diff against its base
  preset (`docs/games/war-thunder.md`); import fills every attribute with the value the game uses.
- MSFS 2020 / 2024: `game:MSFS2020` / `game:MSFS2024` -> `family:msfs` -> base (fitted), written to the device's Sensitivity page of the bound axis or, with `axisOverride`, to the action's own `<Axis/>` (`docs/games/msfs.md`).
- Star Citizen: `game:StarCitizen` -> base, written to `actionmaps.xml` (option group of the action on its slot,
  `deviceoptions` of the physical axis) for the axis rebinds JoyPro writes; a relation without own settings leaves the
  game's values. Import stores the file's values as `game:StarCitizen` tuning. Several relations on one group or axis:
  the first by name wins (warning). Game-wide settings (attributes.xml): `engine ffb set --device * --game
  StarCitizen`. Details: `docs/games/starcitizen.md`.
- Elite Dangerous: `game:EliteDangerous` -> base; `<Inverted>`/`<Deadzone>` per axis element, `<ThrottleRange>` from the
  throttle's Slider, game-wide options with `engine ffb set --device * --game EliteDangerous`.
- Fate of the Galaxy (FreeSpace Open): per bind only `INVERTED` (XOR the relative throttle's default; the absolute throttle as it is); dead zone 0..45 and
  sensitivity 0..9 are game-wide (`engine ffb set --device * --game FateOfTheGalaxy --param deadZone=.. sensitivity=..`,
  written into the pilot and the mod's settings). Model `fso`: dead zone x 2 % of the half travel, then
  `p * s + p^5 * (1 - s)`; Slider = the absolute throttle, -10..110 % clipped (docs/games/fate-of-the-galaxy.md).
- X4: no per-axis values in the game; the relations' invert (XOR X4's HOTAS default) and the throttle's Slider become
  the game-wide `invert_*` / `bidirectionalthrottle` params, dead zone and the rest via `engine ffb set --device * --game X4`
  (docs/games/x4.md "Axis settings").
- X-Plane: `axis_response_curve<axis>` lines of the exported Joysticks.prf, imported as `game:XPlane12` / `game:XPlane11` tuning (`family:xplane` for both);
  control sensitivity, X-Plane 11 stability augmentation, flap detents and X-Plane 12's control-loaded flag are game settings
  (`engine ffb set --game XPlane12|XPlane11`). Null zone and centre are calibration and never written.
- Arma 3 / Arma 2 / OA: `JoysticksList` arrays of the profile (per device axis), imported as `game:<game>` tuning;
  device and game settings (mode, analog click, Arma 3's RTD options) through `engine ffb set --game Arma3|Arma2|Arma2OA`.
  Reforger: the axis filter in JoyPro's preset; order rules and game settings in the game's settings files
  (`docs/games/arma-reforger.md`). An export without binds of these games still writes their stored settings.
- `binds tuning set --param` looks the key up in the scope's model first (several models have a `sensitivity` with
  different ranges) and also takes a model's own switches (`useInvert=1`).
- Registry games: the bridge passes the resolved tuning (`GameInputBinding.Tuning`); imported axis values (dead zones
- WARDOGS: `game:Wardogs` (no family), `Sensitivity`/`DeadZone` of each axis line of `GameUserSettings.ini`; game-wide
  Enable HOTAS / Self-Centering Collective via `engine ffb set --device * --game Wardogs` (no force feedback).
- VTOL VR: `game:VTOLVR` (BYOJ) / `game:VTOLVRNative` -> `family:vtolvr`; Settings > Controls (`gameSettings.cfg`,
  rudder options, VR dead zones and haptics) via `engine ffb set --device * --game VTOLVR`, written by the native export.
- An export of a profile without binds for a game with game-wide settings (`IGameWideSettings`) writes only those
  settings and leaves the binds in the game file alone.- Registry games: the bridge passes the resolved tuning (`GameInputBinding.Tuning`); imported axis values (dead zones
  etc.) become that game's tuning instead of the base, so one game's settings no longer leak into DCS.

## Direction per game

**JoyPro's direction is DCS's.** A bind's Invert is DCS's `invert` of that device axis. For a throttle, Invert off means
the device's raw low end (DirectInput) is full thrust: a Warthog-type lever that reads low when pushed forward needs
none, a lever that reads high when pushed forward (Virpil, VKB) needs Invert - in DCS and in every other game. Each game
model writes its own flag from it: `game flag = Invert XOR (the game's raw high end is full thrust)`, and the import
reads it back the same way. So one relation shared by several games (Auto Group) gives forward = more thrust in all of
them, and every throttle relation on one physical lever should have the same Invert.

**Lever check** (`engine/Games/LeverDirection.cs`, since 2.7.6): the throttle relations on a device axis (DCS thrust
axes `a2004..a2006cdnil`, other games' throttle actions) give the lever's direction when at least two of them agree
(DCS's own tuning for DCS relations, else the base). A registry game's export and import name a throttle of that game
whose base Invert is the other way round ("... is not inverted, your 7 other throttle relations on this lever (...) are
... pushing this lever forward gives less thrust"), unless the relation has its own tuning for that game. Nothing is
changed. Case: a FotG preset made in the game with a VPC throttle as plain `AXIS` ran backwards, was imported as such,
and its relation had Invert off while all DCS throttles on that lever had it on.

Per game, throttle axes (audit 2026-11-28; evidence tags as in the game docs):

| Game | Throttle in the game's file | Evidence | Status |
|---|---|---|---|
| DCS | 1:1 (reference) | ED's Warthog diffs without invert, VPC diffs `invert=true` [SRC] | reference |
| Fate of the Galaxy (FSO) | absolute 1:1, relative XOR 1 | `playercontrol.cpp` speed = (1 - raw) [SRC] | right |
| Elite Dangerous | `ThrottleAxis`, `AheadThrust*`, `VerticalThrust*` XOR 1 | 14/14 shipped presets [SRC] | right |
| X4 | `invertThrottle` XOR 1 (game-wide) | 9/10 shipped HOTAS maps [SRC] | right |
| Arma 2/3 | the half written decides (raw low = throttle up) | game's merge rule [OBS] | right |
| Arma Reforger | collective: raw low = increase | wiki example [SRC] | right (other axes open) |
| X-Plane 11/12 | 1:1 | throttles 4, 20-23, 53-56, 67 reversed by X-Plane itself [measured] | right; 38, 65, 66 not reversed by the sim [measured]: open |
| MSFS 2020/2024 | 1:1 | `THROTTLE_AXIS_SET_EX1` full at the raw minimum [measured] | right for that event; others open |
| IL-2 GB, IL-2 Korea, IL-2 CoD, Falcon BMS, FSX/P3D, Star Citizen, G-Rebels, Wardogs, ACE COMBAT 7 | 1:1 | none in the repo | open |
| IL-2 1946, War Thunder, Battlefield, Project Wingman, VTOL VR (BYOJ), Nuclear Option, Tiny Combat Arena | 1:1 | game docs point to raw high = full thrust [INF / SRC without an in-game check] | suspect: check in the game before changing (an XOR would turn over every existing export) |
| ACE COMBAT 8, HLL Vietnam (virtual pad) | DCS invert not used, pad default | `XboxPadAutoSetup` | by design |

The smoke part `engine\tests\smoke\throttledirection.ps1` checks the coded rows against this table.

## Detent mode (one throttle for all aircraft)
A throttle with an afterburner detent used to need one relation per afterburner start (each with its own curve). In
detent mode one throttle relation serves every aircraft: per aircraft JoyPro bends the relation's curve so that the
device's physical detent is exactly where that aircraft's afterburner starts (`engine\AxisDetents.cs`, math only, linked
into the GUI; `engine\EngineAxisDetents*.cs`).

- **Gate data**: `DB\Detents\throttle-gates.json` (shipped, JoyPro's own): per game and aircraft (DCS: the Config\Input
  folder name, aliases for _WSO/_RIO seats, `_easy` falls back to the aircraft; `*` = every aircraft of a game) the
  afterburner start on the game's throttle axis (0 idle .. 1 full), an idle cut-off region on the axis (`idleGate`),
  `noAfterburner`, source and confidence. Read from the game files (static analysis, 2026-10-17): F-14 / F-4E 0.70,
  F-15E 0.75 (cut-off 0.10), M-2000C 0.90 (cut-off 0.15) and the Mirage F1 0.59 are the defaults of the modules' own
  "afterburner detent in axis percent" options (high); F-16C 0.775, F/A-18C 0.77, MiG-29A (full fidelity) 0.675,
  F-5E 0.80 and JF-17 0.833 are the MIL marks of their Controls Indicator scripts (medium: assumes the lever follows the
  axis 1:1; if DCS stretches the axis over idle..max instead, 0.75 / 0.744 / 0.612, see the notes). FC3 jets, AJS 37
  and MiG-21 have no number in their files (their old curves in the profile give one). MiG-19P / F-100D switch the
  afterburner by a button. IL-2 (both) has no afterburner. DCS helicopters (AH-64D, Ka-50, Mi-8, Mi-24, UH-1H, SA342,
  CH-47F, OH-58D, also under their seat names) and the A-4E, L-39ZA, C-130J and Yak-52 have none either (2.7.2:
  before, helicopters had no entry and kept the relation's curve). Falcon BMS calibrates its own AB and idle detents in its
  setup (stored in `joystick.cal`), X-Plane per aircraft in the .acf (`acf/_go_to_burner_50_above_thro`); MSFS's
  aircraft files are not read.
  DCS also has hidden filter fields `hardwareDetent`, `hardwareDetentAB`, `hardwareDetentMax` (`Scripts\Input\
  AxesTuneDialog.lua`, hidden in public builds); JoyPro does not use them.
- **Calibration** per device axis (`Pr0file.AxisCalibrations`, `"<device>|<axis>"` -> `idle=0.02;det=0.79;full=..;cut=..;
  src=wizard;at=<date>`, raw axis positions 0..1 as DirectInput reports them): idle (on the idle detent if the device
  has one), the afterburner detent, optionally full and the cut-off behind the idle detent. The direction (value rising
  or falling towards full) comes from idle vs. detent. The Binds page's wizard reads the axis live (capture service);
  `binds detent calibrate` stores it; every throttle relation on that axis uses it.
- **Settings** of a relation: `Bind.TuningOverrides["detent"]` (`on=1;noab=full;unknown=linear;margin=0.02;band=0.02;
  t.<game>:<plane>=ab:0.78|ab:0.78/idle:0.1|full|linear`), so copies, re-import metadata and the history carry it like the
  tuning scopes (`binds tuning show` does not list it as a scope). Per aircraft: its own value (`t.`), else the gate data,
  else `unknown` (default: the relation's curve). Aircraft without afterburner get full power at the detent (`noab=full`)
  or the relation's curve (`linear`). Margin 2 % and band 2 % since 2.7.4 (`binds detent set --margin/--band`; texts
  written before 2.7.4 have no `band=` and always carried `margin=0.01`, the old default the GUI never changed: read as
  the new default).
- **The curve**: the base curve gives the game throttle g(u) along the raw travel; g is made non-decreasing first
  (running maximum from the back end: a relation's own curve that dips, e.g. 92 % at 70 % and 91 % at 80 %, can no
  longer make a throttle that falls; 2.7.4 report, MiG-21). The bend W runs through anchors in travel: the detent gives
  the afterburner start minus the margin, full gives 1, and with a calibrated cut-off the idle detent gives the
  aircraft's idle gate; between two anchors g is scaled into their range (straight in travel where g is flat there).
  Behind the idle detent the throttle runs straight in travel from 0 at the cut-off to that idle (2.7.2; before it was
  bent through g, so a dead zone squeezed that ramp).
  **Detent band** (2.7.4 report: two levers resting in their detents, one engine in afterburner): from the detent up to
  the band (2 % of the travel past it) the throttle stays at most the afterburner start minus a quarter of the margin
  (`DetentMath.BandCeiling`, 0.5 % below it by default). Where the way from the detent to full is so steep that the
  band's front edge would pass that, the detent gets a little less than start minus margin (`RestAtDetent`: rest +
  (1 - rest) f = ceiling, f the share of g's way to full inside the band) instead of an extra corner (an 11-point DCS
  curve cannot follow a corner 2 % from the detent: that cost up to 3 % of fit error). Both levers of a twin give the
  same throttle at the same position relative to their own detent (to 0.1 %); the afterburner starts about 2.5 % of
  the travel past the detent on both (2.7.3 could light it 1.1 % past the detent, on one lever only).
  **Dead zone** (2.7.2): the base's dead zone is part of g, applied to the raw axis at the idle end of the travel as the
  game applies it, before the bend: the throttle stays exactly 0 there and the device's detent still gives the
  afterburner start. With a cut-off the calibrated idle detent always gives the aircraft's idle: a dead zone inside the
  cut-off region changes nothing, one reaching past the idle detent keeps the throttle at idle up to its end. The relation's own curve shape is kept inside each segment. Game conventions (DCS thrust: -1 = full) and the
  relation's invert need not be known: the base's output at idle and full tells which way the game throttle rises.
- **Order**: an aircraft's or game's own tuning scope wins, then detent mode, then the base (`BindTuning.Resolve`).
- **Per game** (`DetentMath.Fit`, max. difference to the wanted curve in game throttle reported): DCS (per aircraft)
  dead zone + saturation when the curve is one straight line (full at the detent: exact), else the 11-point user curve
  (least squares, exact at the detent and on flat stretches; typically below 1.5 %). Since 2.7.4 the fit is a
  constrained least squares (`FitRisingUserCurve`, active set on the KKT system): the spline rises on 401 points, stays
  below the band's ceiling at the band's front edge and is exact at the detent; 2.7.3's free fit let 81 of 504 tested
  aircraft x calibration x curve cases fall somewhere (the MiG-21 report: the 80 % point below the 70 % point). A DCS fit
  never falls back to the normal curve any more (it is always closer); `DetentMath.LargestDrop` checks every model's fit
  and a fit that would let the throttle fall by more than 0.05 % keeps the normal curve. Since 2.7.2 the flat ends (the
  dead zone, a cut-off, full beyond the detent) go into DCS's own dead zone / saturation X, which DCS applies before the
  user curve, so they stay exactly flat and the spline only spans the travel between them; with a cut-off the spline
  starts just behind the idle detent at the aircraft's idle (a step, as the lever goes over its idle detent), so resting
  in the idle detent never gives the cut-off. Between the cut-off and the idle detent the error measure only asks for a
  throttle between 0 and idle (2.7.1 fell back to the normal curve there with a 4 % dead zone). X-Plane: curve points (exact).
  Any other model: its own parameters searched on their grid (IL-2 full at the detent = a high dead zone: exact; an
  afterburner bend cannot be expressed there). Games with one curve for all aircraft get what most of the relation's
  aircraft of that game need (others listed). Above 2 % difference a warning, above 6 % a game other than DCS keeps its
  normal curve (warning in `binds detent show`, the GUI and the export output).
  Test: `DetentMonotoneTests` sweeps every aircraft of the gate data x 7 calibrations (with and without cut-off,
  reversed, two real levers) x 6 curves (dead zone 0/4/10 %, user curves, a dipping one): never falling, DCS points
  in order, band below the afterburner, detent at its value.
- **Merge** (`binds detent merge`): finds per device axis the throttle relations (name or DCS thrust axes 2004-2006),
  reads the device's detent from a relation that gives full power there and stays full (else from the gate data), keeps
  the relation with most aircraft that does not end at the detent (its bind and curve), adds the others' aircraft and
  removes them. Per aircraft its old throttle at the detent (+ margin) becomes its own afterburner start
  (`--ab-source game`: the gate data where it has one); a full-at-detent aircraft with gate data gets the gate data;
  aircraft without afterburner that flew past the detent keep the relation's curve. The merge is one history version of
  its own (`profile history undo`; the GUI's "Undo merge" restores the version it was made on).
- **Without a calibration** `EngineAxisDetents.Resolve` answers nothing: detent mode changes no curve, every aircraft keeps
  the relation's. The calibration is part of the profile and of every history version, so Undo or a restored version can
  bring back the state before it; the panel's state line says plainly whether this axis is calibrated, with its values.
- **GUI** (2.7.5: a short flow, `MainWindowViewModel.DetentFlow.cs`): the header says in a few words whether detent mode
  works and for which aircraft ("Active for F-5E Tiger II", "Off", "On, not calibrated yet", "blocked: 1 (own curve)"; while
  the section is closed from `binds tuning show`'s `Uses`). Under the one-line explanation a result line: "Active on this axis: N (names) · blocked: M (own curve) · the relation's curve: K" from `binds detent show`'s
  per-aircraft `Applies` (`detent` / `blocked` with `OwnScope` / `normal`), with **Hand them to detent mode** (`binds
  tuning clear` of those scopes, one run) and, for a left / right pair of levers (`PairedAxisRelation`: Left/Right, L/R,
  ...), **Same for <other lever>** while the other has no working detent mode (`binds detent copy <relation> --to
  <other> --calibration`, one run), else "<other lever>: detent mode is on there too"; and that every change is stored
  at once (Ctrl+Z) and reaches the game at the next export. Then **Step 1: calibrate the detent** (the calibration line
  green or orange, the button blue while there is none, the wizard opens right there) and **Step 2: switch detent mode
  on** (on/off, no-afterburner rule). Further: "Calibrate detent..." (idle, detent,
  full and cut-off with Confirm/Skip/Back on the live axis), "Merge my throttle relations..." (plan, Merge, Undo merge),
  and the aircraft groups ("F-16C, F/A-18C: afterburner at 77 %") with a travel/throttle preview (detent line, afterburner
  band; the curve graph also shows the detent band as a yellow strip, `Resolved.Detent.BandEnd` of `binds tuning show`), the source, per game the method and error, and the afterburner start editable per group; **No afterburner**
  per group (`--target ...=full`); **Copy detent mode to another axis...** (`binds detent copy <relation> --to <other>
  [--calibration]`: settings and own values, the calibration lent only to an axis without one, source `copy`). The
  axis response graph marks the device's detent and the afterburner range on a curve detent mode makes (`binds tuning
  show` `Resolved.Detent`: Input, AfterburnerOutput, FullOutput, -1..1).
- Verified: unit tests `gui\JoyPro.Gui.Tests\DetentModeTests.cs` (math per model, panel, wizard, merge), smoke
  `engine\tests\smoke\detent.ps1` (gate data, merge/undo/redo, calibration checks, own values, DCS/X-Plane/IL-2 fits,
  DCS export and DCS's own Lua loading it), the user's March 2025 profile merged on a copy and exported into a copy of
  Saved Games\DCS (every written file loads in DCS's luae; per aircraft the throttle at the detent equals the old
  curve's), journey scenario `detent` (`UserJourneyTests`). Not flown in game yet.

## Adding a game's model
- Axis model: `engine\AxisModels\<Game>.cs`, a static method marked `[GameAxisModel("<game id>")]` that returns the
  `AxisModel` (C# 7.3, math only; start the file with `#if NET` / `#nullable disable` / `#endif`). The engine compiles
  the folder by wildcard and the GUI links it for the preview.
- Game settings (force feedback and other game-wide control options, device `*`): `engine\FfbModels\<Game>.cs`, a
  static method marked `[GameFfbModel]` that returns the `FfbModel` (engine only).
- Smoke tests: `engine\tests\smoke\<game>.ps1`, dot-sourced by `engine_smoke_test.ps1` (Run-Engine, Assert-*,
  `$tempDir`, `$engineDir`).

## CLI
`binds tuning set --scope A --scope B ...` stores the same options for every scope in one run (each starts from its own
values; nothing is stored unless the options are valid for all), `--clear-scope C` removes C's own tuning in that run;
`binds tuning clear --scope A --scope B` clears several; `binds tuning show` lists `Uses` (per game / DCS aircraft of the
relation: the scope its curve comes from, fitted, detent, blocked: an own scope keeps detent mode off,
`EngineAxisDetents.BlockingScope`); `binds detent show` gives each aircraft `Applies` and `OwnScope`. Smoke: `engine\tests\smoke\axisscopes.ps1`; GUI:
`gui\JoyPro.Gui.Tests\AxisTuningAppliesToTests.cs` (real engine, a user's helicopter collective).
`engine binds tuning models | show | set | clear | preview` and `engine binds detent show | set | calibrate |
uncalibrate | gates | merge` (see the CLI wiki).

## Verification
- Smoke tests: scope storage, Korea import/export of the response files, inheritance fit, merge keeps a response
  changed in the game, DCS per-aircraft filters, IL-2 GB import/export of `current.responses` and family conversion.
- Old-vs-new: the IL-2 GB import and all export modes write the same files as before the `il2` model.
- `engine\tests\smoke\arma.ps1`: Arma 3 arrays/settings/full-axis throttle, conflict warning, import round trip,
  settings-only export; Arma 2 OA sensitivity, family split, device switch; Reforger filter, order rules, game settings
  and the refusals. In game: `tools\e2e\games\Arma3Settings.ps1` (25/25 on 2026-10-10), `Arma2Settings.ps1` (Arma 2 17/17
  on 2026-10-10, Operation Arrowhead 17/17 on 2026-10-05).
- WARDOGS / VTOL VR: `engine\tests\smoke\wardogs.ps1`, `vtolvr.ps1` (import round trips, own values, fit, game-wide settings, settings-only export). In game: `tools\e2e\games\WardogsSettings.ps1` (36/36 on 2026-10-11, with the config watcher).
- In game: `tools\e2e\games\IL2KoreaCurves.ps1` exports random settings, starts Korea and compares the table it
  compiled with JoyPro's preview on all 101 points (max difference 4e-6 on the first run).
- In game: `tools\e2e\games\IL2GameCurves.ps1` does the same for Great Battles (roll in GB units, yaw as
  `family:il2` in Korea units, a one-sided throttle as a type2 row, pitch with a shift in `global.pitch`): 11/11, max
  difference 0.0004 (2026-10-05).
- In game: `tools\e2e\games\DCSCurves.ps1` (isolated `-w JoyProE2E`) exports random Su-25T plane tunings: pitch
  (dead zone, saturation X/Y, curvature), roll (11-point user curve, inverted), thrust (slider). DCS's Axis Tune panel
  shows the same numbers and Slider/Invert/User Curve boxes, and its live In/Out readout follows JoyPro's preview at
  10 vJoy positions per axis (first run 21/21). The readout is whole percent cut off rather than rounded, a slider
  shows 0..100, and Out is the response before Invert.
- X-Plane: `engine\tests\smoke\xplane.ps1` (import of every mode and a fixed range, byte-identical round trip, export
  on the right index, fit of the base, merge keeps a curve changed in the game, calibration unchanged, control
  settings). In game (prepared, not run yet): `tools\e2e\games\XPlaneCurves.ps1` compares X-Plane's processed axis
  values (Web API `sim/joystick/joy_mapped_axis_value`) with JoyPro's preview during a vJoy sweep.
- Calibration scripts: `tools\e2e\research\KoreaCurves.ps1`, `Il2GbCurves.ps1`.
- MSFS: smoke `engine\tests\smoke\msfs.ps1` (import/export of the Sensitivity page, overrides, flags, conflicts,
  merge). In game (prepared, not run yet): `tools\e2e\games\MsfsCurves.ps1` sweeps vJoy and reads ELEVATOR / AILERON /
  RUDDER POSITION and GENERAL ENG THROTTLE LEVER POSITION through `tools\e2e\MsfsSimVars` (read-only SimConnect with
  the sim's own `SimConnect.dll`), compares with the preview and saves `measurements.csv` for fitting.
