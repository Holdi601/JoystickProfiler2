using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using JoyPro.Setup;

namespace JoyPro.Gui.ViewModels;

// The plan page (docs/setup-wizard.md#plan): how much of each picked game and aircraft the plan covers (a tree of ALL
// picked games, the important functions and all functions in %), "How JoyPro did it" only with what helps to decide
// (grouped by game and aircraft), "I want more covered" (what 0 to 3 modifiers would reach, then the plan again with
// them) and toggle or separate buttons for gear, flaps and airbrake.
public sealed partial class SetupWizardViewModel
{
    // ---- coverage: every picked game, its aircraft and seats ----

    public GameTreeModel CoverageTree { get; } = new() { SearchWatermark = T("Search the plan, e.g. F-16, Mi-24") };

    public GameTreeModel NotesTree { get; } = new() { ShowsSearch = false };

    // The picked games the plan has nothing for (no command list of them on this PC).
    public ObservableCollection<string> GamesNotLaidOut { get; } = [];

    public bool HasGamesNotLaidOut => GamesNotLaidOut.Count > 0;

    public string GamesNotLaidOutText => GamesNotLaidOut.Count == 0 ? string.Empty
        : T("Not laid out: {0}. JoyPro has not read the commands of these games on this PC yet (it reads them from the installed game). Install or start the game once, then make the plan again.", JoinAnd(GamesNotLaidOut.ToList()));

    // Below this the important functions of an aircraft are shown in the warning colour.
    private const double LowEssentials = 90;

    private void BuildPlanTrees(SetupPlan plan)
    {
        BuildCoverageTree(plan);
        BuildNotesTree(plan);
    }

    // The quality rows of the plan as a tree: game -> aircraft -> seats. Every picked game is there, also one the plan
    // has nothing for (then with the reason). The priority list comes first; in a big game the aircraft not listed sit in
    // "Other aircraft" (closed).
    private void BuildCoverageTree(SetupPlan plan)
    {
        Dictionary<string, SetupQuality> quality = new(StringComparer.OrdinalIgnoreCase);
        foreach (SetupQuality row in plan.Quality.Where(q => !SeatGroups.IsPseudoSeat(q.Aircraft)))
            quality.TryAdd(row.Aircraft, row);
        List<GameTreeSource> sources = [];
        foreach (SetupQuality row in quality.Values)
        {
            SetupAircraftItem? known = allAircraft.FirstOrDefault(a => string.Equals(a.Key, row.Aircraft, StringComparison.OrdinalIgnoreCase));
            string game = known?.Game ?? row.Game;
            string module = known?.Module ?? (SeatGroups.IsCrewSeat(row.Aircraft) || SeatGroups.IsPilotSeat(row.Aircraft) ? SeatGroups.BaseKey(row.Aircraft) : string.Empty);
            string name = row.Aircraft == game ? GameName(game) : known?.Name is { Length: > 0 } n ? n : row.Aircraft;
            sources.Add(new GameTreeSource(row.Aircraft, game, GameName(game), name, module));
        }
        List<GameTreeNode> roots = GameTree.Build(sources);
        foreach (GameTreeNode node in roots.SelectMany(r => r.SelfAndDescendants()))
        {
            if (node.IsLeaf && quality.TryGetValue(node.Key, out SetupQuality? row))
            {
                node.Subtitle = row.Tier >= 0 ? T("Priority {0}", row.Tier + 1) : node.Kind == GameTreeKind.Seat ? string.Empty : node.Subtitle;
            }
        }
        // Every picked game: the ones without a row get an entry that says why.
        GamesNotLaidOut.Clear();
        foreach (string game in plan.Games.Count > 0 ? plan.Games : ChosenGames)
        {
            if (roots.Any(r => string.Equals(r.Game, game, StringComparison.OrdinalIgnoreCase)))
                continue;
            GameTreeNode missing = new(GameTreeKind.Game, game, game, GameName(game)) { Badge = T("nothing laid out"), BadgeIsWarning = true };
            missing.AddLine(T("JoyPro has not read this game's commands on this PC yet (it reads them from the installed game). Install or start the game once, then make the plan again."));
            roots.Add(missing);
            GamesNotLaidOut.Add(GameName(game));
        }
        OnPropertyChanged(nameof(HasGamesNotLaidOut));
        OnPropertyChanged(nameof(GamesNotLaidOutText));
        roots = roots.OrderBy(r => GameOrder(r.Game)).ToList();
        foreach (GameTreeNode root in roots)
        {
            SortAndSplit(root, quality);
            // Every game at one look: a big one (DCS with all its aircraft) stays closed next to other games.
            root.IsExpanded = roots.Count == 1 || root.Children.Count <= 12;
        }
        foreach (GameTreeNode root in roots)
            SetCoverage(root, quality);
        CoverageTree.SetRoots(roots, false);
    }

