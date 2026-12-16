using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using JoyPro.Engine.Axis;

namespace JoyPro.Engine
{
    // The layers under the game curves on the command line (docs/axis-curves.md "Four layers"):
    //   devices axis-curve [list] | show <device> <axis> | set <device> <axis> [options] | clear <device> <axis>
    //       the device axis curve: every relation bound to that axis inherits it unless it has a relation curve
    //   binds tuning link <relation> --to <leader>      the relation follows the leader's curve (GitHub #15)
    //   binds tuning unlink <relation> [--keep-own]     stops following; by default with the leader's curves copied in
    internal static partial class Program
    {
        internal sealed class LayerInfo
        {
            public string RelationSource = BindTuning.BaseScope;
            public string RelationCurve = string.Empty;
            public string Device = string.Empty;
            public string Axis = string.Empty;
            public string DeviceCurve;
            public string Leader = string.Empty;
            public string LinkProblem;
            public List<string> Followers = new List<string>();
        }

        // What binds tuning show tells about the layers under the game curves.
        internal static LayerInfo LayersOf(string relationName, Bind bind)
        {
            LayerInfo info = new LayerInfo();
            if (bind == null)
                return info;
            string source;
            AxisTuning level = BindTuning.RelationLevel(bind, out source);
            Bind view = BindTuning.Effective(bind);
            info.RelationSource = source == BindTuning.BaseScope && !BindTuning.HasOwnRelationCurve(view) ? "none" : source;
            info.RelationCurve = level.FormatExact();
            info.Device = (bind.Joystick ?? string.Empty).Trim();
            info.Axis = (bind.JAxis ?? string.Empty).Trim();
            AxisTuning device = BindTuning.DeviceCurve(bind);
            info.DeviceCurve = device == null ? null : device.FormatExact();
            string leader;
            string problem;
            BindTuning.LeaderOf(bind, out leader, out problem);
            info.Leader = leader;
            info.LinkProblem = problem;
            info.Followers = FollowersOf(relationName);
            return info;
        }

        internal static List<string> FollowersOf(string relationName)
        {
            return InternalDataManagement.AllBinds
                .Where(b => b.Value != null && string.Equals(BindTuning.LinkOf(b.Value), relationName, StringComparison.OrdinalIgnoreCase))
                .Select(b => b.Key).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
        }

        internal static IEnumerable<string> LayerLines(LayerInfo layers)
        {
            if (layers.Device.Length > 0 && layers.Axis.Length > 0)
                yield return "Device axis curve (" + layers.Device + " / " + layers.Axis + "): " + (layers.DeviceCurve ?? "none");
            yield return "Relation curve: " + (layers.RelationSource == BindTuning.DeviceScope ? "inherits from the device axis curve"
                : layers.RelationSource == "none" ? "none (a straight line)" : "own");
            if (layers.Leader.Length > 0)
                yield return layers.LinkProblem == null
                    ? "Follows the curve of '" + layers.Leader + "' (its relation, game and aircraft curves and detent settings; invert, device axis curve and detent calibration stay its own)."
                    : "Warning: follows the curve of '" + layers.Leader + "', but " + layers.LinkProblem + ": it uses its own curves.";
            if (layers.Followers.Count > 0)
                yield return "Followed by: " + string.Join(", ", layers.Followers);
        }

        // binds tuning show's Scopes: the stored curves the relation uses. A follower shows the leader's (each with the
        // follower's own invert, which it keeps); "device": the device axis curve of the bound axis.
        internal static Dictionary<string, string> TuningShowScopes(Bind bind)
        {
            Dictionary<string, string> scopes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Bind view = BindTuning.Effective(bind);
            bool follower = !ReferenceEquals(view, bind);
            AxisTuning baseTuning = BindTuning.Base(view);
            if (follower)
                baseTuning.Inverted = bind.Inverted == true;
            scopes[BindTuning.BaseScope] = baseTuning.FormatExact();
            if (view != null && view.TuningOverrides != null)
            {
                foreach (KeyValuePair<string, string> entry in view.TuningOverrides.Where(e => BindTuning.IsTuningScopeKey(e.Key)).OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase))
                {
                    if (!follower)
                    {
                        scopes[entry.Key] = entry.Value;
                        continue;
                    }
                    AxisTuning shared = AxisTuning.Parse(entry.Value);
                    shared.Inverted = BindTuning.OwnInvertAt(bind, entry.Key);
                    scopes[entry.Key] = shared.FormatExact();
                }
            }
            AxisTuning device = BindTuning.DeviceCurve(bind);
            if (device != null)
                scopes[BindTuning.DeviceScope] = device.FormatExact();
            return scopes;
        }

