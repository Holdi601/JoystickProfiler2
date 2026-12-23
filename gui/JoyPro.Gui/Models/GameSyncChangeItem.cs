using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using JoyPro.Gui.Localization;

namespace JoyPro.Gui.Models;

// One change a game made to its controls (engine sync diff): ticked to take it over, and the relation it belongs to,
// a new relation (with a name) or ignore. A moved bind (2.7.17) asks first whether the whole relation moves along or only
// this aircraft leaves it.
public sealed partial class GameSyncChangeItem : ObservableObject
{
    public const string NewRelationOption = "(new relation)";
    public const string IgnoreOption = "(ignore)";
    public const string TakeOverOption = "(take over)";

    public GameSyncChangeItem(string id, string kind, string description, IReadOnlyList<string> candidates, string suggested, string newRelationName,
        GameSyncMove? move = null)
    {
        Id = id;
        Kind = kind;
        Description = description;
        Move = kind == "moved" ? move : null;
        foreach (string candidate in candidates)
        {
            // A move: the relation that had the old input is the "whole relation" choice, not a target of "only".
            if (!string.IsNullOrWhiteSpace(candidate) && !Targets.Contains(candidate) &&
                !(Move != null && string.Equals(candidate, Move.Relation, System.StringComparison.OrdinalIgnoreCase)))
                Targets.Add(candidate);
        }
        // A game-wide setting goes into the profile's settings for the game (no relation); a removed bind can only leave a
        // relation it is in.
        if (kind == "changed-setting")
            Targets.Add(TakeOverOption);
        else if (kind != "removed")
            Targets.Add(NewRelationOption);
        Targets.Add(IgnoreOption);
        newRelationNameValue = newRelationName;
        // A move preselects the whole relation or only this aircraft (engine MoveScope); the list holds where "only" goes.
        string preselected = Move != null ? Move.OnlyTarget : suggested;
        moveWholeRelationValue = Move != null && (Move.Scope == "relation" || !Move.Scopes.Contains("only"));
        selectedTargetValue = kind == "changed-setting" ? (suggested == "ignore" ? IgnoreOption : TakeOverOption) : preselected switch
        {
            "new" => kind == "removed" ? IgnoreOption : NewRelationOption,
            "ignore" or "" => Move != null ? NewRelationOption : IgnoreOption,
            _ => Targets.Contains(preselected) ? preselected : Move != null ? NewRelationOption : IgnoreOption
        };
    }

    public string Id { get; }

    public string Kind { get; }

    public string Description { get; }

    // moved (2.7.17): the relation that had the old input, the choices and what each does.
    public GameSyncMove? Move { get; }

    public string KindLabel => Kind switch
    {
        "added" => Loc.T("New bind"),
        "removed" => Loc.T("Bind removed"),
        "moved" => Loc.T("Bind moved"),
        "changed-tuning" => Loc.T("Axis tuning changed"),
        "changed-modifiers" => Loc.T("Modifiers changed"),
        "changed-setting" => Loc.T("Game setting changed"),
        _ => Kind
    };

    // The relations that bind this input (or hold the action), then "new relation" and "ignore".
    public ObservableCollection<string> Targets { get; } = [];

    [ObservableProperty]
    private bool isSelected = true;

    private string selectedTargetValue;

    public string SelectedTarget
    {
        get => selectedTargetValue;
        set
        {
            if (SetProperty(ref selectedTargetValue, value ?? IgnoreOption))
                OnPropertyChanged(nameof(IsNewRelation));
        }
    }

    private string newRelationNameValue;

    public string NewRelationName
    {
        get => newRelationNameValue;
        set => SetProperty(ref newRelationNameValue, value ?? string.Empty);
    }

    public bool IsNewRelation => ShowTargets && SelectedTarget == NewRelationOption;

    public bool IsMove => Move != null;

    // Both choices (whole relation / only this aircraft); a relation nothing else uses has the one.
    public bool HasMoveChoice => Move != null && Move.Scopes.Contains("only");

    // A relation only this aircraft (game) uses: it simply moves, no question.
    public bool IsSingleMove => Move != null && !HasMoveChoice;

    private bool moveWholeRelationValue;

