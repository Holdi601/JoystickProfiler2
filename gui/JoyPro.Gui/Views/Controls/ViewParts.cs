using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using JoyPro.Gui.Models;

namespace JoyPro.Gui.Views.Controls;

// The parts of the main window the user can hide, move and resize (Settings > My view): which controls count as parts,
// how a part is named so that it is found again after a restart, in another language and in a later version (ViewPart),
// and the search for it. Areas (the pages, the top bar, the bottom bar) are marked in MainWindow.axaml with
// controls:ViewParts.Area.
public static class ViewParts
{
    public static readonly AttachedProperty<string?> AreaProperty =
        AvaloniaProperty.RegisterAttached<Control, string?>(nameof(ViewPart.Area), typeof(ViewParts));

    // The English text and tooltip of a control ({l:T}, set by Localization/TExtension.cs).
    public static readonly AttachedProperty<string?> EnglishTextProperty =
        AvaloniaProperty.RegisterAttached<Control, string?>("EnglishText", typeof(ViewParts));

    public static readonly AttachedProperty<string?> EnglishTipProperty =
        AvaloniaProperty.RegisterAttached<Control, string?>("EnglishTip", typeof(ViewParts));

    public static string? GetArea(Control control) => control.GetValue(AreaProperty);

    public static void SetArea(Control control, string? value) => control.SetValue(AreaProperty, value);

    internal static string GetEnglish(Control control) => control.GetValue(EnglishTextProperty) ?? string.Empty;

    // Settings sections that bring everything back: always there. Nothing inside "My view" itself is a part.
    private static readonly string[] KeptSections = [ViewModels.MainWindowViewModel.MyViewSectionId, "views", "pages"];

    private static bool IsMyViewSection(Control control) => control is SettingsSection { SectionId: ViewModels.MainWindowViewModel.MyViewSectionId };

    // Does the control hold what brings everything back, or what must not disappear while a command runs?
    internal static bool HoldsKeptParts(Control control) =>
        control.GetSelfAndLogicalDescendants().OfType<Control>().Any(c => c.Name is "CompactBusyRow" || c is SettingsSection section && KeptSections.Contains(section.SectionId));

    internal static void RememberText(Control control, AvaloniaProperty property, string english)
    {
        if (property == ToolTip.TipProperty || property.Name is "Watermark" or "PlaceholderText")
            control.SetValue(EnglishTipProperty, english);
        else if (property.Name is nameof(TextBlock.Text) or nameof(ContentControl.Content) or nameof(HeaderedContentControl.Header) or nameof(SettingsSection.Title))
            control.SetValue(EnglishTextProperty, english);
    }

    // ---- what counts as a part ----

    // A control that is one thing for the user: nothing inside it is a part of its own.
    private static bool IsWhole(Control control) => control is Button or TextBox or ComboBox or Slider or NumericUpDown or AutoCompleteBox or
        DataGrid or ProgressBar or Viewbox or MenuItem or Image || Services.Help.HelpResolver.IsHelpTarget(control) && control is not (Expander or ListBoxItem or TabItem or TreeViewItem);

    // The place of a control: its area and the way to it from there. Null: not in an area.
    private static (Control Root, string Path)? PlaceOf(Control control)
    {
        List<string> way = [];
        StyledElement at = control;
        while (true)
        {
            if (at is Control c && GetArea(c) is { Length: > 0 })
            {
                way.Reverse();
                return (c, string.Join("/", way));
            }
            if (at.Parent is not { } parent)
                return null;
            way.Add(Step(parent, at));
            at = parent;
        }
    }

    // The step from a parent to its child: the place in a panel, "0" for the one content, "h" for a header, "*" for what
    // a data template made (a row of a list).
    internal static string Step(StyledElement parent, StyledElement child) => parent switch
    {
        Panel panel => panel.Children.IndexOf((Control)child).ToString(System.Globalization.CultureInfo.InvariantCulture),
        ContentControl content when ReferenceEquals(content.Content, child) => "0",
        HeaderedContentControl headered when ReferenceEquals(headered.Header, child) => "h",
        Decorator or Viewbox => "0",
        ItemsControl { ItemsSource: null } items when items.Items.IndexOf(child) is int index and >= 0 => index.ToString(System.Globalization.CultureInfo.InvariantCulture),
        _ => "*"
    };

    private static bool IsRowPath(string path) => path.Contains('*', StringComparison.Ordinal);

    // A panel whose children can be taken out and put beside others.
    private static bool IsArrangeable(StyledElement? parent) => parent is StackPanel or Grid or WrapPanel or DockPanel or Avalonia.Controls.Primitives.UniformGrid ||
        parent?.GetType() == typeof(Panel);

