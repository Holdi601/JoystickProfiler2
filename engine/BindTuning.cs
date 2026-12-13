using System;
using System.Collections.Generic;
using System.Linq;

namespace JoyPro.Engine.Axis
{
    // What a game (and aircraft) uses for a bind's axis: the most specific tuning the relation has, else the relation
    // curve the bind always had (the base, DCS parameters), else the device axis curve of the bound axis, fitted to the
    // game's own model. Layers, most specific first (docs/axis-curves.md "Four layers"):
    //   plane:<game>:<plane>  game:<game>  family:<family>  (base = relation curve)  (device = device axis curve)
    // Families are games with the same response model and files: their settings carry over between them.
    // A relation can follow another relation's curve (TuningOverrides["link"], GitHub #15): it resolves with the
    // leader's relation, game and aircraft curves and detent settings, but keeps its own invert, its own device axis
    // curve (when the leader has no relation curve) and its own detent calibration.
    public sealed class ResolvedTuning
    {
        public AxisTuning Tuning;
        public AxisModel Model;
        // The scope the values came from ("base" when inherited from the bind's own fields, "device" from the device
        // axis curve).
        public string Source;
        // True when the values were fitted from the base curve (no tuning for the game itself).
        public bool Fitted;
        // Detent mode (Source "detent"): what the aircraft gets and how well the game expresses it.
        public string Note = string.Empty;
        // Detent mode: the device's detent as the curve's input (-1..1) and, for an aircraft with an afterburner, the model
        // output (-1..1) where the afterburner starts; NaN otherwise (the curve preview marks them).
        public double DetentInput = double.NaN;
        // Detent mode, an aircraft with an afterburner: the front edge of the detent band as the curve's input (-1..1);
        // from DetentInput up to there the throttle stays below the afterburner. NaN without a band.
        public double DetentBandEnd = double.NaN;
        public double AfterburnerOutput = double.NaN;
        // The model output at full throttle (-1 or 1): the side of the afterburner range.
        public double FullOutput = double.NaN;
    }

    public static class BindTuning
    {
        public const string BaseScope = "base";
        // The device axis curve of the bound axis (Pr0file.DeviceAxisCurves): under the relation curve.
        public const string DeviceScope = "device";
        // TuningOverrides["link"] = "<leader relation>": this relation follows the leader's curve (GitHub #15).
        public const string LinkKey = "link";
        // TuningOverrides["own-curve"] = "1": a straight relation curve the user set on purpose over a device axis curve.
        public const string OwnCurveKey = "own-curve";