    // The whole relation moves to the new input (every aircraft and game of it); off: only this aircraft leaves it.
    public bool MoveWholeRelation
    {
        get => moveWholeRelationValue;
        set
        {
            if (!SetProperty(ref moveWholeRelationValue, value))
                return;
            OnPropertyChanged(nameof(MoveOnlyThis));
            OnPropertyChanged(nameof(ShowTargets));
            OnPropertyChanged(nameof(IsNewRelation));
        }
    }

    public bool MoveOnlyThis
    {
        get => !MoveWholeRelation;
        set => MoveWholeRelation = !value;
    }

    // The relation list: every line but a move of the whole relation.
    public bool ShowTargets => Move == null || !MoveWholeRelation;

    public string MoveWholeLabel => Move == null ? string.Empty : Loc.T("The whole relation '{0}'", Move.Relation);

    public string MoveOnlyLabel => Move == null ? string.Empty : Loc.T("Only {0}", Move.Place);

    public string MoveWholeHint
    {
        get
        {
            if (Move == null)
                return string.Empty;
            if (IsSingleMove)
                return Loc.T("Only {0} uses '{1}': the relation moves to {2}.", Move.Place, Move.Relation, Move.NewInput);
            return Move.Along.Count == 0
                ? Loc.T("'{0}' moves to {1} with everything in it.", Move.Relation, Move.NewInput)
                : Loc.T("'{0}' moves to {1} for all its aircraft and games: {2} move along.", Move.Relation, Move.NewInput, ShortList(Move.Along));
        }
    }

    public string MoveOnlyHint => Move == null
        ? string.Empty
        : Move.Along.Count == 0
            ? Loc.T("{0} leaves '{1}' and goes into the relation picked below.", Move.Place, Move.Relation)
            : Loc.T("{0} leaves '{1}' and goes into the relation picked below; {2} stay on {3}.", Move.Place, Move.Relation, ShortList(Move.Along), Move.OldInput);

    // Why only this aircraft is suggested: other aircraft of the relation stayed where they were in the game.
    public string MoveKeptText => Move == null || Move.Kept.Count == 0
        ? string.Empty
        : Loc.T("In the game, {0} did not move along.", ShortList(Move.Kept));

    // The new input is used by other relations in some aircraft of the relation: moving all of it would bind two
    // relations to the input there.
    public string MoveConflictText => Move == null || Move.Conflicts.Count == 0
        ? string.Empty
        : Loc.T("{0} is already used by {1}. Moving the whole relation would bind two relations to it there.", Move.NewInput,
            string.Join("; ", Move.Conflicts.Select(c => Loc.T("'{0}' in {1}", c.Relation, ShortList(c.Places)))));

    private static string ShortList(IReadOnlyList<string> items) => items.Count <= 6
        ? string.Join(", ", items)
        : Loc.T("{0} and {1} more", string.Join(", ", items.Take(5)), items.Count - 5);

    // engine sync apply: Target is a relation name, "new" (with Name), "relation" (a move of the whole relation) or
    // "ignore".
    public (string Target, string Name) Choice()
    {
        if (!IsSelected)
            return ("ignore", string.Empty);
        if (Move != null && MoveWholeRelation)
            return ("relation", string.Empty);
        if (SelectedTarget == IgnoreOption || string.IsNullOrWhiteSpace(SelectedTarget))
            return ("ignore", string.Empty);
        if (SelectedTarget == NewRelationOption)
            return ("new", NewRelationName.Trim());
        if (SelectedTarget == TakeOverOption)
            return ("apply", string.Empty);
        return (SelectedTarget, string.Empty);
    }
}

// What engine sync diff says about a moved bind (2.7.17). Place: the aircraft (DCS) or the game; inputs as shown.
public sealed record GameSyncMove(string Relation, string Place, string OldInput, string NewInput, IReadOnlyList<string> Scopes, string Scope,
    string OnlyTarget, IReadOnlyList<string> Along, IReadOnlyList<string> Kept, IReadOnlyList<GameSyncMoveConflict> Conflicts);

public sealed record GameSyncMoveConflict(string Relation, IReadOnlyList<string> Places);
