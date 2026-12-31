using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JoyPro.DeviceReference;
using JoyPro.Gui.Localization;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;

namespace JoyPro.Gui.ViewModels;

// The Layout page's keyboard and mouse: picked under the device list like a device, shown by Views/KeyboardView.axaml
// (KeyboardViewModel) in the place of the picture. Binding a key goes the way of the pictures: WorkspaceBindTarget,
// the relation list, Bind here and Unbind (MainWindowViewModel.LayoutWorkspace.cs).
public sealed partial class MainWindowViewModel
{
    private KeyboardViewModel? keyboardOverview;
    private KeyboardViewSettings keyboardSettings = new(null, null, null, null);
    private string keyboardBindKey = string.Empty;

    // The keyboard or the mouse is shown instead of a device's picture.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LayoutShowsDevicePicture), nameof(IsKeyboardPicked), nameof(IsMousePicked))]
    private bool layoutShowsKeyboard;

    // The games' own keys (Services/GameKeySource.cs); set before the view is opened.
    internal IGameKeySource GameKeySource
    {
        get => gameKeySource ??= new EngineGameKeySource(ReadGameKeyUsesAsync);
        set => gameKeySource = value;
    }

    private IGameKeySource? gameKeySource;

    // The engine's answer, "" when it had none. In the background: the page stays usable.
    private async Task<string> ReadGameKeyUsesAsync(string game, IReadOnlyList<string> planes)
    {
        List<string> args = ["keys", "uses", "--game", game];
        foreach (string plane in planes)
            args.AddRange(["--aircraft", plane]);
        string path = ExportPathOf(game).Trim();
        if (path.Length > 0)
            args.AddRange(["--path", path]);
        EngineCommandResult? result = await RunEngineAsync(args, includeProfile: true, mutatesProfile: false, busyLabel: N("Reading the game's keys..."), forceText: false, background: true, countsAsBusy: false, lowPriority: true);
        return result?.ExitCode == 0 ? ExtractJsonPayload(result.StandardOutput) : string.Empty;
    }

    private bool KeyboardIsOnScreen => LayoutShowsKeyboard && CurrentStage == UiStage.Layout;

    private void OnKeyboardStageChanged()
    {
        if (KeyboardIsOnScreen && keyboardOverview != null)
            _ = keyboardOverview.ReadGameKeysAsync();
    }

    public KeyboardViewModel KeyboardOverview => keyboardOverview ??= CreateKeyboardOverview();

    // For the view: nothing before the keyboard was opened once.
    public KeyboardViewModel? KeyboardPage => keyboardOverview;

    public bool LayoutShowsDevicePicture => !LayoutShowsKeyboard;

    public bool IsKeyboardPicked => LayoutShowsKeyboard && KeyboardOverview.IsKeyboard;

    public bool IsMousePicked => LayoutShowsKeyboard && KeyboardOverview.IsMouse;

    public string KeyboardCardText => DeviceCardText(KeyboardBoards.Keyboard);

    public string MouseCardText => DeviceCardText(KeyboardBoards.Mouse);

    private string DeviceCardText(string device)
    {
        int count = AllBoundInputs().Count(b => string.Equals(b.Device.Trim(), device, StringComparison.OrdinalIgnoreCase));
        return count == 0 ? T("No binds") : Loc.Plural("{0} bind", "{0} binds", count);
    }

    private KeyboardViewModel CreateKeyboardOverview()
    {
        KeyboardViewModel view = new() { GameKeys = GameKeySource, IsShown = () => KeyboardIsOnScreen };
        view.LoadSettings(keyboardSettings.Size, keyboardSettings.Layout, keyboardSettings.Shape, keyboardSettings.EveryCombination);
        view.Filter.IsGameHidden = IsGameHidden;
        if (ListPrefs.Filters.TryGetValue(view.Filter.Page, out ListFilterState? state))
            view.Filter.LoadState(state);
        view.FiltersChanged += (_, _) => RememberFilter(view.Filter);
        view.SettingChanged += (_, _) =>
        {
            keyboardSettings = new(view.SelectedSize?.Id, view.SelectedLayout?.Id, view.SelectedShape?.Id, view.ShowsAll);
            SaveUiSettings();
        };
        view.SelectionChanged += (_, _) => OnKeyboardSelectionChanged();
        return view;
    }

