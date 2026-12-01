using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JoyPro.Setup;

namespace JoyPro.Gui.Models;

// The one tree of games -> aircraft / ships -> seats (Views/Controls/GameTreeView.axaml, docs/setup-wizard.md#seats):
// an aircraft with several seats or variants is ONE entry with its seats as children; menus that are no seat (the AI
// menu) are never shown. Used by the wizard's priorities, the plan's coverage, "How JoyPro did it" and the lists that pick
// games and aircraft. Expand / collapse, search, tri-state ticks (a game or aircraft ticks all of its children).

public enum GameTreeKind
{
    Game,
    Aircraft,
    Seat,
    Line
}

// One entry to build the tree from: an aircraft key of a game, the module it belongs to (seats share it), the name a
// person reads and a second line.
public sealed record GameTreeSource(string Key, string Game, string GameName, string Name = "", string Module = "", string Details = "");

public sealed partial class GameTreeNode : ObservableObject
{
    public GameTreeNode(GameTreeKind kind, string key, string game, string title, string subtitle = "")
    {
        Kind = kind;
        Key = key;
        Game = game;
        Title = title;
        this.subtitle = subtitle;
    }

    public GameTreeKind Kind { get; }

    // A leaf's key is the aircraft key the engine knows ("Mi-24P_operator", "EliteDangerous"); a parent's key is the game
    // id or the aircraft group (the DCS module).
    public string Key { get; }

    public string Game { get; }

    public string Title { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSubtitle))]
    private string subtitle;

    public bool HasSubtitle => Subtitle.Length > 0;

    public GameTreeNode? Parent { get; private set; }

    public ObservableCollection<GameTreeNode> Children { get; } = [];

    // Menus of this aircraft that are never shown (the AI menu): their keys go with the aircraft where a list means "all of
    // it" (a filter), never into a priority.
    public List<string> HiddenKeys { get; } = [];

    public bool HasChildren => Children.Count > 0;

    public bool IsLeaf => Children.Count == 0;

    public bool IsGame => Kind == GameTreeKind.Game;

    public bool IsLine => Kind == GameTreeKind.Line;

    public int Depth => Parent == null ? 0 : Parent.Depth + 1;

    // ---- what the tree shows ----

    [ObservableProperty]
    private bool isExpanded;

    [ObservableProperty]
    private bool isVisible = true;

    // The search matched this node itself (bold).
    [ObservableProperty]
    private bool isMatch;

    [ObservableProperty]
    private bool showsCheck;

    // Tri-state: a parent is checked when all its children are, null when some are.
    [ObservableProperty]
    private bool? isChecked = false;

    // A chip after the title ("Priority 2", "not laid out").
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBadge))]
    private string badge = string.Empty;

    public bool HasBadge => Badge.Length > 0;

    // The quick path's "Which aircraft do you fly?": a priority per aircraft row (0 = none, 1 = most important; the same
    // number = equal). Only where ShowsRank is set.
    [ObservableProperty]
    private bool showsRank;

    [ObservableProperty]
    private int rank;

    public Action<GameTreeNode, int>? RankChanged { get; set; }

    partial void OnRankChanged(int value) => RankChanged?.Invoke(this, value);

    // "-", 1 ... 9 (the rank's choices; index = rank).
    public static IReadOnlyList<string> RankChoices { get; } = ["–", "1", "2", "3", "4", "5", "6", "7", "8", "9"];

    [ObservableProperty]
    private bool badgeIsWarning;

    // Coverage (the plan): essentials covered and all functions covered in %, -1 = not shown.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCoverage), nameof(EssentialsText), nameof(EssentialsValue))]
    private double essentials = -1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCoverage), nameof(AllText), nameof(AllValue))]
    private double all = -1;

    public bool HasCoverage => Essentials >= 0 || All >= 0;

    public string EssentialsText => Essentials < 0 ? string.Empty : T("{0} % important", Math.Round(Essentials).ToString("0", System.Globalization.CultureInfo.CurrentCulture));

    public string AllText => All < 0 ? string.Empty : T("{0} % of all", Math.Round(All).ToString("0", System.Globalization.CultureInfo.CurrentCulture));

    public double EssentialsValue => Math.Max(0, Essentials);

    public double AllValue => Math.Max(0, All);

    // A coverage short of what matters: shown in the warning colour.
    [ObservableProperty]
    private bool coverageIsLow;

    // Lines under the title (the plan's notes for this game or aircraft); a warning line in the warning colour.
    public ObservableCollection<GameTreeLine> Lines { get; } = [];

    public bool HasLines => Lines.Count > 0;

    // A line of text (a note) instead of a game or aircraft.
    [ObservableProperty]
    private bool lineIsWarning;

    // ---- the structure ----

    public void Add(GameTreeNode child)
    {
        child.Parent = this;
        Children.Add(child);
        OnPropertyChanged(nameof(HasChildren));
        OnPropertyChanged(nameof(IsLeaf));
    }

    public void AddLine(string text, bool warning = false)
    {
        Lines.Add(new GameTreeLine(text, warning));
        OnPropertyChanged(nameof(HasLines));
    }

    public IEnumerable<GameTreeNode> Descendants()
    {
        foreach (GameTreeNode child in Children)
        {
            yield return child;
            foreach (GameTreeNode below in child.Descendants())
                yield return below;
        }
    }

    public IEnumerable<GameTreeNode> SelfAndDescendants() => new[] { this }.Concat(Descendants());

    public IEnumerable<GameTreeNode> Leaves() => IsLeaf ? [this] : Descendants().Where(d => d.IsLeaf && !d.IsLine);

    public IEnumerable<string> LeafKeys() => Leaves().Where(l => !l.IsLine).Select(l => l.Key);

    public IEnumerable<GameTreeNode> Ancestors()
    {
        for (GameTreeNode? up = Parent; up != null; up = up.Parent)
            yield return up;
    }

    public bool IsAncestorOf(GameTreeNode node) => node.Ancestors().Contains(this);

    // ---- ticks ----

    // A tick the user changed (not one the tree set from its children): the owner decides what it means.
    public Action<GameTreeNode, bool>? UserChecked { get; set; }

    private bool settingSilently;

    public void SetCheckedSilently(bool? value)
    {
        settingSilently = true;
        try
        {
            IsChecked = value;
        }
        finally
        {
            settingSilently = false;
        }
    }

    // A click on a half-ticked parent ticks all of it (the check box itself would untick it).
    partial void OnIsCheckedChanged(bool? oldValue, bool? newValue)
    {
        if (settingSilently)
            return;
        UserChecked?.Invoke(this, newValue == true || (oldValue == null && newValue == false));
    }

    public override string ToString() => Title;
}