        // ---- binds tuning link / unlink -------------------------------------------------------------------------------

        private static int RunTuningLink(string action, string query, List<string> args, string outPath, bool textOutput)
        {
            string to;
            bool keepOwn;
            try
            {
                to = PopOptionValue(args, "--to");
                keepOwn = PopFlag(args, "--keep-own");
            }
            catch (ArgumentException ex) when (!IsMissingOptionValue(ex))
            {
                return Fail(WriteProblems.Text(ex));
            }
            if (to == null && action == "link" && args.Count > 0)
            {
                to = args[0];
                args.RemoveAt(0);
            }
            if (args.Count > 0)
                return Fail("Unknown binds tuning " + action + " argument(s): " + string.Join(" ", args));

            List<string> candidates;
            string relationName;
            if (!TryResolveRelationOrBindName(query, out relationName, out candidates))
                return FailResolution("relation/bind", query, candidates);
            Relation relation;
            Bind bind;
            if (!InternalDataManagement.AllRelations.TryGetValue(relationName, out relation) || relation == null || !relation.ISAXIS)
                return Fail("Following a curve is only for axis relations; '" + relationName + "' is none.");
            if (!InternalDataManagement.AllBinds.TryGetValue(relationName, out bind) || bind == null)
                return Fail("Relation '" + relationName + "' has no bind; bind an axis first.");

            if (action == "unlink")
                return UnlinkTuning(relationName, bind, keepOwn, outPath, textOutput);

            if (string.IsNullOrWhiteSpace(to))
                return Fail("binds tuning link requires --to <relation>: the axis relation whose curve this one follows.");
            string leaderName;
            if (!TryResolveRelationOrBindName(to, out leaderName, out candidates))
                return FailResolution("relation/bind", to, candidates);
            Relation leaderRelation;
            Bind leader;
            if (string.Equals(leaderName, relationName, StringComparison.OrdinalIgnoreCase))
                return Fail("A relation cannot follow its own curve.");
            if (!InternalDataManagement.AllRelations.TryGetValue(leaderName, out leaderRelation) || leaderRelation == null || !leaderRelation.ISAXIS)
                return Fail("'" + leaderName + "' is no axis relation: only an axis relation's curve can be followed.");
            if (!InternalDataManagement.AllBinds.TryGetValue(leaderName, out leader) || leader == null)
                return Fail("'" + leaderName + "' has no bind; bind an axis first.");
            List<string> followers = FollowersOf(relationName);
            if (string.Equals(BindTuning.LinkOf(leader), relationName, StringComparison.OrdinalIgnoreCase))
                return Fail("'" + leaderName + "' follows the curve of '" + relationName + "' already: both have the same curve, and a change on either changes both.");
            // No chains: the leader follows nobody, and who followed this relation follows the leader with it.
            if (BindTuning.LinkOf(leader).Length > 0)
                return Fail("'" + leaderName + "' follows the curve of '" + BindTuning.LinkOf(leader) + "' itself: follow that one instead (no chains).");
            foreach (string name in followers.Concat(new[] { relationName }))
            {
                Bind follower = InternalDataManagement.AllBinds[name];
                if (follower.TuningOverrides == null)
                    follower.TuningOverrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                follower.TuningOverrides[BindTuning.LinkKey] = leaderName;
            }
            string message = "'" + relationName + "' follows the curve of '" + leaderName + "' now: its relation, game and aircraft curves and detent settings. " +
                             "Invert, the device axis curve and the detent calibration stay its own.";
            if (followers.Count > 0)
                message += " So do the relations that followed it: " + string.Join(", ", followers.Select(f => "'" + f + "'")) + ".";
            return EmitTuningResult(relationName, message, outPath, textOutput);
        }

