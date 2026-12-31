using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JoyPro.Engine.Games;

namespace JoyPro.Engine
{
    // DCS: the profile's keyboard keys against DCS's default keys and the user's own of each aircraft (GameKeyCheck). As
    // ever, a key the profile binds loses its DCS use when the user said nothing; the user can keep DCS's function on it or
    // put that function on another key. DCS's defaults come back by themselves once the profile leaves a key, so the
    // defaults are compared in every export, also when an earlier export has taken the key already.
    internal static partial class EngineDcsExport
    {
        // "engine keys check": what an export would do with the profile's keys. Reads only.
        internal static List<GameKeyPlan> CheckKeys(string savedGamesPath, List<string> warnings, out int keys, out string reason)
        {
            keys = 0;
            reason = string.Empty;
            EngineDcsExportResult result = new EngineDcsExportResult();
            EngineDcsExportOptions options = NormalizeExportOptions(new EngineDcsExportOptions { Mode = "merge-overwrite", KeepKeyboardDefaults = false });
            string input = ResolveOutputInputPath(Normalize(savedGamesPath));
            List<GameKeyPlan> plans = new List<GameKeyPlan>();
            Dictionary<string, DiffPayload> cleanProfiles = new Dictionary<string, DiffPayload>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, Dictionary<string, DiffPayload>> plane in BuildPayloads(result, options))
            {
                foreach (KeyValuePair<string, DiffPayload> device in plane.Value.Where(d => DeviceKinds.IsKeyboard(d.Key)))
                {
                    keys += device.Value.Keys.Values.Sum(e => e.Added.Count);
                    DeviceFiles files = ResolveDeviceFiles(Path.Combine(input ?? string.Empty, plane.Key, "keyboard"), device.Key, true);
                    DiffPayload clean = LoadCleanProfile(plane.Key, true, files.DcsDevice, cleanProfiles, result);
                    if (clean == null && !File.Exists(files.ExistingDiff ?? string.Empty))
                    {
                        reason = "DCS World: its default keys are not in JoyPro's database yet (Settings, Games, DCS World).";
                        continue;
                    }
                    DiffPayload existing = LoadExistingPayload(files.ExistingDiff, files.ExistingBackup, result, clean);
                    plans.Add(PlanKeys(plane.Key, existing, device.Value, clean, EngineDcsExportMode.MergeOverwrite, options));
                }
            }
            return plans;
        }

        private static GameKeyPress PressOf(string key, IEnumerable<string> reformers)
        {
            return GameKeyCheck.PressOf(DeviceKinds.Keyboard, key, (reformers ?? new List<string>()).Select(r => Il2LegacyInput.KeyboardReformer(KeyboardKeyNames.ToDirectInput(r))));
        }

        private static GameKeyPlan PlanKeys(string plane, DiffPayload existing, DiffPayload generated, DiffPayload clean, EngineDcsExportMode mode, EngineDcsExportOptions options)
        {
            Dictionary<string, ActiveAction> defaults = DefaultsOf(clean == null ? null : clean.Keys);
            List<WantedGameKey> wanted = new List<WantedGameKey>();
            foreach (KeyValuePair<string, DiffEntry> action in generated.Keys.Where(e => e.Value != null))
            {
                foreach (DiffAdded bind in action.Value.Added)
                {
                    GameKeyPress press = PressOf(bind.Key, bind.Reformers);
                    if (press != null)
                        wanted.Add(new WantedGameKey { Relation = bind.RelationName ?? string.Empty, ActionId = action.Key, Action = action.Value.Name ?? string.Empty, Aircraft = plane, Press = press, Source = bind });
                }
            }
            List<GameKeyUse> uses = new List<GameKeyUse>();
            foreach (KeyValuePair<string, ActiveAction> action in defaults)
                foreach (DiffAdded bind in action.Value.Binds)
                    AddUse(uses, plane, action, bind, true);
            // The user's own keys in the file (the game's, not the ones JoyPro wrote).
            foreach (KeyValuePair<string, ActiveAction> action in ActiveOf(existing == null ? null : existing.Keys, new Dictionary<string, ActiveAction>()))
                foreach (DiffAdded bind in action.Value.Binds.Where(b => string.IsNullOrWhiteSpace(b.RelationName)))
                    AddUse(uses, plane, action, bind, false);
            // (add keeps what is in the file by itself)
            return mode == EngineDcsExportMode.Add ? new GameKeyPlan() : GameKeyCheck.Plan("DCS", "DCS World", uses, wanted, GameKeyAnswer.Replace, true);
        }

