using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JoyPro.Engine;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;

namespace JoyPro.Gui.ViewModels;

// Keyboard and mouse binds of the Export page (docs/keyboard-and-mouse.md): the switch per game that lets an export write
// them, and the keys the games use for something else themselves, each with a choice (keep, replace, move). The list never
// holds an export back.
public sealed partial class MainWindowViewModel
{
    private readonly List<GameKeyRow> allGameKeyRows = [];

    public ObservableCollection<GameKeyRow> GameKeyRows { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasGameKeyRows))]
    private string gameKeysText = string.Empty;

    // The games whose own keys JoyPro cannot read, with the reason.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasGameKeyRows))]
    private string gameKeysNotChecked = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasGameKeyRows))]
    [NotifyPropertyChangedFor(nameof(IgnoredGameKeysText))]
    [NotifyPropertyChangedFor(nameof(HasIgnoredGameKeys))]
    private int ignoredGameKeyCount;

    [ObservableProperty]
    private bool showIgnoredGameKeys;

    public bool HasGameKeyRows => GameKeysText.Length > 0 || GameKeysNotChecked.Length > 0 || IgnoredGameKeyCount > 0;
    public bool HasIgnoredGameKeys => IgnoredGameKeyCount > 0;
    public string IgnoredGameKeysText => T("Show ignored ({0})", IgnoredGameKeyCount);

    partial void OnShowIgnoredGameKeysChanged(bool value) => ShowGameKeyRows();

    // ---- the switch per game ----

    // The first start with this setting: every game keeps what it did (the import's keyboard box counted for the export).
    internal static void SeedWriteKeys(ExportSettings settings)
    {
        if (settings.WriteKeysSeeded)
            return;
        settings.WriteKeysSeeded = true;
        foreach ((string game, bool keyboard) in settings.Import.RegistryKeyboard)
            settings.WriteKeys.TryAdd(game, keyboard);
        settings.WriteKeys.TryAdd("StarCitizen", settings.Import.StarCitizenKeyboard);
    }

    // IL-2 always wrote its keys; DCS has its own box ("keep keyboard defaults").
    internal bool WritesKeys(string gameId)
    {
        if (string.Equals(gameId, "DCS", StringComparison.OrdinalIgnoreCase))
            return !ExportKeepKeyboardDefaults;
        return exportSettings.WriteKeys.TryGetValue(gameId ?? string.Empty, out bool write) ? write : string.Equals(gameId, "IL2Game", StringComparison.OrdinalIgnoreCase);
    }

    internal void SetWritesKeys(string gameId, bool value)
    {
        if (WritesKeys(gameId) == value)
            return;
        if (string.Equals(gameId, "DCS", StringComparison.OrdinalIgnoreCase))
        {
            ExportKeepKeyboardDefaults = !value;
            return;
        }
        exportSettings.WriteKeys[gameId] = value;
        SaveExportSettings();
        foreach (ExportGameItem game in ExportGames.Where(g => string.Equals(g.GameId, gameId, StringComparison.OrdinalIgnoreCase)))
            game.WritesKeys = value;
        _ = RefreshGameKeysAsync();
    }

    partial void OnExportKeepKeyboardDefaultsChanged(bool value)
    {
        // The DCS box in the options and the tile's box are one setting.
        foreach (ExportGameItem game in ExportGames.Where(g => string.Equals(g.GameId, "DCS", StringComparison.OrdinalIgnoreCase)))
            game.WritesKeys = !value;
        if (ExportGames.Any(g => string.Equals(g.GameId, "DCS", StringComparison.OrdinalIgnoreCase)))
            _ = RefreshGameKeysAsync();
    }

    // ---- the games' own keys ----

    [RelayCommand]
    private async Task RefreshGameKeysAsync()
    {
        List<GameKeyRow> rows = [];
        List<string> notChecked = [];
        foreach (ExportGameItem game in ExportGames.Where(g => g.CanWriteKeys && g.WritesKeys && g.KeyBinds > 0).ToList())
        {
            List<string> args = ["keys", "check", "--game", game.GameId, "--include-ignored"];
            string path = ExportPathOf(game.GameId).Trim();
            if (path.Length > 0)
                args.AddRange(["--path", path]);
            EngineCommandResult? result = await RunEngineAsync(args, includeProfile: true, mutatesProfile: false,
                busyLabel: N("Comparing your keys with the game's..."), forceText: false, background: true, countsAsBusy: false);
            if (result?.ExitCode == 0)
                ReadGameKeys(result.StandardOutput, rows, notChecked);
        }
        allGameKeyRows.Clear();
        allGameKeyRows.AddRange(rows);
        GameKeysNotChecked = string.Join("\n", notChecked);
        ShowGameKeyRows();
        keyboardOverview?.ForgetGameKeys();
    }

    private void ShowGameKeyRows()
    {
        GameKeyRows.Clear();
        foreach (GameKeyRow row in allGameKeyRows.Where(r => !r.IsIgnored || ShowIgnoredGameKeys))
            GameKeyRows.Add(row);
        IgnoredGameKeyCount = allGameKeyRows.Count(r => r.IsIgnored);
        int open = allGameKeyRows.Count(r => !r.IsIgnored && r.Answer.Length == 0);
        int shown = allGameKeyRows.Count(r => !r.IsIgnored);
        GameKeysText = shown == 0 ? string.Empty
            : Plural("{0} key or mouse button of your profile is used by the game for something else.", "{0} keys or mouse buttons of your profile are used by the games for something else.", shown, shown) +
              (open > 0 ? " " + T("Without a choice yet: {0}.", open) : string.Empty);
    }

    internal void ReadGameKeys(string output, List<GameKeyRow> rows, List<string> notChecked)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(ExtractJsonPayload(output));
            if (doc.RootElement.TryGetProperty("NotChecked", out JsonElement reasons) && reasons.ValueKind == JsonValueKind.Array)
                notChecked.AddRange(reasons.EnumerateArray().Select(r => r.GetString() ?? string.Empty).Where(r => r.Length > 0));
            if (!doc.RootElement.TryGetProperty("Conflicts", out JsonElement list) || list.ValueKind != JsonValueKind.Array)
                return;
            foreach (IGrouping<string, JsonElement> group in list.EnumerateArray().GroupBy(c => string.Join("\t", new[] { "Game", "Press", "GameAction", "Relation", "Answer", "MoveTo", "Effect", "Problem" }
                         .Select(name => ReadJsonString(c, name))) + "\t" + ReadJsonBool(c, "Ignored") + ReadJsonBool(c, "CanReplace") + ReadJsonBool(c, "CanMove")))
            {
                JsonElement first = group.First();
                string answer = ReadJsonString(first, "Answer");
                List<GameKeyChoiceItem> choices = [new("keep", T("The game keeps it"))];
                if (ReadJsonBool(first, "CanReplace"))
                    choices.Add(new("replace", T("My profile gets it")));
                if (ReadJsonBool(first, "CanMove"))
                    choices.Add(new("move", T("Move the game's function to another key")));
                IEnumerable<string> held = first.TryGetProperty("Modifiers", out JsonElement modifiers) && modifiers.ValueKind == JsonValueKind.Array
                    ? modifiers.EnumerateArray().Select(m => m.GetString() ?? string.Empty) : [];
                string device = ReadJsonString(first, "Device");
                string input = ReadJsonString(first, "Input");
                bool keyboard = DeviceKinds.IsKeyboard(device);
                rows.Add(new GameKeyRow
                {
                    Keys = group.Select(c => ReadJsonString(c, "Key")).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                    GameId = ReadJsonString(first, "Game"),
                    GameName = DisplayText.GameName(ReadJsonString(first, "Game"), ReadJsonString(first, "GameName")),
                    InputText = RecordedInputText(device, keyboard ? KeyboardKeyNames.ToDcs(input) : DeviceMarkerText.ShortLabel(input), held.Select(KeyboardKeyNames.ToDcs).ToList()),
                    GameAction = ReadJsonString(first, "GameAction"),
                    Relation = ReadJsonString(first, "Relation"),
                    Aircraft = group.Select(c => ReadJsonString(c, "Aircraft")).Where(a => a.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                    IsDefault = ReadJsonBool(first, "IsDefault"),
                    Answer = answer,
                    Effect = ReadJsonString(first, "Effect"),
                    Problem = ReadJsonString(first, "Problem"),
                    IsIgnored = ReadJsonBool(first, "Ignored"),
                    Choices = choices,
                    MoveTo = ReadJsonString(first, "MoveTo"),
                    SelectedChoice = choices.FirstOrDefault(c => c.Id == answer),
                    Chosen = row => _ = ChooseGameKeyAsync(row)
                });
            }
        }
        catch (JsonException ex)
        {
            UiErrors.Note(ex);
        }
    }

    // The picked answer goes into the profile (Ctrl+Z undoes it) and the list shows what the export does now.
    [RelayCommand]
    private async Task ChooseGameKeyAsync(GameKeyRow? row)
    {
        if (row?.SelectedChoice == null)
            return;
        if (row.IsMoving && string.IsNullOrWhiteSpace(row.MoveTo))
        {
            StatusText = T("Type the new key of the game's function first, for example LAlt+G.");
            return;
        }
        List<string> args = GameKeyArgs(row, "choose");
        args.AddRange(["--choice", row.SelectedChoice.Id]);
        if (row.IsMoving)
            args.AddRange(["--to", row.MoveTo.Trim()]);
        EngineCommandResult? result = await RunEngineAsync(args, includeProfile: true, mutatesProfile: true, busyLabel: N("Saving the choice..."), forceText: false);
        if (result?.ExitCode != 0)
            return;
        await RefreshGameKeysAsync();
        StatusText = T("Saved: {0} in {1}. Ctrl+Z undoes it.", row.InputText, row.GameName);
    }

    [RelayCommand]
    private async Task IgnoreGameKeyAsync(GameKeyRow? row)
    {
        if (row == null)
            return;
        EngineCommandResult? result = await RunEngineAsync(GameKeyArgs(row, row.IsIgnored ? "show" : "ignore"), includeProfile: true, mutatesProfile: true,
            busyLabel: N("Saving the choice..."), forceText: false);
        if (result?.ExitCode == 0)
            await RefreshGameKeysAsync();
    }

    private List<string> GameKeyArgs(GameKeyRow row, string action)
    {
        List<string> args = ["keys", action, "--game", row.GameId];
        string path = ExportPathOf(row.GameId).Trim();
        if (path.Length > 0)
            args.AddRange(["--path", path]);
        foreach (string key in row.Keys)
            args.AddRange(["--key", key]);
        return args;
    }
}