    private static bool IsProtectedArea(Control control) =>
        control.Name is "NavBar" || control.GetLogicalAncestors().OfType<Control>().Any(a => a.Name is "NavBar");

    public static bool IsPart(Control control)
    {
        if (control.TemplatedParent != null || control is GridSplitter or Popup or PlacedGroup || GetArea(control) is { Length: > 0 } || IsProtectedArea(control))
            return false;
        if (PlaceOf(control) is not { } place || place.Path.Length == 0)
            return false;
        // (Children of other panels, such as the tabs of the Settings page, are made and remade by the program.)
        return (IsArrangeable(control.Parent) || control.Parent is SettingsSectionsPanel || control is TabItem) && !control.GetLogicalAncestors().OfType<Control>().Any(a => IsWhole(a) || IsMyViewSection(a));
    }


    // The parts under a visual, from the closest to the largest. Inside a button or field only the whole control counts.
    public static List<Control> PartsAt(Visual? hit)
    {
        List<Control> chain = [];
        for (Visual? v = hit; v != null; v = v.GetVisualParent())
        {
            if (v is not Control control)
                continue;
            if (GetArea(control) is { Length: > 0 })
                return chain;
            // The text or icon in a button: the button. A template's own parts drop out as well.
            if (IsWhole(control) || control.TemplatedParent is Control owner && IsWhole(owner))
                chain.Clear();
            if (IsPart(control))
                chain.Add(control);
        }
        return [];
    }

    public static bool CanHide(Control control)
    {
        // Warnings, questions and the progress of a running command stay.
        if (control.Name is "CompactBusyRow" || control is Border border && border.Classes.Contains("callout") && (border.Classes.Contains("warn") || border.Classes.Contains("error")))
            return false;
        if (control is Button { Name: "HelpButton" })
            return false;
        return !HoldsKeptParts(control);
    }

    // Can it be taken out of its place? Not a row of a list, a tab or a Settings section (these have an order of their
    // own), and not a control with data of its own or a radio button that only knows its neighbours.
    public static bool CanMove(Control control) =>
        CanStandBeside(control) && control is not RadioButton { GroupName: null or "" } && !HoldsKeptParts(control);

    // Can another part be put beside it?
    public static bool CanStandBeside(Control control) =>
        IsPart(control) && IsArrangeable(control.Parent) && control is not (TabItem or SettingsSection) && PlaceOf(control) is { } place && !IsRowPath(place.Path) &&
        (ViewArranger.IsPinned(control) || !control.IsSet(StyledElement.DataContextProperty));

    // ---- naming and finding ----

    public static ViewPart? Describe(Control control)
    {
        if (PlaceOf(control) is not { } place)
            return null;
        ViewPart part = new()
        {
            Area = GetArea(place.Root)!,
            Type = control.GetType().Name,
            Name = NameOf(control),
            Text = control.GetValue(EnglishTextProperty) ?? string.Empty,
            Tip = control.GetValue(EnglishTipProperty) ?? string.Empty,
            Path = place.Path
        };
        if (part.Text.Length == 0)
            part.Inside = Inside(control);
        return part;
    }

    private static string NameOf(Control control) =>
        control is SettingsSection section ? "section:" + section.SectionId : control.Name is { } name && !name.StartsWith("PART_", StringComparison.Ordinal) ? name : string.Empty;

    private static List<string> Inside(Control control)
    {
        List<string> words = [];
        foreach (Control c in control.GetLogicalDescendants().OfType<Control>())
        {
            string word = NameOf(c) is { Length: > 0 } name ? "#" + name : c.GetValue(EnglishTextProperty) ?? c.GetValue(EnglishTipProperty) ?? string.Empty;
            if (word.Length == 0 || words.Contains(word))
                continue;
            words.Add(word);
            if (words.Count == 4)
                break;
        }
        return words;
    }

    // How well a control fits a saved part; 0: not it.
    internal static int Score(ViewPart saved, Control control)
    {
        if (!string.Equals(control.GetType().Name, saved.Type, StringComparison.Ordinal) || !string.Equals(NameOf(control), saved.Name, StringComparison.Ordinal))
            return 0;
        string text = control.GetValue(EnglishTextProperty) ?? string.Empty;
        if (saved.Name.Length == 0 && !string.Equals(text, saved.Text, StringComparison.Ordinal))
            return 0;
        if (PlaceOf(control) is not { } place || !string.Equals(GetArea(place.Root), saved.Area, StringComparison.Ordinal) || IsRowPath(place.Path) != saved.IsInRows)
            return 0;
        bool samePath = string.Equals(place.Path, saved.Path, StringComparison.Ordinal);
        int score = 1;
        if (saved.Name.Length > 0)
            score += 1000;
        else if (saved.Text.Length > 0)
            score += 300;
        else
        {
            bool sameTip = string.Equals(control.GetValue(EnglishTipProperty) ?? string.Empty, saved.Tip, StringComparison.Ordinal);
            int shared = saved.Inside.Count == 0 ? 0 : Inside(control).Intersect(saved.Inside).Count();
            bool known = sameTip && saved.Tip.Length > 0 || shared > 0 && shared * 2 >= saved.Inside.Count;
            // Nothing to know it by: only at exactly its place, and only if it still says nothing.
            if (!known && !(samePath && sameTip && saved.Inside.Count == 0 && Inside(control).Count == 0))
                return 0;
            score += (sameTip ? 100 : 0) + shared * 40;
        }
        return score + (samePath ? 200 : CommonSteps(place.Path, saved.Path));
    }

