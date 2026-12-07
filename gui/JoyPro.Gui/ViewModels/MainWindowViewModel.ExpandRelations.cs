using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JoyPro.Gui.Localization;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;

namespace JoyPro.Gui.Models
{
    // One line of an expand plan (engine relations expand, docs/relation-builder.md#expand): an action that joins one of
    // the user's relations, a new relation on a free input, or a function JoyPro could not place.
    public sealed partial class ExpandLineItem : ObservableObject
    {
        public ExpandLineItem(string id, string kind, string relation, string inputText, string targetTitle, string commands, string why, bool selected, bool essential, bool bound, string source = "")
        {
            Source = source;
            Id = id;
            Kind = kind;
            Relation = relation;
            InputText = inputText;
            TargetTitle = targetTitle;
            CommandsText = commands;
            Why = why;
            isSelected = selected;
            Essential = essential;
            Bound = bound;
        }

        public string Id { get; }
        public string Kind { get; }
        // rules, AI, both (the function catalog and suggestions), planner (the Setup wizard's planner)
        public string Source { get; }
        public string Relation { get; }
        public string InputText { get; }
        public string TargetTitle { get; }
        public string CommandsText { get; }
        public string Why { get; }
        public bool Essential { get; }
        public bool Bound { get; }
        public bool IsJoin => Kind == "join";
        public bool IsNew => Kind == "new";
        public bool IsUnplaced => Kind == "unplaced";
        public bool CanTick => !IsUnplaced;

        // "Joins your relation", "New relation", "Not placed".
        public string KindText => IsJoin ? T("Joins your relation") : IsNew ? T("New relation") : T("Not placed");

        // The second line: what of the target and where.
        public string WhatText => IsJoin
            ? T("{0}: {1}", TargetTitle, CommandsText) + (Bound ? "  ·  " + InputText : "  ·  " + T("not bound"))
            : IsNew ? T("{0}: {1}", TargetTitle, CommandsText) + "  ·  " + T("on {0}", InputText)
            : T("{0}: {1}", TargetTitle, CommandsText);

        public string WhyText => Why.Length == 0 ? string.Empty : T("Why: {0}", Why);

        // (a ticked join of the function catalog is the plain case: its reason would only repeat on every line)
        public bool HasWhy => Why.Length > 0 && !(IsJoin && IsSelected && Source == "rules" && Why.StartsWith("same function (function catalog)", StringComparison.Ordinal));

        public string ImportantText => Essential ? T("important") : string.Empty;

        [ObservableProperty]
        private bool isSelected;

        [ObservableProperty]
        private bool isVisible = true;

        public Action? Changed { get; set; }

        partial void OnIsSelectedChanged(bool value)
        {
            OnPropertyChanged(nameof(HasWhy));
            Changed?.Invoke();
        }
    }

    // The lines of one kind of function (flight controls, weapons, systems, views, display keys).
    public sealed partial class ExpandCategoryItem : ObservableObject
    {
        public ExpandCategoryItem(string title)
        {
            Title = title;
        }

        public string Title { get; }

        public ObservableCollection<ExpandLineItem> Lines { get; } = [];

        [ObservableProperty]
        private string header = string.Empty;

        [ObservableProperty]
        private bool isExpanded = true;

        [ObservableProperty]
        private bool isVisible = true;

        public void Refresh()
        {
            int joins = Lines.Count(l => l.IsJoin && l.IsSelected), created = Lines.Count(l => l.IsNew && l.IsSelected), unplaced = Lines.Count(l => l.IsUnplaced);
            List<string> parts = [];
            if (joins > 0)
                parts.Add(T("{0} into your relations", joins));
            if (created > 0)
                parts.Add(T("{0} new", created));
            if (unplaced > 0)
                parts.Add(T("{0} not placed", unplaced));
            Header = Title + (parts.Count > 0 ? "  (" + string.Join(", ", parts) + ")" : string.Empty);
            IsVisible = Lines.Any(l => l.IsVisible);
        }
    }

    // The coverage of one target's important functions: before, with the ticked lines, of all.
    public sealed partial class ExpandCoverageItem : ObservableObject
    {
        public ExpandCoverageItem(string target, string title, int total, int before)
        {
            Target = target;
            Title = title;
            Total = total;
            Before = before;
        }

        public string Target { get; }
        public string Title { get; }
        public int Total { get; }
        public int Before { get; }

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(Text), nameof(Percent))]
        private int after;

        public double Percent => Total == 0 ? 100 : 100.0 * After / Total;

        public string Text => Total == 0
            ? T("{0}: no important functions known", Title)
            : T("{0}: {1} of {2} important functions on an input (before: {3})", Title, After, Total, Before);
    }
}

