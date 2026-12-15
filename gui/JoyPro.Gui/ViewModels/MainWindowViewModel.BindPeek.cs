using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;

namespace JoyPro.Gui.ViewModels;

// The Binds page's peek at the selected row's relation (docs/relation-builder.md "Binds page: what the relation
// does"): its actions grouped by game, each with its title, axis / button and its aircraft (count, the names on a
// click), "Move..." and the bin "Remove", plus "Add action..." and "Open in Relations". Collapsible; open / closed is
// remembered (list-preferences.json "BindPeekOpen"). Adding and removing (GitHub #16, 2.7.11: without going to
// Relations) are the JoyPro 1 relation window's engine commands (MainWindowViewModel.RelationWindows.cs): the same
// action search, the same question before a remove, one step in the profile's history each (Ctrl+Z).
public sealed partial class MainWindowViewModel
{
    public ObservableCollection<BindPeekGroup> BindPeekGroups { get; } = [];

    private string bindPeekRelation = string.Empty;
    private int bindPeekVersion;

    public bool IsBindPeekOpen
    {
        get => ListPrefs.BindPeekOpen;
        set
        {
            if (ListPrefs.BindPeekOpen == value)
                return;
            ListPrefs.BindPeekOpen = value;
            SaveListPreferences();
            OnPropertyChanged();
            OnPropertyChanged(nameof(BindPeekToggleText));
            OnPropertyChanged(nameof(ShowBindPeekEmpty));
            OnPropertyChanged(nameof(ShowBindPeekAdd));
            if (value)
                _ = LoadBindPeekAsync(SelectedBind?.RelationName ?? string.Empty);
        }
    }

    public int BindPeekActionCount => BindPeekGroups.Sum(g => g.Actions.Count);

    public bool HasBindPeekActions => BindPeekActionCount > 0;

    // Open, read, and the relation has no actions.
    public bool ShowBindPeekEmpty => IsBindPeekOpen && bindPeekRelation.Length > 0 && !HasBindPeekActions;

    // "What 'Pitch' does: 3 actions in 2 games"
    public string BindPeekTitle => BindPeekActionCount == 1
        ? T("What it does: 1 action in 1 game")
        : BindPeekGroups.Count == 1
            ? T("What it does: {0} actions in 1 game", BindPeekActionCount)
            : T("What it does: {0} actions in {1} games", BindPeekActionCount, BindPeekGroups.Count);

    public string BindPeekToggleText => IsBindPeekOpen ? T("Hide") : T("Show");

    [RelayCommand]
    private void ToggleBindPeek() => IsBindPeekOpen = !IsBindPeekOpen;