    // The priority list first (by priority), then by name; a game with many aircraft keeps the ones not listed in
    // "Other aircraft".
    private static void SortAndSplit(GameTreeNode game, Dictionary<string, SetupQuality> quality)
    {
        if (!game.HasChildren)
            return;
        int Rank(GameTreeNode node)
        {
            List<int> tiers = node.Leaves().Select(l => quality.TryGetValue(l.Key, out SetupQuality? q) ? q.Tier : -1).Where(t => t >= 0).ToList();
            return tiers.Count == 0 ? int.MaxValue : tiers.Min();
        }
        List<GameTreeNode> ordered = game.Children.OrderBy(Rank).ThenBy(c => c.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
        List<GameTreeNode> listed = ordered.Where(c => Rank(c) != int.MaxValue).ToList();
        List<GameTreeNode> others = ordered.Where(c => Rank(c) == int.MaxValue).ToList();
        game.Children.Clear();
        foreach (GameTreeNode node in listed)
            game.Children.Add(node);
        if (listed.Count > 0 && others.Count > 6)
        {
            GameTreeNode rest = new(GameTreeKind.Aircraft, "other:" + game.Key, game.Game, T("Other aircraft"), Plural("{0} aircraft you did not list", "{0} aircraft you did not list", others.Count, others.Count)); // nonloc
            foreach (GameTreeNode node in others)
                rest.Add(node);
            game.Add(rest);
        }
        else
        {
            foreach (GameTreeNode node in others)
                game.Children.Add(node);
        }
        // A plain aircraft with a priority shows it under its name (its seats show theirs).
        foreach (GameTreeNode node in game.Children.Where(c => c.HasChildren && !c.Key.StartsWith("other:", StringComparison.Ordinal)))
        {
            int rank = Rank(node);
            if (rank != int.MaxValue)
                node.Subtitle = T("Priority {0}", rank + 1) + " | " + node.Subtitle;
        }
    }

    // A leaf's coverage is its quality row; a game's or an aircraft's is the sum of its seats (the important functions of
    // all of them together).
    private static (int EssentialPlaced, int EssentialTotal, int Placed, int Total) SetCoverage(GameTreeNode node, Dictionary<string, SetupQuality> quality)
    {
        (int ep, int et, int p, int t) sum = (0, 0, 0, 0);
        if (node.IsLeaf)
        {
            if (quality.TryGetValue(node.Key, out SetupQuality? row))
                sum = (row.EssentialPlaced, row.EssentialTotal, row.Placed, row.Total);
        }
        else
        {
            foreach (GameTreeNode child in node.Children.Where(c => !c.IsLine))
            {
                var part = SetCoverage(child, quality);
                sum = (sum.ep + part.EssentialPlaced, sum.et + part.EssentialTotal, sum.p + part.Placed, sum.t + part.Total);
            }
        }
        if (sum.t > 0 || sum.et > 0)
        {
            node.Essentials = sum.et > 0 ? 100.0 * sum.ep / sum.et : 100;
            node.All = sum.t > 0 ? 100.0 * sum.p / sum.t : 100;
            node.CoverageIsLow = node.Essentials < LowEssentials;
        }
        return sum;
    }

    // ---- "How JoyPro did it": only what helps to decide, by game and aircraft ----

    // Notes that say nothing a user can act on (counts, internal sources, things that are obvious): left out.
    private static readonly Regex InternalNote = new(
        @"^(\d+ new relations for |Function map: |Placement \d+ % toward the real aircraft|Phase layers: not needed|Cockpit entry not found|The function map could not be used|Modifier "")",
        RegexOptions.CultureInvariant);

    // "<aircraft or game id>: ..." - a note about one aircraft or game.
    private static readonly Regex KeyedNote = new(@"^(?<key>[^:]{1,60}):\s", RegexOptions.CultureInvariant);

    // "JoyPro's function catalog has no pitch / roll ..." for a seat that flies nothing (operator, gunner, the AI menu).
    private static readonly Regex NoFlightAxes = new(@"^(?<key>.+?): JoyPro's function catalog has no ", RegexOptions.CultureInvariant);

    public ObservableCollection<string> GeneralNotes { get; } = [];

    // Whether a note of the plan helps the user (the GUI-side filter; tests).
    internal static bool IsUsefulNote(string note)
    {
        if (string.IsNullOrWhiteSpace(note) || InternalNote.IsMatch(note))
            return false;
        Match noAxes = NoFlightAxes.Match(note);
        if (noAxes.Success && SeatGroups.IsCrewSeat(noAxes.Groups["key"].Value.Trim()))
            return false;
        return true;
    }

    private void BuildNotesTree(SetupPlan plan)
    {
        GeneralNotes.Clear();
        Dictionary<string, GameTreeNode> byKey = new(StringComparer.OrdinalIgnoreCase);
        foreach (GameTreeNode node in CoverageTree.AllNodes())
            byKey.TryAdd(node.Key, node);
        // The notes per game / aircraft, in the tree's structure (only the branches with something to say).
        Dictionary<GameTreeNode, List<(string Text, bool Warn)>> lines = [];
        void Add(GameTreeNode node, string text, bool warn)
        {
            if (!lines.TryGetValue(node, out List<(string, bool)>? list))
                lines[node] = list = [];
            if (!list.Any(l => l.Item1 == text))
                list.Add((text, warn));
        }
        List<string> allNotes = plan.Notes.Concat(plan.Warnings).Distinct(StringComparer.Ordinal).ToList();
        // "One way per function; Landing gear; separate buttons; ..." -> one plain sentence per function.
        List<string> variantLines = PlainVariantNotes(allNotes);
        foreach (string note in allNotes)
        {
            if (!IsUsefulNote(note) || VariantNote.IsMatch(note))
                continue;
            bool warn = plan.Warnings.Contains(note) || note.StartsWith("Countermeasures", StringComparison.Ordinal) || note.Contains("nothing laid out", StringComparison.Ordinal);
            Match keyed = KeyedNote.Match(note);
            if (keyed.Success && byKey.TryGetValue(keyed.Groups["key"].Value.Trim(), out GameTreeNode? target))
            {
                // The note names its aircraft by the tree: "Mi-24P_pilot: ..." -> under Mi-24P > Pilot, without the id.
                Add(target, WithAircraftNames(EngineText.Tr(note[(keyed.Length)..].Trim())), warn);
                continue;
            }
            GeneralNotes.Add(WithAircraftNames(WithGameNames(EngineText.Tr(note))));
        }
        // What did not fit, per aircraft of the priority list: the important functions, and what the user can do.
        bool missedSome = false;
        foreach (GameTreeNode leaf in CoverageTree.AllNodes().Where(n => n.IsLeaf && !n.IsLine))
        {
            SetupQuality? row = plan.Quality.FirstOrDefault(q => string.Equals(q.Aircraft, leaf.Key, StringComparison.OrdinalIgnoreCase));
            if (row == null || row.Tier < 0)
                continue;
            List<string> missing = plan.NotPlaced.Where(n => n.Essential && n.Aircraft.Contains(leaf.Key, StringComparer.OrdinalIgnoreCase))
                .OrderByDescending(n => n.Importance).Select(n => FunctionNames.Plain(n.Relation, n.Function)).Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();
            if (missing.Count == 0)
                continue;
            Add(leaf, T("Did not fit: {0}.", string.Join(", ", missing.Take(5)) + (missing.Count > 5 ? " " + T("+{0} more", missing.Count - 5) : string.Empty)), true);
            missedSome = true;
        }
        foreach (string line in variantLines)
            GeneralNotes.Add(WithAircraftNames(WithGameNames(line)));
        // What the user can do about it: said once, not under every aircraft.
        if (missedSome)
            GeneralNotes.Insert(0, T("Some important functions did not fit (listed under their aircraft below). Give them a button in the review (Not placed), or allow a modifier with \"Cover more\"."));
        List<GameTreeNode> roots = [];
        if (GeneralNotes.Count > 0)
        {
            GameTreeNode general = new(GameTreeKind.Game, "general", string.Empty, T("All games")) { IsExpanded = true }; // nonloc
            foreach (string note in GeneralNotes)
                general.AddLine(note);
            roots.Add(general);
        }
        foreach (GameTreeNode game in CoverageTree.Roots)
        {
            GameTreeNode? copy = CopyWithLines(game, lines);
            if (copy != null)
                roots.Add(copy);
        }
        if (PlanRules.Count > 0)
        {
            GameTreeNode devices = new(GameTreeKind.Game, "devices", string.Empty, T("Your devices")) { IsExpanded = false }; // nonloc
            foreach (string rule in PlanRules)
                devices.AddLine(rule);
            roots.Add(devices);
        }
        NotesTree.SetRoots(roots, false);
        OnPropertyChanged(nameof(HasNotes));
    }

    public bool HasNotes => NotesTree.Roots.Count > 0;

    // A copy of the coverage branch that holds notes (the others are left out), open where it has something to say.
    private static GameTreeNode? CopyWithLines(GameTreeNode node, Dictionary<GameTreeNode, List<(string Text, bool Warn)>> lines)
    {
        List<GameTreeNode> children = node.Children.Select(c => CopyWithLines(c, lines)).Where(c => c != null).Cast<GameTreeNode>().ToList();
        lines.TryGetValue(node, out List<(string Text, bool Warn)>? own);
        if (children.Count == 0 && (own == null || own.Count == 0))
            return null;
        GameTreeNode copy = new(node.Kind, node.Key, node.Game, node.Kind == GameTreeKind.Seat && node.Parent != null ? node.Title : node.Title) { IsExpanded = true };
        foreach ((string text, bool warn) in own ?? [])
            copy.AddLine(text, warn);
        foreach (GameTreeNode child in children)
            copy.Add(child);
        return copy;
    }

    // "Mi-24P_pilot" -> "Mi-24P (Pilot)", "F-16C_50" -> "F-16C Block 50/52" in a note: the names the tree shows.
    // (fix 2.7.6: one pass over the text - replaced one key after the other, "A-10C" was found again inside the new
    // "A-10C II (Suite 7, Tank Killer)" and the note read "A-10C (Precision Engagement) II (Suite 7, Tank Killer)")
    private string WithAircraftNames(string text)
    {
        Dictionary<string, string> names = new(StringComparer.Ordinal);
        foreach (GameTreeNode leaf in CoverageTree.AllNodes().Where(n => n.IsLeaf && !n.IsLine && n.Key != n.Game))
        {
            string name = leaf.Kind == GameTreeKind.Seat && leaf.Parent != null ? leaf.Parent.Title + " (" + leaf.Title + ")" : leaf.Title;
            if (name != leaf.Key && !names.ContainsKey(leaf.Key))
                names[leaf.Key] = name;
        }
        if (names.Count == 0)
            return text;
        string pattern = @"(?<![\w-])(?:" + string.Join("|", names.Keys.OrderByDescending(k => k.Length).Select(Regex.Escape)) + @")(?![\w-])";
        return Regex.Replace(text, pattern, m => names[m.Value]);
    }

    // ---- one way per function, in plain words ----

    // The engine's "<function>: <form>[ for <aircraft>]; <reason>" (engine/SetupWizard/SetupVariants.cs NoteOf; an aircraft
    // without the chosen form is named: "Speed brake: separate buttons for F-16C_50, A-10C II +2; the game has no one-button
    // command for it") and the older "One way per function; <function>; <form>; <reason>".
    private static readonly Regex VariantNote = new(@"^(?:One way per function; (?<name>[^;]+); (?<form>[^;]+)|(?<name>[^:;]+): (?<form>one toggle button|next / previous|separate buttons|its most important position only|left out|one button per position)(?: for (?<planes>[^;]+))?); (?<reason>.+)$", RegexOptions.CultureInvariant);

    private static readonly Regex RoomReason = new(@"^(?<kind>there is room|inputs are short) \((?<supply>\d+) buttons for (?<need>\d+) functions(?: of (?<plane>[^)]+))?\)$", RegexOptions.CultureInvariant);

    // One plain sentence per function the plan decided ("Landing gear: separate buttons for each way, because one of your
    // switches is labelled for it."): the forms of all its aircraft together (the speed brake with separate buttons
    // where an aircraft has them, else its toggle), in the language shown.
    internal static List<string> PlainVariantNotes(IEnumerable<string> notes)
    {
        List<string> lines = [];
        foreach (IGrouping<string, Match> family in notes.Select(n => VariantNote.Match(n)).Where(m => m.Success)
                     .GroupBy(m => m.Groups["name"].Value.Trim(), StringComparer.Ordinal))
        {
            List<Match> general = family.Where(m => !m.Groups["planes"].Success).ToList();
            if (general.Count > 0)
            {
                List<string> forms = general.Select(m => m.Groups["form"].Value.Trim()).Distinct(StringComparer.Ordinal).ToList();
                string reason = general.Select(m => m.Groups["reason"].Value.Trim()).First();
                string what = PlainForm(forms[0]);
                for (int i = 1; i < forms.Count; i++)
                    what = T("{0} where the aircraft has them, else {1}", what, PlainForm(forms[i]));
                lines.Add(T("{0}: {1}, because {2}.", EngineText.Tr(family.Key), what, PlainVariantReason(reason)));
            }
            // (the aircraft that have another form, named: the note never says "one toggle button" over an F-16's pair)
            foreach (Match named in family.Where(m => m.Groups["planes"].Success))
                lines.Add(T("{0} for {1}: {2}, because {3}.", EngineText.Tr(family.Key), named.Groups["planes"].Value.Trim(), PlainForm(named.Groups["form"].Value.Trim()),
                            PlainVariantReason(named.Groups["reason"].Value.Trim())));
        }
        return lines;
    }

    private static string PlainForm(string form) => form switch
    {
        "separate buttons" => T("separate buttons for each way (up and down, in and out)"),
        "next / previous" => T("next and previous buttons"),
        // (2.7.6: "Seat: its most important position only" read as a riddle)
        "its most important position only" => T("only its most important setting gets a button"),
        _ => EngineText.Tr(form)
    };

    internal static string PlainVariantReason(string reason)
    {
        Match room = RoomReason.Match(reason);
        if (room.Success)
        {
            string supply = room.Groups["supply"].Value, need = room.Groups["need"].Value;
            if (room.Groups["kind"].Value == "there is room")
                return T("your devices have room for it ({0} buttons for {1} functions)", supply, need);
            return room.Groups["plane"].Success
                ? T("buttons are short ({0} buttons for {1} functions of {2})", supply, need, room.Groups["plane"].Value)
                : T("buttons are short ({0} buttons for {1} functions)", supply, need);
        }
        return reason switch
        {
            "a switch of your devices is labelled for it" => T("one of your switches is labelled for it"),
            "both positions fit one latched switch of your devices" => T("both positions fit on one of your on / off switches"),
            "you asked for one input (toggle / cycle)" => T("you asked for one button"),
            "you asked for separate buttons" => T("you asked for separate buttons"),
            "separate buttons would have taken an input a more important function needs" => T("separate buttons would take a button that a more important function needs"),
            "the other form found no input" => T("the other way found no free button"),
            _ => EngineText.Tr(reason)
        };
    }

    // ---- "Cover more": what 0 to 3 modifiers would reach, and the plan again with the chosen number ----

    public ObservableCollection<SetupCoverageChoice> CoverageChoices { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCoverageChoices))]
    private bool coverageKnown;

    [ObservableProperty]
    private string coverageNote = string.Empty;

    [ObservableProperty]
    private bool isMeasuringCoverage;

    public bool HasCoverageChoices => CoverageKnown && CoverageChoices.Count > 0;

    // The engine has no "setup coverage" yet: the numbers come from making the plan with each count (slower, on request).
    private bool coverageCommandMissing;

    public int[] CoverageCounts { get; } = [0, 1, 2, 3];

    // engine setup coverage --plan <plan.json> --modifiers 0,1,2,3 --json: the important and all functions covered with
    // each number of modifiers, for the priority list (all aircraft when there is none). Read quietly after each plan.
    // A measure in flight is replaced by a newer one (the quiet one after the plan and "Compare" never both fill the list).
    private int coverageMeasure;

    // (fix 2.7.6, walkthrough) The comparison stays on the page while it is measured again after a new plan (it collapsed
    // to "Compare" after "Use this"); the plan now is the row of the modifiers it really uses (a plan that asked for none
    // but got two showed its numbers under "No modifier"); "Use this" makes the plan the numbers came from.
    private async Task MeasureCoverageAsync(bool slowAllowed)
    {
        int measure = ++coverageMeasure;
        if (Plan == null || !File.Exists(PlanFile))
        {
            CoverageChoices.Clear();
            CoverageKnown = false;
            RaiseCoverageVerdict();
            return;
        }
        int version = planVersion;
        Dictionary<int, (double Essentials, double All)> found = [];
        Dictionary<int, int> planWith = [];
        if (!coverageCommandMissing)
        {
            IsMeasuringCoverage = true;
            EngineCommandResult? result;
            try
            {
                result = await runEngine(["setup", "coverage", "--plan", PlanFile, "--modifiers", string.Join(",", CoverageCounts), "--json"], false, false, T("Measuring what more modifiers would cover..."), true);
            }
            finally
            {
                IsMeasuringCoverage = false;
            }
            if (result == null || result.ExitCode != 0)
            {
                if (result != null && (result.StandardError + result.StandardOutput).Contains("Unknown", StringComparison.OrdinalIgnoreCase))
                    coverageCommandMissing = true;
            }
            else
            {
                string json = MainWindowViewModel.ExtractJsonPayload(result.StandardOutput);
                found = ReadOverall(json, planWith);
                if (found.Count == 0)
                    found = ReadCoverage(json, PriorityKeys());
            }
        }
        if (found.Count == 0 && coverageCommandMissing && slowAllowed)
        {
            IsMeasuringCoverage = true;
            try
            {
                foreach (int count in CoverageCounts)
                {
                    string file = Path.Combine(workFolder, "plan-coverage-" + count.ToString(CultureInfo.InvariantCulture) + ".json");
                    if (File.Exists(file))
                        File.Delete(file);
                    // (as many modifiers as help, at most this many: as "Use this" makes it)
                    List<string> args = await PlanArgumentsAsync(count, file, false);
                    EngineCommandResult? result = await runEngine(args, true, false, T("Making the plan with {0} modifiers to compare...", count), true);
                    if (version != planVersion)
                        return;
                    SetupPlan? other = result != null && result.ExitCode == 0 ? ReadPlanFile(file) : null;
                    if (other != null)
                        found[count] = Covered(other, PriorityKeys());
                }
            }
            finally
            {
                IsMeasuringCoverage = false;
            }
        }
        if (version != planVersion || measure != coverageMeasure)
            return;
        if (found.Count == 0 && CoverageKnown)
            return;
        CoverageChoices.Clear();
        // The plan as it is counts for the number of modifiers it really uses (what the user sees in the tree).
        int used = Plan == null ? 0 : Plan.Modifiers.Count(m => !m.Switch);
        if (Plan != null && CoverageCounts.Contains(used))
            found[used] = Covered(Plan, PriorityKeys());
        int nowRow = PlanNowRow(CoverageCounts.Select(c => (c, planWith.TryGetValue(c, out int w) ? w : c)), used);
        foreach (int count in CoverageCounts)
        {
            bool known = found.TryGetValue(count, out (double Essentials, double All) value);
            int with = planWith.TryGetValue(count, out int fewer) ? fewer : count;
            SetupCoverageChoice choice = new(count, known ? value.Essentials : -1, known ? value.All : -1, count == nowRow, with);
            choice.UseCommand = new AsyncRelayCommand(() => UseCoverageChoiceAsync(choice));
            CoverageChoices.Add(choice);
        }
        CoverageKnown = found.Count > 1;
        CoverageNote = CoverageKnown ? string.Empty
            : coverageCommandMissing ? T("Press \"Compare\" to see what 1, 2 or 3 modifiers would cover (JoyPro makes the plan once per number; about a minute).")
            : string.Empty;
        OnPropertyChanged(nameof(HasCoverageChoices));
        RaiseCoverageVerdict();
    }

    // Modifiers that add less than 2 points of the important functions: said plainly, not only in the bars.
    public string CoverageVerdict
    {
        get
        {
            List<SetupCoverageChoice> known = HasCoverageChoices ? CoverageChoices.Where(c => c.IsKnown).ToList() : [];
            if (known.Count < 2)
                return string.Empty;
            double fewest = known.OrderBy(c => c.Count).First().Essentials;
            // (fix 2.7.6: said at 80 % too; "fits almost everything" only where it does)
            if (known.Max(c => c.Essentials) - fewest >= 2)
                return string.Empty;
            return fewest >= 95 ? T("Your devices already fit almost everything; modifiers add little.") : T("More modifiers would add little here.");
        }
    }

    public bool HasCoverageVerdict => CoverageVerdict.Length > 0;

    private void RaiseCoverageVerdict()
    {
        OnPropertyChanged(nameof(CoverageVerdict));
        OnPropertyChanged(nameof(HasCoverageVerdict));
    }

    // What the plan covers of the given aircraft (all of them when none is given): important and all functions in %.
    internal static (double Essentials, double All) Covered(SetupPlan plan, IReadOnlyCollection<string> keys)
    {
        List<SetupQuality> rows = plan.Quality.Where(q => !SeatGroups.IsPseudoSeat(q.Aircraft) && (keys.Count == 0 || keys.Contains(q.Aircraft, StringComparer.OrdinalIgnoreCase))).ToList();
        if (rows.Count == 0)
            rows = plan.Quality;
        int et = rows.Sum(r => r.EssentialTotal), ep = rows.Sum(r => r.EssentialPlaced), t = rows.Sum(r => r.Total), p = rows.Sum(r => r.Placed);
        return (et > 0 ? 100.0 * ep / et : 100, t > 0 ? 100.0 * p / t : 100);
    }

    // The coverage JSON of engine setup coverage: per game / aircraft and number of modifiers the important ("Essentials")
    // and all ("All") functions in %. Rows of the given aircraft are averaged (all rows when none is given); a row without
    // an aircraft and game is the whole plan and wins.
    // The coverage JSON's "Overall": per number of modifiers the picked aircraft together and the number "Use this" makes
    // the plan with (PlanWith); empty when the engine does not write it.
    internal static Dictionary<int, (double Essentials, double All)> ReadOverall(string json, Dictionary<int, int> planWith)
    {
        Dictionary<int, (double Essentials, double All)> found = [];
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("Overall", out JsonElement overall) || overall.ValueKind != JsonValueKind.Array)
                return found;
            foreach (JsonElement item in overall.EnumerateArray())
            {
                if (Num(item, "Count") is not double count || Num(item, "EssentialsPercent") is not double essentials)
                    continue;
                found[(int)count] = (essentials, Num(item, "AllPercent") ?? -1);
                if (Num(item, "PlanWith") is double with)
                    planWith[(int)count] = (int)with;
            }
        }
        catch (JsonException)
        {
            found.Clear();
        }
        return found;
    }

    internal static Dictionary<int, (double Essentials, double All)> ReadCoverage(string json, IReadOnlyCollection<string> keys)
    {
        Dictionary<int, (double Essentials, double All)> overall = [];
        Dictionary<int, List<(double Essentials, double All)>> rows = [];
        Dictionary<int, List<(double Essentials, double All)>> all = [];
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            void Walk(JsonElement item, string plane, string game)
            {
                if (item.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement child in item.EnumerateArray())
                        Walk(child, plane, game);
                    return;
                }
                if (item.ValueKind != JsonValueKind.Object)
                    return;
                string itemPlane = Str(item, "Plane", Str(item, "Aircraft", plane));
                string itemGame = Str(item, "Game", game);
                if (Num(item, "Modifiers") is double count && (Num(item, "Essentials") ?? Num(item, "EssentialsPercent")) is double essentials)
                {
                    double everything = Num(item, "All") ?? Num(item, "AllPercent") ?? -1;
                    int n = (int)count;
                    if (itemPlane.Length == 0 && itemGame.Length == 0)
                        overall[n] = (essentials, everything);
                    else if (itemPlane.Length > 0)
                    {
                        (keys.Count == 0 || keys.Contains(itemPlane, StringComparer.OrdinalIgnoreCase) ? rows : all).TryAdd(n, []);
                        (keys.Count == 0 || keys.Contains(itemPlane, StringComparer.OrdinalIgnoreCase) ? rows : all)[n].Add((essentials, everything));
                    }
                }
                foreach (JsonProperty property in item.EnumerateObject())
                {
                    if (property.Value.ValueKind is JsonValueKind.Array or JsonValueKind.Object)
                        Walk(property.Value, itemPlane, itemGame);
                }
            }
            Walk(doc.RootElement, string.Empty, string.Empty);
        }
        catch (JsonException)
        {
            return [];
        }
        if (overall.Count > 0 && (keys.Count == 0 || rows.Count == 0))
            return overall;
        Dictionary<int, List<(double Essentials, double All)>> use = rows.Count > 0 ? rows : all;
        return use.ToDictionary(r => r.Key, r => (r.Value.Average(v => v.Essentials), r.Value.Where(v => v.All >= 0).Select(v => v.All).DefaultIfEmpty(-1).Average()));
    }

    private static string Str(JsonElement item, string name, string fallback) =>
        item.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? fallback : fallback;

    private static double? Num(JsonElement item, string name) =>
        item.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number ? value.GetDouble() : null;

    // (fix 2.7.6, walkthrough 3: after "Use this" the "the plan now" marker stayed on the old row while the numbers were
    // measured again) The marker follows the plan in use at once: the row of the modifiers it really uses, with its numbers.
    private void MarkCoverageCurrent(SetupPlan plan)
    {
        if (CoverageChoices.Count == 0)
            return;
        int used = plan.Modifiers.Count(m => !m.Switch);
        (double Essentials, double All) mine = Covered(plan, PriorityKeys());
        List<SetupCoverageChoice> old = CoverageChoices.ToList();
        int nowRow = PlanNowRow(old.Select(c => (c.Count, c.PlanWith)), used);
        CoverageChoices.Clear();
        foreach (SetupCoverageChoice was in old)
        {
            bool now = was.Count == nowRow;
            SetupCoverageChoice choice = new(was.Count, was.Count == used ? mine.Essentials : was.Essentials, was.Count == used ? mine.All : was.All, now, was.PlanWith);
            choice.UseCommand = new AsyncRelayCommand(() => UseCoverageChoiceAsync(choice));
            CoverageChoices.Add(choice);
        }
        OnPropertyChanged(nameof(HasCoverageChoices));
        RaiseCoverageVerdict();
    }

    // (fix 2.7.7: with a tie, e.g. every row at 100 %, "No modifier" and "1 modifier" both said "the plan now") The marker is
    // on exactly one row: the one whose count is the modifiers the plan really uses; only when no row has that count, the
    // fewest-count row whose "Use this" makes such a plan. -1 = none.
    internal static int PlanNowRow(IEnumerable<(int Count, int PlanWith)> rows, int used)
    {
        List<(int Count, int PlanWith)> list = rows.ToList();
        if (list.Any(r => r.Count == used))
            return used;
        return list.Where(r => r.PlanWith == used).Select(r => r.Count).DefaultIfEmpty(-1).Min();
    }

    // "Compare": the slow way when the engine cannot measure it by itself.
    [RelayCommand]
    private Task CompareCoverageAsync() => MeasureCoverageAsync(true);

    // "Use 2 modifiers": the plan again with that many (as many as help, not as few as possible).
    [RelayCommand]
    private async Task UseCoverageChoiceAsync(SetupCoverageChoice? choice)
    {
        if (choice == null || IsWorking)
            return;
        // (the plan the numbers came from: at most this many modifiers, as many as help - the compare's PlanWith)
        SetupPlan? before = Plan;
        string? beforeJson = before != null && File.Exists(PlanFile) ? File.ReadAllText(PlanFile, Encoding.UTF8) : null;
        int oldModifiers = Modifiers;
        bool oldFewer = PreferFewer;
        Modifiers = choice.PlanWith;
        PreferFewer = false;
        await MakePlanAsync();
        // (fix 2.7.6, walkthrough 2: two modifiers placed fewer functions than one) More modifiers never cover less: a plan
        // that leaves a picked aircraft with fewer essentials or fewer functions placed is not taken.
        if (before != null && beforeJson != null && Plan != null && Plan != before && Plan.Modifiers.Count >= before.Modifiers.Count)
        {
            SetupQuality? lost = before.Quality.Where(q => q.Tier >= 0).FirstOrDefault(q =>
                Plan.Quality.FirstOrDefault(x => string.Equals(x.Aircraft, q.Aircraft, StringComparison.OrdinalIgnoreCase)) is not { } now ||
                now.EssentialPlaced < q.EssentialPlaced || now.Placed < q.Placed);
            if (lost != null)
            {
                File.WriteAllText(PlanFile, beforeJson, Encoding.UTF8);
                Modifiers = oldModifiers;
                PreferFewer = oldFewer;
                ReadGameTitles(beforeJson);
                LoadPlan(before);
                Status = T("With {0} modifiers {1} would get fewer functions: the plan stays as it was.", choice.PlanWith, SeatName(lost.Aircraft));
            }
        }
    }

    // ---- the game's own names in the review (one game or aircraft picked) ----

    // (relation name, aircraft key) -> the game's command name and what it does; "" = the relation's own (all its aircraft).
    private readonly Dictionary<(string Relation, string Aircraft), (string Title, string Description)> gameTitles = [];

    // The plan JSON's GameTitle / GameDescription of each relation (and of each node, per aircraft, when the engine names
    // them there). Read beside SetupPlanJson, which keeps only what the planner needs.
    internal void ReadGameTitles(string json)
    {
        gameTitles.Clear();
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            foreach (string list in new[] { "Relations", "NotPlaced" })
            {
                if (!doc.RootElement.TryGetProperty(list, out JsonElement items) || items.ValueKind != JsonValueKind.Array)
                    continue;
                foreach (JsonElement item in items.EnumerateArray())
                {
                    string name = Str(item, "Name", Str(item, "Relation", Str(item, "RelationName", string.Empty)));
                    if (name.Length == 0)
                        continue;
                    string title = Str(item, "GameTitle", string.Empty), description = Str(item, "GameDescription", string.Empty);
                    string plane = Str(item, "Plane", string.Empty);
                    if (title.Length > 0 || description.Length > 0)
                        gameTitles.TryAdd((name, plane), (title, description));
                    // Per aircraft: the plan items (Items: Plane = the aircraft, Seat = the seat's key) or the nodes.
                    foreach (string part in new[] { "Items", "Nodes" })
                    {
                        if (!item.TryGetProperty(part, out JsonElement nodes) || nodes.ValueKind != JsonValueKind.Array)
                            continue;
                        foreach (JsonElement node in nodes.EnumerateArray())
                        {
                            string aircraft = Str(node, "Seat", string.Empty) is { Length: > 0 } seat ? seat : Str(node, "Aircraft", Str(node, "Plane", string.Empty));
                            string nodeTitle = Str(node, "GameTitle", Str(node, "Title", string.Empty));
                            string nodeDescription = Str(node, "GameDescription", Str(node, "Description", string.Empty));
                            if (aircraft.Length > 0 && (nodeTitle.Length > 0 || nodeDescription.Length > 0))
                                gameTitles.TryAdd((name, aircraft), (nodeTitle, nodeDescription));
                        }
                    }
                }
            }
        }
        catch (JsonException)
        {
        }
    }

    // The game's command name of a relation for one aircraft (or a game-wide entry): its node's, else the relation's,
    // else (an engine without these names) the function's name.
    private (string Title, string Description) GameTitleOf(SetupPlanRelation relation, string aircraft)
    {
        if (gameTitles.TryGetValue((relation.Name, aircraft), out var own) || gameTitles.TryGetValue((relation.Name, string.Empty), out own))
            return own;
        return (relation.FunctionName.Length > 0 ? relation.FunctionName : string.Empty, string.Empty);
    }

    // ---- one button or several per function (gear, flaps, speed brake, master modes, radar modes ...) ----

    public string ActionStyleRowsHeader => ActionStyleRows.Count(r => r.Selected != null && r.Selected.Id != ActionStyleAuto) is int own and > 0
        ? T("Per function ({0} with an answer of their own)", own)
        : T("Per function");

    // The engine's --action-style: auto (toggle when the inputs are short, separate when there is room), toggle, separate.
    public IReadOnlyList<SetupRoleOption> ActionStyleChoices { get; } =
    [
        new(ActionStyleAuto, T("Automatic")),
        new(ActionStyleToggle, T("One button (toggle or next)")),
        new(ActionStyleSeparate, T("Several buttons (one per position)"))
    ];

    public const string ActionStyleAuto = "auto";
    public const string ActionStyleToggle = "toggle";
    public const string ActionStyleSeparate = "separate";

    // The functions with a toggle and a position each (the engine's function names for --action-style-for).
    public ObservableCollection<SetupActionStyleRow> ActionStyleRows { get; } = [];

    [ObservableProperty]
    private SetupRoleOption? actionStyle;

    partial void OnActionStyleChanged(SetupRoleOption? value) => ChoiceChanged();

    public string ActionStyleText => T("Many functions come as one button or as several: a toggle or next / previous, or one button per position or mode (landing gear, flaps, speed brake, master modes, radar modes, lights ...). Automatic: one button when your buttons run short, one per position when there is room. Never both for the same function.");

    // The functions of DB/Functions/function-variants.json (the engine's family ids; "id:" families by their name).
    private void InitActionStyles()
    {
        ActionStyle = ActionStyleChoices[0];
        foreach ((string function, string title) in new[]
                 {
                     ("gear", T("Landing gear")), ("flaps", T("Flaps")), ("airbrake", T("Airbrake / speed brake")), ("master_arm", T("Master arm")), // nonloc
                     ("master_mode", T("Master mode (NAV / A-A / A-G)")), ("radar_mode", T("Radar mode")), ("weapon_select", T("Weapon select")), ("tailhook", T("Tail hook")), // nonloc
                     ("canopy", T("Canopy")), ("gun_arm", T("Gun arm / safety")), ("nvg", T("Night vision")), ("wing_fold", T("Wing fold")), // nonloc
                     ("electrics_battery", T("Battery")), ("electrics_alternator", T("Alternator")) // nonloc
                 })
        {
            SetupActionStyleRow row = new(function, title, ActionStyleChoices);
            row.Changed = () =>
            {
                ChoiceChanged();
                OnPropertyChanged(nameof(ActionStyleRowsHeader));
            };
            ActionStyleRows.Add(row);
        }
    }

    // --action-style and --action-style-for for setup plan (nothing while everything is automatic: an older engine works).
    private void AddActionStyleArguments(List<string> args)
    {
        string style = ActionStyle?.Id ?? ActionStyleAuto;
        if (style != ActionStyleAuto)
            args.AddRange(["--action-style", style]);
        List<string> own = ActionStyleRows.Where(r => r.Selected != null && r.Selected.Id != ActionStyleAuto).Select(r => r.Function + "=" + r.Selected!.Id).ToList();
        if (own.Count > 0)
            args.AddRange(["--action-style-for", string.Join(",", own)]);
    }

    // The settings of the last wizard ("auto", "toggle", "separate"; "gear=toggle,flaps=separate").
    public string ActionStyleSetting => ActionStyle?.Id ?? ActionStyleAuto;

    public string ActionStyleForSetting => string.Join(",", ActionStyleRows.Where(r => r.Selected != null && r.Selected.Id != ActionStyleAuto).Select(r => r.Function + "=" + r.Selected!.Id));

    public void UseActionStyleSettings(string style, string styleFor)
    {
        ActionStyle = ActionStyleChoices.FirstOrDefault(c => c.Id == (style ?? string.Empty).Trim().ToLowerInvariant()) ?? ActionStyleChoices[0];
        Dictionary<string, string> own = (styleFor ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => p.Split('=', 2)).Where(p => p.Length == 2).GroupBy(p => p[0], StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First()[1], StringComparer.OrdinalIgnoreCase);
        foreach (SetupActionStyleRow row in ActionStyleRows)
            row.SetSilently(ActionStyleChoices.FirstOrDefault(c => own.TryGetValue(row.Function, out string? id) && c.Id == id) ?? ActionStyleChoices[0]);
        OnPropertyChanged(nameof(ActionStyleRowsHeader));
    }
}