// The tree with its search and the flags of what it shows (Views/Controls/GameTreeView.axaml).
public sealed partial class GameTreeModel : ObservableObject
{
    public ObservableCollection<GameTreeNode> Roots { get; } = [];

    [ObservableProperty]
    private string searchText = string.Empty;

    [ObservableProperty]
    private string searchWatermark = T("Search, e.g. F-16, helicopter, gunner");

    // The tree shows a search box (off for a short tree).
    [ObservableProperty]
    private bool showsSearch = true;

    // Ticks: the owner's handler (TickChanged) decides what a tick means; without one a tick ticks the whole branch.
    public Action<GameTreeNode, bool>? TickChanged { get; set; }

    partial void OnSearchTextChanged(string value) => GameTree.ApplySearch(Roots, value);

    // ---- picking one entry (the review's and the layout window's aircraft) ----

    // The entry clicked in the tree. A game or an aircraft with seats opens and closes on a click; with PicksParents an
    // aircraft with seats is picked too (its owner decides which seat that means).
    [ObservableProperty]
    private GameTreeNode? selectedNode;

    public bool PicksParents { get; set; }

    // What the picker button shows (the picked entry's name).
    [ObservableProperty]
    private string pickedText = string.Empty;

    public Action<GameTreeNode>? Picked { get; set; }

    // Raised after a pick (the picker closes its drop-down).
    public event Action? PickDone;

    partial void OnSelectedNodeChanged(GameTreeNode? value)
    {
        if (value == null || value.IsLine)
            return;
        if (value.HasChildren && (value.IsGame || !PicksParents))
        {
            value.IsExpanded = !value.IsExpanded;
            return;
        }
        Picked?.Invoke(value);
        PickDone?.Invoke();
    }

    public bool IsEmpty => Roots.Count == 0;

    public IEnumerable<GameTreeNode> AllNodes() => Roots.SelectMany(r => r.SelfAndDescendants());

