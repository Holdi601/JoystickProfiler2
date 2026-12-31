using System;
using System.Collections.Generic;
using System.Linq;
using JoyPro.Engine.Axis;

namespace JoyPro.Engine.Games
{
    // One bindable action of a game, as stored in DB\<Folder>\actions.tsv.
    internal sealed class GameAction
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public bool IsAxis { get; set; }
        public string Category { get; set; }
        // Optional fifth column: the game's own id of the action where the file stores numbers instead of names
        // (Nuclear Option: the Rewired action id; pole rows carry the id of their axis action).
        public string NativeId { get; set; }
        // Optional sixth column: the aircraft keys the action exists for ('|'-separated; empty = every aircraft). MSFS:
        // actions of an add-on aircraft (its own presets, or found only in the profiles of some aircraft).
        public List<string> Aircraft { get; set; }

        public GameAction()
        {
            Id = string.Empty;
            Title = string.Empty;
            Category = string.Empty;
            NativeId = string.Empty;
            Aircraft = new List<string>();
        }
    }

    internal sealed class GameCatalog
    {
        private readonly Dictionary<string, GameAction> byId = new Dictionary<string, GameAction>(StringComparer.OrdinalIgnoreCase);

        public string GameId { get; set; }
        public string SourcePath { get; set; }
        public List<GameAction> Actions { get; private set; }

        public GameCatalog()
        {
            GameId = string.Empty;
            SourcePath = string.Empty;
            Actions = new List<GameAction>();
        }

        public void Add(GameAction action)
        {
            if (action == null || string.IsNullOrWhiteSpace(action.Id) || byId.ContainsKey(action.Id))
                return;
            Actions.Add(action);
            byId[action.Id] = action;
        }

        public GameAction Find(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
                return null;
            GameAction action;
            return byId.TryGetValue(id.Trim(), out action) ? action : null;
        }

        public bool Contains(string id)
        {
            return Find(id) != null;
        }
    }

    // A binding in JoyPro terms: JoyPro device string, JoyPro input token and modifiers.
    internal sealed class GameInputBinding
    {
        public string ActionId { get; set; }
        public string Device { get; set; }
        public string Input { get; set; }
        public bool IsAxis { get; set; }
        public List<string> Reformers { get; set; }
        public bool Inverted { get; set; }
        public double Deadzone { get; set; }
        public double SaturationX { get; set; }
        public double SaturationY { get; set; }
        public List<double> Curvature { get; set; }
        public string RelationName { get; set; }
        public string Title { get; set; }
        // Export: the axis tuning the game uses for this bind (resolved from the relation's scopes, in the game's
        // model). Import: the game's own response settings for the bind, if the game has any (stored for the game,
        // not as the bind's base).
        public AxisTuning Tuning { get; set; }
        // Import: keep Tuning as the game's tuning even when it holds no dead zone or curve (a one-sided throttle the
        // game reads from a game-wide range setting would otherwise be dropped as "neutral").
        public bool KeepTuning { get; set; }
        // MSFS 2024 per-aircraft binds (the sim's own profiles per device and aircraft). Export: null = every aircraft,
        // else the aircraft keys the relation is limited to. Import: null = not known per aircraft, empty = found in every
        // profile of its device and category (all aircraft), else the aircraft of the profiles it was found in.
        public List<string> Aircraft { get; set; }
        // Import: limit the relation to Aircraft right away (BMS keys: one key per function and aircraft, so the same
        // function with another key in another aircraft must stay two relations for one aircraft each).
        public bool KeepAircraft { get; set; }

        public GameInputBinding()
        {
            ActionId = string.Empty;
            Device = string.Empty;
            Input = string.Empty;
            Reformers = new List<string>();
            SaturationX = 1.0;
            SaturationY = 1.0;
            Curvature = new List<double> { 0.0 };
            RelationName = string.Empty;
            Title = string.Empty;
        }

        public bool IsKeyboard
        {
            get { return DeviceKinds.IsKeyboard(Device); }
        }

        public bool IsMouse
        {
            get { return DeviceKinds.IsMouse(Device); }
        }

        // A keyboard key or a mouse input: exported and imported only when the user switched the game's keyboard on.
        public bool IsKeyOrMouse
        {
            get { return IsKeyboard || IsMouse; }
        }

        public string Describe()
        {
            string modifiers = Reformers == null || Reformers.Count == 0
                ? string.Empty
                : " + " + string.Join(" + ", Reformers.Select(DescribeReformer));
            return ActionId + " <- " + Device + " " + Input + modifiers;
        }

        private static string DescribeReformer(string reformer)
        {
            string[] parts = (reformer ?? string.Empty).Split('§');
            return parts.Length >= 3 ? parts[1] + " " + parts[2] : reformer;
        }
    }

    // How far an integration supports a feature (IGameIntegration.KeyboardBinds, ModifierBinds).
    internal enum GameFeature
    {
        No,
        Partial,
        Yes
    }

    internal enum GameExportMode
    {
        Clean,
        Add,
        Merge,
        MergeOverwrite
    }

    internal class GameIoResult
    {
        public string Game { get; set; }
        public string Action { get; set; }
        public string ConfigPath { get; set; }
        public string Mode { get; set; }
        public bool DryRun { get; set; }
        public int BindingsRead { get; set; }
        public int BindingsWritten { get; set; }
        public int BindingsSkipped { get; set; }
        public int RelationsImported { get; set; }
        public int NodesAddedToExisting { get; set; }
        public int ConflictsKept { get; set; }
        // "Only add": binds not written because the game uses their input for another function (ExportSkippedBinds.cs);
        // the export command marks them in the profile.
        public List<ExportSkippedBind> SkippedTakenInputs { get; private set; } = new List<ExportSkippedBind>();
        public List<string> FilesWritten { get; private set; }
        public List<string> Steps { get; private set; }
        public List<string> Warnings { get; private set; }
        public List<string> Errors { get; private set; }
        // Games that write into the user's own profiles (MSFS 2024): per device and category which profile was
        // updated, or why not.
        public List<GameProfileUpdate> ProfileUpdates { get; private set; }
        // MSFS 2024 import: binds the sim has only in the profiles of some aircraft, imported for all aircraft (the
        // user splits; docs/games/msfs.md "Per-aircraft binds"). LimitToProfileAircraft (--limit-to-profile-aircraft)
        // limits them to those aircraft right away.
        public List<GameAircraftOnlyBind> OnlyInAircraft { get; private set; }
        public bool LimitToProfileAircraft { get; set; }

        public GameIoResult()
        {
            ProfileUpdates = new List<GameProfileUpdate>();
            OnlyInAircraft = new List<GameAircraftOnlyBind>();
            Game = string.Empty;
            Action = string.Empty;
            ConfigPath = string.Empty;
            Mode = string.Empty;
            FilesWritten = new List<string>();
            Steps = new List<string>();
            Warnings = new List<string>();
            Errors = new List<string>();
        }
    }

    internal sealed class GameProfileUpdate
    {
        public string Device { get; set; }
        public string Category { get; set; }
        // The profile's name as the game shows it ("" when none was written).
        public string Profile { get; set; }
        // updated, unchanged, dry-run, import-file (not written into the profile; the import file has the binds).
        public string Status { get; set; }
        public string Reason { get; set; }
        public int Binds { get; set; }
        // "<relation> (<action>) (<category>) - <reason>" of every bind that did not land.
        public List<string> NotWritten { get; set; }
        // MSFS 2024: the aircraft the profile is used by, as the user knows them ("" when not known).
        public string Aircraft { get; set; }

        public GameProfileUpdate()
        {
            Device = Category = Profile = Status = Reason = Aircraft = string.Empty;
            NotWritten = new List<string>();
        }
    }

    // A bind found only in the sim's profiles of some aircraft (import result), with the command that limits it.
    internal sealed class GameAircraftOnlyBind
    {
        public string Relation { get; set; }
        public string Game { get; set; }
        public string ActionId { get; set; }
        public string Device { get; set; }
        public string Input { get; set; }
        public List<string> Aircraft { get; set; }
        // The aircraft as the user knows them (catalog titles, the key otherwise).
        public string AircraftText { get; set; }
        public string LimitCommand { get; set; }
    }

    internal sealed class GameScanResult : GameIoResult
    {
        public List<GameInputBinding> Bindings { get; private set; }

        public GameScanResult()
        {
            Bindings = new List<GameInputBinding>();
        }
    }

    // Games whose Write also takes mouse binds (GameInputBinding.IsMouse, MOUSE_* tokens). For every other game the export
    // leaves them out and says so. A game with its own key list (IGameKeyList) writes them too.
    internal interface IGameMouseBinds
    {
    }

    internal sealed class GameExportRequest
    {
        public string ConfigPath { get; set; }
        public GameExportMode Mode { get; set; }
        public bool DryRun { get; set; }
        // --include-keyboard: keyboard binds reach Write only when the user asked for them.
        public bool IncludeKeyboard { get; set; }
        // --replace-game-keys: a key of the profile the game uses for another function (same context) is taken from that
        // function. Off: the profile's key is not written and listed (GameIoResult.SkippedTakenInputs).
        public bool ReplaceGameKeys { get; set; }
        // What the check decided for the profile's keys (GameKeyCheck). Set by RunExport; see TakesKey.
        public GameKeyPlan KeyPlan { get; set; }
        // The press as the game tells it apart (IGameKeyRules.GamePress); null = as it is.
        public Func<GameKeyPress, GameKeyPress> GamePress { get; set; }
        // The game's keys the user chose to replace or move (GameKeyInputs.Token), and the keys JoyPro itself wrote before.
        // Set by RunExport; see ReleasesKey.
        public HashSet<string> ReplacedKeys { get; private set; }
        public Func<string, string, IEnumerable<string>, bool> WroteKey { get; set; }
        // --nuke-untouched-devices: devices without binds in the export lose their binds too (see ExclusiveFlightSim).
        public bool NukeUnusedDevices { get; set; }
        // The profile has no binds for the game but settings (engine ffb set ... --game G): only those are written,
        // no bind is touched (set by games whose IGameSettingsExport.WriteSettings runs Write in this mode).
        public bool SettingsOnly { get; set; }
        public GameCatalog Catalog { get; set; }
        public GameDeviceDirectory Devices { get; set; }
        public List<GameInputBinding> Bindings { get; set; }

        public GameExportRequest()
        {
            ConfigPath = string.Empty;
            Mode = GameExportMode.MergeOverwrite;
            Bindings = new List<GameInputBinding>();
            ReplacedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        // For the writers of IGameKeyRules: whether this bind takes its key from that function of the game.
        public bool TakesKey(GameInputBinding want, string gameAction, string aircraft)
        {
            if (!IncludeKeyboard || Mode == GameExportMode.Add)
                return false;
            GameKeyPress press = GameKeyCheck.PressOf(want.Device, want.Input, want.Reformers);
            GameKeyConflict known = KeyPlan == null || press == null ? null : KeyPlan.Conflicts.FirstOrDefault(c =>
                string.Equals(c.ActionId, want.ActionId, StringComparison.OrdinalIgnoreCase) && string.Equals(c.GameActionId, gameAction, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(c.Press, press.Token, StringComparison.OrdinalIgnoreCase) && GameKeyCheck.SameAircraft(c.Aircraft, aircraft));
            return known != null ? known.Effect != GameKeyAnswer.Keep : ReplaceGameKeys;
        }

        // The profile has this function on other keys only, so this one becomes free with the export (when it was JoyPro's
        // or the function has one key only).
        public bool KeyMoves(string actionId, GameKeyPress press, string aircraft, ICollection<object> leftOut = null)
        {
            if (Mode == GameExportMode.Add || press == null)
                return false;
            Func<GameKeyPress, string> token = p => (GamePress == null ? p : GamePress(p)).Token;
            string old = token(press);
            bool any = false;
            foreach (GameInputBinding bind in Bindings.Where(b => b.IsKeyOrMouse && string.Equals(b.ActionId, actionId, StringComparison.OrdinalIgnoreCase)))
            {
                GameKeyPress own = GameKeyCheck.PressOf(bind.Device, bind.Input, bind.Reformers);
                ICollection<object> kept = leftOut ?? (KeyPlan == null ? null : KeyPlan.LeftOut);
                if (own == null || (kept != null && kept.Contains(bind)) || (bind.Aircraft != null && bind.Aircraft.Count > 0 && !bind.Aircraft.Any(a => GameKeyCheck.SameAircraft(a, aircraft))))
                    continue;
                if (string.Equals(token(own), old, StringComparison.OrdinalIgnoreCase))
                    return false;
                any = true;
            }
            return any;
        }

        // A key JoyPro itself wrote (or took over with an import): free when the profile has the function on another key or on
        // no key any more (a profile without any key for the game leaves them all alone, see ReleasesKey).
        public bool OwnKeyLeaves(string actionId, GameKeyPress press, string aircraft, ICollection<object> leftOut = null)
        {
            return KeyMoves(actionId, press, aircraft, leftOut) ||
                   Mode != GameExportMode.Add && press != null && Bindings.Any(b => b.IsKeyOrMouse) && !Bindings.Any(b => b.IsKeyOrMouse && string.Equals(b.ActionId, actionId, StringComparison.OrdinalIgnoreCase));
        }

        // The one rule for the game's keys and mouse buttons (docs/keyboard-and-mouse.md): an entry of the game goes when
        // the user chose to take that key from it (conflict: the writer sees another function of the same context on a key
        // of the profile), or when JoyPro wrote it for an action the profile has on another key now ("my profile wins";
        // clean: also for an action the profile does not have any more). Every other key of the user stays, in every mode, and
        // a profile without any key for the game leaves them all alone (JoyPro's mark can come from another profile).
        // (Not asked for the profile's own entries.)
        public bool ReleasesKey(string actionId, string device, string input, IEnumerable<string> reformers, bool conflict)
        {
            if (!IncludeKeyboard || Mode == GameExportMode.Add)
                return false;
            if (conflict)
            {
                if (ReplaceGameKeys)
                    return true;
                GameKeyPress press = GameKeyCheck.PressOf(device, input, reformers);
                if (press != null && ReplacedKeys.Contains(press.Token))
                    return true;
                // (else a key JoyPro wrote itself: the profile's own functions swap their keys)
            }
            return WroteKey != null && Bindings.Any(b => b.IsKeyOrMouse) && WroteKey(actionId, input, reformers) &&
                   (Mode == GameExportMode.Clean || Mode == GameExportMode.MergeOverwrite && Bindings.Any(b => b.IsKeyOrMouse && string.Equals(b.ActionId, actionId, StringComparison.OrdinalIgnoreCase)));
        }
    }

    // Games that tell keys apart in their own way. Their writers see more than one list of keys can show (a file per
    // aircraft, places per function), so they leave a bind out themselves and list it (GameKeyInputs.Skipped); what they may
    // take is the check's answer all the same (GameExportRequest.TakesKey, KeyMoves).
    internal interface IGameKeyRules
    {
        // The press as the game keeps it (BMS and X-Plane: the left and the right Shift are one). May return the same object.
        GameKeyPress GamePress(GameKeyPress press);
        // Whether an action of the profile and this use of the same key get in each other's way.
        bool KeysMeet(GameCatalog catalog, string actionId, GameKeyUse use);
        // A function has one key only: a new one always frees the old one.
        bool OneKeyPerFunction { get; }
    }

    // Games whose Read can leave the keyboard and the mouse out altogether, with every note about them: what somebody who
    // uses only controllers sees and gets is then as if JoyPro knew no keys of the game.
    internal interface IGameKeySwitch
    {
        bool LeaveKeysOut { get; set; }
    }

    // Games whose Read leaves the plain key binds out: they come from here for an import with keys, the watcher and the
    // check of the profile's keys.
    internal interface IGameKeyReader
    {
        IEnumerable<GameInputBinding> ReadKeyBinds(string configPath, GameCatalog catalog, List<string> warnings);
    }

    // Games where a key can mean different things in different parts of the game (plane, helicopter ...): the part an
    // action belongs to, "" = everywhere. Two functions in different parts never fight over a key.
    internal interface IGameKeyContext
    {
        string KeyContext(string actionId);
    }

    // For games with fixed gamepad layouts JoyPro knows (XInput-only games in virtual Xbox mode): action id -> the Unreal
    // gamepad key (Gamepad_LeftX ...) the game uses for it in the layout the user picked; the planner pins the physical
    // input of that action to this control (EngineVJoy.GamepadLayout).
    internal interface IGameGamepadLayout
    {
        Dictionary<string, string> GamepadLayout(GameCatalog catalog, List<string> warnings);
    }

    // For games that store gamepad binds (XInput-only games in virtual Xbox mode, docs/virtual-joystick.md): in that mode
    // the export's bindings come on device EngineVJoy.XboxDeviceName with XB_* inputs (XboxControls), and Write stores them
    // as the game's gamepad binds.
    internal interface IGameGamepadBinds
    {
    }

    // Pad controls a game wants pressed together for one action (ACE COMBAT 8: flares = L3 + R3). On the virtual Xbox pad
    // JoyPro makes such a chord a macro (steps pressed together) fed by the user's relation of the first function found
    // (function map ids, "function:direction" allowed). Confirmed = false: what the game does is not checked in game yet.
    internal sealed class PadChord
    {
        public string Name { get; set; }
        public string[] Functions { get; set; }
        public string[] Controls { get; set; }
        public int HoldMs { get; set; }
        public bool Confirmed { get; set; }
        // PadHolds: the words of a relation name that ask for it (a regular expression, e.g. "high.?g").
        public string NamePattern { get; set; }
        // Actions ("game:id") whose relation's button feeds it (PadHolds: the user's "Cobra button" in DCS; both: the pad
        // game's own action of it, e.g. AceCombat8:Pad_Flares), before the function map's Functions.
        public string[] NodeIds { get; set; }
    }

    // Pad games with chords (PadChord) or a D-pad that gives menu commands (ACE COMBAT: the D-pad orders the wingmen, like
    // a crew menu): DPadFunctions are the function map ids of the user's relations that feed the D-pad (a comm switch or
    // an AI-menu hat), best first. Used by the Xbox pad's auto setup (EngineVJoy.PadAutoSetup).
    // PadHolds: controls a button holds fully while pressed (ACE COMBAT High-G turn: both triggers), made from a relation
    // the user names after it (PadChord.Name words, e.g. "High-G") and otherwise offered (pad-check, a note).
    // PadInvertDefault: whether a pad axis action is reversed by default for a HOTAS (null: not known, not reversed):
    // what the game's own default setting needs, never DCS's invert. A tuning of the game's own scope decides instead.
    internal interface IGamePadConventions
    {
        IReadOnlyList<PadChord> PadChords { get; }
        IReadOnlyList<string> DPadFunctions { get; }
        IReadOnlyList<PadChord> PadHolds { get; }
        bool? PadInvertDefault(string action);
        // The game's must-have actions on the pad, as { check name, action id } (pitch, roll, gun, missile, target
        // switch): engine vjoy pad-check reports each one the profile does not reach.
        IReadOnlyList<string[]> PadEssentials { get; }
        // The camera look actions on a pad stick (ACE COMBAT 8: Pad_CameraYaw, Pad_CameraPitch on the right stick): with
        // no axis of the profile on them, the pad's auto setup puts them on a free hat of the user's ("Hat to axes").
        // Empty: the game's stick is no look camera that a hat may stand in for.
        IReadOnlyList<string> PadLookActions { get; }
    }

    // For "one-device" games (docs/games/one-device-games.md): games that read only one joystick, or no joystick at all
    // but Xbox pads (XInput). engine vjoy status and the GUI suggest the virtual mode for them, and an export in native
    // mode warns when the binds use more joysticks than the game reads.
    internal interface IGameDeviceLimit
    {
        // Joysticks (DirectInput) the game reads at once; 0 = none (keyboard/mouse and XInput pads only).
        int MaxJoysticks { get; }
        // The virtual mode JoyPro suggests: "virtual" (one vJoy device) or "xbox" (the virtual Xbox 360 pad).
        string SuggestedMode { get; }
        // Why, in one sentence for the user.
        string DeviceLimitNote { get; }
        // vJoy axes the game must not see ("rx", "ry": Battlefield takes a joystick with Rx/Ry for an Xbox pad); in
        // virtual mode JoyPro gives no input these axes and configure-vjoy leaves them out. Empty when none.
        IReadOnlyList<string> AvoidVJoyAxes { get; }
    }

    // For games with several named profiles per device in one place (MSFS): the name picked with --game-profile.
    internal interface IGameProfileSelection
    {
        string SelectedProfile { get; set; }
    }

    // For games with a list of installed aircraft (MSFS: DB\MSFS\aircraft.tsv) whose controls are not stored per
    // aircraft by JoyPro's export: a node can still be limited to some aircraft (AIRCRAFT keys other than the game id).
    // The export writes the nodes for all aircraft (no AIRCRAFT entry or the game id active) and, when the user picks
    // one with --aircraft, also the nodes limited to that aircraft; the other limited nodes are skipped with a warning.
    // MSFS 2024 export: write into the user's own active profiles (--user-profiles, default on) and import files for
    // every device (--import-files; else only where the direct write could not update).
    internal interface IGameUserProfileWrite
    {
        bool WriteUserProfiles { get; set; }
        bool AlwaysWriteImportFiles { get; set; }
    }

    internal interface IGameAircraftScope
    {
        string ExportAircraft { get; set; }
        // The aircraft keys JoyPro knows (empty when the list was never refreshed).
        IReadOnlyList<string> AircraftKeys();
        // Why limited relations cannot be exported per aircraft, for the export's warnings.
        string PerAircraftNote { get; }
        // The export writes relations limited to aircraft per aircraft itself (GameInputBinding.Aircraft; MSFS 2024's
        // direct write into the sim's own profiles), so they are not skipped before.
        bool WritesLimitedPerAircraft { get; }
        // Export takes --aircraft <key> (the GUI's "Export Aircraft" field). Falcon BMS: false, every relation goes into
        // the aircraft it is for by itself.
        bool HasExportAircraftOption { get; }
    }

    // For games with a generic process name (Cliffs of Dover's "Launcher" is also Falcon BMS's): a running process with
    // the name only counts as the game when its exe is the game's own (GameProcessGuard).
    internal interface IGameProcessFilter
    {
        bool IsGameProcess(string exePath);
    }

    // For games whose import reads more than the export writes (MSFS: the user's own profiles of Steam and the Microsoft
    // Store beside JoyPro's preset package). Set by import and scan only.
    internal interface IGameImportReading
    {
        bool ImportReading { get; set; }
    }

    // For games that keep the binds of every device they ever saw (MSFS): import takes only the connected devices
    // unless this is set (--include-disconnected).
    internal interface IGameDisconnectedDevices
    {
        bool IncludeDisconnectedDevices { get; set; }
    }

    // For games that run untouched devices on a default preset they ship (MSFS): import takes such a preset only when
    // the game's own records say it is used, unless this is set (--include-sim-defaults).
    internal interface IGameSimDefaults
    {
        bool IncludeUnknownSimDefaults { get; set; }
    }

    // For games where one action holds a list of inputs: records which inputs JoyPro owns, so an
    // overwrite export can replace JoyPro's own inputs without touching inputs the user added in the game.
    internal interface IGameOwnershipTracking
    {
        void RecordImport(string configPath, List<GameInputBinding> applied, GameDeviceDirectory devices, GameIoResult result);
    }

    // For games whose config file also holds game-wide control settings (FfbSettings model of the game, device "*"):
    // import reads them into the profile, and an export writes them even when the profile has no binds for the game.
    internal interface IGameSettingsFile
    {
        // The game-wide settings the file sets, in the FfbModel's units.
        Dictionary<string, double> ReadSettings(string configPath, List<string> warnings);
        // Writes only the game-wide settings (no binds to export).
        GameIoResult WriteSettings(GameExportRequest request);
    }

    // For the game config watcher (engine sync): the game-wide settings (device "*") the config holds now, in the
    // FfbModel's units, without importing them (games that implement IGameSettingsFile use ReadSettings instead).
    internal interface IGameSettingsReader
    {
        Dictionary<string, double> ReadGameSettings(string configPath, List<string> warnings);
    }

    // For the game config watcher, beside IGameSettingsReader: games whose game-wide settings belong to another FfbModel
    // than their GameId (VTOL VR native: VTOLVR) or live in files other than the config path (watched with it).
    internal interface IGameSettingsSource
    {
        // The game of the settings' FfbModel and ffb scope (engine ffb set --game <SettingsGame>).
        string SettingsGame { get; }
        // The files besides the config path that hold them, existing or not (empty when the config holds them).
        List<string> SettingsFiles(string configPath);
    }

    // For games with game-wide settings JoyPro manages in files of their own (engine ffb set --game <game>): an export
    // without binds of the game still writes them (Write writes them together with the binds).
    internal interface IGameSettingsExport
    {
        bool HasSettings();
        GameIoResult WriteSettings(GameExportRequest request);
    }

    // For games whose catalog refresh also adds rows to DB files next to actions.tsv (X4: order.tsv and functions.tsv,
    // VTOL VR: seats.tsv). RefreshCatalog only prepares them, so a probe that calls it writes nothing; refresh-db saves
    // them after the catalog. Returns the files written (none when nothing changed).
    internal interface IGameCatalogRefreshFiles
    {
        List<string> SaveRefreshFiles(List<string> warnings);
    }

    // A game whose catalog rows get readable titles and categories when the list is read (GameCatalogStore.Load), so a
    // list built or refreshed by an older version reads the same as a new one (X4: "Yaw (Primary Steering Axis)", the
    // menu group without the section and the builder's notes).
    internal interface IGameCatalogTidy
    {
        void TidyCatalog(GameCatalog catalog);
    }

    // A game whose actions JoyPro knows by itself (its own table of the game's flight controls), used while the PC has
    // no list built from the game yet (GameCatalogStore.Load): the catalog, search and relation editor list the game
    // before its first start or DB refresh. A list built from the game (refresh-db, the first import or export) replaces
    // it. ACE COMBAT 7/8, Battlefield 6/2042.
    internal interface IGameBuiltInCatalog
    {
        GameCatalog BuiltInCatalog();
    }

    // A game that loads every file of its config's folder with the config's extension: FreeSpace Open lists each
    // data\players\*.json as a pilot (one without an integer "signature" stops the game at start, JSONFileHandler.cpp
    // readInteger) and each presets\*.json as a preset. JoyPro's metadata next to such a file must not end in that
    // extension: it is "<config>.joypro-meta" there (GameMetadataStore.PlainSuffix), not "<config>.joypro-meta.json".
    internal interface IGameScansConfigFolder
    {
        // An entry of the metadata an older JoyPro kept under the old name, made to match what Read returns now (the
        // old file is read once, then removed by the next export).
        void UpgradeLegacyMetadata(string key, BindMetadata meta);
    }

    // A game supported through the registry. Implementations only deal with their file format;
    // profile access, CLI parsing, catalogs and safety checks are shared.
    // A game whose config file may also be given as a folder (its installation, launcher folder or input folder) or as
    // the game's executable: the integration names the file it means.
    internal interface IGameConfigPathResolver
    {
        string ResolveConfigPath(string path);
    }

    // A program that runs next to every game (OpenKneeboard), not a game: JoyPro imports, binds and exports its buttons,
    // but it is no game to fly, watch, count or set up (GameRegistry.All).
    internal interface IGameCompanion
    {
    }

    // Words a player would type for an action besides its title, English and German, separated by spaces: the search finds
    // the action when every typed word is one of them (EngineRelationSearch.OtherWordHits).
    internal interface IGameActionWords
    {
        string WordsOf(string actionId);
        // Words that name the program itself ("kneeboard"): with one of them the action leads the results.
        IEnumerable<string> OwnWords { get; }
    }

    // What the user should know about the control file JoyPro picked (OpenKneeboard: which of its profiles), shown with the
    // installation (engine games installs, Settings > Games); empty when there is nothing to say.
    internal interface IGameConfigNote
    {
        string ConfigNote();
    }

    internal interface IGameIntegration
    {
        // Value of RelationItem.Game and of the plane key for this game.
        string GameId { get; }
        string DisplayName { get; }
        // CLI area names, lower case.
        IReadOnlyList<string> Aliases { get; }
        string DbFolder { get; }
        bool Experimental { get; }
        // A game that is only about flying, where JoyPro takes over the devices it writes: clean mode clears every
        // bind of those devices and nuke clears the devices the profile does not use. In games with other vehicles or
        // on-foot play both only touch the cataloged flight actions (aircraft, helicopters, spaceships).
        bool ExclusiveFlightSim { get; }
        // Short user-facing note, e.g. what the user has to do in the game after an export.
        string Notes { get; }
        // Executables that rewrite the config on exit; exports are refused while one runs.
        IReadOnlyList<string> ProcessNames { get; }
        bool SupportsCatalogRefresh { get; }
        // What Read and Write do with keyboard binds (only with --include-keyboard) and with modifier buttons (a bind's
        // Reformers). The game support page (engine games support, docs/games/support.md) shows them, so a change of
        // the reader or writer changes them here too.
        GameFeature KeyboardBinds { get; }
        GameFeature ModifierBinds { get; }

        List<string> DiscoverConfigPaths(List<string> warnings);
        GameScanResult Read(string configPath, GameCatalog catalog, GameDeviceDirectory devices);
        GameIoResult Write(GameExportRequest request);
        // Builds a catalog from the installed game or its files; null when nothing could be read.
        GameCatalog RefreshCatalog(string sourcePath, GameCatalog current, GameIoResult result);
    }
}
