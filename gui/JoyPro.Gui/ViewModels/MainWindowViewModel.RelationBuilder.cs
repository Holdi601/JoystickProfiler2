using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;

namespace JoyPro.Gui.ViewModels;

// The Relations page (docs/relation-builder.md), JoyPro 1 style: the relation list on the left; on the right the open
// relation (name edited in place, its actions with game, aircraft, title, kind and remove) and one of three panels:
//   Add actions        one search over every game (engine relations search, synonyms from the engine), rows with tick
//                      boxes grouped by game, filter chips (games, aircraft, axis/button); "Add selected" puts every
//                      ticked row into the relation, or creates the new relation with them.
//   Suggested          what JoyPro's function catalog says fits the open relation (engine relations suggest), with the
//                      reason: one-click add, add all, dismiss.
//   JoyPro assistant   a sentence changes relations directly (engine relations assistant): the local AI model works
//                      through tools; without it the offline brain understands simple commands. One Undo per answer.
// Binding stays on the Binds page.
public sealed partial class MainWindowViewModel
{
    private enum BuilderPanelKind
    {
        Add,
        Suggested,
        Assistant,
        Catalog,
        MissingAll
    }

    private BuilderPanelKind builderPanel = BuilderPanelKind.Add;

    // While the editor reloads the relation itself (after an add), the selection hook does not load it a second time.
    private bool suppressRelationAutoLoad;

    public bool IsBuilderAddPanel => builderPanel == BuilderPanelKind.Add || (builderPanel == BuilderPanelKind.Suggested && SelectedRelation == null);

    public bool IsBuilderSuggestedPanel => builderPanel == BuilderPanelKind.Suggested && SelectedRelation != null;

    public bool IsBuilderAssistantPanel => builderPanel == BuilderPanelKind.Assistant;

    // The catalog browser: every action of a game or aircraft by its categories (MainWindowViewModel.Catalog.cs).
    public bool IsBuilderCatalogPanel => builderPanel == BuilderPanelKind.Catalog;

    private void SetBuilderPanel(BuilderPanelKind panel)
    {
        // The editor's panel is a place of the navigation history (Back returns to Find actions, ...).
        if (panel != builderPanel && CurrentStage == UiStage.Relations)
            RememberPlace();
        builderPanel = panel;
        OnBuilderLayoutChanged();
    }

    [RelayCommand]
    private void ShowBuilderFind() => SetBuilderPanel(BuilderPanelKind.Add);

    [RelayCommand]
    private void ShowBuilderSuggested() => SetBuilderPanel(BuilderPanelKind.Suggested);

    [RelayCommand]
    private void ShowBuilderAssistant() => SetBuilderPanel(BuilderPanelKind.Assistant);

    // Without an open relation the editor shows the new relation's name box, or how to start.
    public bool ShowNewRelationCard => ShowNewRelationForm && SelectedRelation == null;

    public bool ShowStartSmall => !ShowNewRelationForm && SelectedRelation == null;

    public bool HasBuilderNoNodes => HasRelationSelected && !HasRelationNodes;

    partial void OnShowNewRelationFormChanged(bool value) => OnBuilderLayoutChanged();

    private void OnBuilderLayoutChanged()
    {
        OnPropertyChanged(nameof(ShowNewRelationCard));
        OnPropertyChanged(nameof(ShowStartSmall));
        OnPropertyChanged(nameof(IsBuilderAddPanel));
        OnPropertyChanged(nameof(IsBuilderSuggestedPanel));
        OnPropertyChanged(nameof(IsBuilderAssistantPanel));
        OnPropertyChanged(nameof(IsBuilderCatalogPanel));
        OnPropertyChanged(nameof(IsBuilderMissingAllPanel));
        OnPropertyChanged(nameof(BuilderAddButtonLabel));
        OnPropertyChanged(nameof(CatalogAddLabel));
        OnPropertyChanged(nameof(BuilderSearchHint));
        OnPropertyChanged(nameof(BuilderSearchStartText));
        OnPropertyChanged(nameof(CanChangeBuilderKind));
        OnPropertyChanged(nameof(BuilderKindHint));
        OnAssistantModeChanged();
    }

    // The selected relation changed (MainWindowViewModel.OnSelectedRelationChanged).
    private void BuilderFollowSelection(RelationListItem? value)
    {
        BuilderRenameText = value?.Name ?? string.Empty;
        if (value != null && !string.Equals(value.Name, relationShownDespiteFilter, StringComparison.OrdinalIgnoreCase))
            relationShownDespiteFilter = string.Empty;
        if (value != null)
            DropFinishedNoActionRelations(value);
        if (!string.Equals(builderLastSearchKind, BuilderEffectiveKind, StringComparison.Ordinal))
            _ = RefreshBuilderSearchForKindAsync();
        else
            OnBuilderKindChanged();
        if (value == null)
        {
            BuilderRelationName = string.Empty;
            ClearBuilderSuggestions();
            RefreshBuilderRowsInRelation();
            return;
        }
        // What the panel shows belongs to the relation it was asked for, never to the one opened now (a stale list would
        // offer the last relation's actions under this one's name: 'UFC 3 Key' under 'Pitch').
        if (!string.Equals(builderSuggestionsRelation, value.Name, StringComparison.Ordinal))
            ClearBuilderSuggestions();
        if (suppressRelationAutoLoad || !IsRelationsStage || IsAnyRelationToolOpen)
            return;
        ShowNewRelationForm = false;
        StartBuilderSearchEmpty();
        _ = LoadBuilderSuggestionsAsync(value.Name);
        _ = EnsureBuilderLlmStatusAsync();
    }

    // An opened relation: Add actions starts with an empty box (2.6.2, testers: the relation's name as the search was
    // "usually irrelevant"), not with what the last relation was searched for. "Suggested for this relation" suggests by
    // the relation itself; the empty box says where to start (ShowBuilderSearchStart).
    private void StartBuilderSearchEmpty()
    {
        if ((BuilderSearchText ?? string.Empty).Length > 0)
            BuilderSearchText = string.Empty;
    }

    // Coming back to the Relations page or closing a tool: the open relation's suggestions are loaded if they are not yet.
    private void BuilderOnScreen()
    {
        if (SelectedRelation != null && IsRelationsStage && !IsAnyRelationToolOpen && !string.Equals(BuilderRelationName, SelectedRelation.Name, StringComparison.Ordinal))
            _ = LoadBuilderSuggestionsAsync(SelectedRelation.Name);
        // Actions with aircraft where the same id means something else (a notice with one-step repair). While a
        // profile opens, it runs once the profile is open (LoadProfileAsync).
        if (IsRelationsStage && !loadingProfile)
            _ = RefreshAircraftCheckAsync();
    }

    // ---------------------------------------------------------------------------------------------------------
    // The open relation: rename in place
    // ---------------------------------------------------------------------------------------------------------

    [ObservableProperty]
    private string builderRenameText = string.Empty;

    // Enter or leaving the name box: engine relations rename (the bind stays with it).
    [RelayCommand]
    internal async Task CommitBuilderRenameAsync()
    {
        RelationListItem? relation = SelectedRelation;
        string wanted = (BuilderRenameText ?? string.Empty).Trim();
        if (relation == null || wanted.Length == 0 || string.Equals(wanted, relation.Name, StringComparison.Ordinal))
        {
            if (relation != null && wanted.Length == 0)
                BuilderRenameText = relation.Name;
            return;
        }
        if (allRelations.Any(r => !ReferenceEquals(r, relation) && string.Equals(r.Name, wanted, StringComparison.OrdinalIgnoreCase)))
        {
            StatusText = T("A relation named '{0}' exists already.", wanted);
            BuilderRenameText = relation.Name;
            return;
        }
        EngineCommandResult? result = await RunEngineAsync(["relations", "rename", relation.Name, wanted], includeProfile: true, mutatesProfile: true,
            busyLabel: "Renaming '" + relation.Name + "'...");
        if (result == null || result.ExitCode != 0)
        {
            BuilderRenameText = relation.Name;
            return;
        }
        string old = relation.Name;
        await OpenBuilderRelationAsync(wanted, seedSearch: false);
        await RefreshBindsAsync();
        StatusText = T("'{0}' is now '{1}'. Ctrl+Z undoes it.", old, wanted);
    }

    [RelayCommand]
    private void CancelBuilderRename() => BuilderRenameText = SelectedRelation?.Name ?? string.Empty;

    // ---------------------------------------------------------------------------------------------------------
    // Suggested for this relation
    // ---------------------------------------------------------------------------------------------------------

    private readonly List<BuilderSuggestionItem> allBuilderSuggestions = [];
    private int builderSuggestVersion;
    // The relation the shown suggestions, dismissed actions and "Looks wrong" entries were asked for.
    private string builderSuggestionsRelation = string.Empty;

    // The suggestion panel's actions act on the relation they were made for, and only while it is the open one.
    internal bool BuilderSuggestionsMatchOpenRelation =>
        SelectedRelation != null && string.Equals(builderSuggestionsRelation, SelectedRelation.Name, StringComparison.Ordinal);

    public RangeObservableCollection<BuilderSuggestionItem> BuilderSuggestions { get; } = [];

    public ObservableCollection<BuilderGameChip> BuilderSuggestionGames { get; } = [];

    public ObservableCollection<BuilderDismissedItem> BuilderDismissed { get; } = [];

    [ObservableProperty]
    private string builderRelationName = string.Empty;

    [ObservableProperty]
    private string builderFunctionText = string.Empty;

    [ObservableProperty]
    private string builderSuggestStatus = string.Empty;

    [ObservableProperty]
    private bool isBuilderSuggestLoading;

    // Weak matches (similar titles only) are hidden until asked for.
    [ObservableProperty]
    private bool builderShowWeakMatches;

    public bool HasBuilderSuggestions => BuilderSuggestions.Count > 0;

    public bool ShowBuilderSuggestEmpty => HasRelationSelected && !IsBuilderSuggestLoading && BuilderSuggestions.Count == 0;

    public bool HasBuilderSuggestionGames => BuilderSuggestionGames.Count > 1;

    // "Add all": every row shown that no other relation uses.
    public int BuilderAddAllCount => BuilderSuggestions.Count(s => !s.HasConflict);

    public string BuilderAddAllLabel => T("Add all ({0})", BuilderAddAllCount.ToString(CultureInfo.InvariantCulture));

    public bool CanAddAllSuggestions => BuilderAddAllCount > 0;

    public bool HasBuilderDismissed => BuilderDismissed.Count > 0;

    public string BuilderDismissedHeader => T("Dismissed for this relation ({0})", BuilderDismissed.Count.ToString(CultureInfo.InvariantCulture));

    public bool HasBuilderFunction => BuilderFunctionText.Length > 0;

    public int BuilderWeakCount => allBuilderSuggestions.Count(s => s.IsLow);

    public string BuilderWeakLabel => T("Also weak matches ({0})", BuilderWeakCount.ToString(CultureInfo.InvariantCulture));

    public string BuilderSuggestedTabLabel => T("Suggested for this relation{0}", (allBuilderSuggestions.Count > 0 ? " (" + BuilderSuggestions.Count.ToString(CultureInfo.InvariantCulture) + ")" : string.Empty));

    // The empty state of the panel: why nothing is suggested, and what to do.
    public string BuilderSuggestEmptyText =>
        !HasRelationNodes
            ? T("This relation has no actions yet. Add the first ones under Add actions; then JoyPro suggests the same function in your other games and aircraft.")
            : BuilderSuggestChosenGamesAllInRelation is { Length: > 0 } games
                ? T("No new suggestions for {0}: this relation already has its action there. Tick another game or show the weak matches.", games)
            : allBuilderSuggestions.Count > 0
                ? T("Nothing fits with these filters. Tick another game or show the weak matches.")
                : builderSuggestReadError.Length > 0
                    ? T("JoyPro could not read the suggestions for this relation: {0}", builderSuggestReadError)
                : IsBuilderFunctionMixed
                    ? T("This relation is a button position: each aircraft uses it for its own function, so JoyPro cannot suggest one for the others. Add them by hand under Add actions, or give the relation one function with the chip under its name.")
                : BuilderFunctionText.Length > 0
                    ? T("Everything JoyPro knows for this function is in the relation. Add more by hand under Add actions.")
                    : T("JoyPro does not know this function yet. Add the same action of another game under Add actions, then it can suggest more.");