    public GameTreeNode? Find(string key) => AllNodes().FirstOrDefault(n => n.IsLeaf && string.Equals(n.Key, key, StringComparison.OrdinalIgnoreCase))
                                             ?? AllNodes().FirstOrDefault(n => string.Equals(n.Key, key, StringComparison.OrdinalIgnoreCase));

    public void SetRoots(IEnumerable<GameTreeNode> roots, bool checks)
    {
        Roots.Clear();
        foreach (GameTreeNode root in roots)
        {
            foreach (GameTreeNode node in root.SelfAndDescendants())
            {
                node.ShowsCheck = checks && !node.IsLine;
                node.UserChecked = Ticked;
            }
            Roots.Add(root);
        }
        OnPropertyChanged(nameof(IsEmpty));
        if (SearchText.Length > 0)
            GameTree.ApplySearch(Roots, SearchText);
    }

    private void Ticked(GameTreeNode node, bool value)
    {
        if (TickChanged != null)
        {
            TickChanged(node, value);
            return;
        }
        foreach (GameTreeNode below in node.Descendants())
            below.SetCheckedSilently(value);
        GameTree.RefreshParents(node);
    }

    [RelayCommand]
    private void ExpandAll()
    {
        foreach (GameTreeNode node in AllNodes().Where(n => n.HasChildren))
            node.IsExpanded = true;
    }

    [RelayCommand]
    private void CollapseAll()
    {
        foreach (GameTreeNode node in AllNodes().Where(n => n.HasChildren))
            node.IsExpanded = false;
    }
}

// A line of text under a tree entry (a note of the plan); a warning shows in the warning colour.
public sealed record GameTreeLine(string Text, bool IsWarning = false)
{
    public override string ToString() => Text;
}

public static class GameTree
{
    // Games -> aircraft -> seats from the engine's list (setup aircraft): a game whose only entry is the game itself (Elite
    // Dangerous, Star Citizen) is one leaf; an aircraft group with one shown seat is a leaf; menus that are no seat are
    // left out (their keys stay on the aircraft as HiddenKeys).
    public static List<GameTreeNode> Build(IEnumerable<GameTreeSource> entries, Func<GameTreeSource, string>? leafDetails = null)
    {
        List<GameTreeSource> list = entries.Where(e => !string.IsNullOrWhiteSpace(e.Key)).ToList();
        Dictionary<string, GameTreeSource> byKey = new(StringComparer.OrdinalIgnoreCase);
        foreach (GameTreeSource entry in list)
            byKey.TryAdd(entry.Key, entry);
        List<GameTreeNode> roots = [];
        foreach (IGrouping<string, GameTreeSource> game in list.GroupBy(e => e.Game, StringComparer.OrdinalIgnoreCase))
        {
            GameTreeSource first = game.First();
            string gameName = first.GameName.Length > 0 ? first.GameName : first.Game;
            List<GameTreeSource> planes = game.Where(e => !string.Equals(e.Key, e.Game, StringComparison.OrdinalIgnoreCase)).ToList();
            if (planes.Count == 0)
            {
                GameTreeNode alone = new(GameTreeKind.Game, first.Key, first.Game, gameName, T("one setup for the whole game"));
                roots.Add(alone);
                continue;
            }
            GameTreeNode root = new(GameTreeKind.Game, game.Key, game.Key, gameName);
            List<SeatGroups.Group> groups = SeatGroups.GroupAll(planes.Select(p => new SeatGroups.Entry(p.Key, p.Game, p.Name)));
            foreach (SeatGroups.Group group in groups.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                List<SeatGroups.Member> shown = group.Visible.ToList();
                if (shown.Count == 0)
                    continue;
                GameTreeNode node;
                if (shown.Count == 1)
                {
                    GameTreeSource source = byKey[shown[0].Key];
                    node = new GameTreeNode(GameTreeKind.Aircraft, shown[0].Key, game.Key, group.Name.Length > 0 ? group.Name : NameOf(source), leafDetails?.Invoke(source) ?? source.Details);
                }
                else
                {
                    node = new GameTreeNode(GameTreeKind.Aircraft, group.Key, game.Key, group.Name, SeatSummary(shown));
                    foreach (SeatGroups.Member member in shown)
                    {
                        GameTreeSource source = byKey[member.Key];
                        node.Add(new GameTreeNode(GameTreeKind.Seat, member.Key, game.Key, SeatName(member.Title), leafDetails?.Invoke(source) ?? string.Empty));
                    }
                }
                node.HiddenKeys.AddRange(group.Members.Where(m => m.Pseudo).Select(m => m.Key));
                root.Add(node);
            }
            root.Subtitle = Plural("{0} aircraft", "{0} aircraft", root.Children.Count, root.Children.Count);
            roots.Add(root);
        }
        return roots;
    }

