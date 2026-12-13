using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JoyPro.Engine.Axis;
using JoyPro.Gui.Models;

namespace JoyPro.Gui.ViewModels;

// The axis response's "Applies to" list (2.6.5 tester report: "I don't understand what the scope does"): instead of a
// scope dropdown, checkboxes for the four layers (2.7.10, owner request: Device axis curve > Relation curve > Game curve >
// Aircraft curve): the device axis curve of the bound axis, the relation curve, each game of the relation and each DCS
// aircraft, each with what it inherits today ("own curve", "same as ...", "inherits from DCS"). Only DCS writes a curve per aircraft (EngineSync resolves the other games
// without an aircraft), so only DCS has aircraft rows. A family row shows where it applies: two of its games in the
// relation, or a curve stored for it.
//
// What Save does (the save plan, said in plain words above the buttons):
// - all games, a game without aircraft rows, a family: that one scope;
// - a game with aircraft rows: by default its aircraft that use the game's curve are ticked (a fresh relation: all of
//   them; aircraft with their own curve stay unticked). Saving that set, or more, stores the GAME's curve
//   (binds tuning set --scope game:DCS); ticked aircraft with their own curve lose it in the same run (--clear-scope), and
//   the page says so before. Only a real subset gets a curve per aircraft (--scope plane:DCS:A --scope plane:DCS:B).
// Every save and every clear is one engine run: one history version, one Ctrl+Z.
// The aircraft are also listed in groups by the curve they share ("A, B: same curve", "C: uses DCS"); a click ticks a
// group. The ticks last saved are kept per relation (list-preferences.json "AxisCurveTicks") and come back when the
// relation is opened again, also after a restart.
public sealed partial class MainWindowViewModel
{
    // What the engine's binds tuning show answered last: every stored scope and per game / DCS aircraft its source.
    private Dictionary<string, string> axisTuningStored = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, (string Source, bool Detent)> axisTuningUses = new(StringComparer.OrdinalIgnoreCase);
    // The games / DCS aircraft whose own curve (or their game's) keeps detent mode off (binds tuning show Uses.Blocked).
    private HashSet<string> axisTuningBlocked = new(StringComparer.OrdinalIgnoreCase);
    private bool axisTuningTicking;
    // The shown row inherits a curve fitted to its game's model (binds tuning show's Resolved.Fitted for that row).
    private string axisTuningFittedScope = string.Empty;
    private bool axisTuningFitted;
    // binds tuning show's RelationSource ("base": the relation's own curve, "device": it inherits the device axis curve,
    // "none": a straight line), RelationCurve (what the relation level gives), the bound device axis.
    private string axisTuningRelationSource = "base";
    private string axisTuningRelationCurve = string.Empty;
    private string axisTuningDeviceName = string.Empty;
    private string axisTuningAxisName = string.Empty;

    // The relation curve is the device axis curve (no relation curve of its own).
    internal bool AxisTuningRelationInherits => axisTuningRelationSource == "device";

    private bool AxisTuningHasDeviceCurve => axisTuningStored.ContainsKey("device");

    // "JOY_Z · Smoke Throttle": the bound device axis (the device without its {GUID}).
    internal string AxisTuningAxisLabel
    {
        get
        {
            string device = axisTuningDeviceName;
            int brace = device.IndexOf(" {", StringComparison.Ordinal);
            if (brace > 0)
                device = device[..brace];
            return axisTuningAxisName.Length == 0 ? T("the bound axis") : device.Length == 0 ? axisTuningAxisName : axisTuningAxisName + " · " + device;
        }
    }

    public ObservableCollection<AxisTuningGroupItem> AxisTuningGroups { get; } = [];

    public bool HasAxisTuningGroups => AxisTuningGroups.Count > 0;

    [ObservableProperty]
    private string axisTuningSaveText = string.Empty;

    [ObservableProperty]
    private string axisTuningClearText = string.Empty;

    // "Save stores it for DCS, all its aircraft (5)." / "Save stores it for these aircraft (3 of 5): A, B, C."
    [ObservableProperty]
    private string axisTuningSavePlanText = string.Empty;