    // "Keyboard" or "Mouse" picked in the device list.
    [RelayCommand]
    private void ShowKeyboardOrMouse(string? device)
    {
        LayoutShowsKeyboard = true;
        KeyboardOverview.IsMouse = KeyboardBoards.IsMouse(device);
        OnPropertyChanged(nameof(KeyboardPage));
        // The device's card is picked again with a click, also the one shown last.
        SelectedLayoutSuggestion = null;
        FillKeyboardOverview();
        OnPropertyChanged(nameof(IsKeyboardPicked));
        OnPropertyChanged(nameof(IsMousePicked));
        UpdateLiveInputMonitor();
    }

    partial void OnLayoutShowsKeyboardChanged(bool value)
    {
        if (!value && keyboardOverview != null)
            keyboardOverview.SelectedKey = string.Empty;
        VisualAssignStatus = string.Empty;
        RebuildLayoutBindCandidates();
    }

    // The binds, relations or modifiers were read again.
    private void OnBindsReloadedForKeyboard()
    {
        OnPropertyChanged(nameof(KeyboardCardText));
        OnPropertyChanged(nameof(MouseCardText));
        if (LayoutShowsKeyboard)
            FillKeyboardOverview();
    }

    private void FillKeyboardOverview()
    {
        Dictionary<string, RelationListItem> relations = new(StringComparer.OrdinalIgnoreCase);
        foreach (RelationListItem relation in allRelations)
            relations.TryAdd(relation.Name, relation);
        List<KeyboardBind> rows = [];
        foreach (BindListItem bind in AllBoundInputs().Where(b => KeyboardBoards.IsKeyboardOrMouse(b.Device)))
        {
            RelationListItem? relation = relations.GetValueOrDefault(bind.RelationName);
            rows.Add(new KeyboardBind(bind.RelationName, bind.DisplayName, bind.Device.Trim(), bind.Input, bind.ModifierList, relationSubjects.GetValueOrDefault(bind.RelationName),
                relation == null ? string.Empty : AircraftOfRelation(relation), relation == null ? string.Empty : string.Join(", ", relation.ActionTitles.Take(12))));
        }
        KeyboardOverview.SetProfile(rows, ModifierItems.Select(m => (m.Name, m.PrimaryDevice, m.PrimaryInput)));
    }

    // "DCS World: F-16C, F-100D · MSFS 2020".
    private static string AircraftOfRelation(RelationListItem relation)
    {
        const int most = 6;
        List<string> games = [];
        foreach (IGrouping<string, string> game in relation.ActiveGamePlanes.Where(p => p.Contains('|')).GroupBy(p => p[..p.IndexOf('|')], p => p[(p.IndexOf('|') + 1)..], StringComparer.OrdinalIgnoreCase)
                     .OrderBy(g => DisplayText.Game(g.Key), StringComparer.CurrentCultureIgnoreCase))
        {
            List<string> planes = game.Where(p => p.Length > 0 && !p.Equals(game.Key, StringComparison.OrdinalIgnoreCase))
                .Select(p => RelationListItem.AircraftNames.TryGetValue(p, out string? name) && name.Length > 0 ? name : p).Order(StringComparer.CurrentCultureIgnoreCase).ToList();
            string list = string.Join(", ", planes.Take(most));
            if (planes.Count > most)
                list = T("{0} +{1} more", list, planes.Count - most);
            games.Add(DisplayText.Game(game.Key) + (list.Length > 0 ? ": " + list : string.Empty));
        }
        return string.Join(" · ", games);
    }

    // ---- binding a key ----

    // The Bind panel works on the keyboard view, not on the picture behind it.
    private bool BindsOnKeyboard => LayoutShowsKeyboard && CurrentStage == UiStage.Layout && IsDevicePicturesSection;

