using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JoyPro.DeviceReference;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;

namespace JoyPro.Gui.ViewModels;

// One grip of a grip-taking base for one aircraft (engine devices grips list); Aircraft "*" = every aircraft ("Always this
// grip", not asked again).
public sealed record AircraftGripEntry(string Device, string Aircraft, string Grip, string GripName);

// (2.7.7) A grip per aircraft (docs/device-reference.md "A grip per aircraft"): the profile keeps the grip each aircraft
// is flown with on a base that takes several grips; the Layout page, the cheat sheets, the kneeboard and the HUD show the
// grip of the aircraft shown.
// Asked per aircraft only on a base whose owner swaps grips: "I swap grips on this base between aircraft" next to the
// base's grip picker, unticked by default (most own one grip), kept in the profile (Pr0file.GripSwapBases). Unticked, every
// aircraft flies the base's grip as on a base with one grip.
public sealed partial class MainWindowViewModel
{
    public const string AlwaysAircraft = "*";

    private readonly List<AircraftGripEntry> aircraftGrips = [];

    private readonly List<string> gripSwapBases = [];

    public IReadOnlyList<AircraftGripEntry> AircraftGrips => aircraftGrips;

    // The bases whose owner swaps grips between aircraft (engine devices grips list: SwapBases).
    public IReadOnlyList<string> GripSwapBases => gripSwapBases;

    // The JSON of "engine devices grips": { ..., SwapBases: [ "<device>" ] }.
    public static List<string> ParseGripSwapBases(string? output)
    {
        List<string> bases = [];
        try
        {
            using JsonDocument doc = JsonDocument.Parse(ExtractJsonPayload(output ?? string.Empty));
            if (!doc.RootElement.TryGetProperty("SwapBases", out JsonElement swap) || swap.ValueKind != JsonValueKind.Array)
                return bases;
            bases.AddRange(swap.EnumerateArray().Where(b => b.ValueKind == JsonValueKind.String).Select(b => b.GetString() ?? string.Empty).Where(b => b.Length > 0));
        }
        catch (JsonException)
        {
        }
        return bases;
    }

    // The base is asked for a grip per aircraft: ticked, or some aircraft has a grip of its own on it (a profile from
    // before the switch; the engine ticks it then too).
    public static bool SwapsGrips(IEnumerable<string> swapBases, IEnumerable<AircraftGripEntry> entries, string device) =>
        swapBases.Any(b => SameGripDevice(b, device)) || entries.Any(e => e.Aircraft != AlwaysAircraft && SameGripDevice(e.Device, device));

    internal bool SwapsGrips(string device) => SwapsGrips(gripSwapBases, aircraftGrips, device);

    // The JSON of "engine devices grips": { Grips: [ { Device, Aircraft, Grip, GripName } ] }.
    public static List<AircraftGripEntry> ParseAircraftGrips(string? output)
    {
        List<AircraftGripEntry> entries = [];
        try
        {
            using JsonDocument doc = JsonDocument.Parse(ExtractJsonPayload(output ?? string.Empty));
            if (!doc.RootElement.TryGetProperty("Grips", out JsonElement grips) || grips.ValueKind != JsonValueKind.Array)
                return entries;
            foreach (JsonElement item in grips.EnumerateArray())
            {
                string device = ReadJsonString(item, "Device"), aircraft = ReadJsonString(item, "Aircraft"), grip = ReadJsonString(item, "Grip");
                if (device.Length > 0 && aircraft.Length > 0 && grip.Length > 0)
                    entries.Add(new AircraftGripEntry(device, aircraft, grip, ReadJsonString(item, "GripName")));
            }
        }
        catch (JsonException)
        {
        }
        return entries;
    }

    private void SetAircraftGrips(IEnumerable<AircraftGripEntry> entries, IEnumerable<string>? swapBases = null)
    {
        aircraftGrips.Clear();
        aircraftGrips.AddRange(entries);
        if (swapBases != null)
        {
            gripSwapBases.Clear();
            gripSwapBases.AddRange(swapBases);
        }
        OnPropertyChanged(nameof(AircraftGrips));
        OnPropertyChanged(nameof(GripSwapBases));
        NotifyLayoutAircraftGrip();
    }

    // The engine's answer of devices grips: the grips per aircraft and the bases that swap grips.
    private void SetAircraftGrips(string? output) => SetAircraftGrips(ParseAircraftGrips(output), ParseGripSwapBases(output));

