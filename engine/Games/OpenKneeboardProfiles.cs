using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace JoyPro.Engine.Games
{
    // Which button file OpenKneeboard uses (its Settings.cpp and ProfileSettings.cpp, docs/games/openkneeboard.md):
    //  - Settings\Profiles.json names the profiles, the active and the default one; each profile has a folder
    //    Settings\Profiles\<guid>. While the user has switched profiles off, the default one is active.
    //  - The default profile's DirectInput.json holds its buttons. Another profile's file replaces them all when it has
    //    "Devices"; without a file or without "Devices" the profile uses the default profile's buttons.
    //  - Older versions: Settings\Profiles\<name> with other names in Profiles.json, Settings\DirectInput.json, and
    //    Saved Games\OpenKneeboard. Read when there is nothing newer, never written.
    internal sealed class OpenKneeboardProfiles
    {
        public const string FileName = "DirectInput.json";

        // The button file of the profile the program uses.
        public string File { get; private set; }
        // The default profile's button file when the active profile is another one; else empty.
        public string ParentFile { get; private set; }
        public string ActiveName { get; private set; }
        public bool ActiveIsDefault { get; private set; }
        public int Count { get; private set; }
        // Only an older version's file is there: JoyPro reads it, the program would not read what JoyPro writes there.
        public bool Old { get; private set; }

        private OpenKneeboardProfiles()
        {
            File = ParentFile = ActiveName = string.Empty;
        }

        public static string SettingsFolder()
        {
            return Path.Combine(KnownFolders.LocalAppData(), "OpenKneeboard", "Settings");
        }

        private static string OldSettingsFolder()
        {
            string saved = KnownFolders.SavedGames();
            return saved.Length == 0 ? string.Empty : Path.Combine(saved, "OpenKneeboard");
        }

        // null: OpenKneeboard has no settings on this PC yet.
        public static OpenKneeboardProfiles Find()
        {
            string settings = SettingsFolder();
            OpenKneeboardProfiles found = Read(settings);
            if (found != null)
                return found;
            foreach (string folder in new[] { settings, OldSettingsFolder() }.Where(f => f.Length > 0))
            {
                string file = Path.Combine(folder, FileName);
                if (System.IO.File.Exists(file))
                    return new OpenKneeboardProfiles { File = file, ActiveIsDefault = true, Count = 1, Old = true };
            }
            return null;
        }

        // The profiles of a settings folder; null without a Profiles.json JoyPro can read.
        private static OpenKneeboardProfiles Read(string settings)
        {
            string file = Path.Combine(settings, "Profiles.json");
            OpenKneeboardDocument.Node root;
            if (!System.IO.File.Exists(file) || !OpenKneeboardDocument.TryParse(file, out root))
                return null;
            OpenKneeboardDocument.Node profiles = root.Get("Profiles");
            if (profiles == null)
                return null;
            string folder = Path.Combine(settings, "Profiles");
            if (profiles.Kind == OpenKneeboardDocument.NodeKind.Object)
            {
                // Before 1.9: folder name -> profile, the default one is "default".
                string name = root.String("ActiveProfile");
                OpenKneeboardDocument.Node own = profiles.Get(name);
                if (own == null || !IsFolderName(name))
                    name = "default";
                return new OpenKneeboardProfiles
                {
                    File = Path.Combine(folder, name, FileName),
                    ParentFile = name == "default" ? string.Empty : Path.Combine(folder, "default", FileName),
                    ActiveName = own == null ? string.Empty : own.String("Name").Trim(),
                    ActiveIsDefault = name == "default",
                    Count = profiles.Members.Count,
                    Old = true
                };
            }
            if (profiles.Kind != OpenKneeboardDocument.NodeKind.Array)
                return null;
            Dictionary<Guid, string> names = new Dictionary<Guid, string>();
            foreach (OpenKneeboardDocument.Node profile in profiles.Items)
            {
                Guid guid;
                if (Guid.TryParse(profile.String("Guid"), out guid) && !names.ContainsKey(guid))
                    names[guid] = profile.String("Name").Trim();
            }
            Guid standard, active;
            if (!Guid.TryParse(root.String("DefaultProfile"), out standard) || !names.ContainsKey(standard))
                return null;
            OpenKneeboardDocument.Node enabled = root.Get("Enabled");
            if (enabled == null || enabled.Text != "true" || !Guid.TryParse(root.String("ActiveProfile"), out active) || !names.ContainsKey(active))
                active = standard;
            return new OpenKneeboardProfiles
            {
                File = Path.Combine(folder, active.ToString("D"), FileName),
                ParentFile = active == standard ? string.Empty : Path.Combine(folder, standard.ToString("D"), FileName),
                ActiveName = names[active],
                ActiveIsDefault = active == standard,
                Count = names.Count
            };
        }

        private static bool IsFolderName(string name)
        {
            return name.Length > 0 && name != "." && name != ".." && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
        }

        // Is this path the program's own file in its settings folder on this PC?
        public bool IsFile(string path)
        {
            return Same(File, path);
        }

        internal static bool Same(string a, string b)
        {
            try
            {
                return a.Length > 0 && string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is IOException)
            {
                return false;
            }
        }

        // "OpenKneeboard profile 'Default'." with several profiles also what happens to the others.
        public string Note()
        {
            if (Old)
                return "These are the buttons of an older OpenKneeboard version. JoyPro reads them, but writes only for the current version: update OpenKneeboard and start it once.";
            if (Count < 2)
                return string.Empty;
            string name = "'" + (ActiveName.Length > 0 ? ActiveName : Path.GetFileName(Path.GetDirectoryName(File))) + "'";
            return "OpenKneeboard has " + Count + " profiles. JoyPro uses the active one, " + name + (ActiveIsDefault
                ? ". Profiles without buttons of their own follow it, the others stay as they are."
                : ". The other profiles stay as they are.");
        }
    }
}