        // Stops following. By default the follower keeps what it had (the leader's curves are copied in, with its own
        // invert per scope); --keep-own: it goes back to the curves it had stored itself.
        private static int UnlinkTuning(string relationName, Bind bind, bool keepOwn, string outPath, bool textOutput)
        {
            string leaderName = BindTuning.LinkOf(bind);
            if (leaderName.Length == 0)
                return EmitTuningResult(relationName, "'" + relationName + "' follows no other curve.", outPath, textOutput);
            Bind view = BindTuning.Effective(bind);
            bool copied = !keepOwn && !ReferenceEquals(view, bind);
            if (copied)
            {
                Dictionary<string, string> next = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                if (view.TuningOverrides != null)
                {
                    foreach (KeyValuePair<string, string> entry in view.TuningOverrides)
                    {
                        if (!BindTuning.IsTuningScopeKey(entry.Key))
                        {
                            next[entry.Key] = entry.Value;
                            continue;
                        }
                        AxisTuning shared = AxisTuning.Parse(entry.Value);
                        shared.Inverted = BindTuning.OwnInvertAt(bind, entry.Key);
                        next[entry.Key] = shared.FormatExact();
                    }
                }
                bind.Slider = view.Slider;
                bind.Deadzone = view.Deadzone;
                bind.SaturationX = view.SaturationX;
                bind.SaturationY = view.SaturationY;
                bind.Curvature = new List<double>(view.Curvature);
                next.Remove(BindTuning.LinkKey);
                bind.TuningOverrides = next.Count == 0 ? null : next;
            }
            else if (bind.TuningOverrides != null)
            {
                bind.TuningOverrides.Remove(BindTuning.LinkKey);
                if (bind.TuningOverrides.Count == 0)
                    bind.TuningOverrides = null;
            }
            string message = copied
                ? "'" + relationName + "' follows '" + leaderName + "' no more: it keeps a copy of the curves it had (its invert stays its own)."
                : "'" + relationName + "' follows '" + leaderName + "' no more: it uses the curves it had stored itself.";
            return EmitTuningResult(relationName, message, outPath, textOutput);
        }

        // ---- devices axis-curve -------------------------------------------------------------------------------------

        private static int RunDevicesAxisCurve(List<string> args, string outPath, bool textOutput)
        {
            string action = args.Count == 0 ? "list" : (args[0] ?? string.Empty).Trim().ToLowerInvariant();
            List<string> rest = args.Skip(1).ToList();
            string deadzoneRaw;
            string satXRaw;
            string satYRaw;
            List<string> curvatureOptions;
            try
            {
                deadzoneRaw = PopOptionValue(rest, "--deadzone");
                satXRaw = PopOptionValue(rest, "--saturation-x");
                satYRaw = PopOptionValue(rest, "--saturation-y");
                curvatureOptions = PopOptionValues(rest, "--curvature");
            }
            catch (ArgumentException ex) when (!IsMissingOptionValue(ex))
            {
                return Fail(WriteProblems.Text(ex));
            }
            if (action == "list")
            {
                if (rest.Count > 0)
                    return Fail("Unknown devices axis-curve list argument(s): " + string.Join(" ", rest));
                return EmitDeviceAxisCurves(null, null, null, outPath, textOutput);
            }
            if (action != "show" && action != "set" && action != "clear")
                return Fail("devices axis-curve: unknown action '" + action + "' (list, show, set, clear).");
            if (rest.Count < 2)
                return Fail("devices axis-curve " + action + " requires <device> <axis> (e.g. \"VKB Gladiator {GUID}\" JOY_X).");
            string device = ResolveAliasDevice(rest[0].Trim(), out string error);
            if (device.Length == 0)
                return Fail(error);
            string axis = rest[1].Trim();
            rest.RemoveRange(0, 2);
            if (rest.Count > 0)
                return Fail("Unknown devices axis-curve " + action + " argument(s): " + string.Join(" ", rest));
            if (axis.Length == 0)
                return Fail("devices axis-curve " + action + " requires an axis (JOY_X, JOY_RZ, JOY_SLIDER1, ...).");
            // The axis as the binds write it (JOY_X), whatever case was typed.
            string bound = InternalDataManagement.AllBinds.Values
                .Where(b => b != null && string.Equals((b.Joystick ?? string.Empty).Trim(), device, StringComparison.OrdinalIgnoreCase) &&
                            string.Equals((b.JAxis ?? string.Empty).Trim(), axis, StringComparison.OrdinalIgnoreCase))
                .Select(b => b.JAxis.Trim()).FirstOrDefault();
            axis = bound ?? axis;

            if (action == "show")
                return EmitDeviceAxisCurves(device, axis, null, outPath, textOutput);
            if (action == "clear")
            {
                bool cleared = BindTuning.ClearDeviceCurve(device, axis);
                return EmitDeviceAxisCurves(device, axis, cleared ? "Cleared the device axis curve of " + axis + "." : "No device axis curve for " + axis + ".", outPath, textOutput);
            }
            AxisTuning start = BindTuning.DeviceCurve(device, axis) ?? new AxisTuning();
            string problem = ApplyTuningOptions(start, BindTuning.DeviceScope, false, false, false, false, deadzoneRaw, satXRaw, satYRaw, curvatureOptions,
                new List<string>(), null);
            if (problem != null)
                return Fail(problem);
            BindTuning.SetDeviceCurve(device, axis, start);
            return EmitDeviceAxisCurves(device, axis, "Set the device axis curve of " + axis + ": " + BindTuning.DeviceCurve(device, axis).Format(), outPath, textOutput);
        }

