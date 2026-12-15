using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;

namespace JoyPro.Gui.ViewModels;

// One relation in a window of its own (Settings > Simpler views > JoyPro 1 relation windows; Views/RelationWindow.axaml):
// its name, groups, bind and actions, with the bare JoyPro 1 buttons (add an action from the search, remove one, change
// a DCS action's aircraft, rename, delete). Every change is an engine command of the main view model, so it is in the
// profile's history (Undo / Redo) like a change on the Relations page; the window reloads when the profile's relations
// change and closes when its relation is deleted or the profile is closed (MainWindowViewModel.RelationWindows.cs).
public sealed partial class RelationWindowViewModel : ObservableObject
{
    private readonly MainWindowViewModel owner;
    private int loadVersion;
    private int searchVersion;

    internal RelationWindowViewModel(MainWindowViewModel owner, string relationName)
    {
        this.owner = owner;
        this.relationName = relationName;
        nameText = relationName;
    }

    public MainWindowViewModel Owner => owner;

    // The relation's name in the profile (a rename here changes it).
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    private string relationName;

    [ObservableProperty]
    private string nameText;

    [ObservableProperty]
    private string groupsText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(KindText))]
    [NotifyPropertyChangedFor(nameof(DraftKind))]
    private bool isAxis;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBind))]
    private string bindText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string statusText = string.Empty;

    [ObservableProperty]
    private bool isLoading;

    [ObservableProperty]
    private string searchText = string.Empty;

    [ObservableProperty]
    private bool isSearching;

    // The search filters (JoyPro 1's relation window had them): game, aircraft (games with aircraft lists), category and
    // "only unused". The first entry of each list is "All ..." (empty key). The window starts with the last filters used.
    public ObservableCollection<RelationWindowFilterOption> GameFilters { get; } = [];

    public ObservableCollection<RelationWindowFilterOption> PlaneFilters { get; } = [];

    public ObservableCollection<RelationWindowFilterOption> CategoryFilters { get; } = [];

    [ObservableProperty]
    private RelationWindowFilterOption? selectedGameFilter;

    [ObservableProperty]
    private RelationWindowFilterOption? selectedPlaneFilter;

    [ObservableProperty]
    private RelationWindowFilterOption? selectedCategoryFilter;

    [ObservableProperty]
    private bool onlyUnused;

    public bool ShowPlaneFilter => PlaneFilters.Count > 1;

    public bool ShowCategoryFilter => CategoryFilters.Count > 1;

    // A filter is set: Reset filters shows.
    public bool HasActiveFilter => GameKey.Length > 0 || OnlyUnused;

    // The search box says where it searches.
    public string SearchWatermark => GameKey.Length > 0 ? SelectedGameFilter!.Label : T("Search every game");

    private string GameKey => SelectedGameFilter?.Key ?? string.Empty;

    private string PlaneKey => SelectedPlaneFilter?.Key ?? string.Empty;

    private string CategoryKey => SelectedCategoryFilter?.Key ?? string.Empty;

    private IReadOnlyList<CatalogGameOption> filterGames = [];

    // Filters being filled in (no search, no saving while they change together).
    private bool fillingFilters;

    private Task? filtersTask;

    // The whole list of the chosen game / aircraft (engine relations browse), shown while nothing is typed.
    private string browseKey = string.Empty;

    private RelationWindowBrowse? browse;

    // A new relation that is not in the profile yet (Binds page > New relation): its first action makes it.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsInProfile))]
    [NotifyPropertyChangedFor(nameof(Title))]
    private bool isDraft;

    public bool IsInProfile => !IsDraft;

    // The kind of a new relation (0 = button, 1 = axis); a relation of the profile keeps its kind.
    public int DraftKind
    {
        get => IsAxis ? 1 : 0;
        set
        {
            if (IsDraft)
                IsAxis = value == 1;
            SearchResults.Clear();
            if (GameKey.Length > 0 || (SearchText ?? string.Empty).Trim().Length > 0)
                _ = SearchAsync();
        }
    }

    // Minimalist mode: the window hides its explaining lines too.
    [ObservableProperty]
    private bool minimalist;

    public string Title => IsDraft ? T("New relation") : T("Relation: {0}", RelationName);

    public string KindText => IsAxis ? T("Axis") : T("Button");

    public bool HasBind => BindText.Length > 0;

    public bool HasStatus => StatusText.Length > 0;

    public ObservableCollection<RelationWindowAction> Actions { get; } = [];

    public ObservableCollection<BuilderSearchResultItem> SearchResults { get; } = [];

    public bool HasNoActions => Actions.Count == 0 && !IsLoading;

    // Closed by the main view model (relation deleted, profile closed) or by the window's own close button.
    public bool IsClosed { get; private set; }

    public event EventHandler? CloseRequested;

    public event EventHandler? ActivateRequested;

    // The window puts the cursor into the search box ("Add action..." from the Binds page).
    public event EventHandler? SearchFocusRequested;

    internal void RequestActivate(bool focusSearch)
    {
        ActivateRequested?.Invoke(this, EventArgs.Empty);
        if (focusSearch)
            SearchFocusRequested?.Invoke(this, EventArgs.Empty);
    }

    internal void MarkClosed()
    {
        if (IsClosed)
            return;
        IsClosed = true;
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    // The window itself was closed (its X): the main view model forgets it.
    public void OnWindowClosed()
    {
        IsClosed = true;
        owner.ForgetRelationWindow(this);
    }

    public async Task ReloadAsync()
    {
        if (IsClosed || IsDraft)
            return;
        int version = ++loadVersion;
        IsLoading = true;
        try
        {
            RelationWindowData? data = await owner.LoadRelationWindowDataAsync(RelationName);
            if (version != loadVersion || IsClosed)
                return;
            if (data == null)
                return;
            IsAxis = data.IsAxis;
            GroupsText = data.Groups;
            BindText = data.Bind;
            if (!string.Equals(NameText, RelationName, StringComparison.Ordinal) && !NameEdited)
                NameText = RelationName;
            Actions.Clear();
            foreach (RelationWindowAction action in data.Actions)
                Actions.Add(action);
            // The filters after the relation's kind is known (the lists are of its kind).
            _ = LoadFiltersAsync();
        }
        finally
        {
            if (version == loadVersion)
                IsLoading = false;
            OnPropertyChanged(nameof(HasNoActions));
        }
    }

    private bool NameEdited => !string.Equals(NameText.Trim(), RelationName, StringComparison.Ordinal);

    [RelayCommand]
    private async Task RenameAsync()
    {
        string wanted = (NameText ?? string.Empty).Trim();
        if (wanted.Length == 0 || string.Equals(wanted, RelationName, StringComparison.Ordinal))
            return;
        if (await owner.RenameRelationFromWindowAsync(this, wanted))
            StatusText = T("Renamed to '{0}'. Ctrl+Z undoes it.", wanted);
    }

    [RelayCommand]
    private async Task SaveGroupsAsync()
    {
        if (await owner.SetRelationGroupsFromWindowAsync(RelationName, GroupsText))
            StatusText = T("Groups saved.");
    }

    // The games and aircraft for the filters, then the last filters used (a game that is gone or hidden now: all games).
    internal Task LoadFiltersAsync() => filtersTask ??= LoadFiltersCoreAsync();

    private async Task LoadFiltersCoreAsync()
    {
        filterGames = await owner.LoadRelationWindowGamesAsync();
        if (IsClosed)
            return;
        RelationWindowFilterState last = owner.RelationWindowFilter;
        fillingFilters = true;
        try
        {
            GameFilters.Clear();
            GameFilters.Add(new RelationWindowFilterOption(string.Empty, T("All games")));
            foreach (CatalogGameOption game in filterGames)
                GameFilters.Add(new RelationWindowFilterOption(game.Game, DisplayText.Game(game.Game)));
            SelectedGameFilter = GameFilters.FirstOrDefault(g => g.Key.Length > 0 && string.Equals(g.Key, last.Game, StringComparison.OrdinalIgnoreCase)) ?? GameFilters[0];
            FillPlaneFilters(last.Plane);
            OnlyUnused = last.OnlyUnused;
        }
        finally
        {
            fillingFilters = false;
        }
        await LoadCategoriesAsync(last.Category);
        if (IsClosed)
            return;
        OnPropertyChanged(nameof(HasActiveFilter));
        OnPropertyChanged(nameof(SearchWatermark));
        if ((SearchText ?? string.Empty).Trim().Length > 0 || GameKey.Length > 0)
            await SearchAsync();
    }

    private void FillPlaneFilters(string wanted)
    {
        PlaneFilters.Clear();
        PlaneFilters.Add(new RelationWindowFilterOption(string.Empty, T("All aircraft")));
        CatalogGameOption? game = filterGames.FirstOrDefault(g => string.Equals(g.Game, GameKey, StringComparison.OrdinalIgnoreCase));
        foreach (CatalogPlaneOption plane in game?.Planes ?? [])
            PlaneFilters.Add(new RelationWindowFilterOption(plane.Plane, plane.Plane));
        SelectedPlaneFilter = PlaneFilters.FirstOrDefault(p => p.Key.Length > 0 && string.Equals(p.Key, wanted, StringComparison.OrdinalIgnoreCase)) ?? PlaneFilters[0];
        OnPropertyChanged(nameof(ShowPlaneFilter));
    }

    // The chosen game's (aircraft's) categories, from its whole list.
    private async Task LoadCategoriesAsync(string wanted)
    {
        RelationWindowBrowse? list = GameKey.Length > 0 ? await BrowseAsync() : null;
        fillingFilters = true;
        try
        {
            CategoryFilters.Clear();
            CategoryFilters.Add(new RelationWindowFilterOption(string.Empty, T("All categories")));
            foreach (string category in list?.Categories ?? [])
                CategoryFilters.Add(new RelationWindowFilterOption(category, category));
            SelectedCategoryFilter = CategoryFilters.FirstOrDefault(c => c.Key.Length > 0 && string.Equals(c.Key, wanted, StringComparison.OrdinalIgnoreCase)) ?? CategoryFilters[0];
        }
        finally
        {
            fillingFilters = false;
        }
        OnPropertyChanged(nameof(ShowCategoryFilter));
    }

    private async Task<RelationWindowBrowse?> BrowseAsync()
    {
        string key = GameKey + "|" + PlaneKey + "|" + (IsAxis ? "axis" : "button");
        if (browse != null && string.Equals(key, browseKey, StringComparison.Ordinal))
            return browse;
        RelationWindowBrowse? list = await owner.BrowseActionsForRelationWindowAsync(GameKey, PlaneKey, IsAxis);
        if (list != null)
        {
            browse = list;
            browseKey = key;
        }
        return list;
    }

    partial void OnSelectedGameFilterChanged(RelationWindowFilterOption? value)
    {
        if (fillingFilters)
            return;
        fillingFilters = true;
        try
        {
            FillPlaneFilters(string.Empty);
        }
        finally
        {
            fillingFilters = false;
        }
        _ = FiltersChangedAsync(reloadCategories: true);
    }

    partial void OnSelectedPlaneFilterChanged(RelationWindowFilterOption? value)
    {
        if (!fillingFilters)
            _ = FiltersChangedAsync(reloadCategories: true);
    }

    partial void OnSelectedCategoryFilterChanged(RelationWindowFilterOption? value)
    {
        if (!fillingFilters)
            _ = FiltersChangedAsync(reloadCategories: false);
    }

    partial void OnOnlyUnusedChanged(bool value)
    {
        if (!fillingFilters)
            _ = FiltersChangedAsync(reloadCategories: false);
    }

    private async Task FiltersChangedAsync(bool reloadCategories)
    {
        OnPropertyChanged(nameof(HasActiveFilter));
        OnPropertyChanged(nameof(SearchWatermark));
        if (reloadCategories)
            await LoadCategoriesAsync(CategoryKey);
        owner.RememberRelationWindowFilter(new RelationWindowFilterState(GameKey, PlaneKey, CategoryKey, OnlyUnused));
        await SearchAsync();
    }

    [RelayCommand]
    private async Task ClearFiltersAsync()
    {
        fillingFilters = true;
        try
        {
            if (GameFilters.Count > 0)
                SelectedGameFilter = GameFilters[0];
            FillPlaneFilters(string.Empty);
            OnlyUnused = false;
        }
        finally
        {
            fillingFilters = false;
        }
        await FiltersChangedAsync(reloadCategories: true);
    }

    // What is typed, in the chosen game / aircraft / category; nothing typed and a game chosen: its whole list (of the
    // category). "Only unused": actions no relation of the profile has yet.
    [RelayCommand]
    private async Task SearchAsync()
    {
        int version = ++searchVersion;
        string query = (SearchText ?? string.Empty).Trim();
        if (query.Length == 0 && GameKey.Length == 0)
        {
            SearchResults.Clear();
            StatusText = string.Empty;
            return;
        }
        IsSearching = true;
        try
        {
            List<BuilderSearchResultItem> found;
            if (query.Length > 0 || CategoryKey.Length > 0)
                found = await owner.SearchActionsForRelationWindowAsync(query, IsAxis, GameKey, PlaneKey, CategoryKey);
            else
                found = (await BrowseAsync())?.Rows.ToList() ?? [];
            if (version != searchVersion)
                return;
            if (OnlyUnused)
                found = found.Where(f => f.InRelations.Count == 0).ToList();
            SearchResults.Clear();
            foreach (BuilderSearchResultItem item in found)
                SearchResults.Add(item);
            StatusText = found.Count > 0 ? string.Empty
                : query.Length > 0 ? T("Nothing found for '{0}'.", query)
                : T("Nothing found for '{0}'.", CategoryKey.Length > 0 ? CategoryKey : PlaneKey.Length > 0 ? PlaneKey : SelectedGameFilter?.Label ?? string.Empty);
        }
        finally
        {
            if (version == searchVersion)
                IsSearching = false;
        }
    }

    [RelayCommand]
    private async Task AddActionAsync(BuilderSearchResultItem? item)
    {
        if (item == null)
            return;
        if (IsDraft)
        {
            if (await owner.CreateRelationFromDraftAsync(this, item))
                StatusText = T("Relation '{0}' created with '{1}'. Ctrl+Z undoes it.", RelationName, item.DisplayTitle);
            return;
        }
        if (await owner.AddActionFromRelationWindowAsync(RelationName, item))
            StatusText = T("Added '{0}'. Ctrl+Z undoes it.", item.DisplayTitle);
    }

    [RelayCommand]
    private async Task RemoveActionAsync(RelationWindowAction? action)
    {
        if (action == null)
            return;
        if (await owner.RemoveActionFromRelationWindowAsync(RelationName, action))
            StatusText = T("Removed '{0}'. Ctrl+Z undoes it.", action.Title);
    }

    // "Aircraft...": every aircraft with the action's id as ticks (2.7.12, a tester's wish; the text box when no list).
    [RelayCommand]
    private async Task EditAircraftAsync(RelationWindowAction? action)
    {
        if (action == null)
            return;
        action.PlanesEditText = action.PlanesCsv;
        action.IsEditingPlanes = !action.IsEditingPlanes;
        if (action.IsEditingPlanes && action.Aircraft == null && action.IsDcs)
        {
            action.Aircraft = await owner.LoadActionAircraftForRelationWindowAsync(action, IsAxis);
            if (action.Aircraft != null)
                action.Aircraft.IsExpanded = true;
        }
    }

    [RelayCommand]
    private async Task ApplyAircraftAsync(RelationWindowAction? action)
    {
        if (action == null)
            return;
        if (await owner.SetActionAircraftFromRelationWindowAsync(RelationName, action))
            StatusText = T("Aircraft changed. Ctrl+Z undoes it.");
    }

    [RelayCommand]
    private Task UnbindAsync() => owner.UnbindFromRelationWindowAsync(RelationName);

    // The bind and its axis tuning are on the Binds page of the main window (the same form as without this mode).
    [RelayCommand]
    private void ShowOnBinds() => owner.ShowRelationOnBindsPage(RelationName, openTuning: false);

    [RelayCommand]
    private void OpenTuning() => owner.ShowRelationOnBindsPage(RelationName, openTuning: true);

    [RelayCommand]
    private Task DeleteAsync() => owner.DeleteRelationAskedAsync(RelationName);

    [RelayCommand]
    private Task UndoAsync() => owner.UndoLastChangeCommand.ExecuteAsync(null);

    [RelayCommand]
    private Task RedoAsync() => owner.RedoLastChangeCommand.ExecuteAsync(null);

    [RelayCommand]
    private void Close() => owner.CloseRelationWindow(this);

    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(HasNoActions));
}

