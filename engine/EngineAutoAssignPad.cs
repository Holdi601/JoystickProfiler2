using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using JoyPro.Setup;

namespace JoyPro.Engine
{
    // Auto Assign with a game controller as the flying device (docs/gamepad-layout.md): the same table as the Setup
    // wizard's controller layout (SetupPlanner.PadTable) - the bumpers held are the two shifts (right = systems, left =
    // sensors, the right stick then slews the sensor cursor), every relation of a table function goes to its control
    // before the usual rounds place the rest. Without shifts (--max-modifiers 0, a game without modifier binds) the bumpers
    // are the gun and the weapon release and only the core of the table is fixed. --pad-layout classic: as before 2.7.17.
    internal static partial class EngineAutoAssign
    {
        private static readonly string[] PadCoreFunctions = { "@gun", "launchweapon", "throttle_up_button", "throttle_down_button", "trim_nosedown", "trimnoseup", "trimleft", "trimright" };

        // The flying game controller: a gamepad and no stick, HOTAS or yoke among the usable devices.
        private static RosterDevice PadDevice(List<RosterDevice> usable, AutoAssignOptions options)
        {
            if (string.Equals(options.PadLayout, "classic", StringComparison.OrdinalIgnoreCase))
                return null;
            if (usable.Any(d => d.Kind == "stick" || d.Kind == "hotas" || d.Kind == "yoke"))
                return null;
            return usable.FirstOrDefault(d => d.Kind == "gamepad");
        }

        // The bumpers as JoyPro Shift 1 (right) and 2 (left), as many as --max-modifiers allows; the profile's own modifier on
        // the same button keeps its name. Null: no shift (the caller keeps its own choice).
        private static List<Modifier> PadModifiers(RosterDevice pad, List<Resource> resources, List<Demand> demands, int maxModifiers)
        {
            if (maxModifiers <= 0 || !demands.Any(d => d.ShiftOk))
                return null;
            List<Modifier> modifiers = new List<Modifier>();
            foreach (string control in new[] { SetupPlanner.PadSystemsShift, SetupPlanner.PadSensorShift })
            {
                if (modifiers.Count >= maxModifiers)
                    break;
                Resource bumper = resources.FirstOrDefault(r => r.Device == pad && !r.IsAxis && r.Layer == 0 && r.Control == control);
                if (bumper == null)
                    continue;
                Modifier own = InternalDataManagement.AllModifiers.Values.FirstOrDefault(m => m != null && string.Equals(m.device, pad.JoyProName, StringComparison.OrdinalIgnoreCase) &&
                                                                                             string.Equals(m.key, bumper.Input, StringComparison.OrdinalIgnoreCase) && !m.sw);
                modifiers.Add(own ?? new Modifier { name = NewModifierName("JoyPro Shift " + (modifiers.Count + 1).ToString(CultureInfo.InvariantCulture), modifiers, pad.JoyProName, bumper.Input), device = pad.JoyProName, key = bumper.Input, sw = false });
            }
            return modifiers.Count > 0 ? modifiers : null;
        }

        private static bool AllDcs(Relation relation)
        {
            return relation.NODES.All(n => n == null || EngineAutoGroup.IsDcs(string.IsNullOrWhiteSpace(n.Game) ? "DCS" : n.Game));
        }

        private static bool Overlap(ulong[] a, ulong[] b)
        {
            for (int i = 0; i < a.Length && i < b.Length; i++)
                if ((a[i] & b[i]) != 0)
                    return true;
            return false;
        }

