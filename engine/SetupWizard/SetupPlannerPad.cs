#if NET
#nullable disable
#endif
using System;
using System.Collections.Generic;
using System.Linq;

namespace JoyPro.Setup
{
    // The gamepad layout ("controller style", docs/gamepad-layout.md): how a physical game controller (Xbox / PlayStation
    // style, held with both hands, used directly as the flying device) is laid out by the Setup wizard, Expand and Lay out.
    // Inspired by the DCS gamepad layouts of the YouTuber Tuuvas (35 published module layouts, distilled in the doc): the
    // two bumpers are held shift buttons, so every face button, the D-pad, View / Menu and both stick presses work three
    // times - without a shift for flying and fighting, with the right bumper for the aircraft's systems, with the left
    // bumper for the sensors and the weapons (the right stick then slews the sensor cursor). Deterministic: a table of
    // controls and the functions that go there in order; the first function an aircraft has takes the control for it, the
    // planner fills the rest by its usual rules.
    public static partial class SetupPlanner
    {
        // The bumpers (the catalog's vocabulary for every gamepad: RB / R1 = stick.trigger.stage1, LB / L1 = stick.weapon_release).
        internal const string PadSystemsShift = "stick.trigger.stage1";
        internal const string PadSensorShift = "stick.weapon_release";

        internal sealed class PadEntry
        {
            public string Shift;        // "" = no shift, else the control of the bumper held
            public string Control;      // the gamepad control (catalog vocabulary)
            public string[] Functions;  // the functions that go there, in order (the first one an aircraft has)
            public string Why;
        }

        private static PadEntry E(string shift, string control, string why, params string[] functions)
        {
            return new PadEntry { Shift = shift, Control = control, Functions = functions, Why = why };
        }

