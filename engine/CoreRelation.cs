using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;

namespace JoyPro
{
    [Serializable]
    public sealed class RelationItem
    {
        public string ID;
        public Dictionary<string, bool> AIRCRAFT;
        public DCSInput[] AllInputs;
        public string Game;
        public OtherGameInput[] OtherInputs;
        // DCS: the aircraft an import or a take-over put into the node from the user's own bind files (2.6.2; empty for
        // older nodes). The check "same id, different meaning" never proposes to take these out (EngineIdMeanings.Check).
        [OptionalField]
        public List<string> FromGameFiles;
        // The aircraft the load correction put into the node by the id alone, on or off (an aircraft new in the command
        // lists), that the user has not touched since: Expand places them by their function instead (EngineRelationExpand).
        // Null or empty for every other node; such a node is written exactly as before (ProfileFormatter).
        [OptionalField]
        public List<string> AutoAdded;

        public RelationItem()
        {
            ID = string.Empty;
            Game = "DCS";
            AIRCRAFT = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            AllInputs = new DCSInput[0];
            OtherInputs = new OtherGameInput[0];
        }

        public RelationItem(string id, string game, Relation relation)
            : this()
        {
            ID = id ?? string.Empty;
            Game = string.IsNullOrWhiteSpace(game) ? "DCS" : game;
        }

        public RelationItem(string id, string plane, string game)
            : this()
        {
            ID = id ?? string.Empty;
            Game = string.IsNullOrWhiteSpace(game) ? "DCS" : game;
            if (!string.IsNullOrWhiteSpace(plane))
                AIRCRAFT[plane] = true;
        }

        public RelationItem Copy()
        {
            RelationItem copy = new RelationItem();
            copy.ID = ID;
            copy.Game = Game;
            copy.AIRCRAFT = new Dictionary<string, bool>(AIRCRAFT ?? new Dictionary<string, bool>(), StringComparer.OrdinalIgnoreCase);
            copy.AllInputs = AllInputs == null ? new DCSInput[0] : AllInputs.Select(i => i == null ? null : i.Copy()).ToArray();
            copy.OtherInputs = OtherInputs == null ? new OtherGameInput[0] : OtherInputs.Select(i => i == null ? null : i.Copy()).ToArray();
            copy.FromGameFiles = FromGameFiles == null ? null : new List<string>(FromGameFiles);
            copy.AutoAdded = AutoAdded == null ? null : new List<string>(AutoAdded);
            return copy;
        }

        // The load correction's own entry for an aircraft (no choice of the user).
        internal void SetAutoAdded(string plane, bool activity)
        {
            SetAircraftActivity(plane, activity);
            if (AutoAdded == null)
                AutoAdded = new List<string>();
            AutoAdded.Add(plane);
        }

        // Takes the correction's entries of these aircraft out again; false = the node had none.
        internal bool DropAutoAdded(ICollection<string> planes)
        {
            List<string> drop = (AutoAdded ?? new List<string>()).Where(planes.Contains).ToList();
            foreach (string plane in drop)
                DeleteAircraftFromActivity(plane);
            return drop.Count > 0;
        }

        private void ForgetAutoAdded(string plane)
        {
            if (AutoAdded == null)
                return;
            AutoAdded.RemoveAll(p => string.Equals(p, plane, StringComparison.OrdinalIgnoreCase));
            if (AutoAdded.Count == 0)
                AutoAdded = null;
        }

        // An import or take-over put this aircraft in from the user's own bind files.
        public void NoteFromGameFiles(string plane)
        {
            if (string.IsNullOrWhiteSpace(plane))
                return;
            if (FromGameFiles == null)
                FromGameFiles = new List<string>();
            if (!FromGameFiles.Contains(plane.Trim(), StringComparer.OrdinalIgnoreCase))
                FromGameFiles.Add(plane.Trim());
        }

        public bool IsFromGameFiles(string plane)
        {
            return FromGameFiles != null && !string.IsNullOrWhiteSpace(plane) && FromGameFiles.Contains(plane.Trim(), StringComparer.OrdinalIgnoreCase);
        }

        public PlaneState GetStateAircraft(string plane)
        {
            if (AIRCRAFT == null)
                AIRCRAFT = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(plane))
                return PlaneState.ERROR;
            if (!AIRCRAFT.ContainsKey(plane))
                return PlaneState.NOT_EXISTENT;
            return AIRCRAFT[plane] ? PlaneState.ACTIVE : PlaneState.DISABLED;
        }

        public bool SetAircraftActivity(string plane, bool activity)
        {
            if (string.IsNullOrWhiteSpace(plane))
                return false;
            if (AIRCRAFT == null)
                AIRCRAFT = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            AIRCRAFT[plane] = activity;
            ForgetAutoAdded(plane);
            return true;
        }