        private static readonly Dictionary<string, string> Families = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "IL2Game", "il2" },
            { "IL2Korea", "il2" },
            { "VTOLVR", "vtolvr" },
            { "VTOLVRNative", "vtolvr" },
            { "Arma2", "arma2" },
            { "Arma2OA", "arma2" },
            // One game per version since 11/12 and 2020/2024 were split: a tuning saved for the single game before
            // ("game:XPlane", "game:MSFS") is migrated to the family (LegacyGameIds), so both versions keep it.
            { "XPlane12", "xplane" },
            { "XPlane11", "xplane" },
            { "MSFS2024", "msfs" },
            { "MSFS2020", "msfs" }
        };

        // Families that were split: their old scope is still read, after the game's own scopes. "family:arma" held
        // Arma 3 and Arma 2/OA together while all three used the generic model (only invert ever reached the files);
        // now Arma 3 ("arma3" model, no family) and Arma 2/OA ("arma2" model, family:arma2) have their own parameters,
        // and an old family:arma tuning still gives them its invert/slider (it has none of the new parameters).
        private static readonly Dictionary<string, string> LegacyFamilies = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "Arma3", "arma" },
            { "Arma2", "arma" },
            { "Arma2OA", "arma" }
        };

        public static string GameScope(string game)
        {
            return "game:" + (game ?? string.Empty).Trim();
        }

        public static string PlaneScope(string game, string plane)
        {
            return "plane:" + (game ?? string.Empty).Trim() + ":" + (plane ?? string.Empty).Trim();
        }

        public static string FamilyOf(string game)
        {
            string family;
            return Families.TryGetValue(game ?? string.Empty, out family) ? family : string.Empty;
        }

        public static bool IsValidScope(string scope)
        {
            string s = (scope ?? string.Empty).Trim();
            if (s == BaseScope || s == DeviceScope)
                return true;
            string[] parts = s.Split(':');
            if (parts[0] == "game" || parts[0] == "family")
                return parts.Length == 2 && parts[1].Length > 0;
            if (parts[0] == "plane")
                return parts.Length >= 3 && parts[1].Length > 0 && string.Join(":", parts.Skip(2)).Length > 0;
            return false;
        }

        public static AxisTuning Base(Bind bind)
        {
            AxisTuning tuning = new AxisTuning();
            if (bind == null)
                return tuning;
            tuning.Inverted = bind.Inverted == true;
            tuning.Slider = bind.Slider == true;
            tuning.Deadzone = bind.Deadzone;
            tuning.SaturationX = bind.SaturationX;
            tuning.SaturationY = bind.SaturationY;
            tuning.Curvature = bind.Curvature == null || bind.Curvature.Count == 0 ? new List<double> { 0.0 } : new List<double>(bind.Curvature);
            return tuning;
        }

        public static AxisTuning Get(Bind bind, string scope)
        {
            if (scope == BaseScope)
                return Base(bind);
            if (scope == DeviceScope)
                return DeviceCurve(bind);
            string text;
            return bind != null && bind.TuningOverrides != null && bind.TuningOverrides.TryGetValue(scope, out text) ? AxisTuning.Parse(text) : null;
        }

        public static void Set(Bind bind, string scope, AxisTuning tuning)
        {
            WarnLinkedImport(bind, scope, tuning);
            SetRaw(bind, scope, tuning);
        }

        // Set without the follower check (binds tuning set writes a follower's own invert this way).
        internal static void SetRaw(Bind bind, string scope, AxisTuning tuning)
        {
            if (scope == DeviceScope)
            {
                SetDeviceCurve(bind.Joystick, bind.JAxis, tuning);
                return;
            }
            if (scope == BaseScope)
            {
                bind.Inverted = tuning.Inverted;
                bind.Slider = tuning.Slider;
                // Over a device axis curve: the same shape stays inherited (only invert / slider are the relation's), a
                // straight line is kept on purpose (own-curve), anything else is the relation's own curve.
                AxisTuning device = DeviceCurve(bind);
                bool inherit = device != null && SameShape(tuning, device);
                AxisTuning shape = inherit ? new AxisTuning() : tuning;
                bind.Deadzone = shape.Deadzone;
                bind.SaturationX = shape.SaturationX;
                bind.SaturationY = shape.SaturationY;
                bind.Curvature = new List<double>(shape.Curvature ?? new List<double> { 0.0 });
                SetFlag(bind, OwnCurveKey, device != null && !inherit && IsLinearShape(tuning));
                return;
            }
            if (bind.TuningOverrides == null)
                bind.TuningOverrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            bind.TuningOverrides[scope] = tuning.Format();
        }

        public static bool Clear(Bind bind, string scope)
        {
            if (bind != null && scope == DeviceScope)
                return ClearDeviceCurve(bind.Joystick, bind.JAxis);
            if (bind != null && scope == BaseScope)
            {
                // The relation curve goes: the relation inherits the device axis curve again (only with one to inherit).
                if (DeviceCurve(bind) == null || !HasOwnRelationCurve(bind))
                    return false;
                AxisTuning linear = new AxisTuning();
                bind.Deadzone = linear.Deadzone;
                bind.SaturationX = linear.SaturationX;
                bind.SaturationY = linear.SaturationY;
                bind.Curvature = new List<double>(linear.Curvature);
                SetFlag(bind, OwnCurveKey, false);
                return true;
            }
            if (bind == null || bind.TuningOverrides == null || !bind.TuningOverrides.Remove(scope))
                return false;
            if (bind.TuningOverrides.Count == 0)
                bind.TuningOverrides = null;
            return true;
        }

        public static IEnumerable<string> Scopes(string game, string plane)
        {
            if (!string.IsNullOrWhiteSpace(plane))
                yield return PlaneScope(game, plane);
            yield return GameScope(game);
            string family = FamilyOf(game);
            if (family.Length > 0)
                yield return "family:" + family;
            string legacy;
            if (LegacyFamilies.TryGetValue(game ?? string.Empty, out legacy) && legacy != family)
                yield return "family:" + legacy;
            // The scope of the single game a version was split from (game:MSFS, game:XPlane), until the profile is
            // loaded again (the load moves it to the family).
            string legacyGame = JoyPro.Engine.Games.LegacyGameIds.LegacyOf(game);
            if (legacyGame.Length > 0)
                yield return GameScope(legacyGame);
        }

        // The model a scope's values are in (game and plane scopes: that game's; a family: its first member's).
        public static AxisModel ModelForScope(string scope)
        {
            string[] parts = (scope ?? string.Empty).Trim().Split(':');
            if (parts.Length >= 2 && (parts[0] == "game" || parts[0] == "plane"))
                return AxisModels.ForGame(parts[1]);
            if (parts.Length >= 2 && parts[0] == "family")
            {
                foreach (KeyValuePair<string, string> member in Families)
                {
                    if (string.Equals(member.Value, parts[1], StringComparison.OrdinalIgnoreCase))
                        return AxisModels.ForGame(member.Key);
                }
            }
            return null;
        }

        public const string DetentSource = "detent";

        // Scopes first (an aircraft's or game's own tuning wins), then the relation's detent mode (EngineAxisDetents:
        // the relation curve bent so the device's detent is the aircraft's afterburner), then the relation curve, then
        // the device axis curve.
        public static ResolvedTuning Resolve(Bind bind, string game, string plane)
        {
            ResolvedTuning normal = ResolveWithoutDetent(bind, game, plane);
            if (!IsRelationLevel(normal.Source))
                return normal;
            ResolvedTuning detent = JoyPro.Engine.EngineAxisDetents.Resolve(bind, game, plane, normal);
            return detent ?? normal;
        }

        // The relation curve or the device axis curve under it: what detent mode bends.
        public static bool IsRelationLevel(string source)
        {
            return source == BaseScope || source == DeviceScope;
        }

        // Keys of TuningOverrides that hold a curve (not detent mode, a curve link or the own-curve mark).
        public static bool IsTuningScopeKey(string key)
        {
            return !string.Equals(key, DetentSettings.Key, StringComparison.OrdinalIgnoreCase) &&
                   !string.Equals(key, LinkKey, StringComparison.OrdinalIgnoreCase) &&
                   !string.Equals(key, OwnCurveKey, StringComparison.OrdinalIgnoreCase);
        }

        public static ResolvedTuning ResolveWithoutDetent(Bind bind, string game, string plane)
        {
            Bind view = Effective(bind);
            ResolvedTuning resolved = ResolveWithoutDetentCore(view, game, plane);
            if (!ReferenceEquals(view, bind))
            {
                // A follower keeps its own invert (each lever has its own direction).
                resolved.Tuning = resolved.Tuning.Clone();
                resolved.Tuning.Inverted = ResolveWithoutDetentCore(bind, game, plane).Tuning.Inverted;
            }
            return resolved;
        }

        private static ResolvedTuning ResolveWithoutDetentCore(Bind bind, string game, string plane)
        {
            AxisModel model = AxisModels.ForGame(game);
            foreach (string scope in Scopes(game, plane))
            {
                AxisTuning tuning = Get(bind, scope);
                if (tuning != null)
                    return new ResolvedTuning { Tuning = tuning, Model = model, Source = scope };
            }
            return ResolveBaseCore(bind, game);
        }

        // The relation curve (else the device axis curve) as a game gets it (fitted to its model, the pad's invert),
        // whatever scope it has of its own.
        public static ResolvedTuning ResolveBase(Bind bind, string game)
        {
            Bind view = Effective(bind);
            ResolvedTuning resolved = ResolveBaseCore(view, game);
            if (!ReferenceEquals(view, bind))
            {
                resolved.Tuning = resolved.Tuning.Clone();
                resolved.Tuning.Inverted = ResolveBaseCore(bind, game).Tuning.Inverted;
            }
            return resolved;
        }

        private static ResolvedTuning ResolveBaseCore(Bind bind, string game)
        {
            AxisModel model = AxisModels.ForGame(game);
            string source;
            AxisTuning baseTuning = RelationLevelCore(bind, out source);
            ResolvedTuning inherited = model.Id == AxisModels.Dcs || model.Fit == null
                ? new ResolvedTuning { Tuning = baseTuning, Model = model, Source = source }
                : new ResolvedTuning { Tuning = AxisModels.Inherit(baseTuning, model), Model = model, Source = source, Fitted = true };
            // A game on the virtual Xbox pad: the base's invert is DCS's, not the pad's; the game's own convention decides
            // (EngineVJoy.PadBaseInvert). The game's own scope (above) always wins.
            bool? padInvert = JoyPro.Engine.EngineVJoy.PadBaseInvert(bind, game);
            if (padInvert.HasValue)
                inherited.Tuning.Inverted = padInvert.Value;
            return inherited;
        }

        // ---- the relation curve and the device axis curve under it ---------------------------------------------------

        // The relation level of a bind (link followed): its relation curve, else the device axis curve of its axis under
        // the relation's invert and slider, else the straight base. source: "base" or "device".
        public static AxisTuning RelationLevel(Bind bind, out string source)
        {
            Bind view = Effective(bind);
            AxisTuning level = RelationLevelCore(view, out source);
            if (!ReferenceEquals(view, bind))
                level.Inverted = bind != null && bind.Inverted == true;
            return level;
        }

        public static AxisTuning RelationLevel(Bind bind)
        {
            string source;
            return RelationLevel(bind, out source);
        }

        private static AxisTuning RelationLevelCore(Bind bind, out string source)
        {
            AxisTuning own = Base(bind);
            if (!HasOwnRelationCurve(bind))
            {
                AxisTuning device = DeviceCurve(bind);
                if (device != null)
                {
                    device.Inverted = own.Inverted;
                    device.Slider = own.Slider;
                    source = DeviceScope;
                    return device;
                }
            }
            source = BaseScope;
            return own;
        }

        // The relation has a curve of its own: any dead zone, saturation or curve, or a straight line kept on purpose
        // over a device axis curve. A straight relation curve without the mark inherits the device axis curve.
        public static bool HasOwnRelationCurve(Bind bind)
        {
            if (bind == null)
                return false;
            return HasFlag(bind, OwnCurveKey) || !IsLinearShape(Base(bind));
        }

        // No dead zone, full saturations and no curvature (invert and slider do not count).
        public static bool IsLinearShape(AxisTuning tuning)
        {
            if (tuning == null)
                return true;
            List<double> curve = tuning.Curvature;
            bool straight = curve == null || curve.Count == 0 || (curve.Count == 1 && Math.Abs(curve[0]) < 1e-12);
            return straight && Math.Abs(tuning.Deadzone) < 1e-12 && Math.Abs(tuning.SaturationX - 1.0) < 1e-12 && Math.Abs(tuning.SaturationY - 1.0) < 1e-12;
        }

        // The same dead zone, saturations and curve (to the six decimals a profile keeps).
        public static bool SameShape(AxisTuning a, AxisTuning b)
        {
            if (a == null || b == null)
                return false;
            return ShapeOf(a).Format() == ShapeOf(b).Format();
        }

        // Dead zone, saturations and curve only: what a device axis curve keeps.
        public static AxisTuning ShapeOf(AxisTuning tuning)
        {
            AxisTuning shape = new AxisTuning();
            if (tuning == null)
                return shape;
            shape.Deadzone = tuning.Deadzone;
            shape.SaturationX = tuning.SaturationX;
            shape.SaturationY = tuning.SaturationY;
            shape.Curvature = tuning.Curvature == null || tuning.Curvature.Count == 0 ? new List<double> { 0.0 } : new List<double>(tuning.Curvature);
            return shape;
        }

        public static string DeviceKey(string device, string axis)
        {
            return JoyPro.Engine.EngineAxisDetents.DeviceKey(device, axis);
        }

        // The device axis curve of an axis ("<device>|<axis>", Pr0file.DeviceAxisCurves); null: none.
        public static AxisTuning DeviceCurve(string device, string axis)
        {
            if (string.IsNullOrWhiteSpace(device) || string.IsNullOrWhiteSpace(axis))
                return null;
            Dictionary<string, string> store = InternalDataManagement.DeviceAxisCurves;
            string text;
            if (store == null || !store.TryGetValue(DeviceKey(device, axis), out text) || string.IsNullOrWhiteSpace(text))
                return null;
            return ShapeOf(AxisTuning.Parse(text));
        }

        public static AxisTuning DeviceCurve(Bind bind)
        {
            return bind == null ? null : DeviceCurve(bind.Joystick, bind.JAxis);
        }

        public static void SetDeviceCurve(string device, string axis, AxisTuning tuning)
        {
            if (string.IsNullOrWhiteSpace(device) || string.IsNullOrWhiteSpace(axis))
                throw new InvalidOperationException("A device axis curve needs a bound device axis.");
            if (InternalDataManagement.DeviceAxisCurves == null)
                InternalDataManagement.DeviceAxisCurves = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            InternalDataManagement.DeviceAxisCurves[DeviceKey(device, axis)] = ShapeOf(tuning).Format();
        }

        public static bool ClearDeviceCurve(string device, string axis)
        {
            Dictionary<string, string> store = InternalDataManagement.DeviceAxisCurves;
            return store != null && store.Remove(DeviceKey(device, axis));
        }

        // devices exchange / replace / rename: the device axis curves and the detent calibrations of the old device's
        // axes go to the new device (both are kept per "<device>|<axis>").
        public static void RenameDevice(string oldDevice, string newDevice)
        {
            MoveDeviceEntries(InternalDataManagement.DeviceAxisCurves, oldDevice, newDevice);
            MoveDeviceEntries(InternalDataManagement.AxisCalibrations, oldDevice, newDevice);
        }

        private static void MoveDeviceEntries(Dictionary<string, string> store, string oldDevice, string newDevice)
        {
            if (store == null || string.IsNullOrWhiteSpace(oldDevice) || string.IsNullOrWhiteSpace(newDevice))
                return;
            string prefix = oldDevice.Trim() + "|";
            foreach (KeyValuePair<string, string> entry in store.Where(e => e.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList())
            {
                string target = DeviceKey(newDevice, entry.Key.Substring(prefix.Length));
                store.Remove(entry.Key);
                if (!store.ContainsKey(target))
                    store[target] = entry.Value;
            }
        }

        // devices remove: the device's axis curves and detent calibrations go with it. Returns the curves removed;
        // calibrations: the detent calibrations removed.
        public static int ForgetDevice(string device, out int calibrations)
        {
            calibrations = RemoveDeviceEntries(InternalDataManagement.AxisCalibrations, device);
            return RemoveDeviceEntries(InternalDataManagement.DeviceAxisCurves, device);
        }

        // The device axis curves and detent calibrations a devices remove would take (for its question).
        public static int CountDeviceEntries(string device, out int calibrations)
        {
            calibrations = DeviceEntryKeys(InternalDataManagement.AxisCalibrations, device).Count;
            return DeviceEntryKeys(InternalDataManagement.DeviceAxisCurves, device).Count;
        }

        private static List<string> DeviceEntryKeys(Dictionary<string, string> store, string device)
        {
            if (store == null || string.IsNullOrWhiteSpace(device))
                return new List<string>();
            string prefix = device.Trim() + "|";
            return store.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        private static int RemoveDeviceEntries(Dictionary<string, string> store, string device)
        {
            List<string> keys = DeviceEntryKeys(store, device);
            foreach (string key in keys)
                store.Remove(key);
            return keys.Count;
        }


        // ---- following another relation's curve (GitHub #15) ---------------------------------------------------------

        public static string LinkOf(Bind bind)
        {
            string leader;
            return bind != null && bind.TuningOverrides != null && bind.TuningOverrides.TryGetValue(LinkKey, out leader) && leader != null ? leader.Trim() : string.Empty;
        }

        // The leader's bind when the link holds; else null, and problem says why (null: no link).
        public static Bind LeaderOf(Bind bind, out string leaderName, out string problem)
        {
            leaderName = LinkOf(bind);
            problem = null;
            if (leaderName.Length == 0)
                return null;
            Relation relation;
            Bind leader;
            if (InternalDataManagement.AllRelations == null || !InternalDataManagement.AllRelations.TryGetValue(leaderName, out relation) || relation == null ||
                InternalDataManagement.AllBinds == null || !InternalDataManagement.AllBinds.TryGetValue(leaderName, out leader) || leader == null)
                problem = "'" + leaderName + "' is not in the profile (removed or renamed)";
            else if (!relation.ISAXIS)
                problem = "'" + leaderName + "' is no axis relation";
            else if (ReferenceEquals(leader, bind) || ReferenceEquals(relation, bind.Rl))
                problem = "a relation cannot follow itself";
            else if (LinkOf(leader).Length > 0)
                problem = "'" + leaderName + "' follows another curve itself (no chains)";
            else
                return leader;
            return null;
        }

        // Where a follower's shared settings are stored (its leader while the link holds), else the bind itself.
        public static Bind LeaderOrSelf(Bind bind)
        {
            string leaderName;
            string problem;
            return LeaderOf(bind, out leaderName, out problem) ?? bind;
        }

        // "Curve link: 'Throttle Right' follows 'Throttle Left', but ...: it uses its own curves." (null: fine or no link)
        public static string LinkProblem(Bind bind)
        {
            string leader;
            string problem;
            LeaderOf(bind, out leader, out problem);
            return problem == null ? null : "Curve link: '" + RelationNameOf(bind) + "' follows '" + leader + "', but " + problem + ": it uses its own curves.";
        }

        // The bind a follower resolves with: the leader's relation curve, scopes, own-curve mark and detent settings on
        // the follower's own relation (its games and aircraft) and device axis (its device axis curve and detent
        // calibration). Not linked, or the link does not hold: the bind itself (a broken link is a warning of the run).
        public static Bind Effective(Bind bind)
        {
            if (bind == null || bind.TuningOverrides == null || !bind.TuningOverrides.ContainsKey(LinkKey))
                return bind;
            string leaderName;
            string problem;
            Bind leader = LeaderOf(bind, out leaderName, out problem);
            if (leader == null)
            {
                if (problem != null)
                    JoyPro.Engine.EngineAxisDetents.Warnings.Add(LinkProblem(bind));
                return bind;
            }
            Bind view = new Bind();
            view.Rl = RelationOfBind(bind);
            view.Joystick = bind.Joystick;
            view.JAxis = bind.JAxis;
            view.JButton = bind.JButton;
            view.Inverted = bind.Inverted;
            view.Slider = leader.Slider;
            view.Deadzone = leader.Deadzone;
            view.SaturationX = leader.SaturationX;
            view.SaturationY = leader.SaturationY;
            view.Curvature = leader.Curvature == null || leader.Curvature.Count == 0 ? new List<double> { 0.0 } : new List<double>(leader.Curvature);
            view.TuningOverrides = leader.TuningOverrides == null ? null : new Dictionary<string, string>(leader.TuningOverrides, StringComparer.OrdinalIgnoreCase);
            if (view.TuningOverrides != null)
                view.TuningOverrides.Remove(LinkKey);
            return view;
        }

        // A follower's own invert for a scope (binds tuning set --inverted on a relation that follows another's curve):
        // the leader's curve stays as it is, this lever's direction is its own.
        internal static void SetOwnInvert(Bind bind, string scope, AxisTuning tuning)
        {
            if (scope == BaseScope)
            {
                bind.Inverted = tuning.Inverted;
                return;
            }
            AxisTuning own = Get(bind, scope);
            if (own != null)
            {
                own.Inverted = tuning.Inverted;
                SetRaw(bind, scope, own);
                return;
            }
            if (OwnInvertAt(bind, scope) != tuning.Inverted)
                SetRaw(bind, scope, tuning);
        }

        // The invert a bind's own curves give at a scope (the link not followed).
        public static bool OwnInvertAt(Bind bind, string scope)
        {
            string[] parts = (scope ?? string.Empty).Split(':');
            if (parts[0] == "game" && parts.Length == 2)
                return ResolveWithoutDetentCore(bind, parts[1], null).Tuning.Inverted;
            if (parts[0] == "plane" && parts.Length >= 3)
                return ResolveWithoutDetentCore(bind, parts[1], string.Join(":", parts.Skip(2))).Tuning.Inverted;
            AxisTuning own = scope == BaseScope ? null : Get(bind, scope);
            return own != null ? own.Inverted : bind != null && bind.Inverted == true;
        }

        // A relation renamed: the relations that follow it follow the new name.
        public static void RenameLinks(string oldName, string newName)
        {
            if (string.IsNullOrWhiteSpace(oldName) || string.IsNullOrWhiteSpace(newName) || InternalDataManagement.AllBinds == null)
                return;
            foreach (Bind bind in InternalDataManagement.AllBinds.Values)
            {
                if (bind != null && string.Equals(LinkOf(bind), oldName.Trim(), StringComparison.OrdinalIgnoreCase))
                    bind.TuningOverrides[LinkKey] = newName.Trim();
            }
        }

        // An import (a game's file, re-import metadata) gives a follower another curve than its leader: it keeps
        // following (the pair is not split quietly), and the run says so.
        private static void WarnLinkedImport(Bind bind, string scope, AxisTuning tuning)
        {
            if (bind == null || tuning == null || scope == DeviceScope || LinkOf(bind).Length == 0)
                return;
            string leaderName;
            string problem;
            if (LeaderOf(bind, out leaderName, out problem) == null)
                return;
            AxisTuning now;
            string[] parts = (scope ?? string.Empty).Split(':');
            if (scope == BaseScope)
                now = RelationLevel(bind);
            else if (parts[0] == "game" && parts.Length == 2)
                now = ResolveWithoutDetent(bind, parts[1], null).Tuning;
            else if (parts[0] == "plane" && parts.Length >= 3)
                now = ResolveWithoutDetent(bind, parts[1], string.Join(":", parts.Skip(2))).Tuning;
            else
                return;
            AxisTuning a = tuning.Clone();
            AxisTuning b = now.Clone();
            a.Inverted = false;
            b.Inverted = false;
            if (a.Format() != b.Format())
                JoyPro.Engine.EngineAxisDetents.Warnings.Add("Curve link: '" + RelationNameOf(bind) + "' follows the curve of '" + leaderName + "', and the import has another curve for it (" +
                    scope + "). It keeps following '" + leaderName + "' (its invert is its own); stop following to use the imported curve.");
        }

        internal static Relation RelationOfBind(Bind bind)
        {
            if (bind == null)
                return null;
            if (bind.Rl != null)
                return bind.Rl;
            if (InternalDataManagement.AllBinds != null)
            {
                foreach (KeyValuePair<string, Bind> entry in InternalDataManagement.AllBinds)
                {
                    Relation relation;
                    if (ReferenceEquals(entry.Value, bind) && InternalDataManagement.AllRelations.TryGetValue(entry.Key, out relation))
                        return relation;
                }
            }
            return null;
        }

        private static string RelationNameOf(Bind bind)
        {
            Relation relation = RelationOfBind(bind);
            return relation == null ? "?" : relation.NAME;
        }

        private static bool HasFlag(Bind bind, string key)
        {
            return bind != null && bind.TuningOverrides != null && bind.TuningOverrides.ContainsKey(key);
        }

        private static void SetFlag(Bind bind, string key, bool on)
        {
            if (on)
            {
                if (bind.TuningOverrides == null)
                    bind.TuningOverrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                bind.TuningOverrides[key] = "1";
            }
            else if (bind.TuningOverrides != null && bind.TuningOverrides.Remove(key) && bind.TuningOverrides.Count == 0)
            {
                bind.TuningOverrides = null;
            }
        }
    }
}
