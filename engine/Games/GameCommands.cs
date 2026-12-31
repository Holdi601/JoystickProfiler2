using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace JoyPro.Engine.Games
{
    // CLI for registry games: engine <game> paths|catalog|scan|import|export|refresh-db
    internal static class GameCommands
    {
        public static readonly string[] Actions = { "paths", "catalog", "scan", "import", "export", "refresh-db" };

        // refresh-db reads the game's packed archives for the command list (War Thunder's *.vromfs.bin). On by default
        // since the user approved it (2026-10-12); --no-game-archives (GUI: Settings > Games) turns it off and leaves
        // JoyPro's own list (docs/games/war-thunder.md, docs/licensing-audit.md). --read-game-archives is still accepted.
        public static bool ReadGameArchives { get; private set; } = true;

        // refresh-db --oodle-dll <path>: the user agreed that JoyPro may use this Oodle DLL of another installed game to
        // read Hell Let Loose: Vietnam's files (docs/games/hll-vietnam.md "Oodle"). Null = not allowed.
        public static string ForeignOodleDll { get; private set; }

        // Notes about options of this run that do not apply to the game (given, accepted, nothing done): shown with the
        // result's warnings (Render).
        private static readonly List<string> ArgumentNotes = new List<string>();

        public static bool IsMutating(List<string> command)
        {
            string action = command == null || command.Count == 0 ? string.Empty : command[0].ToLowerInvariant();
            return action == "import";
        }

        public static int Run(IGameIntegration game, List<string> command, bool textOutput, out string payload)
        {
            payload = string.Empty;
            ArgumentNotes.Clear();
            string action = command.Count == 0 ? "paths" : command[0].ToLowerInvariant();
            List<string> args = command.Skip(1).ToList();
            // VTOL VR's BYOJoystick mod on this PC (status, prepare the install from the Steam Workshop).
            if (action == "mod")
            {
                if (!(game is VtolVrIntegration))
                    return Fail(game.DisplayName + " has no mod JoyPro installs.");
                return VtolVrMod.RunCommand(args.Where(a => !string.Equals(a, "--text", StringComparison.OrdinalIgnoreCase)).ToList(), textOutput, out payload);
            }
            // Hell Let Loose: Vietnam's Oodle situation (own DLL, or one of another installed game the GUI asks about).
            if (action == "oodle")
            {
                HllVietnamIntegration hllv = game as HllVietnamIntegration;
                if (hllv == null)
                    return Fail(game.DisplayName + " needs no Oodle library.");
                string oodlePath = PopValue(args, "--path");
                payload = hllv.OodleStatus(oodlePath ?? args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal)), textOutput);
                return 0;
            }

            string pathOption = PopValue(args, "--path");
            string modeRaw = PopValue(args, "--mode");
            bool dryRun = PopFlag(args, "--dry-run");
            string gameProfile = PopValue(args, "--game-profile");
            string aircraft = PopValue(args, "--aircraft");
            bool replace = PopFlag(args, "--replace");
            bool includeKeyboard = PopSwitch(args, "--include-keyboard");
            bool replaceGameKeys = PopSwitch(args, "--replace-game-keys");
            bool nuke = PopSwitch(args, "--nuke-untouched-devices");
            // export: devices JoyPro never clears (the import's ignored devices; the vJoy device JoyPro tunnels into is
            // added by RunExport). scan / import: the binds of these devices are left out.
            // --ignore-device: one device per flag (| and ; also separate); --ignore-devices: a list, separated by
            // commas, | or ; (as for dcs / il2 / starcitizen).
            List<string> keepDevices = SplitDeviceList(PopValues(args, "--ignore-device"), false);
            keepDevices.AddRange(SplitDeviceList(PopValues(args, "--ignore-devices"), true));
            keepDevices = keepDevices.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            bool includeDisconnectedGiven = args.Any(a => string.Equals(a, "--include-disconnected", StringComparison.OrdinalIgnoreCase));
            bool includeDisconnected = PopSwitch(args, "--include-disconnected");
            bool includeSimDefaultsGiven = args.Any(a => string.Equals(a, "--include-sim-defaults", StringComparison.OrdinalIgnoreCase));
            bool includeSimDefaults = PopSwitch(args, "--include-sim-defaults");
            // MSFS 2024 export: into the user's own active profiles (default on) / import files for every device.
            bool userProfilesGiven = args.Any(a => string.Equals(a, "--user-profiles", StringComparison.OrdinalIgnoreCase));
            bool userProfiles = !userProfilesGiven || PopSwitch(args, "--user-profiles");
            bool importFilesGiven = args.Any(a => string.Equals(a, "--import-files", StringComparison.OrdinalIgnoreCase));
            bool importFiles = PopSwitch(args, "--import-files");
            // refresh-db: read the game's packed archives (War Thunder's *.vromfs.bin) unless --no-game-archives (or
            // --read-game-archives false) says otherwise.
            bool readArchivesGiven = args.Any(a => string.Equals(a, "--read-game-archives", StringComparison.OrdinalIgnoreCase));
            bool readArchives = PopSwitch(args, "--read-game-archives");
            bool noArchives = PopSwitch(args, "--no-game-archives");
            ReadGameArchives = !noArchives && (!readArchivesGiven || readArchives);
            // hllv refresh-db: the Oodle DLL of another installed game the user allowed (GUI asks first); loaded from
            // where it is, only for this refresh.
            ForeignOodleDll = PopValue(args, "--oodle-dll");
            PopFlag(args, "--merge");
            // MSFS 2024 import: binds the sim has only in some aircraft's profiles are limited to those aircraft (default:
            // for all aircraft, listed in the result).
            bool limitToProfileAircraft = PopFlag(args, "--limit-to-profile-aircraft");
            if (limitToProfileAircraft && (action != "import" || !(game is IGameAircraftScope)))
                return Fail("--limit-to-profile-aircraft is only valid with an import of a game with an aircraft list (msfs2024 import).");
            // MSFS 2020 takes the MSFS 2024-only options without failing: they change nothing there, and the result says so.
            MsfsIntegration msfs = game as MsfsIntegration;
            if (msfs != null && msfs.Sim != 2024)
            {
                List<string> onlyFor2024 = new List<string>();
                if (limitToProfileAircraft)
                    onlyFor2024.Add("--limit-to-profile-aircraft");
                if (userProfilesGiven)
                    onlyFor2024.Add("--user-profiles");
                if (importFilesGiven)
                    onlyFor2024.Add("--import-files");
                if (onlyFor2024.Count > 0)
                    ArgumentNotes.Add(string.Join(", ", onlyFor2024) + (onlyFor2024.Count == 1 ? " applies" : " apply") + " to Microsoft Flight Simulator 2024 only; " +
                                      game.DisplayName + " ignored " + (onlyFor2024.Count == 1 ? "it" : "them") + ".");
            }
            string positionalPath = args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal));
            if (positionalPath != null)
                args.Remove(positionalPath);

            List<string> unknown = args.Where(a => !string.IsNullOrWhiteSpace(a)).ToList();
            if (unknown.Count > 0)
                return Fail("Unknown " + game.GameId + " " + action + " argument(s): " + string.Join(" ", unknown));

            string explicitPath = string.IsNullOrWhiteSpace(pathOption) ? positionalPath : pathOption;
            if (!string.IsNullOrWhiteSpace(gameProfile))
            {
                IGameProfileSelection selection = game as IGameProfileSelection;
                if (selection == null)
                    return Fail(game.DisplayName + " has no named profiles; --game-profile is not supported.");
                selection.SelectedProfile = gameProfile.Trim();
            }
            if (!string.IsNullOrWhiteSpace(aircraft))
            {
                IGameAircraftScope scope = game as IGameAircraftScope;
                if (scope == null)
                    return Fail(game.DisplayName + " has no aircraft list; --aircraft is not supported.");
                if (action != "export")
                    return Fail("--aircraft is only valid with " + game.Aliases[0] + " export.");
                scope.ExportAircraft = aircraft.Trim();
            }

            // Import and scan read everything the game has of the user's (MSFS: Steam and Microsoft Store profiles beside
            // JoyPro's preset package).
            IGameImportReading importReading = game as IGameImportReading;
            if (importReading != null)
                importReading.ImportReading = action == "import" || action == "scan";
            // MSFS keeps the profiles of every device it ever saw: import takes the connected ones unless asked.
            IGameDisconnectedDevices disconnected = game as IGameDisconnectedDevices;
            if (disconnected != null)
                disconnected.IncludeDisconnectedDevices = includeDisconnected;
            else if (includeDisconnectedGiven && includeDisconnected)
                return Fail(game.DisplayName + " imports every device it has binds for; --include-disconnected is only for Microsoft Flight Simulator.");
            // MSFS: default presets the sim ships are taken only where its records show it uses them, unless asked.
            IGameSimDefaults simDefaults = game as IGameSimDefaults;
            if (simDefaults != null)
                simDefaults.IncludeUnknownSimDefaults = includeSimDefaults;
            else if (includeSimDefaultsGiven && includeSimDefaults)
                return Fail(game.DisplayName + " has no default presets of its own; --include-sim-defaults is only for Microsoft Flight Simulator.");

            // Without --include-keyboard an import or export knows nothing of the keys of these games.
            IGameKeySwitch keySwitch = game as IGameKeySwitch;
            if (keySwitch != null)
                keySwitch.LeaveKeysOut = !includeKeyboard && (action == "import" || action == "export");

            IGameUserProfileWrite userProfileWrite = game as IGameUserProfileWrite;
            if (userProfileWrite != null)
            {
                userProfileWrite.WriteUserProfiles = userProfiles;
                userProfileWrite.AlwaysWriteImportFiles = importFiles;
            }
            else if ((userProfilesGiven && userProfiles) || (importFilesGiven && importFiles))
                return Fail(game.DisplayName + ": --user-profiles and --import-files are only for Microsoft Flight Simulator 2024.");

            // The environment of the run (install, config folders, drives, attributes, devices): once, in the log.
            if (action == "scan" || action == "import" || action == "export" || action == "refresh-db")
            {
                List<string> environmentPaths = new List<string>();
                if (!string.IsNullOrWhiteSpace(explicitPath))
                    environmentPaths.Add(explicitPath);
                try
                {
                    environmentPaths.AddRange(GameInstalls.WithConfigOverride(game.GameId, game.DiscoverConfigPaths(new List<string>())));
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    JoyPro.Logging.JoyProLog.Debug("Diagnostics", game.GameId + ": config paths not found: " + ex.Message);
                }
                EngineDiagnostics.LogEnvironment(game.GameId, environmentPaths);
            }

            switch (action)
            {
                case "paths":
                    return RunPaths(game, textOutput, out payload);
                case "catalog":
                    return RunCatalog(game, textOutput, out payload);
                case "scan":
                    return RunScan(game, explicitPath, keepDevices, textOutput, out payload);
                case "import":
                    try
                    {
                        return RunImport(game, explicitPath, !replace, includeKeyboard, limitToProfileAircraft, keepDevices, textOutput, out payload);
                    }
                    finally
                    {
                        if (keySwitch != null)
                            keySwitch.LeaveKeysOut = false;
                    }
                case "export":
                    try
                    {
                        return RunExport(game, explicitPath, modeRaw, dryRun, includeKeyboard, replaceGameKeys, nuke, keepDevices, textOutput, out payload);
                    }
                    finally
                    {
                        if (keySwitch != null)
                            keySwitch.LeaveKeysOut = false;
                    }
                case "refresh-db":
                    return RunRefresh(game, explicitPath, dryRun, textOutput, out payload);
                default:
                    return Fail("Unknown " + game.GameId + " action: " + action + ". Use " + string.Join(", ", Actions) + ".");
            }
        }

        private static int RunPaths(IGameIntegration game, bool textOutput, out string payload)
        {
            List<string> warnings = new List<string>();
            List<string> paths = GameInstalls.WithConfigOverride(game.GameId, game.DiscoverConfigPaths(warnings));
            if (!textOutput)
            {
                payload = EngineSerialization.ToJson(new { Game = game.GameId, DisplayName = game.DisplayName, ConfigPaths = paths, Warnings = warnings });
                return 0;
            }

            StringBuilder sb = new StringBuilder();
            sb.AppendLine(game.DisplayName + " Config Paths");
            sb.AppendLine("Paths: " + paths.Count.ToString(CultureInfo.InvariantCulture));
            foreach (string path in paths)
                sb.AppendLine("  - " + path);
            AppendList(sb, "Warnings", warnings);
            payload = sb.ToString();
            return 0;
        }

        private static int RunCatalog(IGameIntegration game, bool textOutput, out string payload)
        {
            List<string> warnings = new List<string>();
            GameCatalog catalog = GameCatalogStore.Load(game, warnings);
            if (!textOutput)
            {
                payload = EngineSerialization.ToJson(new
                {
                    Game = game.GameId,
                    Source = catalog.SourcePath,
                    Actions = catalog.Actions.Select(a => new { a.Id, a.Title, a.IsAxis, a.Category }).ToList(),
                    Warnings = warnings
                });
                return 0;
            }

            StringBuilder sb = new StringBuilder();
            sb.AppendLine(game.DisplayName + " Action Catalog");
            sb.AppendLine("Source: " + catalog.SourcePath);
            sb.AppendLine("Actions: " + catalog.Actions.Count.ToString(CultureInfo.InvariantCulture));
            foreach (GameAction a in catalog.Actions)
                sb.AppendLine("  - " + a.Id + " | " + (a.IsAxis ? "axis" : "button") + " | " + a.Category + " | " + a.Title);
            AppendList(sb, "Warnings", warnings);
            payload = sb.ToString();
            return 0;
        }

        private static int RunScan(IGameIntegration game, string explicitPath, List<string> ignoredDevices, bool textOutput, out string payload)
        {
            payload = string.Empty;
            GameScanResult result;
            if (!TryReadGameFile(game, explicitPath, "scan", ignoredDevices, out result))
            {
                payload = Render(result, textOutput, null);
                return 1;
            }

            payload = Render(result, textOutput, result.Bindings);
            return result.Errors.Count == 0 ? 0 : 1;
        }

        // The keys and mouse buttons the game uses now and by default (IGameKeyList), read only.
        // "engine keys uses --with-defaults": the game's list as its files hold it, with the defaults the user changed and
        // which keys JoyPro cannot change.
        internal static int KeysWithDefaults(IGameIntegration game, string explicitPath, bool textOutput, out string payload)
        {
            List<string> warnings = new List<string>();
            List<GameKeyUse> keys = GameKeys(game, explicitPath, warnings);
            if (keys == null)
            {
                payload = game.DisplayName + ": JoyPro cannot list this game's keys.";
                return 1;
            }
            if (!textOutput)
            {
                payload = EngineSerialization.ToJson(new { Game = game.GameId, Keys = keys, Warnings = warnings });
                return 0;
            }
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(game.DisplayName + " Keys");
            sb.AppendLine("Keys: " + keys.Count.ToString(CultureInfo.InvariantCulture));
            foreach (GameKeyUse key in keys)
                sb.AppendLine("  - " + key.Action + (string.IsNullOrEmpty(key.Title) || key.Title == key.Action ? string.Empty : " (" + key.Title + ")") + " <- " + key.Device + " " + key.InputText + " [" + (key.IsCurrent ? "current" : string.Empty) + (key.IsCurrent && key.IsDefault ? ", " : string.Empty) +
                              (key.IsDefault ? "default" : string.Empty) + "]" + (key.Context.Length > 0 ? " " + key.Context : string.Empty) + (key.Aircraft.Length > 0 ? " (" + key.Aircraft + ")" : string.Empty) +
                              (key.CanChange ? string.Empty : " fixed"));
            AppendList(sb, "Warnings", warnings);
            payload = sb.ToString();
            return 0;
        }

        // For the check of the profile's keys against the game's own: null when the game has no key list. A path of ""
        // is the config the export would use.
        internal static List<GameKeyUse> GameKeys(IGameIntegration game, string explicitPath, List<string> warnings)
        {
            IGameKeyList list = game as IGameKeyList;
            if (list == null)
                return null;
            string path = ResolveConfigPath(game, explicitPath, warnings);
            return list.ReadGameKeys(path ?? string.Empty, GameCatalogStore.Load(game, warnings), warnings) ?? new List<GameKeyUse>();
        }

        private static int RunImport(IGameIntegration game, string explicitPath, bool merge, bool includeKeyboard, bool limitToProfileAircraft, List<string> ignoredDevices,
                                     bool textOutput, out string payload)
        {
            GameScanResult result;
            if (!TryReadGameFile(game, explicitPath, "import", ignoredDevices, out result))
            {
                payload = Render(result, textOutput, null);
                return 1;
            }

            result.LimitToProfileAircraft = limitToProfileAircraft;
            GameCatalog catalog = GameCatalogStore.Load(game, new List<string>());
            // Asked for, the keys of a game whose Read leaves them out come along as well.
            IGameKeyReader keyReader = game as IGameKeyReader;
            if (includeKeyboard && keyReader != null && result.Errors.Count == 0 && !IsIgnoredDevice(DeviceKinds.Keyboard, ignoredDevices))
            {
                List<GameInputBinding> keys = (keyReader.ReadKeyBinds(result.ConfigPath, catalog, result.Warnings) ?? new List<GameInputBinding>()).ToList();
                result.Bindings.AddRange(keys);
                result.BindingsRead += keys.Count;
            }
            List<GameInputBinding> toImport = WithoutKeyboard(result.Bindings, includeKeyboard, result, "imported");
            List<GameInputBinding> applied = GameProfileBridge.ApplyImport(game, catalog, toImport, merge, result);
            // Experimental multi-bind (setting on): functions the file has on several inputs, offered as one relation each.
            string joinOffer = EngineJoinInputs.ImportOffer(game.GameId);
            if (joinOffer != null)
                result.Warnings.Add(joinOffer);
            string restoredNote = EngineVJoy.FinishRestore();
            if (restoredNote.Length > 0)
                result.Warnings.Add(restoredNote);
            result.Steps.Add(merge ? "Merged into the loaded profile." : "Replaced the relations of the loaded profile.");
            IGameSettingsFile settingsFile = game as IGameSettingsFile;
            if (settingsFile != null)
                ImportSettings(game, settingsFile, result);
            IGameOwnershipTracking tracking = game as IGameOwnershipTracking;
            if (tracking != null)
                tracking.RecordImport(result.ConfigPath, applied, GameDeviceDirectory.Discover(result.Warnings), result);
            if (game is OpenKneeboardIntegration && result.Errors.Count == 0 && (string.IsNullOrWhiteSpace(explicitPath) || IsDiscoveredConfigPath(game, explicitPath)))
            {
                List<EngineReservedInputs.Item> buttons = new List<EngineReservedInputs.Item>();
                foreach (GameInputBinding binding in applied)
                    OpenKneeboardReserved.Add(buttons, binding.Device, binding.Input);
                Dictionary<string, HashSet<string>> inFile = OpenKneeboardIntegration.ButtonsInFile(result.ConfigPath, GameDeviceDirectory.Discover(new List<string>()));
                foreach (string ignored in inFile.Keys.Where(d => IsIgnoredDevice(d, ignoredDevices)).ToList())
                    inFile.Remove(ignored);
                OpenKneeboardReserved.KeepImported(buttons, inFile, result.Warnings);
            }
            // A game never exported (no watcher record yet) is watched from its import on (engine sync).
            // Also with --path when it names one of the game's own config locations (the GUI passes the path box, which
            // its "Detect" button fills with the first discovered path): a file elsewhere is not watched.
            if (result.Errors.Count == 0 && !string.IsNullOrWhiteSpace(result.ConfigPath) && (string.IsNullOrWhiteSpace(explicitPath) || IsDiscoveredConfigPath(game, explicitPath)))
                EngineSync.RecordAfterImport(game.GameId, result.ConfigPath, result.Warnings);
            payload = Render(result, textOutput, result.Bindings);
            return result.Errors.Count == 0 ? 0 : 1;
        }

        private static bool IsDiscoveredConfigPath(IGameIntegration game, string path)
        {
            try
            {
                string given = Path.GetFullPath(Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'))).TrimEnd('\\', '/');
                return GameInstalls.WithConfigOverride(game.GameId, game.DiscoverConfigPaths(new List<string>()))
                    .Any(p => !string.IsNullOrWhiteSpace(p) && string.Equals(Path.GetFullPath(p).TrimEnd('\\', '/'), given, StringComparison.OrdinalIgnoreCase));
            }
            catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is IOException || ex is UnauthorizedAccessException)
            {
                return false;
            }
        }

        // The game-wide settings of the file become the profile's settings for the game (device "*"), so the GUI shows
        // them and an export writes them back unchanged.
        private static void ImportSettings(IGameIntegration game, IGameSettingsFile settingsFile, GameIoResult result)
        {
            Dictionary<string, double> read = settingsFile.ReadSettings(result.ConfigPath, result.Warnings);
            if (read == null || read.Count == 0)
                return;
            if (InternalDataManagement.FfbOverrides == null)
                InternalDataManagement.FfbOverrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string key = JoyPro.Engine.Axis.FfbSettings.Key(JoyPro.Engine.Axis.FfbSettings.AnyDevice, JoyPro.Engine.Axis.BindTuning.GameScope(game.GameId));
            string stored;
            Dictionary<string, double> values = InternalDataManagement.FfbOverrides.TryGetValue(key, out stored)
                ? JoyPro.Engine.Axis.FfbSettings.Parse(stored)
                : new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, double> value in read)
                values[value.Key] = value.Value;
            InternalDataManagement.FfbOverrides[key] = JoyPro.Engine.Axis.FfbSettings.Format(values);
            result.Steps.Add("Game settings imported: " + JoyPro.Engine.Axis.FfbSettings.Format(read));
        }

        // --ignore-device a|b --ignore-devices "a;b" / "a,b": one entry per device.
        private static List<string> SplitDeviceList(IEnumerable<string> values, bool commas)
        {
            char[] separators = commas ? new[] { '|', ';', ',' } : new[] { '|', ';' };
            return (values ?? Enumerable.Empty<string>())
                .SelectMany(d => (d ?? string.Empty).Split(separators, StringSplitOptions.RemoveEmptyEntries))
                .Select(d => d.Trim())
                .Where(d => d.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        // A bind's device is ignored when an entry names it exactly ("Name {GUID}"), or when an entry without a GUID names
        // the device ("Saitek X52" = every device of that name), as the export's never-cleared devices are matched.
        internal static bool IsIgnoredDevice(string device, IEnumerable<string> ignored)
        {
            string value = (device ?? string.Empty).Trim();
            if (value.Length == 0 || ignored == null)
                return false;
            string name;
            Guid guid;
            string bare = GameDeviceDirectory.TryParseJoyProName(value, out name, out guid) ? name : value;
            foreach (string entry in ignored)
            {
                string wanted = (entry ?? string.Empty).Trim();
                if (wanted.Length == 0)
                    continue;
                if (string.Equals(wanted, value, StringComparison.OrdinalIgnoreCase))
                    return true;
                string wantedName;
                Guid wantedGuid;
                if (!GameDeviceDirectory.TryParseJoyProName(wanted, out wantedName, out wantedGuid) && string.Equals(wanted, bare, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static bool TryReadGameFile(IGameIntegration game, string explicitPath, string action, List<string> ignoredDevices, out GameScanResult result)
        {
            List<string> warnings = new List<string>();
            string path = ResolveConfigPath(game, explicitPath, warnings);
            GameIoResult catalogResult = new GameIoResult();
            GameCatalog catalog = LoadOrBuildCatalog(game, false, catalogResult);
            warnings.AddRange(catalogResult.Warnings);
            GameDeviceDirectory devices = GameDeviceDirectory.Discover(warnings);

            if (string.IsNullOrWhiteSpace(path))
            {
                result = new GameScanResult();
                result.Warnings.AddRange(warnings);
                result.Errors.Add("No " + game.DisplayName + " config file found. Pass the path explicitly.");
            }
            else
            {
                result = game.Read(path, catalog, devices) ?? new GameScanResult();
                result.Warnings.InsertRange(0, warnings);
                result.ConfigPath = path;
                // The vJoy device JoyPro tunnels into (--vjoy-tunnel): its binds are JoyPro's forwarding, not read.
                int tunnelBinds = result.Bindings.RemoveAll(b => b != null && VJoyTunnel.IsTunnelDevice(b.Device));
                if (VJoyTunnel.Instance > 0)
                    result.Steps.AddRange(VJoyTunnel.Notes.Select(n => n + (tunnelBinds > 0 ? " Binds left out: " + tunnelBinds.ToString(CultureInfo.InvariantCulture) + "." : string.Empty)));
                // --ignore-device(s): the binds of these devices (and keys of the keyboard when it is named) stay out.
                if (ignoredDevices != null && ignoredDevices.Count > 0)
                {
                    List<string> leftOutDevices = result.Bindings.Where(b => b != null && IsIgnoredDevice(b.Device, ignoredDevices))
                        .Select(b => b.Device.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(d => d, StringComparer.OrdinalIgnoreCase).ToList();
                    int ignoredBinds = result.Bindings.RemoveAll(b => b != null && IsIgnoredDevice(b.Device, ignoredDevices));
                    result.Steps.Add("Ignored devices (--ignore-device): " + string.Join(", ", ignoredDevices) + "; binds left out: " +
                                     ignoredBinds.ToString(CultureInfo.InvariantCulture) + (leftOutDevices.Count > 0 ? " (" + string.Join(", ", leftOutDevices) + ")" : string.Empty) + ".");
                }
            }

            result.Steps.InsertRange(0, catalogResult.Steps);
            result.Game = game.GameId;
            result.Action = action;
            result.BindingsRead = result.Bindings.Count;
            JoyPro.Logging.JoyProLog.Info("Import", game.GameId + " " + action + " read " + (string.IsNullOrWhiteSpace(path) ? "(no config file found)" : path) + ": " +
                                                    result.Bindings.Count.ToString(CultureInfo.InvariantCulture) + " binding(s), " + devices.Devices.Count.ToString(CultureInfo.InvariantCulture) +
                                                    " device(s), " + result.Errors.Count.ToString(CultureInfo.InvariantCulture) + " error(s)" +
                                                    (result.Errors.Count > 0 ? ": " + string.Join(" | ", result.Errors) : string.Empty));
            return result.Errors.Count == 0;
        }

        private static int RunExport(IGameIntegration game, string explicitPath, string modeRaw, bool dryRun, bool includeKeyboard, bool replaceGameKeys, bool nuke, List<string> keepDevices, bool textOutput, out string payload)
        {
            GameIoResult result = new GameIoResult();
            result.Game = game.GameId;
            result.Action = "export";
            result.DryRun = dryRun;

            GameExportMode mode;
            if (!TryParseMode(modeRaw, out mode))
            {
                result.Errors.Add("Invalid export mode '" + modeRaw + "'. Use clean, add, merge or merge-overwrite.");
                payload = Render(result, textOutput, null);
                return 1;
            }
            result.Mode = ModeToString(mode);

            List<string> warnings = new List<string>();
            string path = ResolveConfigPath(game, explicitPath, warnings);
            result.Warnings.AddRange(warnings);
            if (string.IsNullOrWhiteSpace(path))
            {
                result.Errors.Add("No " + game.DisplayName + " config file found. Pass the path explicitly.");
                payload = Render(result, textOutput, null);
                return 1;
            }
            result.ConfigPath = path;

            List<string> running = GameProcessGuard.FindRunning(game);
            if (running.Count > 0 && !dryRun)
            {
                result.Errors.Add(GameProcessGuard.RunningMessage(game, running));
                payload = Render(result, textOutput, null);
                return 1;
            }

            // "Only add" never removes anything, so it never nukes either.
            if (nuke && mode == GameExportMode.Add)
            {
                nuke = false;
                result.Warnings.Add("\"Only add\" never removes binds: --nuke-untouched-devices was not used.");
            }
            GameExportRequest request = new GameExportRequest
            {
                ConfigPath = path,
                Mode = mode,
                DryRun = dryRun,
                IncludeKeyboard = includeKeyboard,
                ReplaceGameKeys = replaceGameKeys,
                NukeUnusedDevices = nuke,
                Catalog = LoadOrBuildCatalog(game, dryRun, result),
                Devices = GameDeviceDirectory.Discover(result.Warnings)
            };
            // One rule for every game and mode: the vJoy device JoyPro tunnels into and the import's ignored devices are
            // never cleared (clean, nuke, "my profile wins"); each exporter treats them like a device that is not
            // connected when it releases binds. (A game in virtual mode writes to the tunnel device, so there it is
            // JoyPro's: VJoyTunnel.Devices() is empty then.)
            List<string> kept = (keepDevices ?? new List<string>())
                .SelectMany(d => (d ?? string.Empty).Split(new[] { '|', ';' }, StringSplitOptions.RemoveEmptyEntries))
                .Select(d => d.Trim())
                .Where(d => d.Length > 0)
                .ToList();
            VJoyTunnel.AddTo(kept);
            request.Devices.MarkKept(kept);
            if (VJoyTunnel.Instance > 0 && !VJoyTunnel.VirtualGame && VJoyTunnel.Devices().Count == 0)
                result.Steps.AddRange(VJoyTunnel.Notes);
            List<string> keptNames = request.Devices.Devices.Where(d => d.Kept).Select(d => d.JoyProName).ToList();
            if (keptNames.Count > 0)
                result.Steps.Add("Never cleared (ignored devices, the vJoy device JoyPro tunnels into): " + string.Join(", ", keptNames) + ".");

            List<GameInputBinding> bindings = WithoutKeyboard(GameProfileBridge.CollectBindings(game, result), includeKeyboard, result, "exported");
            bindings = WithoutUnsupportedMouse(game, bindings, result);
            foreach (GameInputBinding binding in bindings)
            {
                if (request.Catalog.Actions.Count > 0 && !request.Catalog.Contains(binding.ActionId))
                {
                    result.BindingsSkipped++;
                    result.Warnings.Add("Relation '" + binding.RelationName + "': '" + binding.ActionId + "' is not " + (game is IGameCompanion ? "an action of " + game.DisplayName + " JoyPro knows" : "a " + game.DisplayName + " flight action JoyPro manages") + "; skipped.");
                    continue;
                }
                request.Bindings.Add(binding);
            }
            IGameKeyRules ownRules = game as IGameKeyRules;
            GameKeyPlan keyPlan = PlanKeys(game, request, result.Warnings);
            request.KeyPlan = keyPlan;
            if (keyPlan.LeftOut.Count > 0 && ownRules == null)
            {
                int before = request.Bindings.Count;
                request.Bindings.RemoveAll(b => keyPlan.LeftOut.Contains(b));
                result.BindingsSkipped += before - request.Bindings.Count;
                result.SkippedTakenInputs.AddRange(keyPlan.Skipped());
            }
            foreach (GameKeyConflict conflict in keyPlan.Conflicts.Where(c => c.Effect != GameKeyAnswer.Keep))
                request.ReplacedKeys.Add(conflict.Press);
            // (A writer with rules of its own names the functions that lost a key itself.)
            result.Warnings.AddRange(keyPlan.Describe(ownRules != null));
            result.Warnings.AddRange(keyPlan.Problems());
            JoyPro.Logging.JoyProLog.Info("Export", game.GameId + " export to " + path + ": mode=" + result.Mode + ", dry-run=" + dryRun + ", include-keyboard=" + includeKeyboard +
                                                    ", nuke-untouched-devices=" + nuke + ", " + request.Bindings.Count.ToString(CultureInfo.InvariantCulture) + " bind(s), " +
                                                    result.BindingsSkipped.ToString(CultureInfo.InvariantCulture) + " skipped, catalog " + request.Catalog.Actions.Count.ToString(CultureInfo.InvariantCulture) +
                                                    " action(s), " + request.Devices.Devices.Count.ToString(CultureInfo.InvariantCulture) + " device(s)");

            // Also in clean mode: an export without binds could only erase the user's flight bindings. Game-wide
            // settings the profile holds for the game are still written.
            IGameSettingsFile settingsFile = game as IGameSettingsFile;
            // (A game that also exports its settings itself, such as BMS with per-device detents, takes that path below.)
            if (request.Bindings.Count == 0 && settingsFile != null && !(game is IGameSettingsExport) &&
                JoyPro.Engine.Axis.FfbSettings.Resolve(InternalDataManagement.FfbOverrides, JoyPro.Engine.Axis.FfbSettings.AnyDevice, game.GameId, null).Count > 0)
            {
                result.Warnings.Add("The profile has no " + game.DisplayName + " binds; only the game-wide settings are written.");
                MergeInto(result, settingsFile.WriteSettings(request) ?? new GameIoResult());
                RecordSync(game, path, dryRun, result);
                payload = Render(result, textOutput, null);
                return result.Errors.Count == 0 ? 0 : 1;
            }
            if (request.Bindings.Count == 0)
            {
                IGameSettingsExport settings = game as IGameSettingsExport;
                if (settings != null && settings.HasSettings())
                {
                    result.Warnings.Add("The profile has no " + game.DisplayName + " binds; only the game settings were written.");
                    MergeInto(result, settings.WriteSettings(request) ?? new GameIoResult());
                    RecordSync(game, path, dryRun, result);
                    payload = Render(result, textOutput, null);
                    return result.Errors.Count == 0 ? 0 : 1;
                }
                result.Warnings.Add("The profile has no " + game.DisplayName + " binds. Nothing was written.");
                payload = Render(result, textOutput, null);
                return 0;
            }

            WarnDeviceLimit(game, request.Bindings, result);
            GameIoResult written = game.Write(request) ?? new GameIoResult();
            MergeInto(result, written);
            if (keyPlan.Moves.Count > 0 && written.Errors.Count == 0 && !dryRun)
                MoveGameKeys(game, request, keyPlan, result);
            // JoyPro's own data of the exported binds (names, groups, modifiers, tuning) for a later import.
            if (!dryRun && written.Errors.Count == 0)
            {
                // The file read back as written: an import compares with it to see what was changed in the game.
                List<GameInputBinding> readBack = new List<GameInputBinding>();
                try
                {
                    GameScanResult back = game.Read(path, request.Catalog, request.Devices);
                    if (back != null && back.Bindings != null)
                        readBack = back.Bindings;
                }
                catch (Exception ex)
                {
                    result.Warnings.Add("Could not read the exported file back for JoyPro's metadata: " + WriteProblems.Text(ex));
                }
                GameMetadataStore.Save(game, path, request.Bindings, readBack, result.Warnings);
            }
            RecordSync(game, path, dryRun, result);
            if (!string.IsNullOrWhiteSpace(game.Notes))
                result.Steps.Add(game.Notes);
            payload = Render(result, textOutput, request.Bindings);
            return result.Errors.Count == 0 ? 0 : 1;
        }

        // The profile's keys and mouse buttons against the game's own (GameKeyCheck): the same plan for the export and for
        // "engine keys check". Reads only.
        internal static GameKeyPlan PlanKeys(IGameIntegration game, GameExportRequest request, List<string> warnings)
        {
            List<WantedGameKey> wanted = WantedKeys(game, request.Catalog, request.Bindings);
            if (wanted.Count == 0)
                return new GameKeyPlan();
            GameMetadataStoreKeys(game, request);
            IGameKeyRules own = game as IGameKeyRules;
            GameKeyPlanRules rules = new GameKeyPlanRules();
            if (own != null)
            {
                rules.GamePress = request.GamePress = own.GamePress;
                rules.Meet = (action, use) => own.KeysMeet(request.Catalog, action, use);
                rules.Leaves = (use, leftOut) => use.CanChange && (own.OneKeyPerFunction && request.KeyMoves(use.Action, use.AsPress(), use.Aircraft, leftOut) || use.IsJoyPro && request.OwnKeyLeaves(use.Action, use.AsPress(), use.Aircraft, leftOut));
            }
            else
                rules.Leaves = (use, leftOut) => request.IncludeKeyboard && (request.Mode == GameExportMode.Clean || request.Mode == GameExportMode.MergeOverwrite) &&
                    request.WroteKey(use.Action, use.Input, GameKeyInputs.Reformers(use.Modifiers)) &&
                    (request.KeyMoves(use.Action, use.AsPress(), use.Aircraft, leftOut) ||
                     request.Mode == GameExportMode.Clean && !request.Bindings.Any(b => b.IsKeyOrMouse && string.Equals(b.ActionId, use.Action, StringComparison.OrdinalIgnoreCase)));
            return GameKeyCheck.Plan(game.GameId, game.DisplayName, KeyUses(game, request, warnings), wanted,
                                     request.ReplaceGameKeys ? GameKeyAnswer.Replace : GameKeyAnswer.Keep, true, request.Mode == GameExportMode.Add, rules);
        }

        // What JoyPro wrote into this file before (its metadata next to the file).
        private static void GameMetadataStoreKeys(IGameIntegration game, GameExportRequest request)
        {
            Dictionary<string, BindMetadata> written = GameMetadataStore.Load(game, request.ConfigPath, null);
            request.WroteKey = (action, input, reformers) => written.ContainsKey(GameMetadataStore.Key(action, DeviceKinds.Keyboard, false, input, reformers)) ||
                                                             written.ContainsKey(GameMetadataStore.Key(action, DeviceKinds.Mouse, false, input, reformers));
        }

        private static List<WantedGameKey> WantedKeys(IGameIntegration game, GameCatalog catalog, IEnumerable<GameInputBinding> bindings)
        {
            List<WantedGameKey> wanted = new List<WantedGameKey>();
            IGameKeyContext context = game as IGameKeyContext;
            foreach (GameInputBinding binding in bindings.Where(b => b.IsKeyOrMouse))
            {
                GameKeyPress press = GameKeyCheck.PressOf(binding.Device, binding.Input, binding.Reformers);
                if (press == null)
                    continue;
                GameAction action = catalog == null ? null : catalog.Find(binding.ActionId);
                // (A relation for some aircraft only: one entry for each.)
                foreach (string aircraft in binding.Aircraft == null || binding.Aircraft.Count == 0 ? new List<string> { string.Empty } : binding.Aircraft)
                    wanted.Add(new WantedGameKey { Relation = binding.RelationName, ActionId = binding.ActionId, Action = action == null ? binding.ActionId : action.Title, Aircraft = aircraft, Press = press, Context = context == null ? string.Empty : context.KeyContext(binding.ActionId), Source = binding });
            }
            return wanted;
        }

        // The game's keys: its own list (IGameKeyList), else the key binds JoyPro reads from its file.
        private static List<GameKeyUse> KeyUses(IGameIntegration game, GameExportRequest request, List<string> warnings)
        {
            IGameKeyList list = game as IGameKeyList;
            if (list != null)
                return list.ReadGameKeys(request.ConfigPath, request.Catalog, warnings) ?? new List<GameKeyUse>();
            IGameKeyContext context = game as IGameKeyContext;
            GameScanResult scan = null;
            try
            {
                scan = game.Read(request.ConfigPath, request.Catalog, request.Devices);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                warnings.Add("The game's own keys could not be read: " + WriteProblems.Text(ex));
            }
            List<GameInputBinding> binds = scan == null || scan.Bindings == null ? new List<GameInputBinding>() : scan.Bindings.ToList();
            IGameKeyReader reader = game as IGameKeyReader;
            if (reader != null)
                binds.AddRange(reader.ReadKeyBinds(request.ConfigPath, request.Catalog, warnings) ?? new List<GameInputBinding>());
            return binds.Where(b => b.IsKeyOrMouse).Select(b => GameKeyCheck.UseOf(b, request.Catalog, context == null ? string.Empty : context.KeyContext(b.ActionId)))
                .Where(u => u != null).ToList();
        }

        // The functions of the game the user put on another key: written like any bind, with everything else kept. They
        // are the game's, not the profile's: JoyPro does not remember them as its own.
        private static void MoveGameKeys(IGameIntegration game, GameExportRequest request, GameKeyPlan plan, GameIoResult result)
        {
            GameExportRequest moves = new GameExportRequest
            {
                ConfigPath = request.ConfigPath, Mode = GameExportMode.Merge, IncludeKeyboard = true, Catalog = request.Catalog, Devices = request.Devices, WroteKey = request.WroteKey, GamePress = request.GamePress
            };
            foreach (GameKeyMove move in plan.Moves)
                moves.Bindings.Add(new GameInputBinding
                {
                    ActionId = move.GameActionId, Device = move.To.Mouse ? DeviceKinds.Mouse : DeviceKinds.Keyboard, Input = move.To.Input,
                    Reformers = GameKeyInputs.Reformers(move.To.Modifiers), RelationName = "moved key"
                });
            GameIoResult moved;
            using (GameOwnershipStore.Unchanged())
                moved = game.Write(moves) ?? new GameIoResult();
            result.FilesWritten.AddRange(moved.FilesWritten.Where(f => !result.FilesWritten.Contains(f)));
            result.Warnings.AddRange(moved.Warnings.Where(w => !result.Warnings.Contains(w)));
            result.Errors.AddRange(moved.Errors);
        }

        // "engine keys check": the plan an export into this game would follow. Null with the reason when there is nothing
        // to compare (no file of the game, no keys in the profile).
        internal static GameKeyPlan CheckKeys(IGameIntegration game, string explicitPath, bool replaceGameKeys, List<string> warnings, out int keys, out string reason)
        {
            keys = 0;
            reason = string.Empty;
            GameIoResult ignored = new GameIoResult();
            List<GameInputBinding> bindings = WithoutUnsupportedMouse(game, GameProfileBridge.CollectBindings(game, ignored).Where(b => b.IsKeyOrMouse).ToList(), ignored);
            if (bindings.Count == 0)
                return null;
            keys = bindings.Count;
            string path = ResolveConfigPath(game, explicitPath, new List<string>());
            if (string.IsNullOrWhiteSpace(path) && !(game is IGameKeyList))
            {
                reason = game.DisplayName + ": no config file found, its own keys are not known.";
                return null;
            }
            GameExportRequest request = new GameExportRequest
            {
                ConfigPath = path ?? string.Empty, Mode = GameExportMode.MergeOverwrite, DryRun = true, IncludeKeyboard = true, ReplaceGameKeys = replaceGameKeys,
                Catalog = GameCatalogStore.Load(game, warnings), Devices = GameDeviceDirectory.Discover(new List<string>())
            };
            request.Bindings.AddRange(bindings.Where(b => request.Catalog.Actions.Count == 0 || request.Catalog.Contains(b.ActionId)));
            return PlanKeys(game, request, warnings);
        }

        private static int RunRefresh(IGameIntegration game, string sourcePath, bool dryRun, bool textOutput, out string payload)
        {
            GameIoResult result = new GameIoResult();
            result.Game = game.GameId;
            result.Action = "refresh-db";
            if (!game.SupportsCatalogRefresh)
            {
                result.Errors.Add(game.DisplayName + " has no DB refresh; its catalog ships with JoyPro.");
                payload = Render(result, textOutput, null);
                return 1;
            }

            GameCatalog current;
            GameCatalog refreshed = BuildCatalog(game, sourcePath, dryRun, result, out current);
            if (refreshed == null)
            {
                payload = Render(result, textOutput, null);
                return 1;
            }
            result.Steps.Add("Actions: " + current.Actions.Count.ToString(CultureInfo.InvariantCulture) + " -> " + refreshed.Actions.Count.ToString(CultureInfo.InvariantCulture));
            payload = Render(result, textOutput, null);
            return 0;
        }

        // refresh-db's work: reads the game (or sourcePath) and writes the catalog and the DB files next to it when
        // something changed (never on a dry run). Null when nothing could be read (result.Errors says why).
        private static GameCatalog BuildCatalog(IGameIntegration game, string sourcePath, bool dryRun, GameIoResult result, out GameCatalog current)
        {
            // Reading the game writes nothing of JoyPro's: the user may cancel until the catalog is written (EngineProgress).
            EngineProgress.SetCancelable(true);
            EngineProgress.Step(1, 3, game.DisplayName + ", reading JoyPro's command list", GameCatalogStore.CatalogPath(game));
            current = GameCatalogStore.Load(game, File.Exists(GameCatalogStore.CatalogPath(game)) ? result.Warnings : new List<string>());
            EngineProgress.ThrowIfCancelled("reading " + game.DisplayName + "'s files");
            EngineProgress.Step(2, 3, game.DisplayName + ", reading the game's files", string.IsNullOrWhiteSpace(sourcePath) ? "the installed game" : sourcePath);
            GameCatalog refreshed = game.RefreshCatalog(sourcePath, current, result);
            if (refreshed == null || refreshed.Actions.Count == 0)
            {
                if (result.Errors.Count == 0)
                    result.Errors.Add("No " + game.DisplayName + " actions could be read; the catalog was left unchanged.");
                EngineProgress.SetCancelable(false);
                return null;
            }
            EngineProgress.ThrowIfCancelled("reading " + game.DisplayName + "'s files");
            EngineProgress.SetCancelable(false);

            // Files are written only when something changed (the catalog, or DB files next to it a game refreshes too),
            // and never on a dry run.
            result.DryRun = dryRun;
            if (dryRun)
                result.Steps.Add("Dry run: nothing was written.");
            else
            {
                EngineProgress.Step(3, 3, game.DisplayName + ", writing the command list", refreshed.Actions.Count.ToString(CultureInfo.InvariantCulture) + " actions");
                if (!SameCatalog(current, refreshed) || !File.Exists(GameCatalogStore.CatalogPath(game)))
                {
                    GameCatalogStore.Save(game, refreshed, game.DisplayName + " action catalog, refreshed " + DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
                    result.FilesWritten.Add(GameCatalogStore.CatalogPath(game));
                }
                IGameCatalogRefreshFiles extraFiles = game as IGameCatalogRefreshFiles;
                if (extraFiles != null)
                    result.FilesWritten.AddRange(extraFiles.SaveRefreshFiles(result.Warnings));
                if (result.FilesWritten.Count == 0)
                    result.Steps.Add("The catalog already has every action the source lists; nothing was written.");
                DbUpdateCheck.RecordCurrent(game.GameId, result.Warnings);
            }
            return refreshed;
        }

        // Set (tests) to 1: a missing command list is not built on demand.
        public const string NoCatalogBuildVariable = "JOYPRO_NO_CATALOG_BUILD";

        // A fresh install ships no command lists (docs/licensing-audit.md): the first scan, import or export of a game
        // without one builds it from the installed game, as refresh-db would (with progress; a dry run keeps it in
        // memory). Without a list every bind of the game would be left out. When the game cannot be read the reason
        // is reported and the command goes on with an empty list.
        internal static GameCatalog LoadOrBuildCatalog(IGameIntegration game, bool dryRun, GameIoResult result)
        {
            string path = GameCatalogStore.CatalogPath(game);
            if (File.Exists(path) || !game.SupportsCatalogRefresh || Environment.GetEnvironmentVariable(NoCatalogBuildVariable) == "1")
                return GameCatalogStore.Load(game, result.Warnings);

            JoyPro.Logging.JoyProLog.Info("Catalog", game.GameId + ": no command list at " + path + "; building it from the game.");
            GameIoResult build = new GameIoResult();
            GameCatalog current;
            GameCatalog built = BuildCatalog(game, null, dryRun, build, out current);
            result.Warnings.AddRange(build.Warnings);
            if (built == null)
            {
                result.Warnings.Add("JoyPro has no " + game.DisplayName + " command list yet, and building it from the installed game did not work: " +
                                    string.Join(" ", build.Errors) + " Without it the game's binds cannot be matched; build it with Games > DB refresh (engine " + game.Aliases[0] + " refresh-db, --path <file> for a file of the game).");
                return new GameCatalog { GameId = game.GameId, SourcePath = path };
            }
            result.Steps.Add("JoyPro had no " + game.DisplayName + " command list yet: built it from the installed game (" + built.Actions.Count.ToString(CultureInfo.InvariantCulture) +
                             " actions" + (dryRun ? ", dry run: not saved" : ", saved to " + path) + ").");
            result.Steps.AddRange(build.Steps.Where(s => !s.StartsWith("Dry run", StringComparison.Ordinal)).Select(s => "  " + s));
            return dryRun ? built : GameCatalogStore.Load(game, result.Warnings);
        }

        // The written config is JoyPro's own state: its fingerprint is recorded, so the game config watcher does not ask
        // about it (engine sync).
        private static void RecordSync(IGameIntegration game, string path, bool dryRun, GameIoResult result)
        {
            if (!dryRun && result.Errors.Count == 0)
            {
                EngineSync.RecordAfterExport(game.GameId, path, result.Warnings);
                ExportSkipMarks.Apply(game.GameId, null, result.SkippedTakenInputs);
            }
        }

        private static bool SameCatalog(GameCatalog a, GameCatalog b)
        {
            if (a == null || b == null || a.Actions.Count != b.Actions.Count)
                return false;
            for (int i = 0; i < a.Actions.Count; i++)
            {
                GameAction x = a.Actions[i];
                GameAction y = b.Actions[i];
                if (x.Id != y.Id || x.Title != y.Title || x.IsAxis != y.IsAxis || x.Category != y.Category || (x.NativeId ?? string.Empty) != (y.NativeId ?? string.Empty))
                    return false;
            }
            return true;
        }

        // The keys the game uses, with its config where it lies ("" = found by JoyPro); null when there is no config and the
        // game has no key list of its own.
        internal static List<GameKeyUse> KeyUsesOf(IGameIntegration game, string explicitPath, List<string> warnings)
        {
            string path = ResolveConfigPath(game, explicitPath ?? string.Empty, new List<string>());
            if (string.IsNullOrWhiteSpace(path) && !(game is IGameKeyList))
                return null;
            return KeyUses(game, new GameExportRequest
            {
                ConfigPath = path ?? string.Empty, IncludeKeyboard = true, Catalog = LoadOrBuildCatalog(game, true, new GameIoResult()), Devices = GameDeviceDirectory.Discover(new List<string>())
            }, warnings);
        }

        private static string ResolveConfigPath(IGameIntegration game, string explicitPath, List<string> warnings)
        {
            // A registry key (Unity PlayerPrefs games) is no file path.
            if (!string.IsNullOrWhiteSpace(explicitPath) && GameConfigLocation.IsRegistryKey(explicitPath.Trim().Trim('"')))
                return explicitPath.Trim().Trim('"');
            IGameConfigPathResolver resolver = game as IGameConfigPathResolver;
            if (!string.IsNullOrWhiteSpace(explicitPath))
            {
                string full = Path.GetFullPath(Environment.ExpandEnvironmentVariables(explicitPath.Trim().Trim('"')));
                return resolver != null ? resolver.ResolveConfigPath(full) : full;
            }
            string found = GameInstalls.WithConfigOverride(game.GameId, game.DiscoverConfigPaths(warnings)).FirstOrDefault() ?? string.Empty;
            return resolver != null && found.Length > 0 ? resolver.ResolveConfigPath(found) : found;
        }

        private static void MergeInto(GameIoResult target, GameIoResult source)
        {
            target.BindingsWritten += source.BindingsWritten;
            target.BindingsSkipped += source.BindingsSkipped;
            target.ConflictsKept += source.ConflictsKept;
            target.SkippedTakenInputs.AddRange(source.SkippedTakenInputs);
            target.FilesWritten.AddRange(source.FilesWritten);
            target.Steps.AddRange(source.Steps);
            target.Warnings.AddRange(source.Warnings);
            target.Errors.AddRange(source.Errors);
            target.ProfileUpdates.AddRange(source.ProfileUpdates);
        }

        public static bool TryParseMode(string raw, out GameExportMode mode)
        {
            switch ((raw ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "":
                case "merge-overwrite":
                case "mergeoverwrite":
                case "overwrite":
                    mode = GameExportMode.MergeOverwrite;
                    return true;
                case "merge":
                    mode = GameExportMode.Merge;
                    return true;
                case "add":
                    mode = GameExportMode.Add;
                    return true;
                case "clean":
                    mode = GameExportMode.Clean;
                    return true;
                default:
                    mode = GameExportMode.MergeOverwrite;
                    return false;
            }
        }

        public static string ModeToString(GameExportMode mode)
        {
            switch (mode)
            {
                case GameExportMode.Clean: return "clean";
                case GameExportMode.Add: return "add";
                case GameExportMode.Merge: return "merge";
                default: return "merge-overwrite";
            }
        }

        private static string Render(GameIoResult result, bool textOutput, List<GameInputBinding> bindings)
        {
            foreach (string note in ArgumentNotes)
            {
                if (!result.Warnings.Contains(note))
                    result.Warnings.Insert(0, note);
            }
            if (!textOutput)
            {
                return EngineSerialization.ToJson(new
                {
                    result.Game,
                    result.Action,
                    result.ConfigPath,
                    result.Mode,
                    result.DryRun,
                    result.BindingsRead,
                    result.BindingsWritten,
                    result.BindingsSkipped,
                    result.RelationsImported,
                    result.NodesAddedToExisting,
                    result.ConflictsKept,
                    result.FilesWritten,
                    Bindings = (bindings ?? new List<GameInputBinding>()).Select(b => new { b.ActionId, b.Device, b.Input, b.IsAxis, b.Reformers, b.Inverted, b.RelationName }).ToList(),
                    result.Steps,
                    result.Warnings,
                    result.Errors,
                    ProfileUpdates = result.ProfileUpdates.Select(u => new { u.Device, u.Category, u.Profile, u.Status, u.Reason, u.Binds, u.NotWritten, u.Aircraft }).ToList(),
                    OnlyInAircraft = result.OnlyInAircraft.Select(o => new { o.Relation, o.Game, o.ActionId, o.Device, o.Input, o.Aircraft, o.AircraftText, o.LimitCommand }).ToList(),
                    result.SkippedTakenInputs
                });
            }

            StringBuilder sb = new StringBuilder();
            IGameIntegration game;
            string title = GameRegistry.TryResolve(result.Game, out game) ? game.DisplayName : result.Game;
            sb.AppendLine(title + " " + CultureInfo.InvariantCulture.TextInfo.ToTitleCase(result.Action ?? string.Empty));
            sb.AppendLine("Config: " + (string.IsNullOrWhiteSpace(result.ConfigPath) ? "<none>" : result.ConfigPath));
            if (!string.IsNullOrWhiteSpace(result.Mode))
                sb.AppendLine("Mode: " + result.Mode);
            if (result.DryRun)
                sb.AppendLine("Dry Run: true");
            sb.AppendLine("Bindings Read: " + result.BindingsRead.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("Bindings Written: " + result.BindingsWritten.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("Bindings Skipped: " + result.BindingsSkipped.ToString(CultureInfo.InvariantCulture));
            if (result.Action == "import")
            {
                sb.AppendLine("Relations Imported: " + result.RelationsImported.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("Nodes Added To Existing: " + result.NodesAddedToExisting.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("Conflicts Kept: " + result.ConflictsKept.ToString(CultureInfo.InvariantCulture));
            }
            AppendList(sb, "Files Written", result.FilesWritten);
            if (bindings != null && bindings.Count > 0)
                AppendList(sb, "Bindings", bindings.Select(b => b.Describe()).ToList());
            AppendList(sb, "Profiles", result.ProfileUpdates.Select(u => u.Device + " (" + u.Category + "): " + u.Status + (u.Profile.Length > 0 ? " '" + u.Profile + "'" + (u.Aircraft.Length > 0 ? " (" + u.Aircraft + ")" : string.Empty) : string.Empty) +
                                                                        ", " + u.Binds.ToString(CultureInfo.InvariantCulture) + " bind(s)" + (u.Reason.Length > 0 ? " - " + u.Reason : string.Empty)).ToList());
            // Imported for all aircraft; "engine <command>" limits one (--limit-to-profile-aircraft: all at once).
            AppendList(sb, "Only In Some Aircraft", result.OnlyInAircraft.Select(o => "Only in the sim's profile(s) of " + o.AircraftText + ": " + o.Relation + " (" + o.Device + " " + o.Input +
                                                                                      "), imported for all aircraft. Limit: engine " + o.LimitCommand).ToList());
            // "Only add": binds not written because the game uses the input for another action; every mode: binds the game
            // has no free place for (Elite's two inputs per action).
            AppendList(sb, "Binds Not Written, Button Taken In The Game", result.SkippedTakenInputs.Where(m => m.Reason != ExportSkippedBind.NoFreeSlot).Select(m => m.Describe()).ToList());
            AppendList(sb, "Binds Not Written, No Free Place In The Game", result.SkippedTakenInputs.Where(m => m.Reason == ExportSkippedBind.NoFreeSlot).Select(m => m.Describe()).ToList());
            AppendList(sb, "Steps", result.Steps);
            AppendList(sb, "Warnings", result.Warnings);
            AppendList(sb, "Errors", result.Errors);
            return sb.ToString();
        }

        private static void AppendList(StringBuilder sb, string header, List<string> items)
        {
            if (items == null || items.Count == 0)
                return;
            sb.AppendLine(header + ":");
            foreach (string item in items)
                sb.AppendLine("  - " + item);
        }

        private static int Fail(string message)
        {
            Console.Error.WriteLine(message);
            return 1;
        }

        private static string PopValue(List<string> args, string name)
        {
            int index = args.FindIndex(a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
            if (index < 0)
                return string.Empty;
            if (index + 1 >= args.Count)
                throw Program.MissingOptionValue(name);
            string value = args[index + 1];
            args.RemoveRange(index, 2);
            return value;
        }

        // Every value of a repeatable option ("--ignore-device A --ignore-device B").
        private static List<string> PopValues(List<string> args, string name)
        {
            List<string> values = new List<string>();
            string value;
            while (args.Any(a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase)))
            {
                int index = args.FindIndex(a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
                if (index + 1 >= args.Count)
                {
                    args.RemoveAt(index);
                    break;
                }
                value = args[index + 1];
                args.RemoveRange(index, 2);
                values.Add(value);
            }
            return values;
        }

        private static bool PopFlag(List<string> args, string name)
        {
            int index = args.FindIndex(a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
            if (index < 0)
                return false;
            args.RemoveAt(index);
            return true;
        }

        // "--name", "--name true" or "--name false" (the DCS export spells its switches with a value).
        private static bool PopSwitch(List<string> args, string name)
        {
            int index = args.FindIndex(a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
            if (index < 0)
                return false;
            bool value = true;
            if (index + 1 < args.Count && (args[index + 1].Equals("true", StringComparison.OrdinalIgnoreCase) || args[index + 1].Equals("false", StringComparison.OrdinalIgnoreCase)))
            {
                value = args[index + 1].Equals("true", StringComparison.OrdinalIgnoreCase);
                args.RemoveAt(index + 1);
            }
            args.RemoveAt(index);
            return value;
        }

        // Keyboard binds are imported and exported only on request (--include-keyboard).
        // One-device games (IGameDeviceLimit) in native mode: binds on more joysticks than the game reads cannot all work.
        private static void WarnDeviceLimit(IGameIntegration game, List<GameInputBinding> bindings, GameIoResult result)
        {
            IGameDeviceLimit limit = game as IGameDeviceLimit;
            if (limit == null || EngineVJoy.LoadSettings().IsAnyVirtual(game.GameId))
                return;
            List<string> devices = bindings.Where(b => EngineVJoy.IsJoystickDevice(b.Device)).Select(b => b.Device).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (devices.Count > limit.MaxJoysticks)
                result.Warnings.Add(game.DisplayName + " reads " + (limit.MaxJoysticks == 0 ? "no joystick" : limit.MaxJoysticks == 1 ? "one joystick" : limit.MaxJoysticks.ToString(CultureInfo.InvariantCulture) + " joysticks") +
                                    ", the binds use " + devices.Count.ToString(CultureInfo.InvariantCulture) + " (" + string.Join(", ", devices) + "). " + limit.DeviceLimitNote +
                                    " Switch it to virtual mode: engine vjoy mode " + game.GameId + " " + limit.SuggestedMode + ".");
        }

        // A game JoyPro has no mouse writer for: its mouse binds stay out, each named once.
        private static List<GameInputBinding> WithoutUnsupportedMouse(IGameIntegration game, List<GameInputBinding> bindings, GameIoResult result)
        {
            if (game is IGameMouseBinds || game is IGameKeyList)
                return bindings;
            foreach (GameInputBinding binding in bindings.Where(b => b.IsMouse))
            {
                result.BindingsSkipped++;
                result.Warnings.Add("Relation '" + binding.RelationName + "': JoyPro does not write mouse binds for " + game.DisplayName + "; set " + binding.Input + " in the game.");
            }
            return bindings.Where(b => !b.IsMouse).ToList();
        }

        private static List<GameInputBinding> WithoutKeyboard(List<GameInputBinding> bindings, bool includeKeyboard, GameIoResult result, string verb)
        {
            if (includeKeyboard)
                return bindings;
            int keyboard = bindings.Count(b => b.IsKeyboard);
            int mouse = bindings.Count(b => b.IsMouse);
            if (keyboard > 0)
                result.Steps.Add(keyboard.ToString(CultureInfo.InvariantCulture) + " keyboard bind(s) not " + verb + " (add --include-keyboard to include them).");
            if (mouse > 0)
                result.Steps.Add(mouse.ToString(CultureInfo.InvariantCulture) + " mouse bind(s) not " + verb + " (add --include-keyboard to include them).");
            return bindings.Where(b => !b.IsKeyOrMouse).ToList();
        }
    }
}