    private static string NameOf(GameTreeSource source) => source.Name.Length > 0 ? source.Name : source.Key;

    // "4 seats" ("2 versions" for an aircraft with a second flight model and no crew).
    private static string SeatSummary(List<SeatGroups.Member> seats)
    {
        bool crew = seats.Count(s => s.Pilot) <= 1;
        return crew ? T("{0} seats", seats.Count) : T("{0} versions", seats.Count);
    }

    // The seat in the language shown (the engine's names, AircraftGrouping); anything else stays as it is.
    public static string SeatName(string title) => title switch
    {
        "Pilot" => T("Pilot"),
        "Pilot (PLT)" => T("Pilot (PLT)"),
        "Operator" => T("Operator"),
        "Gunner" => T("Gunner"),
        "Gunner (TrackIR)" => T("Gunner (TrackIR)"),
        "Copilot / gunner (CPG)" => T("Copilot / gunner (CPG)"),
        "Aiming station" => T("Aiming station"),
        "Radar intercept officer (RIO)" => T("Radar intercept officer (RIO)"),
        "Weapon systems officer (WSO)" => T("Weapon systems officer (WSO)"),
        "Loadmaster" => T("Loadmaster"),
        "Copilot" => T("Copilot"),
        "Copilot personal weapon" => T("Copilot personal weapon"),
        "Game flight model" => T("Game flight model"),
        "AI menu" => T("AI menu"),
        "Interface layer" => T("Interface layer"),
        _ => title
    };

    // A node shows when it, a node above it or a node below it has the searched letters; the branches that hold a match
    // open. No search: everything shows, the branches keep how the user left them.
    public static void ApplySearch(IEnumerable<GameTreeNode> roots, string? text)
    {
        string query = (text ?? string.Empty).Trim();
        foreach (GameTreeNode root in roots)
            Search(root, query, false);
    }

    private static bool Search(GameTreeNode node, string query, bool aboveMatches)
    {
        bool self = query.Length > 0 && Matches(node, query);
        bool below = false;
        foreach (GameTreeNode child in node.Children)
            below |= Search(child, query, aboveMatches || self);
        node.IsMatch = self;
        node.IsVisible = query.Length == 0 || self || below || aboveMatches;
        if (query.Length > 0 && below)
            node.IsExpanded = true;
        return self || below;
    }

    private static bool Matches(GameTreeNode node, string query)
    {
        foreach (string word in query.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!(node.Title.Contains(word, StringComparison.CurrentCultureIgnoreCase) || node.Subtitle.Contains(word, StringComparison.CurrentCultureIgnoreCase) ||
                  node.Key.Contains(word, StringComparison.OrdinalIgnoreCase) || node.Lines.Any(l => l.Text.Contains(word, StringComparison.CurrentCultureIgnoreCase))))
                return false;
        }
        return true;
    }

    // A parent's tick from its children: all ticked = ticked, none = not, some = the third state.
    public static void RefreshParents(GameTreeNode node)
    {
        for (GameTreeNode? up = node.Parent; up != null; up = up.Parent)
            up.SetCheckedSilently(StateOf(up.Children.Where(c => !c.IsLine).Select(c => c.IsChecked)));
    }

    public static bool? StateOf(IEnumerable<bool?> children)
    {
        List<bool?> list = children.ToList();
        if (list.Count == 0)
            return false;
        if (list.All(c => c == true))
            return true;
        if (list.All(c => c == false))
            return false;
        return null;
    }

    // Every parent's tick again from the leaves (after the owner set the leaves).
    public static void RefreshAll(IEnumerable<GameTreeNode> roots)
    {
        foreach (GameTreeNode root in roots)
            Refresh(root);
    }

    private static bool? Refresh(GameTreeNode node)
    {
        if (node.IsLeaf)
            return node.IsChecked;
        bool? state = StateOf(node.Children.Where(c => !c.IsLine).Select(Refresh).ToList());
        node.SetCheckedSilently(state);
        return state;
    }
}
