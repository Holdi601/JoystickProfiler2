using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using JoyPro.DeviceReference;

namespace JoyPro.Gui.Services;

// "Device wrongly detected" (2.7.7, docs/device-reference.md#wrong-detection): the user picks the real device from the
// catalog on any device card (Setup wizard, Start / Settings devices, Layout page). JoyPro remembers the pick per device
// (grips.json, the same answer the Layout page's "Which one is it?" keeps: by the device name with and without its
// GUID, and by VID:PID + name) and prepares a report for the catalog: VID:PID, the HID name, the inputs Windows
// reports, what JoyPro guessed and what the user picked. The report waits in <data>\Reports\pending until it is sent
// (SubmitWrongDetection: AutoReportSender posts it to JoyPro's report relay, a GitHub issue, with the user's yes).
public sealed class WrongDetectionReport
{
    public string Kind { get; init; } = "wrong-detection";
    public int Version { get; init; } = 1;
    public string Created { get; init; } = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture);
    public string AppVersion { get; init; } = string.Empty;
    public string VidPid { get; init; } = string.Empty;
    public string HidName { get; init; } = string.Empty;
    public int Axes { get; init; }
    public int Buttons { get; init; }
    public int Hats { get; init; }
    public List<string> AxisNames { get; init; } = [];
    public string GuessedId { get; init; } = string.Empty;
    public string GuessedName { get; init; } = string.Empty;
    public string PickedId { get; init; } = string.Empty;
    public string PickedName { get; init; } = string.Empty;
    public string Where { get; init; } = string.Empty;
}

public static class WrongDetection
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    // <data>\Reports\pending: reports that wait to be sent.
    public static string PendingFolder() => Path.Combine(DeviceCatalog.DataRoot(), "Reports", "pending");

    // The key of a pick by the USB id and the device's name ("4098:BD64|WINCTRL Orion Throttle Base II + ..."): the
    // same product on another PC or after Windows gave it a new GUID.
    public static string VidPidKey(string vidPid, string device)
    {
        string id = (vidPid ?? string.Empty).Trim().ToUpperInvariant();
        string name = DeviceProbe.RemoveGuid(device ?? string.Empty).Trim();
        return id.Length == 0 || name.Length == 0 ? string.Empty : id + "|" + name;
    }

    // Remembers the user's pick for the device (by its name, and by VID:PID + name).
    public static void Remember(string device, string vidPid, string modelId)
    {
        if (string.IsNullOrWhiteSpace(device) || string.IsNullOrWhiteSpace(modelId))
            return;
        DeviceReferenceService.SetChoice(device, modelId);
        // (2.7.7) Not for one of several devices of one name (an AB9 and the MTP on its RJ11 port): the pick is that
        // device's own, the USB id + name would hand it to its sibling.
        string key = DeviceTwins.IsTwin(device) ? string.Empty : VidPidKey(vidPid, device);
        if (key.Length > 0)
            DeviceReferenceService.SetChoice(key, modelId);
    }

    // The user's pick for a device: by its name (with or without GUID), else by VID:PID + name.
    public static string? PickOf(string device, string vidPid)
    {
        try
        {
            if (DeviceReferenceService.ChoiceOf(device) is { Length: > 0 } byName)
                return byName;
            string key = DeviceTwins.IsTwin(device) ? string.Empty : VidPidKey(vidPid, device);
            return key.Length > 0 ? DeviceReferenceService.ChoiceOf(key) : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    // Writes the report into the pending folder; the file path (empty when it could not be written).
    public static string Queue(WrongDetectionReport report)
    {
        try
        {
            string folder = PendingFolder();
            Directory.CreateDirectory(folder);
            string stem = "wrong-detection-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture) + "-" +
                          new string((report.VidPid + "-" + report.PickedId).Where(c => char.IsLetterOrDigit(c) || c == '-').ToArray());
            string file = Path.Combine(folder, stem + ".json");
            for (int n = 2; File.Exists(file); n++)
                file = Path.Combine(folder, stem + "-" + n + ".json");
            File.WriteAllText(file, JsonSerializer.Serialize(report, Options));
            SubmitWrongDetection(file);
            return file;
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    public static List<string> Pending()
    {
        string folder = PendingFolder();
        return Directory.Exists(folder) ? Directory.GetFiles(folder, "wrong-detection-*.json").OrderBy(f => f, StringComparer.Ordinal).ToList() : [];
    }

    // Hands the queued report to the automatic problem reports (AutoReportSender): with the user's yes it is sent in the
    // background (a GitHub issue through JoyPro's report relay), else it waits in <data>\Reports\pending (Settings >
    // Report a problem lists it, "Send now"). Returns whether it was sent right here (never: the send runs in the
    // background).
    public static bool SubmitWrongDetection(string reportFile)
    {
        if (!File.Exists(reportFile))
            return false;
        AutoReports.RaiseQueueChanged();
        AutoReportSender.Kick();
        return false;
    }
}