    // The relation's actions (engine relations show), only while the peek is open.
    internal async Task LoadBindPeekAsync(string relation)
    {
        int version = ++bindPeekVersion;
        if (relation.Length == 0)
        {
            SetBindPeek(string.Empty, []);
            return;
        }
        if (!IsBindPeekOpen)
            return;
        EngineCommandResult? result = await RunEngineAsync(["relations", "show", relation], includeProfile: true, mutatesProfile: false,
            busyLabel: N("Loading relation details..."), forceText: true, background: true);
        if (version != bindPeekVersion || result == null || result.ExitCode != 0)
            return;
        bool axis = IsAxisRelation(relation);
        List<BindPeekAction> actions = [];
        Dictionary<string, string> storedTitles = ParseStoredNodeTitles(result.StandardOutput);
        // The other games' titles (an MSFS or War Thunder action the profile stored without a title showed its id):
        // "relations aircraft" names every node in its game, as the relation editor shows it.
        Dictionary<string, string> gameTitles = await LoadBindPeekGameTitlesAsync(relation, result.StandardOutput);
        if (version != bindPeekVersion)
            return;
        foreach (string raw in result.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            Match match = RelationNodeLine.Match(raw.TrimEnd());
            if (!match.Success)
                continue;
            string game = match.Groups["game"].Value.Trim();
            string id = match.Groups["id"].Value.Trim();
            string planesRaw = match.Groups["aircraft"].Value.Trim();
            List<string> planes = planesRaw.Equals("<none>", StringComparison.OrdinalIgnoreCase) ? []
                : planesRaw.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
            // One list per game (IL-2, Star Citizen ...): the game itself is no aircraft.
            if (planes.Count == 1 && string.Equals(planes[0], game, StringComparison.OrdinalIgnoreCase))
                planes.Clear();
            string firstPlane = planes.Count > 0 ? planes[0] : planesRaw.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Trim()).FirstOrDefault() ?? "Default";
            string title = ResolveNodeTitle(game, planes.Count > 0 ? planes[0] : "Default", id, StoredNodeTitle(storedTitles, id, firstPlane));
            if (string.Equals(title, id, StringComparison.OrdinalIgnoreCase) && gameTitles.TryGetValue(game + "|" + id, out string? gameTitle) && gameTitle.Length > 0)
                title = gameTitle;
            List<string> nodePlanes = planesRaw.Equals("<none>", StringComparison.OrdinalIgnoreCase) ? []
                : planesRaw.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
            actions.Add(new BindPeekAction(game, title.Length > 0 ? title : T("Command not in this aircraft's current list"), axis, planes, id, nodePlanes));
        }
        SetBindPeek(relation, actions);
    }

    // "game|id" -> the action's title in its game, for the relation's nodes of games other than DCS (only asked when
    // the relation has such a node).
    private async Task<Dictionary<string, string>> LoadBindPeekGameTitlesAsync(string relation, string showOutput)
    {
        Dictionary<string, string> titles = new(StringComparer.OrdinalIgnoreCase);
        bool otherGames = showOutput.Split('\n').Select(l => RelationNodeLine.Match(l.TrimEnd())).Any(m => m.Success && !m.Groups["game"].Value.Trim().Equals("DCS", StringComparison.OrdinalIgnoreCase));
        if (!otherGames)
            return titles;
        EngineCommandResult? result = await RunEngineAsync(["relations", "aircraft", relation], includeProfile: true, mutatesProfile: false,
            busyLabel: N("Loading relation details..."), forceText: false, background: true);
        if (result == null || result.ExitCode != 0)
            return titles;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(ExtractJsonPayload(result.StandardOutput));
            if (doc.RootElement.TryGetProperty("Nodes", out JsonElement nodes) && nodes.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement node in nodes.EnumerateArray())
                {
                    string title = ReadJsonString(node, "Title");
                    if (title.Length > 0)
                        titles[ReadJsonString(node, "Game") + "|" + ReadJsonString(node, "Id")] = title;
                }
            }
        }
        catch (JsonException)
        {
        }
        return titles;
    }

    private void SetBindPeek(string relation, List<BindPeekAction> actions)
    {
        bool otherRelation = !string.Equals(bindPeekRelation, relation, StringComparison.OrdinalIgnoreCase);
        bindPeekRelation = relation;
        if (otherRelation)
            OnBindPeekRelationChanged();
        BindPeekGroups.Clear();
        foreach (IGrouping<string, BindPeekAction> game in actions.GroupBy(a => a.Game, StringComparer.OrdinalIgnoreCase))
            BindPeekGroups.Add(new BindPeekGroup(game.Key, game.ToList()));
        ShowBindPeekPlanesFilterFirst();
        OnPropertyChanged(nameof(BindPeekActionCount));
        OnPropertyChanged(nameof(HasBindPeekActions));
        OnPropertyChanged(nameof(ShowBindPeekEmpty));
        OnPropertyChanged(nameof(BindPeekTitle));
    }

    // The Binds page's Games filter: each action names the filter's aircraft first (display only, 2.6.4 tester report).
    internal void ShowBindPeekPlanesFilterFirst()
    {
        foreach (BindPeekAction action in BindPeekGroups.SelectMany(g => g.Actions))
            action.ShowPlanes(BindFilter.FilteredFirst(action.Game, action.Planes));
    }

    // The peek reads the relation again after a change (an action added or removed here or in a relation window, an
    // undo): only while it shows.
    internal async Task ReloadBindPeekAsync()
    {
        if (SelectedBind is { } bind && IsBindPeekOpen && IsBindsStage)
            await LoadBindPeekAsync(bind.RelationName);
    }

    // ---- Add and remove an action right here ----

    public ObservableCollection<BuilderSearchResultItem> BindPeekSearchResults { get; } = [];

    // "Add action...": the action search of the relation's kind under the list (closed with Close).
    [ObservableProperty]
    private bool isBindPeekAddOpen;

    [ObservableProperty]
    private string bindPeekSearchText = string.Empty;

    [ObservableProperty]
    private bool isBindPeekSearching;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBindPeekAddStatus))]
    private string bindPeekAddStatus = string.Empty;

    public bool HasBindPeekAddStatus => BindPeekAddStatus.Length > 0;

    public bool ShowBindPeekAdd => IsBindPeekOpen && IsBindPeekAddOpen;

    private int bindPeekSearchVersion;

    // The view puts the cursor into the search box when it opens.
    public event EventHandler? BindPeekSearchFocusRequested;

    partial void OnIsBindPeekAddOpenChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowBindPeekAdd));
        if (value)
            return;
        bindPeekSearchVersion++;
        BindPeekSearchResults.Clear();
        BindPeekAddStatus = string.Empty;
        IsBindPeekSearching = false;
        IsBindPeekSuggesting = false;
    }

    [RelayCommand]
    private void ToggleBindPeekAdd()
    {
        if (IsBindPeekAddOpen)
        {
            IsBindPeekAddOpen = false;
            return;
        }
        if (SelectedBind == null)
            return;
        if (!IsBindPeekOpen)
            IsBindPeekOpen = true;
        IsBindPeekAddOpen = true;
        BindPeekSearchFocusRequested?.Invoke(this, EventArgs.Empty);
        _ = SearchBindPeekActionsAsync();
    }

    // Another relation in the peek: the search follows it (its kind can differ).
    private void OnBindPeekRelationChanged()
    {
        bindPeekSearchVersion++;
        BindPeekSearchResults.Clear();
        BindPeekAddStatus = string.Empty;
        IsBindPeekSearching = false;
        IsBindPeekSuggesting = false;
        if (IsBindPeekAddOpen && bindPeekRelation.Length > 0)
            _ = SearchBindPeekActionsAsync();
    }

    // The relation window's search: every game, the relation's kind (axis or button).
    [RelayCommand]
    internal async Task SearchBindPeekActionsAsync()
    {
        int version = ++bindPeekSearchVersion;
        string relation = SelectedBind?.RelationName ?? string.Empty;
        string query = (BindPeekSearchText ?? string.Empty).Trim();
        if (relation.Length == 0 || query.Length == 0)
        {
            // Nothing typed: what fits this relation (the Relations page's suggestions).
            await LoadBindPeekSuggestionsAsync();
            return;
        }
        IsBindPeekSuggesting = false;
        IsBindPeekSearching = true;
        try
        {
            List<BuilderSearchResultItem> found = await SearchActionsForRelationWindowAsync(query, IsAxisRelation(relation));
            if (version != bindPeekSearchVersion)
                return;
            BindPeekSearchResults.Clear();
            foreach (BuilderSearchResultItem item in found)
                BindPeekSearchResults.Add(item);
            BindPeekAddStatus = found.Count == 0 ? T("Nothing found for '{0}'.", query) : string.Empty;
        }
        finally
        {
            if (version == bindPeekSearchVersion)
                IsBindPeekSearching = false;
        }
    }

    // "Add" on a search hit: into the selected row's relation (one step in the history), the peek shows it.
    [RelayCommand]
    internal async Task AddBindPeekActionAsync(BuilderSearchResultItem? item)
    {
        string relation = SelectedBind?.RelationName ?? string.Empty;
        if (item == null || relation.Length == 0)
            return;
        if (!await AddActionFromRelationWindowAsync(relation, item))
        {
            BindPeekAddStatus = StatusText;
            return;
        }
        BindPeekSearchResults.Remove(item);
        // (The change reads the lists and the peek again: RunRelationWindowChangeAsync.)
        BindPeekAddStatus = T("Added '{0}' to '{1}'. Ctrl+Z undoes it.", item.DisplayTitle, relation);
        StatusText = BindPeekAddStatus;
    }

    // The bin of an action: asks first (naming the action and the relation), as in Relations and the relation window.
    [RelayCommand]
    internal async Task RemoveBindPeekActionAsync(BindPeekAction? action)
    {
        string relation = SelectedBind?.RelationName ?? string.Empty;
        if (action == null || relation.Length == 0 || action.Id.Length == 0)
            return;
        if (!await RemoveActionFromRelationWindowAsync(relation, new RelationWindowAction(action.Game, action.Id, action.Title, action.NodePlanes)))
            return;
        StatusText = T("Removed '{0}' from '{1}'. Ctrl+Z undoes it.", action.Title, relation);
    }

    // "Open in Relations": the relation editor with this relation.
    [RelayCommand]
    internal async Task OpenBindPeekInRelationsAsync()
    {
        string relation = SelectedBind?.RelationName ?? string.Empty;
        if (relation.Length == 0)
            return;
        CurrentStage = UiStage.Relations;
        await OpenBuilderRelationAsync(relation);
    }
}

