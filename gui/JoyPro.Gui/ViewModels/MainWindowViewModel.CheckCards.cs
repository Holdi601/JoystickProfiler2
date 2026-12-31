using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;

namespace JoyPro.Gui.ViewModels;

// The check's cards in plain words (docs/ui/check.md): for a first-time PC user every card says what is wrong in game
// words (the aircraft, the buttons as device · button, the commands as the game calls them; never an id, "node" or
// "relation item key"), why it matters in the game, and what to click. Errors have their own icon and fixes like the
// warnings:
//   - "Same command on two buttons" (engine relations duplicates): the two buttons with their relations, what happens,
//     aircraft -> command, the history entry that caused it, one recommended fix, Keep only on X / Ignore / More;
//   - "One button does two things" (engine relations conflicts: an input bound in two relations that both have an
//     action of the same aircraft on) and "One button runs two commands" (a relation with two actions of one
//     aircraft): keep one, ignore, move one to another button, switch off;
//   - "Not written to the game" ("Only add" left a bind out), copied relations, the other errors and notes.
// Every card has an "Open" button per relation: the relation opens with exactly the causing actions and aircraft
// marked and scrolled into view; Back returns to the card. An unknown command (not in the aircraft's current list)
// shows the name the relation stored and where it is, with Remove / Find similar.
// "Ignore" hides a warning while nothing new joins it (the engine keeps it in the profile); an ignored warning that shows
// again because one more button, relation or command joined says so on its card ("Shown again: now also on ...") and
// counts as new. The ignored ones are listed under "Ignored warnings (n)" with "Show again" (CheckIgnored.cs).
public sealed partial class MainWindowViewModel
{
    // The input conflicts and relations with two actions as cards (engine relations conflicts), and the validate lines
    // they stand for (those lines get no plain card of their own).
    private readonly List<CheckIssueCard> inputConflictCards = [];
    private readonly List<CheckIssueCard> actionConflictCards = [];
    private readonly HashSet<string> conflictMessages = new(StringComparer.Ordinal);
    // Binds and modifiers on inputs another program listens to (docs/reserved-inputs.md), from the same answer.
    private readonly List<CheckIssueCard> reservedUseCards = [];
    private readonly HashSet<string> reservedMessages = new(StringComparer.Ordinal);

    // ---------------------------------------------------------------------------------------------------------
    // Words
    // ---------------------------------------------------------------------------------------------------------

    // "Throttle · BTN 9" (the device as people call it, the button as on the key caps), or "no button yet".
    private static string ButtonWords(string device, string input, IReadOnlyList<string>? modifiers)
    {
        string label = DisplayText.BindLabel(device, input, modifiers);
        return label.Length > 0 ? label : T("no button yet");
    }

    // "Throttle · BTN 9 ('A10 - DMS Down')"
    private static string SideWords(string button, string relation) => T("{0} ('{1}')", button, relation);

    // "'Castle Switch AFT'", or for a command the game's list no longer has: "unknown command 'Old name'".
    private static string CommandWords(string title, bool unknown)
    {
        string shown = DisplayText.ActionTitle(title);
        if (!unknown)
            return shown.Length > 0 ? "'" + shown + "'" : T("a command without a name");
        return shown.Length > 0 ? T("unknown command '{0}'", shown) : T("an unknown command without a name");
    }

    // "Caused by: Manage with AI (366 relation changes) on 21.10.2026" (the history's label and summary in words).
    internal static string CausedWords(string label, string summary, string at)
    {
        string what = Localization.Loc.Translate((label ?? string.Empty).Trim());
        if (what.Length == 0)
            return string.Empty;
        string date = (at ?? string.Empty).Trim();
        if (DateTime.TryParseExact(date.Length >= 10 ? date[..10] : date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime day))
            date = day.ToString("d", CultureInfo.CurrentCulture);
        string more = Localization.Loc.Translate((summary ?? string.Empty).Trim());
        return more.Length > 0 && !string.Equals(more, what, StringComparison.OrdinalIgnoreCase)
            ? T("Caused by: {0} ({1}) on {2}", what, more, date)
            : T("Caused by: {0} on {1}", what, date);
    }

    // The aircraft of a game as people say them: DCS's modules with their seats, another game by its name.
    private string PlanesWords(string game, IReadOnlyList<string> planes) =>
        game.Equals("DCS", StringComparison.OrdinalIgnoreCase) && planes.Count > 0 ? AircraftWords(game, planes) : DisplayText.Game(game);

    // The first aircraft as people say it (the group of "By aircraft").
    private string FirstPlaneWords(string game, IReadOnlyList<string> planes) =>
        planes.Count == 0 ? DisplayText.Game(game) : PlanesWords(game, [planes.OrderBy(p => p, StringComparer.OrdinalIgnoreCase).First()]);

    private CheckFix OpenFix(string relation, string button, string game, IReadOnlyCollection<string> ids, IReadOnlyCollection<string> planes) => new()
    {
        Text = T("Open '{0}' ({1})", relation, button),
        Tip = T("Opens the relation with the actions of this card marked; Back returns here."),
        Command = new AsyncRelayCommand(() => OpenCheckRelationAsync(relation, game, ids, planes)),
        IsOpen = true
    };

    private CheckFix ReplaceFix(string relation, string label, string game, string id, string title, IReadOnlyList<string> planes) => new()
    {
        Text = T("Replace {0} on {1} with...", CommandWords(title, false), label),
        Tip = T("Opens '{0}' with Add actions searching for this command's name and its aircraft; tick the action that belongs on this button instead and press Replace. Ctrl+Z undoes it.", relation),
        Command = new AsyncRelayCommand(() => ReplaceCheckActionAsync(relation, game, id, title, planes))
    };

    // ---------------------------------------------------------------------------------------------------------
    // Same command on two buttons (engine relations duplicates: one group = one card)
    // ---------------------------------------------------------------------------------------------------------