        // Every key DCS has in an aircraft now: its defaults without the ones the user's file removes, plus the file's own.
        // savedGames "": the folder found on this PC. Null: JoyPro has no default list of this aircraft.
        internal static List<GameKeyUse> KeyUsesOf(string savedGames, string plane, List<string> warnings)
        {
            EngineDcsExportResult notes = new EngineDcsExportResult();
            List<string> roots = string.IsNullOrWhiteSpace(savedGames)
                ? new[] { GamePathDiscovery.DiscoverDcs(new List<string>()).PreferredConfigPath }.Concat(EngineDcsDefaultsStrip.ResolveSavedGamesPaths(null)).Where(p => !string.IsNullOrWhiteSpace(p)).ToList()
                : new List<string> { savedGames };
            DeviceFiles files = roots.Select(r => ResolveDeviceFiles(Path.Combine(ResolveOutputInputPath(Normalize(r)) ?? string.Empty, plane, "keyboard"), DeviceKinds.Keyboard, true)).FirstOrDefault(f => File.Exists(f.ExistingDiff ?? string.Empty));
            DiffPayload clean = LoadCleanProfile(plane, true, files == null ? null : files.DcsDevice, new Dictionary<string, DiffPayload>(StringComparer.OrdinalIgnoreCase), notes);
            if (clean == null)
                return null;
            DiffPayload existing = files == null ? null : LoadExistingPayload(files.ExistingDiff, files.ExistingBackup, notes, clean);
            warnings.AddRange(notes.Warnings);
            Dictionary<string, ActiveAction> defaults = DefaultsOf(clean.Keys);
            List<GameKeyUse> uses = new List<GameKeyUse>();
            foreach (KeyValuePair<string, ActiveAction> action in ActiveOf(existing == null ? null : existing.Keys, defaults))
                foreach (DiffAdded bind in action.Value.Binds)
                {
                    ActiveAction standard;
                    int before = uses.Count;
                    AddUse(uses, plane, action, bind, defaults.TryGetValue(action.Key, out standard) && standard.Has(InputSignature(bind)));
                    if (uses.Count > before)
                        uses[before].IsJoyPro = !string.IsNullOrWhiteSpace(bind.RelationName);
                }
            return uses;
        }

        private static void AddUse(List<GameKeyUse> uses, string plane, KeyValuePair<string, ActiveAction> action, DiffAdded bind, bool isDefault)
        {
            GameKeyPress press = PressOf(bind.Key, bind.Reformers);
            if (press != null)
                uses.Add(new GameKeyUse { Action = action.Key, Title = action.Value.Name, Aircraft = plane, Input = press.Input, Modifiers = press.Modifiers.ToList(), IsCurrent = true, IsDefault = isDefault, CanChange = true });
        }

        // Keep: the profile's bind stays out and DCS's function has its key again. Move: DCS's function gets the new key.
        private static void ApplyKeyPlan(GameKeyPlan plan, DiffPayload existing, DiffPayload generated, EngineDcsExportResult result)
        {
            foreach (DiffEntry entry in generated.Keys.Values.Where(e => e != null))
                entry.Added.RemoveAll(b => plan.LeftOut.Contains(b));
            result.SkippedTakenInputs.AddRange(plan.Skipped());
            result.Warnings.AddRange(plan.Problems());
            foreach (GameKeyConflict conflict in plan.Conflicts)
            {
                DiffEntry entry;
                if (conflict.Effect == GameKeyAnswer.Keep)
                {
                    if (existing == null)
                        continue;
                    if (existing.Keys.TryGetValue(conflict.GameActionId, out entry) && entry != null)
                        entry.Removed.RemoveAll(r => SamePress(r.Key, r.Reformers, conflict.Press));
                    if (existing.Keys.TryGetValue(conflict.ActionId, out entry) && entry != null)
                        entry.Added.RemoveAll(b => SamePress(b.Key, b.Reformers, conflict.Press));
                    continue;
                }
                result.GameKeys.Add(conflict.Aircraft + "\t" + conflict.InputText + ": DCS used it for '" + conflict.GameAction + "', now '" + conflict.Action + "'" +
                                    (conflict.Effect == GameKeyAnswer.Move ? "; '" + conflict.GameAction + "' is on " + conflict.MoveTo + " now" : string.Empty));
            }
            foreach (GameKeyMove move in plan.Moves)
            {
                DiffEntry entry;
                if (!generated.Keys.TryGetValue(move.GameActionId, out entry) || entry == null)
                    generated.Keys[move.GameActionId] = entry = new DiffEntry { Name = plan.Conflicts.First(c => c.GameActionId == move.GameActionId).GameAction };
                entry.Added.Add(new DiffAdded { Key = KeyboardKeyNames.ToDcs(move.To.Input), Reformers = move.To.Modifiers.Select(KeyboardKeyNames.ToDcs).ToList() });
            }
        }

        private static bool SamePress(string key, List<string> reformers, string token)
        {
            GameKeyPress press = PressOf(key, reformers);
            return press != null && string.Equals(press.Token, token, StringComparison.OrdinalIgnoreCase);
        }

        // One line per key and functions, with the aircraft it goes for.
        private static IEnumerable<string> GroupedGameKeys(List<string> lines)
        {
            return lines.Select(l => l.Split(new[] { '\t' }, 2)).Where(p => p.Length == 2).GroupBy(p => p[1], StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.Key + " (" + string.Join(", ", g.Select(p => p[0]).Distinct(StringComparer.OrdinalIgnoreCase)) + ")");
        }
    }
}
