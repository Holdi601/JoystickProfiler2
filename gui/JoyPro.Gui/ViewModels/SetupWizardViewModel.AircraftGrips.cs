using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using JoyPro.Gui.Models;

namespace JoyPro.Gui.ViewModels;

// (2.7.7) A grip per aircraft (docs/setup-wizard.md "A grip per aircraft"): on the Priorities step, for each base that
// takes several grips, "Which grip do you fly the F/A-18C with?" per aircraft of the priority list. The grip of the base
// is preselected (or the one the profile keeps for that aircraft); "Always this grip" answers it for every aircraft. The
// plan gets --grip "<device>@<aircraft>=<grip>" and setup apply keeps the answers in the profile.
// Asked only for a base whose owner swaps grips: "I swap grips on this base between aircraft" on the Devices step, unticked
// by default (most own one grip), ticked when the profile keeps grips per aircraft for it, kept in the profile.
public sealed partial class SetupWizardViewModel
{
    public ObservableCollection<SetupAircraftGripItem> AircraftGripRows { get; } = [];

    public bool HasAircraftGripRows => AircraftGripRows.Count > 0;

    // The answers of this wizard: "<device>@<aircraft>" -> grip id, "<device>@*" -> the grip for every aircraft.
    private readonly Dictionary<string, string> gripAnswers = new(StringComparer.OrdinalIgnoreCase);

    // The profile's grips per aircraft (engine devices grips list), read once.
    private List<AircraftGripEntry>? profileAircraftGrips;

    // The profile's bases that swap grips (engine devices grips list: SwapBases).
    private List<string> profileGripSwap = [];

    // The switch as ticked in this wizard: device -> swaps grips (not kept in the profile yet when no profile was open).
    private readonly Dictionary<string, bool> gripSwapAnswers = new(StringComparer.OrdinalIgnoreCase);

    // Asks before the grips per aircraft are forgotten (the main window's dialog; none: they are).
    public Func<string, string, string, Task<bool>>? Confirm { get; set; }

    // The profile's grips changed here (the main window reads them again).
    public Func<Task>? GripsKept { get; set; }

    // The last switch's work (tests wait for it).
    internal Task GripSwapTask { get; private set; } = Task.CompletedTask;

    // The base swaps grips in this wizard: the answer given here, else the profile's.
    internal bool SwapsGrips(string device) =>
        gripSwapAnswers.TryGetValue(device, out bool on) ? on : MainWindowViewModel.SwapsGrips(profileGripSwap, profileAircraftGrips ?? [], device);

    private static string GripKey(string device, string aircraft) => device + "@" + aircraft;

    private async Task LoadProfileAircraftGripsAsync()
    {
        if (profileAircraftGrips != null)
            return;
        profileAircraftGrips = [];
        EngineCommandResult? result = await runEngine(["devices", "grips", "list"], true, false, T("Reading the grips per aircraft..."), true);
        if (result?.ExitCode == 0)
            KeepProfileGrips(result.StandardOutput);
        SyncGripSwapBoxes();
        RebuildAircraftGripRows();
    }

    private void KeepProfileGrips(string? output)
    {
        profileAircraftGrips = MainWindowViewModel.ParseAircraftGrips(output);
        profileGripSwap = MainWindowViewModel.ParseGripSwapBases(output);
    }

    // The Devices step's switches show the state (a row built again keeps it; no question while they are set).
    private void SyncGripSwapBoxes()
    {
        foreach (SetupDeviceItem device in Devices)
        {
            Action? picked = device.SwapPicked;
            device.SwapPicked = null;
            device.SwapsGrips = device.CanSwapGrips && SwapsGrips(device.Device.Device);
            device.SwapPicked = picked ?? (() => GripSwapTask = OnGripSwapPickedAsync(device));
        }
    }