    private static int CommonSteps(string a, string b)
    {
        string[] x = a.Split('/'), y = b.Split('/');
        int same = 0;
        while (same < x.Length && same < y.Length && x[same] == y[same])
            same++;
        return Math.Min(same, 50);
    }

    // A control in a row of a list that a saved part hides: the same kind of row (its text or name, or exactly its place).
    internal static bool FitsRow(ViewPart saved, Control control)
    {
        if (!string.Equals(control.GetType().Name, saved.Type, StringComparison.Ordinal) || control.TemplatedParent != null || Score(saved, control) <= 0)
            return false;
        string path = PlaceOf(control)!.Value.Path;
        return string.Equals(path, saved.Path, StringComparison.Ordinal) ||
            string.Equals(RowStep(path), RowStep(saved.Path), StringComparison.Ordinal) && (saved.Name.Length > 0 || saved.Text.Length > 0 || saved.Tip.Length > 0);
    }

    private static string RowStep(string path) => path[(path.LastIndexOf('*') + 1)..];

    // Every control of the areas that could be a part (what data templates made is left out: rows are found when they
    // appear).
    internal static Dictionary<string, List<Control>> Candidates(Control windowContent, IReadOnlySet<string> types)
    {
        Dictionary<string, List<Control>> found = new(StringComparer.Ordinal);
        foreach (Control area in windowContent.GetLogicalDescendants().OfType<Control>().Where(c => GetArea(c) is { Length: > 0 }).ToList())
            Collect(area, GetArea(area)!);
        return found;

        void Collect(Control parent, string area)
        {
            foreach (Control child in parent.GetLogicalChildren().OfType<Control>())
            {
                if (child.TemplatedParent != null || Step(parent, child) == "*")
                    continue;
                string type = child.GetType().Name;
                if (types.Contains(type))
                {
                    string key = area + "/" + type;
                    if (!found.TryGetValue(key, out List<Control>? list))
                        found[key] = list = [];
                    list.Add(child);
                }
                if (!IsWhole(child))
                    Collect(child, area);
            }
        }
    }

    // Every part of every area, without the rows of lists.
    internal static List<Control> AllParts(Control windowContent)
    {
        List<Control> parts = [];
        foreach (Control area in windowContent.GetLogicalDescendants().OfType<Control>().Where(c => GetArea(c) is { Length: > 0 }).ToList())
            Collect(area);
        return parts;

        void Collect(Control parent)
        {
            foreach (Control child in parent.GetLogicalChildren().OfType<Control>())
            {
                if (child.TemplatedParent != null || Step(parent, child) == "*")
                    continue;
                if (IsPart(child))
                    parts.Add(child);
                if (!IsWhole(child))
                    Collect(child);
            }
        }
    }

    internal static Control? Find(ViewPart part, Dictionary<string, List<Control>> candidates) =>
        candidates.TryGetValue(part.Area + "/" + part.Type, out List<Control>? list)
            ? list.Select(c => (Control: c, Score: Score(part, c))).Where(c => c.Score > 0).OrderByDescending(c => c.Score).Select(c => c.Control).FirstOrDefault()
            : null;

    // ---- shown to the user ----

    public static string AreaTitle(string area) => area switch
    {
        "header" => T("Top bar"),
        "bottom" => T("Bottom bar"),
        _ => T(Services.Help.HelpCatalog.Page(area).Title)
    };

    // "Auto Assign", "Bind here" ...: the part's own text, else the first text in it, else its tooltip, else its kind.
    public static string TitleOf(ViewPart part)
    {
        string text = part.Text.Length > 0 ? part.Text : part.Inside.FirstOrDefault(i => !i.StartsWith('#')) ?? part.Tip;
        if (text.Length == 0 || text.Contains('{', StringComparison.Ordinal))
            text = part.Tip.Length > 0 && !part.Tip.Contains('{', StringComparison.Ordinal) ? part.Tip : string.Empty;
        string title = text.Length > 0 ? T(text) : T("A part without a name");
        return title.Length > 70 ? title[..69].TrimEnd() + "…" : title;
    }
}