    private string WorkspaceBindDevice() => BindsOnKeyboard ? KeyboardOverview.Device : ResolveLayoutEditorContextDevice();

    private (string Input, string Modifier, string Label, bool Axis)? KeyboardBindTarget()
    {
        KeyboardViewModel view = KeyboardOverview;
        return view.HasSelection ? (view.SelectedKey, view.SelectedModifiers(), view.SelectedTitle, view.SelectedIsAxis) : null;
    }

    private void OnKeyboardSelectionChanged()
    {
        if (!BindsOnKeyboard)
            return;
        if (keyboardBindKey != KeyboardOverview.SelectedKey)
        {
            keyboardBindKey = KeyboardOverview.SelectedKey;
            VisualAssignStatus = string.Empty;
            LayoutBindSearch = string.Empty;
        }
        RebuildLayoutBindCandidates();
    }

    // The relation picked for the key is on another input already: the key can come to it or replace that input.
    private BindListItem? PickedRelationElsewhere()
    {
        if (!BindsOnKeyboard || WorkspaceBindTarget() is not { } target || (SelectedLayoutBindCandidate ?? string.Empty).Length == 0)
            return null;
        if (string.Equals(CurrentRelationOf(target.Input, target.Modifier), SelectedLayoutBindCandidate, StringComparison.OrdinalIgnoreCase))
            return null;
        return allBinds.FirstOrDefault(b => b.HasBind && string.Equals(b.RelationName, SelectedLayoutBindCandidate, StringComparison.OrdinalIgnoreCase));
    }

    public bool KeyboardPickIsElsewhere => PickedRelationElsewhere() != null;

    public bool KeyboardPickIsNew => HasVisualAssignPreview && !KeyboardPickIsElsewhere && !VisualAssignPickIsHere;

    // The picked relation is on the key already.
    public bool VisualAssignPickIsHere => WorkspaceBindTarget() is { } target && (SelectedLayoutBindCandidate ?? string.Empty).Length > 0 &&
                                          string.Equals(CurrentRelationOf(target.Input, target.Modifier), SelectedLayoutBindCandidate, StringComparison.OrdinalIgnoreCase);

    // "Gear is on WarBRD · BTN 8 now." and, on a key that has a bind, "Fire takes the place of Gear."
    public string KeyboardBindNote
    {
        get
        {
            if (!BindsOnKeyboard || WorkspaceBindTarget() is not { } target)
                return string.Empty;
            List<string> notes = [];
            string current = CurrentRelationOf(target.Input, target.Modifier);
            if (HasVisualAssignPreview && current.Length > 0 && !VisualAssignPickIsHere)
                notes.Add(T("'{0}' loses this key.", current));
            if (PickedRelationElsewhere() is { } other)
                notes.Add(T("'{0}' is on {1} now.", other.DisplayName, other.BindLabel));
            return string.Join(" ", notes);
        }
    }

    public bool HasKeyboardBindNote => KeyboardBindNote.Length > 0;

    public bool ShowsKeyboardStatus => HasVisualAssignStatus && !HasKeyboardBindNote;

    private void NotifyKeyboardBind()
    {
        OnPropertyChanged(nameof(ShowsKeyboardStatus));
        OnPropertyChanged(nameof(KeyboardPickIsElsewhere));
        OnPropertyChanged(nameof(KeyboardPickIsNew));
        OnPropertyChanged(nameof(VisualAssignPickIsHere));
        OnPropertyChanged(nameof(KeyboardBindNote));
        OnPropertyChanged(nameof(HasKeyboardBindNote));
    }