namespace JoyPro.Gui.ViewModels
{
    // Expand my relations to a new aircraft or game (docs/relation-builder.md#expand): the Relations page's button (and
    // the Start page's card for a newly installed module or game) opens a window: pick the target in the game -> aircraft
    // -> seat tree, Make the plan (engine relations expand: joins, new relations in the user's style, not placed, the
    // coverage of the important functions), untick lines, Apply as one change (Ctrl+Z), then export the game if wanted.
    public partial class MainWindowViewModel
    {
        public event Action? ExpandRelationsDialogRequested;

        public GameTreeModel ExpandTargetTree { get; } = new() { SearchWatermark = T("Search, e.g. F/A-18, Falcon BMS, Star Citizen") };

        public ObservableCollection<ExpandCategoryItem> ExpandCategories { get; } = [];

        public ObservableCollection<ExpandCoverageItem> ExpandCoverage { get; } = [];

        private readonly List<ExpandLineItem> expandLines = [];

        // Important function -> the lines that cover it (it counts when one of them is ticked), per target.
        private readonly List<(string Target, bool Before, List<string> Lines)> expandImportant = [];

        private string expandPlanFile = string.Empty;

        private List<string> expandTargetGames = [];

        private List<string> expandTargetTitles = [];

        // Installed modules whose controls JoyPro has not read yet (engine relations expand targets: NotRead), "GAME|key".
        private List<string> expandNotRead = [];

        [ObservableProperty]
        private string expandNotReadText = string.Empty;

        public bool HasExpandNotRead => ExpandNotReadText.Length > 0;

        partial void OnExpandNotReadTextChanged(string value) => OnPropertyChanged(nameof(HasExpandNotRead));