    // Reads the profile's grips per aircraft (after the devices, a setup or an Expand applied).
    private async Task LoadAircraftGripsAsync()
    {
        if (string.IsNullOrWhiteSpace(ProfilePath) || EnginePath is not { Length: > 0 })
        {
            SetAircraftGrips([], []);
            return;
        }
        EngineCommandResult? result = await RunEngineAsync(["devices", "grips", "list"], includeProfile: true, mutatesProfile: false,
            busyLabel: N("Reading the grips per aircraft..."), forceText: false, background: true, countsAsBusy: false);
        if (result?.ExitCode == 0)
            SetAircraftGrips(result.StandardOutput);
    }

    // The grip an aircraft is flown with on a base: its own, else the one picked for the base, else "Always this grip",
    // else (an aircraft without an answer on a base whose grip is known only per aircraft) the grip known there: the one
    // most aircraft fly, the same count the first by name; null when none was said (the engine's best fit). Same order
    // as the engine (EngineAircraftGrips.For and Assumed).
    public static string? GripForAircraft(IEnumerable<AircraftGripEntry> entries, string device, string? plane, string? baseGrip)
    {
        List<AircraftGripEntry> own = entries.Where(e => SameGripDevice(e.Device, device)).ToList();
        string aircraft = NormalizeAircraft(plane);
        if (aircraft.Length > 0 && own.FirstOrDefault(e => string.Equals(e.Aircraft, aircraft, StringComparison.OrdinalIgnoreCase)) is { } mine)
            return mine.Grip;
        if (baseGrip is { Length: > 0 })
            return baseGrip;
        if (own.FirstOrDefault(e => e.Aircraft == AlwaysAircraft)?.Grip is { Length: > 0 } always)
            return always;
        return aircraft.Length == 0 ? null
            : own.Where(e => e.Aircraft != AlwaysAircraft && e.Grip.Length > 0).GroupBy(e => e.Grip, StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase).Select(g => g.Key).FirstOrDefault();
    }

    // The device of a grip answer is this device: as the engine reads it (EngineAircraftGrips.SameDevice): one GUID is
    // one device under any name, two GUIDs that differ are two devices, a name without GUID stands for every device of
    // that name ("--grip \"F-16C SSC@F-16C_50=...\"" on the command line).
    internal static bool SameGripDevice(string? key, string? device)
    {
        string a = (key ?? string.Empty).Trim(), b = (device ?? string.Empty).Trim();
        if (a.Length == 0 || b.Length == 0)
            return false;
        if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
            return true;
        if (a.EndsWith('}') && b.EndsWith('}'))
            return string.Equals(a[a.LastIndexOf('{')..], b[b.LastIndexOf('{')..], StringComparison.OrdinalIgnoreCase);
        return string.Equals(DeviceProbe.RemoveGuid(a), DeviceProbe.RemoveGuid(b), StringComparison.OrdinalIgnoreCase);
    }

    internal string? GripForAircraft(string device, string? plane) => GripForAircraft(aircraftGrips, device, plane, BaseGripOf(device));

    // The aircraft's own grip (not the base's, not "Always"), null when it has none.
    internal string? OwnAircraftGrip(string device, string? plane)
    {
        string aircraft = NormalizeAircraft(plane);
        return aircraft.Length == 0 ? null
            : aircraftGrips.FirstOrDefault(e => SameGripDevice(e.Device, device) && string.Equals(e.Aircraft, aircraft, StringComparison.OrdinalIgnoreCase))?.Grip;
    }

