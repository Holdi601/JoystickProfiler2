using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace JoyPro
{
    public static class MainStructure
    {
        private const string EngineDataFolderName = "Engine";
        private const string EngineMetaFileName = "engine.meta.json";
        private const string EngineLastProfileFileName = "last.pr0file";

        public static bool EngineMode = false;
        public static Action<string> EngineNotification = null;
        public static bool loadKeyboard = false;
        public static string PROGPATH = Environment.CurrentDirectory;
        public static MetaSave msave = new MetaSave();

        public static void NoteError(Exception exception)
        {
            if (exception == null)
                return;

            Write(exception.ToString());
        }

        public static void Write(string message)
        {
            string line = "[" + DateTime.UtcNow.ToString("O") + "]\t" + (message ?? string.Empty);
            if (EngineNotification != null)
            {
                EngineNotification(line);
            }
            else
            {
                Console.Error.WriteLine(line);
            }
        }

        public static void LoadMetaLast()
        {
            string metaPath = GetMetaPath();
            if (!File.Exists(metaPath))
            {
                if (msave == null)
                    msave = new MetaSave();
                return;
            }

            try
            {
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                serializer.MaxJsonLength = int.MaxValue;
                MetaSave loaded = serializer.Deserialize<MetaSave>(File.ReadAllText(metaPath));
                msave = loaded ?? new MetaSave();
            }
            catch
            {
                msave = new MetaSave();
            }
        }

        // Best effort: the engine's own small state must never fail a command (2.7.6 stopped every save of a user whose
        // Documents folder Windows protected: the meta file was in Documents\JoyPro).
        public static void SaveMetaOnly()
        {
            if (msave == null)
                msave = new MetaSave();

            try
            {
                string directory = GetEngineDataPath();
                if (!Directory.Exists(directory))
                    Directory.CreateDirectory(directory);

                JavaScriptSerializer serializer = new JavaScriptSerializer();
                serializer.MaxJsonLength = int.MaxValue;
                string payload = serializer.Serialize(msave);
                WriteTextWithRetry(GetMetaPath(), payload);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException)
            {
                JoyPro.Logging.JoyProLog.Debug("Profile", "Engine meta not saved (best effort): " + ex.Message);
            }
        }

        public static void SaveMetaLast()
        {
            SaveMetaOnly();
            InternalDataManagement.SaveProfileTo(GetLastProfilePath(), false);
        }

        // An engine run without --profile from the command line goes on with the last profile; the app (JOYPRO_CALLER=gui)
        // gives the profile it means with every call, and no profile means no profile (2.7.6 counted the binds of an old
        // last profile as the new user's: the setup wizard did not ask about the game's own binds).
        public static bool LoadsLastProfileWithoutProfile
        {
            get { return string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("JOYPRO_CALLER")); }
        }

        public static void AfterLoad()
        {
            if (!LoadsLastProfileWithoutProfile)
                return;
            string preferred = msave == null ? string.Empty : (msave.lastOpenedLocation ?? string.Empty);
            if (TryLoadProfileIfExists(preferred))
                return;

            TryLoadProfileIfExists(GetLastProfilePath());
        }

        private static bool TryLoadProfileIfExists(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return false;
            if (!File.Exists(path))
                return false;

            try
            {
                InternalDataManagement.LoadProfile(path);
                return true;
            }
            catch
            {
                return false;
            }
        }

        // <data>\Engine (data = JOYPRO_DATA_DIR, the folder the user picked, else %LOCALAPPDATA%\JoyPro2). Up to 2.7.6 the
        // engine used Documents\JoyPro, JoyPro 1's own folder: it read JoyPro 1's last.pr0file as "the last profile" and
        // could not write at all where Windows protects Documents (Controlled folder access). That folder is JoyPro 1's
        // again: the engine never writes there.
        internal static string GetEngineDataPath()
        {
            return Path.Combine(global::JoyPro.Logging.JoyProDataFolder.Root(), EngineDataFolderName);
        }

        internal static string GetMetaPath()
        {
            return Path.Combine(GetEngineDataPath(), EngineMetaFileName);
        }

        internal static string GetLastProfilePath()
        {
            return Path.Combine(GetEngineDataPath(), EngineLastProfileFileName);
        }

        private static void WriteTextWithRetry(string path, string text)
        {
            const int maxAttempts = 5;
            for (int attempt = 1; attempt <= maxAttempts; attempt++)
            {
                try
                {
                    using (FileStream stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
                    using (StreamWriter writer = new StreamWriter(stream, Encoding.UTF8))
                    {
                        writer.Write(text ?? string.Empty);
                    }
                    return;
                }
                catch (IOException) when (attempt < maxAttempts)
                {
                    Thread.Sleep(25 * attempt);
                }
            }

            throw new IOException("Could not write metadata file after retries: " + path);
        }
    }
}