        // After Apply: what the engine did and what was ticked (the window says it when they differ).
        internal (int Joined, int JoinsTicked, int Created, int NewTicked) ExpandAppliedCounts { get; private set; }

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(CanApplyExpand), nameof(ShowExpandTickedText))]
        private bool hasExpandPlan;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(CanApplyExpand), nameof(CanMakeExpandPlan))]
        private bool isExpandBusy;

        [ObservableProperty]
        private string expandSummary = string.Empty;

        [ObservableProperty]
        private string expandStyleText = string.Empty;

        [ObservableProperty]
        private string expandNotesText = string.Empty;

        [ObservableProperty]
        private string expandStatus = string.Empty;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(CanMakeExpandPlan))]
        private string expandTargetsText = string.Empty;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(CanApplyExpand))]
        private int expandTickedCount;

        [ObservableProperty]
        private string expandTickedText = string.Empty;

        // The local AI as the second path of the joins (only offered when it is set up; off by default, remembered).
        [ObservableProperty]
        private bool expandAskAi;

        [ObservableProperty]
        private bool expandShowJoins = true;

        [ObservableProperty]
        private bool expandShowNew = true;

        [ObservableProperty]
        private bool expandShowUnplaced = true;

        // After Apply: what was done, and the export of the target's games.
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(ShowExpandTickedText), nameof(CanApplyExpand))]
        private bool expandApplied;

        public bool ShowExpandTickedText => HasExpandPlan && !ExpandApplied;

        [ObservableProperty]
        private string expandAppliedText = string.Empty;

        public ObservableCollection<ExportGameItem> ExpandExportGames { get; } = [];

        public bool HasExpandExportGames => ExpandExportGames.Count > 0;

        public bool CanMakeExpandPlan => !IsExpandBusy && ExpandTargetsText.Length > 0;

        public bool CanApplyExpand => HasExpandPlan && !IsExpandBusy && ExpandTickedCount > 0 && !ExpandApplied;

        public bool HasExpandStyle => ExpandStyleText.Length > 0;

        public bool HasExpandNotes => ExpandNotesText.Length > 0;

        partial void OnExpandStyleTextChanged(string value) => OnPropertyChanged(nameof(HasExpandStyle));

        partial void OnExpandNotesTextChanged(string value) => OnPropertyChanged(nameof(HasExpandNotes));

        partial void OnExpandShowJoinsChanged(bool value)
        {
            ApplyExpandFilter();
            RememberExpandChoices();
        }

        partial void OnExpandShowNewChanged(bool value)
        {
            ApplyExpandFilter();
            RememberExpandChoices();
        }

        partial void OnExpandShowUnplacedChanged(bool value)
        {
            ApplyExpandFilter();
            RememberExpandChoices();
        }

        partial void OnExpandAskAiChanged(bool value) => RememberExpandChoices();

        private bool loadingExpandChoices;

        // The window's switches survive a restart (list-preferences.json).
        private void RememberExpandChoices()
        {
            if (loadingExpandChoices)
                return;
            ListPrefs.ExpandAskAi = ExpandAskAi;
            ListPrefs.ExpandShowJoins = ExpandShowJoins;
            ListPrefs.ExpandShowNew = ExpandShowNew;
            ListPrefs.ExpandShowUnplaced = ExpandShowUnplaced;
            SaveListPreferences();
        }

        private void LoadExpandChoices()
        {
            loadingExpandChoices = true;
            try
            {
                ExpandAskAi = ListPrefs.ExpandAskAi;
                ExpandShowJoins = ListPrefs.ExpandShowJoins;
                ExpandShowNew = ListPrefs.ExpandShowNew;
                ExpandShowUnplaced = ListPrefs.ExpandShowUnplaced;
            }
            finally
            {
                loadingExpandChoices = false;
            }
        }

        // ---- the Start page card: an installed module / game the profile has nothing of ----

        [ObservableProperty]
        private bool hasNewExpandTargets;

        public bool HasNewExpandTargetList => newExpandTargets.Count > 0;

        // (tests and renders) what the Start page card offers.
        internal void SetNewExpandTargets(List<string> targets, string notReadText)
        {
            newExpandTargets = targets;
            ExpandNotReadText = notReadText;
            OnPropertyChanged(nameof(HasNewExpandTargetList));
        }

        [ObservableProperty]
        private string newExpandTargetsText = string.Empty;

        private List<string> newExpandTargets = [];

        // Opens the window; preselect: "GAME|key" targets to tick (the Start page card).
        [RelayCommand]
        private async Task OpenExpandRelationsAsync()
        {
            await OpenExpandRelationsWithAsync([]);
        }

        internal async Task OpenExpandRelationsWithAsync(IReadOnlyCollection<string> preselect)
        {
            if (!HasProfile)
            {
                StatusText = T("Open or create a profile first.");
                return;
            }
            ResetExpandPlan();
            ExpandApplied = false;
            ExpandStatus = string.Empty;
            LoadExpandChoices();
            await LoadExpandTargetsAsync(preselect);
            ExpandRelationsDialogRequested?.Invoke();
        }

        [RelayCommand]
        private Task OpenExpandForNewTargetsAsync() => OpenExpandRelationsWithAsync(newExpandTargets);

        [RelayCommand]
        private void DismissNewExpandTargets()
        {
            foreach (string target in newExpandTargets.Concat(expandNotRead))
            {
                if (!ListPrefs.ExpandDismissedTargets.Contains(target, StringComparer.OrdinalIgnoreCase))
                    ListPrefs.ExpandDismissedTargets.Add(target);
            }
            SaveListPreferences();
            HasNewExpandTargets = false;
        }

        private async Task LoadExpandTargetsAsync(IReadOnlyCollection<string> preselect)
        {
            EngineCommandResult? result = await RunEngineAsync(["relations", "expand", "targets"], includeProfile: true, mutatesProfile: false,
                busyLabel: N("Reading the aircraft and games..."), forceText: false);
            if (result == null || result.ExitCode != 0)
            {
                ExpandStatus = T("The aircraft list could not be read; see Engine Output.");
                return;
            }
            List<GameTreeSource> sources = [];
            try
            {
                using JsonDocument doc = JsonDocument.Parse(ExtractJsonPayload(result.StandardOutput));
                foreach (JsonElement item in ExpandJson.Elements(doc.RootElement, "Targets"))
                {
                    string key = ExpandJson.GetString(item, "Key"), game = ExpandJson.GetString(item, "Game");
                    int inProfile = ExpandJson.Get(item, "ProfileActions");
                    bool installed = ExpandJson.Has(item, "Installed");
                    string details = inProfile > 0 ? T("in your profile: {0} relations", inProfile)
                        : installed ? T("installed, not in your profile yet") : T("not in your profile yet");
                    string gameName = GameCards.FirstOrDefault(c => string.Equals(c.GameId, game, StringComparison.OrdinalIgnoreCase))?.Name is { Length: > 0 } card ? card : ExpandJson.GetString(item, "Name");
                    if (game == "DCS")
                        gameName = GameCards.FirstOrDefault(c => c.GameId == "DCS")?.Name ?? JoyPro.Gui.Views.Controls.GameBadge.FullName(game);
                    sources.Add(new GameTreeSource(key, game, gameName, key == game ? gameName : ExpandJson.GetString(item, "Name"), ExpandJson.GetString(item, "Module"), details));
                }
            }
            catch (JsonException)
            {
                ExpandStatus = T("The aircraft list could not be read; see Engine Output.");
                return;
            }
            try
            {
                using JsonDocument doc = JsonDocument.Parse(ExtractJsonPayload(result.StandardOutput));
                ReadExpandNotRead(doc.RootElement);
            }
            catch (JsonException)
            {
            }
            List<GameTreeNode> roots = GameTree.Build(sources).OrderBy(r => r.Game == "DCS" ? 0 : 1).ThenBy(r => r.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
            foreach (GameTreeNode node in roots.SelectMany(r => r.SelfAndDescendants()))
                node.IsExpanded = false;
            ExpandTargetTree.SetRoots(roots, true);
            foreach (string target in preselect)
            {
                int bar = target.IndexOf('|');
                string key = bar < 0 ? target : target.Substring(bar + 1);
                GameTreeNode? node = ExpandTargetTree.Find(key);
                if (node == null)
                    continue;
                node.IsChecked = true;
                foreach (GameTreeNode above in node.Ancestors())
                    above.IsExpanded = true;
            }
            foreach (GameTreeNode node in ExpandTargetTree.AllNodes())
                node.PropertyChanged -= OnExpandTargetTicked;
            foreach (GameTreeNode node in ExpandTargetTree.AllNodes())
                node.PropertyChanged += OnExpandTargetTicked;
            UpdateExpandTargetsText();
        }

        private void OnExpandTargetTicked(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(GameTreeNode.IsChecked))
                UpdateExpandTargetsText();
        }

        // The ticked targets as the engine's tokens: DCS:<aircraft> or the game id.
        internal List<string> ExpandTargetTokens() => ExpandTargetTree.AllNodes()
            .Where(n => n.IsLeaf && !n.IsLine && n.IsChecked == true)
            .Select(n => n.Game == "DCS" ? "DCS:" + n.Key : n.Game)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        private void UpdateExpandTargetsText()
        {
            List<GameTreeNode> ticked = ExpandTargetTree.AllNodes().Where(n => n.IsChecked == true && (n.Parent == null || n.Parent.IsChecked != true) && !n.IsLine).ToList();
            ExpandTargetsText = ticked.Count == 0 ? string.Empty : string.Join(", ", ticked.Select(n => n.Parent != null && n.Kind == GameTreeKind.Seat ? n.Parent.Title + " (" + n.Title + ")" : n.Title));
        }

        // Clicking the same target again after a plan: the old plan goes.
        partial void OnExpandTargetsTextChanged(string value)
        {
            if (HasExpandPlan && !ExpandApplied)
                ResetExpandPlan();
            // (2.7.7) which grip the ticked aircraft are flown with
            RebuildExpandGripQuestions();
        }

        private void ResetExpandPlan()
        {
            ExpandCategories.Clear();
            ExpandCoverage.Clear();
            expandLines.Clear();
            expandImportant.Clear();
            ExpandSummary = string.Empty;
            ExpandStyleText = string.Empty;
            ExpandNotesText = string.Empty;
            ExpandTickedCount = 0;
            ExpandTickedText = string.Empty;
            HasExpandPlan = false;
            ExpandExportGames.Clear();
            OnPropertyChanged(nameof(HasExpandExportGames));
        }

        [RelayCommand]
        private async Task MakeExpandPlanAsync()
        {
            List<string> targets = ExpandTargetTokens();
            if (targets.Count == 0)
            {
                ExpandStatus = T("Tick the aircraft or game you start playing.");
                return;
            }
            ResetExpandPlan();
            ExpandApplied = false;
            IsExpandBusy = true;
            ExpandStatus = T("JoyPro looks at every relation of yours and lays out the rest...");
            try
            {
                expandPlanFile = Path.Combine(Path.GetTempPath(), "JoyPro2", "expand-plan-" + Environment.ProcessId.ToString(CultureInfo.InvariantCulture) + ".json");
                Directory.CreateDirectory(Path.GetDirectoryName(expandPlanFile)!);
                List<string> args = ["relations", "expand", "--target", string.Join(",", targets), "--out-plan", expandPlanFile, "--llm", ExpandAskAi ? "auto" : "off"];
                args.AddRange(ExpandGripArguments());
                // (2.7.7) the grip each ticked aircraft is flown with
                AddExpandGripArguments(args);
                EngineCommandResult? result = await RunEngineAsync(args, includeProfile: true, mutatesProfile: false, busyLabel: N("Planning the expansion..."), forceText: false);
                if (result == null || result.ExitCode != 0)
                {
                    ExpandStatus = T("No plan: {0}", Loc.Translate(FirstLine(result?.StandardError) + (result != null && result.StandardError.Length == 0 ? FirstLine(result.StandardOutput) : string.Empty)));
                    return;
                }
                ReadExpandPlan(ExtractJsonPayload(result.StandardOutput));
                ExpandStatus = string.Empty;
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                ExpandStatus = T("No plan: {0}", ex.Message);
            }
            finally
            {
                IsExpandBusy = false;
            }
        }

        internal void ReadExpandPlan(string json)
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;
            expandTargetTitles = ExpandJson.Elements(root, "TargetTitles").Select(t => t.GetString() ?? string.Empty).Where(t => t.Length > 0).ToList();
            ExpandSummary = ExpandJson.GetString(root, "Summary");
            ExpandStyleText = string.Join(Environment.NewLine, ExpandJson.Elements(root, "Style").Select(s => "• " + (s.GetString() ?? string.Empty)));
            List<string> notes = ExpandJson.Elements(root, "Notes").Select(s => s.GetString() ?? string.Empty).ToList();
            List<string> left = ExpandJson.Elements(root, "LeftToYou").Select(s => s.GetString() ?? string.Empty).Where(s => s.Length > 0).ToList();
            if (left.Count > 0)
                notes.Add(T("Left to you (each aircraft uses the button for its own function): {0}", string.Join(", ", left.Take(12)) + (left.Count > 12 ? " ..." : string.Empty)));
            notes.AddRange(ExpandJson.Elements(root, "Unresolved").Select(s => T("Not found: {0}", s.GetString() ?? string.Empty)));
            ExpandNotesText = string.Join(Environment.NewLine, notes.Where(n => n.Length > 0));
            expandTargetGames = ExpandJson.Elements(root, "Targets").Select(t => (t.GetString() ?? string.Empty).Split('|')[0]).Where(g => g.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            Dictionary<string, ExpandCategoryItem> categories = new(StringComparer.Ordinal);
            foreach (JsonElement line in ExpandJson.Elements(root, "Lines"))
            {
                string category = ExpandJson.GetString(line, "CategoryTitle");
                if (!categories.TryGetValue(category, out ExpandCategoryItem? item))
                {
                    item = new ExpandCategoryItem(T(category));
                    categories[category] = item;
                    ExpandCategories.Add(item);
                }
                List<string> titles = ExpandJson.Elements(line, "Commands").Select(c => ExpandJson.GetString(c, "Title")).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                string commands = string.Join(", ", titles.Take(3)) + (titles.Count > 3 ? " +" + (titles.Count - 3).ToString(CultureInfo.InvariantCulture) : string.Empty);
                ExpandLineItem row = new(ExpandJson.GetString(line, "Id"), ExpandJson.GetString(line, "Kind"), ExpandJson.GetString(line, "Relation"), ExpandJson.GetString(line, "InputText"),
                    ExpandJson.GetString(line, "TargetTitle"), commands, ExpandJson.GetString(line, "Why"), ExpandJson.Has(line, "Selected"), ExpandJson.Has(line, "Essential"), ExpandJson.Has(line, "Bound"), ExpandJson.GetString(line, "Source"));
                row.Changed = OnExpandLineTicked;
                item.Lines.Add(row);
                expandLines.Add(row);
            }
            Dictionary<string, (string Title, int Total, int Before)> coverage = new(StringComparer.OrdinalIgnoreCase);
            foreach (JsonElement c in ExpandJson.Elements(root, "Coverage"))
                coverage[ExpandJson.GetString(c, "Target")] = (ExpandJson.GetString(c, "Title"), ExpandJson.Get(c, "ImportantTotal"), ExpandJson.Get(c, "ImportantBefore"));
            foreach (JsonElement f in ExpandJson.Elements(root, "Important"))
                expandImportant.Add((ExpandJson.GetString(f, "Target"), ExpandJson.Has(f, "CoveredBefore"), ExpandJson.Elements(f, "Lines").Select(l => l.GetString() ?? string.Empty).ToList()));
            foreach (KeyValuePair<string, (string Title, int Total, int Before)> c in coverage)
                ExpandCoverage.Add(new ExpandCoverageItem(c.Key, c.Value.Title, c.Value.Total, c.Value.Before));
            HasExpandPlan = true;
            ApplyExpandFilter();
            OnExpandLineTicked();
        }

        private void OnExpandLineTicked()
        {
            HashSet<string> ticked = new(expandLines.Where(l => l.IsSelected && l.CanTick).Select(l => l.Id), StringComparer.Ordinal);
            foreach (ExpandCoverageItem item in ExpandCoverage)
                item.After = expandImportant.Count(f => string.Equals(f.Target, item.Target, StringComparison.OrdinalIgnoreCase) && (f.Before || f.Lines.Any(ticked.Contains)));
            foreach (ExpandCategoryItem category in ExpandCategories)
                category.Refresh();
            int joins = expandLines.Count(l => l.IsJoin && l.IsSelected), created = expandLines.Count(l => l.IsNew && l.IsSelected);
            int relations = expandLines.Where(l => l.IsJoin && l.IsSelected).Select(l => l.Relation).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            ExpandTickedCount = joins + created;
            // The plan's line follows the ticks, so it always says what Apply does (owner 2026-12-05: the plan said 10 new
            // relations, Apply made the 9 that were still ticked).
            string joined = Plural("{0} of your relations gets an action", "{0} of your relations get an action", relations);
            string fresh = Plural("{0} new relation", "{0} new relations", created);
            ExpandTickedText = T("Ticked: {0}, {1}.", joined, fresh);
            int unplaced = expandLines.Count(l => l.IsUnplaced), important = expandLines.Count(l => l.IsUnplaced && l.Essential);
            if (expandLines.Count > 0)
                ExpandSummary = T("{0}: {1}; {2} on free inputs; {3} not placed{4}.", string.Join(", ", expandTargetTitles), joined, fresh, unplaced,
                    important > 0 ? " " + T("({0} important)", important) : string.Empty);
        }

        private void ApplyExpandFilter()
        {
            foreach (ExpandLineItem line in expandLines)
                line.IsVisible = (line.IsJoin && ExpandShowJoins) || (line.IsNew && ExpandShowNew) || (line.IsUnplaced && ExpandShowUnplaced);
            foreach (ExpandCategoryItem category in ExpandCategories)
                category.Refresh();
        }

        [RelayCommand]
        private void TickAllExpandLines()
        {
            foreach (ExpandLineItem line in expandLines.Where(l => l.CanTick && l.IsVisible))
                line.IsSelected = true;
        }

        [RelayCommand]
        private void TickNoExpandLines()
        {
            foreach (ExpandLineItem line in expandLines.Where(l => l.CanTick && l.IsVisible))
                line.IsSelected = false;
        }

        // Writes the ticked lines in one change; true when it was applied (the window then shows the export).
        internal async Task<bool> ApplyExpandPlanAsync()
        {
            if (!CanApplyExpand || !File.Exists(expandPlanFile))
                return false;
            List<string> only = expandLines.Where(l => l.CanTick && l.IsSelected).Select(l => l.Id).ToList();
            string targets = ExpandTargetsText;
            string note = T("Expanded to {0}", targets);
            IsExpandBusy = true;
            try
            {
                EngineCommandResult? result = await RunEngineAsync(["relations", "expand", "--apply", "--plan-file", expandPlanFile, "--only", string.Join(",", only)],
                    includeProfile: true, mutatesProfile: true, busyLabel: N("Expanding your relations..."), forceText: false, historyNote: note);
                if (result == null || result.ExitCode != 0)
                {
                    ExpandStatus = T("Not applied: {0}", Loc.Translate(FirstLine(result?.StandardError) + (result != null && result.StandardError.Length == 0 ? FirstLine(result.StandardOutput) : string.Empty)));
                    return false;
                }
                int joined = 0, created = 0, joinsTicked = 0, newTicked = 0;
                List<string> skipped = [];
                try
                {
                    using JsonDocument doc = JsonDocument.Parse(ExtractJsonPayload(result.StandardOutput));
                    joined = ExpandJson.Get(doc.RootElement, "Joined");
                    created = ExpandJson.Get(doc.RootElement, "Created");
                    joinsTicked = ExpandJson.Get(doc.RootElement, "JoinsTicked");
                    newTicked = ExpandJson.Get(doc.RootElement, "NewTicked");
                    skipped = ExpandJson.Elements(doc.RootElement, "Skipped").Select(s => s.GetString() ?? string.Empty).Where(s => s.Length > 0).ToList();
                }
                catch (JsonException)
                {
                }
                ExpandApplied = true;
                ExpandAppliedCounts = (joined, joinsTicked, created, newTicked);
                ExpandAppliedText = T("Done: {0}, {1}. Ctrl+Z (or Undo in the top bar) takes all of it back.",
                                        Plural("{0} of your relations got an action", "{0} of your relations got an action", joined), Plural("{0} new relation", "{0} new relations", created)) +
                                    (joined < joinsTicked || created < newTicked
                                        ? Environment.NewLine + T("{0} of the ticked lines could not be applied (the profile changed since the plan): {1}", joinsTicked - joined + newTicked - created,
                                            string.Join("; ", skipped.Take(5)) + (skipped.Count > 5 ? " ..." : string.Empty))
                                        : skipped.Count > 0 ? Environment.NewLine + T("Left out: {0}", string.Join("; ", skipped.Take(5)) + (skipped.Count > 5 ? " ..." : string.Empty)) : string.Empty);
                StatusText = ExpandAppliedText;
                RefreshHistoryState();
                await RefreshRelationsAsync();
                await RefreshBindsAsync();
                // (2.7.7) the grips named for these aircraft are in the profile now
                await LoadAircraftGripsAsync();
                // The export of the target's games, offered right here.
                await RefreshExportGamesAsync();
                ExpandExportGames.Clear();
                foreach (ExportGameItem game in ExportGames.Where(g => g.CanExport && expandTargetGames.Any(t => string.Equals(t, g.GameId, StringComparison.OrdinalIgnoreCase))))
                    ExpandExportGames.Add(game);
                OnPropertyChanged(nameof(HasExpandExportGames));
                HasNewExpandTargets = false;
                return true;
            }
            finally
            {
                IsExpandBusy = false;
            }
        }

        [RelayCommand]
        private async Task ExportAfterExpandAsync(ExportGameItem? game)
        {
            if (game == null)
                return;
            await ExportGameNowCommand.ExecuteAsync(game);
            ExpandAppliedText = ExpandAppliedText + Environment.NewLine + StatusText;
        }

        // ---- aircraft, modules and games newer than the command lists ----

        private void ReadExpandNotRead(JsonElement root)
        {
            List<(string Token, string Name)> notRead = ExpandJson.Elements(root, "NotRead")
                .Select(t => (ExpandJson.GetString(t, "Game") + "|" + ExpandJson.GetString(t, "Key"), ExpandJson.GetString(t, "Name")))
                .Where(t => !ListPrefs.ExpandDismissedTargets.Contains(t.Item1, StringComparer.OrdinalIgnoreCase)).ToList();
            expandNotRead = notRead.Select(t => t.Token).ToList();
            ExpandNotReadText = notRead.Count == 0 ? string.Empty
                : T("Installed, but JoyPro has not read its controls yet: {0}. Read them, then it is in the list.",
                    string.Join(", ", notRead.Select(t => t.Name).Take(4)) + (notRead.Count > 4 ? " +" + (notRead.Count - 4).ToString(CultureInfo.InvariantCulture) : string.Empty));
        }

        // A module, aircraft or game installed or updated after JoyPro last read it: the games' controls are read again
        // (the refresh of the Start page's update notice: DCS headless, the others from their files), then the list and
        // the Start page card show it. Nothing else changes.
        [RelayCommand]
        private async Task ReadExpandControlsAsync()
        {
            if (IsExpandBusy)
                return;
            IsExpandBusy = true;
            try
            {
                await RunDbUpdateCheckAsync(["db", "check-updates"], "Checking games for updates...");
                List<DbUpdateItem> items = DbUpdateItems.Where(i => DbRefreshArguments(i) != null).ToList();
                if (expandNotRead.Any(t => t.StartsWith("DCS|", StringComparison.OrdinalIgnoreCase)) && !items.Any(i => i.Game == "DCS"))
                    items.Add(new DbUpdateItem("DCS", JoyPro.Gui.Views.Controls.GameBadge.FullName("DCS"), string.Empty, "engine dcs refresh id"));
                if (items.Count == 0)
                {
                    ExpandStatus = T("JoyPro has read every installed game's controls already; nothing new found.");
                    StatusText = ExpandStatus;
                    return;
                }
                foreach (DbUpdateItem item in items)
                    await RefreshDbUpdateAsync(item);
                List<string> ticked = ExpandTargetTree.AllNodes().Where(n => n.IsLeaf && !n.IsLine && n.IsChecked == true).Select(n => n.Game + "|" + n.Key).ToList();
                await LoadExpandTargetsAsync(ticked);
                await LookForNewExpandTargetsAsync(CancellationToken.None, false);
                ExpandStatus = T("Read again: {0}. What is new is in the list now.", string.Join(", ", items.Select(i => i.DisplayName)));
                StatusText = ExpandStatus;
            }
            finally
            {
                IsExpandBusy = false;
            }
        }

        // ---- the Start page: an installed module or game the profile has nothing of ----

        // After the Start page's look at the games (background, idle, low priority): the installed modules and games the
        // profile has no relation of, unless the user said "Not now" to them.
        private async Task LookForNewExpandTargetsAsync(CancellationToken token, bool background)
        {
            if (!HasProfile || ProfileRelationCount == 0 || !File.Exists(ProfilePath))
            {
                HasNewExpandTargets = false;
                return;
            }
            string enginePath = ResolveEnginePath();
            if (string.IsNullOrWhiteSpace(enginePath) || !File.Exists(enginePath))
                return;
            List<string> args = ["--profile", ProfilePath, "--status", "false", "--benchmark", "false", "--load-corrections", "false", "relations", "expand", "targets"];
            // Automatically expand (Settings > Games): the same look also says what is new since the last one.
            string knownFile = AutoExpandNew ? AutoExpandKnownFile(ProfilePath) : string.Empty;
            if (!autoExpandRunning)
                AutoExpandTask = Task.FromResult(false);
            if (knownFile.Length > 0)
                args.AddRange(["--known", knownFile]);
            try
            {
                EngineCommandResult result = await cliClient.RunStreamingAsync(enginePath, args, new EngineRunOptions { LowPriority = background, KillOnCancel = true }, token);
                token.ThrowIfCancellationRequested();
                if (result.ExitCode != 0)
                    return;
                using JsonDocument doc = JsonDocument.Parse(ExtractJsonPayload(result.StandardOutput));
                newExpandTargetNames.Clear();
                foreach (JsonElement item in ExpandJson.Elements(doc.RootElement, "Targets"))
                    newExpandTargetNames[ExpandJson.GetString(item, "Game") + "|" + ExpandJson.GetString(item, "Key")] = ExpandJson.GetString(item, "Name");
                newExpandTargets = ExpandJson.Elements(doc.RootElement, "NewTargets").Select(t => t.GetString() ?? string.Empty)
                    .Where(t => t.Length > 0 && !ListPrefs.ExpandDismissedTargets.Contains(t, StringComparer.OrdinalIgnoreCase)).ToList();
                ReadExpandNotRead(doc.RootElement);
                ShowNewExpandTargets();
                // (its own run: the look and the Start page do not wait for it)
                if (knownFile.Length > 0)
                    AutoExpandAfterLook(doc.RootElement, knownFile);
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
            {
                JoyPro.Logging.JoyProLog.Warn("Expand", "The new modules could not be read", ex);
            }
        }
        // The names of the targets of the last look ("DCS|F-16C_50" -> "F-16C Viper").
        private readonly Dictionary<string, string> newExpandTargetNames = new(StringComparer.OrdinalIgnoreCase);

        // The Start page card: the new targets of the last look (less what the automatic expand did meanwhile).
        private void ShowNewExpandTargets()
        {
            HasNewExpandTargets = newExpandTargets.Count > 0 || HasExpandNotRead;
            OnPropertyChanged(nameof(HasNewExpandTargetList));
            List<string> shown = newExpandTargets.Select(t => newExpandTargetNames.TryGetValue(t, out string? name) && name.Length > 0 ? name : t).ToList();
            NewExpandTargetsText = shown.Count == 0 ? ExpandNotReadText
                : (HasExpandNotRead ? ExpandNotReadText + Environment.NewLine : string.Empty) + T("Installed, but not in your profile yet: {0}. JoyPro can expand your relations to it: your relations get its commands where they do the same, the rest goes on free inputs in your style. You see the plan first.",
                    string.Join(", ", shown.Take(4)) + (shown.Count > 4 ? " +" + (shown.Count - 4).ToString(CultureInfo.InvariantCulture) : string.Empty));
        }
    }

    // The plan's JSON fields (names, not texts).
    internal static class ExpandJson
    {
        public static IEnumerable<JsonElement> Elements(JsonElement item, string name) =>
            item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out JsonElement array) && array.ValueKind == JsonValueKind.Array ? array.EnumerateArray().ToList() : [];

        public static string GetString(JsonElement item, string name) =>
            item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;

        public static bool Has(JsonElement item, string name) =>
            item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.True;

        public static int Get(JsonElement item, string name) =>
            item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number) ? number : 0;
    }
}