    // The game chips ticked here, when the relation has an action in every one of them and they suggest nothing more: not
    // "nothing fits". Empty otherwise.
    private string BuilderSuggestChosenGamesAllInRelation
    {
        get
        {
            List<string> ticked = BuilderSuggestionGames.Where(c => c.IsSelected).Select(c => c.GameId).ToList();
            if (ticked.Count == 0 || BuilderSuggestions.Count > 0 ||
                !ticked.All(g => RelationNodes.Any(n => string.Equals(n.Game, g, StringComparison.OrdinalIgnoreCase))))
                return string.Empty;
            return string.Join(", ", ticked.Select(DisplayText.Game));
        }
    }

    partial void OnIsBuilderSuggestLoadingChanged(bool value) => OnBuilderSuggestionsChanged();

    partial void OnBuilderFunctionTextChanged(string value)
    {
        OnPropertyChanged(nameof(HasBuilderFunction));
        OnPropertyChanged(nameof(BuilderSuggestEmptyText));
        OnBuilderFunctionChipChanged();
    }

    partial void OnBuilderShowWeakMatchesChanged(bool value) => ApplyBuilderSuggestionFilter();

    private void OnBuilderSuggestionsChanged()
    {
        OnPropertyChanged(nameof(HasBuilderSuggestions));
        OnPropertyChanged(nameof(ShowBuilderSuggestEmpty));
        OnPropertyChanged(nameof(HasBuilderSuggestionGames));
        OnPropertyChanged(nameof(BuilderAddAllCount));
        OnPropertyChanged(nameof(BuilderAddAllLabel));
        OnPropertyChanged(nameof(CanAddAllSuggestions));
        OnPropertyChanged(nameof(BuilderSuggestEmptyText));
        OnPropertyChanged(nameof(HasBuilderDismissed));
        OnPropertyChanged(nameof(BuilderDismissedHeader));
        OnPropertyChanged(nameof(BuilderWeakCount));
        OnPropertyChanged(nameof(BuilderWeakLabel));
        OnPropertyChanged(nameof(HasBuilderNoNodes));
        OnPropertyChanged(nameof(BuilderSuggestedTabLabel));
        OnBuilderSuggestionTicksChanged();
    }

    private void ClearBuilderSuggestions()
    {
        builderSuggestionsRelation = string.Empty;
        foreach (BuilderSuggestionItem item in BuilderSuggestions)
            item.PropertyChanged -= OnBuilderSuggestionTicked;
        allBuilderSuggestions.Clear();
        BuilderSuggestions.Clear();
        BuilderSuggestionGames.Clear();
        BuilderDismissed.Clear();
        RelationMisfits.Clear();
        BuilderFunctionText = string.Empty;
        BuilderFunctionState = string.Empty;
        BuilderSuggestStatus = string.Empty;
        OnPropertyChanged(nameof(HasRelationMisfits));
        OnBuilderSuggestionsChanged();
    }

    internal async Task LoadBuilderSuggestionsAsync(string relation)
    {
        int version = ++builderSuggestVersion;
        BuilderRelationName = relation;
        // Another relation's list goes at once (the engine takes a while; meanwhile nothing of the old one shows).
        if (!string.Equals(builderSuggestionsRelation, relation, StringComparison.Ordinal))
            ClearBuilderSuggestions();
        IsBuilderSuggestLoading = true;
        try
        {
            EngineCommandResult? result = await RunEngineAsync(["relations", "suggest", relation, "--min", "low", .. SuggestGameArgs()], includeProfile: true, mutatesProfile: false,
                busyLabel: "Finding suggestions for '" + relation + "'...", forceText: false, background: true, stillWanted: () => version == builderSuggestVersion);
            if (version != builderSuggestVersion)
                return;
            // No run (the engine was busy with another command): what is shown for this relation stays (the journey
            // found the function chip and the suggestions gone after a refused second run).
            if (result == null)
                return;
            allBuilderSuggestions.Clear();
            BuilderDismissed.Clear();
            RelationMisfits.Clear();
            BuilderFunctionText = string.Empty;
            BuilderFunctionState = string.Empty;
            builderSuggestReadError = string.Empty;
            if (result.ExitCode != 0)
            {
                builderSuggestReadError = result.StandardError.Trim();
                return;
            }
            ParseBuilderSuggestions(result.StandardOutput);
            builderSuggestionsRelation = relation;
        }
        finally
        {
            if (version == builderSuggestVersion)
            {
                IsBuilderSuggestLoading = false;
                RebuildBuilderGameChips();
                ApplyBuilderSuggestionFilter();
                OnPropertyChanged(nameof(HasRelationMisfits));
            }
        }
        _ = LoadBuilderSuggestionPicturesAsync(version);
    }

