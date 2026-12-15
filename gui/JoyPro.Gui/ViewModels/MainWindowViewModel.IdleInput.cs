using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;

namespace JoyPro.Gui.ViewModels;

// The control first, then what it does (GitHub #16, 2.7.13): follow input met a button or axis nothing is bound to. The
// Binds page then shows a card for it: search an action, Add makes a relation named after the action, on that input. Up
// to 2.7.12 it only said "nothing bound" and the user had to make the relation on the Relations page and record the
// button again. Below: the suggestions of "What it does > Add action..." while nothing is typed.
public sealed partial class MainWindowViewModel
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasIdleInput))]
    [NotifyPropertyChangedFor(nameof(ShowIdleInputCard))]
    [NotifyPropertyChangedFor(nameof(IdleInputTitle))]
    private string idleInput = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IdleInputTitle))]
    private string idleInputDevice = string.Empty;

    [ObservableProperty]
    private string idleInputSearchText = string.Empty;

    [ObservableProperty]
    private bool isIdleInputSearching;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasIdleInputStatus))]
    private string idleInputStatus = string.Empty;

    public ObservableCollection<BuilderSearchResultItem> IdleInputResults { get; } = [];

    public bool HasIdleInput => IdleInput.Length > 0;

    public bool ShowIdleInputCard => HasIdleInput && HasProfile;

    public bool HasIdleInputStatus => IdleInputStatus.Length > 0;

    public string IdleInputTitle => HasIdleInput
        ? T("{0} on {1}: nothing bound", DeviceMarkerText.ShortLabel(IdleInput), DisplayText.ShortDevice(IdleInputDevice))
        : string.Empty;

    private int idleInputSearchVersion;

    private void ShowIdleInput(string device, string input)
    {
        if (!IsBindsStage || (string.Equals(IdleInput, input, StringComparison.OrdinalIgnoreCase) && string.Equals(IdleInputDevice, device, StringComparison.OrdinalIgnoreCase)))
            return;
        bool otherKind = HasIdleInput && IsAxisToken(IdleInput) != IsAxisToken(input);
        IdleInputDevice = device;
        IdleInput = input;
        IdleInputStatus = string.Empty;
        // The typed words stay (the user tries another button for the same function); the hits are of the input's kind.
        if (otherKind && IdleInputSearchText.Trim().Length > 0)
            _ = SearchIdleInputAsync();
    }

    // Follow input went to a bound control: the card goes, unless the user is searching in it.
    private void LeaveIdleInput()
    {
        if (IdleInputSearchText.Trim().Length == 0)
            CloseIdleInput();
    }

    [RelayCommand]
    internal void CloseIdleInput()
    {
        idleInputSearchVersion++;
        IdleInput = string.Empty;
        IdleInputDevice = string.Empty;
        IdleInputSearchText = string.Empty;
        IdleInputStatus = string.Empty;
        IsIdleInputSearching = false;
        IdleInputResults.Clear();
    }

    [RelayCommand]
    internal async Task SearchIdleInputAsync()
    {
        int version = ++idleInputSearchVersion;
        string query = (IdleInputSearchText ?? string.Empty).Trim();
        if (!HasIdleInput || query.Length == 0)
        {
            IdleInputResults.Clear();
            IdleInputStatus = string.Empty;
            IsIdleInputSearching = false;
            return;
        }
        IsIdleInputSearching = true;
        try
        {
            List<BuilderSearchResultItem> found = await SearchActionsForRelationWindowAsync(query, IsAxisToken(IdleInput));
            if (version != idleInputSearchVersion)
                return;
            IdleInputResults.Clear();
            foreach (BuilderSearchResultItem item in found)
                IdleInputResults.Add(item);
            IdleInputStatus = found.Count == 0 ? T("Nothing found for '{0}'.", query) : string.Empty;
        }
        finally
        {
            if (version == idleInputSearchVersion)
                IsIdleInputSearching = false;
        }
    }

    // "Add": a relation named after the action, on the pressed input, one step in the history; its row is selected, so
    // "What it does" takes more actions and "Modifiers" the modifiers.
    [RelayCommand]
    internal async Task AddIdleInputActionAsync(BuilderSearchResultItem? item)
    {
        if (item == null || !HasIdleInput)
            return;
        string input = IdleInput;
        // The device as the profile already names it (another USB port, a renamed stick), else as Windows names it.
        string device = Binds.FirstOrDefault(b => b.HasBind && OverlayResolver.SameDevice(b.Device, IdleInputDevice))?.Device ?? IdleInputDevice;
        string name = UniqueRelationName(RelationNameFromTitle(item.DisplayTitle));
        if (!await RunRelationWindowChangeAsync(["relations", "add", name, IsAxisToken(input) ? "--axis" : "--button", "--node", item.NodeSpec,
                "--device", device, "--input", input], N("Adding relation...")))
        {
            IdleInputStatus = StatusText;
            return;
        }
        CloseIdleInput();
        contextRelation = name;
        FollowOnBindsPage(name);
        StatusText = T("Relation '{0}' created. Ctrl+Z undoes it.", name);
    }

    // ---- Suggestions in "What it does > Add action..." ----

    // What is listed under the search box: the relation's suggestions while nothing is typed, else the hits.
    [ObservableProperty]
    private bool isBindPeekSuggesting;

    private async Task LoadBindPeekSuggestionsAsync()
    {
        int version = ++bindPeekSearchVersion;
        string relation = SelectedBind?.RelationName ?? string.Empty;
        BindPeekSearchResults.Clear();
        BindPeekAddStatus = string.Empty;
        IsBindPeekSuggesting = false;
        if (relation.Length == 0 || !ShowAutoTools)
            return;
        IsBindPeekSearching = true;
        try
        {
            EngineCommandResult? result = await RunEngineAsync(["relations", "suggest", relation, "--min", "medium", "--limit", "12", .. SuggestGameArgs()], includeProfile: true,
                mutatesProfile: false, busyLabel: N("Finding suggestions..."), forceText: false, background: true, stillWanted: () => version == bindPeekSearchVersion);
            if (version != bindPeekSearchVersion || result == null || result.ExitCode != 0)
                return;
            foreach (BuilderSearchResultItem item in ParseBindPeekSuggestions(result.StandardOutput, IsAxisRelation(relation)))
                BindPeekSearchResults.Add(item);
            IsBindPeekSuggesting = BindPeekSearchResults.Count > 0;
        }
        finally
        {
            if (version == bindPeekSearchVersion)
                IsBindPeekSearching = false;
        }
    }

    private List<BuilderSearchResultItem> ParseBindPeekSuggestions(string output, bool isAxis)
    {
        List<BuilderSearchResultItem> items = [];
        try
        {
            using JsonDocument doc = JsonDocument.Parse(ExtractJsonPayload(output));
            if (doc.RootElement.TryGetProperty("Suggestions", out JsonElement list) && list.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement s in list.EnumerateArray())
                {
                    if (!IsGameHidden(ReadJsonString(s, "Game")))
                        items.Add(new BuilderSearchResultItem(ReadJsonString(s, "Game"), ReadJsonString(s, "Id"), ReadJsonString(s, "Title"), string.Empty, isAxis,
                            ReadStringArray(s, "Planes"), ReadStringArray(s, "InOtherRelations"), ReadJsonString(s, "Why")));
                }
            }
        }
        catch (JsonException)
        {
            // No suggestions: the search still works.
        }
        return items;
    }
}