        // The table. Without a shift: the flight and the fight (throttle on A / B, countermeasures on X / Y, trim on the
        // D-pad, gun on Menu, weapon change on View, weapon release on the right stick press, nose wheel steering on the left
        // stick press; the sticks and the triggers are flown by the planner's axis rules: left stick pitch / roll, triggers
        // rudder, right stick looking around). Right bumper: airbrake, flaps, gear, wheel brake, autopilot, radio / comm menu,
        // sensor / navigation hat. Left bumper: target hat or master modes, lock, radar range and elevation, sensor power,
        // and the right stick as the sensor cursor.
        internal static readonly PadEntry[] PadTable =
        {
            E("", "stick.button.thumb.1", "throttle down on A (game controller layout)", "throttle_down_button", "DCS:rpm_decrease"),
            E("", "stick.button.thumb.2", "throttle up on B (game controller layout)", "throttle_up_button", "DCS:rpm_increase"),
            E("", "stick.button.thumb.3", "flares / countermeasures program on X (game controller layout)", "cms_fwd_start_program_or_just_flare", "cms_dispense_button"),
            E("", "stick.button.thumb.4", "chaff on Y (game controller layout)", "cms_aft_panic_or_just_chaff", "trimmerset"),
            E("", "stick.base.button.2", "the gun on Menu (game controller layout: the bumpers are shift buttons)", "@gun"),
            E("", "stick.base.button.1", "weapon change on View (game controller layout)", "select_heater", "space_missile_cycle", "weaponselector1", "cms_right"),
            E("", "throttle.ministick.press", "weapon release on the right stick press (game controller layout)", "launchweapon"),
            E("", "stick.button.thumb.5", "nose wheel steering on the left stick press (game controller layout)", "nosewheel_steering_lasing_2nd_detent", "autopilot_off"),
            E("", "stick.hat.1.up", "trim on the D-pad (game controller layout)", "trim_nosedown"),
            E("", "stick.hat.1.down", "trim on the D-pad (game controller layout)", "trimnoseup"),
            E("", "stick.hat.1.left", "trim on the D-pad (game controller layout)", "trimleft"),
            E("", "stick.hat.1.right", "trim on the D-pad (game controller layout)", "trimright"),

            E(PadSystemsShift, "stick.button.thumb.1", "right bumper + A: airbrake out (game controller layout)", "airbakeextend", "airbrake_toggle", "space_boost"),
            E(PadSystemsShift, "stick.button.thumb.2", "right bumper + B: airbrake in (game controller layout)", "airbrakeretract"),
            E(PadSystemsShift, "stick.button.thumb.3", "right bumper + X: flaps down (game controller layout)", "flapsdown", "flaps_toggle", "flaps_notch_down"),
            E(PadSystemsShift, "stick.button.thumb.4", "right bumper + Y: flaps up (game controller layout)", "flapsup", "flaps_notch_up"),
            E(PadSystemsShift, "stick.button.thumb.5", "right bumper + left stick press: gear (game controller layout)", "gear_toggle", "gearout", "space_gear_down"),
            E(PadSystemsShift, "stick.base.button.2", "right bumper + Menu: wheel brake (game controller layout)", "wheelbrakes_button"),
            E(PadSystemsShift, "stick.base.button.1", "right bumper + View: autopilot (game controller layout)", "autopilot_altitude_hold", "autopilot_on", "autopilot_master", "autopilot_auto_hover", "space_decouple"),
            E(PadSystemsShift, "throttle.ministick.press", "right bumper + right stick press: comm menu / radio (game controller layout)", "easycomms", "comm1_up"),
            E(PadSystemsShift, "stick.hat.1.up", "right bumper + D-pad: sensor / navigation hat (game controller layout)", "sensor_select_fwd_ins_mis_uncage", "mode_nav"),
            E(PadSystemsShift, "stick.hat.1.down", "right bumper + D-pad: sensor / navigation hat (game controller layout)", "sensor_select_aft", "autopilot_route"),
            E(PadSystemsShift, "stick.hat.1.left", "right bumper + D-pad: sensor / navigation hat (game controller layout)", "sensor_select_left", "wp_decrease", "trimrudderleft"),
            E(PadSystemsShift, "stick.hat.1.right", "right bumper + D-pad: sensor / navigation hat (game controller layout)", "sensor_select_right", "wp_increment", "trimrudderright"),

            E(PadSensorShift, "throttle.axis.ministick.x", "left bumper + right stick: sensor cursor (game controller layout)", "tdc_horizontal", "hcu_x"),
            E(PadSensorShift, "throttle.axis.ministick.y", "left bumper + right stick: sensor cursor (game controller layout)", "tdc_vertical", "tdc_vertical_inv", "hcu_y"),
            E(PadSensorShift, "throttle.ministick.press", "left bumper + right stick press: lock / designate (game controller layout)", "radar_lock", "tdc_depress", "target_management_system_press", "space_target_closest_hostile"),
            E(PadSensorShift, "stick.button.thumb.5", "left bumper + left stick press: helmet mode / unlock (game controller layout)", "mode_hmd", "radar_unlock", "uncage"),
            E(PadSensorShift, "stick.button.thumb.1", "left bumper + A: radar range down / zoom out (game controller layout)", "radar_gunsight_rng_2", "radar_gunsight_rng", "sensor_select_depress_fov_zoom_out", "wingspan_decr_target_size_decrease"),
            E(PadSensorShift, "stick.button.thumb.2", "left bumper + B: field of view / radar mode (game controller layout)", "fov_toggle_china_hat_fwd", "radar_tws_rws_toggle", "wingspan_incr_target_size_increase"),
            E(PadSensorShift, "stick.button.thumb.3", "left bumper + X: radar elevation down (game controller layout)", "radar_elevation_down"),
            E(PadSensorShift, "stick.button.thumb.4", "left bumper + Y: radar elevation up (game controller layout)", "radar_elevation_up"),
            E(PadSensorShift, "stick.base.button.1", "left bumper + View: radar / sensor power (game controller layout)", "radar_elint", "radar_on", "uncage", "space_activate_radar"),
            E(PadSensorShift, "stick.base.button.2", "left bumper + Menu: optical sensor / targeting pod (game controller layout)", "flir_ccd_boat_center_eo_on_off", "radar_eo_on", "tgpcameraon"),
            E(PadSensorShift, "stick.hat.1.up", "left bumper + D-pad: target hat / master modes (game controller layout)", "target_management_system_up", "mode_a2a_bvr", "mode_a2a_cas", "f_16_df_df_m2k_cqb_nav_mode_next", "space_target_hostile_next"),
            E(PadSensorShift, "stick.hat.1.down", "left bumper + D-pad: target hat / master modes (game controller layout)", "target_management_system_down", "f_16_jf_df_m_m2k_cqa_mode_prev", "mode_a2g"),
            E(PadSensorShift, "stick.hat.1.left", "left bumper + D-pad: target hat / master modes (game controller layout)", "target_management_system_left", "select_gun", "f_16_df_center_jf_nav_m2k_cmd_centerdepress"),
            E(PadSensorShift, "stick.hat.1.right", "left bumper + D-pad: target hat / master modes (game controller layout)", "target_management_system_right", "mode_a2g", "space_target_subsystem")
        };

