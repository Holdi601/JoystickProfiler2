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

// JoyPro 1 relation windows (Settings > Simpler views, MainWindowViewModel.UiModes.cs): the Binds page makes a new
// relation and deletes one; everything else of a relation is edited in a window of its own (ViewModels/
// RelationWindowViewModel.cs, Views/RelationWindow.axaml). Several windows can be open, the main window stays usable;
// opening a relation that has a window brings that window to the front. Every change is an engine command here (in the
// profile's history: Undo / Redo); the windows reload when the relations change and close when their relation is
// deleted or the profile is closed. GitHub #16: control first, then its actions ("Add action..." from the bind row).
public sealed partial class MainWindowViewModel
{
    public ObservableCollection<RelationWindowViewModel> RelationWindows { get; } = [];

    // The main window opens a window for a new one (and brings an open one to the front itself).
    public event EventHandler<RelationWindowViewModel>? RelationWindowRequested;

    public RelationWindowViewModel? FindRelationWindow(string name) =>
        RelationWindows.FirstOrDefault(w => !w.IsDraft && string.Equals(w.RelationName, name, StringComparison.OrdinalIgnoreCase));

    // Opens the relation's window, or brings it to the front when it is open already.
    public RelationWindowViewModel? OpenRelationWindow(string name, bool focusSearch = false)
    {
        string relation = (name ?? string.Empty).Trim();
        if (relation.Length == 0 || !allRelations.Any(r => string.Equals(r.Name, relation, StringComparison.OrdinalIgnoreCase)))
            return null;
        relation = allRelations.First(r => string.Equals(r.Name, relation, StringComparison.OrdinalIgnoreCase)).Name;
        if (FindRelationWindow(relation) is { } open)
        {
            open.RequestActivate(focusSearch);
            return open;
        }
        RelationWindowViewModel window = new(this, relation) { Minimalist = MinimalistMode };
        RelationWindows.Add(window);
        RelationWindowRequested?.Invoke(this, window);
        if (focusSearch)
            window.RequestActivate(focusSearch: true);
        _ = window.ReloadAsync();
        return window;
    }

    internal void CloseRelationWindow(RelationWindowViewModel window)
    {
        RelationWindows.Remove(window);
        window.MarkClosed();
    }

    internal void ForgetRelationWindow(RelationWindowViewModel window) => RelationWindows.Remove(window);

    internal void CloseAllRelationWindows()
    {
        foreach (RelationWindowViewModel window in RelationWindows.ToList())
            CloseRelationWindow(window);
    }

    // The relation list was read again (ParseRelations): gone relations close their window, the others reload.
    private void OnRelationListChangedForWindows()
    {
        if (RelationWindows.Count == 0)
            return;
        foreach (RelationWindowViewModel window in RelationWindows.Where(w => !w.IsDraft).ToList())
        {
            if (!allRelations.Any(r => string.Equals(r.Name, window.RelationName, StringComparison.OrdinalIgnoreCase)))
                CloseRelationWindow(window);
            else
                _ = window.ReloadAsync();
        }
    }

