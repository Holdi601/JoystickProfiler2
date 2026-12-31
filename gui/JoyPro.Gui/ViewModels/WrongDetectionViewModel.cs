using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using JoyPro.DeviceReference;
using JoyPro.Gui.Services;

namespace JoyPro.Gui.ViewModels;

// One catalog model in the "Device wrongly detected" list.
public sealed record WrongDetectionChoice(string Id, string Name, string Details)
{
    public override string ToString() => Name;
}

// "Device wrongly detected" (Services/WrongDetection.cs): what JoyPro thought the device is, a search over the device
// catalog, and the user's pick. Confirm remembers the pick and queues the report; the caller then shows the device again.
public sealed partial class WrongDetectionViewModel : ObservableObject
{
    private readonly DeviceCatalog? catalog;
    private readonly string where;

    public WrongDetectionViewModel(string device, string vidPid, string hidName, int axes, int buttons, int hats, IEnumerable<string>? axisNames,
                                   string guessedId, string guessedName, string where, DeviceCatalog? catalog = null)
    {
        Device = device ?? string.Empty;
        VidPid = (vidPid ?? string.Empty).Trim().ToUpperInvariant();
        HidName = (hidName ?? string.Empty).Trim().Length > 0 ? hidName!.Trim() : DeviceProbe.RemoveGuid(Device);
        Axes = axes;
        Buttons = buttons;
        Hats = hats;
        AxisNames = axisNames?.ToList() ?? [];
        GuessedId = guessedId ?? string.Empty;
        GuessedName = guessedName ?? string.Empty;
        this.where = where ?? string.Empty;
        try
        {
            this.catalog = catalog ?? DeviceReferenceService.Catalog;
        }
        catch (Exception)
        {
            this.catalog = null;
        }
        // An empty search lists the models of the device's maker (its USB vendor id) first.
        query = string.Empty;
        Refresh();
    }

    public string Device { get; }

    public string VidPid { get; }

    public string HidName { get; }

    public int Axes { get; }

    public int Buttons { get; }

    public int Hats { get; }

    public List<string> AxisNames { get; }

    public string GuessedId { get; }

    public string GuessedName { get; }

    public string GuessText => GuessedName.Length > 0
        ? T("JoyPro took it for: {0}", GuessedName)
        : T("JoyPro did not know this device.");

    public string ReportsText => T("Windows reports: {0} | USB id {1} | {2} axes, {3} buttons, {4} hats", HidName, VidPid.Length > 0 ? VidPid : T("unknown"), Axes, Buttons, Hats);

    public ObservableCollection<WrongDetectionChoice> Results { get; } = [];

    [ObservableProperty]
    private string query;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanConfirm))]
    private WrongDetectionChoice? selected;

    public bool CanConfirm => Selected != null && !string.Equals(Selected.Id, GuessedId, StringComparison.OrdinalIgnoreCase);

    // The report file of the last Confirm (empty before, and empty when the pick was the grip of the guessed base).
    public string ReportFile { get; private set; } = string.Empty;

    // (2.7.18) Whether the last Confirm queued a report. Not for the grip of the base JoyPro showed (a MOZA AB9 reports
    // the same USB id, name and 128 buttons whatever grip is on it, so the base was right and only the grip was open):
    // that pick is the answer to "Which grip?", remembered like it, not a wrong detection for the device list.
    public bool Reported { get; private set; }

    // The ids of the grips that fit the guessed model when it is a base (empty otherwise).
    private HashSet<string> GripsOfGuess()
    {
        RefDevice? guessed = catalog?.Find(GuessedId);
        if (catalog == null || guessed == null || guessed.Kind != "base")
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return new HashSet<string>(catalog.GripsOf(guessed.Id).Select(g => g.Id), StringComparer.OrdinalIgnoreCase);
    }

    // Whether the pick is a grip of the base JoyPro showed.
    public bool IsGripOfGuess => Selected != null && GripsOfGuess().Contains(Selected.Id);

    partial void OnQueryChanged(string value) => Refresh();

    // The catalog models whose id, name or maker contain every word of the search; with an empty search the models of
    // the device's maker (its USB vendor id) first. At most 200.
    private void Refresh()
    {
        Results.Clear();
        if (catalog == null)
            return;
        string vid = DeviceMatchRules.VidOf(VidPid);
        HashSet<string> grips = GripsOfGuess();
        string[] words = (Query ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        IEnumerable<RefDevice> found = catalog.Devices.Where(d => d.Origin == "catalog" || d.Origin == "user")
            .Where(d => words.All(w => d.Id.Contains(w, StringComparison.OrdinalIgnoreCase) || d.Name.Contains(w, StringComparison.OrdinalIgnoreCase) ||
                                       d.Vendor.Contains(w, StringComparison.OrdinalIgnoreCase) || d.Names.Any(n => n.Contains(w, StringComparison.OrdinalIgnoreCase))))
            .OrderByDescending(d => grips.Contains(d.Id))
            .ThenByDescending(d => vid.Length > 0 && d.VidPids.Any(v => v.StartsWith(vid + ":", StringComparison.OrdinalIgnoreCase)))
            .ThenBy(d => d.Vendor, StringComparer.OrdinalIgnoreCase)
            .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase);
        foreach (RefDevice d in found.Take(200))
            Results.Add(new WrongDetectionChoice(d.Id, d.Name, d.Vendor + " | " + DeviceReferenceViewModel.KindName(d.Kind) + (d.VidPids.Count > 0 ? " | " + string.Join(", ", d.VidPids.Take(3)) : string.Empty)));
        if (Selected != null && Results.All(r => r.Id != Selected.Id))
            Selected = null;
    }

    // Remembers the pick for the device and queues the report; false without a pick.
    public bool Confirm()
    {
        if (Selected == null)
            return false;
        WrongDetection.Remember(Device, VidPid, Selected.Id);
        ReportFile = string.Empty;
        Reported = !IsGripOfGuess;
        if (!Reported)
            return true;
        ReportFile = WrongDetection.Queue(new WrongDetectionReport
        {
            AppVersion = AppInfo.Version,
            VidPid = VidPid,
            HidName = HidName,
            Axes = Axes,
            Buttons = Buttons,
            Hats = Hats,
            AxisNames = AxisNames,
            GuessedId = GuessedId,
            GuessedName = GuessedName,
            PickedId = Selected.Id,
            PickedName = Selected.Name,
            Where = where
        });
        return true;
    }
}
