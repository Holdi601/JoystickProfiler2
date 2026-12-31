using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace JoyPro.Engine.Games
{
    // OpenKneeboard (openkneeboard.com): shows kneeboards over flight sims. A program next to the games, not a game
    // (IGameCompanion): its buttons are bound, imported and exported like a game's (docs/games/openkneeboard.md).
    //  - %LOCALAPPDATA%\OpenKneeboard\Settings\Profiles\<profile guid>\DirectInput.json (OpenKneeboardProfiles): "Devices"
    //    -> "{instance GUID}" -> "ButtonBindings" [{ "Action", "Buttons": [..] }], ID, Kind, Name. The program writes every
    //    connected device, without "ButtonBindings" while it has none. Several buttons of one binding are pressed
    //    together, all of one device.
    //  - A button is a 64-bit number: type in the bits from 48 (0 button counted from 0, 1 hat, 2 mouse wheel); a hat holds
    //    its number from bit 32 and the direction in 1/100 degrees.
    //  - Place and layout of the file checked with OpenKneeboard 1.12.16, the rest read from its public source.
    internal sealed class OpenKneeboardIntegration : IGameIntegration, IGameCompanion, IGameBuiltInCatalog, IGameConfigPathResolver, IGameConfigNote, IGameActionWords
    {
        public const string Id = "OpenKneeboard";
        // DIJOYSTATE2, what the program reads of a controller.
        private const int MaxButtons = 128;
        private const int MaxHats = 4;

        public string GameId { get { return Id; } }
        public string DisplayName { get { return "OpenKneeboard"; } }
        public IReadOnlyList<string> Aliases { get; } = new[] { "openkneeboard", "okb" };
        public string DbFolder { get { return Id; } }
        public bool Experimental { get { return true; } }
        public bool ExclusiveFlightSim { get { return false; } }
        public string Notes { get { return "Start OpenKneeboard after the export, so that it reads the new buttons."; } }
        public IReadOnlyList<string> ProcessNames { get; } = new[] { "OpenKneeboardApp" };
        public bool SupportsCatalogRefresh { get { return false; } }
        public GameFeature KeyboardBinds { get { return GameFeature.No; } }
        // Only buttons of the same device.
        public GameFeature ModifierBinds { get { return GameFeature.Partial; } }

        // ------------------------------------------------------------------ actions

        private const string Pages = "Pages and tabs";
        private const string Visibility = "Show and hide";
        private const string Views = "View";
        private const string Light = "Brightness and tint";
        private const string Profiles = "Profiles";

        private static readonly string[][] Known =
        {
            new[] { "NEXT_PAGE", "Kneeboard next page", Pages },
            new[] { "PREVIOUS_PAGE", "Kneeboard previous page", Pages },
            new[] { "NEXT_TAB", "Kneeboard next tab", Pages },
            new[] { "PREVIOUS_TAB", "Kneeboard previous tab", Pages },
            new[] { "TOGGLE_BOOKMARK", "Kneeboard bookmark on or off", Pages },
            new[] { "NEXT_BOOKMARK", "Kneeboard next bookmark", Pages },
            new[] { "PREVIOUS_BOOKMARK", "Kneeboard previous bookmark", Pages },
            new[] { "TOGGLE_VISIBILITY", "Show or hide the kneeboard", Visibility },
            new[] { "SHOW", "Show the kneeboard", Visibility },
            new[] { "HIDE", "Hide the kneeboard", Visibility },
            new[] { "RECENTER_VR", "Recenter the kneeboard in VR", Views },
            new[] { "TOGGLE_FORCE_ZOOM", "Kneeboard zoom on or off", Views },
            new[] { "CYCLE_ACTIVE_VIEW", "Switch to the next kneeboard", Views },
            new[] { "SWAP_FIRST_TWO_VIEWS", "Swap the first two kneeboards", Views },
            new[] { "REPAINT_NOW", "Redraw the kneeboard", Views },
            new[] { "INCREASE_BRIGHTNESS", "Kneeboard brighter", Light },
            new[] { "DECREASE_BRIGHTNESS", "Kneeboard darker", Light },
            new[] { "TOGGLE_TINT", "Kneeboard tint on or off", Light },
            new[] { "ENABLE_TINT", "Kneeboard tint on", Light },
            new[] { "DISABLE_TINT", "Kneeboard tint off", Light },
            new[] { "NEXT_PROFILE", "Kneeboard next profile", Profiles },
            new[] { "PREVIOUS_PROFILE", "Kneeboard previous profile", Profiles }
        };

        private const string Next = "next forward nächste nächster nächstes nächsten weiter vor vorwärts";
        private const string Previous = "previous prev back last vorherige vorheriger vorheriges vorherigen zurück letzte letzter letztes";
        private const string Page = "page pages flip turn seite seiten blättern umblättern blatt";
        private const string Tab = "tab tabs reiter register karteikarte";
        private const string Bookmark = "bookmark bookmarks lesezeichen marke merken";
        private const string Toggle = "toggle on off switch an aus ein umschalten schalten";
        private const string Brightness = "brightness light screen helligkeit licht bildschirm";
        private const string Tint = "tint color colour red night farbe farbton tönung einfärben rot nacht";
        private const string Profile = "profile profil";
        private const string ViewWords = "view kneeboard kneeboards ansicht kniebrett kniebretter";

        private static readonly Dictionary<string, string> OtherWords = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "NEXT_PAGE", Next + " " + Page },
            { "PREVIOUS_PAGE", Previous + " " + Page },
            { "NEXT_TAB", Next + " " + Tab },
            { "PREVIOUS_TAB", Previous + " " + Tab },
            { "TOGGLE_BOOKMARK", Toggle + " " + Bookmark + " set add remove setzen hinzufügen entfernen" },
            { "NEXT_BOOKMARK", Next + " " + Bookmark },
            { "PREVIOUS_BOOKMARK", Previous + " " + Bookmark },
            { "TOGGLE_VISIBILITY", Toggle + " show hide visible open close zeigen anzeigen einblenden ausblenden verstecken öffnen schließen" },
            { "SHOW", "show visible open on zeigen anzeigen einblenden öffnen an ein" },
            { "HIDE", "hide invisible close off ausblenden verstecken schließen aus" },
            { "RECENTER_VR", "recenter center centre reset position vr headset zentrieren ausrichten mitte brille zurücksetzen" },
            { "TOGGLE_FORCE_ZOOM", Toggle + " zoom bigger larger magnify enlarge vergrößern größer lupe" },
            { "CYCLE_ACTIVE_VIEW", Next + " switch cycle change second other wechseln umschalten zweites anderes " + ViewWords },
            { "SWAP_FIRST_TWO_VIEWS", "swap exchange switch second two tauschen vertauschen zweites beide " + ViewWords },
            { "REPAINT_NOW", "redraw repaint refresh reload update neu zeichnen aktualisieren laden" },
            { "INCREASE_BRIGHTNESS", "brighter brighten increase up more heller erhöhen mehr " + Brightness },
            { "DECREASE_BRIGHTNESS", "darker dim dimmer darken decrease down less dunkler dimmen abdunkeln verringern weniger " + Brightness },
            { "TOGGLE_TINT", Toggle + " " + Tint },
            { "ENABLE_TINT", "enable on an ein einschalten " + Tint },
            { "DISABLE_TINT", "disable off aus ausschalten " + Tint },
            { "NEXT_PROFILE", Next + " switch change wechseln " + Profile },
            { "PREVIOUS_PROFILE", Previous + " switch change wechseln " + Profile }
        };

        public string WordsOf(string actionId)
        {
            string words;
            return OtherWords.TryGetValue(Canonical(actionId ?? string.Empty), out words) ? words : string.Empty;
        }

        public IEnumerable<string> OwnWords
        {
            get { return new[] { "kneeboard", "kniebrett", "openkneeboard", "okb", "kneepad" }; }
        }

        // An action of an older version of the program under the name it has now.
        internal static string Canonical(string action)
        {
            return string.Equals(action, "SWITCH_KNEEBOARDS", StringComparison.Ordinal) ? "SWAP_FIRST_TWO_VIEWS" : action ?? string.Empty;
        }

        public GameCatalog BuiltInCatalog()
        {
            GameCatalog catalog = new GameCatalog { GameId = GameId };
            foreach (string[] action in Known)
                catalog.Add(new GameAction { Id = action[0], Title = action[1], Category = action[2] });
            return catalog;
        }

        public GameCatalog RefreshCatalog(string sourcePath, GameCatalog current, GameIoResult result)
        {
            result.Errors.Add(DisplayName + " has no DB refresh; its actions ship with JoyPro.");
            return null;
        }

        // ------------------------------------------------------------------ the file

        public List<string> DiscoverConfigPaths(List<string> warnings)
        {
            OpenKneeboardProfiles profiles = OpenKneeboardProfiles.Find();
            return profiles == null ? new List<string>() : new List<string> { profiles.File };
        }

        public string ConfigNote()
        {
            OpenKneeboardProfiles profiles = OpenKneeboardProfiles.Find();
            return profiles == null ? string.Empty : profiles.Note();
        }

        // The program's settings folder (or the folder above it) stands for the active profile's file, a profile's folder
        // for the file in it.
        public string ResolveConfigPath(string path)
        {
            if (!Directory.Exists(path))
                return path;
            string settings = OpenKneeboardProfiles.SettingsFolder();
            OpenKneeboardProfiles profiles = OpenKneeboardProfiles.Find();
            if (profiles != null && (OpenKneeboardProfiles.Same(settings, path.TrimEnd('\\', '/')) || OpenKneeboardProfiles.Same(Path.GetDirectoryName(settings), path.TrimEnd('\\', '/'))))
                return profiles.File;
            return Path.Combine(path, OpenKneeboardProfiles.FileName);
        }

        // The buttons the program uses for this file: its own, or the default profile's for an active profile without buttons
        // of its own. bytes: the file as it was read, null when there is none.
        internal static bool TryOpen(string path, GameIoResult result, out OpenKneeboardDocument document, out byte[] bytes)
        {
            document = null;
            bytes = null;
            OpenKneeboardProfiles profiles = OpenKneeboardProfiles.Find();
            bool own = profiles != null && profiles.IsFile(path);
            if (own && profiles.Note().Length > 0)
                result.Steps.Add(profiles.Note());
            if (File.Exists(path))
            {
                if (!OpenKneeboardDocument.TryLoad(path, result.Errors, out document, out bytes))
                    return false;
            }
            else if (own)
                document = OpenKneeboardDocument.Empty();
            else
            {
                result.Errors.Add("OpenKneeboard's button file was not found: " + path + ". Start OpenKneeboard once, or choose the file.");
                return false;
            }
            if (!own || document.HasDevices || profiles.ParentFile.Length == 0 || !File.Exists(profiles.ParentFile))
                return true;
            OpenKneeboardDocument parent;
            byte[] ignored;
            if (!OpenKneeboardDocument.TryLoad(profiles.ParentFile, result.Errors, out parent, out ignored))
                return false;
            document = document.WithDevicesOf(parent);
            result.Steps.Add("The profile '" + profiles.ActiveName + "' has no buttons of its own: it uses those of OpenKneeboard's default profile.");
            return true;
        }

        // ------------------------------------------------------------------ buttons

        internal static bool TryEncode(JoyInput input, out ulong button)
        {
            button = 0;
            if (input.Kind == JoyInputKind.Button && input.Index >= 0 && input.Index < MaxButtons)
            {
                button = (ulong)input.Index;
                return true;
            }
            if (input.Kind != JoyInputKind.Pov || input.Index < 0 || input.Index >= MaxHats)
                return false;
            button = (1UL << 48) | ((ulong)input.Index << 32) | ((ulong)input.Direction * 4500UL);
            return true;
        }

        internal static bool TryDecode(ulong button, out string token)
        {
            token = string.Empty;
            if (button < MaxButtons)
                token = GameInputTokens.ButtonToken((int)button);
            else if (button >> 48 == 1)
            {
                ulong hat = (button >> 32) & 0xFFFF;
                ulong direction = button & 0xFFFFFFFF;
                if (hat < MaxHats && direction < 36000 && direction % 4500 == 0)
                    token = GameInputTokens.PovToken((int)hat, (int)(direction / 4500));
            }
            return token.Length > 0;
        }

        // The buttons of a binding as JoyPro inputs; null when one of them is none JoyPro knows.
        private static List<string> Tokens(OpenKneeboardDocument.Binding binding)
        {
            if (binding.Buttons == null || binding.Buttons.Count == 0)
                return null;
            List<string> tokens = new List<string>();
            foreach (ulong button in binding.Buttons)
            {
                string token;
                if (!TryDecode(button, out token))
                    return null;
                tokens.Add(token);
            }
            return tokens;
        }

        // Every button the file has, per connected controller in it (JoyPro's device name): also those of actions JoyPro does
        // not know and the parts of combinations. Empty when the file cannot be read.
        internal static Dictionary<string, HashSet<string>> ButtonsInFile(string path, GameDeviceDirectory devices)
        {
            Dictionary<string, HashSet<string>> found = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            OpenKneeboardDocument document;
            byte[] bytes;
            if (!TryOpen(path, new GameIoResult(), out document, out bytes))
                return found;
            foreach (OpenKneeboardDocument.Device device in document.Devices.Where(d => d.IsController))
            {
                GameDevice connected = devices.FindByInstanceGuid(device.Guid);
                if (connected == null || !connected.Connected || string.IsNullOrEmpty(connected.JoyProName))
                    continue;
                HashSet<string> tokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (ulong button in device.Bindings.Where(b => b.Buttons != null).SelectMany(b => b.Buttons))
                {
                    string token;
                    if (TryDecode(button, out token))
                        tokens.Add(token);
                }
                found[connected.JoyProName] = tokens;
            }
            return found;
        }

        private static bool SameButtons(ICollection<ulong> a, ICollection<ulong> b)
        {
            return a != null && b != null && a.Count == b.Count && a.All(b.Contains);
        }

        // ------------------------------------------------------------------ read

        public GameScanResult Read(string configPath, GameCatalog catalog, GameDeviceDirectory devices)
        {
            GameScanResult result = new GameScanResult();
            OpenKneeboardDocument document;
            byte[] bytes;
            if (!TryOpen(configPath, result, out document, out bytes))
                return result;
            if (!document.Devices.Any(d => d.Bindings.Count > 0))
                result.Steps.Add("OpenKneeboard has no buttons bound yet.");
            Dictionary<string, BindMetadata> stored = GameMetadataStore.Load(this, configPath, null);
            int notRead = 0;
            foreach (OpenKneeboardDocument.Device device in document.Devices.Where(d => d.IsController && d.Bindings.Count > 0))
            {
                string name;
                GameDevice connected = devices.FindByInstanceGuid(device.Guid);
                if (connected != null && !string.IsNullOrEmpty(connected.JoyProName))
                    name = connected.JoyProName;
                else
                {
                    if (device.Name.Trim().Length == 0)
                    {
                        result.Warnings.Add("OpenKneeboard has buttons of a controller without a name that is not connected; they were not read.");
                        continue;
                    }
                    if (devices.Devices.Any(d => SameName(d, device.Name)))
                    {
                        result.Warnings.Add("OpenKneeboard still has buttons of '" + device.Name + "' under an id Windows no longer uses for it (another USB port, or a second one that is not connected); they were not read.");
                        continue;
                    }
                    name = GameDeviceDirectory.BuildJoyProName(device.Name.Trim(), device.Guid);
                    result.Warnings.Add("'" + device.Name + "' is not connected; its OpenKneeboard buttons were read with the name from the file.");
                }

                List<KeyValuePair<string, List<string>>> known = new List<KeyValuePair<string, List<string>>>();
                foreach (OpenKneeboardDocument.Binding binding in device.Bindings)
                {
                    GameAction action = catalog.Find(Canonical(binding.Action));
                    List<string> tokens = action == null ? null : Tokens(binding);
                    if (tokens == null)
                        notRead++;
                    else
                        known.Add(new KeyValuePair<string, List<string>>(action.Id, tokens));
                }
                foreach (KeyValuePair<string, List<string>> binding in known)
                {
                    string main = MainButton(binding.Key, name, binding.Value, known, stored);
                    result.Bindings.Add(new GameInputBinding
                    {
                        ActionId = binding.Key,
                        Device = name,
                        Input = main,
                        Reformers = binding.Value.Where(t => t != main).Select(t => Reformer(name, t)).ToList()
                    });
                }
            }
            if (notRead > 0)
                result.Warnings.Add(notRead.ToString(CultureInfo.InvariantCulture) + (notRead == 1 ? " binding" : " bindings") + " of OpenKneeboard with an action or a button JoyPro does not know; JoyPro leaves " + (notRead == 1 ? "it" : "them") + " as they are.");
            return result;
        }

        private static bool SameName(GameDevice device, string name)
        {
            string deviceName;
            Guid guid;
            return GameDeviceDirectory.TryParseJoyProName(device.JoyProName, out deviceName, out guid) && string.Equals(deviceName, name.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        // An existing modifier of the profile keeps its name; a new one is named after its button, as in the other games.
        private static string Reformer(string device, string token)
        {
            Modifier modifier = InternalDataManagement.GetModifierWithKeyCombo(device, token);
            return modifier != null && !modifier.sw ? modifier.toReformerString() : token + "§" + device + "§" + token + "§False";
        }

        // Which button of a combination is the bind and which are the modifiers; the program does not tell them apart. As the
        // profile has it, as JoyPro exported it, else: modifiers of the profile first, then the buttons that are in more
        // combinations of the device, then the lower number.
        private string MainButton(string action, string device, List<string> tokens, List<KeyValuePair<string, List<string>>> all, Dictionary<string, BindMetadata> stored)
        {
            if (tokens.Count == 1)
                return tokens[0];
            foreach (string token in tokens)
            {
                List<string> others = tokens.Where(t => t != token).Select(t => Reformer(device, t)).ToList();
                if (stored.ContainsKey(GameMetadataStore.Key(action, device, false, token, others)) || InProfile(action, device, token, others))
                    return token;
            }
            return tokens.Select((token, place) => new { token, place })
                .OrderBy(t => InternalDataManagement.GetModifierWithKeyCombo(device, t.token) != null ? 1 : 0)
                .ThenBy(t => all.Count(b => b.Value.Count > 1 && b.Value.Contains(t.token)))
                .ThenByDescending(t => t.token.StartsWith("JOY_BTN_POV", StringComparison.Ordinal) ? 1 : 0)
                .ThenByDescending(t => ButtonNumber(t.token)).ThenByDescending(t => t.place).First().token;
        }

        private static int ButtonNumber(string token)
        {
            JoyInput input;
            return GameInputTokens.TryParse(token, out input) ? input.Index * 8 + input.Direction : 0;
        }

        private bool InProfile(string action, string device, string token, List<string> others)
        {
            string wanted = GameProfileBridge.BuildSignature(device, false, token, others);
            foreach (KeyValuePair<string, Relation> entry in InternalDataManagement.AllRelations)
            {
                Relation relation = entry.Value;
                if (relation == null || relation.NODES == null || !relation.NODES.Any(n => n != null && string.Equals((n.ID ?? string.Empty).Trim(), action, StringComparison.OrdinalIgnoreCase) && GameRegistry.GameMatches(this, n.Game)))
                    continue;
                Bind main;
                InternalDataManagement.AllBinds.TryGetValue(entry.Key, out main);
                if (new[] { relation.bind ?? main }.Concat(MultiBind.Extras(relation)).Any(b => b != null &&
                        string.Equals(GameProfileBridge.BuildSignature(b.Joystick, false, b.JButton, b.AllReformers), wanted, StringComparison.OrdinalIgnoreCase)))
                    return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ write

        private sealed class Wanted
        {
            public GameDevice Device;
            public string Action;
            public List<ulong> Buttons;
            public GameInputBinding Binding;
        }

        public GameIoResult Write(GameExportRequest request)
        {
            GameIoResult result = new GameIoResult();
            OpenKneeboardDocument document;
            byte[] before;
            OpenKneeboardProfiles profiles = OpenKneeboardProfiles.Find();
            if (profiles != null && profiles.Old && profiles.IsFile(request.ConfigPath))
            {
                result.Errors.Add(profiles.Note());
                return result;
            }
            if (!TryOpen(request.ConfigPath, result, out document, out before))
                return result;

            List<Wanted> wanted = new List<Wanted>();
            foreach (GameInputBinding binding in request.Bindings)
            {
                Wanted want = Want(request, document, binding, result);
                if (want != null && !wanted.Any(w => w.Device == want.Device && w.Action == want.Action && SameButtons(w.Buttons, want.Buttons)))
                    wanted.Add(want);
            }

            // JoyPro may only take away what its import reads: known actions with buttons it knows.
            Func<OpenKneeboardDocument.Binding, bool> readable = b => !b.Removed && request.Catalog.Contains(Canonical(b.Action)) && Tokens(b) != null;
            Func<Guid, OpenKneeboardDocument.Binding, bool> isWanted = (guid, b) =>
                wanted.Any(w => w.Device.InstanceGuid == guid && w.Action == Canonical(b.Action) && SameButtons(w.Buttons, b.Buttons));

            foreach (Wanted want in wanted.ToList())
            {
                OpenKneeboardDocument.Device device = document.Find(want.Device.InstanceGuid);
                if (device != null && device.Bindings.Any(b => !b.Removed && Canonical(b.Action) == want.Action && SameButtons(b.Buttons, want.Buttons)))
                {
                    result.BindingsWritten++;
                    continue;
                }
                List<OpenKneeboardDocument.Binding> conflicts = device == null ? new List<OpenKneeboardDocument.Binding>()
                    : device.Bindings.Where(b => !b.Removed && SameButtons(b.Buttons, want.Buttons) && !isWanted(device.Guid, b)).ToList();
                if (conflicts.Count > 0 && request.Mode == GameExportMode.Add)
                {
                    wanted.Remove(want);
                    result.BindingsSkipped++;
                    result.SkippedTakenInputs.Add(new ExportSkippedBind
                    {
                        Game = GameId,
                        Device = want.Binding.Device ?? string.Empty,
                        Input = want.Binding.Input ?? string.Empty,
                        Relation = want.Binding.RelationName ?? string.Empty,
                        Action = want.Action,
                        GameAction = Canonical(conflicts[0].Action)
                    });
                    continue;
                }
                foreach (OpenKneeboardDocument.Binding conflict in conflicts)
                {
                    if (!readable(conflict))
                    {
                        result.Warnings.Add(want.Binding.Describe() + ": OpenKneeboard also has '" + conflict.Action + "' on that button, an action JoyPro does not know; it stays.");
                        continue;
                    }
                    conflict.Removed = true;
                    result.Steps.Add(Title(conflict.Action) + " removed from " + want.Device.JoyProName + " " + want.Binding.Input + ": the profile puts " + Title(want.Action) + " on it.");
                }
                if (device == null)
                {
                    string name;
                    Guid guid;
                    device = document.Add(want.Device.InstanceGuid, GameDeviceDirectory.TryParseJoyProName(want.Device.JoyProName, out name, out guid) ? name : want.Device.JoyProName);
                }
                device.Added.Add(new KeyValuePair<string, List<ulong>>(want.Action, want.Buttons));
                result.BindingsWritten++;
            }

            // The other bindings, by export mode (docs/export.md); only connected controllers that are not kept.
            foreach (OpenKneeboardDocument.Device device in document.Devices.Where(d => d.IsController))
            {
                GameDevice connected = request.Devices.FindByInstanceGuid(device.Guid);
                if (connected == null || connected.Kept || request.Mode == GameExportMode.Add)
                    continue;
                bool written = wanted.Any(w => w.Device == connected);
                bool all = written ? request.Mode == GameExportMode.Clean : request.NukeUnusedDevices;
                foreach (OpenKneeboardDocument.Binding binding in device.Bindings.Where(b => readable(b) && !isWanted(device.Guid, b)).ToList())
                {
                    bool moved = (request.Mode == GameExportMode.MergeOverwrite || request.Mode == GameExportMode.Clean) && wanted.Any(w => w.Action == Canonical(binding.Action));
                    if (!all && !moved)
                        continue;
                    binding.Removed = true;
                    result.Steps.Add(Title(binding.Action) + " removed from " + connected.JoyProName + " " + string.Join(" + ", Tokens(binding)) +
                                     (moved ? ": the profile has it on another button." : ": the profile has nothing on it."));
                }
            }

            if (!document.Changed)
            {
                result.Steps.Add("OpenKneeboard already has these buttons; its file was not changed.");
                if (!request.DryRun)
                    KeepReserved(request, profiles, wanted, document, result);
                return result;
            }
            if (request.DryRun)
            {
                result.Steps.Add("Dry run: OpenKneeboard's button file was not written.");
                return result;
            }
            Save(request.ConfigPath, document.ToBytes(), before, result);
            KeepReserved(request, profiles, wanted, document, result);
            return result;
        }

        // The buttons of the export, for the PC's list of reserved inputs (OpenKneeboardReserved).
        private static void KeepReserved(GameExportRequest request, OpenKneeboardProfiles profiles, List<Wanted> wanted, OpenKneeboardDocument document, GameIoResult result)
        {
            if (result.Errors.Count > 0 || profiles == null || !profiles.IsFile(request.ConfigPath))
                return;
            List<EngineReservedInputs.Item> now = new List<EngineReservedInputs.Item>();
            foreach (Wanted want in wanted)
                OpenKneeboardReserved.Add(now, want.Binding.Device, want.Binding.Input);
            List<EngineReservedInputs.Item> gone = new List<EngineReservedInputs.Item>();
            foreach (OpenKneeboardDocument.Device device in document.Devices.Where(d => d.IsController))
            {
                GameDevice known = request.Devices.FindByInstanceGuid(device.Guid);
                if (known == null)
                    continue;
                // (which button of a combination was the bind is not in the file: any of them may be on the list)
                foreach (string token in device.Bindings.Where(b => b.Removed && Tokens(b) != null).SelectMany(Tokens))
                {
                    if (!device.Bindings.Any(b => !b.Removed && (Tokens(b) ?? new List<string>()).Contains(token)))
                        OpenKneeboardReserved.Add(gone, known.JoyProName, token);
                }
            }
            OpenKneeboardReserved.Keep(now, gone, result.Warnings);
        }

        private static string Title(string action)
        {
            string[] known = Known.FirstOrDefault(k => k[0] == Canonical(action));
            return known == null ? action : "'" + known[1] + "'";
        }

        private Wanted Want(GameExportRequest request, OpenKneeboardDocument document, GameInputBinding binding, GameIoResult result)
        {
            if (binding.IsKeyboard)
                return Skip(result, binding, "keyboard keys are set in OpenKneeboard.");
            JoyInput input;
            if (binding.IsAxis || !GameInputTokens.TryParse(binding.Input, out input) || input.Kind == JoyInputKind.Axis)
                return Skip(result, binding, "OpenKneeboard has no axes, only buttons and hats.");
            GameDevice device = request.Devices.FindByJoyProName(binding.Device);
            if (device == null || device.InstanceGuid == Guid.Empty)
                return Skip(result, binding, "the device is not connected.");
            List<ulong> buttons = new List<ulong>();
            foreach (string reformer in binding.Reformers ?? new List<string>())
            {
                Modifier modifier = Modifier.ReformerToMod(reformer);
                JoyInput key;
                ulong value;
                if (modifier == null || !GameInputTokens.TryParse(modifier.key, out key) || key.Kind == JoyInputKind.Axis || request.Devices.FindByJoyProName(modifier.device) != device)
                    return Skip(result, binding, "OpenKneeboard only takes buttons of the same device together; this modifier is on another one.");
                if (modifier.sw)
                    return Skip(result, binding, "OpenKneeboard has no modifiers that stay on after a press.");
                if (!TryEncode(key, out value))
                    return Skip(result, binding, "OpenKneeboard reads buttons 1-128 and hats 1-4.");
                if (!buttons.Contains(value))
                    buttons.Add(value);
            }
            ulong main;
            if (!TryEncode(input, out main))
                return Skip(result, binding, "OpenKneeboard reads buttons 1-128 and hats 1-4.");
            if (!buttons.Contains(main))
                buttons.Add(main);
            return new Wanted { Device = device, Action = request.Catalog.Find(binding.ActionId).Id, Buttons = buttons, Binding = binding };
        }

        private static Wanted Skip(GameIoResult result, GameInputBinding binding, string reason)
        {
            result.BindingsSkipped++;
            result.Warnings.Add(binding.Describe() + ": " + reason);
            return null;
        }

        // before: the file as it was read, null when there was none. The program may have started or saved meanwhile.
        private void Save(string path, byte[] content, byte[] before, GameIoResult result)
        {
            string temp = path + ".joypro-tmp";
            try
            {
                // The active profile may have no folder yet (nothing of its own); its settings folder is there.
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                GameExportSafety.BackupBeforeOverwrite(path, result.Warnings);
                File.WriteAllBytes(temp, content);
                byte[] now = File.Exists(path) ? File.ReadAllBytes(path) : null;
                if (GameProcessGuard.FindRunning(this).Count > 0)
                    result.Errors.Add(GameProcessGuard.RunningMessage(this, GameProcessGuard.FindRunning(this)));
                else if ((now == null) != (before == null) || (now != null && !now.SequenceEqual(before)))
                    result.Errors.Add("OpenKneeboard's button file changed while JoyPro worked on it. Nothing was written; export again.");
                else
                {
                    SafeFileIo.ReplaceFile(temp, path);
                    result.FilesWritten.Add(path);
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is NotSupportedException || ex is System.ComponentModel.Win32Exception)
            {
                result.Errors.Add("OpenKneeboard's button file could not be written: " + WriteProblems.Text(ex));
            }
            finally
            {
                try
                {
                    if (File.Exists(temp))
                        File.Delete(temp);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    JoyPro.Logging.JoyProLog.Debug("Export", "Temp file stays: " + ex.Message);
                }
            }
            if (result.Errors.Count > 0)
                result.BindingsWritten = 0;
        }
    }
}
