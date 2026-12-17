using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace JoyPro.Gui.Models;

// A part of JoyPro's window (a button, a field, a card ...) as the user's own view names it: by what it is in the
// program (its name, its English text), never by its place alone and never by what it shows (a device name, a path), so
// a view works in every language, in a later version, and tells nothing about its maker. Views/Controls/ViewParts.cs
// makes and finds them.
public sealed class ViewPart
{
    // The page ("binds"), "header" or "bottom".
    public string Area { get; set; } = string.Empty;

    public string Type { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    // The English text and tooltip of the part.
    public string Text { get; set; } = string.Empty;

    public string Tip { get; set; } = string.Empty;

    // A group without a text of its own: the names and texts of the first parts in it.
    public List<string> Inside { get; set; } = [];

    // Where it stands in the page as JoyPro ships it ("0/2/1"; a "*" is a row of a list): tells equal parts apart.
    public string Path { get; set; } = string.Empty;

    // One row of a list: hiding it hides it in every row.
    [JsonIgnore]
    public bool IsInRows => Path.Contains('*', StringComparison.Ordinal);

    [JsonIgnore]
    public string Key => string.Join("\u001f", Area, Type, Name, Text, Path);
}

public enum ViewChangeKind
{
    Hide,
    Move,
    Size
}

public enum ViewSide
{
    Left,
    Top,
    Right,
    Bottom
}

// One change of the user's own view. Moves are applied in their order: each puts Part beside Target.
public sealed class ViewChange
{
    public ViewChangeKind Kind { get; set; }

    public ViewPart Part { get; set; } = new();

    public ViewPart? Target { get; set; }

    public ViewSide Side { get; set; }

    // Size: the width and height (none: as it was). Move: the height a list keeps at its new place.
    public double? Width { get; set; }

    public double? Height { get; set; }
}

// The view of JoyPro as a file to share (*.joypro-view): the pages of the bottom bar, the simpler views, the order of the
// Settings sections and every part the user hid, moved or resized.
public sealed class ViewTemplate
{
    public const string FormatId = "joypro-view";
    public const int CurrentVersion = 1;
    public const int MaxChanges = 1000;
    public const long MaxFileBytes = 2 * 1024 * 1024;
    private const int MaxText = 600;

    public string Format { get; set; } = FormatId;

    public int Version { get; set; } = CurrentVersion;

    // The JoyPro version that wrote it (shown when parts are missing).
    public string JoyProVersion { get; set; } = string.Empty;

    public bool MinimalistMode { get; set; }

    public bool RelationWindowsMode { get; set; }

    public bool CheckInOwnWindow { get; set; }

    public List<string> PageOrder { get; set; } = [];

    public List<string> HiddenPages { get; set; } = [];

    public List<string> SettingsOrder { get; set; } = [];

    public List<ViewChange> Changes { get; set; } = [];

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public string ToJson() => JsonSerializer.Serialize(this, Options);

    // Throws InvalidDataException for a file that is no view (or one of a later format this version cannot read).
    public static ViewTemplate Parse(string json)
    {
        ViewTemplate? view;
        try
        {
            view = JsonSerializer.Deserialize<ViewTemplate>(json, Options);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            throw new InvalidDataException(T("This file is not a JoyPro view."), ex);
        }
        // "format" must be written in the file (the property's default would let any JSON object pass).
        if (view == null || !HasFormat(json) || !string.Equals(view.Format, FormatId, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(T("This file is not a JoyPro view."));
        if (view.Version > CurrentVersion)
            throw new InvalidDataException(T("This view was made with a newer JoyPro. Update JoyPro, then import it again."));
        view.PageOrder = Clean(view.PageOrder);
        view.HiddenPages = Clean(view.HiddenPages);
        view.SettingsOrder = Clean(view.SettingsOrder);
        view.JoyProVersion = Cut(view.JoyProVersion);
        view.Changes = CleanChanges(view.Changes);
        return view;
    }

    private static bool HasFormat(string json)
    {
        using JsonDocument doc = JsonDocument.Parse(json);
        return doc.RootElement.ValueKind == JsonValueKind.Object &&
            doc.RootElement.EnumerateObject().Any(p => string.Equals(p.Name, "format", StringComparison.OrdinalIgnoreCase));
    }

    private static List<string> Clean(List<string>? ids) =>
        (ids ?? []).Where(i => !string.IsNullOrWhiteSpace(i) && i.Length <= 60).Select(i => i.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Take(200).ToList();

    private static string Cut(string? text) => text == null ? string.Empty : text.Length <= MaxText ? text : text[..MaxText];

    // Only changes this version understands, each part once per kind (also for the changes kept in ui-settings.json).
    public static List<ViewChange> CleanChanges(IEnumerable<ViewChange>? changes)
    {
        List<ViewChange> list = [];
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (ViewChange? change in changes ?? [])
        {
            if (list.Count >= MaxChanges)
                break;
            if (change?.Part == null || !Enum.IsDefined(change.Kind) || !Enum.IsDefined(change.Side) || !CleanPart(change.Part))
                continue;
            change.Width = CleanSize(change.Width);
            change.Height = CleanSize(change.Height);
            if (change.Kind == ViewChangeKind.Move && (change.Target == null || !CleanPart(change.Target) || change.Part.IsInRows || change.Target.IsInRows))
                continue;
            if (change.Kind == ViewChangeKind.Size && change.Width == null && change.Height == null)
                continue;
            if (seen.Add(change.Kind + change.Part.Key))
                list.Add(change);
        }
        return list;
    }

    private static bool CleanPart(ViewPart part)
    {
        part.Area = Cut(part.Area);
        part.Type = Cut(part.Type);
        part.Name = Cut(part.Name);
        part.Text = Cut(part.Text);
        part.Tip = Cut(part.Tip);
        part.Path = Cut(part.Path);
        part.Inside = (part.Inside ?? []).Where(i => i != null).Select(Cut).Take(6).ToList();
        return part.Area.Length > 0 && part.Type.Length > 0;
    }

    private static double? CleanSize(double? size) => size is double s && double.IsFinite(s) && s >= 8 ? Math.Min(s, 4000) : null;
}