    // "I swap grips on this base between aircraft" ticked or unticked: kept in the profile at once when one is open (else
    // after Apply). Unticked with grips per aircraft kept: asked first; they are forgotten, every aircraft flies the
    // base's grip (Undo brings them back).
    internal async Task OnGripSwapPickedAsync(SetupDeviceItem device)
    {
        string name = device.Device.Device;
        bool on = device.SwapsGrips;
        if (!on)
        {
            int own = (profileAircraftGrips ?? []).Count(e => e.Aircraft != MainWindowViewModel.AlwaysAircraft && MainWindowViewModel.SameGripDevice(e.Device, name)) +
                      gripAnswers.Count(a => a.Key.StartsWith(name + "@", StringComparison.OrdinalIgnoreCase) && !a.Key.EndsWith("@" + MainWindowViewModel.AlwaysAircraft, StringComparison.Ordinal) && a.Value.Length > 0);
            if (own > 0 && Confirm != null && !await Confirm(T("Use one grip for every aircraft?"),
                    T("The grips picked per aircraft on the {0} are forgotten: every aircraft flies the {1}. Undo brings them back.", device.Name,
                        device.SelectedGrip?.Title is { Length: > 0 } grip ? grip : T("grip on the base")), T("Use one grip")))
            {
                SyncGripSwapBox(device, true);
                return;
            }
            foreach (string key in gripAnswers.Keys.Where(k => k.StartsWith(name + "@", StringComparison.OrdinalIgnoreCase)).ToList())
                gripAnswers.Remove(key);
        }
        gripSwapAnswers[name] = on;
        await KeepGripSwapAsync(name, on);
        RebuildAircraftGripRows();
        InvalidatePlan();
        Status = on ? T("{0}: JoyPro asks which grip each aircraft is flown with.", device.Name) : T("{0}: one grip for every aircraft.", device.Name);
    }

    private static void SyncGripSwapBox(SetupDeviceItem device, bool on)
    {
        Action? picked = device.SwapPicked;
        device.SwapPicked = null;
        device.SwapsGrips = on;
        device.SwapPicked = picked;
    }

    // The profile's switch follows the wizard's (one version of the profile history); no profile open: after Apply.
    private async Task KeepGripSwapAsync(string device, bool on)
    {
        if (ProfilePathSource != null && string.IsNullOrWhiteSpace(ProfilePathSource()))
            return;
        if (MainWindowViewModel.SwapsGrips(profileGripSwap, profileAircraftGrips ?? [], device) == on)
            return;
        EngineCommandResult? result = await runEngine(["devices", "grips", "swap", device, on ? "on" : "off"], true, true, T("Keeping the grip..."), true);
        if (result?.ExitCode != 0)
            return;
        KeepProfileGrips(result.StandardOutput);
        if (GripsKept != null)
            await GripsKept();
    }

    // After Apply: the switches the profile does not have yet (the profile was made by the wizard).
    private async Task KeepGripSwapsAfterApplyAsync()
    {
        if (gripSwapAnswers.Count == 0)
            return;
        profileAircraftGrips = null;
        await LoadProfileAircraftGripsAsync();
        foreach (KeyValuePair<string, bool> answer in gripSwapAnswers.ToList())
            await KeepGripSwapAsync(answer.Key, answer.Value);
    }

