using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace JoyPro.Engine
{
    // Per-profile sync records (2.7.8, docs/sync-watcher.md#several-profiles). The game's record (<data>\Sync\<game>.json)
    // says what JoyPro last saw of the game, whichever profile was open. A change taken over into (or ignored in) one
    // profile made it "known" for every profile: a tester took 12 DCS changes into a second profile, opened their main
    // profile and it was never offered them. Now every record written with a profile (engine --profile: export, import,
    // sync apply, sync accept) is also kept for that profile (<data>\Sync\profiles\<key>\<game>.json, profile.txt names
    // the profile). When the game's last record is a take-over or an ignore (game-side changes) that this profile has not
    // matched, status, diff and apply use the profile's own record, so those changes are offered to this profile too. After
    // another profile's export the game's record stays in charge (the game then holds that profile's binds, no change
    // made in the game). A profile that never exported to or imported from a game (and keeps sync marks, 2.5.0+) is never
    // asked about it.
    internal static partial class EngineSync
    {
        private const string ProfilesSyncFolder = "profiles";

        // The profile of this run (engine --profile), as a short stable key; null without one.
        internal static string ProfileSyncKey()
        {
            string path = EngineProfileHistory.ProfilePath;
            if (string.IsNullOrWhiteSpace(path))
                return null;
            try
            {
                string full = Path.GetFullPath(Environment.ExpandEnvironmentVariables(path.Trim().Trim('"')));
                if (!File.Exists(full))
                    return null;
                return ShortHash(full.TrimEnd('\\', '/').ToLowerInvariant());
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static string ProfileSyncDirectory(string key)
        {
            return Path.Combine(SyncDirectory(), ProfilesSyncFolder, key);
        }

        private static SyncRecord FindProfileRecord(string gameId, string configPath)
        {
            string key = ProfileSyncKey();
            if (key == null || string.IsNullOrWhiteSpace(configPath))
                return null;
            return LoadDocument(gameId, ProfileSyncDirectory(key)).Configs.FirstOrDefault(c => c != null && SamePath(c.ConfigPath, configPath));
        }

        // The record status, diff and apply compare with: the profile's own one when the game's last record holds changes
        // made in the game (taken over or ignored, maybe in another profile) that this profile has not matched yet;
        // otherwise the game's record.
        private static SyncRecord FindRecord(string gameId, string configPath)
        {
            SyncRecord global = FindGlobalRecord(gameId, configPath);
            SyncRecord own = FindProfileRecord(gameId, configPath);
            return ChooseRecord(global, own);
        }

        private static SyncRecord ChooseRecord(SyncRecord global, SyncRecord own)
        {
            if (own == null)
                return global;
            if (global == null)
                return own;
            if (string.Equals(own.Fingerprint, global.Fingerprint, StringComparison.Ordinal))
                return global;
            return IsGameSideReason(global.Reason) ? own : global;
        }

        private static bool IsGameSideReason(string reason)
        {
            return string.Equals(reason, "apply", StringComparison.OrdinalIgnoreCase) || string.Equals(reason, "accept", StringComparison.OrdinalIgnoreCase);
        }

        private static void SaveProfileRecord(string gameId, SyncRecord record)
        {
            string key = ProfileSyncKey();
            if (key == null || record == null)
                return;
            string directory = ProfileSyncDirectory(key);
            SaveRecord(gameId, record, directory);
            try
            {
                File.WriteAllText(Path.Combine(directory, "profile.txt"), Path.GetFullPath(EngineProfileHistory.ProfilePath) + Environment.NewLine, new UTF8Encoding(false));
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // Diagnostics only.
            }
        }

        // A profile that keeps sync marks (2.5.0+), has no record of its own for the game and never exported to nor
        // imported from it (also not before 2.5.0, judged by the game's record of that export): the game's changes are none
        // of its business, it is never asked about them.
        private static bool ProfileNeverSyncedWith(SyncGame game, SyncRecord global)
        {
            if (ProfileSyncKey() == null)
                return false;
            List<string> synced = InternalDataManagement.SyncedGames;
            if (synced == null || synced.Count == 0)
                return false;
            if (ProfileSynced(game.Id, "export") || ProfileSynced(game.Id, "import"))
                return false;
            if (global != null && global.ProfileKeys != null && global.ProfileKeys.Count > 0)
            {
                HashSet<string> recorded = new HashSet<string>(global.ProfileKeys, StringComparer.Ordinal);
                List<string> mine = ProfileKeysOf(game);
                if (mine.Count > 0 && mine.Count(recorded.Contains) * 2 >= mine.Count)
                    return false;
            }
            return true;
        }
    }
}
