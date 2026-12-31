using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JoyPro.DeviceReference;
using JoyPro.Engine;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;

namespace JoyPro.Gui.ViewModels;

public sealed record VoiceGameChoice(string Game, string Name, IReadOnlyList<string> Planes);

// Plane "" = every aircraft.
public sealed record VoicePlaneChoice(string Plane, string Label);

// A relation of the chosen game: ticked = it has a voice command. Changes are kept in the row until "Save".
public sealed partial class VoiceCommandRow : ObservableObject
{
    public string Relation { get; init; } = string.Empty;

    // "" = only a proposal.
    public string Id { get; init; } = string.Empty;

    public string Category { get; init; } = string.Empty;

    public string SavedPhrase { get; init; } = string.Empty;

    public string SavedKeys { get; init; } = string.Empty;

    // profile | game | new | none (engine EngineVoice.Row.KeySource)
    public string KeySource { get; init; } = string.Empty;

    public string Note { get; init; } = string.Empty;

    // "VKB Gladiator, Button 5", "" = none.
    public string ButtonText { get; init; } = string.Empty;

    public string Device { get; init; } = string.Empty;

    // The number the device has in VoiceAttack, 0 = not known.
    public int Joystick { get; init; }

    public bool IsOwnInVoiceAttack { get; init; }

    // Saved, but not in a file for VoiceAttack yet.
    public bool IsPending { get; init; }

    public bool IsSaved => Id.Length > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsChanged), nameof(KeyHint), nameof(AddsKey))]
    private bool isChosen;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsChanged))]
    private string phrase = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsChanged), nameof(KeyHint), nameof(AddsKey))]
    private string keys = string.Empty;

    private bool OtherKeys => !string.Equals((Keys ?? string.Empty).Trim(), SavedKeys, StringComparison.OrdinalIgnoreCase);

    public bool IsChanged => IsChosen != IsSaved || IsChosen && (OtherKeys || (Phrase ?? string.Empty).Trim() != SavedPhrase);

    // Saving this row gives the relation a keyboard bind it does not have.
    public bool AddsKey => IsChosen && (OtherKeys || !IsSaved && KeySource == "new");

    public bool HasNote => Note.Length > 0;

    public bool HasButton => ButtonText.Length > 0;

    public string KeyHint => OtherKeys ? T("your choice")
        : KeySource switch
        {
            "profile" => T("key in your profile"),
            "game" => T("key of the game"),
            "new" => T("free key, new"),
            _ => string.Empty
        };

    public string StateText => IsOwnInVoiceAttack ? T("You built this command further in VoiceAttack. JoyPro leaves it alone.")
        : IsPending ? T("Not in a file for VoiceAttack yet.") : string.Empty;

    public bool HasState => StateText.Length > 0;
}

// A difference between VoiceAttack and the profile.
public sealed partial class VoiceChangeRow : ObservableObject
{
    public string Key { get; init; } = string.Empty;

    public string Title { get; init; } = string.Empty;

    public string WhatText { get; init; } = string.Empty;

    public string Note { get; init; } = string.Empty;

    // It can be ticked: changed in VoiceAttack.
    public bool CanTake { get; init; }

    // A command of the user's own: which relation it belongs to.
    public bool IsNew { get; init; }

    public IReadOnlyList<string> Relations { get; init; } = [];

    public bool HasNote => Note.Length > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WillTake))]
    private bool isChosen;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanTick), nameof(WillTake))]
    private string? relation;

    public bool CanTick => IsNew ? !string.IsNullOrEmpty(Relation) : CanTake;

    public bool WillTake => IsChosen && CanTick;
}

// A device whose joystick number in VoiceAttack only the user knows.
public sealed partial class VoiceJoystickRow : ObservableObject
{
    public string Device { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public IReadOnlyList<int> Numbers { get; } = [1, 2, 3, 4];

    [ObservableProperty]
    private int? number;
}

// The Voice commands page (docs/voice-commands.md, engine voice ...): VoiceAttack commands from the relations of the
// profile. 1. pick actions, phrases and keys, 2. make the file for VoiceAttack, 3. read back what was changed there,
// 4. move a button VoiceAttack listens to. JoyPro never writes into VoiceAttack's own data.
public sealed partial class MainWindowViewModel
{
    internal const string VoiceNavPageId = "voice";
    private readonly List<VoiceCommandRow> allVoiceRows = [];
    private bool loadingVoice;
    private string voiceReadFile = string.Empty;
    private string voiceMadeFile = string.Empty;
    private CancellationTokenSource? voiceRecordCts;

    public ObservableCollection<VoiceGameChoice> VoiceGames { get; } = [];

