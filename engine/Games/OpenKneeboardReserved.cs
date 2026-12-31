using System;
using System.Collections.Generic;
using System.Linq;

namespace JoyPro.Engine.Games
{
    // OpenKneeboard listens to its buttons in every game, so they are reserved inputs (EngineReservedInputs,
    // docs/reserved-inputs.md) without the user listing them:
    //   - the binds the loaded profile has for OpenKneeboard, at once (FromProfile);
    //   - after an import or export of the program's own file they are also kept in the PC's list, so they count in every
    //     other profile too (Keep).
    // Of buttons pressed together only the bind's own button is reserved: the other one is a modifier, which games may use.
    internal static class OpenKneeboardReserved
    {
        internal const string Program = "OpenKneeboard";

        private static bool HasAction(Relation relation)
        {
            return relation != null && relation.NODES != null && relation.NODES.Any(n => n != null && !string.IsNullOrWhiteSpace(n.ID) &&
                string.Equals((n.Game ?? string.Empty).Trim(), OpenKneeboardIntegration.Id, StringComparison.OrdinalIgnoreCase) &&
                (n.AIRCRAFT == null || n.AIRCRAFT.Count == 0 || n.AIRCRAFT.Values.Any(on => on)));
        }

        // Its button does something in OpenKneeboard, next to every game (the program has no axes): what places binds gives it
        // only an input that is free in all games, and leaves a bound one where it is.
        internal static bool Claims(Relation relation)
        {
            return HasAction(relation) && !relation.ISAXIS;
        }

        internal static List<EngineReservedInputs.Item> FromProfile()
        {
            List<EngineReservedInputs.Item> items = new List<EngineReservedInputs.Item>();
            foreach (KeyValuePair<string, Relation> entry in InternalDataManagement.AllRelations ?? new Dictionary<string, Relation>())
            {
                if (!Claims(entry.Value))
                    continue;
                Bind main = null;
                if (InternalDataManagement.AllBinds != null)
                    InternalDataManagement.AllBinds.TryGetValue(entry.Key, out main);
                foreach (Bind bind in new[] { main ?? entry.Value.bind }.Concat(MultiBind.Extras(entry.Value)).Where(b => b != null))
                    Add(items, bind.Joystick, bind.JButton);
            }
            return items;
        }

        // The loaded profile binds one of the program's actions to this input.
        internal static bool IsBound(string program, string device, string input)
        {
            string token = EngineReservedInputs.Normalize(input);
            return string.Equals(program, Program, StringComparison.OrdinalIgnoreCase) && FromProfile().Any(i => i.Input == token && EngineAircraftGrips.SameDevice(i.Device, device));
        }

        // The relation does something in OpenKneeboard: no warning that it uses OpenKneeboard's button. One that also has a
        // game's action does both on purpose (the kneeboard of DCS and of OpenKneeboard on one button).
        internal static bool Owns(string relation, string program)
        {
            Relation found;
            return string.Equals(program, Program, StringComparison.OrdinalIgnoreCase) && InternalDataManagement.AllRelations != null &&
                   InternalDataManagement.AllRelations.TryGetValue(relation ?? string.Empty, out found) && HasAction(found);
        }

        internal static void Add(List<EngineReservedInputs.Item> items, string device, string input)
        {
            string token = EngineReservedInputs.Normalize(input);
            if (token.Length > 0 && !string.IsNullOrWhiteSpace(device) && !items.Any(i => Same(i, device, token)))
                items.Add(new EngineReservedInputs.Item { Device = device.Trim(), Input = token, Program = Program, FromFile = true });
        }

        private static bool Same(EngineReservedInputs.Item item, string device, string token)
        {
            return item.Input == token && string.Equals(item.Device, device.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        // After an import. now: the binds that were imported; inFile: every button the file has, per connected controller that
        // was read (OpenKneeboardIntegration.ButtonsInFile). An entry JoyPro read from the file before goes when the file no
        // longer has it; entries of the user's, of other programs and of the other controllers stay.
        internal static void KeepImported(List<EngineReservedInputs.Item> now, Dictionary<string, HashSet<string>> inFile, List<string> warnings)
        {
            List<string> freed = new List<string>();
            string error = EngineReservedInputs.Update(items =>
            {
                List<EngineReservedInputs.Item> old = items.Where(i => i.FromFile && string.Equals(i.Program, Program, StringComparison.OrdinalIgnoreCase) &&
                    inFile.Any(d => EngineAircraftGrips.SameDevice(d.Key, i.Device) && !d.Value.Contains(i.Input)) && !now.Any(n => Same(n, i.Device, i.Input))).ToList();
                freed.AddRange(old.Select(i => EngineReservedInputs.Words(i.Device, i.Input)));
                items.RemoveAll(old.Contains);
                return old.Count > 0;
            }, warnings);
            if (error.Length > 0)
                warnings.Add(error);
            Keep(now, new List<EngineReservedInputs.Item>(), warnings);
            if (error.Length == 0 && freed.Count > 0)
                JoyPro.Logging.JoyProLog.Info("Reserved", "No longer in OpenKneeboard's file, taken off the list: " + string.Join(", ", freed));
        }

        // now: the buttons the program's file has; gone: the ones the export took out of it. Entries of the user's and of
        // other programs stay.
        internal static void Keep(List<EngineReservedInputs.Item> now, List<EngineReservedInputs.Item> gone, List<string> warnings)
        {
            string error = EngineReservedInputs.Update(items =>
            {
                int removed = items.RemoveAll(i => string.Equals(i.Program, Program, StringComparison.OrdinalIgnoreCase) &&
                    gone.Any(g => Same(g, i.Device, i.Input)) && !now.Any(n => Same(n, i.Device, i.Input)));
                List<EngineReservedInputs.Item> fresh = now.Where(n => !items.Any(i => Same(i, n.Device, n.Input))).ToList();
                items.AddRange(fresh);
                return removed + fresh.Count > 0;
            }, warnings);
            if (error.Length > 0)
                warnings.Add(error);
        }
    }
}