    private static string? BaseGripOf(string device)
    {
        try
        {
            return DeviceReferenceService.GripOf(device) is { Length: > 0 } grip && !grip.StartsWith(DeviceReferenceService.ClassChoicePrefix, StringComparison.OrdinalIgnoreCase)
                ? grip
                : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    // "DCS:F-16C_50", "DCS · F-16C_50", "DCS|F-16C_50" -> "F-16C_50".
    public static string NormalizeAircraft(string? plane)
    {
        string text = (plane ?? string.Empty).Trim();
        int dot = text.IndexOf(" · ", StringComparison.Ordinal);
        if (dot > 0)
            text = text[(dot + 3)..];
        int split = text.IndexOfAny([':', '|']);
        if (split > 0 && split < text.Length - 1)
            text = text[(split + 1)..];
        return text.Trim();
    }

    // Keeps (grip != null) or forgets the grip of an aircraft ("*" = every aircraft) in the profile: one version of the
    // profile history, Undo brings the old one back.
    internal async Task<bool> SetAircraftGripAsync(string device, string aircraft, string? grip)
    {
        if (string.IsNullOrWhiteSpace(device) || string.IsNullOrWhiteSpace(aircraft) || string.IsNullOrWhiteSpace(ProfilePath))
            return false;
        List<string> args = grip is { Length: > 0 }
            ? ["devices", "grips", "set", device, "--aircraft", aircraft, "--grip", grip]
            : ["devices", "grips", "clear", device, "--aircraft", aircraft];
        EngineCommandResult? result = await RunEngineAsync(args, includeProfile: true, mutatesProfile: true, busyLabel: N("Keeping the grip..."), forceText: false);
        if (result?.ExitCode != 0)
            return false;
        SetAircraftGrips(result.StandardOutput);
        return true;
    }

    // The grip every aircraft flies when the base stops swapping grips: the base's own, else "Always this grip", else the
    // grip most aircraft flew on it (the same count: the first by name); null when none is known.
    public static string? OneGripFor(IEnumerable<AircraftGripEntry> entries, string device, string? baseGrip)
    {
        if (baseGrip is { Length: > 0 })
            return baseGrip;
        List<AircraftGripEntry> own = entries.Where(e => SameGripDevice(e.Device, device) && e.Grip.Length > 0).ToList();
        return own.FirstOrDefault(e => e.Aircraft == AlwaysAircraft)?.Grip
               ?? own.GroupBy(e => e.Grip, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                   .Select(g => g.Key).FirstOrDefault();
    }

    // "I swap grips on this base between aircraft" ticked or unticked (kept in the profile, one version of the profile
    // history). Unticked with grips per aircraft kept: asked first; they are forgotten and every aircraft flies one grip
    // (the base's, else the one most aircraft flew: it becomes the base's grip). Undo brings them back.
    internal async Task<bool> SetGripSwapAsync(string device, bool on)
    {
        if (string.IsNullOrWhiteSpace(device) || string.IsNullOrWhiteSpace(ProfilePath) || SwapsGrips(device) == on)
            return false;
        string? keep = null;
        if (!on)
        {
            List<AircraftGripEntry> own = aircraftGrips.Where(e => e.Aircraft != AlwaysAircraft && SameGripDevice(e.Device, device)).ToList();
            keep = OneGripFor(aircraftGrips, device, BaseGripOf(device));
            if (own.Count > 0)
            {
                string name = keep is { Length: > 0 } && DeviceReferenceService.Catalog.Find(keep) is { } grip ? grip.DisplayName : T("grip on the base");
                if (!await ConfirmAsync(T("Use one grip for every aircraft?"),
                        T("The grips picked per aircraft on the {0} are forgotten: every aircraft flies the {1}. Undo brings them back.", DeviceDisplayName(device), name),
                        T("Use one grip")))
                    return false;
            }
        }
        EngineCommandResult? result = await RunEngineAsync(["devices", "grips", "swap", device, on ? "on" : "off"], includeProfile: true, mutatesProfile: true,
            busyLabel: N("Keeping the grip..."), forceText: false);
        if (result?.ExitCode != 0)
            return false;
        if (!on && keep is { Length: > 0 } && BaseGripOf(device) == null)
        {
            try
            {
                DeviceReferenceService.SetGrip(device, keep);
            }
            catch (Exception)
            {
                // An unwritable grips file: the planners take the grip the base was found as.
            }
        }
        SetAircraftGrips(result.StandardOutput);
        layoutGripAircraft = string.Empty;
        StatusText = on ? T("{0}: JoyPro asks which grip each aircraft is flown with.", DeviceDisplayName(device))
                        : T("{0}: one grip for every aircraft.", DeviceDisplayName(device));
        return true;
    }

    // The --grip options of the engine planners: the base grips are passed by the callers; these add every aircraft's
    // own grip and "Always this grip" of the profile (the engine reads them from the profile too; passing them keeps a
    // not yet saved answer).
    internal IEnumerable<string> AircraftGripArguments(IEnumerable<AircraftGripEntry>? extra = null)
    {
        Dictionary<string, AircraftGripEntry> all = new(StringComparer.OrdinalIgnoreCase);
        // (a grip per aircraft only on a base that swaps grips)
        foreach (AircraftGripEntry entry in aircraftGrips.Concat(extra ?? []).Where(e => e.Aircraft == AlwaysAircraft || SwapsGrips(e.Device)))
            all[entry.Device + "@" + entry.Aircraft] = entry;
        foreach (AircraftGripEntry entry in all.Values)
        {
            yield return "--grip";
            yield return entry.Device + "@" + entry.Aircraft + "=" + entry.Grip;
        }
    }

    // Some base is flown with another grip in the one aircraft than in the other (the HUD reads its devices again).
    internal bool HudGripsDiffer(string fromPlane, string toPlane) =>
        aircraftGrips.Select(g => g.Device).Distinct(StringComparer.OrdinalIgnoreCase)
            .Any(device => !string.Equals(GripForAircraft(device, fromPlane), GripForAircraft(device, toPlane), StringComparison.OrdinalIgnoreCase));

    // ------------------------------------------------------------------ the Layout page

    // A grip picked while an aircraft is shown: for this aircraft only, or for all aircraft (kept in the UI settings).
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LayoutGripForAllAircraft))]
    private bool layoutGripThisAircraftOnly = true;