// One entry of a filter list of the window (key empty: "All ...").
public sealed record RelationWindowFilterOption(string Key, string Label)
{
    public override string ToString() => Label;
}

// The filters a window was left with (kept in ui-settings.json for the next window).
public sealed record RelationWindowFilterState(string Game, string Plane, string Category, bool OnlyUnused)
{
    public static readonly RelationWindowFilterState None = new(string.Empty, string.Empty, string.Empty, false);
}

// The whole list of one game (aircraft) and its categories (engine relations browse).
public sealed record RelationWindowBrowse(IReadOnlyList<BuilderSearchResultItem> Rows, IReadOnlyList<string> Categories);

// The data a relation window shows (MainWindowViewModel.LoadRelationWindowDataAsync).
public sealed record RelationWindowData(bool IsAxis, string Groups, string Bind, IReadOnlyList<RelationWindowAction> Actions);

// One action of the relation: its game, title, id and (DCS) aircraft.
public sealed partial class RelationWindowAction : ObservableObject
{
    public RelationWindowAction(string game, string id, string title, IReadOnlyList<string> planes)
    {
        Game = game;
        Id = id;
        Title = title;
        Planes = planes;
    }

    public string Game { get; }

    public string GameName => DisplayText.Game(Game);

    public string Id { get; }

    public string Title { get; }

    public IReadOnlyList<string> Planes { get; }

    public string PlanesCsv => string.Join(", ", Planes);

    public bool IsDcs => string.Equals(Game, "DCS", StringComparison.OrdinalIgnoreCase);

    public string PlanesSummary => !IsDcs ? string.Empty : Planes.Count == 0 ? T("No active aircraft") : Planes.Count <= 3
        ? PlanesCsv
        : T("{0} (+{1} more)", string.Join(", ", Planes.Take(3)), Planes.Count - 3);

    // "Aircraft..." of a DCS action: the list as text (comma separated), Apply puts it in.
    [ObservableProperty]
    private bool isEditingPlanes;

    [ObservableProperty]
    private string planesEditText = string.Empty;

    // The ticks of "Aircraft..." (null: not loaded, or no list for the id: the text box).
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAircraftChecks))]
    private AircraftSelector? aircraft;

    public bool HasAircraftChecks => Aircraft != null;
}
