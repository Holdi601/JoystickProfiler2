using System;
using System.IO;
using System.Runtime.InteropServices;

namespace JoyPro.Engine
{
    // The user's Windows folders that games keep their files in: Saved Games, Documents, AppData (Local / Roaming),
    // Downloads, Program Files. Always the known folder Windows reports (a Saved Games folder moved to D:\, Documents
    // redirected into OneDrive), never "%USERPROFILE%\<name>" built by hand.
    // Test hook: JOYPRO_TEST_KNOWN_FOLDERS=<root> makes every one of them <root>\<Name> (SavedGames, Documents,
    // LocalAppData, RoamingAppData, Downloads, UserProfile, ProgramFiles, ProgramFilesX86), and
    // JOYPRO_TEST_KNOWN_FOLDER_<NAME>=<folder> sets one (a moved Saved Games, OneDrive Documents). Then no registry key
    // of a game is read either (GameInstalls.RegistryOff): detection sees only the fixture.
    internal static class KnownFolders
    {
        public const string TestRootVariable = "JOYPRO_TEST_KNOWN_FOLDERS";
        public const string TestFolderVariablePrefix = "JOYPRO_TEST_KNOWN_FOLDER_";

        private static readonly Guid SavedGamesId = new Guid("4C5C32FF-BB9D-43B0-B5B4-2D72E54EAAA4");
        private static readonly Guid DownloadsId = new Guid("374DE290-123F-4565-9164-39C4925E467B");

        public static bool IsTest
        {
            get { return !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(TestRootVariable)); }
        }

        public static string SavedGames()
        {
            string test = TestFolder("SavedGames");
            if (test != null)
                return test;
            string known = KnownFolderPath(SavedGamesId);
            if (known.Length > 0)
                return known;
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return string.IsNullOrWhiteSpace(profile) ? string.Empty : Path.Combine(profile, "Saved Games");
        }

        public static string Documents()
        {
            return TestFolder("Documents") ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        }

        public static string LocalAppData()
        {
            return TestFolder("LocalAppData") ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        }

        public static string RoamingAppData()
        {
            return TestFolder("RoamingAppData") ?? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        }

        public static string Downloads()
        {
            string test = TestFolder("Downloads");
            if (test != null)
                return test;
            string known = KnownFolderPath(DownloadsId);
            if (known.Length > 0)
                return known;
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return string.IsNullOrWhiteSpace(profile) ? string.Empty : Path.Combine(profile, "Downloads");
        }

        public static string Desktop()
        {
            return TestFolder("Desktop") ?? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        }

        public static string UserProfile()
        {
            return TestFolder("UserProfile") ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }

        public static string ProgramFiles()
        {
            return TestFolder("ProgramFiles") ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        }

        public static string ProgramFilesX86()
        {
            return TestFolder("ProgramFilesX86") ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        }

        // The test folder for <name>, or null outside a test.
        private static string TestFolder(string name)
        {
            string own = Environment.GetEnvironmentVariable(TestFolderVariablePrefix + name.ToUpperInvariant());
            if (!string.IsNullOrWhiteSpace(own))
                return own.Trim().Trim('"');
            string root = Environment.GetEnvironmentVariable(TestRootVariable);
            return string.IsNullOrWhiteSpace(root) ? null : Path.Combine(root.Trim().Trim('"'), name);
        }

        private static string KnownFolderPath(Guid id)
        {
            IntPtr outPath = IntPtr.Zero;
            try
            {
                int hr = SHGetKnownFolderPath(id, 0, IntPtr.Zero, out outPath);
                if (hr < 0 || outPath == IntPtr.Zero)
                    return string.Empty;
                string value = Marshal.PtrToStringUni(outPath) ?? string.Empty;
                return value.Trim().TrimEnd('\\', '/');
            }
            catch (Exception)
            {
                return string.Empty;
            }
            finally
            {
                if (outPath != IntPtr.Zero)
                    Marshal.FreeCoTaskMem(outPath);
            }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid rfid, uint dwFlags, IntPtr hToken, out IntPtr ppszPath);
    }
}