    public bool LayoutGripForAllAircraft
    {
        get => !LayoutGripThisAircraftOnly;
        set => LayoutGripThisAircraftOnly = !value;
    }

    // The aircraft the Layout page shows (its menu titles), empty for the relation names.
    public string LayoutShownAircraft => IsPlanePreview(out _, out string plane) ? plane : string.Empty;

    public bool ShowLayoutGripScope => HasReferenceGripChoices && LayoutShownAircraft.Length > 0 && LayoutSwapsGrips;

    // "I swap grips on this base between aircraft" next to the grip picker: a base that takes more than one grip.
    public bool ShowLayoutGripSwap => HasReferenceGripChoices && deviceReference?.GripChoices.Count > 1;

    // The switch of the base shown (ticked or unticked in the profile at once).
    public bool LayoutSwapsGrips
    {
        get => deviceReference is { DeviceName.Length: > 0 } reference && SwapsGrips(reference.DeviceName);
        set
        {
            if (deviceReference is not { DeviceName.Length: > 0 } reference || value == LayoutSwapsGrips)
                return;
            _ = ToggleLayoutGripSwapAsync(reference.DeviceName, value);
        }
    }

    private async Task ToggleLayoutGripSwapAsync(string device, bool on)
    {
        await SetGripSwapAsync(device, on);
        // (cancelled or failed: the box shows the kept state again)
        OnPropertyChanged(nameof(LayoutSwapsGrips));
        NotifyLayoutAircraftGrip();
        await ShowGripOfShownAircraftAsync();
    }

    public string LayoutGripThisAircraftText => T("For the {0} only", LayoutShownAircraft);

    // "The F/A-18C flies with its own grip" under the grip picker, with a way back to the grip of all aircraft.
    public bool LayoutAircraftHasOwnGrip => deviceReference != null && LayoutShownAircraft.Length > 0 &&
                                            OwnAircraftGrip(deviceReference.DeviceName, LayoutShownAircraft) != null;

    public string LayoutAircraftGripText => T("The {0} has a grip of its own on this base.", LayoutShownAircraft);

    private void NotifyLayoutAircraftGrip()
    {
        OnPropertyChanged(nameof(LayoutShownAircraft));
        OnPropertyChanged(nameof(ShowLayoutGripScope));
        OnPropertyChanged(nameof(ShowLayoutGripSwap));
        OnPropertyChanged(nameof(LayoutSwapsGrips));
        OnPropertyChanged(nameof(LayoutGripThisAircraftText));
        OnPropertyChanged(nameof(LayoutAircraftHasOwnGrip));
        OnPropertyChanged(nameof(LayoutAircraftGripText));
    }

    // The aircraft whose own grip the Layout page shows now (its sheet is kept under the aircraft), empty otherwise.
    private string layoutGripAircraft = string.Empty;

