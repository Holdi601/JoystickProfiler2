using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using JoyPro.Gui.Models;

namespace JoyPro.Gui.Services;

// What the list pages remember besides ui-settings.json (a file of its own, so it never races the main settings):
// the filter ticks of the Relations and Binds pages, and the questions the user said not to ask again
// ("Remove this action?"), which Settings > Confirmations switches back on. <settings>\list-preferences.json.
public sealed class ListPreferences
{
    public Dictionary<string, ListFilterState> Filters { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    // Question key -> false: do not ask (the answer is yes).
    public Dictionary<string, bool> Confirmations { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    // The Binds page's peek at the selected relation's actions is open.
    public bool BindPeekOpen { get; set; } = true;

    // The Binds page's "Axis response" section: open by itself for an axis bind until the user closes it (then closed
    // until they open it again).
    public bool AxisResponseOpen { get; set; } = true;

    // The Binds page's "Modifiers on this bind" panel is open (its close button: only the title line stays).
    public bool BindModifiersOpen { get; set; } = true;

    // The Binds page's axis response: per relation the rows last saved for ("game:DCS" = the aircraft that use DCS's
    // curve, else plane / game / family scopes, "base"); they are ticked again when the relation opens.
    public Dictionary<string, List<string>> AxisCurveTicks { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    // The Relations page's filter block (groups, games, devices, bound, axes / buttons, sort, search scope) is open.
    public bool RelationFiltersOpen { get; set; } = true;

    // List -> its sort levels ("device:asc", "input:asc", "name:desc"); none = by name.
    public Dictionary<string, List<string>> Sorts { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    // Aircraft kept in a relation's action although its command does something else there ("Keep for all", "use here"):
    // relation|game|id|plane; the "same id, different meaning" check does not ask about them again.
    public List<string> KeptAircraft { get; set; } = [];

    // The games whose import showed the watcher hint once ("changes come in through Watch for changes").
    public List<string> WatcherHintShownGames { get; set; } = [];

    // Installed modules / games ("GAME|key") whose "Expand your relations" card the user answered with "Not now".
    public List<string> ExpandDismissedTargets { get; set; } = [];

    // (2.7.11) The Start page's device cards whose picture options (picture bar, "Wrong device?") the user opened: the
    // devices' names (with their instance GUID). Folded away by default.
    public List<string> DeviceCardPicturesOpen { get; set; } = [];

    // The Expand window: the local AI as second opinion, and which kinds of plan lines are shown.
    public bool ExpandAskAi { get; set; }

    public bool ExpandShowJoins { get; set; } = true;

    public bool ExpandShowNew { get; set; } = true;

    public bool ExpandShowUnplaced { get; set; } = true;

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    public static string DefaultPath => Path.Combine(AppInfo.SettingsFolder, "list-preferences.json");

    public static ListPreferences Load(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                ListPreferences? loaded = JsonSerializer.Deserialize<ListPreferences>(File.ReadAllText(path), Options);
                if (loaded != null)
                {
                    loaded.Filters = new Dictionary<string, ListFilterState>(loaded.Filters ?? [], StringComparer.OrdinalIgnoreCase);
                    loaded.Confirmations = new Dictionary<string, bool>(loaded.Confirmations ?? [], StringComparer.OrdinalIgnoreCase);
                    loaded.KeptAircraft ??= [];
                    loaded.WatcherHintShownGames ??= [];
                    loaded.ExpandDismissedTargets ??= [];
                    loaded.DeviceCardPicturesOpen ??= [];
                    loaded.Sorts = new Dictionary<string, List<string>>(loaded.Sorts ?? [], StringComparer.OrdinalIgnoreCase);
                    loaded.AxisCurveTicks = new Dictionary<string, List<string>>(loaded.AxisCurveTicks ?? [], StringComparer.OrdinalIgnoreCase);
                    return loaded;
                }
            }
        }
        catch (Exception)
        {
            // A broken file: start with the defaults.
        }
        return new ListPreferences();
    }

    public void Save(string path)
    {
        try
        {
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(dir))
                Directory.CreateDirectory(dir);
            File.WriteAllText(path, JsonSerializer.Serialize(this, Options));
        }
        catch (Exception writeError)
        {
            JoyPro.Gui.Services.UiErrors.Note(writeError);
            // Not remembered this time.
        }
    }

    public bool ShouldAsk(string key) => !Confirmations.TryGetValue(key, out bool ask) || ask;
}