    private void ParseBuilderSuggestions(string output)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(ExtractJsonPayload(output));
            JsonElement root = doc.RootElement;
            // One function, only when it really covers the relation (never a majority guess with a percentage).
            ReadBuilderFunction(root);
            if (root.TryGetProperty("Suggestions", out JsonElement suggestions) && suggestions.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in suggestions.EnumerateArray())
                {
                    // Hidden games (Settings > Games) are not suggested.
                    if (IsGameHidden(ReadJsonString(item, "Game")))
                        continue;
                    int score = item.TryGetProperty("Score", out JsonElement s) && s.ValueKind == JsonValueKind.Number ? s.GetInt32() : 0;
                    allBuilderSuggestions.Add(new BuilderSuggestionItem(
                        ReadJsonString(item, "Game"), ReadJsonString(item, "Id"), ReadJsonString(item, "Title"), ReadStringArray(item, "Planes"),
                        ReadJsonString(item, "Confidence"), score, ReadJsonString(item, "Why"), ReadStringArray(item, "Reasons"), ReadStringArray(item, "InOtherRelations"))
                    {
                        MeaningNote = ReadJsonString(item, "MeaningNote"),
                        Missing = ReadJsonString(item, "Missing"),
                        NewPlanes = ReadStringArray(item, "NewPlanes"),
                        IsRecommended = item.TryGetProperty("Recommended", out JsonElement rec) && rec.ValueKind == JsonValueKind.True,
                        RecommendedFor = ReadJsonString(item, "RecommendedFor"),
                        Variant = ReadJsonString(item, "Variant"),
                        Group = ReadJsonString(item, "Group"),
                        Readable = ReadJsonString(item, "Readable"),
                        FunctionName = ReadJsonString(item, "FunctionName"),
                        Explanation = ReadJsonString(item, "Explanation"),
                        ExplanationSource = ReadJsonString(item, "ExplanationSource")
                    });
                    // The recommended action of a game or aircraft the relation lacks comes ticked for "Add ticked";
                    // its alternatives never do.
                    BuilderSuggestionItem added = allBuilderSuggestions[^1];
                    if (added.IsRecommended && added.IsMissing && !added.HasConflict)
                        added.IsChecked = true;
                }
            }
            if (root.TryGetProperty("Dismissed", out JsonElement dismissed) && dismissed.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in dismissed.EnumerateArray())
                    BuilderDismissed.Add(new BuilderDismissedItem(ReadJsonString(item, "Game"), ReadJsonString(item, "Id"), ReadJsonString(item, "Title"), ReadStringArray(item, "Planes")));
            }
            if (root.TryGetProperty("Misfits", out JsonElement misfits) && misfits.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in misfits.EnumerateArray())
                {
                    RelationMisfits.Add(new RelationMisfitItem(ReadJsonString(item, "Game"), ReadJsonString(item, "Id"), ReadJsonString(item, "Title"),
                        ReadStringArray(item, "Planes"), ReadJsonString(item, "Reason"), ReadJsonString(item, "MoveTo")));
                }
            }
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            // Said in the panel (the filter keeps it), never "does not know this function": the function is unknown
            // only because the answer could not be read.
            builderSuggestReadError = T("Could not read the suggestions.");
            JoyPro.Logging.JoyProLog.Warn("Relations", "relations suggest: unreadable answer", ex);
        }
    }

    // Why the last suggestion run shows nothing although it ran ("Could not read the suggestions.").
    private string builderSuggestReadError = string.Empty;

    // The games ticked for the suggestions stay for the next relation and after a restart (ui-settings.json
    // suggestedGames), also when the next relation has no suggestion for them: the chip is there, the list says so.
    private readonly List<string> builderSuggestionChosenGames = [];

    private void RebuildBuilderGameChips()
    {
        HashSet<string> ticked = builderSuggestionChosenGames.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (BuilderGameChip chip in BuilderSuggestionGames)
            chip.PropertyChanged -= OnBuilderGameChipChanged;
        BuilderSuggestionGames.Clear();
        List<IGrouping<string, BuilderSuggestionItem>> found = allBuilderSuggestions.Where(s => BuilderShowWeakMatches || !s.IsLow)
            .GroupBy(s => s.Game, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase).ToList();
        foreach (IGrouping<string, BuilderSuggestionItem> game in found)
        {
            BuilderGameChip chip = new(game.Key, game.Count()) { IsSelected = ticked.Contains(game.Key) };
            chip.PropertyChanged += OnBuilderGameChipChanged;
            BuilderSuggestionGames.Add(chip);
        }
        foreach (string game in builderSuggestionChosenGames.Where(g => !IsGameHidden(g) && !found.Any(f => string.Equals(f.Key, g, StringComparison.OrdinalIgnoreCase))))
        {
            BuilderGameChip chip = new(game, 0) { IsSelected = true };
            chip.PropertyChanged += OnBuilderGameChipChanged;
            BuilderSuggestionGames.Add(chip);
        }
    }

    private void OnBuilderGameChipChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(BuilderGameChip.IsSelected) || sender is not BuilderGameChip chip)
            return;
        builderSuggestionChosenGames.RemoveAll(g => string.Equals(g, chip.GameId, StringComparison.OrdinalIgnoreCase));
        if (chip.IsSelected)
            builderSuggestionChosenGames.Add(chip.GameId);
        SaveUiSettings();
        ApplyBuilderSuggestionFilter();
    }

    private void ApplyBuilderSuggestionFilter()
    {
        HashSet<string> games = BuilderSuggestionGames.Where(c => c.IsSelected).Select(c => c.GameId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (BuilderSuggestionItem item in BuilderSuggestions)
            item.PropertyChanged -= OnBuilderSuggestionTicked;
        List<BuilderSuggestionItem> shown = [];
        foreach (BuilderSuggestionItem item in allBuilderSuggestions)
        {
            if (!BuilderShowWeakMatches && item.IsLow)
                continue;
            if (games.Count > 0 && !games.Contains(item.Game))
                continue;
            shown.Add(item);
            item.PropertyChanged += OnBuilderSuggestionTicked;
        }
        BuilderSuggestions.ReplaceAll(shown);
        RebuildBuilderSuggestionSections();
        int hidden = allBuilderSuggestions.Count - BuilderSuggestions.Count;
        BuilderSuggestStatus = allBuilderSuggestions.Count == 0
            ? builderSuggestReadError
            : BuilderSuggestions.Count.ToString(CultureInfo.InvariantCulture) + " suggested" +
              (hidden > 0 ? T(" ({0} hidden by the filters)", hidden.ToString(CultureInfo.InvariantCulture)) : string.Empty);
        OnBuilderSuggestionsChanged();
    }

    [RelayCommand]
    private void ClearBuilderGameFilter()
    {
        foreach (BuilderGameChip chip in BuilderSuggestionGames)
            chip.IsSelected = false;
    }

    private async Task LoadBuilderSuggestionPicturesAsync(int version)
    {
        foreach (BuilderSuggestionItem item in allBuilderSuggestions.ToList())
        {
            if (version != builderSuggestVersion)
                return;
            if (!item.IsDcs)
            {
                item.Picture ??= await LoadGameCoverAsync(item.Game, 48);
                continue;
            }
            foreach (PlaneChoice choice in item.PlanePictures.ToList())
                choice.Image ??= await LoadAircraftPictureAsync(choice.Name);
            // DCS: the first aircraft's module icon stands for the row.
            item.Picture ??= item.PlanePictures.Select(p => p.Image).FirstOrDefault(i => i != null);
        }
    }

    [RelayCommand]
    private async Task AddBuilderSuggestionAsync(BuilderSuggestionItem? item)
    {
        if (item == null || !allBuilderSuggestions.Contains(item))
            return;
        RemoveBuilderSuggestionRow(item);
        await QueueSuggestionClickAsync("--add", item.NodeSpec, T("Adding '{0}'...", item.Title), T("'{0}' ({1}) added.", item.Title, item.Where));
    }

    // A command another relation uses: it leaves that relation and comes here.
    [RelayCommand]
    private async Task MoveBuilderSuggestionHereAsync(BuilderSuggestionItem? item)
    {
        if (item == null || !allBuilderSuggestions.Contains(item))
            return;
        RemoveBuilderSuggestionRow(item);
        await QueueSuggestionClickAsync("--take", item.NodeSpec, T("Moving '{0}' here...", item.Title),
            T("'{0}' moved here from '{1}'.", item.Title, string.Join("', '", item.OtherRelations)));
    }

    // Never suggested again for this relation (added switched off); "Dismissed" can restore it.
    [RelayCommand]
    private async Task DismissBuilderSuggestionAsync(BuilderSuggestionItem? item)
    {
        if (item == null || !allBuilderSuggestions.Contains(item))
            return;
        RemoveBuilderSuggestionRow(item);
        await QueueSuggestionClickAsync("--never", item.NodeSpec, T("Dismissing '{0}'...", item.Title), T("'{0}' dismissed for this relation.", item.Title));
    }

    // Add, Move here and Dismiss of single rows, clicked one after the other while JoyPro still works on the first:
    // the rows leave the list at once and go to the engine together (one "relations suggest apply" per batch, the
    // relation and its suggestions reloaded once at the end). One engine call and a reload per click made a quick
    // series of clicks queue minutes of engine work.
    private readonly List<(string Option, string Spec, string Done)> pendingSuggestionClicks = [];
    private Task? suggestionClickFlush;

    private Task QueueSuggestionClickAsync(string option, string spec, string busyLabel, string done)
    {
        pendingSuggestionClicks.Add((option, spec, done));
        if (suggestionClickFlush is { IsCompleted: false })
            return suggestionClickFlush;
        suggestionClickFlush = FlushSuggestionClicksAsync(busyLabel);
        return suggestionClickFlush;
    }

    private async Task FlushSuggestionClicksAsync(string firstBusyLabel)
    {
        string relation = SelectedRelation?.Name ?? BuilderRelationName;
        List<string> done = [];
        string busyLabel = firstBusyLabel;
        while (pendingSuggestionClicks.Count > 0)
        {
            List<(string Option, string Spec, string Done)> batch = [.. pendingSuggestionClicks];
            pendingSuggestionClicks.Clear();
            List<string> options = [];
            foreach ((string option, string spec, _) in batch)
                options.AddRange([option, spec]);
            if (batch.Count > 1 || done.Count > 0)
                busyLabel = Plural("Applying {0} change...", "Applying {0} changes...", batch.Count);
            if (!await ApplyToBuilderRelationAsync(options, busyLabel, string.Empty, reload: false))
            {
                pendingSuggestionClicks.Clear();
                return;
            }
            done.AddRange(batch.Select(b => b.Done));
        }
        if (done.Count == 0)
            return;
        await ReloadBuilderRelationAsync(relation);
        StatusText = T("{0} Ctrl+Z undoes it.", done.Count == 1 ? done[0] : Plural("{0} change from the suggestions applied.", "{0} changes from the suggestions applied.", done.Count));
    }

    [RelayCommand]
    private async Task AddAllBuilderSuggestionsAsync()
    {
        List<BuilderSuggestionItem> chosen = BuilderSuggestions.Where(s => !s.HasConflict).ToList();
        if (chosen.Count == 0)
            return;
        List<string> options = [];
        foreach (BuilderSuggestionItem item in chosen)
        {
            options.Add("--add");
            options.Add(item.NodeSpec);
            RemoveBuilderSuggestionRow(item);
        }
        await ApplyToBuilderRelationAsync(options, T("Adding {0} actions...", chosen.Count.ToString(CultureInfo.InvariantCulture)),
            chosen.Count.ToString(CultureInfo.InvariantCulture) + " suggested actions added.");
    }

    [RelayCommand]
    private async Task RestoreBuilderDismissedAsync(BuilderDismissedItem? item)
    {
        if (item == null || !BuilderDismissed.Contains(item))
            return;
        await ApplyToBuilderRelationAsync(["--remove", item.Spec], T("Restoring '{0}'...", item.Title), T("'{0}' can be suggested again.", item.Title));
    }

    private void RemoveBuilderSuggestionRow(BuilderSuggestionItem item)
    {
        allBuilderSuggestions.Remove(item);
        BuilderSuggestions.Remove(item);
        item.PropertyChanged -= OnBuilderSuggestionTicked;
        RebuildBuilderSuggestionSections();
        OnBuilderSuggestionsChanged();
    }

    // engine relations suggest apply <open relation> <options>, then the relation and its suggestions are reloaded.
    // reload: false leaves the reload to the caller (several batches, one reload).
    private async Task<bool> ApplyToBuilderRelationAsync(List<string> options, string busyLabel, string done, bool fromSuggestions = true, bool reload = true)
    {
        string relation = SelectedRelation?.Name ?? BuilderRelationName;
        if (relation.Length == 0)
            return false;
        if (fromSuggestions && !BuilderSuggestionsMatchOpenRelation)
        {
            BuilderSuggestStatus = T("These suggestions were for another relation; they are loaded again for '{0}'.", relation);
            await LoadBuilderSuggestionsAsync(relation);
            return false;
        }
        List<string> args = ["relations", "suggest", "apply", relation];
        args.AddRange(options);
        EngineCommandResult? result = await RunEngineAsync(args, includeProfile: true, mutatesProfile: true, busyLabel: busyLabel);
        if (result == null || result.ExitCode != 0)
        {
            BuilderSuggestStatus = T("Could not change '{0}': {1}", relation, (result?.StandardError.Trim() ?? string.Empty));
            await LoadBuilderSuggestionsAsync(relation);
            return false;
        }
        if (CanReturnToCheck)
            checkChangedSinceOpen = true;
        if (!reload)
            return true;
        await ReloadBuilderRelationAsync(relation);
        // After the reload: its own engine calls write the status line too.
        StatusText = T("{0} Ctrl+Z undoes it.", done);
        return true;
    }

    // The relation's actions, its card's counts and what is suggested now.
    private async Task ReloadBuilderRelationAsync(string relation)
    {
        await ShowRelationAsync(relation);
        RelationListItem? card = allRelations.FirstOrDefault(r => string.Equals(r.Name, relation, StringComparison.Ordinal));
        if (card != null)
        {
            card.Games = string.Join(", ", RelationNodes.Select(n => n.Game).Where(g => g.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase));
            // The aircraft once each (as the list counts them), with their names for the chip's tooltip.
            card.PlaneIds = RelationNodes
                .SelectMany(n => n.ActivePlanesText.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Where(p => n.Game.Equals("DCS", StringComparison.OrdinalIgnoreCase) || !IsAllAircraftScope(n.Game, p)))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            card.Planes = card.PlaneIds.Count.ToString(CultureInfo.InvariantCulture);
            // The filters' games and aircraft follow (the list stays as it is until the next filter change).
            card.ActiveGamePlanes = RelationNodes
                .SelectMany(n => n.Game.Equals("DCS", StringComparison.OrdinalIgnoreCase)
                    ? n.ActivePlanesText.Split(',').Select(p => p.Trim()).Where(p => p.Length > 0).Select(p => "DCS|" + p)
                    : [n.Game + "|" + n.Game])
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            RebuildRelationSubjects();
        }
        RefreshBuilderRowsInRelation();
        await LoadBuilderSuggestionsAsync(relation);
        if (AircraftCheckDrop > 0)
            _ = RefreshAircraftCheckAsync();
    }

    // The relations with something to add (engine relations suggest --all): walks through them one by one.
    [RelayCommand]
    private async Task NextRelationWithSuggestionsAsync()
    {
        EngineCommandResult? result = await RunEngineAsync(["relations", "suggest", "--all", "--min", "medium"], includeProfile: true, mutatesProfile: false,
            busyLabel: N("Looking for relations that can grow..."), forceText: false);
        if (result == null || result.ExitCode != 0)
            return;
        List<string> order = [];
        try
        {
            using JsonDocument doc = JsonDocument.Parse(ExtractJsonPayload(result.StandardOutput));
            if (doc.RootElement.TryGetProperty("Relations", out JsonElement list) && list.ValueKind == JsonValueKind.Array)
                order.AddRange(list.EnumerateArray().Select(i => ReadJsonString(i, "Relation")).Where(n => n.Length > 0));
        }
        catch (JsonException)
        {
        }
        if (order.Count == 0)
        {
            StatusText = T("No relation has more suggestions.");
            return;
        }
        string current = SelectedRelation?.Name ?? string.Empty;
        string next = order.FirstOrDefault(n => string.Compare(n, current, StringComparison.OrdinalIgnoreCase) > 0) ?? order[0];
        SelectRelationByName(next);
    }

    private Task EnsureBuilderLlmStatusAsync() => LlmModels.Count > 0 ? Task.CompletedTask : EnsureLlmStatusAsync();

    // ---------------------------------------------------------------------------------------------------------
    // Add actions: one search over every game, tick rows, "Add selected"
    // ---------------------------------------------------------------------------------------------------------

    private int builderSearchVersion;
    private string builderLastSearchKind = "any";
    // Ticked games: every row of them; every game: the best rows of each (an engine run takes about 0.6 s with the map's
    // cache, so typing waits 300 ms before it searches).
    private const int BuilderSearchLimit = 400;
    private const int BuilderSearchLimitAll = 200;
    private const int BuilderSearchPerGame = 12;
    private const int BuilderRowsShown = 160;
    private const int BuilderGameChipsShown = 8;

    private readonly List<BuilderSearchResultItem> allBuilderSearchResults = [];

    // The list as shown: a header per game, then its rows (BuilderSearchGroupItem, BuilderSearchResultItem).
    public RangeObservableCollection<object> BuilderSearchRows { get; } = [];

    // The rows of the last search (all games, before the game chips); kept for the tests and pictures.
    public IReadOnlyList<BuilderSearchResultItem> BuilderSearchResults => allBuilderSearchResults;

    // Game chips of the results with their counts (none ticked = every game); the first ones as chips, the rest in "more".
    public ObservableCollection<BuilderGameChip> BuilderSearchGames { get; } = [];

    public ObservableCollection<BuilderGameChip> BuilderSearchGamesTop { get; } = [];

    public ObservableCollection<BuilderGameChip> BuilderSearchGamesMore { get; } = [];

    public bool HasMoreBuilderSearchGames => BuilderSearchGamesMore.Count > 0;

    // The game chips stay on: for the next search, for every relation opened and after a restart (2.6.3, a tester adding
    // Falcon BMS to one relation after the other; ui-settings.json addActionsGames). The chips themselves are rebuilt per
    // search from what it finds.
    private readonly List<string> builderChosenGames = [];

    private List<string> BuilderActiveChosenGames => builderChosenGames.Where(g => !IsGameHidden(g)).ToList();

    public bool ShowBuilderSearchGameChips => BuilderSearchGames.Count > 0;

    // The search the chips' numbers belong to (query, kind, aircraft); with chips on, the numbers of the other games come
    // from a search over every game.
    private string builderChipsSearchKey = string.Empty;

    // Nothing in the chosen games, what the other games have: said plainly, one click shows them (never a silent reset).
    public bool ShowBuilderChosenGamesEmpty => BuilderActiveChosenGames.Count > 0 && allBuilderSearchResults.Count == 0 && !IsBuilderSearching &&
                                               builderLastSearchedQuery.Length > 0 && string.Equals(builderLastSearchedQuery, (BuilderSearchText ?? string.Empty).Trim(), StringComparison.Ordinal);

    public string BuilderChosenGamesEmptyText
    {
        get
        {
            string names = string.Join(", ", BuilderActiveChosenGames.Select(DisplayText.Game));
            int others = builderGameTotals.Where(g => !BuilderActiveChosenGames.Contains(g.Key, StringComparer.OrdinalIgnoreCase) && !IsGameHidden(g.Key)).Sum(g => g.Value);
            return others > 0
                ? T("Nothing found for \"{0}\" in {1}. Other games have results: {2}.", builderLastSearchedQuery, names, others.ToString(CultureInfo.InvariantCulture))
                : T("Nothing found for \"{0}\" in {1}, and in no other game either.", builderLastSearchedQuery, names);
        }
    }

    [RelayCommand]
    private void ShowAllBuilderSearchGames()
    {
        builderChosenGames.Clear();
        foreach (BuilderGameChip chip in BuilderSearchGames)
        {
            chip.PropertyChanged -= OnBuilderSearchGameChanged;
            chip.IsSelected = false;
            chip.PropertyChanged += OnBuilderSearchGameChanged;
        }
        SaveUiSettings();
        OnBuilderChosenGamesChanged();
        _ = SearchBuilderActionsAsync();
    }

    private void OnBuilderChosenGamesChanged()
    {
        OnPropertyChanged(nameof(ShowBuilderChosenGamesEmpty));
        OnPropertyChanged(nameof(BuilderChosenGamesEmptyText));
        OnPropertyChanged(nameof(ShowBuilderSearchGameChips));
    }

    partial void OnIsBuilderSearchingChanged(bool value) => OnBuilderChosenGamesChanged();

    public string BuilderMoreGamesLabel => T("+{0} more games", BuilderSearchGamesMore.Count.ToString(CultureInfo.InvariantCulture));

    // Aircraft the search is limited to (chips with a remove button); picked from BuilderPlaneOptions.
    public ObservableCollection<string> BuilderSearchPlanes { get; } = [];

    public ObservableCollection<string> BuilderPlaneOptions { get; } = [];

    [ObservableProperty]
    private string builderSearchText = string.Empty;

    [ObservableProperty]
    private string builderSearchStatus = string.Empty;

    [ObservableProperty]
    private string builderPlaneFilterText = string.Empty;

    [ObservableProperty]
    private bool isBuilderSearching;

    // "any", "axis" or "button"; an open relation takes only its own kind.
    [ObservableProperty]
    private string builderKindFilter = "any";

    // A relation with actions takes only its own kind; an empty or new one shows every kind (an empty "button" relation
    // must not hide every throttle axis).
    private bool BuilderKindFixed => SelectedRelation != null && HasRelationNodes;

    public string BuilderEffectiveKind => BuilderKindFixed ? (SelectedRelation!.IsAxis ? "axis" : "button") : BuilderKindFilter;

    public bool IsBuilderKindAny => BuilderEffectiveKind == "any";

    public bool IsBuilderKindAxis => BuilderEffectiveKind == "axis";

    public bool IsBuilderKindButton => BuilderEffectiveKind == "button";

    public bool CanChangeBuilderKind => !BuilderKindFixed;

    public string BuilderKindHint => !BuilderKindFixed
        ? T("Axes and buttons can be filtered; a relation holds only one kind.")
        : T("'{0}' is {1}", SelectedRelation!.Name, (SelectedRelation.IsAxis ? T("an axis relation: only axes are shown.") : T("a button relation: only buttons are shown.")));

    // "Did you mean: throttle" (relations search DidYouMean): one click searches that.
    [ObservableProperty]
    private string builderDidYouMean = string.Empty;

    public bool HasBuilderDidYouMean => BuilderDidYouMean.Length > 0;

    partial void OnBuilderDidYouMeanChanged(string value) => OnPropertyChanged(nameof(HasBuilderDidYouMean));

    [RelayCommand]
    private void UseBuilderDidYouMean()
    {
        if (BuilderDidYouMean.Length > 0)
            BuilderSearchText = BuilderDidYouMean;
    }

    // The rows grouped by game (default) or by the function they are (relations search FunctionGroups).
    [ObservableProperty]
    private bool builderGroupByFunction;

    partial void OnBuilderGroupByFunctionChanged(bool value) => RebuildBuilderSearchRows();

    // Function id -> name, and the order of the functions, from the last search.
    private readonly List<(string Id, string Name)> builderFunctionGroups = [];

    // Per game: how many actions the search found in all (relations search Groups Total).
    private readonly Dictionary<string, int> builderGameTotals = new(StringComparer.OrdinalIgnoreCase);

    // The relation's nodes changed: rows in it are marked, and its kind may now decide the search.
    private void OnBuilderNodesChanged()
    {
        // A search row that came into the relation (or left it) moves to (or from) the greyed group at the bottom.
        RefreshBuilderRowsInRelation();
        OnBuilderKindChanged();
        if (!string.Equals(builderLastSearchKind, BuilderEffectiveKind, StringComparison.Ordinal) && (BuilderSearchText ?? string.Empty).Trim().Length > 0)
            _ = DebouncedBuilderSearchAsync();
    }

    public bool HasBuilderSearchResults => BuilderSearchRows.Count > 0;

    public bool HasBuilderSearchPlanes => BuilderSearchPlanes.Count > 0;

    public int BuilderCheckedCount => allBuilderSearchResults.Count(r => r.IsChecked && r.CanCheck);

    public bool HasBuilderChecked => BuilderCheckedCount > 0;

    public string BuilderAddButtonLabel => IsBuilderReplacing
        ? T("Replace with the ticked ({0})", BuilderCheckedCount.ToString(CultureInfo.InvariantCulture))
        : SelectedRelation != null
        ? T("Add selected ({0})", BuilderCheckedCount.ToString(CultureInfo.InvariantCulture))
        : T("Create relation with {0}{1}", BuilderCheckedCount.ToString(CultureInfo.InvariantCulture), (BuilderCheckedCount == 1 ? " action" : " actions"));

    public string BuilderSearchHint => SelectedRelation != null
        ? T("Search every game for what '{0}' does (\"throttle\" also finds thrust and collective). Tick what belongs and press Add selected.", SelectedRelation.Name)
        : T("Search every game for what the new relation does (\"throttle\", \"flare\", \"gear\"). Tick what belongs and press Create relation.");

    // The empty box (an opened relation starts with it): where to start instead of an empty list.
    public bool ShowBuilderSearchStart => (BuilderSearchText ?? string.Empty).Trim().Length == 0;

    public bool ShowBuilderSearchHint => BuilderSearchStatus.Length == 0 && !ShowBuilderSearchStart && ShowExplanations;

    public string BuilderSearchStartText => SelectedRelation != null
        ? T("Type what to add: what it does or its name in the game (\"throttle\" also finds thrust and the collective). Without typing: the tabs Suggested for this relation (what JoyPro suggests for '{0}') and Catalog (everything a game has) above.", SelectedRelation.Name)
        : BuilderSearchHint;

    partial void OnBuilderSearchStatusChanged(string value) => OnPropertyChanged(nameof(ShowBuilderSearchHint));

    partial void OnBuilderSearchTextChanged(string value)
    {
        OnPropertyChanged(nameof(ShowBuilderSearchStart));
        OnPropertyChanged(nameof(ShowBuilderSearchHint));
        _ = DebouncedBuilderSearchAsync();
    }

    // ---- "Same meaning" on / off (2.6.2, docs/relation-builder.md "Same function and Related") ----

    // On: the rows found by what they do ("Same function") and the looser ones ("Related") are listed below the name
    // matches; off: only titles with every typed word. Remembered (ui-settings.json addActionsSameMeaning, null: on);
    // the same switch is in Settings > Relations. The catalog's filter follows it (its hits by what they do).
    [ObservableProperty]
    private bool builderShowSameMeaning = true;

    partial void OnBuilderShowSameMeaningChanged(bool value)
    {
        SaveUiSettings();
        RebuildBuilderSearchRows();
        UpdateBuilderSearchStatus();
        ApplyCatalogFilter();
    }

    [RelayCommand]
    private void ShowBuilderSameMeaning() => BuilderShowSameMeaning = true;

    // "Related (7)" is folded until opened (per search; a new query folds it again). Open by itself when nothing is
    // above it, so a search never shows only a folded header.
    private bool builderRelatedExpanded;

    [RelayCommand]
    private void ToggleBuilderRelated()
    {
        builderRelatedExpanded = !builderRelatedExpanded;
        RebuildBuilderSearchRows();
    }

    // Same meaning off, nothing new listed and rows the switch hides: said plainly, with one click to switch it on. No
    // callout when the only rows are the ones already in the relation, listed below (the status line says so; 2.6.3 tester:
    // "found nothing" while the actions are right there).
    public bool ShowBuilderNoNameMatches
    {
        get
        {
            if (BuilderShowSameMeaning || allBuilderSearchResults.Count == 0 || allBuilderSearchResults.Any(r => r.IsNameMatch && !r.IsInOpenRelation))
                return false;
            bool hiddenNew = allBuilderSearchResults.Any(r => !r.IsNameMatch && !r.IsInOpenRelation);
            bool listedInRelation = allBuilderSearchResults.Any(r => r.IsNameMatch && r.IsInOpenRelation);
            return hiddenNew || !listedInRelation;
        }
    }

    // The switch would list something more.
    public bool CanShowBuilderSameMeaning => allBuilderSearchResults.Any(r => !r.IsNameMatch);

    public string BuilderNoNameMatchesText
    {
        get
        {
            int inRelation = allBuilderSearchResults.Count(r => r.IsNameMatch && r.IsInOpenRelation);
            int hidden = allBuilderSearchResults.Count(r => !r.IsNameMatch && !r.IsInOpenRelation);
            int hiddenInRelation = allBuilderSearchResults.Count(r => !r.IsNameMatch && r.IsInOpenRelation);
            string count = hidden.ToString(CultureInfo.InvariantCulture);
            // Only rows of the relation, and the switch hides them.
            if (inRelation == 0 && hidden == 0)
                return hiddenInRelation == 1
                    ? T("No new actions: the 1 found by what it does is already in this relation, hidden because Same meaning is off.")
                    : T("No new actions: the {0} found by what they do are already in this relation, hidden because Same meaning is off.", hiddenInRelation.ToString(CultureInfo.InvariantCulture));
            // No name match anywhere the search looked (the filters may have narrowed that), only rows the switch hides.
            if (inRelation == 0)
                return T("No action found whose name has every word of \"{0}\".", builderLastSearchedQuery) + " " + (hidden == 1
                    ? T("1 found by what it does is hidden because Same meaning is off.")
                    : T("{0} found by what they do are hidden because Same meaning is off.", count));
            string found = inRelation == 1
                ? T("No new actions with every word of \"{0}\": the 1 found is already in this relation (see below).", builderLastSearchedQuery)
                : T("No new actions with every word of \"{0}\": the {1} found are already in this relation (see below).", builderLastSearchedQuery, inRelation.ToString(CultureInfo.InvariantCulture));
            return found + " " + (hidden == 1
                ? T("1 more found by what it does is hidden because Same meaning is off.")
                : T("{0} more found by what they do are hidden because Same meaning is off.", count));
        }
    }

    // The parts of the last search's status line (rebuilt when Same meaning is switched).
    private (int Total, List<string> Functions, int Games, string Kind) builderStatusParts = (0, [], 0, "any");

    // Reads a search row's section and reasons (relations search "Section", "Understood", ...; docs/relation-builder.md
    // "Same function and Related").
    private void ReadBuilderReason(BuilderSearchResultItem row, JsonElement item)
    {
        row.Query = (BuilderSearchText ?? string.Empty).Trim();
        row.Section = ReadJsonString(item, "Section");
        row.Understood = ReadJsonString(item, "Understood");
        row.UnderstoodBy = ReadJsonString(item, "UnderstoodBy");
        row.QueryTerm = ReadJsonString(item, "QueryTerm");
        row.ActionFunction = ReadJsonString(item, "ActionFunction");
        row.GameTerm = ReadJsonString(item, "GameTerm");
        row.RelatedBy = ReadJsonString(item, "RelatedBy");
        row.TitleWords = ReadStringArray(item, "TitleWords");
        row.CategoryWords = ReadStringArray(item, "CategoryWords");
        row.CloseWords = ReadStringArray(item, "CloseWords");
        row.MissingWords = ReadStringArray(item, "MissingWords");
    }

    partial void OnBuilderKindFilterChanged(string value)
    {
        OnBuilderKindChanged();
        _ = SearchBuilderActionsAsync();
    }

    private void OnBuilderKindChanged()
    {
        OnPropertyChanged(nameof(BuilderEffectiveKind));
        OnPropertyChanged(nameof(IsBuilderKindAny));
        OnPropertyChanged(nameof(IsBuilderKindAxis));
        OnPropertyChanged(nameof(IsBuilderKindButton));
        OnPropertyChanged(nameof(CanChangeBuilderKind));
        OnPropertyChanged(nameof(BuilderKindHint));
        CatalogFollowKind();
    }

    // The open relation changed: its kind decides what the search shows.
    private async Task RefreshBuilderSearchForKindAsync()
    {
        OnBuilderKindChanged();
        if ((BuilderSearchText ?? string.Empty).Trim().Length > 0)
            await SearchBuilderActionsAsync();
    }

    [RelayCommand]
    private void SetBuilderKind(string? kind)
    {
        if (!CanChangeBuilderKind)
            return;
        BuilderKindFilter = kind is "axis" or "button" ? kind : "any";
    }

    partial void OnBuilderPlaneFilterTextChanged(string value) => RebuildBuilderPlaneOptions();

    // The query whose results the list shows (tests wait for it).
    private string builderLastSearchedQuery = string.Empty;

    internal string BuilderLastSearchedQueryForTests => builderLastSearchedQuery;

    private async Task DebouncedBuilderSearchAsync()
    {
        int version = ++builderSearchVersion;
        await Task.Delay(300);
        if (version == builderSearchVersion)
            await SearchBuilderActionsAsync();
    }

    // The aircraft of every game JoyPro has a list for, filtered by the typed text.
    private void RebuildBuilderPlaneOptions()
    {
        // Only a loaded catalog: while it loads in the background its dictionary is being filled (reading it then threw
        // "Collection was modified"); opening the picker waits for it and lists the aircraft.
        if (!dbNodeCatalogLoaded)
            return;
        string filter = (BuilderPlaneFilterText ?? string.Empty).Trim();
        IEnumerable<string> planes = dbNodeCatalogByGame
            .SelectMany(p => p.Value.Select(e => e.Plane))
            .Where(p => p.Length > 0 && !BuilderSearchPlanes.Contains(p, StringComparer.OrdinalIgnoreCase))
            .Where(p => filter.Length == 0 || p.Contains(filter, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
            .Take(60);
        BuilderPlaneOptions.Clear();
        foreach (string plane in planes)
            BuilderPlaneOptions.Add(plane);
    }

    [RelayCommand]
    private async Task OpenBuilderPlanePickerAsync()
    {
        await EnsureDbNodeCatalogLoadedAsync();
        RebuildBuilderPlaneOptions();
    }

    [RelayCommand]
    private async Task AddBuilderSearchPlaneAsync(string? plane)
    {
        if (string.IsNullOrWhiteSpace(plane) || BuilderSearchPlanes.Contains(plane, StringComparer.OrdinalIgnoreCase))
            return;
        BuilderSearchPlanes.Add(plane.Trim());
        OnPropertyChanged(nameof(HasBuilderSearchPlanes));
        RebuildBuilderPlaneOptions();
        if (BuilderSearchText.Trim().Length > 0)
            await SearchBuilderActionsAsync();
    }

    [RelayCommand]
    private async Task RemoveBuilderSearchPlaneAsync(string? plane)
    {
        if (plane == null || !BuilderSearchPlanes.Remove(plane))
            return;
        OnPropertyChanged(nameof(HasBuilderSearchPlanes));
        RebuildBuilderPlaneOptions();
        if (BuilderSearchText.Trim().Length > 0)
            await SearchBuilderActionsAsync();
    }

    // engine relations search over every game. It needs no profile (the profile only marks what relations use a row).
    // Without a ticked game chip: the best rows of every game (--per-game); with chips: every row of those games, the
    // chips stay as they were. Ticks survive a new search when the same action comes back.
    [RelayCommand]
    internal async Task SearchBuilderActionsAsync()
    {
        int version = ++builderSearchVersion;
        string query = (BuilderSearchText ?? string.Empty).Trim();
        if (query.Length == 0)
        {
            // The chosen games stay (without numbers: nothing was searched).
            builderGameTotals.Clear();
            builderChipsSearchKey = string.Empty;
            builderLastSearchedQuery = string.Empty;
            SetBuilderSearchResults([], rebuildChips: true);
            BuilderSearchStatus = string.Empty;
            BuilderDidYouMean = string.Empty;
            return;
        }
        List<string> games = BuilderActiveChosenGames;
        List<string> filters = [];
        if (BuilderSearchPlanes.Count > 0)
            filters.AddRange(["--plane", string.Join("|", BuilderSearchPlanes)]);
        string kind = BuilderEffectiveKind;
        builderLastSearchKind = kind;
        if (kind == "axis")
            filters.Add("--axis");
        else if (kind == "button")
            filters.Add("--button");
        List<string> args = ["relations", "search", query];
        if (games.Count > 0)
            args.AddRange(["--game", string.Join("|", games)]);
        args.AddRange(filters);
        List<string> everyGame = ["--limit", BuilderSearchLimitAll.ToString(CultureInfo.InvariantCulture), "--per-game", BuilderSearchPerGame.ToString(CultureInfo.InvariantCulture)];
        args.AddRange(games.Count > 0 ? ["--limit", BuilderSearchLimit.ToString(CultureInfo.InvariantCulture)] : everyGame);
        string chipsKey = query + "\u0001" + kind + "\u0001" + string.Join("|", BuilderSearchPlanes);
        IsBuilderSearching = true;
        try
        {
            // Chips on and a new search: the numbers of every game (and whether another game has it) first.
            bool newChips = games.Count == 0 || !string.Equals(chipsKey, builderChipsSearchKey, StringComparison.Ordinal);
            if (games.Count > 0 && newChips)
            {
                EngineCommandResult? counts = await RunEngineAsync([.. new[] { "relations", "search", query }, .. filters, .. everyGame], includeProfile: HasProfile, mutatesProfile: false,
                    busyLabel: N("Searching every game..."), forceText: false, background: true, stillWanted: () => version == builderSearchVersion);
                if (version != builderSearchVersion)
                    return;
                builderGameTotals.Clear();
                if (counts is { ExitCode: 0 })
                    ReadBuilderGameTotals(counts.StandardOutput);
            }
            EngineCommandResult? result = await RunEngineAsync(args, includeProfile: HasProfile, mutatesProfile: false, busyLabel: N("Searching every game..."), forceText: false, background: true,
                stillWanted: () => version == builderSearchVersion);
            if (version != builderSearchVersion)
                return;
            if (result == null)
            {
                SetBuilderSearchResults([], rebuildChips: newChips);
                BuilderSearchStatus = T("The search could not run: {0}", StatusText);
                return;
            }
            if (result.ExitCode != 0)
            {
                SetBuilderSearchResults([], rebuildChips: newChips);
                BuilderSearchStatus = result.StandardError.Trim();
                return;
            }
            int total = 0;
            List<string> functions = [];
            List<BuilderSearchResultItem> found = [];
            string didYouMean = string.Empty;
            builderFunctionGroups.Clear();
            if (games.Count == 0)
                builderGameTotals.Clear();
            try
            {
                using JsonDocument doc = JsonDocument.Parse(ExtractJsonPayload(result.StandardOutput));
                JsonElement root = doc.RootElement;
                total = root.TryGetProperty("Total", out JsonElement t) && t.ValueKind == JsonValueKind.Number ? t.GetInt32() : 0;
                functions = ReadStringArray(root, "Functions");
                didYouMean = ReadJsonString(root, "DidYouMean");
                if (root.TryGetProperty("FunctionGroups", out JsonElement functionGroups) && functionGroups.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement group in functionGroups.EnumerateArray())
                        builderFunctionGroups.Add((ReadJsonString(group, "Function"), ReadJsonString(group, "Name")));
                }
                if (games.Count == 0)
                    ReadBuilderGameTotals(root);
                if (root.TryGetProperty("Results", out JsonElement list) && list.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement item in list.EnumerateArray())
                    {
                        BuilderSearchResultItem hit = ParseBuilderSearchHit(item);
                        // Hidden games (Settings > Games) are not offered: no rows, no game chip.
                        if (!IsGameHidden(hit.Game))
                            found.Add(hit);
                    }
                }
            }
            catch (JsonException)
            {
                BuilderSearchStatus = T("Could not read the search result.");
            }
            // A new query (or other filters) folds every game again; the same query keeps what was expanded.
            string searchKey = query + "\u0001" + kind + "\u0001" + string.Join("|", BuilderSearchPlanes);
            if (!string.Equals(searchKey, builderExpandedSearchKey, StringComparison.Ordinal))
            {
                builderExpandedGames.Clear();
                builderExpandedSearchKey = searchKey;
                builderRelatedExpanded = false;
            }
            // Ticks (and changed aircraft ticks) stay on the actions that come back.
            KeepBuilderTicks(allBuilderSearchResults, found);
            BuilderDidYouMean = string.Equals(didYouMean, query, StringComparison.OrdinalIgnoreCase) ? string.Empty : didYouMean;
            builderLastSearchedQuery = query;
            builderChipsSearchKey = chipsKey;
            SetBuilderSearchResults(found, rebuildChips: newChips);
            // The same query again: the games the user expanded show all their rows again.
            if (builderExpandedGames.Count > 0)
                await ExpandBuilderGamesAsync(builderExpandedGames.ToList());
            builderStatusParts = (total, functions, games.Count, kind);
            UpdateBuilderSearchStatus();
        }
        finally
        {
            if (version == builderSearchVersion)
                IsBuilderSearching = false;
        }
    }

    // Per game: how many actions the search found in all (relations search "Groups").
    private void ReadBuilderGameTotals(string output)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(ExtractJsonPayload(output));
            ReadBuilderGameTotals(doc.RootElement);
        }
        catch (JsonException)
        {
            // Without numbers the chips still show the chosen games.
        }
    }

    private void ReadBuilderGameTotals(JsonElement root)
    {
        if (!root.TryGetProperty("Groups", out JsonElement gameGroups) || gameGroups.ValueKind != JsonValueKind.Array)
            return;
        foreach (JsonElement group in gameGroups.EnumerateArray())
            builderGameTotals[ReadJsonString(group, "Game")] = group.TryGetProperty("Total", out JsonElement gt) && gt.ValueKind == JsonValueKind.Number ? gt.GetInt32() : 0;
    }

    // The line above the list: what can be added (the actions already in the open relation named apart, greyed at the
    // bottom), in how many games, what the words were understood as. With Same meaning off the numbers are the rows listed
    // (never "11 actions" with nothing below), and what the switch hides is named at the end.
    private void UpdateBuilderSearchStatus()
    {
        OnPropertyChanged(nameof(ShowBuilderNoNameMatches));
        OnPropertyChanged(nameof(CanShowBuilderSameMeaning));
        OnPropertyChanged(nameof(BuilderNoNameMatchesText));
        string query = builderLastSearchedQuery;
        if (query.Length == 0 || !string.Equals(query, (BuilderSearchText ?? string.Empty).Trim(), StringComparison.Ordinal))
            return;
        (int total, List<string> functions, int tickedGames, string kind) = builderStatusParts;
        bool sameMeaning = BuilderShowSameMeaning;
        List<BuilderSearchResultItem> offered = allBuilderSearchResults.Where(r => !r.IsInOpenRelation && (sameMeaning || r.IsNameMatch)).ToList();
        int already = allBuilderSearchResults.Count(r => r.IsInOpenRelation && (sameMeaning || r.IsNameMatch));
        int hidden = sameMeaning ? 0 : allBuilderSearchResults.Count(r => !r.IsInOpenRelation && !r.IsNameMatch);
        int hiddenInRelation = sameMeaning ? 0 : allBuilderSearchResults.Count(r => r.IsInOpenRelation && !r.IsNameMatch);
        int gameCount = offered.Select(r => r.Game).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        // Only rows of the relation are listed, and nothing new is hidden: no callout, this line says it.
        bool onlyInRelation = offered.Count == 0 && already > 0 && hidden == 0;
        string understood = (already > 0 && !onlyInRelation ? T(" + {0} already in this relation", already.ToString(CultureInfo.InvariantCulture)) : string.Empty) +
                            (functions.Count > 0 ? T(" · understood as {0}", string.Join(", ", functions.Take(4))) : string.Empty) +
                            (hidden > 0 ? T(" · {0} with the same meaning hidden (Same meaning is off)", hidden.ToString(CultureInfo.InvariantCulture)) : string.Empty) +
                            (hiddenInRelation > 0 ? T(" · {0} more in this relation hidden", hiddenInRelation.ToString(CultureInfo.InvariantCulture)) : string.Empty);
        // The engine's total counts the rows in the relation and the ones the switch hides: "of n" only with the switch on.
        total = sameMeaning ? Math.Max(0, total - already) : 0;
        BuilderSearchStatus = allBuilderSearchResults.Count == 0
            ? T("Nothing found for \"{0}\"{1}{2}{3}. Try other words: what it does, or its name in the game.", query, (BuilderSearchPlanes.Count > 0 ? T(" with these aircraft") : string.Empty), (kind != "any" ? T(" among the {0}{1}", kind, (kind == "axis" ? "es" : "s")) : string.Empty), (tickedGames > 0 ? T(" in the ticked games") : string.Empty))
            : onlyInRelation
                ? (already == 1
                    ? T("No new actions: the 1 found is already in this relation (see below)")
                    : T("No new actions: the {0} found are already in this relation (see below)", already.ToString(CultureInfo.InvariantCulture))) + understood
            : offered.Count == 0
                ? T("No new actions") + understood
                : T("{0}{1}{2} in {3}{4}{5}", offered.Count.ToString(CultureInfo.InvariantCulture), (total > offered.Count ? T(" of {0}", total.ToString(CultureInfo.InvariantCulture)) : string.Empty), (offered.Count == 1 ? " action" : " actions"), gameCount.ToString(CultureInfo.InvariantCulture), (gameCount == 1 ? " game" : " games"), understood);
    }

    private void SetBuilderSearchResults(List<BuilderSearchResultItem> found, bool rebuildChips)
    {
        foreach (BuilderSearchResultItem item in allBuilderSearchResults)
            item.PropertyChanged -= OnBuilderSearchRowChanged;
        allBuilderSearchResults.Clear();
        allBuilderSearchResults.AddRange(found);
        foreach (BuilderSearchResultItem item in allBuilderSearchResults)
            item.PropertyChanged += OnBuilderSearchRowChanged;
        if (rebuildChips)
        {
            foreach (BuilderGameChip chip in BuilderSearchGames)
                chip.PropertyChanged -= OnBuilderSearchGameChanged;
            BuilderSearchGames.Clear();
            BuilderSearchGamesTop.Clear();
            BuilderSearchGamesMore.Clear();
            // Every game the search found (also the ones the chosen chips leave out of the list), and the chosen games even
            // when the search found nothing there: they come first, so they are never hidden under "more games".
            Dictionary<string, int> counts = new(StringComparer.OrdinalIgnoreCase);
            foreach (IGrouping<string, BuilderSearchResultItem> game in allBuilderSearchResults.GroupBy(r => r.Game, StringComparer.OrdinalIgnoreCase))
                counts[game.Key] = game.Count();
            foreach (KeyValuePair<string, int> total in builderGameTotals.Where(t => t.Value > 0 && !IsGameHidden(t.Key)))
                counts[total.Key] = total.Value;
            List<string> chosen = BuilderActiveChosenGames;
            foreach (string game in chosen.Where(g => !counts.ContainsKey(g)))
                counts[game] = 0;
            foreach (KeyValuePair<string, int> game in counts.OrderByDescending(g => chosen.Contains(g.Key, StringComparer.OrdinalIgnoreCase)).ThenByDescending(g => g.Value)
                         .ThenBy(g => DisplayText.Game(g.Key), StringComparer.OrdinalIgnoreCase))
            {
                BuilderGameChip chip = new(game.Key, game.Value) { IsSelected = chosen.Contains(game.Key, StringComparer.OrdinalIgnoreCase) };
                chip.PropertyChanged += OnBuilderSearchGameChanged;
                BuilderSearchGames.Add(chip);
                if (BuilderSearchGamesTop.Count < BuilderGameChipsShown)
                    BuilderSearchGamesTop.Add(chip);
                else
                    BuilderSearchGamesMore.Add(chip);
            }
            OnPropertyChanged(nameof(HasMoreBuilderSearchGames));
            OnPropertyChanged(nameof(BuilderMoreGamesLabel));
        }
        MarkBuilderRowsInRelation();
        RebuildBuilderSearchRows();
        OnBuilderChosenGamesChanged();
    }

    // A game chip: remembered, and the search runs again for the ticked games (all their rows), or for every game.
    private void OnBuilderSearchGameChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(BuilderGameChip.IsSelected) || sender is not BuilderGameChip chip)
            return;
        builderChosenGames.RemoveAll(g => string.Equals(g, chip.GameId, StringComparison.OrdinalIgnoreCase));
        if (chip.IsSelected)
            builderChosenGames.Add(chip.GameId);
        SaveUiSettings();
        OnBuilderChosenGamesChanged();
        _ = SearchBuilderActionsAsync();
    }

    private void OnBuilderSearchRowChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(BuilderSearchResultItem.IsChecked) or nameof(BuilderSearchResultItem.IsInOpenRelation))
            OnBuilderCheckedChanged();
    }

    private void OnBuilderCheckedChanged()
    {
        OnPropertyChanged(nameof(BuilderCheckedCount));
        OnPropertyChanged(nameof(HasBuilderChecked));
        OnPropertyChanged(nameof(BuilderAddButtonLabel));
    }

    // Three sections (docs/relation-builder.md "Same function and Related") - "Name has every word" (titles with every
    // typed word), "Same function" (actions of the function the words were read as) and "Related" (looser links, folded
    // until opened) - each with a header per game (or per function) and its rows; at most BuilderRowsShown rows. A
    // section stays above the next in every sort and grouping: the sort levels order the rows within a section (a "Game"
    // level with the title as its tie-break put "Exterior Lights Master" above "MASTER RESET" for "master reset"). Same
    // meaning off: only the name matches.
    private static readonly string[] BuilderSectionKinds = ["name", "function", "related"];

    private void RebuildBuilderSearchRows()
    {
        EnsureActionSorts();
        List<object> next = [];
        int budget = BuilderRowsShown;
        bool filtered = BuilderSearchGames.Any(c => c.IsSelected);
        bool sameMeaning = BuilderShowSameMeaning;
        // Actions already in the open relation are not offered at their rank: greyed, without a tick box, in a group of
        // their own at the bottom (after every action that can be added).
        List<BuilderSearchResultItem> addable = allBuilderSearchResults.Where(r => !r.IsInOpenRelation && (sameMeaning || r.IsNameMatch)).ToList();
        List<BuilderSearchResultItem> inRelation = allBuilderSearchResults.Where(r => r.IsInOpenRelation && (sameMeaning || r.IsNameMatch)).ToList();
        // "Related" opens by itself when nothing is above it.
        bool relatedOpen = builderRelatedExpanded || addable.All(r => r.IsRelated);
        bool Shown(string kind) => kind != "related" || relatedOpen;
        // Per section: its headers and rows, in order.
        Dictionary<string, List<object>> sections = BuilderSectionKinds.ToDictionary(k => k, _ => new List<object>());
        if (BuilderGroupByFunction)
        {
            List<string> order = builderFunctionGroups.Select(g => g.Name).Where(n => n.Length > 0).ToList();
            foreach (string kind in BuilderSectionKinds)
            {
                foreach (IGrouping<string, BuilderSearchResultItem> function in addable.Where(r => r.SectionKind == kind)
                             .GroupBy(r => r.FunctionName.Length > 0 ? r.FunctionName : "Other matches", StringComparer.OrdinalIgnoreCase)
                             .OrderBy(g => order.IndexOf(g.Key) is int i && i >= 0 ? i : int.MaxValue).ThenByDescending(g => g.Count()))
                {
                    List<BuilderSearchResultItem> rows = function.ToList();
                    int take = Math.Max(Math.Min(rows.Count, 6), Math.Min(rows.Count, budget));
                    List<BuilderSearchResultItem> shown = SortBuilderRows(rows.Take(take));
                    if (Shown(kind))
                        budget = Math.Max(0, budget - shown.Count);
                    sections[kind].Add(new BuilderSearchGroupItem(string.Empty, shown, rows.Count - shown.Count, function.Key));
                    sections[kind].AddRange(shown);
                }
            }
        }
        else
        {
            IEnumerable<IGrouping<string, BuilderSearchResultItem>> gameGroups = addable.GroupBy(r => r.Game, StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(g => builderGameTotals.TryGetValue(g.Key, out int all) && all > 0 ? all : g.Count()).ThenBy(g => DisplayText.Game(g.Key), StringComparer.OrdinalIgnoreCase);
            // A first sort level "Game" orders the games by name; otherwise the games with the most matches come first.
            if (BuilderSearchSort.PrimaryKey == "game")
                gameGroups = BuilderSearchSort.PrimaryDescending
                    ? gameGroups.OrderByDescending(g => DisplayText.Game(g.Key), Comparer<string>.Create(ListSortRow.Natural))
                    : gameGroups.OrderBy(g => DisplayText.Game(g.Key), Comparer<string>.Create(ListSortRow.Natural));
            foreach (IGrouping<string, BuilderSearchResultItem> game in gameGroups)
            {
                // The game's rows section by section (in the engine's order), so a capped game shows its name matches
                // first.
                List<BuilderSearchResultItem> rows = BuilderSectionKinds.SelectMany(k => game.Where(r => r.SectionKind == k)).ToList();
                bool expanded = builderExpandedGames.Contains(game.Key);
                // An expanded game shows every row it has; the others their best rows: every game at least a few, the
                // big ones share what is left (without a ticked game chip at most BuilderSearchPerGame); "Show n more"
                // loads the rest.
                int take = Math.Max(Math.Min(rows.Count, 6), Math.Min(rows.Count, budget));
                if (expanded)
                    take = rows.Count;
                else if (!filtered)
                    take = Math.Min(take, Math.Max(BuilderSearchPerGame, Math.Min(rows.Count, 6)));
                List<BuilderSearchResultItem> best = rows.Take(take).ToList();
                budget = Math.Max(0, budget - best.Count(r => Shown(r.SectionKind)));
                int known = 0;
                int inThisRelation = allBuilderSearchResults.Count(r => r.IsInOpenRelation && string.Equals(r.Game, game.Key, StringComparison.OrdinalIgnoreCase));
                int all = sameMeaning && !filtered && builderGameTotals.TryGetValue(game.Key, out known) && known - inThisRelation > rows.Count ? known - inThisRelation : rows.Count;
                int hidden = Math.Max(0, all - best.Count);
                // The best matches are shown (and "Show n more" loads the rest); the sort levels order what is shown
                // within each section. "Show more" sits on the game's last header in view.
                List<(string Kind, List<BuilderSearchResultItem> Rows)> parts = BuilderSectionKinds
                    .Select(k => (k, SortBuilderRows(best.Where(r => r.SectionKind == k)))).Where(p => p.Item2.Count > 0).ToList();
                string lastInView = parts.Where(p => Shown(p.Kind)).Select(p => p.Kind).LastOrDefault() ?? string.Empty;
                foreach ((string kind, List<BuilderSearchResultItem> part) in parts)
                {
                    bool last = kind == lastInView;
                    sections[kind].Add(new BuilderSearchGroupItem(game.Key, part, last ? hidden : 0) { IsExpanded = last && expanded });
                    sections[kind].AddRange(part);
                }
            }
        }
        foreach (string kind in BuilderSectionKinds)
        {
            if (sections[kind].Count == 0)
                continue;
            next.Add(new BuilderSearchSectionItem(kind, addable.Count(r => r.SectionKind == kind), Shown(kind)));
            if (Shown(kind))
                next.AddRange(sections[kind]);
        }
        if (inRelation.Count > 0)
        {
            next.Add(BuilderSearchGroupItem.InRelation(inRelation));
            next.AddRange(inRelation);
        }
        builderShownInRelation = inRelation.Count;
        BuilderSearchRows.ReplaceAll(next);
        OnPropertyChanged(nameof(CanExpandAllBuilderGames));
        OnPropertyChanged(nameof(CanCollapseAllBuilderGames));
        OnPropertyChanged(nameof(HasBuilderSearchResults));
        OnPropertyChanged(nameof(ShowBuilderNoNameMatches));
        OnPropertyChanged(nameof(CanShowBuilderSameMeaning));
        OnPropertyChanged(nameof(BuilderNoNameMatchesText));
        OnBuilderCheckedChanged();
    }

    // How many rows of the search are already in the open relation (shown greyed at the bottom).
    private int builderShownInRelation;

    private List<BuilderSearchResultItem> SortBuilderRows(IEnumerable<BuilderSearchResultItem> rows) =>
        BuilderSearchSort.HasLevels ? BuilderSearchSort.Sort(rows, r => SortRowOfAction(r)).ToList() : rows.ToList();

    // Rows whose every aircraft is in the open relation are shown as "already in this relation"; a row with some of them
    // says how many (BuilderSearchResultItem.MarkInOpenRelation).
    // The rows' marks after the open relation changed; a search row that came into the relation (or left it) moves to
    // (or from) the greyed group at the bottom.
    private void RefreshBuilderRowsInRelation()
    {
        if (MarkBuilderRowsInRelation())
            RebuildBuilderSearchRows();
    }

    // True when a row of the search came into the open relation or left it.
    private bool MarkBuilderRowsInRelation()
    {
        bool changed = false;
        Dictionary<string, HashSet<string>> present = new(StringComparer.OrdinalIgnoreCase);
        if (SelectedRelation != null)
        {
            foreach (RelationNodeItem node in RelationNodes)
            {
                string key = node.Game + "|" + node.Id;
                if (!present.TryGetValue(key, out HashSet<string>? planes))
                    present[key] = planes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string plane in node.ActivePlanesText.Split(',').Select(p => p.Trim()).Where(p => p.Length > 0))
                    planes.Add(plane);
                if (node.Game != "DCS")
                    planes.Add(node.Game);
            }
        }
        string open = SelectedRelation?.Name ?? string.Empty;
        foreach (BuilderSearchResultItem row in allBuilderSearchResults.Concat(CatalogRows()))
        {
            row.OpenRelationName = open;
            bool before = row.IsInOpenRelation;
            present.TryGetValue(row.Game + "|" + row.Id, out HashSet<string>? planes);
            // All of the row's aircraft: greyed at the bottom. Some of them: it stays addable, says how many are in and
            // offers only the others.
            bool inside = row.MarkInOpenRelation(planes);
            if (before != inside && allBuilderSearchResults.Contains(row))
                changed = true;
            if (inside)
                row.IsChecked = false;
        }
        OnBuilderCheckedChanged();
        return changed;
    }

    [RelayCommand]
    private void ClearBuilderChecks()
    {
        foreach (BuilderSearchResultItem row in allBuilderSearchResults)
            row.IsChecked = false;
    }

    [RelayCommand]
    private void CheckAllShownBuilderResults()
    {
        foreach (BuilderSearchResultItem row in BuilderSearchRows.OfType<BuilderSearchResultItem>().Where(r => r.CanCheck))
            row.IsChecked = true;
    }

    // "Add selected": every ticked row into the open relation, or a new relation (named in the name box, else after the
    // first ticked action) that starts with them.
    [RelayCommand]
    internal async Task AddCheckedBuilderResultsAsync()
    {
        List<BuilderSearchResultItem> chosen = allBuilderSearchResults.Where(r => r.IsChecked && r.CanCheck).ToList();
        if (IsBuilderReplacing)
        {
            await ReplaceWithBuilderRowsAsync(chosen);
            return;
        }
        await AddBuilderRowsAsync(chosen, text => BuilderSearchStatus = text, seedSearch: false);
    }

    // Ticked rows (of the search or of the catalog) into the open relation, or a new relation with them.
    private async Task<bool> AddBuilderRowsAsync(List<BuilderSearchResultItem> chosen, Action<string> setStatus, bool seedSearch)
    {
        if (chosen.Count == 0)
        {
            setStatus(T("Tick the actions to add first."));
            return false;
        }
        if (SelectedRelation != null && chosen.Any(c => c.IsAxis != SelectedRelation.IsAxis))
        {
            setStatus(T("'{0}' is {1}, or make a new relation for them (New relation).", SelectedRelation.Name, (SelectedRelation.IsAxis ? "an axis relation; untick the buttons" : "a button relation; untick the axes")));
            return false;
        }
        if (SelectedRelation != null)
        {
            List<string> options = [];
            foreach (BuilderSearchResultItem item in chosen)
            {
                options.Add("--add");
                options.Add(item.NodeSpec);
            }
            string relation = SelectedRelation.Name;
            if (await ApplyToBuilderRelationAsync(options, T("Adding {0} actions to '{1}'...", chosen.Count.ToString(CultureInfo.InvariantCulture), relation),
                    T("{0}{1} added to '{2}' ({3}).", chosen.Count.ToString(CultureInfo.InvariantCulture), (chosen.Count == 1 ? " action" : " actions"), relation, GameCountsText(chosen)), fromSuggestions: false))
            {
                foreach (BuilderSearchResultItem item in chosen)
                    item.IsChecked = false;
                return true;
            }
            return false;
        }
        if (chosen.Select(c => c.IsAxis).Distinct().Count() > 1)
        {
            setStatus(T("A relation holds axes or buttons, not both: untick one kind (or use the Axes / Buttons filter)."));
            return false;
        }
        string typed = (RelationNameInput ?? string.Empty).Trim();
        if (typed.Length > 0 && RelationNameExists(typed))
        {
            setStatus(T("A relation named '{0}' exists already: pick another name, or open it on the left.", typed));
            return false;
        }
        string name = typed.Length > 0 ? typed : UniqueRelationName(RelationNameFromTitle(chosen[0].Title));
        List<string> args = ["relations", "add", name, chosen[0].IsAxis ? "--axis" : "--button"];
        foreach (BuilderSearchResultItem item in chosen)
            args.AddRange(["--node", item.NodeSpec]);
        EngineCommandResult? result = await RunEngineAsync(args, includeProfile: true, mutatesProfile: true, busyLabel: "Creating relation '" + name + "'...");
        if (result == null || result.ExitCode != 0)
        {
            setStatus(T("Could not create '{0}': {1}", name, (result?.StandardError.Trim() ?? string.Empty)));
            return false;
        }
        RelationNameInput = string.Empty;
        ShowNewRelationForm = false;
        foreach (BuilderSearchResultItem item in chosen)
            item.IsChecked = false;
        // The search that found its actions stays (its rows now show "already in this relation").
        await OpenBuilderRelationAsync(name, seedSearch: seedSearch);
        StatusText = T("Relation '{0}' created with {1}{2} ({3}). Ctrl+Z undoes it.", name, chosen.Count.ToString(CultureInfo.InvariantCulture), (chosen.Count == 1 ? " action" : " actions"), GameCountsText(chosen));
        return true;
    }

    // "DCS 12 aircraft, IL-2 1, Star Citizen 2"
    private static string GameCountsText(IEnumerable<BuilderSearchResultItem> rows) =>
        string.Join(", ", rows.GroupBy(r => r.Game, StringComparer.OrdinalIgnoreCase)
            .Select(g => (Game: g.Key, Count: g.Key == "DCS" ? g.SelectMany(r => r.Planes).Distinct(StringComparer.OrdinalIgnoreCase).Count() : g.Count()))
            .OrderByDescending(g => g.Count)
            .Select(g => DisplayText.Game(g.Game) + " " + g.Count.ToString(CultureInfo.InvariantCulture) + (g.Game == "DCS" ? " aircraft" : string.Empty)));

    // Reloads the list and opens the relation (its actions and suggestions loaded here, not twice by the selection hook).
    // seedSearch: Add actions starts empty, not with the previous relation's words.
    private async Task OpenBuilderRelationAsync(string name, bool seedSearch = true)
    {
        suppressRelationAutoLoad = true;
        try
        {
            RelationSearchText = string.Empty;
            await RefreshRelationsAsync();
            // The filters would hide it: they stay, it is listed as long as it is open.
            if (RelationHiddenByFilter(name))
                ShowRelationDespiteFilter(name);
            SelectedRelation = Relations.FirstOrDefault(r => string.Equals(r.Name, name, StringComparison.Ordinal))
                               ?? Relations.FirstOrDefault(r => string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            suppressRelationAutoLoad = false;
        }
        if (SelectedRelation != null)
        {
            BuilderRenameText = SelectedRelation.Name;
            if (seedSearch)
                StartBuilderSearchEmpty();
            await ShowRelationAsync(SelectedRelation.Name);
            RefreshBuilderRowsInRelation();
            await LoadBuilderSuggestionsAsync(SelectedRelation.Name);
            _ = EnsureBuilderLlmStatusAsync();
        }
        OnBuilderKindChanged();
        OnBuilderLayoutChanged();
    }

    internal static string RelationNameFromTitle(string title)
    {
        string text = (title ?? string.Empty).Trim();
        // DCS prefixes ("29Fulcrum:Inp:", "Input.Generic.") say nothing to a person.
        int colon = text.LastIndexOf(':');
        if (colon > 0 && colon < text.Length - 1 && !text.Contains(' ', StringComparison.Ordinal))
            text = text[(colon + 1)..];
        text = text.Replace('_', ' ').Trim();
        return text.Length == 0 ? T("New relation") : text.Length > 60 ? text[..60].Trim() : text;
    }

    private string UniqueRelationName(string name)
    {
        if (!RelationNameExists(name))
            return name;
        for (int i = 2; i < 1000; i++)
        {
            string candidate = name + " (" + i.ToString(CultureInfo.InvariantCulture) + ")";
            if (!RelationNameExists(candidate))
                return candidate;
        }
        return name + " " + Guid.NewGuid().ToString("N")[..6];
    }

    [RelayCommand]
    private void StartNewBuilderRelation()
    {
        CloseRelationTools();
        SelectedRelation = null;
        ShowNewRelationForm = true;
        SetBuilderPanel(BuilderPanelKind.Add);
        RefreshBuilderRowsInRelation();
        OnBuilderKindChanged();
        NewRelationFormRequested?.Invoke(this, EventArgs.Empty);
    }

    // ---------------------------------------------------------------------------------------------------------
    // The JoyPro assistant (engine relations assistant)
    // ---------------------------------------------------------------------------------------------------------

    public ObservableCollection<AssistantMessageItem> AssistantMessages { get; } = [];

    [ObservableProperty]
    private string assistantInput = string.Empty;

    [ObservableProperty]
    private bool isAssistantRunning;

    // The relation "Expand with AI" works on (empty: the whole profile).
    [ObservableProperty]
    private string assistantContextRelation = string.Empty;

    // The model can be used (llm status Ready): switched on, downloaded or the user's own llama.cpp found.
    [ObservableProperty]
    private bool llmReady;

    public bool HasAssistantMessages => AssistantMessages.Count > 0;

    public bool HasAssistantContext => AssistantContextRelation.Length > 0;

    // A model that is running right now (the AI chip says "loaded") is ready too, so the hint never contradicts the chip.
    public bool IsBuilderChatAvailable => LlmEnabled && (LlmReady || llmSnapshot.Running);

    public string AssistantModeText => IsBuilderChatAvailable
        ? T("Local AI model ready{0}: say it in your own words. It runs on this PC only.", (SelectedLlmModel != null && !IsLlmUsingLocal ? " (" + SelectedLlmModel.Label + ")" : IsLlmUsingLocal ? T(" (your own model)") : string.Empty))
        : LlmEnabled
            ? T("The local AI model is switched on but not ready, so JoyPro uses its offline brain: simple commands only (see the examples).")
            : T("Offline brain: simple commands like \"Throttle ALL: all throttle axes\". Free sentences need the optional local AI model.");

    public string AssistantPlaceholder => HasAssistantContext
        ? T("What should '{0}' also hold, or lose? Explain your logic...", AssistantContextRelation)
        : IsBuilderChatAvailable
            ? T("e.g. Add all inputs that bind thrust to one axis into one relation called Throttle ALL, including collectives")
            : T("e.g. Throttle ALL: all throttle axes");

    public IReadOnlyList<string> AssistantExamples => HasAssistantContext
        ? (IsBuilderChatAvailable
            ? ["Suggest what else fits here and add it", "Add the helicopter collectives", "Remove everything that is not an engine throttle"]
            : ["add the collectives", "remove War Thunder", "rename to " + AssistantContextRelation + " ALL"])
        : (IsBuilderChatAvailable
            ? ["Add all inputs that bind all thrust to one axis into one relation called Throttle ALL, including collectives and spaceship forward/backward thrusters",
               "Make a relation Flares with the flare release of every aircraft and game"]
            : ["Throttle ALL: all throttle axes", "Flares: flare release", "Gear: landing gear toggle"]);

    partial void OnLlmReadyChanged(bool value) => OnAssistantModeChanged();

    partial void OnAssistantContextRelationChanged(string value)
    {
        OnPropertyChanged(nameof(HasAssistantContext));
        OnAssistantModeChanged();
    }

    private void OnAssistantModeChanged()
    {
        OnPropertyChanged(nameof(IsBuilderChatAvailable));
        OnPropertyChanged(nameof(AssistantModeText));
        OnPropertyChanged(nameof(AssistantPlaceholder));
        OnPropertyChanged(nameof(AssistantExamples));
    }

    // The window focuses the assistant's input box.
    public event EventHandler? AssistantFocusRequested;

    [RelayCommand]
    private void OpenAssistant()
    {
        AssistantContextRelation = string.Empty;
        SetBuilderPanel(BuilderPanelKind.Assistant);
        _ = EnsureBuilderLlmStatusAsync();
        AssistantFocusRequested?.Invoke(this, EventArgs.Empty);
    }

    // "Expand with AI" on the open relation: the assistant works on it.
    [RelayCommand]
    private void ExpandWithAi()
    {
        AssistantContextRelation = SelectedRelation?.Name ?? string.Empty;
        SetBuilderPanel(BuilderPanelKind.Assistant);
        _ = EnsureBuilderLlmStatusAsync();
        AssistantFocusRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void ClearAssistantContext() => AssistantContextRelation = string.Empty;

    [RelayCommand]
    private void UseAssistantExample(string? text)
    {
        AssistantInput = text ?? string.Empty;
        AssistantFocusRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    internal async Task AskAssistantAsync()
    {
        string message = (AssistantInput ?? string.Empty).Trim();
        if (message.Length == 0 || IsAssistantRunning)
            return;
        string context = AssistantContextRelation;
        if (context.Length > 0 && !allRelations.Any(r => string.Equals(r.Name, context, StringComparison.Ordinal)))
            context = AssistantContextRelation = string.Empty;
        AssistantMessages.Add(new AssistantMessageItem(true, context.Length > 0 ? T("{0}  (in '{1}')", message, context) : message));
        OnPropertyChanged(nameof(HasAssistantMessages));
        AssistantInput = string.Empty;
        // The setting as the engine has it (never a stale "off" from before the status was read).
        await EnsureLlmStatusAsync();
        List<string> args = ["relations", "assistant", message, "--llm", LlmEnabled ? "auto" : "off"];
        if (context.Length > 0)
            args.AddRange(["--relation", context]);
        // The profile history (MainWindowViewModel.ProfileHistory.cs): the engine records one version per command, so
        // the version this answer made is what Undo takes back.
        RefreshHistoryState();
        int before = historyLog?.UndoSubject?.Id ?? 0;
        IsAssistantRunning = true;
        EngineCommandResult? result;
        try
        {
            result = await RunEngineAsync(args, includeProfile: true, mutatesProfile: true,
                busyLabel: IsBuilderChatAvailable ? "The JoyPro assistant is working (local AI model)..." : "The JoyPro assistant is working...", forceText: false,
                historyNote: "JoyPro assistant: " + Shorten(message, 60));
        }
        finally
        {
            IsAssistantRunning = false;
        }
        if (result == null)
        {
            AddAssistantAnswer(new AssistantMessageItem(false, T("JoyPro could not run the assistant. {0}", StatusText)));
            return;
        }
        if (result.ExitCode != 0)
        {
            AddAssistantAnswer(new AssistantMessageItem(false, T("That did not work: {0}", FirstErrorLine(result.StandardError))));
            return;
        }
        AssistantMessageItem answer = ParseAssistantAnswer(result.StandardOutput);
        RefreshHistoryState();
        int after = historyLog?.UndoSubject?.Id ?? 0;
        if (answer.Changed && after != 0 && after != before)
            answer.UndoVersion = after;
        AddAssistantAnswer(answer);
        if (!answer.Changed)
        {
            StatusText = answer.NeedsModel ? T("That needs the local AI model; nothing changed.") : answer.IsQuestion ? T("Answered; nothing changed.") : T("Nothing changed.");
            return;
        }
        string focus = answer.FocusRelation.Length > 0 ? answer.FocusRelation : SelectedRelation?.Name ?? string.Empty;
        if (focus.Length > 0)
            await OpenBuilderRelationAsync(focus);
        else
            await RefreshRelationsAsync();
        if (context.Length > 0 && !string.Equals(context, focus, StringComparison.Ordinal) && !allRelations.Any(r => r.Name == context))
            AssistantContextRelation = focus;
        StatusText = AssistantStatus(answer);
    }

    // What the answer did, in one line: "'Landing Gear' created, 3 actions added. Ctrl+Z undoes it."
    internal static string AssistantStatus(AssistantMessageItem answer)
    {
        if (answer.Changes.Count != 1)
            return Plural("The assistant changed {0} relation. Ctrl+Z undoes it.", "The assistant changed {0} relations. Ctrl+Z undoes it.", answer.Changes.Count);
        AssistantChangeCount change = answer.Changes[0];
        if (change.Created)
            return Plural("'{1}' created, {0} action added. Ctrl+Z undoes it.", "'{1}' created, {0} actions added. Ctrl+Z undoes it.", change.Added, change.Added, change.Name);
        if (change.RenamedFrom.Length > 0 && change.Added == 0 && change.Removed == 0)
            return T("'{0}' renamed to '{1}'. Ctrl+Z undoes it.", change.RenamedFrom, change.Name);
        if (change.Removed > 0 && change.Added == 0)
            return Plural("'{1}': {0} action removed. Ctrl+Z undoes it.", "'{1}': {0} actions removed. Ctrl+Z undoes it.", change.Removed, change.Removed, change.Name);
        if (change.Removed > 0)
            return T("'{0}': {1} added, {2} removed. Ctrl+Z undoes it.", change.Name, change.Added, change.Removed);
        return Plural("'{1}': {0} action added. Ctrl+Z undoes it.", "'{1}': {0} actions added. Ctrl+Z undoes it.", change.Added, change.Added, change.Name);
    }

    private void AddAssistantAnswer(AssistantMessageItem item)
    {
        AssistantMessages.Add(item);
        OnPropertyChanged(nameof(HasAssistantMessages));
    }

    private static string FirstErrorLine(string text) =>
        (text ?? string.Empty).Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0)?.Replace("engine error:", string.Empty).Trim() ?? string.Empty;

    // engine relations assistant JSON -> the answer bubble: the reply, per relation what was created, renamed, added and
    // removed per game, the steps, rejected ids and notes.
    internal static AssistantMessageItem ParseAssistantAnswer(string output)
    {
        AssistantMessageItem item = new(false, string.Empty);
        try
        {
            using JsonDocument doc = JsonDocument.Parse(ExtractJsonPayload(output));
            JsonElement root = doc.RootElement;
            item.Text = ReadJsonString(root, "Reply");
            item.Changed = ReadJsonBool(root, "Changed");
            item.NeedsModel = ReadJsonBool(root, "NeedsModel");
            item.IsQuestion = ReadJsonBool(root, "Question");
            item.FocusRelation = ReadJsonString(root, "FocusRelation");
            string method = ReadJsonString(root, "Method");
            item.Method = method.Length > 0 ? "Answered by the " + method : string.Empty;
            if (root.TryGetProperty("Relations", out JsonElement relations) && relations.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement relation in relations.EnumerateArray())
                {
                    List<string> parts = [];
                    if (ReadJsonBool(relation, "Created"))
                        parts.Add("created");
                    string renamed = ReadJsonString(relation, "RenamedFrom");
                    if (renamed.Length > 0)
                        parts.Add(T("renamed from '{0}'", renamed));
                    string added = Counts(relation, "Added");
                    if (added.Length > 0)
                        parts.Add("added " + added);
                    string removed = Counts(relation, "Removed");
                    if (removed.Length > 0)
                        parts.Add("removed " + removed);
                    List<string> also = ReadStringArray(relation, "AlsoIn");
                    string text = string.Join(" · ", parts) + (also.Count > 0 ? T(" · some are also in '{0}'", string.Join("', '", also.Take(3))) : string.Empty);
                    int actions = relation.TryGetProperty("Actions", out JsonElement a) && a.ValueKind == JsonValueKind.Number ? a.GetInt32() : 0;
                    if (actions > 0)
                        text += T(" · now {0}{1}", actions.ToString(CultureInfo.InvariantCulture), (actions == 1 ? " action" : " actions"));
                    item.Relations.Add(new AssistantRelationSummary(ReadJsonString(relation, "Name"), text));
                    string name = ReadJsonString(relation, "Name");
                    int CountOf(string kind) => root.TryGetProperty("Changes", out JsonElement changes) && changes.ValueKind == JsonValueKind.Array
                        ? changes.EnumerateArray().Count(c => ReadJsonString(c, "Kind") == kind && ReadJsonString(c, "Relation") == name)
                        : 0;
                    item.Changes.Add(new AssistantChangeCount { Name = name, Created = ReadJsonBool(relation, "Created"), RenamedFrom = renamed, Added = CountOf("added"), Removed = CountOf("removed") });
                }
            }
            if (root.TryGetProperty("Steps", out JsonElement steps) && steps.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement step in steps.EnumerateArray())
                {
                    string call = ReadJsonString(step, "Call");
                    string res = ReadJsonString(step, "Result");
                    string error = ReadJsonString(step, "Error");
                    List<string> rejected = ReadStringArray(step, "Rejected");
                    List<string> skipped = ReadStringArray(step, "Skipped");
                    string line = (call.Length > 0 ? call : T("(no tool call)")) + (res.Length > 0 ? " → " + Shorten(res, 160) : error.Length > 0 ? " → " + Shorten(error, 160) : string.Empty);
                    if (rejected.Count > 0)
                        line += T(" · rejected ids: {0}", string.Join(", ", rejected));
                    if (skipped.Count > 0)
                        line += T(" · skipped (wrong kind): {0}", string.Join(", ", skipped.Take(8)));
                    item.Steps.Add(line);
                }
            }
            List<string> notes = [];
            List<string> rejectedIds = ReadStringArray(root, "Rejected");
            if (rejectedIds.Count > 0)
                notes.Add(T("JoyPro rejected ids the AI made up: {0}.", string.Join(", ", rejectedIds)));
            if (root.TryGetProperty("Llm", out JsonElement llm) && llm.ValueKind == JsonValueKind.Object)
            {
                string note = ReadJsonString(llm, "Note");
                if (note.Length > 0 && !ReadJsonBool(llm, "Used"))
                    notes.Add(T("The local AI model was not used: {0}", note));
            }
            notes.AddRange(ReadStringArray(root, "Warnings").Where(w => !w.Contains("action catalog not found", StringComparison.OrdinalIgnoreCase)).Distinct().Take(4));
            item.Notes = string.Join("\n", notes);
            if (item.Text.Length == 0)
                item.Text = item.Changed ? T("Done.") : T("Nothing changed.");
        }
        catch (JsonException)
        {
            item.Text = T("Could not read the assistant's answer.");
        }
        return item;
    }

    private static string Counts(JsonElement relation, string property)
    {
        if (!relation.TryGetProperty(property, out JsonElement counts) || counts.ValueKind != JsonValueKind.Object)
            return string.Empty;
        return string.Join(", ", counts.EnumerateObject()
            .Select(p => (p.Name, Count: p.Value.ValueKind == JsonValueKind.Number ? p.Value.GetInt32() : 0))
            .OrderByDescending(p => p.Count).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Select(p => p.Name + " " + p.Count.ToString(CultureInfo.InvariantCulture) + (p.Name == "DCS" ? " aircraft" : string.Empty)));
    }

    private static string Shorten(string text, int max) => text.Length <= max ? text : text[..(max - 1)] + "…";

    // Undo of one answer: the history's undo, while this answer's version is the last change.
    [RelayCommand]
    private async Task UndoAssistantTurnAsync(AssistantMessageItem? item)
    {
        if (item == null || !item.CanUndo)
            return;
        RefreshHistoryState();
        if (item.UndoVersion == 0 || historyLog?.UndoSubject?.Id != item.UndoVersion)
        {
            StatusText = T("Other changes came after this answer: undo them first with Ctrl+Z (each press takes back one change), or pick a version in History.");
            return;
        }
        await UndoLastChangeAsync();
        item.IsUndone = true;
        string focus = item.FocusRelation;
        if (focus.Length > 0 && allRelations.Any(r => r.Name == focus))
            await OpenBuilderRelationAsync(focus);
        StatusText = T("The assistant's changes are undone.");
    }

    [RelayCommand]
    private async Task OpenAssistantRelationAsync(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || !allRelations.Any(r => r.Name == name))
            return;
        RememberPlace();
        await OpenBuilderRelationAsync(name);
    }

    // ---------------------------------------------------------------------------------------------------------
    // The whole profile: "Auto-build relations from all my actions" (Auto Group or a description)
    // ---------------------------------------------------------------------------------------------------------

    [RelayCommand]
    private void ShowOrganizeByFunction()
    {
        IsAiPlanPanelOpen = false;
        IsDescribeGroupPanelOpen = false;
        IsAutoGroupPanelOpen = true;
        SelectedAutoGroupPreset ??= AutoGroupPresets[0];
    }

    [RelayCommand]
    private void ShowOrganizeByDescription()
    {
        IsAiPlanPanelOpen = false;
        IsAutoGroupPanelOpen = false;
        IsDescribeGroupPanelOpen = true;
    }

    public bool IsOrganizeOpen => IsAutoGroupPanelOpen || IsDescribeGroupPanelOpen;

    [RelayCommand]
    private void ToggleOrganize()
    {
        if (IsOrganizeOpen)
        {
            IsAutoGroupPanelOpen = false;
            IsDescribeGroupPanelOpen = false;
            return;
        }
        ShowOrganizeByFunction();
    }
}