    // "This replaces the own curve of SA342 Pilot." (empty: nothing is replaced)
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAxisTuningReplaceText))]
    private string axisTuningReplaceText = string.Empty;

    public bool HasAxisTuningReplaceText => AxisTuningReplaceText.Length > 0;

    // Detent mode makes the curve of the ticked rows (2.6.5 report): it is shown as the game gets it and cannot be edited
    // here; a curve saved for them would win over detent mode and switch it off for them.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AxisTuningEditable))]
    [NotifyPropertyChangedFor(nameof(AxisTuningCopyTip))]
    private bool axisTuningDetentLocked;

    // Copy to another axis copies a curve; a curve detent mode makes goes with detent mode itself (2.7.1 report: "the
    // button is greyed out").
    public string AxisTuningCopyTip => AxisTuningDetentLocked
        ? T("Detent mode makes this curve: to give another axis the same, use Copy detent mode to another axis... in the detent section below.")
        : T("The same dead zone, saturation, curve and slider on another bound axis (e.g. Thrust Left to Thrust Right), in one step");

    public bool AxisTuningEditable => !AxisTuningDetentLocked;

    partial void OnAxisTuningDetentLockedChanged(bool value)
    {
        RaiseAxisTuningCommandState();
        // No points to drag on a curve detent mode makes.
        if (AxisTuningLoaded && AxisTuningEditors.Count > 0)
            AxisTuningHandles = value ? null : BuildAxisTuningHandles(SelectedAxisTuningScope?.Model ?? AxisModels.Get(AxisModels.Dcs), axisTuningCurrent);
    }

    // The ticked rows without a curve of their own that detent mode bends (never the default curve: detent mode bends it).
    internal List<AxisTuningScopeItem> AxisTuningBentRows(AxisTuningSavePlan plan)
    {
        if (plan.Lead == null || plan.Lead.IsBase || plan.Lead.IsDevice)
            return [];
        IEnumerable<AxisTuningScopeItem> rows = plan.Kind is "aircraft" or "gameAll" ? plan.Aircraft : [plan.Lead];
        return rows.Where(r => !r.IsOwn && axisTuningUses.TryGetValue(r.Scope, out (string Source, bool Detent) use) && use.Detent).ToList();
    }

    // What a save writes now: the scopes set, the scopes cleared in the same run, the row whose curve is shown.
    internal sealed record AxisTuningSavePlan(string Kind, AxisTuningScopeItem? Lead, IReadOnlyList<string> Set, IReadOnlyList<string> Clear,
        IReadOnlyList<AxisTuningScopeItem> Aircraft, IReadOnlyList<AxisTuningScopeItem> Replaced, int Following, int Total, IReadOnlyList<AxisTuningScopeItem> KeepOwn)
    {
        public static readonly AxisTuningSavePlan None = new("none", null, [], [], [], [], 0, 0, []);
    }

    // The ticked rows, in the list's order.
    internal List<AxisTuningScopeItem> AxisTuningTicked => AxisTuningScopes.Where(s => s.IsChecked && s.IsShown).ToList();

    private void HookAxisTuningRow(AxisTuningScopeItem item) => item.PropertyChanged += OnAxisTuningRowChanged;

    private void ClearAxisTuningRows()
    {
        foreach (AxisTuningScopeItem item in AxisTuningScopes)
            item.PropertyChanged -= OnAxisTuningRowChanged;
        AxisTuningScopes.Clear();
        AxisTuningGroups.Clear();
        OnPropertyChanged(nameof(HasAxisTuningGroups));
    }

    // ---- rows of a game with aircraft ------------------------------------------------------------------------------

    private List<AxisTuningScopeItem> AxisTuningAircraftOf(string game) =>
        AxisTuningScopes.Where(s => s.IsAircraft && s.IsShown && string.Equals(s.Game, game, StringComparison.OrdinalIgnoreCase)).ToList();

    // A game row with aircraft rows under it (DCS).
    private bool IsAxisTuningAircraftGame(AxisTuningScopeItem row) =>
        row.Scope.StartsWith("game:", StringComparison.Ordinal) && AxisTuningAircraftOf(row.Game).Count > 0;

    private AxisTuningScopeItem? AxisTuningGameRow(string game) =>
        AxisTuningScopes.FirstOrDefault(s => string.Equals(s.Scope, "game:" + game, StringComparison.OrdinalIgnoreCase));

    // The aircraft that use the game's curve (no curve of their own): ticked by default.
    private List<AxisTuningScopeItem> AxisTuningDefaultSet(string game) => AxisTuningAircraftOf(game).Where(a => !a.IsOwn).ToList();

    // Rows ticked together: a game with aircraft and its aircraft are one unit; every other row stands alone.
    private string AxisTuningUnit(AxisTuningScopeItem row) =>
        row.IsAircraft || IsAxisTuningAircraftGame(row) ? "aircraft:" + row.Game.ToUpperInvariant() : row.Scope;

    private void OnAxisTuningRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(AxisTuningScopeItem.IsChecked) || sender is not AxisTuningScopeItem item || axisTuningTicking)
            return;
        axisTuningTicking = true;
        try
        {
            if (item.IsChecked)
            {
                string unit = AxisTuningUnit(item);
                foreach (AxisTuningScopeItem other in AxisTuningScopes.Where(s => s.IsChecked && !ReferenceEquals(s, item) && AxisTuningUnit(s) != unit).ToList())
                    other.IsChecked = false;
            }
            // The game row of a game with aircraft: on = its aircraft that use the game's curve, off = none of them.
            if (IsAxisTuningAircraftGame(item))
            {
                HashSet<AxisTuningScopeItem> wanted = item.IsChecked ? [.. AxisTuningDefaultSet(item.Game)] : [];
                foreach (AxisTuningScopeItem aircraft in AxisTuningAircraftOf(item.Game))
                    aircraft.IsChecked = wanted.Contains(aircraft);
            }
            SyncAxisTuningGameRows();
        }
        finally
        {
            axisTuningTicking = false;
        }
        OnAxisTuningTicksChanged();
    }

    // A game row with aircraft is ticked when its curve is what a save writes: it was ticked (by a click or by default)
    // and every aircraft that uses its curve still is, or every aircraft of the game is ticked. Ticking aircraft one by
    // one never ticks the game by itself while one of them is left out (2.6.5 report: ticking the one aircraft that
    // used DCS's curve ticked DCS and saved DCS's curve instead of the aircraft's).
    private void SyncAxisTuningGameRows()
    {
        bool was = axisTuningTicking;
        axisTuningTicking = true;
        try
        {
            foreach (AxisTuningScopeItem game in AxisTuningScopes.Where(IsAxisTuningAircraftGame).ToList())
            {
                List<AxisTuningScopeItem> all = AxisTuningAircraftOf(game.Game);
                List<AxisTuningScopeItem> ticked = all.Where(a => a.IsChecked).ToList();
                List<AxisTuningScopeItem> defaults = AxisTuningDefaultSet(game.Game);
                game.IsChecked = ticked.Count == all.Count || game.IsChecked && defaults.All(ticked.Contains);
            }
        }
        finally
        {
            axisTuningTicking = was;
        }
    }

    // What a save writes for the ticks now.
    internal AxisTuningSavePlan AxisTuningPlan()
    {
        List<AxisTuningScopeItem> ticked = AxisTuningTicked;
        AxisTuningScopeItem? single = ticked.FirstOrDefault(t => !t.IsAircraft && !IsAxisTuningAircraftGame(t));
        if (single != null)
            return new AxisTuningSavePlan(single.IsBase ? "base" : single.IsDevice ? "device" : single.IsFamily ? "family" : "game", single, [single.Scope], [], [], [], 0, 0, []);
        AxisTuningScopeItem? anyRow = ticked.FirstOrDefault();
        if (anyRow == null)
            return AxisTuningSavePlan.None;
        string gameId = anyRow.Game;
        AxisTuningScopeItem? gameRow = AxisTuningGameRow(gameId);
        List<AxisTuningScopeItem> all = AxisTuningAircraftOf(gameId);
        List<AxisTuningScopeItem> aircraft = all.Where(a => a.IsChecked).ToList();
        List<AxisTuningScopeItem> defaults = all.Where(a => !a.IsOwn).ToList();
        if (gameRow != null && gameRow.IsChecked)
        {
            // The game's curve: what the default set follows; ticked aircraft with an own curve follow it again.
            List<AxisTuningScopeItem> replaced = aircraft.Where(a => a.IsOwn).ToList();
            List<AxisTuningScopeItem> keep = all.Where(a => a.IsOwn && !a.IsChecked).ToList();
            return new AxisTuningSavePlan("gameAll", gameRow, [gameRow.Scope], replaced.Select(r => r.Scope).ToList(), aircraft, replaced,
                defaults.Count + replaced.Count, all.Count, keep);
        }
        // A real subset: a curve per ticked aircraft. Shown is the first one's; another ticked aircraft whose own curve
        // differs from it is named (one with the same curve is what the user groups on purpose).
        AxisTuningScopeItem lead = aircraft[0];
        string leadCurve = AxisTuningCurveKey(AxisTuningSourceOf(lead, axisTuningStored, axisTuningUses).Source);
        return new AxisTuningSavePlan("aircraft", lead, aircraft.Select(a => a.Scope).ToList(), [], aircraft,
            aircraft.Where(a => a.IsOwn && !ReferenceEquals(a, lead) && AxisTuningCurveKey(a.Scope) != leadCurve).ToList(), aircraft.Count, all.Count, []);
    }

    // The ticks changed: the plan's row leads. Its curve is loaded when nothing is edited or the game model changes;
    // edits made before ticking more aircraft stay (they are what will be saved for all of them).
    private void OnAxisTuningTicksChanged()
    {
        AxisTuningScopeItem? lead = AxisTuningPlan().Lead;
        AxisTuningScopeItem? previous = SelectedAxisTuningScope;
        bool reload = lead != null && !ReferenceEquals(lead, previous) &&
                      (!AxisTuningHasEdits || !AxisTuningLoaded || previous == null || !string.Equals(lead.Model.Id, previous.Model.Id, StringComparison.Ordinal) || lead.IsBase != previous.IsBase ||
                       lead.IsDevice != previous.IsDevice);
        SetAxisTuningLead(lead);
        if (reload)
            _ = LoadAxisTuningScopeAsync();
        else
            UpdateAxisTuningSelectionTexts();
    }

    private void SetAxisTuningLead(AxisTuningScopeItem? lead)
    {
        bool was = axisTuningTicking;
        axisTuningTicking = true;
        try
        {
            SelectedAxisTuningScope = lead;
        }
        finally
        {
            axisTuningTicking = was;
        }
    }

    // SelectedAxisTuningScope set from outside (a test, a script): that row is ticked as a click would tick it alone.
    private void TickOnlyAxisTuningRow(AxisTuningScopeItem? value)
    {
        ApplyAxisTuningTicks(value == null ? [] : [value.Scope]);
        AxisTuningScopeItem? lead = AxisTuningPlan().Lead;
        if (!ReferenceEquals(lead, value))
            SetAxisTuningLead(lead);
    }

    // Ticks these rows (scope keys) and loads the curve of the result; "game:DCS" stands for the aircraft that use DCS's
    // curve. Rows that may not be ticked together: the first one's unit wins.
    internal void TickAxisTuningRows(IEnumerable<string>? scopes)
    {
        ApplyAxisTuningTicks(scopes ?? []);
        OnAxisTuningTicksChanged();
    }

    [RelayCommand]
    private void TickAxisTuningGroup(AxisTuningGroupItem? group)
    {
        if (group != null)
            TickAxisTuningRows(group.Scopes);
    }

    private void ApplyAxisTuningTicks(IEnumerable<string> scopes)
    {
        List<AxisTuningScopeItem> rows = scopes.Select(s => AxisTuningScopes.FirstOrDefault(r => r.IsShown && string.Equals(r.Scope, s, StringComparison.OrdinalIgnoreCase)))
            .OfType<AxisTuningScopeItem>().ToList();
        string unit = rows.Count == 0 ? string.Empty : AxisTuningUnit(rows[0]);
        rows = rows.Where(r => AxisTuningUnit(r) == unit).ToList();
        bool was = axisTuningTicking;
        axisTuningTicking = true;
        try
        {
            foreach (AxisTuningScopeItem item in AxisTuningScopes)
                item.IsChecked = rows.Contains(item);
            foreach (AxisTuningScopeItem game in rows.Where(IsAxisTuningAircraftGame).ToList())
            {
                foreach (AxisTuningScopeItem aircraft in AxisTuningDefaultSet(game.Game))
                    aircraft.IsChecked = true;
            }
            SyncAxisTuningGameRows();
        }
        finally
        {
            axisTuningTicking = was;
        }
    }

    // The ticks as remembered: "game:DCS" for a game's curve, else the ticked rows' scopes.
    internal List<string> AxisTuningTickDescriptor()
    {
        AxisTuningSavePlan plan = AxisTuningPlan();
        return plan.Kind == "aircraft" ? plan.Set.ToList() : plan.Lead == null ? [] : [plan.Lead.Scope];
    }

    // Which rows to tick when a relation opens: the ones last saved for it, else a game's aircraft that use its curve,
    // else all games.
    private List<string> AxisTuningStartTicks(string relation)
    {
        if (ListPrefs.AxisCurveTicks.TryGetValue(relation, out List<string>? remembered) && remembered != null &&
            remembered.Any(s => AxisTuningScopes.Any(r => r.IsShown && string.Equals(r.Scope, s, StringComparison.OrdinalIgnoreCase))))
        {
            return remembered;
        }
        AxisTuningScopeItem? game = AxisTuningScopes.FirstOrDefault(IsAxisTuningAircraftGame);
        return game != null ? [game.Scope] : ["base"];
    }

    private void RememberAxisTuningTicks()
    {
        if (axisTuningRelation.Length == 0)
            return;
        List<string> ticks = AxisTuningTickDescriptor();
        if (ticks.Count == 0)
            return;
        ListPrefs.AxisCurveTicks[axisTuningRelation] = ticks;
        SaveListPreferences();
    }

    // ---- what each row uses ---------------------------------------------------------------------------------------

    // binds tuning show's "Scopes" and "Uses" (Uses: per game / DCS aircraft the scope its curve comes from).
    internal void ReadAxisTuningShow(JsonElement root)
    {
        Dictionary<string, string> stored = new(StringComparer.OrdinalIgnoreCase);
        if (root.TryGetProperty("Scopes", out JsonElement scopes) && scopes.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty entry in scopes.EnumerateObject())
                stored[entry.Name] = entry.Value.ValueKind == JsonValueKind.String ? entry.Value.GetString() ?? string.Empty : string.Empty;
        }
        Dictionary<string, (string, bool)> uses = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> blocked = new(StringComparer.OrdinalIgnoreCase);
        if (root.TryGetProperty("Uses", out JsonElement list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement use in list.EnumerateArray())
            {
                string game = GetJsonString(use, "Game");
                string plane = GetJsonString(use, "Plane");
                string source = GetJsonString(use, "Source");
                if (game.Length == 0 || source.Length == 0)
                    continue;
                bool detent = use.TryGetProperty("Detent", out JsonElement d) && d.ValueKind == JsonValueKind.True;
                string key = plane.Length > 0 ? "plane:" + game + ":" + plane : "game:" + game;
                uses[key] = (source, detent);
                if (use.TryGetProperty("Blocked", out JsonElement b) && b.ValueKind == JsonValueKind.True)
                    blocked.Add(key);
            }
        }
        axisTuningStored = stored;
        axisTuningUses = uses;
        axisTuningBlocked = blocked;
        axisTuningRelationSource = GetJsonString(root, "RelationSource") is { Length: > 0 } relationSource ? relationSource : "base";
        axisTuningRelationCurve = GetJsonString(root, "RelationCurve");
        axisTuningDeviceName = GetJsonString(root, "Device");
        axisTuningAxisName = GetJsonString(root, "Axis");
        ReadAxisTuningLink(root);
        UpdateDetentHeader();
        HashSet<string> pad = new(StringComparer.OrdinalIgnoreCase);
        if (root.TryGetProperty("XboxPadGames", out JsonElement padGames) && padGames.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement game in padGames.EnumerateArray())
            {
                if (game.ValueKind == JsonValueKind.String && game.GetString() is { Length: > 0 } id)
                    pad.Add(id);
            }
        }
        axisTuningXboxPadGames = pad;
        OnPropertyChanged(nameof(AxisTuningXboxPadNote));
        OnPropertyChanged(nameof(HasAxisTuningXboxPadNote));
    }

    // The relation's games on the virtual Xbox pad (binds tuning show "XboxPadGames"): they get no export, JoyPro's
    // forwarder applies the curve itself before the pad gets the axis.
    private HashSet<string> axisTuningXboxPadGames = new(StringComparer.OrdinalIgnoreCase);

    // Said plainly in the axis panel: for a game row on the pad, and for "All games" while a pad game takes that curve.
    public string AxisTuningXboxPadNote
    {
        get
        {
            AxisTuningScopeItem? scope = SelectedAxisTuningScope;
            if (scope == null || axisTuningXboxPadGames.Count == 0)
                return string.Empty;
            List<string> games = scope.IsBase || scope.IsDevice
                ? axisTuningXboxPadGames.Where(g => !axisTuningStored.ContainsKey("game:" + g)).ToList()
                : !scope.IsFamily && axisTuningXboxPadGames.Contains(scope.Game) ? [scope.Game] : [];
            if (games.Count == 0)
                return string.Empty;
            return T("JoyPro applies this curve itself on the virtual Xbox pad for {0}: the game gets no export, so the forwarder bends the axis before the pad gets it.",
                string.Join(", ", games.Select(AxisTuningGameLabel).OrderBy(n => n, StringComparer.OrdinalIgnoreCase)));
        }
    }

    public bool HasAxisTuningXboxPadNote => AxisTuningXboxPadNote.Length > 0;

    // Where a row's curve comes from today: the engine's answer, else the order plane, game, family, relation curve, device
    // axis curve (relationSource "device": the relation curve is the device axis curve).
    internal static (string Source, bool Detent) AxisTuningSourceOf(AxisTuningScopeItem row, IReadOnlyDictionary<string, string> stored,
        IReadOnlyDictionary<string, (string Source, bool Detent)> uses, string relationSource = "base")
    {
        string relationLevel = relationSource == "device" ? "device" : "base";
        if (row.IsDevice)
            return ("device", false);
        if (row.IsBase)
            return (relationLevel, false);
        if (!row.IsFamily && uses.TryGetValue(row.Scope, out (string Source, bool Detent) known))
            return known;
        if (stored.ContainsKey(row.Scope))
            return (row.Scope, false);
        if (!row.IsFamily)
        {
            if (row.IsAircraft && stored.ContainsKey("game:" + row.Game))
                return ("game:" + row.Game, false);
            string family = AxisTuningFamilies.FirstOrDefault(f => f.Games.Contains(row.Game, StringComparer.OrdinalIgnoreCase)).Family ?? string.Empty;
            if (family.Length > 0 && stored.ContainsKey("family:" + family))
                return ("family:" + family, false);
        }
        return (relationLevel, false);
    }

    // The curve a source stands for, comparable between rows (every stored value goes through the same format).
    private string AxisTuningCurveKey(string source) =>
        axisTuningStored.TryGetValue(source, out string? text) ? AxisTuning.Parse(text).Format() : source;

    // "own curve" / "same as A, B" / "uses DCS" with its tooltip, for every row; the groups; the lines about the ticks.
    internal void UpdateAxisTuningRowStatuses()
    {
        foreach (AxisTuningScopeItem row in AxisTuningScopes)
        {
            row.Label = AxisTuningScopeLabelNow(row);
            if (row.IsFamily)
                row.IsShown = row.IsShown || axisTuningStored.ContainsKey(row.Scope);
        }
        DisambiguateAxisTuningAircraftLabels();
        Dictionary<AxisTuningScopeItem, (string Source, bool Detent)> sources = AxisTuningScopes.ToDictionary(r => r, r => AxisTuningSourceOf(r, axisTuningStored, axisTuningUses, axisTuningRelationSource));
        foreach (AxisTuningScopeItem row in AxisTuningScopes)
        {
            (string source, bool detent) = sources[row];
            if (row.IsDevice)
            {
                // The device axis curve: the layer under every relation curve on this axis. Without a bound axis there
                // is nothing to keep it for: the row cannot be ticked and says why.
                row.IsAvailable = axisTuningDeviceName.Length > 0 && axisTuningAxisName.Length > 0;
                if (!row.IsAvailable)
                {
                    row.IsOwn = false;
                    row.StatusKind = "inherited";
                    row.ChipText = string.Empty;
                    row.UsesText = T("not available: no axis is bound to this relation");
                    row.UsesTip = T("The device axis curve belongs to a device axis. Bind an axis to this relation first, then it can get a curve.");
                    continue;
                }
                row.IsOwn = AxisTuningHasDeviceCurve;

                row.StatusKind = row.IsOwn ? "own" : "inherited";
                row.ChipText = row.IsOwn ? T("set by you") : string.Empty;
                row.UsesText = row.IsOwn ? T("for every relation on {0} without a relation curve of its own", AxisTuningAxisLabel) : T("none: a straight line");
                row.UsesTip = row.IsOwn
                    ? T("The curve of {0}: every relation bound to this axis inherits it unless it has its own relation curve. Dead zone, saturation and curve only: invert and slider stay per relation.", AxisTuningAxisLabel)
                    : T("{0} has no curve of its own: the relations on it use a straight line unless they have their own relation curve. Tick it and save to give the axis a curve.", AxisTuningAxisLabel);
                continue;
            }
            if (row.IsBase)
            {
                row.IsOwn = !AxisTuningRelationInherits;
                if (AxisTuningRelationInherits)
                {
                    row.StatusKind = "inherited";
                    row.ChipText = string.Empty;
                    row.UsesText = T("inherits from {0}", T("Device axis curve"));
                    row.UsesTip = T("The relation has no curve of its own and inherits the device axis curve of {0}: a change there changes it too. Tick it and save to give the relation its own.", AxisTuningAxisLabel);
                    continue;
                }
                row.StatusKind = "base";
                row.ChipText = string.Empty;
                row.UsesText = T("for all without their own curve");
                row.UsesTip = T("The curve every game and aircraft uses unless it has its own.") +
                              (AxisTuningHasDeviceCurve ? " " + T("It wins over the device axis curve.") : string.Empty);
                continue;
            }
            bool own = string.Equals(source, row.Scope, StringComparison.OrdinalIgnoreCase);
            row.IsOwn = own;
            bool blocked = axisTuningBlocked.Contains(row.Scope);
            if (!own)
            {
                // "inherits from Relation curve" (2.6.5 report: "uses All games" read as if All games were ticked; 2.7.10:
                // the layers by their names).
                bool usesRelation = string.Equals(source, "base", StringComparison.OrdinalIgnoreCase);
                bool usesDevice = string.Equals(source, "device", StringComparison.OrdinalIgnoreCase);
                string from = AxisTuningScopeLabel(source);
                // Inherited, bent by detent mode, or inherited from a game whose own curve keeps detent mode off.
                row.StatusKind = detent ? "detent" : blocked ? "blocked" : "inherited";
                row.ChipText = detent ? T("detent mode") : blocked ? T("blocks detent mode") : string.Empty;
                row.UsesText = detent ? T("bends the relation curve") : blocked ? T("uses {0}, whose own curve wins over detent mode", from) : T("inherits from {0}", from);
                row.UsesTip = (usesRelation
                                  ? T("{0} has no curve of its own and inherits the relation curve: a change there changes it too. Tick it and save to give it its own.", row.Label)
                                  : usesDevice
                                  ? T("{0} has no curve of its own and inherits the device axis curve: a change there changes it too. Tick it and save to give it its own.", row.Label)
                                  : T("{0} has no curve of its own and uses the one of {1}: a change there changes it too. Tick it and save to give it its own.", row.Label, from)) +
                              (detent ? " " + T("Detent mode bends it so your throttle's detent is where this aircraft's afterburner starts.") : string.Empty) +
                              (blocked ? " " + T("Detent mode is on for this axis, but this own curve wins over it. Hand it to detent mode to let detent mode bend the relation curve for it.") : string.Empty);
                if (IsAxisTuningAircraftGame(row))
                    row.UsesTip += " " + T("{0} here is only this relation, for its aircraft listed below.", row.Label);
                continue;
            }
            row.StatusKind = blocked ? "blocked" : "own";
            row.ChipText = blocked ? T("blocks detent mode") : T("set by you");
            if (blocked)
            {
                row.UsesText = T("own curve, wins over detent mode");
                row.UsesTip = T("Detent mode is on for this axis, but this own curve wins over it. Hand it to detent mode to let detent mode bend the relation curve for it.");
                continue;
            }
            // Aircraft of one game with the same own curve: "same as".
            List<string> same = row.IsAircraft
                ? AxisTuningScopes.Where(o => !ReferenceEquals(o, row) && o.IsAircraft && o.IsShown && string.Equals(o.Game, row.Game, StringComparison.OrdinalIgnoreCase) &&
                                              string.Equals(sources[o].Source, o.Scope, StringComparison.OrdinalIgnoreCase) &&
                                              AxisTuningCurveKey(o.Scope) == AxisTuningCurveKey(row.Scope))
                    .Select(o => o.Label).ToList()
                : [];
            if (same.Count > 0)
            {
                row.UsesText = T("same as {0}", string.Join(", ", same));
                row.UsesTip = T("{0} has its own curve, the same as {1}. Tick them together to change them in one step.", row.Label, string.Join(", ", same));
            }
            else if (IsAxisTuningAircraftGame(row))
            {
                // A game with aircraft rows: its curve is the one of the aircraft listed below that have none of their own.
                row.UsesText = T("own curve, for the aircraft below without one");
                row.UsesTip = T("{0} here is only this relation, for its aircraft listed below.", row.Label);
            }
            else
            {
                row.UsesText = T("own curve");
                row.UsesTip = row.IsAircraft
                    ? T("{0} has its own curve: a change for its game or for the relation curve does not reach it.", row.Label)
                    : T("{0} has its own curve: a change for the relation curve does not reach it.", row.Label);
            }
        }
        // A game whose own curve keeps detent mode off for its aircraft below says so too.
        foreach (AxisTuningScopeItem game in AxisTuningScopes.Where(r => r.IsOwn && !r.IsBase && !r.IsDevice && IsAxisTuningAircraftGame(r)).ToList())
        {
            if (!AxisTuningAircraftOf(game.Game).Any(a => a.StatusKind == "blocked" && string.Equals(sources[a].Source, game.Scope, StringComparison.OrdinalIgnoreCase)))
                continue;
            game.StatusKind = "blocked";
            game.ChipText = T("blocks detent mode");
            game.UsesText = T("own curve, wins over detent mode for the aircraft below");
            game.UsesTip = T("Detent mode is on for this axis, but this own curve wins over it. Hand it to detent mode to let detent mode bend the relation curve for it.");
        }
        AxisTuningSummaryText = BuildAxisTuningSummary();
        BuildAxisTuningGroups();
        SyncAxisTuningGameRows();
        // The plan may lead with another row now (after a save or a clear): the curve shown stays (it is that row's now).
        AxisTuningScopeItem? lead = AxisTuningPlan().Lead;
        if (lead != null && !ReferenceEquals(lead, SelectedAxisTuningScope) && SelectedAxisTuningScope != null && lead.Model.Id == SelectedAxisTuningScope.Model.Id)
            SetAxisTuningLead(lead);
        UpdateAxisTuningSelectionTexts();
    }

    // One line for the relation: what every aircraft (a game without aircraft rows: the game) gets now, grouped,
    // "Now: F-5E Tiger II: detent mode (bends the relation curve) · A-10C: own curve".
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAxisTuningSummary))]
    private string axisTuningSummaryText = string.Empty;

    public bool HasAxisTuningSummary => AxisTuningSummaryText.Length > 0;

    private string BuildAxisTuningSummary()
    {
        List<AxisTuningScopeItem> units = [];
        foreach (AxisTuningScopeItem game in AxisTuningScopes.Where(r => r.IsShown && r.Scope.StartsWith("game:", StringComparison.Ordinal)))
        {
            List<AxisTuningScopeItem> aircraft = AxisTuningAircraftOf(game.Game);
            units.AddRange(aircraft.Count > 0 ? aircraft : [game]);
        }
        if (units.Count == 0)
            return string.Empty;
        List<string> parts = units
            .GroupBy(r => r.StatusKind switch
            {
                "detent" => T("detent mode (bends the relation curve)"),
                "blocked" => r.IsOwn ? T("own curve, wins over detent mode") : r.UsesText,
                "own" => T("own curve"),
                _ => r.UsesText
            }, StringComparer.Ordinal)
            .Select(g => AxisTuningNames(g.Select(r => r.Label).ToList()) + ": " + g.Key)
            .ToList();
        return T("Now: {0}", string.Join(" · ", parts));
    }

    // "A, B, C" or "A, B, C and 4 more".
    internal static string AxisTuningNames(IReadOnlyList<string> names) =>
        names.Count <= 3 ? string.Join(", ", names) : T("{0} and {1} more", string.Join(", ", names.Take(3)), names.Count - 3);

    // ---- what blocks Save, and the way out (2.7.5 report: "Save" and "Use the relation curve again" greyed without why) ----

    // One line above the buttons when Save is off or detent mode is kept off, and the one click that solves it.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAxisTuningNotice))]
    private string axisTuningNoticeText = string.Empty;

    [ObservableProperty]
    private string axisTuningWayOutText = string.Empty;

    [ObservableProperty]
    private string axisTuningWayOutTip = string.Empty;

    public bool HasAxisTuningNotice => AxisTuningNoticeText.Length > 0;

    // The way out shown: "base" (Edit the relation curve instead) or "hand" (Hand ... to detent mode).
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAxisTuningWayOutEditDefault))]
    [NotifyPropertyChangedFor(nameof(IsAxisTuningWayOutHand))]
    private string axisTuningWayOut = string.Empty;

    public bool IsAxisTuningWayOutEditDefault => AxisTuningWayOut == "base";

    public bool IsAxisTuningWayOutHand => AxisTuningWayOut == "hand";
    private List<string> axisTuningHandScopes = [];
    private string axisTuningHandNames = string.Empty;

    private void UpdateAxisTuningNotice(AxisTuningSavePlan plan, List<AxisTuningScopeItem> bent)
    {
        AxisTuningWayOut = string.Empty;
        axisTuningHandScopes = [];
        if (plan.Lead != null && bent.Count > 0)
        {
            AxisTuningNoticeText = T("Save is off here: detent mode makes this curve from the relation curve for {0}.", AxisTuningNames(bent.Select(b => b.Label).ToList()));
            AxisTuningWayOutText = T("Edit the relation curve instead");
            AxisTuningWayOutTip = T("Ticks Relation curve: the curve detent mode bends for these aircraft. Nothing is stored until you press Save.");
            AxisTuningWayOut = "base";
            return;
        }
        IEnumerable<AxisTuningScopeItem> rows = plan.Lead == null ? [] : plan.Kind is "aircraft" or "gameAll" ? plan.Aircraft : [plan.Lead];
        List<AxisTuningScopeItem> blocked = rows.Where(r => !r.IsBase && !r.IsDevice && axisTuningBlocked.Contains(r.Scope)).ToList();
        if (blocked.Count == 0)
        {
            AxisTuningNoticeText = string.Empty;
            AxisTuningWayOutText = string.Empty;
            AxisTuningWayOutTip = string.Empty;
            return;
        }
        string names = AxisTuningNames(blocked.Select(b => b.Label).ToList());
        axisTuningHandScopes = blocked.Select(b => b.IsOwn ? b.Scope : AxisTuningSourceOf(b, axisTuningStored, axisTuningUses).Source)
            .Where(s => s.Length > 0 && s != "base" && s != "device").Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        axisTuningHandNames = names;
        AxisTuningNoticeText = T("{0}: an own curve wins over detent mode, so detent mode is off for it.", names);
        AxisTuningWayOutText = HandToDetentText(blocked.Count, blocked[0].Label);
        AxisTuningWayOutTip = T("Removes the own curve that wins over detent mode ({0}), in one step: Ctrl+Z undoes it.",
            string.Join(", ", axisTuningHandScopes.Select(AxisTuningScopeLabel)));
        AxisTuningWayOut = "hand";
    }

    internal static string HandToDetentText(int count, string name) =>
        count == 1 ? T("Hand {0} to detent mode", name) : T("Hand them to detent mode");

    // Save is off on a curve detent mode makes: the relation curve (the one it bends) ticked instead; nothing is stored.
    [RelayCommand]
    private void EditDefaultCurveInstead() => TickAxisTuningRows(["base"]);

    // The ticked aircraft's blocking own curves removed (one engine run, one Ctrl+Z).
    [RelayCommand]
    private async Task HandAxisTuningToDetentAsync()
    {
        if (AxisTuningWayOut == "hand")
            await HandToDetentModeAsync(axisTuningRelation, axisTuningHandScopes, axisTuningHandNames, AxisTuningBindArgs());
    }

    // Detent mode for aircraft whose own curve wins over it: that curve goes, in one engine run (one Ctrl+Z), so detent
    // mode bends the relation curve for them (the axis response's way out and the detent section's button).
    private async Task HandToDetentModeAsync(string relation, IReadOnlyList<string> scopes, string names, IEnumerable<string> bindArgs)
    {
        if (relation.Length == 0 || scopes.Count == 0)
            return;
        List<string> args = ["binds", "tuning", "clear", relation, .. bindArgs];
        foreach (string scope in scopes)
            args.AddRange(["--scope", scope]);
        EngineCommandResult? result = await RunEngineAsync(args, includeProfile: true, mutatesProfile: true, busyLabel: N("Clearing axis tuning..."));
        if (result?.ExitCode != 0)
            return;
        StatusText = T("{0}: the own curve is removed, detent mode bends the relation curve now. Ctrl+Z undoes it.", names);
        if (IsAxisTuningExpanded && SelectedAxisTuningScope != null && string.Equals(axisTuningRelation, relation, StringComparison.OrdinalIgnoreCase))
            await LoadAxisTuningScopeAsync();
        if (IsDetentExpanded && string.Equals(detentRelation, relation, StringComparison.OrdinalIgnoreCase))
            await LoadDetentAsync();
    }

    // Per game with aircraft: the aircraft that use the game's curve, then each set of aircraft with the same own curve.
    private void BuildAxisTuningGroups()
    {
        AxisTuningGroups.Clear();
        foreach (AxisTuningScopeItem game in AxisTuningScopes.Where(IsAxisTuningAircraftGame))
        {
            List<AxisTuningScopeItem> all = AxisTuningAircraftOf(game.Game);
            List<AxisTuningScopeItem> following = all.Where(a => !a.IsOwn).ToList();
            if (following.Count > 0)
                AxisTuningGroups.Add(new AxisTuningGroupItem(string.Join(", ", following.Select(a => a.Label)) + ": " +
                    (following[0].StatusKind == "detent" ? T("detent mode (bends the relation curve)") : following[0].UsesText),
                    T("Ticks these aircraft: their curve is shown, and Save changes it for all of them."), [game.Scope]));
            foreach (IGrouping<string, AxisTuningScopeItem> same in all.Where(a => a.IsOwn).GroupBy(a => AxisTuningCurveKey(a.Scope), StringComparer.Ordinal))
            {
                List<AxisTuningScopeItem> members = same.ToList();
                AxisTuningGroups.Add(new AxisTuningGroupItem(string.Join(", ", members.Select(a => a.Label)) + ": " + (members.Count > 1 ? T("same curve") : T("own curve")),
                    T("Ticks these aircraft: their curve is shown, and Save changes it for all of them."), members.Select(a => a.Scope).ToList()));
            }
        }
        OnPropertyChanged(nameof(HasAxisTuningGroups));
    }

    // The bold line about the curve shown, the plan line, the Save and the clear buttons' texts, the current group.
    private void UpdateAxisTuningSelectionTexts()
    {
        AxisTuningSavePlan plan = AxisTuningPlan();
        AxisTuningScopeItem? lead = plan.Lead;
        List<string> descriptor = AxisTuningTickDescriptor();
        // The group of the ticks (the game's curve with an own-curve aircraft ticked as well is none of them).
        foreach (AxisTuningGroupItem group in AxisTuningGroups)
            group.IsCurrent = (plan.Kind != "gameAll" || plan.Replaced.Count == 0) &&
                              group.Scopes.Count == descriptor.Count && group.Scopes.All(s => descriptor.Contains(s, StringComparer.OrdinalIgnoreCase));
        string names = string.Join(", ", plan.Aircraft.Select(a => a.Label));
        switch (plan.Kind)
        {
            case "base":
                AxisTuningSaveText = T("Save as relation curve");
                AxisTuningSavePlanText = T("Save stores it as the relation curve: for every game and aircraft without a curve of its own.");
                break;
            case "device":
                AxisTuningSaveText = T("Save as device axis curve");
                AxisTuningSavePlanText = T("Save stores it as the device axis curve of {0}: every relation on this axis without a relation curve of its own inherits it.", AxisTuningAxisLabel);
                break;
            case "game":
            case "family":
                AxisTuningSaveText = T("Save for {0}", lead!.Label);
                AxisTuningSavePlanText = T("Save stores it for {0}.", lead.Label);
                break;
            case "gameAll":
                AxisTuningSaveText = T("Save for {0}", lead!.Label);
                AxisTuningSavePlanText = plan.KeepOwn.Count == 0
                    ? T("Save stores it for {0}: all {1} aircraft listed here.", lead.Label, plan.Total)
                    : T("Save stores it for {0}: {1} of its {2} aircraft follow it; {3} keep their own curve.", lead.Label, plan.Following, plan.Total,
                        string.Join(", ", plan.KeepOwn.Select(a => a.Label)));
                break;
            case "aircraft":
                AxisTuningSaveText = T("Save for the ticked aircraft ({0} of {1})", plan.Aircraft.Count, plan.Total);
                AxisTuningSavePlanText = T("Save stores it for these aircraft ({0} of {1}): {2}.", plan.Aircraft.Count, plan.Total, names);
                break;
            default:
                AxisTuningSaveText = T("Save");
                AxisTuningSavePlanText = T("Tick where this curve should apply.");
                break;
        }
        AxisTuningReplaceText = plan.Replaced.Count == 0 ? string.Empty : T("This replaces the own curve of {0}.", string.Join(", ", plan.Replaced.Select(a => a.Label)));
        List<AxisTuningScopeItem> bent = AxisTuningBentRows(plan);
        AxisTuningDetentLocked = bent.Count > 0;
        // Save is off while detent mode makes the curve: no plan line then, the notice says why and how to go on.
        if (AxisTuningDetentLocked)
            AxisTuningSavePlanText = string.Empty;
        UpdateAxisTuningNotice(plan, bent);
        List<AxisTuningScopeItem> clearing = AxisTuningClearRows();
        AxisTuningClearText = clearing.Count > 0 && clearing.All(t => t.IsAircraft) ? T("Use the game's curve again")
            : clearing.Any(t => t.IsDevice) ? T("Remove the device axis curve")
            : clearing.Any(t => t.IsBase) ? T("Use the device axis curve again")
            : T("Use the relation curve again");
        RaiseAxisTuningCommandState();
        OnPropertyChanged(nameof(AxisTuningCopyText));
        if (lead == null)
        {
            AxisTuningStatus = T("Tick where this curve should apply.");
            return;
        }
        if (!AxisTuningLoaded)
            return;
        bool differ = plan.Kind == "aircraft" && plan.Aircraft
            .Select(t => AxisTuningCurveKey(AxisTuningSourceOf(t, axisTuningStored, axisTuningUses).Source)).Distinct(StringComparer.Ordinal).Count() > 1;
        bool fitted = axisTuningFitted && string.Equals(axisTuningFittedScope, lead.Scope, StringComparison.OrdinalIgnoreCase);
        if (bent.Count > 0)
        {
            AxisTuningStatus = T("Shown: the curve detent mode makes for {0} from the relation curve.", bent[0].Label);
            return;
        }
        AxisTuningStatus = differ ? T("Shown: the curve of {0}. The ticked aircraft have different curves today.", lead.Label)
            : lead.IsDevice ? (lead.IsOwn ? T("Shown: the device axis curve of {0}.", AxisTuningAxisLabel) : T("Shown: {0} has no device axis curve yet; a straight line to start from.", AxisTuningAxisLabel))
            : lead.IsBase ? (AxisTuningRelationInherits ? T("Shown: the relation curve, inherited from the device axis curve.") : T("Shown: the relation curve."))
            : lead.IsOwn ? T("Shown: the own curve of {0}.", lead.Label)
            : T("Shown: the curve {0} uses now ({1}{2}).", lead.Label, lead.UsesText, fitted ? T(" — fitted to this game's model") : string.Empty);
    }

    // The rows "Use the game's curve again" takes the own curve from: the ticked ones that have one; the relation curve
    // only over a device axis curve (it inherits that one then).
    internal List<AxisTuningScopeItem> AxisTuningClearRows() => AxisTuningTicked.Where(t => t.IsOwn && (!t.IsBase || AxisTuningHasDeviceCurve)).ToList();

    // "AH-64D CPG, Ka-50 III": what the curve shown is for.
    internal string AxisTuningTickedLabels()
    {
        AxisTuningSavePlan plan = AxisTuningPlan();
        return plan.Kind == "aircraft" ? string.Join(", ", plan.Aircraft.Select(a => a.Label)) : plan.Lead?.Label ?? T("Relation curve");
    }

    // A DCS aircraft by the module's name (from the media index) with its seat ("AH-64D BLK.II CPG"), else its id.
    internal static string AxisTuningAircraftLabel(string plane)
    {
        (string module, string seat) = NamedSeat(plane);
        return seat.Length > 0 ? module + " " + seat : module;
    }

    // Aircraft rows of one game with the same name (two seats of one module): the id itself when it starts with the name
    // ("SA342 Copilot"), else the id in brackets tells them apart.
    private void DisambiguateAxisTuningAircraftLabels()
    {
        foreach (IGrouping<string, AxisTuningScopeItem> group in AxisTuningScopes.Where(s => s.IsAircraft).GroupBy(s => s.Game + "|" + s.Label, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
        {
            foreach (AxisTuningScopeItem row in group)
            {
                if (string.Equals(row.Label, row.Plane, StringComparison.OrdinalIgnoreCase))
                    continue;
                row.Label = row.Plane.StartsWith(row.Label, StringComparison.OrdinalIgnoreCase) ? row.Plane : row.Label + " (" + row.Plane + ")";
            }
        }
    }
}
