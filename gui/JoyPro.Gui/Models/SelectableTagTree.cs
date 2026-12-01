using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using JoyPro.Setup;

namespace JoyPro.Gui.Models;

// A list of aircraft ticks (SelectableTagItem: the import's DCS aircraft, the DCS refresh, the Layout page's aircraft)
// shown as the tree of Views/Controls/GameTreeView.axaml: each aircraft once, its seats below it (Mi-24P: pilot,
// operator, gunner); a menu that is no seat (the AI menu) is ticked with its aircraft and never shown on its own. The
// ticks stay in the list (its owner's logic is unchanged); the tree follows the list and writes into it.
public sealed class SelectableTagTree
{
    private readonly ObservableCollection<SelectableTagItem> items;
    private readonly Func<string, string> gameOf;
    private bool syncing;

    // gameOf: the game of an item's value (null = every item is an aircraft of one game, shown without a game level).
    public SelectableTagTree(ObservableCollection<SelectableTagItem> items, Func<string, string>? gameOf = null, string? searchWatermark = null)
    {
        this.items = items;
        this.gameOf = gameOf ?? (_ => string.Empty);
        Model.TickChanged = Ticked;
        if (searchWatermark != null)
            Model.SearchWatermark = searchWatermark;
        items.CollectionChanged += OnItemsChanged;
        Rebuild();
    }

    public GameTreeModel Model { get; } = new();

    private readonly Dictionary<string, List<SelectableTagItem>> byKey = new(StringComparer.OrdinalIgnoreCase);

    private void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs e) => Rebuild();

    public void Rebuild()
    {
        foreach (SelectableTagItem item in byKey.Values.SelectMany(v => v))
            item.PropertyChanged -= OnItemChanged;
        byKey.Clear();
        foreach (SelectableTagItem item in items)
        {
            if (!byKey.TryGetValue(item.Value, out List<SelectableTagItem>? list))
                byKey[item.Value] = list = [];
            list.Add(item);
            item.PropertyChanged += OnItemChanged;
        }
        List<GameTreeNode> roots = [];
        foreach (IGrouping<string, SelectableTagItem> game in items.GroupBy(i => gameOf(i.Value), StringComparer.OrdinalIgnoreCase))
        {
            List<GameTreeNode> planes = [];
            foreach (SeatGroups.Group group in SeatGroups.GroupByKey(game.Select(i => new KeyValuePair<string, string>(i.Value, game.Key))))
            {
                List<SeatGroups.Member> shown = group.Visible.ToList();
                if (shown.Count == 0)
                    shown = group.Members;
                GameTreeNode node;
                if (shown.Count == 1)
                    node = new GameTreeNode(GameTreeKind.Aircraft, shown[0].Key, game.Key, NameOf(shown[0].Key));
                else
                {
                    node = new GameTreeNode(GameTreeKind.Aircraft, group.Key, game.Key, group.Name,
                        group.Members.Any(m => !m.Pilot && !m.Pseudo) ? T("{0} seats", shown.Count) : T("{0} versions", shown.Count));
                    foreach (SeatGroups.Member member in shown)
                        node.Add(new GameTreeNode(GameTreeKind.Seat, member.Key, game.Key, GameTree.SeatName(member.Title)));
                }
                node.HiddenKeys.AddRange(group.Members.Where(m => m.Pseudo && !shown.Contains(m)).Select(m => m.Key));
                planes.Add(node);
            }
            if (game.Key.Length == 0)
                roots.AddRange(planes);
            else
            {
                GameTreeNode root = new(GameTreeKind.Game, game.Key, game.Key, DisplayGame(game.Key)) { IsExpanded = true };
                foreach (GameTreeNode plane in planes)
                    root.Add(plane);
                roots.Add(root);
            }
        }
        Model.SetRoots(roots, true);
        Model.ShowsSearch = byKey.Count > 8;
        Refresh();
    }

    private string NameOf(string key) => byKey.TryGetValue(key, out List<SelectableTagItem>? list) && list.Count > 0 ? list[0].Name : key;

    private static string DisplayGame(string game) => DisplayText.Game(game);

    private void OnItemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!syncing && e.PropertyName == nameof(SelectableTagItem.IsSelected))
            Refresh();
    }

    // The tree's ticks from the list.
    private void Refresh()
    {
        foreach (GameTreeNode leaf in Model.AllNodes().Where(n => n.IsLeaf))
        {
            List<string> keys = [leaf.Key, .. leaf.HiddenKeys];
            leaf.SetCheckedSilently(keys.Where(byKey.ContainsKey).SelectMany(k => byKey[k]).Any(i => i.IsSelected));
        }
        GameTree.RefreshAll(Model.Roots);
    }

    // A tick in the tree: the aircraft (with its seats and hidden menus) in the list.
    private void Ticked(GameTreeNode node, bool value)
    {
        syncing = true;
        try
        {
            foreach (GameTreeNode leaf in node.Leaves())
            {
                foreach (string key in new[] { leaf.Key }.Concat(leaf.HiddenKeys).Concat(leaf.Parent?.HiddenKeys ?? []))
                {
                    if (byKey.TryGetValue(key, out List<SelectableTagItem>? list))
                    {
                        foreach (SelectableTagItem item in list)
                            item.IsSelected = value;
                    }
                }
            }
            foreach (string key in node.HiddenKeys)
            {
                if (byKey.TryGetValue(key, out List<SelectableTagItem>? list))
                {
                    foreach (SelectableTagItem item in list)
                        item.IsSelected = value;
                }
            }
        }
        finally
        {
            syncing = false;
        }
        Refresh();
    }
}
