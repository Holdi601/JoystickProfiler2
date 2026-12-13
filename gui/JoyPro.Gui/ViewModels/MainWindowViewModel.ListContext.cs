using System;
using System.Linq;
using JoyPro.Gui.Models;

namespace JoyPro.Gui.ViewModels;

// The Relations and Binds pages share their context (owner, 2.7.10): the search, the filters (games and aircraft,
// groups, devices, bound / not bound, axis / button, the search scope) and the open relation go along when the user
// switches from one page to the other, both ways, also with another page in between. Each page keeps its own sort. The
// filters are remembered as before (list-preferences.json), so both pages start with the context they were left with.
public sealed partial class MainWindowViewModel
{
    // The list page the user worked on last (Relations or Binds); null before the first one.
    private UiStage? lastListStage;

    // The relation the user opened last on either page (a selection, a jump, a new relation).
    private string contextRelation = string.Empty;

    // The Binds page's rows were not there yet when the context came over: selected once they are.
    private string pendingBindContext = string.Empty;

    private bool syncingListContext;

    // Called from OnCurrentStageChanged(old, new) (MainWindowViewModel.UiModes.cs).
    private void OnListPageEntered(UiStage oldValue, UiStage newValue)
    {
        if (newValue is not (UiStage.Relations or UiStage.Binds))
        {
            pendingBindContext = string.Empty;
            return;
        }
        if (lastListStage is UiStage from && from != newValue)
            SyncListContext(fromRelations: from == UiStage.Relations);
        lastListStage = newValue;
    }

    // The open relation: what the user picked last on either page.
    private void NoteContextRelation(string? name)
    {
        if (syncingListContext || string.IsNullOrWhiteSpace(name))
            return;
        contextRelation = name.Trim();
    }

    internal void SyncListContext(bool fromRelations)
    {
        EnsureListFilters();
        syncingListContext = true;
        try
        {
            ListFilterViewModel source = fromRelations ? RelationFilter : BindFilter;
            ListFilterViewModel target = fromRelations ? BindFilter : RelationFilter;
            ListFilterState state = source.ToState();
            if (!SameFilterState(state, target.ToState()))
                target.LoadState(state);
            if (fromRelations)
            {
                if (!string.Equals(BindSearchText, RelationSearchText, StringComparison.Ordinal))
                    BindSearchText = RelationSearchText;
            }
            else if (!string.Equals(RelationSearchText, BindSearchText, StringComparison.Ordinal))
            {
                RelationSearchText = BindSearchText;
            }
        }
        finally
        {
            syncingListContext = false;
        }

        string name = contextRelation;
        if (name.Length == 0)
            return;
        if (fromRelations)
        {
            if (string.Equals(SelectedBind?.RelationName, name, StringComparison.OrdinalIgnoreCase))
                return;
            BindListItem? bind = Binds.FirstOrDefault(b => string.Equals(b.RelationName, name, StringComparison.OrdinalIgnoreCase));
            if (bind != null)
                SelectedBind = bind;
            else
                pendingBindContext = name;
        }
        else if (!string.Equals(SelectedRelation?.Name, name, StringComparison.OrdinalIgnoreCase))
        {
            SelectRelationByName(name);
        }
    }

    // The Binds page's list was filled (ApplyBindFilter): the relation that came over from Relations is selected now.
    private void SelectPendingBindContext()
    {
        if (pendingBindContext.Length == 0 || CurrentStage != UiStage.Binds)
            return;
        BindListItem? bind = Binds.FirstOrDefault(b => string.Equals(b.RelationName, pendingBindContext, StringComparison.OrdinalIgnoreCase));
        if (bind == null)
            return;
        pendingBindContext = string.Empty;
        if (!ReferenceEquals(SelectedBind, bind))
            SelectedBind = bind;
    }

    private static bool SameFilterState(ListFilterState a, ListFilterState b) =>
        a.Groups.SequenceEqual(b.Groups, StringComparer.OrdinalIgnoreCase) &&
        a.Games.SequenceEqual(b.Games, StringComparer.OrdinalIgnoreCase) &&
        a.Planes.SequenceEqual(b.Planes, StringComparer.OrdinalIgnoreCase) &&
        a.Devices.SequenceEqual(b.Devices, StringComparer.OrdinalIgnoreCase) &&
        a.NoActionInGames == b.NoActionInGames &&
        string.Equals(a.Bound, b.Bound, StringComparison.Ordinal) &&
        string.Equals(a.Kind, b.Kind, StringComparison.Ordinal) &&
        string.Equals(a.SearchScope, b.SearchScope, StringComparison.Ordinal);
}