    private CheckIssueCard BuildDuplicateCard(JsonElement g, HashSet<string> newKeys)
    {
        string game = ReadJsonString(g, "Game");
        List<string> keys = ReadStringArray(g, "Keys");
        string suggestedRelation = ReadJsonString(g, "Suggested");
        bool suggestOff = ReadJsonBool(g, "SuggestOff");
        int confidence = ReadJsonIntValue(g, "Confidence");
        List<(string Relation, string Button, bool Bound)> sides = [];
        if (g.TryGetProperty("Relations", out JsonElement rel) && rel.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement r in rel.EnumerateArray())
            {
                string bind = DisplayText.BindLabel(ReadJsonString(r, "Device"), ReadJsonString(r, "Input"), null);
                sides.Add((ReadJsonString(r, "Relation"), bind.Length > 0 ? bind : T("no button yet"), bind.Length > 0));
            }
        }
        List<(string Id, string Title, List<string> Planes, List<string> Keys, bool Unknown)> actions = [];
        if (g.TryGetProperty("Actions", out JsonElement acts) && acts.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement a in acts.EnumerateArray())
                actions.Add((ReadJsonString(a, "Id"), DisplayText.ActionTitle(ReadJsonString(a, "Title")), ReadStringArray(a, "Planes"), ReadStringArray(a, "Keys"), ReadJsonBool(a, "Unknown")));
        }
        List<string> allPlanes = actions.SelectMany(a => a.Planes).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        List<string> ids = actions.Select(a => a.Id).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        // A side is named by its button; by its relation where two sides have the same words (or no button).
        string Label((string Relation, string Button, bool Bound) side) =>
            side.Bound && sides.Count(s => string.Equals(s.Button, side.Button, StringComparison.OrdinalIgnoreCase)) == 1 ? side.Button : "'" + side.Relation + "'";

        string title = sides.Count > 2 ? T("Same command on {0} buttons", sides.Count) : T("Same command on two buttons");
        string buttons = string.Join("  ↔  ", sides.Select(s => SideWords(s.Button, s.Relation)));
        string sentence = actions.Count == 1
            ? (sides.Count > 2
                ? T("In {0}, all {1} buttons do {2}. Usually only one of them is wanted.", PlanesWords(game, actions[0].Planes), sides.Count, CommandWords(actions[0].Title, actions[0].Unknown))
                : T("In {0}, both buttons do {1}. Usually only one of them is wanted.", PlanesWords(game, actions[0].Planes), CommandWords(actions[0].Title, actions[0].Unknown)))
            : T("These buttons send the same {0} commands to the game (aircraft below). Usually only one of them is wanted.", actions.Count);
        List<CheckTableRow> rows = actions.Select(a => new CheckTableRow { Left = PlanesWords(game, a.Planes), Right = CommandWords(a.Title, a.Unknown), IsUnknown = a.Unknown }).ToList();
        // They do exactly the same on different inputs (one function on two sticks): that is one relation with two inputs.
        string joinInto = ReadJsonString(g, "JoinInto");
        if (joinInto.Length > 0)
            sentence = T("These relations do exactly the same. Want it on all of these buttons? Make them one relation.");
        List<string> relationNames = sides.Select(s => s.Relation).ToList();
        if (ReadJsonBool(g, "Kept"))
            return IgnoredCard("duplicates", "warning", title, buttons, sentence, rows, T("Aircraft"), T("Command"), keys, game, relationNames, allPlanes);
        // Ignored before; one more button got it since.
        HashSet<string> joined = new(ReadStringArray(g, "NowAlsoIn"), StringComparer.OrdinalIgnoreCase);
        string shownAgain = ReadJsonBool(g, "ShownAgain")
            ? ShownAgainWords(false, sides.Where(s => joined.Contains(s.Relation)).Select(s => SideWords(s.Button, s.Relation)).ToList())
            : string.Empty;

        List<string> reasons = [];
        if (g.TryGetProperty("Reasons", out JsonElement rs) && rs.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement r in rs.EnumerateArray())
            {
                string text = ReasonWords(ReadJsonString(r, "Code"), ReadJsonString(r, "Relation"), ReadJsonString(r, "Detail"));
                if (text.Length > 0 && !reasons.Contains(text))
                    reasons.Add(text);
            }
        }
        (string Relation, string Button, bool Bound) suggestedSide = sides.FirstOrDefault(s => string.Equals(s.Relation, suggestedRelation, StringComparison.OrdinalIgnoreCase));
        string suggestion = suggestedSide.Relation != null ? T("{0}% sure: keep it only on {1}", confidence, Label(suggestedSide))
            : suggestOff ? T("{0}% sure: switch it off on all of these buttons", confidence) : string.Empty;

        List<DuplicateRelationChoice> choices = sides.Select(s => new DuplicateRelationChoice
        {
            Relation = s.Relation,
            BindLabel = s.Bound ? s.Button : string.Empty,
            IsSuggested = string.Equals(s.Relation, suggestedRelation, StringComparison.OrdinalIgnoreCase),
            KeepText = T("Keep only on {0}", Label(s)),
            Tip = T("The command stays on {0} ('{1}'); on the other buttons these aircraft get it switched off (a tick brings it back). Ctrl+Z undoes it.", s.Button, s.Relation),
            KeepCommand = new AsyncRelayCommand(() => KeepDuplicatesInAsync(keys, s.Relation))
        }).ToList();
        CheckFix ignore = new()
        {
            Text = T("Ignore"),
            Tip = T("The binds stay as they are and this warning is hidden. It comes back when the command lands on one more button. Ctrl+Z undoes it."),
            Command = new AsyncRelayCommand(() => IgnoreDuplicatesAsync(keys))
        };
        CheckFix switchOff = new()
        {
            Text = sides.Count > 2 ? T("Switch it off on all {0} buttons", sides.Count) : T("Switch it off on both buttons"),
            Tip = T("None of these relations keeps it for these aircraft (a tick brings it back). Ctrl+Z undoes it."),
            Command = new AsyncRelayCommand(() => SwitchOffDuplicatesAsync(keys)),
            IsRecommended = suggestOff
        };
        DuplicateRelationChoice? recommendedChoice = choices.FirstOrDefault(c => c.IsSuggested);
        CheckFix? recommended = recommendedChoice != null
            ? new CheckFix { Text = recommendedChoice.KeepText, Tip = recommendedChoice.Tip, Command = recommendedChoice.KeepCommand, IsRecommended = true }
            : suggestOff ? switchOff : null;
        if (joinInto.Length > 0)
        {
            recommended = new CheckFix
            {
                Text = T("Make them one relation"),
                Tip = T("'{0}' gets every input of these relations, each with its modifiers; the other relations go. The buttons do the same in the game as before. Ctrl+Z undoes it.", joinInto),
                Command = new AsyncRelayCommand(() => JoinInputsAsync(joinInto)),
                IsRecommended = true
            };
            recommendedChoice = null;
        }
        List<CheckFix> fixes = choices.Where(c => !ReferenceEquals(c, recommendedChoice)).Select(c => new CheckFix { Text = c.KeepText, Tip = c.Tip, Command = c.KeepCommand }).ToList();
        fixes.Add(ignore);
        List<CheckFix> more = [];
        // "Replace 'X' on <button> with...": one of the buttons should have another command (the [Dec] that should be
        // [Inc]); with several commands on the card these go under More.
        foreach ((string Relation, string Button, bool Bound) side in sides)
        {
            foreach ((string Id, string Title, List<string> Planes, List<string> Keys, bool Unknown) action in actions.Take(3))
                (actions.Count == 1 ? fixes : more).Add(ReplaceFix(side.Relation, Label(side), game, action.Id, action.Title, action.Planes));
        }
        if (!suggestOff)
            more.Add(switchOff);
        AddUnknownFixes(more, game, actions.Where(a => a.Unknown).Select(a => (a.Title, a.Keys)).ToList(), sides.Select(s => s.Relation).FirstOrDefault() ?? string.Empty);

        List<string> details = [];
        if (suggestion.Length > 0)
            details.Add(suggestion);
        details.AddRange(reasons.Take(4));
        string caused = CausedWords(ReadJsonString(g, "CausedBy"), ReadJsonString(g, "CausedSummary"), ReadJsonString(g, "CausedAt"));
        return new CheckIssueCard
        {
            Kind = "duplicates",
            Severity = "warning",
            Title = title,
            ButtonsLine = buttons,
            Sentence = sentence,
            Rows = rows,
            RowsHeaderLeft = T("Aircraft"),
            RowsHeaderRight = T("Command"),
            CausedText = caused,
            Recommended = recommended,
            Fixes = fixes,
            MoreFixes = more,
            OpenButtons = sides.Select(s => OpenFix(s.Relation, s.Button, game, ids, allPlanes)).ToList(),
            DetailLines = details,
            TechnicalLine = UnknownTechnicalLine(game, actions.Where(a => a.Unknown).Select(a => (a.Id, a.Title, a.Planes)).ToList(), relationNames),
            SuggestionText = suggestion,
            ReasonText = string.Join(" ", reasons.Take(3)),
            Confidence = confidence,
            IsNew = keys.Any(newKeys.Contains) || shownAgain.Length > 0,
            ShownAgainText = shownAgain,
            Game = game,
            RelationsSort = string.Join(" / ", relationNames),
            AircraftSort = string.Join(", ", allPlanes),
            RelationGroup = relationNames.FirstOrDefault() ?? string.Empty,
            AircraftGroup = FirstPlaneWords(game, allPlanes),
            SearchText = string.Join("\n", new[] { title, buttons, sentence, caused, string.Join(" ", rows.Select(r => r.Left + " " + r.Right)), string.Join(" ", allPlanes), string.Join(" ", relationNames) }),
            Keys = keys,
            Relations = relationNames,
            Suggested = suggestedRelation,
            SuggestOff = suggestOff,
            Choices = choices,
            IgnoreCommand = ignore.Command,
            SwitchOffAllCommand = switchOff.Command
        };
    }

    // An unknown command: "Remove the unknown command" takes it out of every relation (one undo step), "Find similar"
    // opens the relation with the stored name in the action search.
    private void AddUnknownFixes(List<CheckFix> more, string game, List<(string Title, List<string> Keys)> unknown, string relation)
    {
        if (unknown.Count == 0)
            return;
        List<string> keys = unknown.SelectMany(u => u.Keys).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        more.Add(new CheckFix
        {
            Text = unknown.Count == 1 ? T("Remove the unknown command") : T("Remove the {0} unknown commands", unknown.Count),
            Tip = T("The game's current list has no such command for these aircraft any more. JoyPro takes it out of every relation (asks first). Ctrl+Z undoes it."),
            Command = new AsyncRelayCommand(() => RemoveUnknownActionsAsync(keys, unknown.Select(u => u.Title).Where(t => t.Length > 0).Distinct().ToList())),
            IsDelete = true
        });
        string name = unknown.Select(u => u.Title).FirstOrDefault(t => t.Length > 0) ?? string.Empty;
        if (name.Length > 0 && relation.Length > 0)
        {
            more.Add(new CheckFix
            {
                Text = T("Find similar to '{0}'", name),
                Tip = T("Opens the relation and searches the game's list for commands like it."),
                Command = new AsyncRelayCommand(() => FindSimilarActionAsync(relation, name))
            });
        }
    }

    // "Where it came from" of unknown commands, for the details: "'Old name' (DCS · F-14BU · 'Radar Lock', game id d3097...)".
    private string UnknownTechnicalLine(string game, List<(string Id, string Title, List<string> Planes)> unknown, IReadOnlyList<string> relations)
    {
        if (unknown.Count == 0)
            return string.Empty;
        return T("Unknown commands (not in the game's current list): {0}", string.Join("; ", unknown.Select(u =>
            T("{0} in {1} · {2} · {3}, game id {4}", u.Title.Length > 0 ? "'" + u.Title + "'" : T("no name"), DisplayText.Game(game), PlanesWords(game, u.Planes),
                string.Join(", ", relations.Select(r => "'" + r + "'")), u.Id))));
    }

    // ---------------------------------------------------------------------------------------------------------
    // One button does two things / one button runs two commands (engine relations conflicts)
    // ---------------------------------------------------------------------------------------------------------

    private async Task LoadConflictIssuesAsync()
    {
        EngineCommandResult? result = await RunEngineAsync(["relations", "conflicts", "--include-kept"], includeProfile: true, mutatesProfile: false,
            busyLabel: N("Looking at buttons that do two things..."), forceText: false, background: true);
        string output = result == null || result.ExitCode != 0 ? string.Empty : result.StandardOutput;
        string sort = CheckSortRule;
        // The cards name an input that lost its modifier: that needs the binds (not read yet when the Check runs first).
        if (allBinds.Count == 0 && output.Contains("\"Sides\"", StringComparison.Ordinal))
            await RefreshBindsAsync();
        bareInputs = FindBareInputs();
        ConflictData data = await Task.Run(() => ParseConflicts(output));
        ApplyConflictData(data, sort);
    }

    public void ApplyConflicts(string output)
    {
        bareInputs = FindBareInputs();
        ApplyConflictData(ParseConflicts(output), CheckSortRule);
    }

    // An input that works without a modifier another input of its relation has (the usual reason why a button that "has a
    // modifier" still does two things). Number as the engine counts: 1 = the main input.
    private sealed record BareInput(string Relation, int Number, string Device, string Input, IReadOnlyList<string> Modifiers, IReadOnlyList<string> Missing);

    // Taken on the UI thread; the cards are built on another one.
    private List<BareInput> bareInputs = [];

    private List<BareInput> FindBareInputs()
    {
        List<BareInput> found = [];
        foreach (BindListItem bind in allBinds.Where(b => b.HasExtraBinds))
        {
            List<BindListItem> inputs = bind.AllInputs().Where(i => i.HasBind).ToList();
            foreach (BindListItem input in inputs)
            {
                // The first other input (the main one first) with a modifier this one has not.
                List<string>? missing = inputs.Select(o => o.ModifierList.Except(input.ModifierList, StringComparer.OrdinalIgnoreCase).ToList()).FirstOrDefault(m => m.Count > 0);
                if (missing != null)
                    found.Add(new BareInput(bind.RelationName, input.InputNumber, input.Device.Trim(), input.Input.Trim(), input.ModifierList, missing));
            }
        }
        return found;
    }

    private BareInput? BareInputOn(string relation, string device, string input, IReadOnlyList<string> modifiers) =>
        bareInputs.FirstOrDefault(e => string.Equals(e.Relation, relation, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(e.Device, device.Trim(), StringComparison.OrdinalIgnoreCase) && string.Equals(e.Input, input.Trim(), StringComparison.OrdinalIgnoreCase) &&
            new HashSet<string>(e.Modifiers, StringComparer.OrdinalIgnoreCase).SetEquals(modifiers));

    private async Task GiveMissingModifiersAsync(BareInput input)
    {
        List<string> args = ["binds", "modifier", "add", input.Relation, .. BuildModifierAddArguments(input.Missing),
            "--bind", input.Number.ToString(System.Globalization.CultureInfo.InvariantCulture)];
        EngineCommandResult? result = await RunEngineAsync(args, includeProfile: true, mutatesProfile: true, busyLabel: N("Adding modifier..."));
        if (result?.ExitCode != 0)
            return;
        await RefreshBindsAndModifiersAfterChangeAsync();
        await AfterDuplicatesChangedAsync();
        StatusText = T("This button runs '{0}' only with {1} held now. Ctrl+Z undoes it.", input.Relation, string.Join(" + ", input.Missing));
    }

    // Relations that do exactly the same on different inputs become one relation with all the inputs.
    internal async Task JoinInputsAsync(string relation)
    {
        EngineCommandResult? result = await RunEngineAsync(["relations", "join-inputs", "--relation", relation, "--apply"],
            includeProfile: true, mutatesProfile: true, busyLabel: N("Making one relation..."), forceText: false);
        if (result == null || result.ExitCode != 0)
            return;
        await RefreshBindsAndModifiersAfterChangeAsync();
        await AfterDuplicatesChangedAsync();
        StatusText = T("'{0}' has all the inputs now, each with its modifiers. Ctrl+Z undoes it.", relation);
    }

    private sealed class ConflictData
    {
        public List<CheckIssueCard> Inputs { get; } = [];
        public List<CheckIssueCard> Actions { get; } = [];
        public HashSet<string> Messages { get; } = new(StringComparer.Ordinal);
        public List<CheckIssueCard> Reserved { get; } = [];
        public HashSet<string> ReservedMessages { get; } = new(StringComparer.Ordinal);
        // The ignored ones, for the list "Ignored warnings".
        public List<CheckIssueCard> Ignored { get; } = [];
    }

    private void ApplyConflictData(ConflictData data, string sort)
    {
        inputConflictCards.Clear();
        inputConflictCards.AddRange(data.Inputs);
        actionConflictCards.Clear();
        actionConflictCards.AddRange(data.Actions);
        ignoredConflictCards.Clear();
        ignoredConflictCards.AddRange(data.Ignored);
        conflictMessages.Clear();
        conflictMessages.UnionWith(data.Messages);
        reservedUseCards.Clear();
        reservedUseCards.AddRange(data.Reserved);
        reservedMessages.Clear();
        reservedMessages.UnionWith(data.ReservedMessages);
        checkPresortedCards["reserved-inputs"] = (sort, SortCheckCards(reservedUseCards, sort));
        checkPresortedCards["input-conflicts"] = (sort, SortCheckCards(inputConflictCards, sort));
        checkPresortedCards["action-conflicts"] = (sort, SortCheckCards(actionConflictCards, sort));
        checkDataVersion++;
        BuildCheckSections();
    }

    private sealed class ConflictSide
    {
        public string Relation = string.Empty;
        public List<(string Id, string Title, bool Unknown)> Actions = [];
    }

    // Reads the answer; one card per input (with its modifiers) and set of relations, the aircraft in its table. The
    // ignored ones (Kept) are cards of their own for the list "Ignored warnings".
    private ConflictData ParseConflicts(string output)
    {
        ConflictData data = new();
        if (string.IsNullOrWhiteSpace(output))
            return data;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(ExtractJsonPayload(output));
            JsonElement root = doc.RootElement;
            ReadPlaneNameList(root, "PlaneNames", "DCS");
            List<InputConflictItem> found = [];
            if (root.TryGetProperty("InputConflicts", out JsonElement list) && list.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement c in list.EnumerateArray())
                {
                    bool kept = ReadJsonBool(c, "Kept");
                    if (!kept)
                        data.Messages.Add(ReadJsonString(c, "Message"));
                    List<ConflictSide> sides = [];
                    if (c.TryGetProperty("Sides", out JsonElement ss) && ss.ValueKind == JsonValueKind.Array)
                        foreach (JsonElement s in ss.EnumerateArray())
                            sides.Add(new ConflictSide { Relation = ReadJsonString(s, "Relation"), Actions = ReadConflictActions(s) });
                    found.Add(new InputConflictItem(ReadJsonString(c, "Key"), ReadJsonString(c, "Game"), ReadJsonString(c, "Plane"), ReadJsonString(c, "Device"), ReadJsonString(c, "Input"),
                        ReadStringArray(c, "Modifiers"), sides, kept, ReadJsonBool(c, "ShownAgain"), ReadStringArray(c, "NowAlsoIn")));
                }
            }
            foreach (var group in found.GroupBy(f => f.Game + "|" + f.Device + "|" + f.Input + "|" + string.Join("+", f.Modifiers) + "|" + string.Join("\t", f.Sides.Select(s => s.Relation)) + "|" + f.Kept, StringComparer.OrdinalIgnoreCase))
            {
                CheckIssueCard card = BuildInputConflictCard(group.ToList());
                (group.First().Kept ? data.Ignored : data.Inputs).Add(card);
            }
            List<ActionConflictItem> twice = [];
            if (root.TryGetProperty("ActionConflicts", out JsonElement alist) && alist.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement c in alist.EnumerateArray())
                {
                    bool kept = ReadJsonBool(c, "Kept");
                    if (!kept)
                        data.Messages.Add(ReadJsonString(c, "Message"));
                    twice.Add(new ActionConflictItem(ReadJsonString(c, "Key"), ReadJsonString(c, "Game"), ReadJsonString(c, "Plane"), ReadJsonString(c, "Relation"), ReadJsonString(c, "Device"),
                        ReadJsonString(c, "Input"), ReadStringArray(c, "Modifiers"), ReadConflictActions(c), kept, ReadJsonBool(c, "ShownAgain"), ReadStringArray(c, "NowAlsoIn")));
                }
            }
            foreach (var group in twice.GroupBy(t => t.Relation + "|" + string.Join("\t", t.Actions.Select(a => a.Id).OrderBy(i => i, StringComparer.OrdinalIgnoreCase)) + "|" + t.Kept, StringComparer.OrdinalIgnoreCase))
            {
                CheckIssueCard card = BuildActionConflictCard(group.ToList());
                (group.First().Kept ? data.Ignored : data.Actions).Add(card);
            }
            if (root.TryGetProperty("ReservedInputs", out JsonElement reserved) && reserved.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement use in reserved.EnumerateArray())
                {
                    bool kept = ReadJsonBool(use, "Kept");
                    if (!kept)
                        data.ReservedMessages.Add(ReadJsonString(use, "Message"));
                    (kept ? data.Ignored : data.Reserved).Add(BuildReservedUseCard(use, kept));
                }
            }
        }
        catch (JsonException)
        {
        }
        return data;
    }

    // One input of an aircraft bound in several relations (engine relations conflicts' InputConflicts).
    private sealed record InputConflictItem(string Key, string Game, string Plane, string Device, string Input, List<string> Modifiers, List<ConflictSide> Sides,
        bool Kept, bool ShownAgain, List<string> NowAlsoIn);

    // One relation with several actions of an aircraft (engine relations conflicts' ActionConflicts).
    private sealed record ActionConflictItem(string Key, string Game, string Plane, string Relation, string Device, string Input, List<string> Modifiers,
        List<(string Id, string Title, bool Unknown)> Actions, bool Kept, bool ShownAgain, List<string> NowAlsoIn);

    private static List<(string Id, string Title, bool Unknown)> ReadConflictActions(JsonElement item)
    {
        List<(string Id, string Title, bool Unknown)> list = [];
        if (item.TryGetProperty("Actions", out JsonElement acts) && acts.ValueKind == JsonValueKind.Array)
            foreach (JsonElement a in acts.EnumerateArray())
                list.Add((ReadJsonString(a, "Id"), DisplayText.ActionTitle(ReadJsonString(a, "Title")), ReadJsonBool(a, "Unknown")));
        return list;
    }

    private static string CommandsWords(IReadOnlyList<(string Id, string Title, bool Unknown)> actions) =>
        CheckIssueText.Join(NumberedCommands(actions), T("and"));

    // Each action in words; two different commands with the same title are told apart ("'Pitch axis' (1)", "(2)").
    private static List<string> NumberedCommands(IReadOnlyList<(string Id, string Title, bool Unknown)> actions)
    {
        List<string> words = actions.Select(a => CommandWords(a.Title, a.Unknown)).ToList();
        foreach (IGrouping<string, int> same in Enumerable.Range(0, words.Count).GroupBy(i => words[i], StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).ToList())
        {
            int n = 1;
            foreach (int i in same)
                words[i] = T("{0} ({1})", words[i], n++);
        }
        return words;
    }

    private CheckIssueCard BuildInputConflictCard(List<InputConflictItem> group)
    {
        var first = group[0];
        string game = first.Game;
        string button = ButtonWords(first.Device, first.Input, first.Modifiers);
        List<string> relations = first.Sides.Select(s => s.Relation).ToList();
        List<string> keys = group.Select(g => g.Key).ToList();
        List<string> planes = group.Select(g => g.Plane).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        string title = relations.Count > 2 ? T("One button does {0} things", relations.Count) : T("One button does two things");
        string buttons = T("{0} in {1}", button, CheckIssueText.Join(relations.Select(r => "'" + r + "'").ToList(), T("and")));
        string sentence;
        if (group.Count == 1)
            sentence = T("In {0}, one press runs {1} at the same time.", PlanesWords(game, [first.Plane]),
                CheckIssueText.Join(first.Sides.Select(s => CommandsWords(s.Actions)).ToList(), T("and")));
        else
            sentence = T("In {0} aircraft one press runs {1} commands at the same time (list below).", planes.Count, relations.Count);
        List<CheckTableRow> rows = group.Select(g => new CheckTableRow
        {
            Left = PlanesWords(game, [g.Plane]),
            Right = string.Join("  +  ", g.Sides.Select(s => CommandsWords(s.Actions))),
            IsUnknown = g.Sides.Any(s => s.Actions.Any(a => a.Unknown))
        }).ToList();
        // Rows of the same commands in several aircraft are one row ("F-16C Block 50 and F/A-18C").
        rows = rows.GroupBy(r => r.Right).Select(r => new CheckTableRow
        {
            Left = r.Count() == 1 ? r.First().Left : PlanesWords(game, group.Where(g => string.Join("  +  ", g.Sides.Select(s => CommandsWords(s.Actions))) == r.Key).Select(g => g.Plane).ToList()),
            Right = r.Key,
            IsUnknown = r.First().IsUnknown
        }).ToList();
        if (first.Kept)
            return IgnoredCard("input-conflicts", "error", title, buttons, sentence, rows, T("Aircraft"), T("Commands on this button"), keys, game, relations, planes);
        // Ignored before; one more relation got this button since: what it runs now too.
        HashSet<string> joined = new(group.SelectMany(g => g.NowAlsoIn), StringComparer.OrdinalIgnoreCase);
        string shownAgain = group.Any(g => g.ShownAgain)
            ? ShownAgainWords(true, first.Sides.Where(s => joined.Contains(s.Relation)).Select(s => CommandsWords(s.Actions)).ToList())
            : string.Empty;
        // An input without the modifier of the relation's other input: give it that modifier, and the button does one thing again.
        BareInput? bare = relations.Select(r => BareInputOn(r, first.Device, first.Input, first.Modifiers)).FirstOrDefault(e => e != null);
        string missing = bare == null ? string.Empty : string.Join(" + ", bare.Missing);
        CheckFix? recommended = bare == null ? null : new CheckFix
        {
            Text = T("Run '{0}' only with {1} held", bare.Relation, missing),
            Tip = T("The other input of '{0}' needs {1} held, this one does not. It gets {1} too. Ctrl+Z undoes it.", bare.Relation, missing),
            Command = new AsyncRelayCommand(() => GiveMissingModifiersAsync(bare)),
            IsRecommended = true
        };
        if (bare != null)
            sentence += " " + T("The other input of '{0}' needs {1} held, this one does not.", bare.Relation, missing);
        List<CheckFix> fixes = relations.Select(r => new CheckFix
        {
            Text = T("Keep only '{0}' on this button", r),
            Tip = T("The other relations switch these aircraft off, so the button only runs '{0}'. Ctrl+Z undoes it.", r),
            Command = new AsyncRelayCommand(() => FixConflictsAsync(["--keep", r], keys, T("The button now runs only '{0}' for these aircraft. Ctrl+Z undoes it.", r)))
        }).ToList();
        fixes.Add(new CheckFix
        {
            Text = T("Ignore"),
            Tip = T("The binds stay as they are and this warning is hidden. It comes back when one more relation lands on this button. Ctrl+Z undoes it."),
            Command = new AsyncRelayCommand(() => FixConflictsAsync(["--ignore"], keys, IgnoredStatus()))
        });
        List<CheckFix> more = relations.Select(r => new CheckFix
        {
            Text = T("Move '{0}' to another button", r),
            Tip = T("Opens the move dialog: press the new button for these aircraft."),
            Command = new RelayCommand(() => OpenMoveForConflict(r, game, first.Sides.First(s => s.Relation == r).Actions.Select(a => (a.Id, a.Title)).ToList(), planes))
        }).ToList();
        more.Add(new CheckFix
        {
            Text = T("Switch off all of them for these aircraft"),
            Tip = T("None of these relations keeps an action for these aircraft on this button (a tick brings it back). Ctrl+Z undoes it."),
            Command = new AsyncRelayCommand(() => FixConflictsAsync(["--off"], keys, T("Switched off for these aircraft. Ctrl+Z undoes it.")))
        });
        List<(string Title, List<string> Keys)> unknown = group.SelectMany(g => g.Sides.SelectMany(s => s.Actions.Where(a => a.Unknown).Select(a => (a.Title, Key: game + "|" + a.Id + "|" + g.Plane))))
            .GroupBy(u => u.Title).Select(u => (u.Key, u.Select(x => x.Key).ToList())).ToList();
        AddUnknownFixes(more, game, unknown, relations.FirstOrDefault() ?? string.Empty);
        List<string> unknownIds = group.SelectMany(g => g.Sides.SelectMany(s => s.Actions.Where(a => a.Unknown))).Select(a => a.Id).Distinct().ToList();
        return new CheckIssueCard
        {
            Kind = "input-conflicts",
            Severity = "error",
            Title = title,
            ButtonsLine = buttons,
            Sentence = sentence,
            Rows = rows,
            RowsHeaderLeft = T("Aircraft"),
            RowsHeaderRight = T("Commands on this button"),
            Recommended = recommended,
            Fixes = fixes,
            MoreFixes = more,
            OpenButtons = first.Sides.Select(s => OpenFix(s.Relation, button, game, s.Actions.Select(a => a.Id).ToList(), planes)).ToList(),
            DetailLines = [T("In the game every press of this button runs each of these commands. Keep one, move one to another button, or ignore the warning if you want it like that.")],
            TechnicalLine = unknownIds.Count == 0 ? string.Empty
                : UnknownTechnicalLine(game, group.SelectMany(g => g.Sides.SelectMany(s => s.Actions.Where(a => a.Unknown).Select(a => (a.Id, a.Title, Plane: g.Plane))))
                    .GroupBy(a => a.Id).Select(a => (a.Key, a.First().Title, a.Select(x => x.Plane).Distinct().ToList())).ToList(), relations),
            IsNew = shownAgain.Length > 0,
            ShownAgainText = shownAgain,
            Game = game,
            GroupLabel = DisplayText.ShortDevice(first.Device),
            RelationsSort = string.Join(" / ", relations),
            AircraftSort = string.Join(", ", planes),
            RelationGroup = relations.FirstOrDefault() ?? string.Empty,
            AircraftGroup = FirstPlaneWords(game, planes),
            SearchText = string.Join("\n", new[] { title, buttons, sentence, string.Join(" ", rows.Select(r => r.Left + " " + r.Right)), string.Join(" ", planes), string.Join(" ", relations) }),
            Keys = keys,
            Relations = relations
        };
    }

    private CheckIssueCard BuildActionConflictCard(List<ActionConflictItem> group)
    {
        var first = group[0];
        string relation = first.Relation;
        string button = ButtonWords(first.Device, first.Input, first.Modifiers);
        List<string> keys = group.Select(g => g.Key).ToList();
        List<string> games = group.Select(g => g.Game).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        List<string> planes = group.Select(g => g.Plane).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        string Where(IEnumerable<(string Game, string Plane)> items) => CheckIssueText.Join(items.GroupBy(i => i.Game, StringComparer.OrdinalIgnoreCase)
            .Select(i => PlanesWords(i.Key, i.Select(x => x.Plane).ToList())).ToList(), T("and"));
        string title = first.Actions.Count > 2 ? T("One button runs {0} commands", first.Actions.Count) : T("One button runs two commands");
        string buttons = SideWords(button, relation);
        string sentence = T("In {0}, '{1}' runs {2} on the same button.", Where(group.Select(g => (g.Game, g.Plane))), relation, CommandsWords(first.Actions));
        List<CheckTableRow> rows = group.GroupBy(g => g.Game, StringComparer.OrdinalIgnoreCase)
            .Select(g => new CheckTableRow { Left = PlanesWords(g.Key, g.Select(x => x.Plane).ToList()), Right = string.Join("  +  ", NumberedCommands(g.First().Actions)), IsUnknown = g.First().Actions.Any(a => a.Unknown) })
            .ToList();
        List<string> named = NumberedCommands(first.Actions);
        if (first.Kept)
            return IgnoredCard("action-conflicts", "error", title, buttons, sentence, rows,
                games.Count > 1 || !games[0].Equals("DCS", StringComparison.OrdinalIgnoreCase) ? T("Game") : T("Aircraft"), T("Commands on this button"), keys, first.Game, [relation], planes);
        // Ignored before; one more command joined the relation since.
        HashSet<string> joined = new(group.SelectMany(g => g.NowAlsoIn), StringComparer.OrdinalIgnoreCase);
        string shownAgain = group.Any(g => g.ShownAgain)
            ? ShownAgainWords(true, first.Actions.Select((a, i) => (a.Id, Name: named[i])).Where(a => joined.Contains(a.Id)).Select(a => a.Name).ToList())
            : string.Empty;
        List<CheckFix> fixes = first.Actions.Select((a, i) => new CheckFix
        {
            Text = T("Keep only {0}", named[i]),
            Tip = T("The other commands of '{0}' are switched off for these aircraft (a tick brings them back). Ctrl+Z undoes it.", relation),
            Command = new AsyncRelayCommand(() => FixConflictsAsync(["--keep-action", a.Id], keys, T("'{0}' now runs one command for these aircraft. Ctrl+Z undoes it.", relation)))
        }).ToList();
        fixes.Add(new CheckFix
        {
            Text = T("Ignore"),
            Tip = T("The commands stay as they are and this warning is hidden. It comes back when one more command joins this button. Ctrl+Z undoes it."),
            Command = new AsyncRelayCommand(() => FixConflictsAsync(["--ignore"], keys, IgnoredStatus()))
        });
        List<CheckFix> more =
        [
            new CheckFix
            {
                Text = T("Move one to another button"),
                Tip = T("Opens the move dialog: pick the command and press the new button."),
                Command = new RelayCommand(() => OpenMoveForConflict(relation, first.Game, first.Actions.Select(a => (a.Id, a.Title)).ToList(), planes))
            },
            new CheckFix
            {
                Text = T("Switch all of them off for these aircraft"),
                Tip = T("'{0}' keeps none of these commands for these aircraft (a tick brings them back). Ctrl+Z undoes it.", relation),
                Command = new AsyncRelayCommand(() => FixConflictsAsync(["--off"], keys, T("Switched off for these aircraft. Ctrl+Z undoes it.")))
            }
        ];
        AddUnknownFixes(more, first.Game, group.SelectMany(g => g.Actions.Where(a => a.Unknown).Select(a => (a.Title, Key: g.Game + "|" + a.Id + "|" + g.Plane)))
            .GroupBy(u => u.Title).Select(u => (u.Key, u.Select(x => x.Key).ToList())).ToList(), relation);
        return new CheckIssueCard
        {
            Kind = "action-conflicts",
            Severity = "error",
            Title = title,
            ButtonsLine = buttons,
            Sentence = sentence,
            Rows = rows,
            RowsHeaderLeft = games.Count > 1 || !games[0].Equals("DCS", StringComparison.OrdinalIgnoreCase) ? T("Game") : T("Aircraft"),
            RowsHeaderRight = T("Commands on this button"),
            Fixes = fixes,
            MoreFixes = more,
            OpenButtons = [OpenFix(relation, button, first.Game, first.Actions.Select(a => a.Id).ToList(), planes)],
            DetailLines = [T("One relation is one function on one button. When it has two commands for the same aircraft, the game runs both on every press.")],
            IsNew = shownAgain.Length > 0,
            ShownAgainText = shownAgain,
            Game = first.Game,
            GroupLabel = DisplayText.ShortDevice(first.Device),
            RelationsSort = relation,
            AircraftSort = string.Join(", ", planes),
            RelationGroup = relation,
            AircraftGroup = FirstPlaneWords(first.Game, planes),
            SearchText = string.Join("\n", new[] { title, buttons, sentence, string.Join(" ", rows.Select(r => r.Left + " " + r.Right)), string.Join(" ", planes) }),
            Keys = keys,
            Relations = [relation]
        };
    }

    // A bind or a modifier on an input another program listens to: both react to every press.
    private CheckIssueCard BuildReservedUseCard(JsonElement use, bool kept)
    {
        string device = ReadJsonString(use, "Device"), input = ReadJsonString(use, "Input");
        ReservedInput item = new(device, input, ReadJsonString(use, "Program"));
        string program = item.ProgramInText;
        List<string> relations = ReadStringArray(use, "Relations"), modifiers = ReadStringArray(use, "Modifiers");
        bool axis = ReadJsonBool(use, "IsAxis");
        // The profile's own binds of that program on the button: while they are there, removing the reservation does nothing.
        List<string> owners = ReadStringArray(use, "Owners");
        List<string> keys = [ReadJsonString(use, "Key")];
        string button = ButtonWords(device, input, null);
        string ModifierWords(string name) => T("the modifier '{0}'", name);
        // JoyPro's own virtual joystick writes this vJoy input too; FoundOnly: not on the list, found in the program's own file.
        List<string> virtualUsers = ReadStringArray(use, "Virtual").Select(EngineText.Tr).ToList();
        bool found = ReadJsonBool(use, "FoundOnly");
        List<string> who = relations.Select(r => "'" + r + "'").Concat(modifiers.Select(ModifierWords)).Concat(virtualUsers).ToList();
        string users = CheckIssueText.Join(who, T("and"));
        string title = found ? T("Used by {0}", program) : T("Reserved for {0}", program);
        string buttons = T("{0} in {1}", button, users);
        string sentence = found
            ? T("{0} is used by {1} and by {2}: every press does all of it.", button, program, users)
            : who.Count == 1
            ? T("{0} is reserved for {1}, but {2} uses it: every press does both.", button, program, users)
            : T("{0} is reserved for {1}, but {2} use it: every press does all of it.", button, program, users);
        if (kept)
            return IgnoredCard("reserved-inputs", "warning", title, buttons, sentence, [], string.Empty, string.Empty, keys, string.Empty, relations, []);
        const string modifierPrefix = "modifier ";
        string shownAgain = ReadJsonBool(use, "ShownAgain")
            ? ShownAgainWords(true, ReadStringArray(use, "NowAlsoIn").Select(n => n.StartsWith(modifierPrefix, StringComparison.Ordinal) ? ModifierWords(n[modifierPrefix.Length..]) : "'" + n + "'").ToList())
            : string.Empty;
        List<CheckFix> fixes = axis ? [] : relations.Select(r => new CheckFix
        {
            Text = T("Move '{0}' to another button", r),
            Tip = T("Opens the move dialog: press the new button."),
            Command = new AsyncRelayCommand(() => OpenMoveForRelationAsync(r))
        }).ToList();
        if (virtualUsers.Count > 0)
        {
            fixes.Add(new CheckFix
            {
                Text = T("Open the Virtual Joystick page"),
                Tip = T("Give this input of the virtual joystick another place there, or another button in the other program."),
                Command = GoVirtualJoystickCommand
            });
        }
        foreach (string owner in owners)
        {
            fixes.Add(new CheckFix
            {
                Text = T("Open the {0} bind", program),
                Tip = T("'{0}' puts {1} on this button. Give it another button there and this one is free again.", owner, program),
                Command = new AsyncRelayCommand(() => OpenCheckRelationAsync(owner, item.Program, [], []))
            });
        }
        fixes.Add(new CheckFix
        {
            Text = T("Ignore"),
            Tip = T("The binds stay as they are and this warning is hidden. It comes back when something else lands on this button. Ctrl+Z undoes it."),
            Command = new AsyncRelayCommand(() => FixConflictsAsync(["--ignore"], keys, IgnoredStatus()))
        });
        return new CheckIssueCard
        {
            Kind = "reserved-inputs",
            Severity = "warning",
            Title = title,
            ButtonsLine = buttons,
            Sentence = sentence,
            Fixes = fixes,
            MoreFixes = found || owners.Count > 0 ? [] :
            [
                new CheckFix
                {
                    Text = T("Remove the reservation"),
                    Tip = T("{0} does not use this button any more: JoyPro may use it again.", program),
                    Command = new AsyncRelayCommand(async () =>
                    {
                        if (ReservedFor(device, input) is { } own)
                            await RemoveReservedAsync(own);
                    }),
                    IsDelete = true
                }
            ],
            OpenButtons = relations.Select(r => OpenFix(r, button, string.Empty, [], [])).ToList(),
            IsNew = shownAgain.Length > 0,
            ShownAgainText = shownAgain,
            GroupLabel = DisplayText.ShortDevice(device),
            RelationsSort = string.Join(" / ", relations.Concat(modifiers).Concat(virtualUsers)),
            RelationGroup = relations.FirstOrDefault() ?? string.Empty,
            SearchText = string.Join("\n", new[] { title, buttons, sentence }),
            Keys = keys,
            Relations = relations
        };
    }

    private void OpenMoveForConflict(string relation, string game, List<(string Id, string Title)> actions, List<string> planes)
    {
        string where = game.Equals("DCS", StringComparison.OrdinalIgnoreCase) ? PlanesWords(game, planes) : string.Empty;
        OpenMoveAction(relation, actions.Select(a => new MoveActionChoice(a.Title.Length > 0 ? a.Title : T("a command without a name"), game,
            BuildNodeSpec(game, a.Id, game.Equals("DCS", StringComparison.OrdinalIgnoreCase) ? string.Join(",", planes) : string.Empty), where)).ToList());
    }

    internal async Task FixConflictsAsync(IReadOnlyList<string> fix, IReadOnlyList<string> keys, string done)
    {
        List<string> args = ["relations", "conflicts", .. fix, "--keys", KeysArg(keys)];
        EngineCommandResult? result = await RunEngineAsync(args, includeProfile: true, mutatesProfile: true, busyLabel: N("Fixing the button..."), forceText: false);
        if (result == null || result.ExitCode != 0)
            return;
        await AfterDuplicatesChangedAsync();
        StatusText = done;
    }

    internal async Task RemoveUnknownActionsAsync(IReadOnlyList<string> keys, IReadOnlyList<string> titles)
    {
        // Removing asks every time (docs/ui-close-vs-delete.md): the commands leave every relation.
        string named = string.Join(", ", titles.Take(5).Select(t => "'" + t + "'")) + (titles.Count > 5 ? ", ..." : string.Empty);
        string title = titles.Count == 0 ? T("Remove the unknown command?")
            : titles.Count == 1 ? T("Remove the unknown command {0}?", named)
            : T("Remove {0} unknown commands?", titles.Count);
        string message = titles.Count > 1
            ? T("The game's current list has none of these commands any more ({0}). JoyPro takes them out of every relation that holds them. Ctrl+Z undoes it.", named)
            : T("The game's current list has no such command any more. JoyPro takes it out of every relation that holds it. Ctrl+Z undoes it.");
        if (!await ConfirmDeleteAsync(title, message, "Remove"))
            return;
        EngineCommandResult? result = await RunEngineAsync(["relations", "conflicts", "--remove-actions", "--keys", KeysArg(keys)], includeProfile: true, mutatesProfile: true,
            busyLabel: N("Removing unknown commands..."), forceText: false);
        if (result == null || result.ExitCode != 0)
            return;
        await AfterDuplicatesChangedAsync();
        StatusText = T("Removed the unknown commands. Ctrl+Z undoes it.");
    }

    // "Find similar": the relation opens with the action search on the stored name.
    internal async Task FindSimilarActionAsync(string relation, string name)
    {
        await OpenCheckRelationAsync(relation, string.Empty, [], []);
        SetBuilderPanel(BuilderPanelKind.Add);
        BuilderSearchText = name;
    }

    // ---------------------------------------------------------------------------------------------------------
    // The check's other lines (errors, notes) in words
    // ---------------------------------------------------------------------------------------------------------

    private static readonly Regex ModifierErrorLine = new(
        @"^Modifier error, Modifier used on craft, which also uses modifier as a regular button\. Relation: (?<relation>.*) with Joystick: (?<device>.*) with Button: (?<button>.*) and Modifier: (?<modifier>.*)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex TwoActionsLine = new(@"^The game (?<game>\S+) has multiple active items for the plane (?<plane>.+) on the Relation (?<relation>.+)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // A plain card of a line no detailed card stands for: the known engine lines in words, the rest as they are.
    private CheckIssueCard PlainLineCard(ValidationIssueItem issue, InputConflict? conflict)
    {
        bool error = issue.Kind == "Error";
        string message = issue.Message ?? string.Empty;
        if (conflict != null)
        {
            string button = ButtonWords(conflict.Device, conflict.Input, conflict.Modifiers);
            string aircraft = PlanesWords(conflict.Game, [conflict.Plane]);
            string relations = CheckIssueText.Join(conflict.Relations.Select(r => "'" + r + "'").ToList(), T("and"));
            return new PlainCheckIssueCard
            {
                Kind = "errors",
                Severity = "error",
                Title = T("One button does two things"),
                ButtonsLine = T("{0} in {1}", button, relations),
                Sentence = T("In {0}, one press runs the commands of {1} at the same time.", aircraft, relations),
                Game = conflict.Game,
                GroupLabel = DisplayText.ShortDevice(conflict.Device),
                SearchText = button + "\n" + aircraft + "\n" + relations + "\n" + message,
                RelationsSort = string.Join(" / ", conflict.Relations),
                AircraftSort = conflict.Plane,
                RelationGroup = conflict.Relations.FirstOrDefault() ?? string.Empty,
                AircraftGroup = aircraft,
                Relations = conflict.Relations.ToList(),
                OpenButtons = conflict.Relations.Select(r => OpenFix(r, button, conflict.Game, [], [conflict.Plane])).ToList()
            };
        }
        Match modifier = ModifierErrorLine.Match(message);
        if (modifier.Success)
        {
            string relation = modifier.Groups["relation"].Value.Trim();
            string button = ButtonWords(modifier.Groups["device"].Value.Trim(), modifier.Groups["button"].Value.Trim(), null);
            string name = modifier.Groups["modifier"].Value.Trim();
            return new PlainCheckIssueCard
            {
                Kind = "errors",
                Severity = "error",
                Title = T("A modifier button is also a normal button"),
                ButtonsLine = SideWords(button, relation),
                Sentence = T("This button is the modifier '{0}' and also runs '{1}': every time you hold it as a modifier, the game runs '{1}' too.", name, relation),
                GroupLabel = DisplayText.ShortDevice(modifier.Groups["device"].Value),
                SearchText = button + "\n" + name + "\n" + relation + "\n" + message,
                RelationsSort = relation,
                AircraftSort = relation,
                RelationGroup = relation,
                Relations = [relation],
                Fixes = [new CheckFix { Text = T("Move '{0}' to another button", relation), Tip = T("Opens the move dialog: press the new button."), Command = new AsyncRelayCommand(() => OpenMoveForRelationAsync(relation)) }],
                OpenButtons = [OpenFix(relation, button, string.Empty, [], [])]
            };
        }
        Match two = TwoActionsLine.Match(message);
        if (two.Success)
        {
            string relation = two.Groups["relation"].Value.Trim();
            string game = two.Groups["game"].Value.Trim();
            string plane = two.Groups["plane"].Value.Trim();
            return new PlainCheckIssueCard
            {
                Kind = "errors",
                Severity = "error",
                Title = T("One button runs two commands"),
                ButtonsLine = "'" + relation + "'",
                Sentence = T("In {0}, '{1}' runs two commands on the same button.", PlanesWords(game, [plane]), relation),
                Game = game,
                SearchText = relation + "\n" + PlanesWords(game, [plane]) + "\n" + message,
                RelationsSort = relation,
                AircraftSort = plane,
                RelationGroup = relation,
                Relations = [relation],
                OpenButtons = [OpenFix(relation, T("its button"), game, [], [plane])]
            };
        }
        return new PlainCheckIssueCard
        {
            Kind = error ? "errors" : "notes",
            Severity = error ? "error" : "note",
            Title = error ? T("Problem in the profile") : T("Worth a look"),
            Sentence = Localization.Loc.Translate(message),
            SearchText = message,
            RelationsSort = message,
            AircraftSort = message,
            OpenButtons = []
        };
    }

    private async Task OpenMoveForRelationAsync(string relation)
    {
        List<MoveActionChoice> choices = await LoadMoveActionChoicesAsync(relation);
        if (choices.Count > 0)
            OpenMoveAction(relation, choices);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Opening a relation from a card: the causing actions and aircraft marked, Back returns to the card
    // ---------------------------------------------------------------------------------------------------------

    private (string Relation, string Game, HashSet<string> Ids, HashSet<string> Planes)? pendingCheckHighlight;

    internal async Task OpenCheckRelationAsync(string relation, string game, IReadOnlyCollection<string> ids, IReadOnlyCollection<string> planes)
    {
        RelationListItem? item = allRelations.FirstOrDefault(r => string.Equals(r.Name, relation, StringComparison.Ordinal)) ??
                                 allRelations.FirstOrDefault(r => string.Equals(r.Name, relation, StringComparison.OrdinalIgnoreCase));
        if (item == null)
        {
            StatusText = T("The relation '{0}' is not there any more.", relation);
            return;
        }
        // Back (header, Alt+Left, and "Back to the check" in the editor) returns to this Check list, scrolled to this card.
        RememberPlace();
        RememberCheckReturn(item.Name);
        pendingCheckHighlight = (item.Name, game, new HashSet<string>(ids, StringComparer.OrdinalIgnoreCase), new HashSet<string>(planes, StringComparer.OrdinalIgnoreCase));
        CurrentStage = UiStage.Relations;
        suppressRelationAutoLoad = true;
        try
        {
            SelectedRelation = item;
        }
        finally
        {
            suppressRelationAutoLoad = false;
        }
        await ShowRelationAsync(item.Name);
        ApplyCheckHighlight();
        StatusText = ids.Count > 0
            ? T("Opened '{0}': the commands of the check are marked. Back returns to the check.", item.Name)
            : T("Opened '{0}'. Back returns to the check.", item.Name);
    }

    // The relation's actions of the card get the mark (and the first one is scrolled into view); their aircraft open
    // with the card's aircraft marked. Called again when the aircraft of the actions arrive.
    internal void ApplyCheckHighlight()
    {
        if (pendingCheckHighlight is not { } mark)
            return;
        if (!string.Equals(SelectedRelation?.Name, mark.Relation, StringComparison.OrdinalIgnoreCase))
        {
            pendingCheckHighlight = null;
            return;
        }
        if (mark.Ids.Count == 0)
            return;
        RelationNodeItem? firstHit = null;
        foreach (RelationNodeItem node in RelationNodes)
        {
            bool hit = mark.Ids.Contains(node.Id) && (mark.Game.Length == 0 || string.Equals(node.Game, mark.Game, StringComparison.OrdinalIgnoreCase));
            node.IsSearchHit = hit;
            if (!hit)
                continue;
            firstHit ??= node;
            if (node.Aircraft != null)
            {
                bool any = false;
                foreach (AircraftChoiceItem plane in node.Aircraft.Items)
                {
                    plane.IsHighlighted = mark.Planes.Contains(plane.Plane);
                    any |= plane.IsHighlighted;
                }
                if (any)
                    node.Aircraft.IsExpanded = true;
            }
        }
        if (firstHit != null)
        {
            SelectedRelationNode = firstHit;
            RelationNodeScrollRequested?.Invoke(this, firstHit);
        }
    }
}