// One game of the peek: "DCS (3)" and its actions.
public sealed class BindPeekGroup
{
    public BindPeekGroup(string game, IReadOnlyList<BindPeekAction> actions)
    {
        Game = game;
        Actions = actions;
    }

    public string Game { get; }

    public string Header => DisplayText.Game(Game) + " (" + Actions.Count + ")";

    public IReadOnlyList<BindPeekAction> Actions { get; }
}

// One action of the peek: its title, axis / button, its aircraft ("12 aircraft", the names on a click).
public sealed partial class BindPeekAction : ObservableObject
{
    public BindPeekAction(string game, string title, bool isAxis, IReadOnlyList<string> planes, string id = "", IReadOnlyList<string>? nodePlanes = null)
    {
        Id = id ?? string.Empty;
        NodePlanes = nodePlanes ?? planes;
        Game = game;
        Title = title;
        IsAxis = isAxis;
        Planes = planes;
    }

    public string Game { get; }

    // The action's id in its game ("Move to another button..." moves it by game:id).
    public string Id { get; }

    public string Title { get; }

    public bool IsAxis { get; }

    public IReadOnlyList<string> Planes { get; }

    // The aircraft as the profile stores them (IL-2's one list is its game): the action's node for Remove.
    public IReadOnlyList<string> NodePlanes { get; }

    public string KindText => IsAxis ? T("Axis") : T("Button");

    public bool HasPlanes => Planes.Count > 0;

    public string PlanesText => Plural("{0} aircraft", "{0} aircraft", Planes.Count);

    // The aircraft as the page names them: the Games filter's first (BindPeekAction.ShowPlanes), else in their order.
    public string PlaneNames => string.Join(", ", shownPlanes ?? Planes);

    private IReadOnlyList<string>? shownPlanes;

    public void ShowPlanes(IReadOnlyList<string> ordered)
    {
        IReadOnlyList<string>? next = ordered.SequenceEqual(Planes, StringComparer.Ordinal) ? null : ordered;
        if ((next == null && shownPlanes == null) || (next != null && shownPlanes != null && next.SequenceEqual(shownPlanes, StringComparer.Ordinal)))
            return;
        shownPlanes = next;
        OnPropertyChanged(nameof(PlaneNames));
    }

    [ObservableProperty]
    private bool isExpanded;

    // The search's match line under the bind row was clicked for this action: it is marked.
    [ObservableProperty]
    private bool isSearchHit;

    [RelayCommand]
    private void ToggleExpanded() => IsExpanded = !IsExpanded;
}