        // Every stored device axis curve (or one axis), with the relations bound to the axis and whether they inherit it.
        private static int EmitDeviceAxisCurves(string device, string axis, string message, string outPath, bool textOutput)
        {
            Dictionary<string, string> store = InternalDataManagement.DeviceAxisCurves ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            List<string> keys = device == null
                ? store.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList()
                : new List<string> { BindTuning.DeviceKey(device, axis) };
            var curves = keys.Select(key =>
            {
                int bar = key.LastIndexOf('|');
                string d = bar < 0 ? key : key.Substring(0, bar);
                string a = bar < 0 ? string.Empty : key.Substring(bar + 1);
                AxisTuning curve = BindTuning.DeviceCurve(d, a);
                var relations = InternalDataManagement.AllBinds
                    .Where(b => b.Value != null && InternalDataManagement.AllRelations.ContainsKey(b.Key) && InternalDataManagement.AllRelations[b.Key].ISAXIS &&
                                string.Equals((b.Value.Joystick ?? string.Empty).Trim(), d, StringComparison.OrdinalIgnoreCase) &&
                                string.Equals((b.Value.JAxis ?? string.Empty).Trim(), a, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(b => b.Key, StringComparer.OrdinalIgnoreCase)
                    .Select(b =>
                    {
                        string source;
                        BindTuning.RelationLevel(b.Value, out source);
                        return new { Relation = b.Key, Inherits = source == BindTuning.DeviceScope };
                    }).ToList();
                return new { Device = d, Axis = a, Curve = curve == null ? null : curve.FormatExact(), Relations = relations };
            }).ToList();
            if (!textOutput)
            {
                EmitPayload(EngineSerialization.ToJson(new { Message = message ?? string.Empty, Curves = curves }), outPath);
                return 0;
            }
            StringBuilder sb = new StringBuilder();
            if (!string.IsNullOrWhiteSpace(message))
                sb.AppendLine(message);
            if (curves.Count == 0)
                sb.AppendLine("No device axis curves.");
            foreach (var c in curves)
            {
                sb.AppendLine(c.Device + " / " + c.Axis + ": " + (c.Curve ?? "none"));
                foreach (var r in c.Relations)
                    sb.AppendLine("  " + r.Relation + ": " + (r.Inherits ? "inherits it" : "own relation curve"));
            }
            EmitPayload(sb.ToString(), outPath);
            return 0;
        }
    }
}