        // The table's pass, right after the user's own controls.
        private static void AssignPad(RosterDevice pad, List<Demand> demands, List<Resource> layered, List<Modifier> modifiers, Occupancy occupancy, List<Tuple<Demand, Resource>> assigned)
        {
            Resource rightBumper = layered.FirstOrDefault(r => r.Device == pad && r.Layer == 0 && r.Control == SetupPlanner.PadSystemsShift);
            Resource leftBumper = layered.FirstOrDefault(r => r.Device == pad && r.Layer == 0 && r.Control == SetupPlanner.PadSensorShift);
            Dictionary<string, Modifier> shiftOf = new Dictionary<string, Modifier>(StringComparer.Ordinal);
            foreach (Modifier modifier in modifiers.Where(m => !m.sw && string.Equals(m.device, pad.JoyProName, StringComparison.OrdinalIgnoreCase)))
            {
                Resource bumper = BuildResources(new List<RosterDevice> { pad }).FirstOrDefault(r => r.Layer == 0 && string.Equals(r.Input, modifier.key, StringComparison.OrdinalIgnoreCase));
                if (bumper != null && (bumper.Control == SetupPlanner.PadSystemsShift || bumper.Control == SetupPlanner.PadSensorShift))
                    shiftOf[bumper.Control] = modifier;
            }
            bool shifts = shiftOf.Count > 0;
            HashSet<Demand> placed = new HashSet<Demand>(assigned.Select(a => a.Item1));
            foreach (SetupPlanner.PadEntry table in SetupPlanner.PadTable)
            {
                string shift = table.Shift;
                string control = table.Control;
                bool gun = table.Functions.Contains("@gun");
                bool release = table.Functions.Contains("launchweapon");
                if (!shifts && shift.Length == 0 && (gun || release))
                    control = gun ? SetupPlanner.PadSystemsShift : SetupPlanner.PadSensorShift;
                if (!shifts && !table.Functions.Any(f => PadCoreFunctions.Contains(f)))
                    continue;
                if (shift.Length > 0 && !shiftOf.ContainsKey(shift))
                    continue;
                Resource resource;
                if (shift.Length == 0)
                {
                    resource = layered.FirstOrDefault(r => r.Device == pad && r.Layer == 0 && r.Modifier == null && r.Phase.Length == 0 && r.Control == control);
                }
                else
                {
                    Modifier modifier = shiftOf[shift];
                    resource = layered.FirstOrDefault(r => r.Device == pad && r.Modifier == modifier && r.Phase.Length == 0 && r.Control == control);
                    // (the right stick behind the left bumper: the sensor cursor - an axis copy for the table only)
                    if (resource == null && control.StartsWith("throttle.axis.ministick.", StringComparison.Ordinal))
                    {
                        Resource axis = layered.FirstOrDefault(r => r.Device == pad && r.Layer == 0 && r.IsAxis && r.Control == control);
                        if (axis != null)
                            resource = new Resource
                            {
                                Device = axis.Device, Input = axis.Input, Control = axis.Control, Label = axis.Label, Type = axis.Type, IsAxis = true,
                                Layer = modifiers.IndexOf(modifier) + 1, Modifier = modifier, OtherGrip = axis.OtherGrip
                            };
                    }
                }
                if (resource == null || (shifts && (resource == rightBumper || resource == leftBumper)))
                    continue;
                foreach (string item in table.Functions)
                {
                    bool dcsOnly = item.StartsWith("DCS:", StringComparison.Ordinal);
                    string function = dcsOnly ? item.Substring(4) : item;
                    string[] slots = function == "@gun" ? new[] { "trigger2ndstage", "trigger1ststage" } : new[] { function };
                    foreach (string slot in slots)
                    {
                        foreach (Demand demand in demands.Where(d => !placed.Contains(d) && string.Equals(d.Slot.Slot, slot, StringComparison.OrdinalIgnoreCase) && d.IsAxis == resource.IsAxis &&
                                                                   (!dcsOnly || AllDcs(d.Relation)) && (shift.Length == 0 || d.ShiftOk) &&
                                                                   // (a modifier on an axis: only DCS writes one)
                                                                   (shift.Length == 0 || !resource.IsAxis || AllDcs(d.Relation)))
                                     .OrderBy(d => d.Relation.NAME, StringComparer.OrdinalIgnoreCase).ToList())
                        {
                            // (the right bumper's D-pad stays free for the snap views of aircraft that look around with them only)
                            if (shift == SetupPlanner.PadSystemsShift && control.StartsWith("stick.hat.1.", StringComparison.Ordinal) &&
                                demands.Any(o => o.Slot.Slot == "view_snap_forward" && Overlap(o.Planes, demand.Planes)) &&
                                !demands.Any(o => o.Slot.Slot == "view_look_horizontal" && Overlap(o.Planes, demand.Planes)))
                                continue;
                            if (!occupancy.Free(resource, demand.Planes, demand.Exclusive))
                                continue;
                            Place(demand, resource, occupancy, assigned);
                            placed.Add(demand);
                        }
                    }
                }
            }
        }
    }
}