    public ObservableCollection<VoicePlaneChoice> VoicePlanes { get; } = [];

    // The rows the filter leaves.
    public ObservableCollection<VoiceCommandRow> VoiceRows { get; } = [];

    public ObservableCollection<VoiceChangeRow> VoiceChanges { get; } = [];

    public ObservableCollection<VoiceJoystickRow> VoiceJoysticks { get; } = [];

    // The steps in VoiceAttack after a file was made.
    public ObservableCollection<string> VoiceSteps { get; } = [];

    [ObservableProperty]
    private VoiceGameChoice? selectedVoiceGame;

    [ObservableProperty]
    private VoicePlaneChoice? selectedVoicePlane;

    [ObservableProperty]
    private string voiceSearch = string.Empty;

    [ObservableProperty]
    private bool voiceOnlyChosen;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasVoiceStatus))]
    private string voiceStatus = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasVoiceNotes))]
    private string voiceNotes = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasVoiceFile))]
    private string voiceFileText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasVoiceReadStatus))]
    private string voiceReadStatus = string.Empty;

    [ObservableProperty]
    private bool isRecordingVoice;

    public bool HasVoiceStatus => VoiceStatus.Length > 0;

    public bool HasVoiceNotes => VoiceNotes.Length > 0;

    public bool HasVoiceFile => VoiceFileText.Length > 0;

    public bool HasVoiceReadStatus => VoiceReadStatus.Length > 0;

    public bool IsVoiceStage => CurrentStage == UiStage.VoiceCommands;

    public bool HasVoiceGames => VoiceGames.Count > 0;

    public bool HasVoicePlanes => VoicePlanes.Count > 1;

    public bool HasVoiceRows => allVoiceRows.Count > 0;

    public bool HasVoiceJoysticks => VoiceJoysticks.Count > 0;

    public bool HasVoiceChanges => VoiceChanges.Count > 0;

    private int VoiceChangedRows => allVoiceRows.Count(r => r.IsChanged);

    public bool CanSaveVoice => VoiceChangedRows > 0;

    public string VoiceSaveText => VoiceChangedRows == 0 ? T("Save") : Plural("Save {0} change", "Save {0} changes", VoiceChangedRows, VoiceChangedRows);

    // What saving does beside the voice commands: the consent for new keys.
    public string VoiceSaveHint
    {
        get
        {
            int keys = allVoiceRows.Count(r => r.AddsKey);
            return keys == 0 ? string.Empty
                : Plural("{0} action has no key yet. When you save, JoyPro adds the shown key to it in your profile. Its joystick button stays.",
                    "{0} actions have no key yet. When you save, JoyPro adds the shown keys to them in your profile. Their joystick buttons stay.", keys, keys);
        }
    }

    public bool HasVoiceSaveHint => VoiceSaveHint.Length > 0;

    private int VoiceSavedRows => allVoiceRows.Count(r => r.IsSaved);

    public bool CanMakeVoiceFile => VoiceSavedRows > 0 && !CanSaveVoice;

    public string VoiceFileHint => CanSaveVoice ? T("Save your changes first.")
        : VoiceSavedRows == 0 ? T("Tick the actions you want to say and save them first.")
        : Plural("{0} voice command goes into the file.", "{0} voice commands go into the file.", VoiceSavedRows, VoiceSavedRows);

    private int VoiceTakeCount => VoiceChanges.Count(c => c.WillTake);

    public bool CanTakeVoiceChanges => VoiceTakeCount > 0;

    public string VoiceTakeText => Plural("Take over {0} change", "Take over {0} changes", VoiceTakeCount, VoiceTakeCount);

    // The bar shows the page when VoiceAttack is on this PC; others open it from Settings > Devices.
    [RelayCommand]
    private void GoVoiceCommands()
    {
        if (FindNavPage(VoiceNavPageId) is { } page)
            page.IsAvailable = true;
        CurrentStage = UiStage.VoiceCommands;
        NavBarChanged?.Invoke(this, EventArgs.Empty);
    }

    // Called when the stage changes (OnCurrentStageChanged).
    private void OnVoiceStageChanged(bool shown)
    {
        OnPropertyChanged(nameof(IsVoiceStage));
        if (!shown)
        {
            voiceRecordCts?.Cancel();
            return;
        }
        ReloadReservedInputs();
        RefreshVoiceMoveChoices();
        if (HasProfile && !suppressStageAutoRefresh && !CanSaveVoice)
            // (what was made or compared stays readable after a visit to the Export page)
            _ = RefreshVoiceAsync(keepResults: true);
    }

    // Another profile: nothing of the old one stays on the page.
    private void OnVoiceProfileChanged()
    {
        if (allVoiceRows.Count == 0 && VoiceGames.Count == 0)
            return;
        loadingVoice = true;
        VoiceGames.Clear();
        VoicePlanes.Clear();
        SelectedVoiceGame = null;
        SelectedVoicePlane = null;
        loadingVoice = false;
        ApplyVoiceRows([]);
        ClearVoiceChanges();
        VoiceSteps.Clear();
        VoiceStatus = VoiceNotes = VoiceFileText = VoiceReadStatus = string.Empty;
        OnPropertyChanged(nameof(HasVoiceGames));
        if (IsVoiceStage && HasProfile)
            _ = RefreshVoiceAsync();
    }

    [RelayCommand]
    private Task ReloadVoiceAsync() => RefreshVoiceAsync();

    // The games of the profile, then the list of the chosen one.
    internal async Task RefreshVoiceAsync(bool keepResults = false)
    {
        EngineCommandResult? result = await RunEngineAsync(["voice", "list"], includeProfile: true, mutatesProfile: false, busyLabel: N("Reading the voice commands..."), forceText: false);
        if (result == null || !TryVoiceJson(result, out JsonDocument? doc))
            return;
        using (doc)
        {
            string game = SelectedVoiceGame?.Game ?? string.Empty, plane = SelectedVoicePlane?.Plane ?? string.Empty;
            List<VoiceGameChoice> games = [];
            if (doc!.RootElement.TryGetProperty("Games", out JsonElement items) && items.ValueKind == JsonValueKind.Array)
                games.AddRange(items.EnumerateArray().Select(g => new VoiceGameChoice(ReadJsonString(g, "Game"), ReadJsonString(g, "Name"), ReadStringArray(g, "Planes"))));
            loadingVoice = true;
            try
            {
                VoiceGames.Clear();
                foreach (VoiceGameChoice item in games)
                    VoiceGames.Add(item);
                SelectedVoiceGame = VoiceGames.FirstOrDefault(g => g.Game == game) ?? VoiceGames.FirstOrDefault();
                RebuildVoicePlanes(plane);
            }
            finally
            {
                loadingVoice = false;
            }
        }
        OnPropertyChanged(nameof(HasVoiceGames));
        await LoadVoiceRowsAsync(keepResults);
    }

    private void RebuildVoicePlanes(string plane)
    {
        VoicePlanes.Clear();
        VoicePlanes.Add(new VoicePlaneChoice(string.Empty, T("All aircraft together")));
        foreach (string item in SelectedVoiceGame?.Planes ?? [])
            VoicePlanes.Add(new VoicePlaneChoice(item, item));
        // (one aircraft is the usual case: its keys are known exactly)
        SelectedVoicePlane = VoicePlanes.FirstOrDefault(p => p.Plane == plane && plane.Length > 0) ?? (VoicePlanes.Count == 2 ? VoicePlanes[1] : VoicePlanes[0]);
        OnPropertyChanged(nameof(HasVoicePlanes));
    }

    partial void OnSelectedVoiceGameChanged(VoiceGameChoice? value)
    {
        if (loadingVoice)
            return;
        loadingVoice = true;
        RebuildVoicePlanes(string.Empty);
        loadingVoice = false;
        _ = LoadVoiceRowsAsync();
    }

    partial void OnSelectedVoicePlaneChanged(VoicePlaneChoice? value)
    {
        if (!loadingVoice)
            _ = LoadVoiceRowsAsync();
    }

    private List<string> VoiceScope() => ["--game", SelectedVoiceGame!.Game, "--plane", SelectedVoicePlane is { Plane.Length: > 0 } plane ? plane.Plane : "*"];

    internal async Task LoadVoiceRowsAsync(bool keepResults = false)
    {
        if (!keepResults)
        {
            VoiceNotes = VoiceStatus = VoiceFileText = VoiceReadStatus = string.Empty;
            VoiceSteps.Clear();
            ClearVoiceChanges();
        }
        if (SelectedVoiceGame == null)
        {
            ApplyVoiceRows([]);
            return;
        }
        EngineCommandResult? result = await RunEngineAsync([.. new[] { "voice", "suggest" }, .. VoiceScope()], includeProfile: true, mutatesProfile: false, busyLabel: N("Reading the voice commands..."), forceText: false);
        if (result == null || !TryVoiceJson(result, out JsonDocument? doc))
            return;
        using (doc)
        {
            JsonElement root = doc!.RootElement;
            List<VoiceCommandRow> rows = [];
            if (root.TryGetProperty("Rows", out JsonElement items) && items.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in items.EnumerateArray())
                {
                    string id = ReadJsonString(item, "Id"), phrase = ReadJsonString(item, "Phrase"), keys = ReadJsonString(item, "KeysText"), input = ReadJsonString(item, "Input"), device = ReadJsonString(item, "Device");
                    rows.Add(new VoiceCommandRow
                    {
                        Relation = ReadJsonString(item, "Relation"),
                        Id = id,
                        Category = ReadJsonString(item, "Category"),
                        SavedPhrase = phrase,
                        SavedKeys = keys,
                        Phrase = phrase,
                        Keys = keys,
                        KeySource = ReadJsonString(item, "KeySource"),
                        Note = EngineText.Tr(ReadJsonString(item, "Note")),
                        Device = device,
                        ButtonText = input.Length == 0 ? string.Empty : T("{0} on {1}", ReadableNames.Input(input), DeviceLabelForStatus(device)),
                        Joystick = ReadJsonInt(item, "Joystick"),
                        IsOwnInVoiceAttack = ReadJsonBool(item, "OwnInVoiceAttack"),
                        IsPending = id.Length > 0 && ReadJsonBool(item, "Pending"),
                        IsChosen = id.Length > 0
                    });
                }
            }
            VoiceNotes = string.Join(Environment.NewLine, ReadStringArray(root, "Warnings").Select(EngineText.Tr));
            ApplyVoiceRows(rows);
        }
    }

    private void ApplyVoiceRows(List<VoiceCommandRow> rows)
    {
        foreach (VoiceCommandRow row in allVoiceRows)
            row.PropertyChanged -= VoiceRowChanged;
        allVoiceRows.Clear();
        // The voice commands there are first, then the proposals.
        allVoiceRows.AddRange(rows.OrderByDescending(r => r.IsSaved));
        foreach (VoiceCommandRow row in allVoiceRows)
            row.PropertyChanged += VoiceRowChanged;
        Dictionary<string, int?> numbers = VoiceJoysticks.ToDictionary(j => j.Device, j => j.Number, StringComparer.OrdinalIgnoreCase);
        VoiceJoysticks.Clear();
        foreach (string device in rows.Where(r => r.HasButton && r.Joystick == 0).Select(r => r.Device).Distinct(StringComparer.OrdinalIgnoreCase))
            VoiceJoysticks.Add(new VoiceJoystickRow { Device = device, Name = DeviceLabelForStatus(device), Number = numbers.GetValueOrDefault(device) });
        FilterVoiceRows();
        OnPropertyChanged(nameof(HasVoiceRows));
        OnPropertyChanged(nameof(HasVoiceJoysticks));
        NotifyVoice();
    }

    partial void OnVoiceSearchChanged(string value) => FilterVoiceRows();

    partial void OnVoiceOnlyChosenChanged(bool value) => FilterVoiceRows();

    private void FilterVoiceRows()
    {
        string[] words = (VoiceSearch ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        VoiceRows.Clear();
        foreach (VoiceCommandRow row in allVoiceRows)
        {
            if ((!VoiceOnlyChosen || row.IsChosen) && words.All(w => (row.Relation + " " + row.Phrase + " " + row.Category + " " + row.Keys).Contains(w, StringComparison.CurrentCultureIgnoreCase)))
                VoiceRows.Add(row);
        }
    }

    private void VoiceRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(VoiceCommandRow.IsChanged) or nameof(VoiceCommandRow.AddsKey))
            NotifyVoice();
    }

    private void NotifyVoice()
    {
        OnPropertyChanged(nameof(CanSaveVoice));
        OnPropertyChanged(nameof(VoiceSaveText));
        OnPropertyChanged(nameof(VoiceSaveHint));
        OnPropertyChanged(nameof(HasVoiceSaveHint));
        OnPropertyChanged(nameof(CanMakeVoiceFile));
        OnPropertyChanged(nameof(VoiceFileHint));
    }

    // Every row the filter shows.
    [RelayCommand]
    private void TickVoice(string on)
    {
        foreach (VoiceCommandRow row in VoiceRows.ToList())
            row.IsChosen = on == "all";
    }

    [RelayCommand]
    private async Task SaveVoiceAsync()
    {
        List<VoiceCommandRow> changed = allVoiceRows.Where(r => r.IsChanged).ToList();
        if (changed.Count == 0 || SelectedVoiceGame == null)
            return;
        string file = Path.Combine(Path.GetTempPath(), "joypro-voice-" + Guid.NewGuid().ToString("N") + ".json");
        string status, notes;
        try
        {
            await File.WriteAllTextAsync(file, JsonSerializer.Serialize(changed.Select(r => new
            {
                r.Relation,
                Phrase = r.IsChosen ? r.Phrase.Trim() : string.Empty,
                KeysText = r.IsChosen && r.AddsKey ? r.Keys.Trim() : string.Empty,
                Remove = !r.IsChosen
            })));
            EngineCommandResult? result = await RunEngineAsync([.. new[] { "voice", "add", "--from", file, "--add-keys" }, .. VoiceScope()], includeProfile: true, mutatesProfile: true, busyLabel: N("Saving the voice commands..."), forceText: false);
            if (result == null)
                return;
            if (result.ExitCode != 0 || !TryVoiceJson(result, out JsonDocument? doc))
            {
                VoiceStatus = T("Not saved: {0}", EngineText.Tr(FirstLine(result.StandardError)));
                return;
            }
            using (doc)
            {
                int saved = ReadJsonInt(doc!.RootElement, "Changed");
                status = Plural("{0} voice command saved.", "{0} voice commands saved.", saved, saved);
                notes = string.Join(Environment.NewLine, ReadStringArray(doc.RootElement, "Failed").Select(f => T("Not saved: {0}", EngineText.Tr(f)))
                    .Concat(ReadStringArray(doc.RootElement, "Notes").Select(EngineText.Tr)).Distinct());
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            VoiceStatus = T("Not saved: {0}", ex.Message);
            return;
        }
        finally
        {
            DeleteVoiceTemp(file);
        }
        // (new keyboard binds)
        await RefreshBindsAndModifiersAfterChangeAsync();
        await LoadVoiceRowsAsync();
        VoiceStatus = StatusText = status;
        if (notes.Length > 0)
            VoiceNotes = VoiceNotes.Length == 0 ? notes : string.Join(Environment.NewLine, notes.Split(Environment.NewLine).Concat(VoiceNotes.Split(Environment.NewLine)).Distinct());
    }

    private static void DeleteVoiceTemp(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    // ---- a button that starts the command too ----

    // The next button pressed on a device; null when none was.
    private async Task<JoystickCaptureService.CaptureResult?> RecordVoiceButtonAsync(Action<string> say, bool keys = false)
    {
        if (IsRecordingVoice)
        {
            voiceRecordCts?.Cancel();
            return null;
        }
        if (IsRecordingInput || IsRecordingReserve)
        {
            say(T("Input recording is already running."));
            return null;
        }
        voiceRecordCts = new CancellationTokenSource();
        IsRecordingVoice = true;
        if (keys)
            BeginKeyRecording(axisMode: false, keys: true, mouse: false);
        try
        {
            say(keys ? T("Press the key, with Ctrl, Shift or Alt if you like...") : T("Press the button on your device..."));
            JoystickCaptureService.CaptureResult? capture = await joystickCaptureService.CaptureNextAsync(new JoystickCaptureService.CaptureOptions
            {
                AxisMode = false,
                IncludeKeyboard = keys, OnlyKeys = keys, KeysByPlace = true, KeyCombinations = true, KeysCount = RecordedKeysCount,
                TimeoutMs = ParseOrDefault(RecordTimeoutMs, 6000, 500, 120000),
                WarmupMs = ParseOrDefault(RecordWarmupMs, 300, 0, 5000),
                RecordReleaseOfHeldButtons = RecordReleaseOfHeldButtons
            }, voiceRecordCts.Token);
            say(capture == null ? keys ? T("No key was pressed.") : T("No button was pressed.") : string.Empty);
            return capture;
        }
        catch (OperationCanceledException)
        {
            say(string.Empty);
            return null;
        }
        finally
        {
            IsRecordingVoice = false;
            if (keys)
                EndKeyRecording();
            voiceRecordCts?.Dispose();
            voiceRecordCts = null;
        }
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task SetVoiceButtonAsync(VoiceCommandRow? row)
    {
        if (row is not { IsSaved: true })
            return;
        if (await RecordVoiceButtonAsync(text => VoiceStatus = text) is { } capture)
            await ChangeVoiceButtonAsync(row, ["--button", capture.Device + "\u00a7" + capture.Input]);
    }

    // The key by pressing it: the recorder of the Binds page, keys only.
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task RecordVoiceKeyAsync(VoiceCommandRow? row)
    {
        if (row == null)
            return;
        if (await RecordVoiceButtonAsync(text => VoiceStatus = text, keys: true) is not { } capture)
            return;
        row.Keys = VoiceKeyText(capture.Modifiers.Append(capture.Input));
        VoiceStatus = T("Key of \"{0}\": {1}. Save to keep it.", row.Relation, row.Keys);
    }

    // As the engine writes and reads it: "Right Ctrl + G", with what the user's keyboard has on the key.
    internal static string VoiceKeyText(IEnumerable<string> keys)
    {
        KeyLabels labels = KeyboardBoards.Labels(KeyboardBoards.Automatic);
        return string.Join(" + ", keys.Select(k => KeyboardBoards.InWords(KeyboardKeyNames.ToDirectInput(k), labels)));
    }

    [RelayCommand]
    private async Task ClearVoiceButtonAsync(VoiceCommandRow? row)
    {
        if (row is not { IsSaved: true })
            return;
        if (await ConfirmDeleteAsync(T("Remove the button of \"{0}\"?", row.Relation), T("The spoken command stays. The button is free for your binds again."), "Remove"))
            await ChangeVoiceButtonAsync(row, ["--no-button"]);
    }

    private async Task ChangeVoiceButtonAsync(VoiceCommandRow row, string[] option)
    {
        if (CanSaveVoice)
        {
            VoiceStatus = T("Save your changes first.");
            return;
        }
        EngineCommandResult? result = await RunEngineAsync([.. new[] { "voice", "set", row.Relation }, .. VoiceScope(), .. option], includeProfile: true, mutatesProfile: true, busyLabel: N("Saving the voice commands..."), forceText: false);
        if (result == null)
            return;
        if (result.ExitCode != 0)
        {
            VoiceStatus = T("Not saved: {0}", EngineText.Tr(FirstLine(result.StandardError)));
            return;
        }
        string notes = string.Empty;
        if (TryVoiceJson(result, out JsonDocument? doc))
        {
            using (doc)
                notes = string.Join(Environment.NewLine, ReadStringArray(doc!.RootElement, "Notes").Select(EngineText.Tr));
        }
        ReloadReservedInputs();
        RefreshVoiceMoveChoices();
        await LoadVoiceRowsAsync();
        VoiceStatus = StatusText = T("Saved. Make a new file for VoiceAttack below.");
        if (notes.Length > 0)
            VoiceNotes = notes;
    }

    // ---- the file ----

    private List<string> VoiceJoystickArgs() => VoiceJoysticks.Where(j => j.Number != null)
        .SelectMany(j => new[] { "--joystick", j.Number!.Value.ToString(CultureInfo.InvariantCulture) + "=" + j.Device }).ToList();

    [RelayCommand]
    private async Task MakeVoiceFileAsync()
    {
        if (!CanMakeVoiceFile || SelectedVoiceGame == null)
            return;
        EngineCommandResult? result = await RunEngineAsync([.. new[] { "voice", "export" }, .. VoiceScope(), .. VoiceJoystickArgs()], includeProfile: true, mutatesProfile: true, busyLabel: N("Making the file for VoiceAttack..."), forceText: false);
        if (result == null)
            return;
        if (result.ExitCode != 0 || !TryVoiceJson(result, out JsonDocument? doc))
        {
            VoiceFileText = T("The file was not made: {0}", EngineText.Tr(FirstLine(result.StandardError)));
            return;
        }
        List<string> steps;
        string made, notes;
        using (doc)
        {
            JsonElement root = doc!.RootElement;
            voiceMadeFile = VoiceFilesOf(root).FirstOrDefault() ?? string.Empty;
            made = T("The file is ready: {0}", voiceMadeFile);
            steps = ReadStringArray(root, "NextSteps").Select(EngineText.Tr).ToList();
            notes = string.Join(Environment.NewLine, ReadStringArray(root, "LeftOut").Select(t => T("Left out: {0}", EngineText.Tr(t))).Concat(ReadStringArray(root, "Notes").Select(EngineText.Tr)));
        }
        await LoadVoiceRowsAsync();
        VoiceFileText = made;
        SetVoiceSteps(steps);
        VoiceNotes = notes;
    }

    private static List<string> VoiceFilesOf(JsonElement root) =>
        root.TryGetProperty("Files", out JsonElement files) && files.ValueKind == JsonValueKind.Array ? files.EnumerateArray().Select(f => ReadJsonString(f, "File")).ToList() : [];

    private void SetVoiceSteps(IEnumerable<string> steps)
    {
        VoiceSteps.Clear();
        int number = 1;
        foreach (string step in steps)
            VoiceSteps.Add(number++.ToString(CultureInfo.CurrentCulture) + ". " + step);
    }

    [RelayCommand]
    private void ShowVoiceFile(string which)
    {
        string file = which == "moved" ? voiceMovedFile : voiceMadeFile;
        if (File.Exists(file))
            ExternalProcess.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = "/select,\"" + file + "\"", UseShellExecute = true });
    }

    // ---- reading back ----

    [RelayCommand]
    private Task ReadVoiceBackAsync() => ReadVoiceBackFromAsync(string.Empty);

    internal async Task ReadVoiceBackFromAsync(string file)
    {
        voiceReadFile = file;
        await RunVoiceReadAsync([]);
    }

    private async Task RunVoiceReadAsync(List<string> take)
    {
        if (SelectedVoiceGame == null)
            return;
        List<string> args = ["voice", "read", .. VoiceScope(), .. VoiceJoystickArgs(), .. take];
        if (voiceReadFile.Length > 0)
            args.AddRange(["--file", voiceReadFile]);
        EngineCommandResult? result = await RunEngineAsync(args, includeProfile: true, mutatesProfile: take.Count > 0, busyLabel: N("Reading VoiceAttack's commands..."), forceText: false);
        if (result == null)
            return;
        if (!TryVoiceJson(result, out JsonDocument? doc))
        {
            VoiceReadStatus = T("Not taken over: {0}", EngineText.Tr(FirstLine(result.StandardError)));
            return;
        }
        int taken;
        string status;
        List<VoiceChangeRow> rows = [];
        using (doc)
        {
            JsonElement root = doc!.RootElement;
            string error = ReadJsonString(root, "Error");
            taken = ReadStringArray(root, "Taken").Count;
            if (root.TryGetProperty("Changes", out JsonElement items) && items.ValueKind == JsonValueKind.Array)
                rows.AddRange(items.EnumerateArray().Select(VoiceChangeOf));
            List<string> lines = [];
            if (error.Length > 0)
                lines.Add(EngineText.Tr(error));
            else if (taken > 0)
                lines.Add(Plural("{0} change taken over.", "{0} changes taken over.", taken, taken));
            else if (rows.Count == 0)
                lines.Add(ReadJsonInt(root, "OwnCommands") == 0 ? T("JoyPro found none of its voice commands in VoiceAttack.") : T("VoiceAttack and JoyPro have the same voice commands."));
            lines.AddRange(ReadStringArray(root, "Warnings").Select(EngineText.Tr));
            status = string.Join(Environment.NewLine, lines);
        }
        if (taken > 0)
        {
            await RefreshBindsAndModifiersAfterChangeAsync();
            ReloadReservedInputs();
            await LoadVoiceRowsAsync();
        }
        ClearVoiceChanges();
        foreach (VoiceChangeRow row in rows)
        {
            row.PropertyChanged += VoiceChangeChanged;
            VoiceChanges.Add(row);
        }
        VoiceReadStatus = status;
        NotifyVoiceChanges();
    }

    private VoiceChangeRow VoiceChangeOf(JsonElement item)
    {
        string what = ReadJsonString(item, "What"), here = ReadJsonString(item, "InJoyPro"), there = ReadJsonString(item, "InVoiceAttack"), relation = ReadJsonString(item, "Relation"), where = ReadJsonString(item, "Where"), note = ReadJsonString(item, "Note");
        bool take = ReadJsonBool(item, "CanTake"), isNew = what == "new";
        // The relations without a voice command (and the one the engine found).
        List<string> relations = isNew ? allVoiceRows.Where(r => !r.IsSaved || r.Relation == relation).Select(r => r.Relation).ToList() : [];
        return new VoiceChangeRow
        {
            Key = ReadJsonString(item, "Key"),
            Title = isNew ? ReadJsonString(item, "Phrase") : relation,
            WhatText = what switch
            {
                "phrase" => T("Phrase: \"{0}\" here, \"{1}\" in VoiceAttack", here, there),
                "key" => T("Key: {0} here, {1} in VoiceAttack", EngineText.Tr(here), EngineText.Tr(there)),
                "hold" => T("Key held: {0} here, {1} in VoiceAttack", here, there),
                "button" => T("Button: {0} here, {1} in VoiceAttack", EngineText.Tr(here), EngineText.Tr(there)),
                "steps" => T("You changed what the command does in VoiceAttack."),
                "deleted" => T("Not in VoiceAttack: \"{0}\"", here),
                _ => T("Your own command in VoiceAttack: {0}", there)
            },
            Note = EngineText.Tr(note),
            CanTake = take,
            IsNew = isNew,
            Relations = relations,
            Relation = isNew && take ? relation : null,
            // (only what leaves no question is ticked already)
            IsChosen = take && !isNew && where == "there" && note.Length == 0
        };
    }

    private void VoiceChangeChanged(object? sender, PropertyChangedEventArgs e) => NotifyVoiceChanges();

    private void ClearVoiceChanges()
    {
        foreach (VoiceChangeRow row in VoiceChanges)
            row.PropertyChanged -= VoiceChangeChanged;
        VoiceChanges.Clear();
        NotifyVoiceChanges();
    }

    private void NotifyVoiceChanges()
    {
        OnPropertyChanged(nameof(HasVoiceChanges));
        OnPropertyChanged(nameof(CanTakeVoiceChanges));
        OnPropertyChanged(nameof(VoiceTakeText));
    }

    [RelayCommand]
    private async Task TakeVoiceChangesAsync()
    {
        List<string> take = VoiceChanges.Where(c => c.WillTake).SelectMany(c => new[] { "--take", c.IsNew ? c.Key + "=" + c.Relation : c.Key }).ToList();
        if (take.Count > 0)
            await RunVoiceReadAsync(take);
    }

    // ---- another button for whatever VoiceAttack starts with one ----

    private string voiceMovedFile = string.Empty;

    // The buttons reserved for VoiceAttack (docs/reserved-inputs.md).
    public ObservableCollection<ReservedInputRow> VoiceMoveChoices { get; } = [];

    [ObservableProperty]
    private ReservedInputRow? voiceMoveFrom;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasVoiceMoveStatus))]
    private string voiceMoveStatus = string.Empty;

    [ObservableProperty]
    private bool hasVoiceMovedFile;

    public bool HasVoiceMoveStatus => VoiceMoveStatus.Length > 0;

    // Asked for only after the engine did not know the number of a device.
    [ObservableProperty]
    private bool voiceMoveNeedsNumbers;

    public bool HasVoiceMoveChoices => VoiceMoveChoices.Count > 0;

    private void RefreshVoiceMoveChoices()
    {
        ReservedInput? picked = VoiceMoveFrom?.Item;
        VoiceMoveChoices.Clear();
        foreach (ReservedInputRow row in ReservedInputRows.Where(r => string.Equals(r.Item.Program, "VoiceAttack", StringComparison.OrdinalIgnoreCase)))
            VoiceMoveChoices.Add(row);
        VoiceMoveFrom = VoiceMoveChoices.FirstOrDefault(r => r.Item == picked);
        OnPropertyChanged(nameof(HasVoiceMoveChoices));
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task MoveVoiceButtonAsync()
    {
        if (VoiceMoveFrom is not { } from)
        {
            VoiceMoveStatus = T("Pick the old button first.");
            return;
        }
        HasVoiceMovedFile = VoiceMoveNeedsNumbers = false;
        if (await RecordVoiceButtonAsync(text => VoiceMoveStatus = text) is not { } to)
            return;
        List<string> args = ["voice", "move-button", "--from", from.Item.Device + "\u00a7" + from.Item.Input, "--to", to.Device + "\u00a7" + to.Input, .. VoiceJoystickArgs()];
        EngineCommandResult? result = await RunEngineAsync(args, includeProfile: true, mutatesProfile: true, busyLabel: N("Making the file for VoiceAttack..."), forceText: false);
        if (result == null)
            return;
        if (result.ExitCode != 0 && result.StandardError.Contains("which joystick number", StringComparison.Ordinal))
        {
            foreach (string device in new[] { from.Item.Device, to.Device })
            {
                if (!VoiceJoysticks.Any(j => SameDevice(j.Device, device)))
                    VoiceJoysticks.Add(new VoiceJoystickRow { Device = device, Name = DeviceLabelForStatus(device) });
            }
            OnPropertyChanged(nameof(HasVoiceJoysticks));
            VoiceMoveNeedsNumbers = true;
            VoiceMoveStatus = T("Choose the number each device has in VoiceAttack, then press the new button again.");
            return;
        }
        if (result.ExitCode != 0 || !TryVoiceJson(result, out JsonDocument? doc))
        {
            VoiceMoveStatus = T("The file was not made: {0}", EngineText.Tr(FirstLine(result.StandardError)));
            return;
        }
        string status;
        using (doc)
        {
            JsonElement root = doc!.RootElement;
            List<string> files = VoiceFilesOf(root);
            voiceMovedFile = files.FirstOrDefault() ?? string.Empty;
            status = string.Join(Environment.NewLine, files.Select(f => T("The file is ready: {0}", f)).Append(T("Commands in it: {0}", string.Join(", ", ReadStringArray(root, "Phrases"))))
                .Concat(ReadStringArray(root, "Notes").Select(EngineText.Tr)).Concat(ReadStringArray(root, "NextSteps").Select(EngineText.Tr)));
        }
        ReloadReservedInputs();
        RefreshVoiceMoveChoices();
        await LoadVoiceRowsAsync();
        HasVoiceMovedFile = true;
        VoiceMoveStatus = status;
    }

    private static bool TryVoiceJson(EngineCommandResult result, out JsonDocument? doc)
    {
        doc = null;
        try
        {
            doc = JsonDocument.Parse(ExtractJsonPayload(result.StandardOutput));
            return doc.RootElement.ValueKind == JsonValueKind.Object;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