    // The key the shown sheet is kept under for the cheat sheets: the device, or the device and the aircraft whose own
    // grip is shown.
    private string CalloutPointerOf(string device) =>
        layoutGripAircraft.Length > 0 ? DeviceReferenceService.AircraftCalloutKey(device, layoutGripAircraft) : device;

    // The shown aircraft changed (Layout page preview): the base shows that aircraft's grip.
    internal async Task ShowGripOfShownAircraftAsync()
    {
        NotifyLayoutAircraftGrip();
        DeviceReferenceViewModel? reference = deviceReference;
        if (reference?.Model == null || reference.DeviceName.Length == 0 || !reference.HasGripChoices)
            return;
        string device = reference.DeviceName;
        string plane = LayoutShownAircraft;
        string? wanted = plane.Length > 0 ? GripForAircraft(device, plane) : BaseGripOf(device);
        string ownAircraft = plane.Length > 0 && OwnAircraftGrip(device, plane) != null ? plane : string.Empty;
        if (wanted == null || string.Equals(wanted, reference.Model.Id, StringComparison.OrdinalIgnoreCase))
        {
            layoutGripAircraft = ownAircraft;
            return;
        }
        layoutGripAircraft = ownAircraft;
        await ShowDeviceReferenceForAsync(device, wanted);
    }

    // A grip picked on the Layout page: for the shown aircraft only (kept in the profile), else for the base (every
    // aircraft without a grip of its own; the shown aircraft's own grip is forgotten).
    internal async Task OnLayoutGripChosenAsync(string device, RefDevice grip)
    {
        string plane = LayoutShownAircraft;
        // (a grip for this aircraft only: on a base that swaps grips; else the base's grip, as with one grip)
        if (plane.Length > 0 && LayoutGripThisAircraftOnly && SwapsGrips(device))
        {
            string? baseGrip = BaseGripOf(device);
            // (the base's grip: the aircraft has none of its own any more)
            bool same = string.Equals(baseGrip, grip.Id, StringComparison.OrdinalIgnoreCase);
            // (at once: the sheet of the grip now shown is kept under the aircraft, not the base)
            layoutGripAircraft = same ? string.Empty : plane;
            if (await SetAircraftGripAsync(device, plane, same ? null : grip.Id))
            {
                StatusText = same ? T("The {0} flies with the grip of all aircraft again.", plane) : T("Kept for the {0}: {1}", plane, grip.DisplayName);
            }
            NotifyLayoutAircraftGrip();
            return;
        }
        try
        {
            DeviceReferenceService.SetGrip(device, grip.Id);
        }
        catch (Exception)
        {
            return;
        }
        layoutGripAircraft = string.Empty;
        if (plane.Length > 0 && OwnAircraftGrip(device, plane) != null)
            await SetAircraftGripAsync(device, plane, null);
        NotifyLayoutAircraftGrip();
        if (lastHudDevices.Count > 0)
            _ = RebuildDeviceCardsAsync();
    }

    // "Use the grip of all aircraft": the shown aircraft's own grip is forgotten.
    [RelayCommand]
    private async Task UseAllAircraftGripAsync()
    {
        DeviceReferenceViewModel? reference = deviceReference;
        string plane = LayoutShownAircraft;
        if (reference == null || plane.Length == 0)
            return;
        if (await SetAircraftGripAsync(reference.DeviceName, plane, null))
        {
            layoutGripAircraft = string.Empty;
            StatusText = T("The {0} flies with the grip of all aircraft again.", plane);
            await ShowGripOfShownAircraftAsync();
        }
    }

    // The cheat sheets and the kneeboard: the sheet of each aircraft with a grip of its own the Layout page showed
    // ("<device>@<aircraft>=<sheet>"); the engine draws the grip itself for the others.
    internal List<string> AircraftLayoutMapArguments(IEnumerable<string> devices)
    {
        List<string> args = [];
        foreach (AircraftGripEntry entry in aircraftGrips.Where(e => e.Aircraft != AlwaysAircraft && devices.Any(d => SameGripDevice(e.Device, d))))
        {
            string? sheet = DeviceReferenceService.CalloutFileOf(DeviceReferenceService.AircraftCalloutKey(entry.Device, entry.Aircraft));
            if (sheet == null)
                continue;
            args.AddRange(["--layout-map", entry.Device + "@" + entry.Aircraft + "=" + (MultiViewStore.PageForSheet(sheet) ?? sheet)]);
        }
        return args;
    }
}