    // The bases with a choice of grips and the aircraft of the priority list (a game ticked as a whole is not asked).
    internal void RebuildAircraftGripRows()
    {
        foreach (SetupAircraftGripItem old in AircraftGripRows)
            old.Picked = null;
        AircraftGripRows.Clear();
        List<SetupAircraftItem> aircraft = Tiers.SelectMany(t => t.Aircraft).Where(a => !string.Equals(a.Key, a.Game, StringComparison.OrdinalIgnoreCase))
            .GroupBy(a => a.Key, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
        // (only the bases whose owner swaps grips: with one grip every aircraft flies it, nothing to ask)
        foreach (SetupDeviceItem device in Devices.Where(d => d.CanSwapGrips && SwapsGrips(d.Device.Device)))
        {
            string name = device.Device.Device;
            string? always = AlwaysGripOf(name);
            if (always != null)
            {
                AddGripRow(new SetupAircraftGripItem(name, device.Name, MainWindowViewModel.AlwaysAircraft, string.Empty, device.Grips, always, always: true));
                continue;
            }
            if (aircraft.Count == 0)
                continue;
            foreach (SetupAircraftItem plane in aircraft)
            {
                // (its own, the base's, "Always", else the grip known on the base - the one the planner takes for it)
                string? grip = gripAnswers.TryGetValue(GripKey(name, plane.Key), out string? answered) ? answered
                    : MainWindowViewModel.GripForAircraft(profileAircraftGrips ?? [], name, plane.Key, device.SelectedGrip?.Id);
                AddGripRow(new SetupAircraftGripItem(name, device.Name, plane.Key, plane.Display, device.Grips, grip, always: false));
            }
        }
        OnPropertyChanged(nameof(HasAircraftGripRows));
    }

    private void AddGripRow(SetupAircraftGripItem row)
    {
        row.Picked = OnAircraftGripPicked;
        AircraftGripRows.Add(row);
    }

    // "Always this grip" kept for a base: in this wizard, else in the profile.
    private string? AlwaysGripOf(string device)
    {
        if (gripAnswers.TryGetValue(GripKey(device, MainWindowViewModel.AlwaysAircraft), out string? answered))
            return answered.Length > 0 ? answered : null;
        return profileAircraftGrips?.FirstOrDefault(e => MainWindowViewModel.SameDevice(e.Device, device) && e.Aircraft == MainWindowViewModel.AlwaysAircraft)?.Grip;
    }

    private void OnAircraftGripPicked(SetupAircraftGripItem row)
    {
        if (row.SelectedGrip == null)
            return;
        gripAnswers[GripKey(row.Device, row.Aircraft)] = row.SelectedGrip.Id;
        // (always: the base's own grip too, so every aircraft without an answer gets it)
        if (row.IsAlways)
            SetBaseGrip(row.Device, row.SelectedGrip.Id);
        InvalidatePlan();
    }

    // "Always this grip": the grip of this row for every aircraft on that base; not asked per aircraft any more.
    [RelayCommand]
    private void AlwaysThisGrip(SetupAircraftGripItem? row)
    {
        if (row?.SelectedGrip == null)
            return;
        string grip = row.SelectedGrip.Id;
        foreach (string key in gripAnswers.Keys.Where(k => k.StartsWith(row.Device + "@", StringComparison.OrdinalIgnoreCase)).ToList())
            gripAnswers.Remove(key);
        gripAnswers[GripKey(row.Device, MainWindowViewModel.AlwaysAircraft)] = grip;
        SetBaseGrip(row.Device, grip);
        RebuildAircraftGripRows();
        InvalidatePlan();
        Status = T("{0}: this grip for every aircraft.", row.DeviceName);
    }

    // "Ask per aircraft": the base is asked per aircraft again (an "Always" kept in the profile is forgotten there).
    [RelayCommand]
    private async Task AskGripPerAircraftAsync(SetupAircraftGripItem? row)
    {
        if (row == null || !row.IsAlways)
            return;
        gripAnswers[GripKey(row.Device, MainWindowViewModel.AlwaysAircraft)] = string.Empty;
        if (profileAircraftGrips?.Any(e => MainWindowViewModel.SameDevice(e.Device, row.Device) && e.Aircraft == MainWindowViewModel.AlwaysAircraft) == true)
        {
            EngineCommandResult? result = await runEngine(["devices", "grips", "clear", row.Device, "--aircraft", MainWindowViewModel.AlwaysAircraft], true, true,
                T("Keeping the grip..."), true);
            if (result?.ExitCode == 0)
                KeepProfileGrips(result.StandardOutput);
        }
        RebuildAircraftGripRows();
        InvalidatePlan();
    }

    // The base's grip on the Devices step follows "Always this grip" (without detecting the devices again).
    private void SetBaseGrip(string device, string grip)
    {
        SetupDeviceItem? item = Devices.FirstOrDefault(d => string.Equals(d.Device.Device, device, StringComparison.OrdinalIgnoreCase));
        if (item == null || string.Equals(item.SelectedGrip?.Id, grip, StringComparison.OrdinalIgnoreCase))
            return;
        Action? picked = item.GripPicked;
        item.GripPicked = null;
        item.SelectedGrip = item.Grips.FirstOrDefault(g => string.Equals(g.Id, grip, StringComparison.OrdinalIgnoreCase));
        item.GripPicked = picked;
    }

    // The plan's --grip options of the answers given in this wizard (a row not touched: the engine takes the profile's
    // grip of that aircraft, else the base's; the quick path never wipes an answer kept earlier).
    private void AddAircraftGripChoices(List<string> args)
    {
        foreach (KeyValuePair<string, string> answer in gripAnswers.Where(a => a.Value.Length > 0 && AircraftGripRows.Any(r => string.Equals(GripKey(r.Device, r.Aircraft), a.Key, StringComparison.OrdinalIgnoreCase))))
            args.AddRange(["--grip", answer.Key + "=" + answer.Value]);
    }
}
