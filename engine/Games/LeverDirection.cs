using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using JoyPro.Engine.Axis;

namespace JoyPro.Engine.Games
{
    // JoyPro's direction of an axis is DCS's: a bind's Invert is what DCS's "invert" of that device axis is. For a
    // throttle, Invert = off means the device's raw low end (DirectInput) is full thrust, as a Warthog-type lever that
    // reads low when pushed forward; a lever that reads high when pushed forward (Virpil, VKB) needs Invert, in DCS as in
    // every other game. Each game model turns this into its own flag (FSO's absolute throttle 1:1, its relative throttle
    // and Elite's ThrottleAxis XOR 1, ...; docs/axis-curves.md "Direction per game").
    //
    // So every throttle relation on one physical lever should have the same Invert. A relation of one game that has the
    // lever the other way round than all other throttle relations on it runs backwards in that game (a game's own preset
    // imported as it was, or Invert switched off by hand): the export and the import say so (they change nothing).
    internal static class LeverDirection
    {
        // DCS thrust axes: iCommandPlaneThrustCommon / ThrustLeft / ThrustRight.
        private static readonly Regex DcsThrustNode = new Regex("^a200[456]cdnil$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        // Throttle actions of the other games (JOY_ABS_THROTTLE_AXIS, ThrottleAxis, KEY_THROTTLE_AXIS_SET_EX1, ...); not
        // the throttle's steps, trim or reverse.
        private static readonly Regex OtherThrottleNode = new Regex("throttle|thrust", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex NotALever = new Regex("revers|trim|cut|percent|zero|max|third|step|inc|dec|detent|toggle|reset", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        // At least this many other throttle relations on the lever, all with one Invert, make its direction.
        internal const int MinOthers = 2;

        internal static bool IsThrottleNode(RelationItem node)
        {
            if (node == null || string.IsNullOrWhiteSpace(node.ID) || node.GetActiveAircraftList().Count == 0)
                return false;
            string id = node.ID.Trim();
            if (string.IsNullOrWhiteSpace(node.Game) || string.Equals(node.Game, "DCS", StringComparison.OrdinalIgnoreCase))
                return DcsThrustNode.IsMatch(id);
            return OtherThrottleNode.IsMatch(id) && !NotALever.IsMatch(id);
        }

        private static bool HasDcsThrottleNode(Relation relation)
        {
            return relation.NODES.Any(n => n != null && (string.IsNullOrWhiteSpace(n.Game) || string.Equals(n.Game, "DCS", StringComparison.OrdinalIgnoreCase)) && IsThrottleNode(n));
        }

        private static Bind MainBind(string name, Relation relation, Dictionary<string, Bind> binds)
        {
            Bind bind = relation.bind;
            if (bind == null && binds != null)
                binds.TryGetValue(name, out bind);
            return bind;
        }

        private static bool SameLever(Bind bind, string device, string axis)
        {
            return bind != null && string.Equals((bind.Joystick ?? string.Empty).Trim(), (device ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase) &&
                   string.Equals((bind.JAxis ?? string.Empty).Trim(), (axis ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase);
        }

        // A relation's Invert as JoyPro's direction: DCS's own (game scope included) when it has a DCS throttle, else the base.
        private static bool InvertOf(Relation relation, Bind bind)
        {
            return HasDcsThrottleNode(relation) ? BindTuning.ResolveWithoutDetent(bind, "DCS", null).Tuning.Inverted : BindTuning.Base(bind).Inverted;
        }

        // The lever's direction from the other throttle relations on the device axis: their common Invert, or null when
        // fewer than MinOthers have it or they differ. sample = a few of their names.
        internal static bool? Consensus(string device, string axis, string excludeRelation, out int count, out List<string> sample)
        {
            count = 0;
            sample = new List<string>();
            Dictionary<string, Relation> relations = InternalDataManagement.AllRelations;
            Dictionary<string, Bind> binds = InternalDataManagement.AllBinds;
            if (relations == null || string.IsNullOrWhiteSpace(device) || string.IsNullOrWhiteSpace(axis))
                return null;
            int inverted = 0, straight = 0;
            foreach (KeyValuePair<string, Relation> entry in relations.OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase))
            {
                Relation relation = entry.Value;
                if (relation == null || !relation.ISAXIS || relation.NODES == null || string.Equals(entry.Key, excludeRelation, StringComparison.OrdinalIgnoreCase))
                    continue;
                Bind bind = MainBind(entry.Key, relation, binds);
                if (!SameLever(bind, device, axis) || !relation.NODES.Any(IsThrottleNode))
                    continue;
                if (InvertOf(relation, bind))
                    inverted++;
                else
                    straight++;
                if (sample.Count < 3)
                    sample.Add(entry.Key);
            }
            count = inverted + straight;
            if (count < MinOthers || (inverted > 0 && straight > 0))
                return null;
            return inverted > 0;
        }

        // A throttle relation of the game that has the lever the other way round than the other throttle relations on it:
        // the line for the export or import result, else null. A relation with its own tuning for the game (set on
        // purpose) is left alone.
        internal static string Note(IGameIntegration game, string relationName, Relation relation, Bind bind, bool import)
        {
            if (game == null || relation == null || !relation.ISAXIS || relation.NODES == null || bind == null || string.IsNullOrWhiteSpace(bind.JAxis))
                return null;
            if (!relation.NODES.Any(n => n != null && GameRegistry.GameMatches(game, n.Game) && IsThrottleNode(n)))
                return null;
            ResolvedTuning own = BindTuning.ResolveWithoutDetent(bind, game.GameId, null);
            if (!BindTuning.IsRelationLevel(own.Source))
                return null;
            bool mine = BindTuning.Base(bind).Inverted;
            int count;
            List<string> sample;
            bool? lever = Consensus(bind.Joystick, bind.JAxis, relationName, out count, out sample);
            if (!lever.HasValue || lever.Value == mine)
                return null;
            string device = DeviceLabel(bind.Joystick) + " " + AxisLabel(bind.JAxis);
            string gameName = (game.DisplayName ?? game.GameId).Replace(" (experimental)", string.Empty);
            string others = count.ToString(CultureInfo.InvariantCulture) + " other throttle relation" + (count == 1 ? "" : "s") +
                            " on this lever (" + string.Join(", ", sample.Select(s => "'" + s + "'")) + (count > sample.Count ? ", ..." : "") + ")";
            string state = mine ? "is inverted, your " + others + " are not" : "is not inverted, your " + others + " are";
            return gameName + ": the throttle '" + relationName + "' (" + device + ") " + state + ". " +
                   (import
                       ? "The game's file has this lever the other way round than your other games, so the throttle in this file runs backwards for you (forward = less thrust). "
                       : "JoyPro's Invert means the same in every game (each game gets its own flag from it), so in " + gameName + " pushing this lever forward gives less thrust. ") +
                   "Set Invert on this bind as on the others (Binds page) and export again, or add the game's throttle to one of those relations.";
        }

        private static string DeviceLabel(string device)
        {
            string text = (device ?? string.Empty).Trim();
            int brace = text.LastIndexOf(" {", StringComparison.Ordinal);
            return brace > 0 ? text.Substring(0, brace) : text;
        }

        private static string AxisLabel(string axis)
        {
            string text = (axis ?? string.Empty).Trim();
            return text.StartsWith("JOY_", StringComparison.OrdinalIgnoreCase) ? text.Substring(4) : text;
        }
    }
}