    // The relation's actions (engine relations show) with their titles, and its kind, groups and bind from the list.
    internal async Task<RelationWindowData?> LoadRelationWindowDataAsync(string relation)
    {
        RelationListItem? item = allRelations.FirstOrDefault(r => string.Equals(r.Name, relation, StringComparison.OrdinalIgnoreCase));
        if (item == null)
            return null;
        EngineCommandResult? result = await RunEngineAsync(["relations", "show", item.Name], includeProfile: true, mutatesProfile: false,
            busyLabel: N("Loading relation details..."), forceText: true, background: true);
        if (result == null || result.ExitCode != 0)
            return null;
        Dictionary<string, string> storedTitles = ParseStoredNodeTitles(result.StandardOutput);
        List<RelationWindowAction> actions = [];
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
            string first = planes.Count > 0 ? planes[0] : "Default";
            string title = ResolveNodeTitle(game, first, id, StoredNodeTitle(storedTitles, id, first));
            actions.Add(new RelationWindowAction(game, id, title.Length > 0 ? title : id, planes));
        }
        string groups = string.Join(", ", DisplayText.List(item.Groups).Where(g => !g.StartsWith('<')));
        return new RelationWindowData(item.IsAxis, groups, item.IsBound ? item.BindLabel : string.Empty, actions);
    }

    // A change from a window: the engine command, then the lists (the windows reload with them).
    private async Task<bool> RunRelationWindowChangeAsync(List<string> args, string busyLabel, bool keepModifiers = false)
    {
        List<PendingModifierDefinition>? modifiersBefore = keepModifiers ? SnapshotProfileModifiers() : null;
        EngineCommandResult? result = await RunEngineAsync(args, includeProfile: true, mutatesProfile: true, busyLabel: busyLabel);
        if (result == null || result.ExitCode != 0)
        {
            string why = result?.StandardError.Trim() ?? string.Empty;
            StatusText = why.Length > 0 ? why : T("The change did not go through.");
            return false;
        }
        await RefreshRelationsAsync();
        await RefreshBindsAsync();
        if (modifiersBefore != null)
            await RefreshAndKeepModifiersAsync(modifiersBefore);
        // The Binds page's peek shows the relation's actions as they are now (MainWindowViewModel.BindPeek.cs).
        await ReloadBindPeekAsync();
        return true;
    }

    internal async Task<bool> RenameRelationFromWindowAsync(RelationWindowViewModel window, string wanted)
    {
        if (RelationNameExists(wanted) && !string.Equals(wanted, window.RelationName, StringComparison.OrdinalIgnoreCase))
        {
            window.StatusText = T("Relation '{0}' already exists.", wanted);
            return false;
        }
        string old = window.RelationName;
        EngineCommandResult? result = await RunEngineAsync(["relations", "rename", old, wanted], includeProfile: true, mutatesProfile: true,
            busyLabel: N("Renaming relation..."));
        if (result == null || result.ExitCode != 0)
        {
            window.StatusText = result?.StandardError.Trim() ?? T("The change did not go through.");
            return false;
        }
        // The window follows the new name before the list is read again (else it would close as "deleted").
        window.RelationName = wanted;
        window.NameText = wanted;
        if (string.Equals(contextRelation, old, StringComparison.OrdinalIgnoreCase))
            contextRelation = wanted;
        await RefreshRelationsAsync();
        await RefreshBindsAsync();
        return true;
    }

    internal async Task<bool> SetRelationGroupsFromWindowAsync(string relation, string groupsText)
    {
        RelationListItem? item = allRelations.FirstOrDefault(r => string.Equals(r.Name, relation, StringComparison.OrdinalIgnoreCase));
        if (item == null)
            return false;
        List<string> wanted = ParseCsv(groupsText).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        List<string> current = DisplayText.List(item.Groups).Where(g => !g.StartsWith('<')).ToList();
        List<string> remove = current.Where(g => !wanted.Contains(g, StringComparer.OrdinalIgnoreCase)).ToList();
        List<string> add = wanted.Where(g => !current.Contains(g, StringComparer.OrdinalIgnoreCase)).ToList();
        bool ok = true;
        if (remove.Count > 0)
            ok = await RunRelationWindowChangeAsync([.. new[] { "relations", "group", "remove", item.Name }, .. remove], N("Removing relation groups..."));
        if (ok && add.Count > 0)
            ok = await RunRelationWindowChangeAsync([.. new[] { "relations", "group", "add", item.Name }, .. add], N("Adding relation groups..."));
        return ok;
    }

    // The action search of a window (engine relations search over every game, of the relation's kind).
    // The last filters of the windows' action search (ui-settings.json): a new window starts with them.
    private RelationWindowFilterState relationWindowFilter = RelationWindowFilterState.None;

    internal RelationWindowFilterState RelationWindowFilter => relationWindowFilter;

    internal void RememberRelationWindowFilter(RelationWindowFilterState filter)
    {
        if (filter == relationWindowFilter)
            return;
        relationWindowFilter = filter;
        SaveUiSettings();
    }

    // The games (and their aircraft) for the window's Game and Aircraft filters: the catalog's list (engine relations
    // browse), the profile's games and aircraft first, hidden games not.
    internal async Task<IReadOnlyList<CatalogGameOption>> LoadRelationWindowGamesAsync()
    {
        await EnsureCatalogOverviewAsync();
        return CatalogGames.Where(g => !IsGameHidden(g.Game)).ToList();
    }

    // The whole list of one game (DCS: of one aircraft) with its categories: the window's list while nothing is typed,
    // and its Category filter.
    internal async Task<RelationWindowBrowse?> BrowseActionsForRelationWindowAsync(string game, string plane, bool isAxis)
    {
        List<string> args = ["relations", "browse", "--game", game];
        if (plane.Length > 0)
            args.AddRange(["--plane", plane]);
        args.Add(isAxis ? "--axis" : "--button");
        EngineCommandResult? result = await RunEngineAsync(args, includeProfile: HasProfile, mutatesProfile: false,
            busyLabel: T("Opening the catalog of {0}...", DisplayText.Game(game) + (plane.Length > 0 ? " " + plane : string.Empty)), forceText: false, background: true);
        if (result == null || result.ExitCode != 0)
            return null;
        List<BuilderSearchResultItem> rows = [];
        List<string> categories = [];
        try
        {
            using JsonDocument doc = JsonDocument.Parse(ExtractJsonPayload(result.StandardOutput));
            if (doc.RootElement.TryGetProperty("Categories", out JsonElement list) && list.ValueKind == JsonValueKind.Array)
                categories.AddRange(list.EnumerateArray().Select(c => ReadJsonString(c, "Name")).Where(c => c.Length > 0));
            if (doc.RootElement.TryGetProperty("Results", out JsonElement results) && results.ValueKind == JsonValueKind.Array)
                rows.AddRange(results.EnumerateArray().Select(ParseBuilderSearchHit));
        }
        catch (JsonException)
        {
            return null;
        }
        return new RelationWindowBrowse(rows, categories);
    }

    // engine relations search with the window's filters: every game (the best rows of each), or the chosen game, aircraft
    // and category. A category alone (nothing typed) lists that category.
    internal async Task<List<BuilderSearchResultItem>> SearchActionsForRelationWindowAsync(string query, bool isAxis, string game = "", string plane = "", string category = "")
    {
        List<string> args = ["relations", "search"];
        if (query.Length > 0)
            args.Add(query);
        args.Add(isAxis ? "--axis" : "--button");
        if (game.Length > 0)
            args.AddRange(["--game", game]);
        if (plane.Length > 0)
            args.AddRange(["--plane", plane]);
        if (category.Length > 0)
            args.AddRange(["--category", category]);
        args.AddRange(game.Length > 0 ? ["--limit", "400"] : ["--limit", "60", "--per-game", "12"]);
        EngineCommandResult? result = await RunEngineAsync(args, includeProfile: HasProfile, mutatesProfile: false, busyLabel: N("Searching every game..."),
            forceText: false, background: true);
        List<BuilderSearchResultItem> found = [];
        if (result == null || result.ExitCode != 0)
            return found;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(ExtractJsonPayload(result.StandardOutput));
            if (doc.RootElement.TryGetProperty("Results", out JsonElement list) && list.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement element in list.EnumerateArray())
                {
                    BuilderSearchResultItem hit = ParseBuilderSearchHit(element);
                    if (!IsGameHidden(hit.Game))
                        found.Add(hit);
                }
            }
        }
        catch (JsonException)
        {
            StatusText = T("Could not read the search result.");
        }
        return found;
    }

    internal Task<bool> AddActionFromRelationWindowAsync(string relation, BuilderSearchResultItem item) =>
        RunRelationWindowChangeAsync(["relations", "item", "add", relation, "--node", item.NodeSpec], N("Adding relation node..."));

    internal async Task<bool> RemoveActionFromRelationWindowAsync(string relation, RelationWindowAction action)
    {
        string where = DisplayText.Game(action.Game) + (action.IsDcs && action.Planes.Count > 0 ? ": " + action.PlanesSummary : string.Empty);
        if (!await ConfirmDeleteAsync(T("Remove the action '{0}' from '{1}'?", action.Title, relation),
                T("'{0}' ({1}) leaves the relation '{2}'. Its bind stays with the relation. Ctrl+Z undoes it.", action.Title, where, relation),
                "Remove"))
            return false;
        return await RunRelationWindowChangeAsync(["relations", "item", "remove", relation, "--node", BuildNodeSpec(action.Game, action.Id, string.Join(",", action.Planes))],
            N("Removing relation node..."));
    }

    // Every aircraft with a DCS action's id, ticked where the action has it: the search row of the id (relations search
    // by its title) gives the list; an aircraft of the action the list lacks stays in, ticked. Null: no row found.
    internal async Task<AircraftSelector?> LoadActionAircraftForRelationWindowAsync(RelationWindowAction action, bool isAxis)
    {
        List<BuilderSearchResultItem> rows = await SearchActionsForRelationWindowAsync(action.Title, isAxis, action.Game);
        BuilderSearchResultItem? row = rows.FirstOrDefault(r => string.Equals(r.Id, action.Id, StringComparison.OrdinalIgnoreCase) && r.Aircraft != null);
        if (row?.Aircraft == null)
            return null;
        HashSet<string> has = new(action.Planes, StringComparer.OrdinalIgnoreCase);
        List<AircraftChoiceItem> items = row.Aircraft.Items
            .Select(i => new AircraftChoiceItem(i.Plane, i.Title, i.Category, i.Match, i.Note, has.Contains(i.Plane)))
            .ToList();
        foreach (string plane in action.Planes.Where(p => !items.Any(i => string.Equals(i.Plane, p, StringComparison.OrdinalIgnoreCase))))
            items.Add(new AircraftChoiceItem(plane, action.Title, string.Empty, "unknown", string.Empty, true));
        return new AircraftSelector(action.Title, items);
    }

    // A DCS action's aircraft: the old action out, the same with the ticked (or typed) aircraft in (--force: it was there
    // before).
    internal async Task<bool> SetActionAircraftFromRelationWindowAsync(string relation, RelationWindowAction action)
    {
        string planes = action.Aircraft != null
            ? NormalizeNodePlaneCsv(string.Join(",", action.Aircraft.CheckedPlanes))
            : NormalizeNodePlaneCsv(action.PlanesEditText.Replace(';', ','));
        if (string.Equals(planes, NormalizeNodePlaneCsv(string.Join(",", action.Planes)), StringComparison.OrdinalIgnoreCase))
        {
            action.IsEditingPlanes = false;
            return false;
        }
        if (planes.Length == 0)
        {
            StatusText = action.Aircraft != null ? T("Tick at least one aircraft, or remove the action.") : T("Type at least one aircraft, or remove the action.");
            return false;
        }
        string oldSpec = BuildNodeSpec(action.Game, action.Id, string.Join(",", action.Planes));
        if (!await RunRelationWindowChangeAsync(["relations", "item", "remove", relation, "--node", oldSpec], N("Removing old node...")))
            return false;
        return await RunRelationWindowChangeAsync(["relations", "item", "add", relation, "--node", BuildNodeSpec(action.Game, action.Id, planes), "--force"],
            N("Adding edited node..."));
    }

    internal async Task UnbindFromRelationWindowAsync(string relation)
    {
        if (!await ConfirmDeleteAsync(T("Unbind {0} from '{1}'?", BoundInputText(relation), relation),
                T("The relation stays; its button or axis is free again. Ctrl+Z undoes it."), "Unbind"))
            return;
        await RunRelationWindowChangeAsync(["binds", "clear", relation], N("Unbinding input..."), keepModifiers: true);
    }

    // The relation's row on the Binds page of the main window (its bind, record, modifiers and the axis tuning are there).
    internal void ShowRelationOnBindsPage(string relation, bool openTuning)
    {
        contextRelation = relation;
        CurrentStage = UiStage.Binds;
        BindListItem? bind = Binds.FirstOrDefault(b => string.Equals(b.RelationName, relation, StringComparison.OrdinalIgnoreCase));
        if (bind == null)
        {
            BindFilter.ClearAll();
            BindSearchText = string.Empty;
            bind = Binds.FirstOrDefault(b => string.Equals(b.RelationName, relation, StringComparison.OrdinalIgnoreCase));
        }
        if (bind != null)
            SelectedBind = bind;
        else
            pendingBindContext = relation;
        if (openTuning && IsAxisRelation(relation))
            IsAxisTuningExpanded = true;
        MainWindowActivateRequested?.Invoke(this, EventArgs.Empty);
    }

    // A relation window asks for the main window (Show on the Binds page).
    public event EventHandler? MainWindowActivateRequested;

    // Delete with the question every time (owner: always ask): "Delete relation X? This removes its binds too."
    internal async Task<bool> DeleteRelationAskedAsync(string relation)
    {
        if (string.IsNullOrWhiteSpace(relation))
        {
            StatusText = T("Select a relation first.");
            return false;
        }
        if (!await ConfirmDeleteAsync(T("Delete the relation \"{0}\"?", relation),
                T("The relation and its bind leave the profile. Undo (Ctrl+Z) brings it back."), "Delete relation"))

            return false;
        bool ok = await RunRelationWindowChangeAsync(["relations", "mass", "delete", "--relation", relation], N("Deleting relation..."), keepModifiers: true);
        if (ok)
            StatusText = T("Deleted '{0}'. Ctrl+Z brings it back.", relation);
        return ok;
    }

    // ---- The Binds page in this mode: New relation, Delete relation, Edit relation..., Add action... ----

    // New relation: a window with a name, the kind and the action search; the relation is made with its first action
    // (the engine makes no relation without one), then the window is that relation's window.
    [RelayCommand]
    private void NewSimpleRelation()
    {
        RelationWindowViewModel window = new(this, UniqueRelationName(T("New relation"))) { Minimalist = MinimalistMode, IsDraft = true };
        RelationWindows.Add(window);
        RelationWindowRequested?.Invoke(this, window);
        window.RequestActivate(focusSearch: true);
        _ = window.LoadFiltersAsync();
    }

    internal async Task<bool> CreateRelationFromDraftAsync(RelationWindowViewModel window, BuilderSearchResultItem first)
    {
        string name = (window.NameText ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            window.StatusText = T("Relation name is required.");
            return false;
        }
        if (RelationNameExists(name))
        {
            window.StatusText = T("Relation '{0}' already exists.", name);
            return false;
        }
        if (first.IsAxis != window.IsAxis)
        {
            window.StatusText = window.IsAxis ? T("This is an axis relation: pick an axis action.") : T("This is a button relation: pick a button action.");
            return false;
        }
        List<string> args = ["relations", "add", name, window.IsAxis ? "--axis" : "--button", "--node", first.NodeSpec];
        foreach (string group in ParseCsv(window.GroupsText).Distinct(StringComparer.OrdinalIgnoreCase))
            args.AddRange(["--group", group]);
        if (!await RunRelationWindowChangeAsync(args, N("Adding relation...")))
        {
            window.StatusText = StatusText;
            return false;
        }
        window.IsDraft = false;
        window.RelationName = name;
        contextRelation = name;
        if (Binds.FirstOrDefault(b => string.Equals(b.RelationName, name, StringComparison.OrdinalIgnoreCase)) is { } bind)
            SelectedBind = bind;
        await window.ReloadAsync();
        StatusText = T("Relation '{0}' created. Ctrl+Z undoes it.", name);
        return true;
    }

    private string BindRowRelation(BindListItem? row) => (row ?? SelectedBind)?.RelationName ?? string.Empty;

    [RelayCommand]
    private void EditBindRelation(BindListItem? row)
    {
        string relation = BindRowRelation(row);
        if (relation.Length == 0)
        {
            StatusText = T("Select a relation first.");
            return;
        }
        OpenRelationWindow(relation);
    }

    // A double-click on a row of the Binds list opens its relation's window, as in JoyPro 1 (only in this mode; else
    // the double-click does nothing). True when a window opened or came to the front.
    internal bool OpenBindRowOnDoubleClick(BindListItem? row)
    {
        if (!RelationWindowsMode || row == null || row.RelationName.Length == 0)
            return false;
        return OpenRelationWindow(row.RelationName) != null;
    }

    // Control first, then its actions: the relation's window with the cursor in the action search.
    [RelayCommand]
    private void AddActionToBindRelation(BindListItem? row)
    {
        string relation = BindRowRelation(row);
        if (relation.Length == 0)
        {
            StatusText = T("Select a relation first.");
            return;
        }
        OpenRelationWindow(relation, focusSearch: true);
    }

    [RelayCommand]
    private Task DeleteBindRelationAsync(BindListItem? row) => DeleteRelationAskedAsync(BindRowRelation(row));
}