        public void DeleteAircraftFromActivity(string plane)
        {
            if (string.IsNullOrWhiteSpace(plane) || AIRCRAFT == null)
                return;
            if (AIRCRAFT.ContainsKey(plane))
                AIRCRAFT.Remove(plane);
            ForgetAutoAdded(plane);
        }

        public List<string> GetActiveAircraftList()
        {
            if (AIRCRAFT == null || AIRCRAFT.Count == 0)
                return new List<string>();

            return AIRCRAFT
                .Where(kvp => kvp.Value && !string.IsNullOrWhiteSpace(kvp.Key))
                .Select(kvp => kvp.Key)
                .OrderBy(v => v)
                .ToList();
        }
    }

    [Serializable]
    public sealed class Relation
    {
        public string NAME;
        public List<RelationItem> NODES;
        public bool ISAXIS;
        public Bind bind;
        public List<string> Groups;
        public int? elCount = 0;
        // The function the user picked for the relation in the relation editor: a function catalog slot id, "none"
        // (no function: a button position whose aircraft each use it for their own function), or null = automatic
        // (EngineRelationPurpose).
        [OptionalField]
        public string Function;
        // Experimental (2.6.5, docs/multi-bind.md): more inputs that do the same as the main bind, each with its own
        // device, input, modifiers and axis tuning (Bind.Rl is this relation; relation.bind stays the main bind). Null or
        // empty for every relation without them; such a relation is written exactly as before (ProfileFormatter).
        [OptionalField]
        public List<Bind> ExtraBinds;

        public int ElementCount
        {
            get
            {
                if (elCount == null)
                    RecalculateElementCount();
                return elCount ?? 0;
            }
        }

        public Relation()
        {
            NAME = string.Empty;
            NODES = new List<RelationItem>();
            Groups = new List<string>();
        }

        public Relation Copy()
        {
            Relation relation = new Relation();
            relation.NAME = NAME;
            relation.ISAXIS = ISAXIS;
            relation.Groups = Groups == null ? new List<string>() : new List<string>(Groups);
            relation.Function = Function;
            relation.NODES = NODES == null
                ? new List<RelationItem>()
                : NODES.Where(n => n != null).Select(n => n.Copy()).ToList();
            if (bind != null)
                relation.bind = bind.Copy(relation);
            if (ExtraBinds != null && ExtraBinds.Count > 0)
                relation.ExtraBinds = ExtraBinds.Where(b => b != null).Select(b => b.CopyAsExtra(relation)).ToList();
            relation.RecalculateElementCount();
            return relation;
        }

        public void RecalculateElementCount()
        {
            if (NODES == null)
            {
                elCount = 0;
                return;
            }

            int count = 0;
            for (int i = 0; i < NODES.Count; i++)
            {
                RelationItem node = NODES[i];
                if (node == null || node.AIRCRAFT == null)
                    continue;
                count += node.AIRCRAFT.Values.Count(active => active);
            }
            elCount = count;
        }

        public bool AddNode(RelationItem item)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.ID))
                return false;
            IncludeRelationItem(item);
            RecalculateElementCount();
            return true;
        }

        public bool AddNode(string id, string game, bool axis, string plane = "", bool relWinAdd = false)
        {
            if (string.IsNullOrWhiteSpace(id))
                return false;

            string normalizedGame = string.IsNullOrWhiteSpace(game) ? "DCS" : game;
            if (NODES == null)
                NODES = new List<RelationItem>();
            if (Groups == null)
                Groups = new List<string>();

            if (NODES.Count == 0)
            {
                ISAXIS = axis;
            }
            else if (ISAXIS != axis)
            {
                return false;
            }

            RelationItem existing = NODES.FirstOrDefault(
                node => node != null &&
                        string.Equals(node.ID, id, StringComparison.Ordinal) &&
                        string.Equals(EmptyToDcs(node.Game), normalizedGame, StringComparison.OrdinalIgnoreCase));

            if (existing == null)
            {
                existing = new RelationItem(id, normalizedGame, this);
                NODES.Add(existing);
            }

            if (!string.IsNullOrWhiteSpace(plane))
            {
                existing.SetAircraftActivity(plane.Trim(), true);
            }

            // An old id of a game split into versions (MSFS, XPlane) becomes one node per version.
            if (JoyPro.Engine.Games.LegacyGameIds.IsLegacy(normalizedGame))
                JoyPro.Engine.Games.LegacyGameIds.MigrateRelation(this);
            RecalculateElementCount();
            return true;
        }

        public void IncludeRelationItem(RelationItem item)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.ID))
                return;

            if (NODES == null)
                NODES = new List<RelationItem>();
            if (item.AIRCRAFT == null)
                item.AIRCRAFT = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

            RelationItem existing = NODES.FirstOrDefault(
                node => node != null &&
                        string.Equals(node.ID, item.ID, StringComparison.Ordinal) &&
                        string.Equals(EmptyToDcs(node.Game), EmptyToDcs(item.Game), StringComparison.OrdinalIgnoreCase));

            if (existing == null)
            {
                NODES.Add(item);
                if (JoyPro.Engine.Games.LegacyGameIds.IsLegacy(item.Game))
                    JoyPro.Engine.Games.LegacyGameIds.MigrateRelation(this);
                RecalculateElementCount();
                return;
            }

            foreach (KeyValuePair<string, bool> plane in item.AIRCRAFT)
            {
                if (string.IsNullOrWhiteSpace(plane.Key))
                    continue;
                if (plane.Value)
                    existing.SetAircraftActivity(plane.Key, true);
            }
            foreach (string plane in item.FromGameFiles ?? new List<string>())
                existing.NoteFromGameFiles(plane);

            RecalculateElementCount();
        }

        private static string EmptyToDcs(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? "DCS" : value;
        }
    }

    [Serializable]
    public sealed class Bind
    {
        public Relation Rl;
        public string Joystick;
        public string JAxis;
        public string JButton;
        public string Reformer_depr;
        public bool? Inverted;
        public bool? Slider;
        public double Deadzone;
        public List<double> Curvature;
        public double SaturationX;
        public double SaturationY;
        public List<string> AllReformers;
        public string AdditionalImportInfo;
        public string AliasJoystick;
        public string JoyBackup = string.Empty;
        public bool doubleTap = false;
        // Axis tuning per scope ("game:IL2Korea", "plane:DCS:F-16C_50", "family:il2") as AxisTuning.Format strings;
        // the fields above are the base every scope without its own tuning inherits (see Engine.Axis.BindTuning).
        [OptionalField]
        public Dictionary<string, string> TuningOverrides;

        public static readonly bool Inverted_Default = false;
        public static readonly bool Slider_Default = false;
        public static readonly List<double> Curvature_Default = new List<double> { 0.0 };
        public static readonly double SaturationX_Default = 1.0;
        public static readonly double SaturationY_Default = 1.0;
        public static readonly double Deadzone_Default = 0.0;

        public Bind()
        {
            Joystick = string.Empty;
            JAxis = string.Empty;
            JButton = string.Empty;
            Reformer_depr = string.Empty;
            Inverted = Inverted_Default;
            Slider = Slider_Default;
            Deadzone = Deadzone_Default;
            Curvature = new List<double>(Curvature_Default);
            SaturationX = SaturationX_Default;
            SaturationY = SaturationY_Default;
            AllReformers = new List<string>();
            AdditionalImportInfo = string.Empty;
            AliasJoystick = string.Empty;
        }

        public Bind(Relation relation)
            : this()
        {
            Rl = relation;
            if (relation != null)
                relation.bind = this;
        }

        public Bind Copy(Relation relation)
        {
            Bind bind = new Bind(relation);
            bind.Joystick = Joystick ?? string.Empty;
            bind.JoyBackup = bind.Joystick;
            bind.JAxis = JAxis ?? string.Empty;
            bind.JButton = JButton ?? string.Empty;
            bind.Reformer_depr = Reformer_depr ?? string.Empty;
            bind.Inverted = Inverted;
            bind.Slider = Slider;
            bind.Deadzone = Deadzone;
            bind.Curvature = Curvature == null || Curvature.Count == 0
                ? new List<double> { 0.0 }
                : new List<double>(Curvature);
            bind.SaturationX = SaturationX;
            bind.SaturationY = SaturationY;
            bind.AllReformers = AllReformers == null ? new List<string>() : new List<string>(AllReformers);
            bind.AdditionalImportInfo = AdditionalImportInfo ?? string.Empty;
            bind.AliasJoystick = AliasJoystick ?? string.Empty;
            bind.doubleTap = doubleTap;
            bind.TuningOverrides = TuningOverrides == null ? null : new Dictionary<string, string>(TuningOverrides, StringComparer.OrdinalIgnoreCase);
            return bind;
        }

        // A copy that is one of the relation's extra binds (Relation.ExtraBinds): relation.bind stays as it is.
        public Bind CopyAsExtra(Relation relation)
        {
            Bind main = relation == null ? null : relation.bind;
            Bind copy = Copy(relation);
            if (relation != null)
                relation.bind = main;
            return copy;
        }

        public bool ReformerInBind(string reformerName)
        {
            if (string.IsNullOrWhiteSpace(reformerName) || AllReformers == null)
                return false;

            for (int i = 0; i < AllReformers.Count; i++)
            {
                string reformer = AllReformers[i];
                if (string.IsNullOrWhiteSpace(reformer))
                    continue;

                string[] parts = reformer.Split('§');
                if (parts.Length > 0 && string.Equals(parts[0], reformerName, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }
    }
}