        // Functions JoyPro otherwise never puts behind a shift (NoLayer) that may sit behind a bumper of a game controller:
        // a bumper is under the index finger while the thumbs stay on the sticks (Tuuvas holds both bumpers for the wheel
        // brake and the comm menu). The gun, the weapon release and the countermeasures stay without a shift.
        private static readonly HashSet<string> PadLayerOk = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "wheelbrakes_button", "comm1_up", "comm2_down", "comm3_aft_ics", "comm4_fwd_iff", "easycomms"
        };

        // Axis functions that may sit on the right stick behind the left bumper (the sensor cursor). DCS only: the other
        // games' exports write no modifier on an axis.
        private static readonly HashSet<string> PadShiftedAxes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "tdc_horizontal", "tdc_vertical", "tdc_vertical_inv", "hcu_x", "hcu_y"
        };

        // The gamepad layout applies: a game controller flies (no joystick, HOTAS or yoke), and the user did not ask for the
        // classic gamepad plan (--pad-layout classic).
        internal static bool PadStyle(SetupRequest request, SetupOptions options)
        {
            if (options != null && string.Equals((options.PadLayout ?? string.Empty).Trim(), "classic", StringComparison.OrdinalIgnoreCase))
                return false;
            return request != null && request.Devices != null &&
                   request.Devices.Any(d => d.Role == SetupRoles.MainStick && string.Equals(d.Kind, "gamepad", StringComparison.OrdinalIgnoreCase));
        }

        // The bumpers become shift buttons only when a game of the plan writes modifier binds (X-Plane, Arma, Fate of the
        // Galaxy write none: there the bumpers stay buttons and the table's unshifted part applies).
        internal static bool PadShiftsAllowed(SetupRequest request, SetupOptions options)
        {
            if (!PadStyle(request, options))
                return false;
            List<string> games = (options.Games ?? new List<string>()).ToList();
            if (games.Count == 0)
                return true;
            return games.Any(g =>
            {
                string support;
                return request.ModifierSupport == null || !request.ModifierSupport.TryGetValue(g, out support) || SetupPhases.AllowsLayer(support, false);
            });
        }

        internal static string NormalizePadLayout(string value)
        {
            string v = (value ?? string.Empty).Trim().ToLowerInvariant();
            return v == "classic" ? "classic" : "controller";
        }

        private static bool IsGamepad(SetupDevice device)
        {
            return device != null && string.Equals(device.Kind, "gamepad", StringComparison.OrdinalIgnoreCase);
        }

        // A rudder axis in the setup: the pad's triggers on one axis (Xbox), pedals, a twist or a rocker.
        private static bool PadYawAxis(SetupRequest request, HashSet<string> binding)
        {
            return request.Inputs.Any(i => i.IsAxis && binding.Contains(i.Device) &&
                                           System.Text.RegularExpressions.Regex.IsMatch(i.Control ?? string.Empty, @"^pedals\.axis\.rudder$|\.axis\.(twist|rudder|rocker|yaw)$"));
        }

        // A slot behind a bumper of the flying game controller.
        private static bool PadBumperLayer(Run run, Slot slot)
        {
            return run.PadStyle && slot.Layer > 0 && slot.Phase.Length == 0 && slot.Modifier != null && IsGamepad(slot.Device) &&
                   (slot.Modifier.Control == PadSystemsShift || slot.Modifier.Control == PadSensorShift);
        }

        // The bumpers as the gamepad's shift buttons: right bumper first (systems), left bumper second (sensors).
        private static void PadModifiers(Run run, List<Slot> slots, List<SetupPlanModifier> modifiers, int layers)
        {
            SetupDevice pad = SetupRoles.RoleDevice(run.Request.Devices, SetupRoles.MainStick);
            if (!IsGamepad(pad))
                return;
            string[] order = { PadSystemsShift, PadSensorShift };
            string[] why = { "the right bumper, held: the systems layer (airbrake, flaps, gear, wheel brake, autopilot, radio)",
                             "the left bumper, held: the sensors layer (target hat, lock, radar, the right stick slews the cursor)" };
            for (int i = 0; i < order.Length && modifiers.Count(m => !m.Switch) < layers; i++)
            {
                Slot slot = slots.FirstOrDefault(s => s.Device.Device == pad.Device && s.Layer == 0 && !s.Input.IsAxis && s.Control == order[i] &&
                                                      !modifiers.Any(m => m.Device == s.Device.Device && m.Input == s.Input.Input));
                if (slot == null)
                    continue;
                modifiers.Add(new SetupPlanModifier
                {
                    Name = run.Request.ModifierName("JoyPro Shift " + (modifiers.Count(m => !m.Switch) + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), modifiers.Select(m => m.Name), slot.Input),
                    Device = slot.Device.Device,
                    Input = slot.Input.Input,
                    Control = slot.Control,
                    Reason = why[i]
                });
            }
        }

        // Every control of a game controller is under a thumb or an index finger (no base out of reach): View, Menu and
        // the stick presses count as grip controls, so they get the shifted layers too.
        private static void PadGrips(Run run, List<Slot> slots)
        {
            foreach (Slot slot in slots.Where(s => IsGamepad(s.Device) && s.Role == SetupRoles.MainStick && !s.Input.IsAxis))
                slot.Grip = true;
        }

        // The right stick behind the left bumper: the sensor cursor (shifted axis slots).
        private static void PadShiftedAxisSlots(Run run, List<Slot> slots, List<Slot> baseSlots, List<SetupPlanModifier> modifiers)
        {
            SetupPlanModifier sensor = modifiers.FirstOrDefault(m => !m.Switch && m.Control == PadSensorShift);
            if (sensor == null)
                return;
            int layer = modifiers.Where(m => !m.Switch).ToList().IndexOf(sensor) + 1;
            foreach (Slot slot in baseSlots.Where(s => s.Input.IsAxis && IsGamepad(s.Device) && s.Device.Device == sensor.Device && s.Control.StartsWith("throttle.axis.ministick.", StringComparison.Ordinal)))
            {
                Slot copy = MakeSlot(slot.Input, slot.Device, layer, sensor);
                copy.Grip = slot.Grip;
                slots.Add(copy);
            }
        }

        // A shifted axis slot takes only the sensor cursor of DCS aircraft.
        private static bool ShiftedAxisVeto(Run run, Demand demand, Slot slot)
        {
            // (a pad whose right stick's X is the rudder: no look axis on that stick - a diagonal push would yaw and look at
            // once; the snap views go on the shifted D-pad)
            if (run.PadSplitTriggers && slot.Layer == 0 && slot.Input.IsAxis && IsGamepad(slot.Device) && slot.Control.StartsWith("throttle.axis.ministick.", StringComparison.Ordinal) &&
                (demand.FunctionId == "view_look_horizontal" || demand.FunctionId == "view_look_vertical"))
                return true;
            if (!slot.Input.IsAxis || slot.Layer == 0)
                return false;
            if (!demand.IsAxis || !PadShiftedAxes.Contains(demand.FunctionId ?? string.Empty))
                return true;
            return demand.Nodes.Any(n => !string.IsNullOrWhiteSpace(n.Game) && !string.Equals(n.Game, "DCS", StringComparison.OrdinalIgnoreCase));
        }

        // The table's pass: right after the user's own controls, before the planner's own rounds. Each control takes, per
        // aircraft, the first function of its list that aircraft has (an input serves several functions only without
        // aircraft in common); the planner's rules still decide (a veto skips the entry). What it placed stays (like the
        // user's own controls) unless a later rescue of an in-flight essential needs the input.
        private static void AssignPadLayout(Run run, List<Demand> open)
        {
            if (!run.PadStyle)
                return;
            SetupDevice pad = SetupRoles.RoleDevice(run.Request.Devices, SetupRoles.MainStick);
            if (!IsGamepad(pad))
                return;
            // (a game without modifier binds keeps the bumpers as buttons: there they are the gun and the weapon release, under
            // the index fingers like a stick's trigger and pickle; with twelve buttons only the core of the table - throttle,
            // gun, release, trim - is fixed, the planner's importance order places the rest)
            bool shifts = run.Modifiers.Any(m => !m.Switch && m.Device == pad.Device && (m.Control == PadSystemsShift || m.Control == PadSensorShift));
            foreach (PadEntry table in PadTable)
            {
                PadEntry entry = table;
                if (!shifts && entry.Shift.Length == 0 && (entry.Functions.Contains("@gun") || entry.Functions.Contains("launchweapon")))
                    entry = E("", entry.Functions.Contains("@gun") ? PadSystemsShift : PadSensorShift,
                              entry.Functions.Contains("@gun") ? "the gun on the right bumper (game controller layout; the game has no modifier binds)" : "weapon release on the left bumper (game controller layout; the game has no modifier binds)",
                              entry.Functions);
                bool trim = entry.Shift.Length == 0 && entry.Control.StartsWith("stick.hat.1.", StringComparison.Ordinal);
                if (!shifts && !(trim || entry.Functions.Contains("@gun") || entry.Functions.Contains("launchweapon") || entry.Functions.Contains("throttle_up_button") || entry.Functions.Contains("throttle_down_button")))
                    continue;
                Slot slot = run.Slots.FirstOrDefault(s => s.Device.Device == pad.Device && s.Control == entry.Control && s.Phase.Length == 0 &&
                                                          (entry.Shift.Length == 0 ? s.Layer == 0 : s.Layer > 0 && s.Modifier != null && s.Modifier.Control == entry.Shift));
                if (slot == null)
                    continue;
                foreach (string item in entry.Functions)
                {
                    // ("DCS:" = only DCS aircraft: DCS catalogues the FC3 throttle keys as RPM up / down, elsewhere RPM is the prop)
                    bool dcsOnly = item.StartsWith("DCS:", StringComparison.Ordinal);
                    string function = dcsOnly ? item.Substring(4) : item;
                    IEnumerable<Demand> candidates = function == "@gun"
                        ? open.Where(d => GunDemand(run, d))
                        : open.Where(d => string.Equals(d.FunctionId, function, StringComparison.OrdinalIgnoreCase));
                    if (dcsOnly)
                        candidates = candidates.Where(d => d.Nodes.All(n => string.IsNullOrWhiteSpace(n.Game) || string.Equals(n.Game, "DCS", StringComparison.OrdinalIgnoreCase)));
                    // (an aircraft whose right stick is its throttle - no throttle buttons - looks around with snap views: without
                    // head tracking the right bumper's D-pad stays free for them, the planner puts them there)
                    if (entry.Shift == PadSystemsShift && entry.Control.StartsWith("stick.hat.1.", StringComparison.Ordinal))
                        candidates = candidates.Where(d => run.Options.HeadTracking || d.Aircraft.Count == 0 ||
                                                           (d.Aircraft.Any(a => !SharedLayer(run, d, a)) && d.Aircraft.All(a => run.PadLookAircraft.Contains(a) || SharedLayer(run, d, a))));
                    foreach (Demand demand in candidates.Where(d => !d.Redundant && !run.Placed.ContainsKey(d) && d.IsAxis == slot.Input.IsAxis)
                                 .OrderByDescending(d => d.Importance).ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ToList())
                    {
                        if (S(run, demand, slot) <= Forbidden || !Free(run, slot, demand, null))
                            continue;
                        Place(run, demand, slot, entry.Why);
                        demand.Fixed = true;
                        // (kept like the user's own control: the planner's later rounds leave it there)
                        demand.StyleDevice = slot.Device.Device;
                        demand.StyleInput = slot.Input.Input;
                        demand.StyleShifted = slot.Layer > 0;
                    }
                }
            }
            // (the triggers are the rudder on a pad that reports them as one axis; a pad with two trigger axes - DualSense,
            // DualShock 4 - and no pedals, twist or rocker in the setup: the rudder on the right stick's left / right)
            if (!run.PadSplitTriggers)
                return;
            Slot rightX = run.Slots.FirstOrDefault(s => s.Device.Device == pad.Device && s.Layer == 0 && s.Phase.Length == 0 && s.Input.IsAxis && s.Control == "throttle.axis.ministick.x");
            if (rightX == null)
                return;
            foreach (Demand demand in open.Where(d => (d.FunctionId == "rudder" || d.FunctionId == "space_yaw") && d.IsAxis && !d.Redundant && !run.Placed.ContainsKey(d))
                         .OrderByDescending(d => d.Importance).ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ToList())
            {
                // (a spaceship's yaw lists only pedals and twists as its places: on a pad without either the right stick is the
                // one fitting axis - the planner's hard rules still apply)
                if ((demand.FunctionId == "space_yaw" ? Veto(run, demand, rightX) : S(run, demand, rightX) <= Forbidden) || !Free(run, rightX, demand, null))
                    continue;
                Place(run, demand, rightX, "the rudder on the right stick's left / right (game controller layout; the triggers are two separate axes)");
                demand.Fixed = true;
                demand.StyleDevice = rightX.Device.Device;
                demand.StyleInput = rightX.Input.Input;
                demand.StyleShifted = false;
            }
        }
    }
}
