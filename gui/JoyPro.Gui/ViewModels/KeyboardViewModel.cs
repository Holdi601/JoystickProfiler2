using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JoyPro.DeviceReference;
using JoyPro.Gui.Localization;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;

namespace JoyPro.Gui.ViewModels;

// A bind of the profile on a key or a mouse input, with what the view tells about it.
public sealed record KeyboardBind(string Relation, string Title, string Device, string Input, IReadOnlyList<string> Modifiers, FilterSubject? Subject, string Aircraft, string Actions);

public sealed record KeyboardChoice(string Id, string Title);

// One of the modifier buttons above the keyboard.
public sealed partial class KeyboardSlotItem : ObservableObject
{
    private readonly KeyboardViewModel owner;

    public KeyboardSlotItem(KeyboardViewModel owner, string slot, string label, string tip)
    {
        this.owner = owner;
        Slot = slot;
        Label = label;
        Tip = tip;
    }

    public string Slot { get; }

    public string Label { get; }

    public string Tip { get; }

    [ObservableProperty]
    private bool isOn;

    [RelayCommand]
    private void Toggle() => owner.ToggleSlot(Slot);
}

// A bind or a game's own use of the selected key (the panel under the keyboard).
public sealed class KeyboardUseRow
{
    public string Title { get; init; } = string.Empty;

    public string Combination { get; init; } = string.Empty;

    public string Aircraft { get; init; } = string.Empty;

    public string Detail { get; init; } = string.Empty;

    // Empty for a game's own use.
    public string Relation { get; init; } = string.Empty;

    // The profile's names of its modifiers, as the bind has them.
    public IReadOnlyList<string> Modifiers { get; init; } = [];

    public IReadOnlyList<string> Slots { get; init; } = [];

    public bool IsConflict { get; init; }

    public string EffectText { get; init; } = string.Empty;

    public bool HasEffect => EffectText.Length > 0;

    public bool IsProfile => Relation.Length > 0;

    public bool IsGame => !IsProfile;

    public bool HasAircraft => Aircraft.Length > 0;

    public bool HasDetail => Detail.Length > 0;
}

// The keyboard and the mouse of the Layout page: which board is drawn (size, shape, labels), which modifiers are held,
// what every key does (KeyboardSheet) under the page's filters, and the selected key. The main window gives it the
// binds and does the binding (MainWindowViewModel.KeyboardView.cs); Views/Controls/KeyboardCanvas.cs draws it.
public sealed partial class KeyboardViewModel : ObservableObject
{
    public static readonly string[] Shapes = [KeyboardBoards.Automatic, "iso", "ansi"];

    // The texts of keyboards.json, for the translations.
    internal static readonly string[] MouseTexts =
    [
        N("Left button"), N("Right button"), N("Press the wheel"), N("Wheel up"), N("Wheel down"), N("Turn the wheel (axis)"), N("Side button, front"), N("Side button, back"),
        N("Move left and right"), N("Move forward and back")
    ];

    internal static readonly string[] SizeTexts = [N("Full size"), N("Without number block"), N("Compact, 75 %"), N("Compact, 65 %"), N("Compact, 60 %")];

    private readonly Dictionary<bool, (KeyboardBoard Board, List<KeyCell> Cells)> drawn = [];
    private readonly HashSet<string> slots = new(StringComparer.OrdinalIgnoreCase);
    private List<KeyboardBind> binds = [];
    private KeyboardModifiers modifiers = new();
    private IReadOnlyList<SheetGameUse> gameUses = [];
    private CancellationTokenSource? reading;
    private string? readGames;
    private KeyLabels? labels;
    private bool loading;

    public KeyboardViewModel()
    {
        SizeChoices = KeyboardBoards.Sizes.Select(s => new KeyboardChoice(s.Key, T(s.Value))).ToList();
        ShapeChoices = [new(KeyboardBoards.Automatic, T("Shape of the layout")), new("iso", T("ISO (tall Enter)")), new("ansi", T("ANSI (flat Enter)"))];
        selectedSize = SizeChoices[0];
        selectedShape = ShapeChoices[0];
        selectedLayout = LayoutChoices[0];
        Filter.Changed += (_, _) =>
        {
            FiltersChanged?.Invoke(this, EventArgs.Empty);
            _ = ReadGameKeysAsync();
            Refresh();
        };
        Filter.ClearSearchRequested += (_, _) => SearchText = string.Empty;
        RebuildSlots();
    }

