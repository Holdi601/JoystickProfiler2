using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;

namespace JoyPro.Gui.Models;

// What the export does with a key the game uses for something else: "keep", "replace" or "move" (engine keys choose).
public sealed record GameKeyChoiceItem(string Id, string Title)
{
    public override string ToString() => Title;
}

// One key or mouse button of the profile the game uses for another function (Export page, "engine keys check"); the same
// question for several aircraft is one row.
public sealed partial class GameKeyRow : ObservableObject
{
    public IReadOnlyList<string> Keys { get; init; } = [];
    public string GameId { get; init; } = string.Empty;
    public string GameName { get; init; } = string.Empty;
    public string InputText { get; init; } = string.Empty;
    public string GameAction { get; init; } = string.Empty;
    public string Relation { get; init; } = string.Empty;
    public IReadOnlyList<string> Aircraft { get; init; } = [];
    public bool IsDefault { get; init; }
    // The user's answer ("" = none) and what the export does now.
    public string Answer { get; init; } = string.Empty;
    public string Effect { get; init; } = string.Empty;
    public string Problem { get; init; } = string.Empty;
    public bool IsIgnored { get; init; }
    public IReadOnlyList<GameKeyChoiceItem> Choices { get; init; } = [];

    // Set by the view model: the user picked another answer.
    public Action<GameKeyRow>? Chosen { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMoving))]
    private GameKeyChoiceItem? selectedChoice;

    // The new key of the game's function ("LAlt+G").
    [ObservableProperty]
    private string moveTo = string.Empty;

    public bool IsMoving => SelectedChoice?.Id == "move";
    public bool HasProblem => Problem.Length > 0;
    public string IgnoreText => IsIgnored ? T("Show again") : T("Ignore");

    public string Sentence => IsDefault
        ? T("{0} uses it for \"{1}\" (default). Your profile: \"{2}\".", GameName, GameAction, Relation)
        : T("{0} uses it for \"{1}\". Your profile: \"{2}\".", GameName, GameAction, Relation);

    public string AircraftText => Aircraft.Count == 0 ? string.Empty
        : string.Join(", ", Aircraft.Take(4)) + (Aircraft.Count > 4 ? " " + T("and {0} more", Aircraft.Count - 4) : string.Empty);

    public string EffectText => Effect switch
    {
        "replace" => Answer.Length > 0 ? T("Your profile gets the key.") : T("No choice yet: your profile gets the key."),
        "move" => T("Your profile gets the key, the game's function moves to {0}.", MoveTo),
        _ => Answer.Length > 0 ? T("The game keeps the key, your bind is not written.") : T("No choice yet: the game keeps the key, your bind is not written.")
    };

    partial void OnSelectedChoiceChanged(GameKeyChoiceItem? value)
    {
        // "Move" waits for its new key.
        if (value != null && value.Id != "move")
            Chosen?.Invoke(this);
    }
}
