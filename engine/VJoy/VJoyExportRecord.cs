using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using JoyPro.Engine.Games;

namespace JoyPro.Engine.VJoy
{
    // What the last export of a game wrote with the virtual joystick: the game's mode, the mapping table, its virtual
    // functions and modes, and what the vJoy devices are called. The game's files only hold "vJoy Device, button 7", and
    // the rest lives in the profile: without this record an import into a new profile cannot know which stick that is
    // (docs/virtual-joystick.md "Import into a new profile"). One file per game in <data>\VirtualJoystick\exports.
    internal sealed class VJoyExportRecord
    {
        public string Game { get; set; }
        // UTC, round-trip format.
        public string Written { get; set; }
        public VJoySettings Settings { get; set; }
        // vJoy device number -> its DirectInput name at the export (another one after vJoy was installed again).
        public Dictionary<string, string> DeviceNames { get; set; }
        // The names the user gave the physical devices of the table.
        public Dictionary<string, string> Aliases { get; set; }

        public VJoyExportRecord()
        {
            Game = Written = string.Empty;
            Settings = new VJoySettings();
            DeviceNames = new Dictionary<string, string>();
            Aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        private static string FileOf(string gameId)
        {
            string name = new string((gameId ?? string.Empty).Trim().Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray());
            return Path.Combine(EngineVJoy.DataFolder(), "exports", name + ".json");
        }

        // After an export of the game: the record of a game that uses the virtual joystick; for a native export the old
        // one goes (the game's files hold the physical devices again).
        public static void Remember(string gameId)
        {
            if (string.IsNullOrWhiteSpace(gameId))
                return;
            string file = FileOf(gameId);
            try
            {
                VJoySettings settings = EngineVJoy.LoadSettings();
                if (!settings.RunsFunctions(gameId) || settings.IsAutoXbox(gameId) && settings.FunctionsOf(gameId).Count == 0 && settings.XboxTable(gameId).Count == 0)
                {
                    if (File.Exists(file))
                        File.Delete(file);
                    return;
                }
                VJoyExportRecord record = new VJoyExportRecord
                {
                    Game = gameId.Trim(),
                    Written = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
                    Settings = OfGame(settings, gameId)
                };
                foreach (KeyValuePair<int, string> device in EngineVJoy.DeviceNames(record.Settings.Slots.Select(s => s.Device)))
                    record.DeviceNames[device.Key.ToString(CultureInfo.InvariantCulture)] = device.Value;
                foreach (string source in record.Settings.Slots.Concat(record.Settings.XboxTable(gameId)).Select(s => s.Source.Trim()).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    string alias;
                    if (InternalDataManagement.JoystickAliases != null && InternalDataManagement.JoystickAliases.TryGetValue(source, out alias) && !string.IsNullOrWhiteSpace(alias))
                        record.Aliases[source] = alias;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                string temporary = file + ".tmp";
                File.WriteAllText(temporary, EngineSerialization.ToJson(record), new UTF8Encoding(false));
                if (File.Exists(file))
                    File.Delete(file);
                File.Move(temporary, file);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException)
            {
                JoyPro.Logging.JoyProLog.Warn("VJoy", "The virtual joystick's state of the export of " + gameId + " was not kept", ex);
            }
        }

        public static VJoyExportRecord Load(string gameId)
        {
            string file = FileOf(gameId);
            try
            {
                if (string.IsNullOrWhiteSpace(gameId) || !File.Exists(file))
                    return null;
                VJoyExportRecord record = EngineSerialization.FromJson<VJoyExportRecord>(File.ReadAllText(file));
                if (record == null || record.Settings == null)
                    return null;
                record.Settings.Normalize();
                record.DeviceNames = record.DeviceNames ?? new Dictionary<string, string>();
                record.Aliases = record.Aliases ?? new Dictionary<string, string>();
                return record;
            }
            catch (Exception ex)
            {
                JoyPro.Logging.JoyProLog.Warn("VJoy", "The record of the last export of " + gameId + " could not be read", ex);
                return null;
            }
        }

        // The game's part of the settings (the table is one for every game: it stays whole, so nothing moves later).
        private static VJoySettings OfGame(VJoySettings settings, string gameId)
        {
            VJoySettings copy = VJoySettings.FromJson(settings.ToJson());
            string id = gameId.Trim();
            foreach (string other in copy.Games.Keys.Where(g => !string.Equals(g, id, StringComparison.OrdinalIgnoreCase)).ToList())
                copy.Games.Remove(other);
            foreach (string other in copy.XboxSlots.Keys.Where(g => !string.Equals(g, id, StringComparison.OrdinalIgnoreCase)).ToList())
                copy.XboxSlots.Remove(other);
            foreach (string other in copy.Functions.Keys.Where(g => !string.Equals(g, id, StringComparison.OrdinalIgnoreCase)).ToList())
                copy.Functions.Remove(other);
            foreach (string other in copy.Modes.Keys.Where(g => !string.Equals(g, id, StringComparison.OrdinalIgnoreCase)).ToList())
                copy.Modes.Remove(other);
            return copy;
        }

        // Puts the game's mode, table, functions and modes into the settings of a profile that has nothing for it yet.
        public void RestoreInto(VJoySettings settings, bool untouched)
        {
            string mode = Settings.StoredMode(Game);
            if (mode.Length > 0)
                settings.SetMode(Game, mode);
            if (untouched)
            {
                settings.FirstDevice = Settings.FirstDevice;
                settings.LastDevice = Settings.LastDevice;
                settings.AutoStart = Settings.AutoStart;
                settings.HideDevices = Settings.HideDevices;
                settings.XboxPadGame = Settings.XboxPadGame;
            }
            foreach (VJoySlot slot in Settings.Slots)
            {
                // A table another game filled already keeps its places; such an input gets a new one at the next export.
                if (settings.Slots.Any(s => Same(s.Source, slot.Source) && Same(s.Input, slot.Input) || s.Device == slot.Device && Same(s.Target, slot.Target)))
                    continue;
                settings.Slots.Add(slot);
            }
            List<VJoySlot> xbox = Settings.XboxTable(Game);
            if (xbox.Count > 0 && settings.XboxTable(Game).Count == 0)
                settings.XboxSlots[Game] = xbox;
            List<VirtualFunction> functions;
            if (Settings.Functions.TryGetValue(Game, out functions) && functions.Count > 0 && settings.FunctionsOf(Game).Count == 0)
                settings.Functions[Game] = functions;
            VfModeSet modes = Settings.ModesOf(Game);
            if (modes != null && settings.ModesOf(Game) == null)
                settings.Modes[Game] = modes;
            if (InternalDataManagement.JoystickAliases != null)
            {
                foreach (KeyValuePair<string, string> alias in Aliases)
                {
                    if (!InternalDataManagement.JoystickAliases.ContainsKey(alias.Key))
                        InternalDataManagement.JoystickAliases[alias.Key] = alias.Value;
                }
            }
        }

        private static bool Same(string a, string b)
        {
            return string.Equals((a ?? string.Empty).Trim(), (b ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase);
        }
    }
}