    // The view's own ticks (groups, games with their aircraft) and its search, as on the Relations and Binds pages.
    public ListFilterViewModel Filter { get; } = new("keyboard");

    public IGameKeySource GameKeys { get; set; } = new NoGameKeySource();

    // The filters changed (to remember them) / a setting of the view changed / everything is drawn again.
    public event EventHandler? FiltersChanged;

    public event EventHandler? SettingChanged;

    public event EventHandler? Redraw;

    // Another key or bind is selected.
    public event EventHandler? SelectionChanged;

    public IReadOnlyList<KeyboardChoice> SizeChoices { get; }

    public IReadOnlyList<KeyboardChoice> ShapeChoices { get; }

    private List<KeyboardChoice>? layoutChoices;

    public IReadOnlyList<KeyboardChoice> LayoutChoices
    {
        get
        {
            if (layoutChoices == null)
            {
                KeyLabels windows = KeyboardBoards.Labels(KeyboardBoards.Automatic);
                layoutChoices = [new(KeyboardBoards.Automatic, windows.Title.Length > 0 ? T("As in Windows ({0})", windows.Title) : T("As in Windows"))];
                layoutChoices.AddRange(KeyboardBoards.Layouts.Select(l => new KeyboardChoice(l.Key, l.Value)));
            }
            return layoutChoices;
        }
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsKeyboard), nameof(Heading))]
    private bool isMouse;

    [ObservableProperty]
    private KeyboardChoice? selectedSize;

    [ObservableProperty]
    private KeyboardChoice? selectedLayout;

    [ObservableProperty]
    private KeyboardChoice? selectedShape;

    // Every combination at once instead of the one held.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPlain))]
    private bool showsAll;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    private string selectedKey = string.Empty;

    [ObservableProperty]
    private KeyboardUseRow? selectedRow;

    [ObservableProperty]
    private string searchText = string.Empty;

    public bool IsKeyboard => !IsMouse;

    public string Device => IsMouse ? KeyboardBoards.Mouse : KeyboardBoards.Keyboard;

    public string Heading => IsMouse ? T("Mouse") : T("Keyboard");

    public ObservableCollection<KeyboardSlotItem> Slots { get; } = [];

    // No modifier held.
    public bool IsPlain => !ShowsAll && slots.Count == 0;

    public bool HasSelection => SelectedKey.Length > 0;

    // ---- what the main window gives ----

    public void SetProfile(IEnumerable<KeyboardBind> all, IEnumerable<(string Name, string Device, string Input)> profileModifiers)
    {
        binds = all.ToList();
        modifiers = new KeyboardModifiers();
        foreach ((string name, string device, string input) in profileModifiers)
            modifiers.Add(name, device, input);
        Filter.SetSubjects(binds.Where(b => b.Subject != null).Select(b => b.Subject!).DistinctBy(s => s.Name).ToList());
        RebuildSlots();
        ForgetGameKeys();
        Refresh();
    }

    // How many binds of the profile are on the device (the card in the device list).
    public int BindCount(string device) => binds.Count(b => string.Equals(b.Device, device, StringComparison.OrdinalIgnoreCase));

    public void LoadSettings(string? size, string? layout, string? shape, bool? all)
    {
        loading = true;
        SelectedSize = SizeChoices.FirstOrDefault(c => c.Id == size) ?? SizeChoices[0];
        SelectedLayout = LayoutChoices.FirstOrDefault(c => c.Id == layout) ?? LayoutChoices[0];
        SelectedShape = ShapeChoices.FirstOrDefault(c => c.Id == shape) ?? ShapeChoices[0];
        ShowsAll = all ?? false;
        loading = false;
    }

    // The Windows layout may have changed since (the window comes to the front).
    public void RefreshWindowsLayout()
    {
        if (SelectedLayout?.Id != KeyboardBoards.Automatic)
            return;
        string before = labels?.LayoutId ?? string.Empty;
        labels = null;
        if (Labels.LayoutId == before)
            return;
        layoutChoices = null;
        loading = true;
        OnPropertyChanged(nameof(LayoutChoices));
        SelectedLayout = LayoutChoices[0];
        loading = false;
        Refresh();
    }

    // ---- the modifier buttons ----

    // Ctrl, Shift, Alt always; the profile's own modifiers when the device has a bind with one (or they are keys).
    private void RebuildSlots()
    {
        List<string> own = binds.Where(b => string.Equals(b.Device, Device, StringComparison.OrdinalIgnoreCase)).SelectMany(b => modifiers.SlotsOf(b.Modifiers))
            .Concat(modifiers.NamesOfKeys().SelectMany(g => g).Select(modifiers.SlotOf)).Concat(slots)
            .Distinct(StringComparer.OrdinalIgnoreCase).Where(s => !KeyboardModifiers.KeyboardSlots.Contains(s, StringComparer.OrdinalIgnoreCase)).ToList();
        List<string> wanted = KeyboardModifiers.Sorted(KeyboardModifiers.KeyboardSlots.Concat(own));
        if (!wanted.SequenceEqual(Slots.Select(s => s.Slot)))
        {
            Slots.Clear();
            foreach (string slot in wanted)
                Slots.Add(new KeyboardSlotItem(this, slot, SlotLabel(slot), T("What the keys do while {0} is held", SlotLabel(slot))));
        }
        foreach (KeyboardSlotItem item in Slots)
            item.IsOn = !ShowsAll && slots.Contains(item.Slot);
        OnPropertyChanged(nameof(IsPlain));
    }

    // "Strg" on a German keyboard.
    private string SlotLabel(string slot) => slot switch
    {
        KeyboardModifiers.Ctrl => Labels.Of("LeftControl"),
        KeyboardModifiers.Shift => Labels.Of("LeftShift"),
        KeyboardModifiers.Alt => Labels.Of("LeftAlt"),
        KeyboardModifiers.Win => Labels.Of("LeftWindowsKey"),
        _ => slot
    };

    internal void ToggleSlot(string slot)
    {
        if (ShowsAll)
        {
            slots.Clear();
            ShowsAll = false;
        }
        if (!slots.Remove(slot))
            slots.Add(slot);
        CombinationChanged();
    }

    [RelayCommand]
    private void ShowPlain()
    {
        slots.Clear();
        ShowsAll = false;
        CombinationChanged();
    }

    [RelayCommand]
    private void ShowEveryCombination()
    {
        slots.Clear();
        ShowsAll = !ShowsAll;
        CombinationChanged();
    }

    private void CombinationChanged()
    {
        RebuildSlots();
        Refresh();
    }

    partial void OnShowsAllChanged(bool value)
    {
        if (value)
            slots.Clear();
        RebuildSlots();
        OnSettingChanged();
    }

    // A box that closes or gets a new list takes its choice away for a moment: the last one stays.
    partial void OnSelectedSizeChanged(KeyboardChoice? oldValue, KeyboardChoice? newValue)
    {
        if (newValue == null)
            SelectedSize = oldValue ?? SizeChoices[0];
        else
            OnSettingChanged();
    }

    partial void OnSelectedShapeChanged(KeyboardChoice? oldValue, KeyboardChoice? newValue)
    {
        if (newValue == null)
            SelectedShape = oldValue ?? ShapeChoices[0];
        else
            OnSettingChanged();
    }

    partial void OnSelectedLayoutChanged(KeyboardChoice? oldValue, KeyboardChoice? newValue)
    {
        if (newValue == null)
        {
            SelectedLayout = oldValue ?? LayoutChoices[0];
            return;
        }
        labels = null;
        Slots.Clear();
        RebuildSlots();
        OnSettingChanged();
    }

    private void OnSettingChanged()
    {
        if (!loading)
            SettingChanged?.Invoke(this, EventArgs.Empty);
        Refresh();
    }

    partial void OnIsMouseChanged(bool value)
    {
        SelectedKey = string.Empty;
        RebuildSlots();
        Refresh();
    }

    partial void OnSearchTextChanged(string value)
    {
        Filter.SearchText = value ?? string.Empty;
        Refresh();
    }

    // ---- what is drawn ----

    public KeyLabels Labels => labels ??= KeyboardBoards.Labels(SelectedLayout?.Id ?? KeyboardBoards.Automatic);

    // The button that opens the choices: size and labels.
    public string BoardText => (SelectedSize ?? SizeChoices[0]).Title + " \u00B7 " + Labels.Title;

    public string Shape => SelectedShape?.Id is "iso" or "ansi" ? SelectedShape.Id : Labels.Shape;

    // The board and its keys; narrow = the blocks on the right go below the letters. Kept until something changes.
    public (KeyboardBoard Board, List<KeyCell> Cells) Drawn(bool narrow)
    {
        narrow &= !IsMouse;
        if (!drawn.TryGetValue(narrow, out (KeyboardBoard Board, List<KeyCell> Cells) made))
        {
            KeyboardBoard board = IsMouse ? KeyboardBoards.MouseBoard(UsedMouseInputs()) : KeyboardBoards.Board(SelectedSize?.Id ?? "full", Shape, narrow);
            made = (board, Cells(board, ShowsAll ? null : slots));
            drawn[narrow] = made;
        }
        return made;
    }

    private static string PartName(string name) => name.StartsWith("Button ", StringComparison.Ordinal) ? T("Button {0}", name[7..]) : T(name);

    private HashSet<string> UsedMouseInputs() =>
        new(binds.Where(b => KeyboardBoards.IsMouse(b.Device)).Select(b => KeyboardBoards.Canonical(b.Input)).Concat(gameUses.Select(g => KeyboardBoards.Canonical(g.Key))), StringComparer.OrdinalIgnoreCase);

    private List<KeyCell> Cells(KeyboardBoard board, ICollection<string>? held)
    {
        string text = SearchText.Trim();
        foreach (SheetGameUse use in gameUses)
            use.Dim = Filter.HasGroupFilter || (text.Length > 0 && !use.Title.Contains(text, StringComparison.CurrentCultureIgnoreCase) && !IsKeySearch(use.Key));
        return KeyboardSheet.Build(board, Labels, ShownUses(), gameUses, modifiers, held, PartName);
    }

    // The binds of the device in the ticked games; the ones a group or the search does not want are pale.
    private List<KeyUse> ShownUses()
    {
        List<KeyUse> uses = [];
        foreach (KeyboardBind bind in binds)
        {
            if (!string.Equals(bind.Device, Device, StringComparison.OrdinalIgnoreCase) || (bind.Subject != null && !Filter.MatchesGames(bind.Subject)))
                continue;
            bool wanted = bind.Subject == null || Filter.MatchesGroupsAndSearch(bind.Subject) || (IsKeySearch(bind.Input) && bind.Subject != null && Filter.MatchesGroups(bind.Subject));
            uses.Add(new KeyUse { Key = bind.Input, Modifiers = [.. bind.Modifiers], Title = bind.Title, Relation = bind.Relation, Dim = !wanted });
        }
        return uses;
    }

    // The search names the key itself ("F5").
    private bool IsKeySearch(string input)
    {
        string text = SearchText.Trim();
        string key = KeyboardBoards.Canonical(input);
        return text.Length > 0 && (string.Equals(KeyName(key), text, StringComparison.CurrentCultureIgnoreCase) || string.Equals(Labels.Of(key), text, StringComparison.CurrentCultureIgnoreCase) ||
                                   string.Equals(key, text, StringComparison.OrdinalIgnoreCase));
    }

    private void Refresh()
    {
        drawn.Clear();
        List<KeyCell> cells = Drawn(false).Cells;
        ProfileCount = cells.Count(c => c.State == KeyState.Profile);
        GameCount = cells.Count(c => c.State == KeyState.Game);
        ConflictCount = cells.Count(c => c.State == KeyState.Conflict);
        FreeCount = cells.Count(c => c.State == KeyState.Free);
        MissingCount = IsMouse ? 0 : KeyboardSheet.NotOnBoard(Drawn(false).Board, ShownUses()).Count;
        if (SelectedKey.Length > 0 && cells.All(c => c.Part.Id != SelectedKey))
            SelectedKey = string.Empty;
        RebuildRows();
        foreach (string name in new[] { nameof(ProfileText), nameof(GameText), nameof(ConflictText), nameof(FreeText), nameof(HasMissing), nameof(MissingText), nameof(BoardText), nameof(ShowsGameKeys), nameof(GameHint), nameof(HasGameHint) })
            OnPropertyChanged(name);
        Redraw?.Invoke(this, EventArgs.Empty);
    }

    public int ProfileCount { get; private set; }

    public int GameCount { get; private set; }

    public int ConflictCount { get; private set; }

    public int FreeCount { get; private set; }

    public int MissingCount { get; private set; }

    // The legend.
    public string ProfileText => T("Your binds: {0}", ProfileCount);

    public string GameText => T("Used by the game: {0}", GameCount);

    public string ConflictText => T("Both: {0}", ConflictCount);

    public string FreeText => T("Free: {0}", FreeCount);

    // For the picture: only the states it can show.
    public IEnumerable<(KeyState State, string Text)> Legend()
    {
        yield return (KeyState.Profile, ProfileText);
        if (ShowsGameKeys)
        {
            yield return (KeyState.Game, GameText);
            yield return (KeyState.Conflict, ConflictText);
        }
        yield return (KeyState.Free, FreeText);
    }

    public bool HasMissing => MissingCount > 0;

    public string MissingText => Loc.Plural("{0} bind is on a key this keyboard does not have", "{0} binds are on keys this keyboard does not have", MissingCount);

    // The games' own keys are known: they are asked for once a game or an aircraft is ticked.
    public bool ShowsGameKeys => GameKeys.IsAvailable && Filter.HasGameFilter;

    public bool HasGameHint => GameKeys.IsAvailable && !Filter.HasGameFilter;

    public string GameHint => T("Pick a game or an aircraft to see the keys the game itself uses.");

    [RelayCommand]
    private void ShowFullSize()
    {
        SelectedSize = SizeChoices[0];
        // The key beside the left Shift only exists on the ISO shape.
        if (HasMissing && Shape != "iso")
            SelectedShape = ShapeChoices.First(c => c.Id == "iso");
    }

    // ---- the games' own keys ----

    // False while another page is open: nothing is read then.
    internal Func<bool> IsShown { get; set; } = () => true;

    // The profile, the choices or a game changed: read again, now or when the view is open again.
    internal void ForgetGameKeys()
    {
        GameKeys.Forget();
        readGames = null;
        _ = ReadGameKeysAsync();
    }

    internal async Task ReadGameKeysAsync()
    {
        if (!IsShown())
            return;
        List<string> games = GameKeys.IsAvailable ? Filter.TickedGames() : [];
        string wanted = string.Join("\n", games);
        if (wanted == readGames)
            return;
        readGames = wanted;
        reading?.Cancel();
        CancellationTokenSource mine = reading = new CancellationTokenSource();
        IReadOnlyList<SheetGameUse> found = [];
        try
        {
            if (games.Count > 0)
                found = await GameKeys.ReadAsync(games, mine.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        if (mine.IsCancellationRequested)
            return;
        gameUses = found;
        Refresh();
    }

    // ---- the selected key ----

    public ObservableCollection<KeyboardUseRow> Rows { get; } = [];

    public bool HasNoRows => Rows.Count == 0;

    // "Ctrl + F5".
    public string SelectedTitle => SelectedKey.Length == 0 ? string.Empty : CombinationTitle(ShowsAll ? modifiers.SlotsOf(SelectedRow?.Modifiers ?? []) : KeyboardModifiers.Sorted(slots), SelectedKey);

    public string CombinationTitle(IEnumerable<string> held, string key) => string.Join(" + ", held.Select(SlotLabel).Append(KeyName(key)));

    // The key's name: its label, "Left Shift" in words where the label is only a sign, a mouse part's name.
    public string KeyName(string key)
    {
        if (KeyboardBoards.IsMouse(Device) && Drawn(false).Board.Part(key) is { } part)
            return PartName(part.Name);
        return Labels.LongOf(key, T);
    }

    public string SelectedState => SelectedCell() is not { } cell ? string.Empty : cell.State switch
    {
        KeyState.Conflict => T("Your profile and the game both use it"),
        KeyState.Profile => T("Bound in your profile"),
        KeyState.Game => T("Used by the game"),
        _ => cell.More > 0 ? T("Free here, bound with other modifiers") : T("Free")
    };

    // The axis of a mouse takes axis relations.
    public bool SelectedIsAxis => Drawn(false).Board.Part(SelectedKey)?.Axis == true;

    // The modifiers a bind on the selected key gets, by the profile's names: the ones of the bind shown there, else the
    // profile's modifier for each button that is on.
    public string SelectedModifiers()
    {
        if (SelectedRow is { IsProfile: true } row)
            return string.Join("+", row.Modifiers);
        return ShowsAll ? string.Empty : string.Join("+", KeyboardModifiers.Sorted(slots).Select(NameOfSlot));
    }

    // Left Ctrl before right Ctrl; without one in the profile the key itself (LCtrl).
    private string NameOfSlot(string slot)
    {
        ILookup<string, string> names = modifiers.NamesOfKeys();
        string[] keys = slot switch
        {
            KeyboardModifiers.Ctrl => ["LeftControl", "RightControl"],
            KeyboardModifiers.Shift => ["LeftShift", "RightShift"],
            KeyboardModifiers.Alt => ["LeftAlt", "RightAlt"],
            KeyboardModifiers.Win => ["LeftWindowsKey", "RightWindowsKey"],
            _ => []
        };
        return keys.SelectMany(k => names[k]).FirstOrDefault() ?? slot switch
        {
            KeyboardModifiers.Ctrl => "LCtrl",
            KeyboardModifiers.Shift => "LShift",
            KeyboardModifiers.Alt => "LAlt",
            KeyboardModifiers.Win => "LWin",
            _ => slot
        };
    }

    public void Select(string key)
    {
        SelectedRow = null;
        SelectedKey = SelectedKey == key ? string.Empty : key;
    }

    // One of the key's other combinations clicked: the keyboard shows that one.
    [RelayCommand]
    private void ShowCombination(KeyboardUseRow? row)
    {
        if (row == null)
            return;
        ShowsAll = false;
        slots.Clear();
        slots.UnionWith(row.Slots);
        CombinationChanged();
    }

    [RelayCommand]
    private void CloseKey() => SelectedKey = string.Empty;

    partial void OnSelectedKeyChanged(string value)
    {
        RebuildRows();
        Redraw?.Invoke(this, EventArgs.Empty);
    }

    partial void OnSelectedRowChanged(KeyboardUseRow? value) => NotifySelection();

    private KeyCell? SelectedCell() => SelectedKey.Length == 0 ? null : Drawn(false).Cells.FirstOrDefault(c => c.Part.Id == SelectedKey);

    private bool rebuildingRows;

    // First what is on the key in the shown combination, then its other combinations.
    private void RebuildRows()
    {
        string kept = SelectedRow?.Relation ?? string.Empty;
        rebuildingRows = true;
        Rows.Clear();
        if (SelectedKey.Length > 0)
        {
            KeyboardBoard board = Drawn(false).Board;
            KeyCell? here = SelectedCell(), every = Cells(board, null).FirstOrDefault(c => c.Part.Id == SelectedKey);
            if (here != null && every != null)
            {
                foreach (KeyUse use in here.Uses)
                    Rows.Add(RowOf(use, here));
                foreach (SheetGameUse use in here.Game.Where(g => !IsOwn(g, here)))
                    Rows.Add(RowOf(use, here));
                OtherRows.Clear();
                foreach (KeyUse use in every.Uses.Where(u => !here.Uses.Any(h => SameUse(h, u))))
                    OtherRows.Add(RowOf(use, every));
                foreach (SheetGameUse use in every.Game.Where(g => !here.Game.Contains(g) && !IsOwn(g, every)))
                    OtherRows.Add(RowOf(use, every));
            }
        }
        else
        {
            OtherRows.Clear();
        }
        SelectedRow = Rows.FirstOrDefault(r => r.IsProfile && r.Relation == kept) ?? Rows.FirstOrDefault(r => r.IsProfile);
        rebuildingRows = false;
        NotifySelection();
    }

    // The key's binds with other modifiers than the ones shown.
    public ObservableCollection<KeyboardUseRow> OtherRows { get; } = [];

    public bool HasOtherRows => OtherRows.Count > 0;

    // The game's key is the bind of the profile that is listed already.
    private static bool IsOwn(SheetGameUse game, KeyCell cell) => game.Relation.Length > 0 && cell.Uses.Any(u => u.Relation.Equals(game.Relation, StringComparison.OrdinalIgnoreCase));

    private static bool SameUse(KeyUse a, KeyUse b) => a.Relation == b.Relation && a.Modifiers.SequenceEqual(b.Modifiers);

    private KeyboardUseRow RowOf(KeyUse use, KeyCell cell)
    {
        KeyboardBind? bind = binds.FirstOrDefault(b => b.Relation == use.Relation);
        return new KeyboardUseRow
        {
            Title = use.Title, Relation = use.Relation, Modifiers = use.Modifiers, Slots = modifiers.SlotsOf(use.Modifiers), Combination = CombinationTitle(modifiers.SlotsOf(use.Modifiers), SelectedKey), Aircraft = bind?.Aircraft ?? string.Empty,
            Detail = bind?.Actions ?? string.Empty, IsConflict = cell.Game.Any(g => KeyboardSheet.Conflicts(use, g, modifiers))
        };
    }

    private KeyboardUseRow RowOf(SheetGameUse use, KeyCell cell) => new()
    {
        Title = use.Title, Slots = modifiers.SlotsOf(use.Modifiers), Combination = CombinationTitle(modifiers.SlotsOf(use.Modifiers), SelectedKey), Aircraft = use.Plane.Length > 0 ? DisplayText.Game(use.Game) + ": " + use.Plane : DisplayText.Game(use.Game),
        Detail = use.Category, IsConflict = cell.Uses.Any(u => KeyboardSheet.Conflicts(u, use, modifiers)), EffectText = EffectText(use)
    };

    // What the export does with it now (the choice on the Export page).
    private static string EffectText(SheetGameUse use) => use.Effect switch
    {
        "keep" => T("The game keeps the key, your bind is not written."),
        "replace" => T("Your profile gets the key."),
        "move" => T("Your profile gets the key, the game's function moves to {0}.", use.MoveTo),
        _ => string.Empty
    };

    private void NotifySelection()
    {
        if (rebuildingRows)
            return;
        foreach (string name in new[] { nameof(SelectedTitle), nameof(SelectedState), nameof(HasNoRows), nameof(HasOtherRows), nameof(SelectedIsAxis) })
            OnPropertyChanged(name);
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    // What the pointer rests on: the key, its state and everything on it.
    public string TipOf(string key)
    {
        (KeyboardBoard board, List<KeyCell> cells) = Drawn(false);
        KeyCell? here = cells.FirstOrDefault(c => c.Part.Id == key);
        if (here == null)
            return string.Empty;
        KeyCell every = Cells(board, null).First(c => c.Part.Id == key);
        List<string> lines = [KeyName(key) + (here.ModifierName.Length > 0 ? " · " + T("Modifier: {0}", here.ModifierName) : string.Empty)];
        foreach (KeyUse use in every.Uses.Take(8))
        {
            string aircraft = binds.FirstOrDefault(b => b.Relation == use.Relation)?.Aircraft ?? string.Empty;
            lines.Add(CombinationTitle(modifiers.SlotsOf(use.Modifiers), key) + ": " + use.Title + (aircraft.Length > 0 ? " (" + aircraft + ")" : string.Empty));
        }
        foreach (SheetGameUse use in every.Game.Where(g => !IsOwn(g, every)).Take(8))
            lines.Add(CombinationTitle(modifiers.SlotsOf(use.Modifiers), key) + ": " + T("{0} (the game: {1})", use.Title, DisplayText.Game(use.Game)));
        int left = Math.Max(0, every.Uses.Count - 8) + Math.Max(0, every.Game.Count - 8);
        if (left > 0)
            lines.Add(T("+{0} more", left));
        if (lines.Count == 1)
            lines.Add(T("Free"));
        return string.Join("\n", lines);
    }
}
