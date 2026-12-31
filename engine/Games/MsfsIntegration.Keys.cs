using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace JoyPro.Engine.Games
{
    // The keyboard and the mouse of MSFS 2020 and 2024 (docs/games/msfs.md "Keyboard and mouse"). The sim keeps them in
    // input profiles of the same format as a joystick's, with the GUID "{0}"; keys are Windows virtual key codes. JoyPro
    // writes only into a profile of the user's own that the sim uses, never into profile_00 and never a preset of its own
    // (a keyboard preset would replace all default keys). Only the combinations of the keys the profile binds are changed.
    internal sealed partial class MsfsIntegration
    {
        // An action with this flag keeps its keys as they are on every keyboard layout (SDK: NO_KEYBOARD_LAYOUT).
        private const int FlagNoKeyboardLayout = 32768;
        private const int MouseWheelUpCode = 5;
        private const int MouseWheelDownCode = 6;
        private static readonly string[] MouseInfos = { "MOUSE_LEFT", "MOUSE_RIGHT", "MOUSE_MIDDLE", "Button4", "Button5", "MOUSE_WHEEL_UP", "MOUSE_WHEEL_DOWN" };

        // The sim's own menu and chat keys: never taken away.
        private static readonly Regex ProtectedKeyAction = new Regex("^(KEY_)?MENU_|CHAT|_MENU(_|$)", RegexOptions.Compiled);
        // Developer tools: not in the list of the sim's keys.
        private static readonly Regex DeveloperContext = new Regex("^(DEBUG|DEVMODE\\w*|EDITOR_\\w+|MISSION_FLOW_TOOLS)$", RegexOptions.Compiled);

        // The key texts (Information) of the sims' own saved keyboard profiles; the codes decide, the texts are only shown.
        private static readonly Dictionary<int, string> KeyInfos2024 = new Dictionary<int, string>
        {
            { 8, "BackSpace" }, { 9, "Tab" }, { 13, "Return" }, { 19, "Pause" }, { 27, "Escape" }, { 32, "space" }, { 33, "Prior" }, { 34, "Next" }, { 35, "End" }, { 36, "Home" },
            { 37, "Left" }, { 38, "Up" }, { 39, "Right" }, { 40, "Down" }, { 45, "Insert" }, { 46, "Delete" }, { 106, "Multiply" }, { 107, "KP_Add" }, { 109, "KP_Subtract" }, { 110, "KP_Delete" },
            { 111, "Divide" }, { 145, "Scroll" }, { 160, "Shift" }, { 161, "Shift" }, { 162, "Control" }, { 163, "Control" }, { 164, "Alt" }, { 165, "Alt" }
        };
        private static readonly Dictionary<int, string> KeyInfos2020 = new Dictionary<int, string>
        {
            { 8, "Backspace" }, { 9, "Tab" }, { 13, "Enter" }, { 19, "Pause" }, { 27, "Esc" }, { 32, "Space" }, { 33, "Page Up" }, { 34, "Page Down" }, { 35, "End" }, { 36, "Home" },
            { 37, "Left" }, { 38, "Up" }, { 39, "Right" }, { 40, "Down" }, { 45, "Insert" }, { 46, "Delete" }, { 106, "Num *" }, { 107, "Num +" }, { 109, "Num -" }, { 110, "Num Del" },
            { 111, "Num /" }, { 145, "Scroll Lock" }, { 160, "Shift" }, { 161, "Right Shift" }, { 162, "Ctrl" }, { 163, "Right Ctrl" }, { 164, "Alt" }, { 165, "Right Alt" }
        };
        private static readonly Dictionary<int, string> KeySigns = new Dictionary<int, string>
        {
            { 186, ";" }, { 187, "=" }, { 188, "," }, { 189, "-" }, { 190, "." }, { 191, "/" }, { 219, "[" }, { 220, "\\" }, { 221, "]" }, { 222, "'" }
        };

        private static string KeyInfo(MsfsProfileFile profile, int code)
        {
            if (profile.KeyDevice == GameKeyInputs.MouseDevice)
                return MouseInfos[code];
            // The text the file itself has for the key.
            foreach (MsfsCombo combo in profile.Actions.SelectMany(a => a.Combos))
            {
                int index = combo.Codes.IndexOf(code);
                if (index >= 0)
                    return combo.Infos[index];
            }
            string text;
            if ((profile.Is2024 ? KeyInfos2024 : KeyInfos2020).TryGetValue(code, out text) || KeySigns.TryGetValue(code, out text))
                return text;
            if (code >= 96 && code <= 105)
                return profile.Is2024 ? string.Empty : "Num " + (code - 96).ToString(CultureInfo.InvariantCulture);
            if (code >= 112 && code <= 123)
                return "F" + (code - 111).ToString(CultureInfo.InvariantCulture);
            return ((char)code).ToString().ToLowerInvariant();
        }

        // The same keys held together, whatever order the file has them in.
        private static bool SameKeys(MsfsCombo a, MsfsCombo b)
        {
            return new HashSet<int>(a.Codes).SetEquals(b.Codes);
        }

        // The contexts that work at the same time are one: every flight context, else the context itself.
        private static string KeyContext(string context)
        {
            return FlightContexts.Contains(context ?? string.Empty) ? "Flight" : context ?? string.Empty;
        }

        private static bool IsProtectedKeyAction(MsfsAction action)
        {
            return !IsManagedContext(action.Context) || ProtectedKeyAction.IsMatch(action.Name);
        }

        private static string OwnKeyProfileHint(string device, string category)
        {
            string name = device.ToLowerInvariant();
            return "JoyPro does not change the sim's default " + name + " profile. In the sim open Controls, choose the " + name + (category.Length > 0 ? " and '" + category + "'" : string.Empty) +
                   ", change one input so the sim saves a profile of your own, close the sim and export again.";
        }

        private static void SkipKeys(GameIoResult result, int count, string reason)
        {
            if (count <= 0)
                return;
            result.BindingsSkipped += count;
            result.Warnings.Add(count.ToString(CultureInfo.InvariantCulture) + " key(s) not written: " + reason);
        }

        // The codes of a key or mouse bind (modifiers first); the text says why MSFS cannot have it.
        private static string EncodeKey(GameInputBinding binding, GameAction action, out Guid device, out MsfsWanted wanted)
        {
            wanted = null;
            device = Guid.Empty;
            GameKeyPress press;
            string reason = GameKeyInputs.TryRead(binding, out press);
            if (reason.Length > 0)
                return reason;
            if (action.IsAxis)
                return "the action needs an axis.";
            MsfsCombo combo = new MsfsCombo();
            if (press.Mouse)
            {
                if (press.Modifiers.Count > 0)
                    return "MSFS keeps the keyboard and the mouse in separate profiles, so a mouse button cannot have a key as modifier.";
                int button;
                if (press.Input == GameKeyInputs.WheelUp)
                    combo.Codes.Add(MouseWheelUpCode);
                else if (press.Input == GameKeyInputs.WheelDown)
                    combo.Codes.Add(MouseWheelDownCode);
                else if (GameKeyInputs.TryMouseButton(press.Input, out button) && button < 5)
                    combo.Codes.Add(button);
                else
                    return "MSFS has no code JoyPro knows for '" + press.Input + "' (mouse buttons 1 to 5 and the wheel).";
            }
            else
            {
                foreach (string key in press.Modifiers.Concat(new[] { press.Input }))
                {
                    int code;
                    if (!GameKeyVirtualCodes.TryGetCode(key, out code))
                        return "JoyPro does not know the MSFS code of the key '" + key + "'.";
                    combo.Codes.Add(code);
                }
                if (press.Modifiers.Any(m => !GameKeyVirtualCodes.IsModifier(m)))
                    return "JoyPro writes only Shift, Ctrl and Alt as modifiers of an MSFS key.";
                if (press.Modifiers.Contains(press.Input))
                    return "the key is its own modifier.";
            }
            device = MsfsProfileFile.KeyDeviceGuid(press.Mouse);
            wanted = new MsfsWanted { ActionId = action.Id, Combo = combo, RelationName = binding.RelationName, Binding = binding };
            return string.Empty;
        }

        // The key or mouse input of a combination; false for one JoyPro has no name for (two ordinary keys together, an
        // unknown code, mouse movement).
        private static bool TryDecodeKeys(MsfsProfileFile profile, MsfsAction action, MsfsCombo combo, out string input, out List<string> modifiers, out bool layout)
        {
            input = string.Empty;
            modifiers = new List<string>();
            layout = false;
            if (profile.KeyDevice == GameKeyInputs.MouseDevice)
            {
                if (combo.Codes.Count != 1 || combo.Codes[0] > MouseWheelDownCode)
                    return false;
                int code = combo.Codes[0];
                input = code == MouseWheelUpCode ? GameKeyInputs.WheelUp : code == MouseWheelDownCode ? GameKeyInputs.WheelDown : GameKeyInputs.MouseButton(code);
                return true;
            }
            List<string> names = combo.Codes.Distinct().Select(GameKeyVirtualCodes.NameOf).ToList();
            if (names.Count == 0 || names.Contains(string.Empty))
                return false;
            List<string> keys = names.Where(n => !GameKeyVirtualCodes.IsModifier(n)).ToList();
            if (keys.Count > 1)
                return false;
            string main = keys.Count == 1 ? keys[0] : names[names.Count - 1];
            input = main;
            modifiers = names.Where(n => n != main).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
            layout = LayoutUnsure(profile, action, main);
            return true;
        }

        // MSFS 2024 keeps the place of a key (US layout) and turns it for the layout in use; not where the action says so,
        // and MSFS 2020 keeps the code of the layout the user has: there the place of some keys is not certain.
        private static bool LayoutUnsure(MsfsProfileFile profile, MsfsAction action, string key)
        {
            return (!profile.Is2024 || (action != null && (action.Flag & FlagNoKeyboardLayout) != 0)) && GameKeyVirtualCodes.DependsOnLayout(key);
        }

        // The keyboard and mouse profiles in use: the named one (--game-profile), else per category as for a joystick;
        // of the user's MSFS 2024 profiles only those the sim's records name.
        private List<MsfsProfileFile> SelectKeyProfiles(string configPath, List<MsfsProfileFile> found, bool forImport, List<string> warnings, List<string> notes)
        {
            if (found.Count == 0)
                return new List<MsfsProfileFile>();
            List<MsfsProfileFile> profiles = found.Where(p => !p.IsPreset).ToList();
            if (!string.IsNullOrWhiteSpace(SelectedProfile) && profiles.Any(p => string.Equals(p.FriendlyName, SelectedProfile, StringComparison.OrdinalIgnoreCase)))
                profiles = profiles.Where(p => string.Equals(p.FriendlyName, SelectedProfile, StringComparison.OrdinalIgnoreCase)).ToList();
            MsfsSimProfile records = null;
            if (sim == 2024 && profiles.Any(p => p.Source == MsfsProfileSourceKind.Steam || p.Source == MsfsProfileSourceKind.Store))
            {
                records = MsfsSimProfile.Load(sim, new[] { MsfsUserProfiles.WgsFolderOf(configPath) });
                List<MsfsProfileFile> unused = profiles.Where(p => (p.Source == MsfsProfileSourceKind.Steam || p.Source == MsfsProfileSourceKind.Store) && records.RecordsOf(p.DeviceGuid).Count > 0 &&
                    !records.RecordsOf(p.DeviceGuid).Any(r => new[] { r.General, r.CategoryPreset, r.AircraftPreset }.Contains(SimProfileName(p), StringComparer.OrdinalIgnoreCase))).ToList();
                if (unused.Count > 0)
                {
                    profiles = profiles.Except(unused).ToList();
                    notes.Add("MSFS keyboard or mouse profile(s) the sim does not use now, not read: " + string.Join(", ", unused.Select(p => "'" + p.FriendlyName + "'")) + ".");
                }
            }
            return SelectPerSlot(profiles, forImport ? records : null, forImport, warnings, notes);
        }

        // Import and scan; the caller leaves the keys out again when the user did not switch the keyboard on.
        private void ReadKeys(string configPath, List<MsfsProfileFile> found, GameCatalog catalog, GameScanResult result)
        {
            List<MsfsProfileFile> profiles = SelectKeyProfiles(configPath, found, ImportReading, result.Warnings, result.Steps);
            if (profiles.Count == 0)
                return;
            List<KeyValuePair<GameInputBinding, MsfsProfileFile>> perAircraft = new List<KeyValuePair<GameInputBinding, MsfsProfileFile>>();
            SortedSet<string> unsure = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            int unnamed = 0, unknown = 0, keys = 0;
            foreach (MsfsProfileFile profile in profiles)
            {
                foreach (MsfsAction action in profile.Actions.Where(a => a.Combos.Count > 0 && IsManagedContext(a.Context)))
                {
                    GameAction cataloged = catalog.Find(action.Name);
                    if (cataloged == null || cataloged.IsAxis)
                    {
                        unknown += action.Combos.Count;
                        continue;
                    }
                    HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (MsfsCombo combo in action.Combos)
                    {
                        string input;
                        List<string> modifiers;
                        bool layout;
                        if (!TryDecodeKeys(profile, action, combo, out input, out modifiers, out layout))
                        {
                            unnamed++;
                            continue;
                        }
                        if (layout)
                        {
                            unsure.Add(input);
                            continue;
                        }
                        if (!seen.Add(GameKeyInputs.Token(profile.KeyDevice, input, modifiers)))
                            continue;
                        GameInputBinding binding = new GameInputBinding { ActionId = cataloged.Id, Device = profile.KeyDevice, Input = input, Reformers = GameKeyInputs.Reformers(modifiers) };
                        keys++;
                        if (profile.RecordAircraft != null)
                            perAircraft.Add(new KeyValuePair<GameInputBinding, MsfsProfileFile>(binding, profile));
                        else
                            result.Bindings.Add(binding);
                    }
                }
            }
            result.Bindings.AddRange(MergePerAircraft(perAircraft));
            result.Steps.Add("MSFS keyboard and mouse profiles of your own read: " + string.Join(", ", profiles.Select(p => "'" + p.FriendlyName + "' (" + p.KeyDevice + (p.CategoryKey.Length > 0 ? ", " + p.CategoryKey : string.Empty) + ")")) +
                             "; " + keys.ToString(CultureInfo.InvariantCulture) + " key(s)" +
                             (unnamed > 0 ? "; " + unnamed.ToString(CultureInfo.InvariantCulture) + " left out that JoyPro cannot show (two ordinary keys together, mouse movement, unknown keys)" : string.Empty) +
                             (unknown > 0 ? "; " + unknown.ToString(CultureInfo.InvariantCulture) + " of functions that are not in JoyPro's list" : string.Empty) + ".");
            if (unsure.Count > 0)
                result.Steps.Add("MSFS keys left out, because on your Windows keyboard layout JoyPro cannot tell which key they are: " + string.Join(", ", unsure) + ".");
        }

        // The keys of the export. MSFS 2024: into the own profiles the sim's records name (Steam folder or Microsoft Store
        // save); MSFS 2020 and a given file or folder: into the own keyboard and mouse profile there.
        private void WriteKeys(GameExportRequest request, GameIoResult result)
        {
            List<GameInputBinding> usable = new List<GameInputBinding>();
            foreach (GameInputBinding binding in request.Bindings)
            {
                GameAction action = request.Catalog.Find(binding.ActionId);
                Guid guid = Guid.Empty;
                MsfsWanted wanted = null;
                string reason = action == null ? "not in the " + DisplayName + " catalog." : EncodeKey(binding, action, out guid, out wanted);
                if (reason.Length > 0)
                {
                    result.BindingsSkipped++;
                    result.Warnings.Add("Relation '" + binding.RelationName + "' (" + binding.ActionId + "): " + reason);
                }
                else
                    usable.Add(binding);
            }
            if (usable.Count == 0)
                return;
            GameExportRequest keys = WithBindings(request, usable);
            string package;
            if (MsfsCommunityPackage.TryGetPackageFolder(request.ConfigPath, out package))
                WriteUserProfilesOf2024(keys, result, true);
            else
                WriteKeyFiles(keys, result);
        }

        private void WriteKeyFiles(GameExportRequest request, GameIoResult result)
        {
            List<MsfsProfileFile> found = new List<MsfsProfileFile>();
            List<string> loadErrors = new List<string>();
            List<MsfsProfileFile> others = LoadProfiles(request.ConfigPath, loadErrors, new List<string>(), false, null, found);
            List<MsfsProfileFile> profiles = SelectKeyProfiles(request.ConfigPath, found, false, result.Warnings, result.Steps);
            Dictionary<string, string> contexts = LearnContexts(others.Concat(found).ToList());
            Dictionary<Guid, Dictionary<string, List<MsfsWanted>>> wantedByDevice = WantedByDevice(request, false);
            int limited = request.Bindings.Count(IsLimited);
            if (limited > 0)
                SkipKeys(result, limited, "they are only for some aircraft, and this profile is used by every aircraft (export with --aircraft <key> to write the relations of one aircraft for all of them).");
            foreach (KeyValuePair<Guid, Dictionary<string, List<MsfsWanted>>> device in wantedByDevice)
            {
                List<MsfsProfileFile> own = profiles.Where(p => p.DeviceGuid == device.Key).ToList();
                string name = device.Key == MsfsProfileFile.MouseGuid ? GameKeyInputs.MouseDevice : GameKeyInputs.Keyboard;
                if (own.Count == 0)
                {
                    int count = device.Value.Sum(e => e.Value.Count);
                    if (found.Any(p => p.DeviceGuid == device.Key))
                        // Several of them: said above.
                        SkipKeys(result, count, "JoyPro does not know which of your " + name.ToLowerInvariant() + " profiles the sim uses.");
                    else
                        SkipKeys(result, count, (loadErrors.Count > 0 ? string.Join(" ", loadErrors) : "no " + name.ToLowerInvariant() + " profile of your own in " + request.ConfigPath + ".") + " " + OwnKeyProfileHint(name, string.Empty));
                    continue;
                }
                foreach (IGrouping<MsfsProfileFile, KeyValuePair<string, List<MsfsWanted>>> part in device.Value.GroupBy(e => own.FirstOrDefault(p => p.Find(e.Key) != null) ?? own.FirstOrDefault(p => !p.Is2024) ?? own[0]))
                    WriteKeyFile(request, part.Key, part.ToDictionary(e => e.Key, e => e.Value, StringComparer.Ordinal), contexts, result);
            }
        }

        private void WriteKeyFile(GameExportRequest request, MsfsProfileFile profile, Dictionary<string, List<MsfsWanted>> wanted, Dictionary<string, string> contexts, GameIoResult result)
        {
            int count = wanted.Sum(e => e.Value.Count);
            string name = "'" + profile.FriendlyName + "' (" + Path.GetFileName(profile.FilePath) + ")";
            if (!MsfsProfileFile.IsWellFormed(SafeFileIo.ReadAllBytes(profile.FilePath)))
            {
                SkipKeys(result, count, "your profile " + name + " is damaged, JoyPro left it as it is. Make a new " + profile.KeyDevice.ToLowerInvariant() + " profile in the sim (Controls), then export again.");
                return;
            }
            string ownershipKey = OwnershipKey(profile.FilePath);
            Dictionary<string, HashSet<string>> owned = GameOwnershipStore.Load(ownershipKey, result.Warnings);
            GameIoResult scratch = new GameIoResult();
            ApplyKeys(profile, request, wanted, owned, contexts, scratch);
            result.Warnings.AddRange(scratch.Warnings);
            result.Steps.AddRange(scratch.Steps);
            result.SkippedTakenInputs.AddRange(scratch.SkippedTakenInputs);
            int skipped = scratch.BindingsSkipped + scratch.SkippedTakenInputs.Count;
            result.BindingsSkipped += skipped;
            result.BindingsWritten += count - skipped;
            string changes = profile.ChangedActions.ToString(CultureInfo.InvariantCulture) + " function(s) of your " + profile.KeyDevice.ToLowerInvariant() + " profile " + name;
            if (request.DryRun)
            {
                result.Steps.Add("Dry run: " + changes + " would change.");
                return;
            }
            if (profile.ChangedActions > 0)
            {
                byte[] bytes = profile.ToBytes();
                if (!MsfsProfileFile.IsWellFormed(bytes))
                {
                    result.Errors.Add("The changed profile " + name + " would not be a readable file, so JoyPro did not write it.");
                    return;
                }
                BackUp(profile.FilePath, result);
                string temp = profile.FilePath + ".joypro-tmp";
                try
                {
                    File.WriteAllBytes(temp, bytes);
                    SafeFileIo.ReplaceFile(temp, profile.FilePath);
                }
                finally
                {
                    if (File.Exists(temp))
                        File.Delete(temp);
                }
                result.FilesWritten.Add(profile.FilePath);
                result.Steps.Add(changes + " changed.");
            }
            else
                result.Steps.Add("Your " + profile.KeyDevice.ToLowerInvariant() + " profile " + name + " already matches.");
            GameOwnershipStore.Save(ownershipKey, GameId, owned);
        }

        // Puts the keys into a profile. A key that another function of the same context has stays there unless the user chose
        // to replace the game's keys; the mouse never takes anything away (looking around, zooming).
        private void ApplyKeys(MsfsProfileFile profile, GameExportRequest request, Dictionary<string, List<MsfsWanted>> wanted, Dictionary<string, HashSet<string>> owned, Dictionary<string, string> contexts, GameIoResult result)
        {
            bool mouse = profile.KeyDevice == GameKeyInputs.MouseDevice;
            string file = "'" + profile.FriendlyName + "'";
            Action<MsfsWanted, string> skip = (item, reason) =>
            {
                result.BindingsSkipped++;
                result.Warnings.Add("Relation '" + item.RelationName + "' (" + item.ActionId + "): " + reason);
            };
            Func<string, string> title = id =>
            {
                GameAction known = request.Catalog.Find(id);
                return known != null && known.Title.Length > 0 ? known.Title : id;
            };
            foreach (KeyValuePair<string, List<MsfsWanted>> entry in wanted)
            {
                MsfsAction action = profile.Find(entry.Key);
                string context = action != null ? action.Context : null;
                if (action == null && !profile.Is2024)
                {
                    // A 2020 file lists only what is bound: the context comes from the user's other profiles or the sim's presets.
                    if (!contexts.TryGetValue(entry.Key, out context) && !PresetContexts().TryGetValue(entry.Key, out context))
                        context = null;
                }
                if (context == null)
                {
                    foreach (MsfsWanted item in entry.Value)
                        skip(item, profile.Is2024
                            ? "your profile " + file + " does not list this function (it belongs to another category of the sim)."
                            : "JoyPro does not know in which group of functions MSFS 2020 keeps it. Set any key for it in the sim once, then export again.");
                    continue;
                }
                if (!IsManagedContext(context))
                {
                    foreach (MsfsWanted item in entry.Value)
                        skip(item, "it is one of the sim's own menu or developer functions (" + context + "), which JoyPro leaves alone.");
                    continue;
                }
                HashSet<string> before;
                owned.TryGetValue(entry.Key, out before);
                // The keys JoyPro gave this function before and the profile no longer has.
                List<MsfsCombo> stale = action == null || before == null || request.Mode == GameExportMode.Add
                    ? new List<MsfsCombo>()
                    : action.Combos.Where(c => before.Contains(c.Signature) && !entry.Value.Any(w => SameKeys(c, w.Combo))).ToList();
                bool present = false;
                foreach (MsfsWanted item in entry.Value)
                {
                    MsfsCombo there = action == null ? null : action.Combos.FirstOrDefault(c => SameKeys(c, item.Combo));
                    if (there != null)
                    {
                        GameOwnershipStore.Add(owned, entry.Key, there.Signature);
                        present = true;
                        continue;
                    }
                    string unsure = mouse ? null : item.Combo.Codes.Select(GameKeyVirtualCodes.NameOf).FirstOrDefault(k => LayoutUnsure(profile, action, k));
                    if (unsure != null)
                    {
                        skip(item, "on your Windows keyboard layout it is not certain which key the sim would use for '" + unsure + "' (its place differs from the US keyboard). Set this key in the sim, or choose another one.");
                        continue;
                    }
                    List<MsfsAction> holders = profile.Actions.Where(a => a != action && KeyContext(a.Context) == KeyContext(context) && a.Combos.Any(c => SameKeys(c, item.Combo))).ToList();
                    // Keys JoyPro wrote for functions the profile has elsewhere now are free.
                    string aircraft = profile.RecordAircraft != null ? string.Join(", ", profile.RecordAircraft) : string.Empty;
                    List<MsfsAction> leaving = holders.Where(h => h.Combos.Where(c => SameKeys(c, item.Combo)).All(c => GameOwnershipStore.Contains(owned, h.Name, c.Signature)) &&
                                                                  request.OwnKeyLeaves(h.Name, GameKeyCheck.PressOf(item.Binding.Device, item.Binding.Input, item.Binding.Reformers), aircraft)).ToList();
                    if (holders.Except(leaving).Any(h => mouse || IsProtectedKeyAction(h) || !request.TakesKey(item.Binding, h.Name, aircraft)))
                    {
                        result.SkippedTakenInputs.Add(GameKeyInputs.Skipped(GameId, item.Binding, string.Join(", ", holders.Except(leaving).Select(h => title(h.Name))), aircraft, request.Catalog));
                        continue;
                    }
                    if (action != null && action.Combos.Count - stale.Count >= 2)
                    {
                        ExportSkippedBind full = GameKeyInputs.Skipped(GameId, item.Binding, "both places of the function hold other keys", string.Empty, request.Catalog);
                        full.Reason = ExportSkippedBind.NoFreeSlot;
                        result.SkippedTakenInputs.Add(full);
                        continue;
                    }
                    foreach (MsfsAction holder in holders)
                    {
                        HashSet<string> tokens;
                        if (owned.TryGetValue(holder.Name, out tokens))
                            tokens.ExceptWith(holder.Combos.Where(c => SameKeys(c, item.Combo)).Select(c => c.Signature).ToList());
                        holder.Combos = holder.Combos.Where(c => !SameKeys(c, item.Combo)).ToList();
                        holder.Changed = true;
                        result.Warnings.Add("Relation '" + item.RelationName + "' (" + item.ActionId + "): " + KeyText(item.Binding) + " was taken from '" + title(holder.Name) + "' in your profile " + file + ".");
                    }
                    List<string> elsewhere = profile.Actions.Where(a => a != action && IsManagedContext(a.Context) && KeyContext(a.Context) != KeyContext(context) && a.Combos.Any(c => SameKeys(c, item.Combo)))
                        .Select(a => title(a.Name) + " (" + a.Context + ")").Distinct().Take(6).ToList();
                    if (elsewhere.Count > 0)
                        result.Steps.Add(KeyText(item.Binding) + " for '" + title(entry.Key) + "' is also used by the sim in other situations: " + string.Join(", ", elsewhere) + ".");
                    if (action == null)
                        action = profile.AddAction(context, entry.Key, FlagDigital);
                    MsfsCombo added = new MsfsCombo { Codes = item.Combo.Codes.ToList(), Infos = item.Combo.Codes.Select(c => KeyInfo(profile, c)).ToList() };
                    MsfsCombo old = stale.FirstOrDefault();
                    if (old != null)
                    {
                        // The key moved: the new one takes the old one's place.
                        action.Combos[action.Combos.IndexOf(old)] = added;
                        stale.Remove(old);
                        before.Remove(old.Signature);
                        result.Steps.Add("Key moved: '" + title(entry.Key) + "' has " + KeyText(item.Binding) + " instead of its earlier key in " + file + ".");
                    }
                    else
                        action.Combos.Add(added);
                    action.Changed = true;
                    GameOwnershipStore.Add(owned, entry.Key, added.Signature);
                    present = true;
                }
                if (!present)
                    continue;
                foreach (MsfsCombo old in stale)
                {
                    action.Combos.Remove(old);
                    action.Changed = true;
                    before.Remove(old.Signature);
                    result.Steps.Add("'" + title(entry.Key) + "' no longer has an earlier key of JoyPro's in " + file + ".");
                }
            }
        }

        private static string KeyText(GameInputBinding binding)
        {
            GameKeyPress press;
            GameKeyInputs.TryRead(binding, out press);
            return string.Join(" + ", press.Modifiers.Concat(new[] { press.Input }));
        }

        // Action -> context of the sim's shipped presets (all devices); empty when the sim is not found.
        private Dictionary<string, string> presetContexts;

        private Dictionary<string, string> PresetContexts()
        {
            if (presetContexts != null)
                return presetContexts;
            presetContexts = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string path in MsfsGameData.PresetFiles(MsfsGameData.Roots(sim, new List<string>())))
            {
                MsfsProfileFile preset;
                if (!MsfsProfileFile.TryLoad(path, new List<string>(), out preset))
                    continue;
                foreach (MsfsAction action in preset.Actions.Where(a => IsManagedContext(a.Context) && !presetContexts.ContainsKey(a.Name)))
                    presetContexts[action.Name] = action.Context;
            }
            return presetContexts;
        }

        public bool LeaveKeysOut { get; set; }
        public bool OneKeyPerFunction { get { return false; } }

        public GameKeyPress GamePress(GameKeyPress press)
        {
            return press;
        }

        // Functions of different situations of the sim (flight, camera, menus) may share a key. Filled by ReadGameKeys.
        private readonly Dictionary<string, HashSet<string>> keyContexts = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);

        public bool KeysMeet(GameCatalog catalog, string actionId, GameKeyUse use)
        {
            HashSet<string> own, other;
            if (!keyContexts.TryGetValue(actionId, out own) || !keyContexts.TryGetValue(use.Action, out other))
                return true;
            // (GameKeyUse.Context names the aircraft category for a flight function, the sim's context for any other.)
            return own.Contains(other.Contains(use.Context) ? use.Context : "Flight");
        }

        // ---- the sim's keys, for the check of the profile's own ----------------------------------------------------

        // The defaults are the shipped keyboard and mouse presets. Current: the user's own profile of a category, else the
        // default one. A flight function is named with the aircraft category of its profile ("Airplane", "Helicopter";
        // "Flight" for MSFS 2020, which has one profile for all), any other one with the sim's context ("COCKPIT_CAMERA").
        public List<GameKeyUse> ReadGameKeys(string configPath, GameCatalog catalog, List<string> warnings)
        {
            List<MsfsProfileFile> found = new List<MsfsProfileFile>();
            if (!string.IsNullOrWhiteSpace(configPath))
                LoadProfiles(configPath, new List<string>(), warnings, true, null, found);
            List<MsfsProfileFile> own = SelectKeyProfiles(configPath, found, true, warnings, new List<string>());
            List<MsfsProfileFile> defaults = new List<MsfsProfileFile>();
            foreach (string path in MsfsGameData.PresetFiles(MsfsGameData.Roots(sim, new List<string>())))
            {
                string file = Path.GetFileName(path);
                MsfsProfileFile preset;
                if ((file.StartsWith("Keyboard", StringComparison.OrdinalIgnoreCase) || file.StartsWith("Mouse", StringComparison.OrdinalIgnoreCase)) &&
                    MsfsProfileFile.TryLoad(path, new List<string>(), out preset) && preset.KeyDevice != null && preset.IsPrimaryPreset)
                    defaults.Add(preset);
            }
            if (defaults.Count == 0)
                warnings.Add(DisplayName + "'s own keyboard presets were not found: only the keys of your own profiles are listed.");
            if (own.Count == 0 && defaults.Count > 0)
                warnings.Add("You have no keyboard profile of your own in " + DisplayName + ": the sim's default keys are listed. JoyPro can write keys once you have one (Controls: change one key of the keyboard).");

            Dictionary<string, GameKeyUse> uses = new Dictionary<string, GameKeyUse>(StringComparer.OrdinalIgnoreCase);
            List<GameKeyUse> keys = new List<GameKeyUse>();
            SortedSet<string> unsure = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            int unnamed = 0;
            Action<MsfsProfileFile, bool, bool> add = (profile, isCurrent, isDefault) =>
            {
                string category = profile.CategoryKey.Length == 0 || profile.IsGeneralCategory ? "Flight" : profile.CategoryKey.Substring(0, 1) + profile.CategoryKey.Substring(1).ToLowerInvariant();
                Dictionary<string, HashSet<string>> owned = isDefault ? null : GameOwnershipStore.Load(OwnershipKey(StableProfilePath(profile)), null);
                foreach (MsfsAction action in profile.Actions.Where(a => !DeveloperContext.IsMatch(a.Context)))
                {
                    HashSet<string> places;
                    if (!keyContexts.TryGetValue(action.Name, out places))
                        keyContexts[action.Name] = places = new HashSet<string>(StringComparer.Ordinal);
                    places.Add(KeyContext(action.Context));
                    foreach (MsfsCombo combo in action.Combos)
                    {
                        string input;
                        List<string> modifiers;
                        bool layout;
                        if (!TryDecodeKeys(profile, action, combo, out input, out modifiers, out layout))
                        {
                            // (Mouse movement is no key.)
                            unnamed += profile.KeyDevice == GameKeyInputs.Keyboard ? 1 : 0;
                            continue;
                        }
                        if (layout)
                            unsure.Add(input);
                        string context = FlightContexts.Contains(action.Context) ? category : action.Context;
                        string id = action.Name + "|" + context + "|" + GameKeyInputs.Token(profile.KeyDevice, input, modifiers);
                        GameKeyUse use;
                        if (!uses.TryGetValue(id, out use))
                        {
                            GameAction known = catalog == null ? null : catalog.Find(action.Name);
                            string text = known != null ? known.Title : MsfsGameData.TitleFromEventName(action.Name);
                            uses[id] = use = new GameKeyUse
                            {
                                Action = action.Name, Title = string.IsNullOrEmpty(text) ? action.Name : text, Device = profile.KeyDevice, Input = input, Modifiers = modifiers, Context = context,
                                CanChange = profile.KeyDevice == GameKeyInputs.Keyboard && known != null && !known.IsAxis && !layout && !IsProtectedKeyAction(action),
                                CanFree = profile.KeyDevice == GameKeyInputs.Keyboard && !layout && !IsProtectedKeyAction(action),
                                Aircraft = profile.RecordAircraft == null ? string.Empty : string.Join(", ", profile.RecordAircraft.Where(a => a.Length > 0))
                            };
                            keys.Add(use);
                        }
                        use.IsCurrent |= isCurrent;
                        use.IsJoyPro |= owned != null && GameOwnershipStore.Contains(owned, action.Name, combo.Signature);
                        use.IsDefault |= isDefault;
                    }
                }
            };
            foreach (MsfsProfileFile profile in own)
                add(profile, true, false);
            foreach (MsfsProfileFile preset in defaults)
                add(preset, !own.Any(p => p.KeyDevice == preset.KeyDevice && (!p.Is2024 || (IsGeneralSlot(p) ? preset.IsGeneralCategory : p.CategoryKey == preset.CategoryKey))), true);
            if (unnamed > 0)
                warnings.Add(unnamed.ToString(CultureInfo.InvariantCulture) + " key combination(s) of the sim are not listed: JoyPro cannot show them (two ordinary keys together, or an unknown key).");
            if (unsure.Count > 0)
                warnings.Add("On your Windows keyboard layout these keys may be in another place than listed: " + string.Join(", ", unsure) + ".");
            return keys;
        }
    }
}
