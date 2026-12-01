using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JoyPro.Gui.Models;

namespace JoyPro.Gui.ViewModels;

// Detent mode as a short flow (2.7.5 tester report: "it's really difficult to tell if something is set ... there is no
// clear 'mash it now' button, it's more a kind of a trip"): step 1 calibrate, step 2 switch it on, then one result line
// that says for which aircraft it is active and which ones an own curve keeps out ("Hand them to detent mode" removes
// those curves in one step), and, for a left / right pair of levers, "Same for <other lever>" when the other one has
// no detent mode yet (binds detent copy --calibration, one step). The section's header says the same in a few words, also
// while it is closed. Every action is one engine run: one Ctrl+Z.
public sealed partial class MainWindowViewModel
{
    // Per aircraft of the relation (binds detent show, Groups[].Aircraft[]): its title, what it gets ("detent", "blocked",
    // "normal") and the own curve that keeps detent mode off.
    private List<(string Title, string Applies, string OwnScope)> detentAircraftStates = [];

    // The other lever of a left / right pair ("THRUST LEFT" -> "THRUST RIGHT") and whether detent mode works there.
    private string detentPairRelation = string.Empty;
    private bool detentPairActive;
    private int detentPairVersion;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDetentResult))]
    private string detentResultText = string.Empty;

    // "ok" (active), "warn" (on but not calibrated, or aircraft kept out), "info" (off).
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDetentResultOk))]
    [NotifyPropertyChangedFor(nameof(IsDetentResultWarn))]
    private string detentResultKind = "info";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDetentHandButton))]
    private string detentHandText = string.Empty;

    [ObservableProperty]
    private string detentHandTip = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDetentPairButton))]
    private string detentPairText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDetentPairNote))]
    private string detentPairNote = string.Empty;

    // A few words for the section's header: "Active for F-5E Tiger II", "Off", "On, not calibrated yet".
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDetentHeaderSummary))]
    private string detentHeaderSummary = string.Empty;

    [ObservableProperty]
    private bool detentHeaderActive;

    public bool HasDetentResult => DetentResultText.Length > 0;

    public bool IsDetentResultOk => DetentResultKind == "ok";

    public bool IsDetentResultWarn => DetentResultKind == "warn";

    public bool HasDetentHandButton => DetentHandText.Length > 0;

    public bool HasDetentPairButton => DetentPairText.Length > 0;

    public bool HasDetentPairNote => DetentPairNote.Length > 0;

    public bool HasDetentHeaderSummary => DetentHeaderSummary.Length > 0;

    private void ClearDetentFlow()
    {
        detentPairVersion++;
        detentAircraftStates = [];
        detentPairRelation = string.Empty;
        detentPairActive = false;
        DetentResultText = string.Empty;
        DetentResultKind = "info";
        DetentHandText = string.Empty;
        DetentHandTip = string.Empty;
        DetentPairText = string.Empty;
        DetentPairNote = string.Empty;
        UpdateDetentHeader();
    }

    // What every aircraft gets now. An engine before 2.7.5 sent no "Applies": a game with a fit is bent, one with its own
    // scope is kept out.
    private void ReadDetentAircraftStates(JsonElement root)
    {
        List<(string, string, string)> states = [];
        foreach (JsonElement group in root.GetProperty("Groups").EnumerateArray())
        {
            Dictionary<string, (string Own, bool Fit)> games = new(StringComparer.OrdinalIgnoreCase);
            if (group.TryGetProperty("Games", out JsonElement gameList) && gameList.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement game in gameList.EnumerateArray())
                {
                    bool fit = game.TryGetProperty("Fit", out JsonElement f) && f.ValueKind == JsonValueKind.Object &&
                               !(f.TryGetProperty("Fallback", out JsonElement fb) && fb.ValueKind == JsonValueKind.True);
                    games[GetJsonString(game, "Game")] = (GetJsonString(game, "OwnScope"), fit);
                }
            }
            foreach (JsonElement a in group.GetProperty("Aircraft").EnumerateArray())
            {
                // A DCS aircraft by the name the curve's list gives it ("F-5E Tiger II"), else the engine's title.
                string plane = GetJsonString(a, "Plane");
                string title = string.Equals(GetJsonString(a, "Game"), "DCS", StringComparison.OrdinalIgnoreCase) && plane.Length > 0
                    ? AxisTuningAircraftLabel(plane)
                    : GetJsonString(a, "Title");
                if (title.Length == 0)
                    title = plane;
                string applies = GetJsonString(a, "Applies");
                string own = GetJsonString(a, "OwnScope");
                if (applies.Length == 0)
                {
                    (string gameOwn, bool fit) = games.TryGetValue(GetJsonString(a, "Game"), out var g) ? g : (string.Empty, false);
                    applies = gameOwn.Length > 0 ? "blocked" : fit && DetentOn ? "detent" : "normal";
                    own = gameOwn;
                }
                states.Add((title, applies, own));
            }
        }
        detentAircraftStates = states;
    }

    // The result line, the buttons beside it and the header.
    private void UpdateDetentResult()
    {
        List<string> active = detentAircraftStates.Where(s => s.Applies == "detent").Select(s => s.Title).Distinct().ToList();
        List<(string Title, string Applies, string OwnScope)> blocked = detentAircraftStates.Where(s => s.Applies == "blocked").ToList();
        int normal = detentAircraftStates.Count(s => s.Applies == "normal");
        DetentHandText = string.Empty;
        DetentHandTip = string.Empty;
        if (!DetentOn)
        {
            DetentResultText = T("Detent mode is off: every aircraft on this axis keeps the relation's curve.");
            DetentResultKind = "info";
        }
        else if (!DetentHasCalibration)
        {
            DetentResultText = T("Detent mode is on, but this axis is not calibrated yet, so nothing is bent: do step 1.");
            DetentResultKind = "warn";
        }
        else
        {
            List<string> parts = [T("Active on this axis: {0}", active.Count + (active.Count > 0 ? " (" + AxisTuningNames(active) + ")" : string.Empty))];
            if (blocked.Count > 0)
                parts.Add(T("blocked: {0} (own curve)", blocked.Count));
            if (normal > 0)
                parts.Add(T("the relation's curve: {0}", normal));
            DetentResultText = string.Join(" · ", parts);
            DetentResultKind = blocked.Count > 0 || active.Count == 0 ? "warn" : "ok";
            if (blocked.Count > 0)
            {
                List<string> scopes = blocked.Select(b => b.OwnScope).Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                DetentHandText = HandToDetentText(blocked.Count, blocked[0].Title);
                DetentHandTip = T("Removes the own curve that wins over detent mode ({0}), in one step: Ctrl+Z undoes it.", string.Join(", ", scopes.Select(AxisTuningScopeLabel)));
            }
        }
        UpdateDetentPairTexts();
        UpdateDetentHeader();
    }

    // The header: from the detent answer when the section loaded this relation, else from the curve's answer (it knows
    // which aircraft detent mode bends, also while this section is closed).
    private void UpdateDetentHeader()
    {
        bool loaded = DetentLoaded && SelectedBind != null && string.Equals(detentRelation, SelectedBind.RelationName, StringComparison.OrdinalIgnoreCase);
        List<string> active;
        int blocked;
        if (loaded)
        {
            if (!DetentOn)
            {
                DetentHeaderSummary = T("Off");
                DetentHeaderActive = false;
                return;
            }
            if (!DetentHasCalibration)
            {
                DetentHeaderSummary = T("On, not calibrated yet");
                DetentHeaderActive = false;
                return;
            }
            active = detentAircraftStates.Where(s => s.Applies == "detent").Select(s => s.Title).Distinct().ToList();
            blocked = detentAircraftStates.Count(s => s.Applies == "blocked");
        }
        else
        {
            active = axisTuningUses.Where(u => u.Value.Detent)
                .Select(u => AxisTuningScopes.FirstOrDefault(r => string.Equals(r.Scope, u.Key, StringComparison.OrdinalIgnoreCase))?.Label ?? u.Key).ToList();
            blocked = axisTuningBlocked.Count;
            if (active.Count == 0 && blocked == 0)
            {
                DetentHeaderSummary = string.Empty;
                DetentHeaderActive = false;
                return;
            }
        }
        string text = active.Count > 0 ? T("Active for {0}", AxisTuningNames(active)) : T("On, no aircraft bent yet");
        if (blocked > 0)
            text += " · " + T("blocked: {0} (own curve)", blocked);
        DetentHeaderSummary = text;
        DetentHeaderActive = active.Count > 0;
    }

    [RelayCommand]
    private async Task HandDetentAircraftAsync()
    {
        List<(string Title, string Applies, string OwnScope)> blocked = detentAircraftStates.Where(s => s.Applies == "blocked").ToList();
        List<string> scopes = blocked.Select(b => b.OwnScope).Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        await HandToDetentModeAsync(detentRelation, scopes, AxisTuningNames(blocked.Select(b => b.Title).Distinct().ToList()), []);
    }

    // ---- the other lever ----------------------------------------------------------------------------------------------

    // "THROTTLE - THRUST LEFT AXIS" -> "THROTTLE - THRUST RIGHT AXIS": only a real left / right pair among the bound axes.
    internal static string? PairedAxisRelation(string current, IEnumerable<string> relations)
    {
        List<string> names = relations.Where(r => !string.Equals(r, current, StringComparison.OrdinalIgnoreCase)).ToList();
        foreach ((string a, string b) in new[] { ("Left", "Right"), ("left", "right"), ("LEFT", "RIGHT"), (" L", " R"), ("_L", "_R"), ("Links", "Rechts") })
        {
            foreach ((string from, string to) in new[] { (a, b), (b, a) })
            {
                if (!current.Contains(from, StringComparison.Ordinal))
                    continue;
                string other = current.Replace(from, to, StringComparison.Ordinal);
                string? match = names.FirstOrDefault(n => string.Equals(n, other, StringComparison.OrdinalIgnoreCase));
                if (match != null)
                    return match;
            }
        }
        return null;
    }

    // Whether detent mode works on the other lever (binds detent show of that relation; nothing is changed).
    private async Task LoadDetentPairAsync(int detentVersion)
    {
        int version = ++detentPairVersion;
        string? pair = PairedAxisRelation(detentRelation, Binds.Where(b => b.IsAxisType && b.HasBind).Select(b => b.RelationName).Distinct(StringComparer.OrdinalIgnoreCase));
        detentPairRelation = pair ?? string.Empty;
        detentPairActive = false;
        if (pair != null)
        {
            EngineCommandResult? result = await RunEngineAsync(["binds", "detent", "show", pair], includeProfile: true, mutatesProfile: false,
                busyLabel: T("Loading detent mode..."), forceText: false);
            if (version != detentPairVersion || detentVersion != detentLoadVersion)
                return;
            detentPairActive = result?.ExitCode == 0 && DetentWorksIn(result.StandardOutput);
        }
        UpdateDetentPairTexts();
    }

    // Detent mode is on and the device axis calibrated (a binds detent show / copy answer).
    internal static bool DetentWorksIn(string output)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(ExtractJsonPayload(output));
            JsonElement root = doc.RootElement;
            bool on = root.TryGetProperty("Settings", out JsonElement settings) && settings.TryGetProperty("On", out JsonElement o) && o.ValueKind == JsonValueKind.True;
            bool calibrated = root.TryGetProperty("Calibration", out JsonElement cal) && cal.ValueKind == JsonValueKind.Object;
            return on && calibrated;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return false;
        }
    }

    // "Same for <other lever>" while this lever works and the other does not; "on there too" once both do.
    private void UpdateDetentPairTexts()
    {
        bool here = DetentLoaded && DetentOn && DetentHasCalibration && detentStored;
        DetentPairText = here && detentPairRelation.Length > 0 && !detentPairActive ? T("Same for {0}", detentPairRelation) : string.Empty;
        DetentPairNote = here && detentPairRelation.Length > 0 && detentPairActive ? T("{0}: detent mode is on there too.", detentPairRelation) : string.Empty;
    }

    [RelayCommand]
    private async Task CopyDetentToPairAsync()
    {
        string pair = detentPairRelation;
        string from = detentRelation;
        if (pair.Length == 0 || !CanPrepareDetentCopy)
            return;
        EngineCommandResult? result = await RunEngineAsync(["binds", "detent", "copy", from, "--to", pair, "--calibration"], includeProfile: true, mutatesProfile: true,
            busyLabel: T("Copying detent mode..."), forceText: false);
        if (result?.ExitCode != 0)
            return;
        StatusText = DescribeDetentCopy(from, pair, result.StandardOutput);
        if (string.Equals(detentRelation, from, StringComparison.OrdinalIgnoreCase))
        {
            detentPairActive = DetentWorksIn(result.StandardOutput);
            UpdateDetentPairTexts();
        }
    }
}