    // The key becomes one more input of the relation, which keeps its stick (multi-bind).
    [RelayCommand]
    private async Task AddKeyToRelationAsync()
    {
        if (WorkspaceBindTarget() is not { } target || PickedRelationElsewhere() is not { } bind)
            return;
        string relation = bind.RelationName, current = CurrentRelationOf(target.Input, target.Modifier);
        if (current.Length > 0 && !await RemoveInputOfRelationAsync(current, WorkspaceBindDevice(), target.Input, target.Modifier, target.Label))
        {
            ReportVisualAssign(T("The change failed; see Engine Output."), ok: false);
            return;
        }
        List<string> args = ["binds", "extra", "add", relation, "--device", WorkspaceBindDevice(), "--input", target.Input];
        foreach (string name in CalloutCombos.Split(target.Modifier))
            args.AddRange(["--modifier", ModifierArgument(name)]);
        EngineCommandResult? result = await RunEngineAsync(args, includeProfile: true, mutatesProfile: true, busyLabel: N("Adding another input..."));
        bool ok = result?.ExitCode == 0;
        await RefreshBindsAndModifiersAfterChangeAsync();
        // Without modifiers of its own the engine gives the new input the main one's: a key is wanted as it was picked.
        ExtraBindRow? added = allBinds.FirstOrDefault(b => b.RelationName == relation)?.ExtraBinds
            .LastOrDefault(e => KeyboardBoards.IsKeyboardOrMouse(e.Device) && KeyboardBoards.Canonical(e.Input) == target.Input);
        if (ok && target.Modifier.Length == 0 && added is { Modifiers.Count: > 0 })
        {
            result = await RunEngineAsync(["binds", "extra", "set", relation, added.Number.ToString(System.Globalization.CultureInfo.InvariantCulture), "--clear-modifiers"],
                includeProfile: true, mutatesProfile: true, busyLabel: N("Adding another input..."));
            ok = result?.ExitCode == 0;
            await RefreshBindsAndModifiersAfterChangeAsync();
        }
        ReportVisualAssign(ok ? T("{0} is on {1} too now.", relation, target.Label) : T("The change failed; see Engine Output."), ok);
    }

    // Ctrl, Shift, Alt picked above the keyboard before the profile has such a modifier: the key itself is given to the engine.
    private string ModifierArgument(string name) =>
        !ModifierNames.Contains(name, StringComparer.OrdinalIgnoreCase) && KeyboardModifiers.SlotOfKey(KeyboardBoards.Canonical(name)).Length > 0 ? name + "§Keyboard§" + name + "§False" : name;

    [RelayCommand]
    private Task OpenKeyboardRelationAsync(string? relation) => string.IsNullOrEmpty(relation) ? Task.CompletedTask : OpenRelationFromSearchAsync(relation);

    // Cheat sheets and kneeboard pages of the keyboard and the mouse: the engine draws them itself, as this page shows
    // them (size, labels, shape). False for every other device.
    internal bool AddKeyboardSheet(List<string> args, string device)
    {
        if (!KeyboardBoards.IsKeyboardOrMouse(device))
            return false;
        args.AddRange(["--device", KeyboardBoards.IsMouse(device) ? KeyboardBoards.Mouse : KeyboardBoards.Keyboard]);
        if (KeyboardBoards.IsKeyboard(device))
            args.AddRange(["--keyboard-size", keyboardSettings.Size ?? "full", "--keyboard-labels", keyboardSettings.Layout ?? KeyboardBoards.Automatic, "--keyboard-shape", keyboardSettings.Shape ?? KeyboardBoards.Automatic]);
        return true;
    }

    // ---- the picture ----

    // "Keyboard · Ctrl · F-16C_50".
    internal string KeyboardPictureHeading()
    {
        KeyboardViewModel view = KeyboardOverview;
        string held = string.Join(" + ", view.Slots.Where(s => s.IsOn).Select(s => s.Label));
        return string.Join(" · ", new[] { view.Heading, view.ShowsAll ? T("Every combination") : held, view.Filter.HasGameFilter ? view.Filter.TickedGameNames : string.Empty }.Where(t => t.Length > 0));
    }

    internal void SaveKeyboardPicture(string path, bool dark)
    {
        try
        {
            Views.Controls.KeyboardCanvas.SavePicture(KeyboardOverview, path, KeyboardPictureHeading(), dark);
            StatusText = T("Saved: {0}", path);
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            StatusText = T("The picture could not be saved: {0}", ex.Message);
        }
    }

    private sealed record KeyboardViewSettings(string? Size, string? Layout, string? Shape, bool? EveryCombination);
}
