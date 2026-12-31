using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace JoyPro
{
    [Serializable]
    public sealed class Pr0file
    {
        public Dictionary<string, Relation> Relations;
        public Dictionary<string, Bind> Binds;
        public string LastSelectedDCSInstance;
        public Dictionary<string, string> JoystickAliases;
        public Dictionary<string, string> JoystickFileImages;
        public string JoystickLayoutExport;
        public Dictionary<string, Dictionary<string, string>> PlaneAliases;
        public Dictionary<string, string> JoysticksPGuids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public List<KeyValuePair<string, string>> modifierNameChanges = new List<KeyValuePair<string, string>>();
        public Dictionary<string, ForceFeedbackS> JoystickFFB = new Dictionary<string, ForceFeedbackS>(StringComparer.OrdinalIgnoreCase);
        [OptionalField]
        public string DatabaseFingerprint;
        // Force feedback settings per "<device>|<scope>" (Engine.Axis.FfbSettings).
        [OptionalField]
        public Dictionary<string, string> FfbOverrides;
        // Virtual joystick mode (engine vjoy, docs/virtual-joystick.md): games in virtual mode and the vJoy mapping table, as JSON.
        [OptionalField]
        public string VirtualJoystick;

        // Detent calibration per device axis ("<device>|<axis>" -> Engine.Axis.DetentCalibration.Format()), see
        // docs/axis-curves.md "Detent mode".
        [OptionalField]
        public Dictionary<string, string> AxisCalibrations;

        // The device axis curve per device axis ("<device>|<axis>" -> Engine.Axis.AxisTuning.Format(), dead zone,
        // saturations and curve only): the layer under every relation curve on that axis, see docs/axis-curves.md
        // "Four layers".
        [OptionalField]
        public Dictionary<string, string> DeviceAxisCurves;

        // "Lay out with AI" (docs/layout-with-ai.md): the preferences the user described, as JSON (JoyPro.Setup.LayoutPreference).
        [OptionalField]
        public string LayoutPreferences;

        // The Setup wizard's head-tracking answer for this profile (docs/setup-wizard.md#head-tracking): "yes" (head
        // tracking, face tracking, Tobii or VR, or planned: no look-around buttons, only the recenter; Auto Group and the
        // suggestions make no look / snap-view relations in those sims), "no", or null (not asked).
        [OptionalField]
        public string HeadTracking;

        // Actions the user keeps on in several relations on purpose ("Keep both", engine relations duplicates):
        // "game|id|plane|relation<TAB>relation", the check does not warn about them while exactly these relations have it.
        [OptionalField]
        public List<string> KeptDuplicates;

        // Binds an "Only add" export did not write because the game uses their input for another function, one JSON
        // object per line (ExportSkipMarks); they clear at the next export that writes the bind or finds the input free.
        [OptionalField]
        public List<string> ExportSkipMarks;

        // Games this profile imported from or exported to (EngineSync hooks): the GUI asks "Import first?" before the
        // first export to any other game (engine profile game-state).
        [OptionalField]
        public List<string> SyncedGames;

        // Suggestions the user dismissed ("Never") for a relation, "relation<TAB>game<TAB>id<TAB>plane": they are not
        // proposed again (engine relations suggest, Auto Group). Before 2.5.0 a dismissed suggestion was an action of
        // the relation with no aircraft ticked; such actions move here when the profile is opened (EngineDismissedSuggestions).
        [OptionalField]
        public List<string> DismissedSuggestions;

        // Voice commands for VoiceAttack (2.8, EngineVoice): one JSON object per line; null when there are none.
        [OptionalField]
        public List<string> VoiceCommands;

        // The aircraft of the command lists when DatabaseFingerprint was stamped, "game<TAB>aircraft" (2.6.2): the load
        // correction's "Auto Add DB Items" switches an aircraft on only when it is new since then (a module added to
        // the lists), never one that was there and simply not chosen (docs/relation-builder.md "Load correction").
        // Null (every profile before 2.6.2): recorded at the next correction, nothing is switched on that time.
        [OptionalField]
        public List<string> DatabasePlanes;

        // Versions of the profile history whose aircraft the old auto-add switched on and that the user looked at
        // ("Keep them" or a repair applied), by the version's content hash (EngineAutoAddRepair): not offered again.
        [OptionalField]
        public List<string> ReviewedAutoAdds;

        // (2.7.7) The grip on a grip-taking base per aircraft or game (EngineAircraftGrips, docs/device-reference.md "A
        // grip per aircraft"): "<device>@<aircraft>" -> grip id, "<device>@*" -> the grip for every aircraft (do not ask
        // again). Null (every older profile): the base's one grip for every aircraft, as before.
        [OptionalField]
        public Dictionary<string, string> AircraftGrips;

        // (2.7.7) The grip-taking bases whose owner swaps grips between aircraft ("I swap grips on this base between
        // aircraft", unticked by default): only for them the grip is asked per aircraft (EngineAircraftGrips.SwapsGrips).
        // A base with a grip of its own for some aircraft is one of them. Null (every older profile, none ticked).
        [OptionalField]
        public List<string> GripSwapBases;

        // (2.8.0) What the user chose for keys and mouse buttons the game already uses for another function, one JSON
        // object per line (GameKeyChoices): keep the game's, replace it, or move the game's function to another key.
        [OptionalField]
        public List<string> GameKeyChoices;

        public Pr0file()
        {
            Relations = new Dictionary<string, Relation>(StringComparer.OrdinalIgnoreCase);
            Binds = new Dictionary<string, Bind>(StringComparer.OrdinalIgnoreCase);
            LastSelectedDCSInstance = string.Empty;
            JoystickAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            JoystickFileImages = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            JoystickLayoutExport = string.Empty;
            PlaneAliases = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            DatabaseFingerprint = string.Empty;
        }
    }

    [Serializable]
    public sealed class MetaSave
    {
        public string lastOpenedLocation = string.Empty;
    }
}
