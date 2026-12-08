using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using JoyPro.DeviceReference;

namespace JoyPro.Gui.Services;

// (2.7.7, tester with two "MOZA AB9 FFB Base" - the AB9 and the MTP throttle on its RJ11 port - and three "SimHub
// Controller Remapper Bridge") Devices that report the same name (and USB id) as another connected device are told apart
// by their instance: the answer to "Which one is it?" / Model... / Wrong device? (grips.json) and the picture choice
// (picture-mode.json, pictures.json, the own photo) are kept per instance ("Name {instance GUID}") for them. A single
// device keeps the per-model / per-name choice (Windows gives a device a new GUID now and then). A name once seen twice
// stays "twinned" (<data>\DeviceReference\twins.json): after a restart, before the device list is read, a twin never takes
// over its sibling's answer.
public static class DeviceTwins
{
    private static readonly object Gate = new();
    private static readonly HashSet<string> Connected = new(StringComparer.OrdinalIgnoreCase);
    private static HashSet<string>? twinned;
    private static string twinnedFile = string.Empty;

    public static string File() => Path.Combine(DeviceReferenceService.DataFolder(), "twins.json");

    // The connected devices (JoyPro names with their instance GUIDs) of the latest device list.
    public static void Note(IEnumerable<string> devices)
    {
        List<string> list = (devices ?? []).Where(HasGuid).Select(d => d.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        List<string> newTwins = list.GroupBy(DeviceProbe.RemoveGuid, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key.Trim()).ToList();
        lock (Gate)
        {
            Connected.Clear();
            foreach (string d in list)
                Connected.Add(d);
            HashSet<string> known = Read();
            if (newTwins.All(known.Contains))
                return;
            foreach (string name in newTwins)
                known.Add(name);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(File())!);
                System.IO.File.WriteAllText(File(), JsonSerializer.Serialize(known.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList(),
                    new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                JoyPro.Logging.JoyProLog.Warn("Layout", "The list of devices of one name could not be kept: " + ex.Message);
            }
        }
        foreach (string name in newTwins)
            JoyPro.Logging.JoyProLog.Info("Layout", "Several devices report as \"" + name + "\": their model and picture are kept per device.");
    }

    // Another device of this name is (or was) connected: the choice is the instance's own.
    public static bool IsTwin(string? device)
    {
        if (string.IsNullOrWhiteSpace(device) || !HasGuid(device.Trim()))
            return false;
        string name = DeviceProbe.RemoveGuid(device.Trim()).Trim();
        lock (Gate)
        {
            if (Read().Contains(name))
                return true;
            return Connected.Any(c => !string.Equals(c, device.Trim(), StringComparison.OrdinalIgnoreCase) &&
                                      string.Equals(DeviceProbe.RemoveGuid(c).Trim(), name, StringComparison.OrdinalIgnoreCase));
        }
    }

    // A stored key may stand in for the device: its own key always; another instance's key only for a single device (a
    // new GUID of the same device); a key without a GUID (a per-name default) for every device of that name.
    public static bool KeyServes(string key, string device)
    {
        string k = (key ?? string.Empty).Trim(), d = (device ?? string.Empty).Trim();
        if (string.Equals(k, d, StringComparison.OrdinalIgnoreCase))
            return true;
        if (!string.Equals(DeviceProbe.RemoveGuid(k).Trim(), DeviceProbe.RemoveGuid(d).Trim(), StringComparison.OrdinalIgnoreCase))
            return false;
        return !HasGuid(k) || !IsTwin(d);
    }

    // A short tag of the instance for file names (the last 8 hex digits of the GUID; twins of one name differ there).
    // (2.7.8, tester: every twin showed "0000") DirectInput instance GUIDs all end in ...444553540000; the instance is in
    // the first group ({534F0E90-...}). The tag is the first group and the last 4 hex digits.
    public static string Tag(string device)
    {
        string guid = Hex(device);
        return guid.Length >= 12 ? (guid[..8] + guid[^4..]).ToLowerInvariant() : guid.ToLowerInvariant();
    }

    // The tag up to 2.7.7 (the last 8 hex digits: the same for all DirectInput devices): read for pictures kept then.
    public static string LegacyTag(string device)
    {
        string guid = Hex(device);
        return guid.Length >= 8 ? guid[^8..].ToLowerInvariant() : guid.ToLowerInvariant();
    }

    // What the lists show to tell twins apart: 4 hex digits where this device's GUID differs from its connected siblings'
    // (the start of the GUID for DirectInput), without a connected sibling where such GUIDs differ.
    public static string DisplayTag(string device)
    {
        string hex = Hex(device);
        if (hex.Length < 8)
            return string.Empty;
        string name = DeviceProbe.RemoveGuid((device ?? string.Empty).Trim()).Trim();
        List<string> siblings;
        lock (Gate)
        {
            siblings = Connected.Where(c => string.Equals(DeviceProbe.RemoveGuid(c).Trim(), name, StringComparison.OrdinalIgnoreCase))
                .Select(Hex).Where(h => h.Length == hex.Length && !string.Equals(h, hex, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        // (no sibling connected yet: DirectInput GUIDs differ at their start, others at their end)
        int diff = siblings.Count == 0 ? (hex.EndsWith("444553540000", StringComparison.OrdinalIgnoreCase) ? 0 : hex.Length - 4)
            : siblings.Min(h => Enumerable.Range(0, hex.Length).FirstOrDefault(i => char.ToUpperInvariant(h[i]) != char.ToUpperInvariant(hex[i])));
        int start = Math.Min(diff / 4 * 4, hex.Length - 4);
        return hex.Substring(start, 4).ToUpperInvariant();
    }

    private static string Hex(string? device)
    {
        string d = (device ?? string.Empty).Trim();
        int open = d.LastIndexOf('{');
        if (open < 0 || !d.EndsWith('}'))
            return string.Empty;
        return new string(d[(open + 1)..^1].Where(Uri.IsHexDigit).ToArray());
    }

    // For the tests: forget what was connected (the file stays).
    internal static void Reset()
    {
        lock (Gate)
        {
            Connected.Clear();
            twinned = null;
        }
    }

    private static bool HasGuid(string device) => device.EndsWith('}') && device.Contains(" {", StringComparison.Ordinal);

    // The twinned names (cached per data folder; the tests switch folders).
    private static HashSet<string> Read()
    {
        string file = File();
        if (twinned != null && string.Equals(twinnedFile, file, StringComparison.OrdinalIgnoreCase))
            return twinned;
        HashSet<string> read = new(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (System.IO.File.Exists(file))
                read = new(JsonSerializer.Deserialize<List<string>>(System.IO.File.ReadAllText(file, Encoding.UTF8)) ?? [], StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
        }
        twinnedFile = file;
        return twinned = read;
    }
}
