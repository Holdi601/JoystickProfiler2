using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using JoyPro.Gui.ViewModels;
using Xunit;

namespace JoyPro.Gui.Tests;

// Record with keys and mouse buttons, and the games' own keys on the Export page (docs/keyboard-and-mouse.md).
public sealed class KeyRecordingTests
{
    private static string? Key(ushort make, ushort flags) => KeyPlaces.Keyboard(make, flags).Select(e => (e.Down ? "+" : "-") + e.Input).SingleOrDefault();

    [Theory]
    [InlineData(0x15, 0, "+Y")]                 // the key a German keyboard prints Z on
    [InlineData(0x15, 1, "-Y")]
    [InlineData(0x02, 0, "+D1")]
    [InlineData(0x56, 0, "+Oem102")]
    [InlineData(0x1C, 0, "+Return")]
    [InlineData(0x1C, 2, "+NumberPadEnter")]
    [InlineData(0x4F, 0, "+NumberPad1")]        // also with Num Lock off
    [InlineData(0x4F, 2, "+End")]
    [InlineData(0x1D, 2, "+RightControl")]
    [InlineData(0x38, 2, "+RightAlt")]
    [InlineData(0x1D, 4, "+Pause")]
    [InlineData(0x45, 0, "+NumberLock")]
    [InlineData(0x2A, 2, null)]                 // the Shift Windows adds around the arrow keys
    [InlineData(0x36, 2, null)]
    [InlineData(0x36, 0, "+RightShift")]
    [InlineData(0, 0, null)]
    public void Keyboard_NamesTheKeyByItsPlace(int make, int flags, string? expected) => Assert.Equal(expected, Key((ushort)make, (ushort)flags));

    [Theory]
    [InlineData(0x0001, 0, "+MOUSE_BTN1")]
    [InlineData(0x0002, 0, "-MOUSE_BTN1")]
    [InlineData(0x0004, 0, "+MOUSE_BTN2")]
    [InlineData(0x0010, 0, "+MOUSE_BTN3")]
    [InlineData(0x0040, 1, "+MOUSE_BTN4")]
    [InlineData(0x0080, 1, "-MOUSE_BTN4")]
    [InlineData(0x0100, 2, "+MOUSE_BTN5")]
    [InlineData(0x0400, 120, "+MOUSE_WHEEL_UP")]
    [InlineData(0x0400, -120, "+MOUSE_WHEEL_DOWN")]
    [InlineData(0, 0, null)]
    public void Mouse_NamesButtonsAndWheel(int flags, int data, string? expected) =>
        Assert.Equal(expected, KeyPlaces.MouseButtons((ushort)flags, (short)data).Select(e => (e.Down ? "+" : "-") + e.Input).SingleOrDefault());

    private static string? Press(KeyPressTracker tracker, string input, bool down = true, bool armed = true) =>
        tracker.Feed(new KeyMouseEvent(input, down), armed) is { } p ? p.Device + ":" + string.Join("+", p.Modifiers.Append(p.Input)) : null;

    [Fact]
    public void Tracker_HeldModifiersBelongToTheKey_AloneTheyCountWhenLetGo()
    {
        KeyPressTracker tracker = new(true, null, null);
        Assert.Null(Press(tracker, "LeftControl"));
        Assert.Null(Press(tracker, "LeftControl"));   // Windows repeats it
        Assert.Null(Press(tracker, "LeftShift"));
        Assert.Equal("Keyboard:LeftControl+LeftShift+G", Press(tracker, "G"));

        tracker = new(true, null, null);
        Assert.Null(Press(tracker, "RightAlt"));
        Assert.Equal("Keyboard:RightAlt", Press(tracker, "RightAlt", down: false));

        tracker = new(true, null, null);
        Assert.Null(Press(tracker, "LeftAlt"));
        Assert.Equal("Mouse:LeftAlt+MOUSE_WHEEL_UP", Press(tracker, "MOUSE_WHEEL_UP"));

        // A modifier to record as such counts at once.
        Assert.Equal("Keyboard:LeftShift", Press(new KeyPressTracker(false, null, null), "LeftShift"));
    }

    [Fact]
    public void Tracker_KeysFromBeforeAndOnesThatDoNotCount_AreNoPress()
    {
        KeyPressTracker tracker = new(true, null, null);
        Assert.Null(Press(tracker, "Space", armed: false));   // the key that pressed Record, still down
        Assert.Null(Press(tracker, "Space"));
        Assert.Null(Press(tracker, "Space", down: false));
        Assert.Equal("Keyboard:Space", Press(tracker, "Space"));

        bool typing = true;
        tracker = new(true, () => !typing, button => button != "MOUSE_BTN1");
        Assert.Null(Press(tracker, "A"));
        Assert.Null(Press(tracker, "MOUSE_BTN1"));
        Assert.Equal("Mouse:MOUSE_BTN4", Press(tracker, "MOUSE_BTN4"));
        typing = false;
        Assert.Null(Press(tracker, "A"));                    // still the same press
        Press(tracker, "A", down: false);
        Assert.Equal("Keyboard:A", Press(tracker, "A"));
    }

    [Fact]
    public void Tracker_AltGrIsTheRightAltKey_WithoutTheCtrlOfTheLayout()
    {
        string? Record(params (string Key, bool Down, int Time)[] events)
        {
            KeyPressTracker tracker = new(true, null, null);
            AltGrFilter altGr = new();
            foreach ((string key, bool down, int time) in events)
            {
                KeyMouseEvent e = new(key, down);
                if (altGr.TakesBackCtrl(e, time))
                    Assert.Null(tracker.Feed(new KeyMouseEvent("LeftControl", false) { TakesBack = true }, true));
                if (tracker.Feed(e, true) is { } press)
                    return string.Join("+", press.Modifiers.Append(press.Input));
            }
            return null;
        }
        Assert.Equal("RightAlt+Q", Record(("LeftControl", true, 500), ("RightAlt", true, 500), ("Q", true, 700)));
        Assert.Equal("RightAlt", Record(("LeftControl", true, 500), ("RightAlt", true, 500), ("LeftControl", false, 900), ("RightAlt", false, 900)));
        // Both held on purpose.
        Assert.Equal("LeftControl+RightAlt+Q", Record(("LeftControl", true, 500), ("RightAlt", true, 590), ("Q", true, 700)));
    }

    [Fact]
    public void Tracker_AKeyHeldWhileTheFocusLeaves_IsNoPress()
    {
        bool front = true;
        KeyPressTracker tracker = new(true, () => front, _ => front);
        Assert.Null(Press(tracker, "LeftAlt"));               // Alt+Tab
        front = false;
        Assert.Null(Press(tracker, "Tab"));
        Assert.Null(Press(tracker, "MOUSE_BTN4"));
        Assert.Null(Press(tracker, "Tab", down: false));
        Assert.Null(Press(tracker, "LeftAlt", down: false));
        front = true;
        Assert.Equal("Keyboard:G", Press(tracker, "G"));      // Alt is no longer held

        // Let go outside: the modifier alone does not count either.
        tracker = new(true, () => front, null);
        Assert.Null(Press(tracker, "RightShift"));
        front = false;
        Assert.Null(Press(tracker, "RightShift", down: false));
    }

    [Theory]
    [InlineData("MOUSE_BTN1", true)]
    [InlineData("MOUSE_BTN2", true)]
    [InlineData("MOUSE_WHEEL_UP", true)]
    [InlineData("MOUSE_WHEEL_DOWN", true)]
    [InlineData("MOUSE_BTN3", false)]
    [InlineData("MOUSE_BTN4", false)]
    [InlineData("MOUSE_BTN5", false)]
    public Task Record_ClicksAndTheWheelCountOnTheFieldOnly_SideButtonsAnywhereInJoyPro(string button, bool onlyOnTheField) => UiThread.RunAsync(async () =>
    {
        (MainWindowViewModel vm, _) = await FollowInputTests.CreateBindsPageAsync();
        vm.IsMainWindowActive = true;
        vm.IsPointerOnRecordPad = false;
        Assert.Equal(!onlyOnTheField, vm.RecordedMouseCounts(button));
        vm.IsPointerOnRecordPad = true;
        Assert.True(vm.RecordedMouseCounts(button));
        vm.IsPointerOnRecordPad = false;
        vm.IsMainWindowActive = false;                        // another window in front
        Assert.False(vm.RecordedMouseCounts(button));
        Assert.False(vm.RecordedKeysCount());
    });

    [Fact]
    public async Task Capture_ReturnsTheKeyInTheProfilesNamesWithItsModifiers()
    {
        if (!OperatingSystem.IsWindows())
            return;
        FakeSource source = new([new("LeftControl", true), new("NumberPad1", true)]);
        JoystickCaptureService service = new() { OpenKeyMouseSource = _ => source };
        JoystickCaptureService.CaptureResult? result = await service.CaptureNextAsync(new JoystickCaptureService.CaptureOptions
        {
            IncludeKeyboard = true, KeysByPlace = true, IncludeMouse = true, KeyCombinations = true, WarmupMs = 0, TimeoutMs = 3000
        }, CancellationToken.None);
        Assert.Equal("Keyboard", result?.Device);
        Assert.Equal("Num1", result?.Input);
        Assert.Equal(["LCtrl"], result!.Modifiers);
        Assert.True(source.Disposed);

        // Without the switch the keys are not even opened.
        bool opened = false;
        service = new() { OpenKeyMouseSource = _ => { opened = true; return null; } };
        await service.CaptureNextAsync(new JoystickCaptureService.CaptureOptions { KeysByPlace = true, IncludeMouse = true, WarmupMs = 0, TimeoutMs = 100 }, CancellationToken.None);
        Assert.False(opened);
    }

    [Fact]
    public void Label_IsTheCharacterOfTheLayoutInUse()
    {
        if (!OperatingSystem.IsWindows())
            return;
        // A key that prints its own name needs no second label; keys without a character have none.
        Assert.Equal(string.Empty, KeyPlaces.LabelOf("F5"));
        Assert.Equal(string.Empty, KeyPlaces.LabelOf("LeftControl"));
        Assert.Equal(string.Empty, KeyPlaces.LabelOf("NumberPad1"));
        // Y and Z swap together (QWERTZ) or not at all.
        string y = KeyPlaces.LabelOf("Y"), z = KeyPlaces.LabelOf("Z");
        Assert.Equal(y == "Z", z == "Y");
    }

    [Fact]
    public Task Record_KeysAreOffUntilTicked_AndTheOptionsFollowTheSwitch() => UiThread.RunAsync(async () =>
    {
        (MainWindowViewModel vm, FollowInputTests.FollowCapture capture) = await FollowInputTests.CreateBindsPageAsync();
        vm.SelectedBind = vm.Binds.Single(b => b.RelationName == "Fire");
        await vm.RecordNextInputCommand.ExecuteAsync(null);
        Assert.False(capture.LastOptions!.IncludeKeyboard);
        Assert.False(capture.LastOptions.IncludeMouse);

        vm.RecordKeysAndMouse = true;
        await vm.RecordNextInputCommand.ExecuteAsync(null);
        Assert.True(capture.LastOptions.IncludeKeyboard && capture.LastOptions.IncludeMouse && capture.LastOptions.KeysByPlace && capture.LastOptions.KeyCombinations);
        Assert.False(vm.IsRecordingKeys);
        Assert.False(vm.IsRecordingMouse);

        vm.IsMainWindowActive = true;
        vm.IsTextInputFocused = false;
        Assert.True(capture.LastOptions.KeysCount!());
        vm.IsTextInputFocused = true;
        Assert.False(capture.LastOptions.KeysCount!());
        Assert.False(capture.LastOptions.MouseCounts!("MOUSE_BTN1"));   // a click on Cancel
        Assert.True(capture.LastOptions.MouseCounts!("MOUSE_BTN4"));
        vm.IsPointerOnRecordPad = true;
        Assert.True(capture.LastOptions.MouseCounts!("MOUSE_BTN1"));
    });

    // What a recording got goes to the engine: the key or mouse button with the keys held then; a relation held with a
    // stick button keeps none of the old input's keys. The same for one more input.
    [Theory]
    [InlineData("Keyboard", "G", "LCtrl")]
    [InlineData("Keyboard", "Num1", "")]
    [InlineData("Mouse", "MOUSE_BTN4", "")]
    [InlineData("Mouse", "MOUSE_WHEEL_UP", "LShift")]
    public Task Record_BindsTheKeyWithTheKeysHeld_AlsoAsOneMoreInput(string device, string input, string held) => UiThread.RunAsync(async () =>
    {
        List<string> calls = [];
        (MainWindowViewModel vm, FollowInputTests.FollowCapture capture) = await FollowInputTests.CreateBindsPageAsync(calls);
        vm.SelectedBind = vm.Binds.Single(b => b.RelationName == "Fire");
        vm.RecordKeysAndMouse = true;
        capture.Next = new JoystickCaptureService.CaptureResult { Device = device, Input = input, Modifiers = held.Length > 0 ? [held] : [] };

        calls.Clear();
        await vm.RecordNextInputCommand.ExecuteAsync(null);
        string set = Assert.Single(calls, c => c.Contains("binds set Fire"));
        Assert.Contains("--device " + device, set);
        Assert.Contains("--input " + input, set);
        Assert.Equal(held.Length > 0, set.Contains("--modifier " + held + "\u00a7Keyboard\u00a7"));
        Assert.Equal(held.Length == 0, set.Contains("--clear-modifiers"));

        calls.Clear();
        vm.SelectedBind = vm.Binds.Single(b => b.RelationName == "Fire");
        await vm.RecordExtraInputCommand.ExecuteAsync(null);
        string extra = Assert.Single(calls, c => c.Contains("binds extra add Fire"));
        Assert.Contains("--device " + device + " --input " + input + " --copy-modifiers false", extra);
        Assert.Equal(held.Length > 0, extra.Contains("--modifier " + held));
    });

    [Fact]
    public void Settings_TheRecordSwitchAndTheExportSwitchSurviveARestart()
    {
        string folder = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "keys-" + Guid.NewGuid().ToString("N"));
        string? previous = Environment.GetEnvironmentVariable("JOYPRO_DATA_DIR");
        Environment.SetEnvironmentVariable("JOYPRO_DATA_DIR", folder);
        try
        {
            FollowInputTests.FollowCapture capture = new();
            MainWindowViewModel first = new(new KeysEngine(), capture, loadPersistedUiSettings: true);
            Assert.False(first.RecordKeysAndMouse);
            Assert.False(first.WritesKeys("X4"));
            Assert.False(first.WritesKeys("StarCitizen"));
            Assert.False(first.WritesKeys("DCS"));
            Assert.True(first.WritesKeys("IL2Game"));   // as ever
            first.RecordKeysAndMouse = true;
            first.SetWritesKeys("X4", true);
            first.SetWritesKeys("IL2Game", false);
            first.SetWritesKeys("DCS", true);

            MainWindowViewModel second = new(new KeysEngine(), capture, loadPersistedUiSettings: true);
            Assert.True(second.RecordKeysAndMouse);
            Assert.True(second.WritesKeys("x4"));
            Assert.False(second.WritesKeys("IL2Game"));
            Assert.True(second.WritesKeys("DCS"));
            Assert.False(second.ExportKeepKeyboardDefaults);
        }
        finally
        {
            Environment.SetEnvironmentVariable("JOYPRO_DATA_DIR", previous);
            try
            {
                Directory.Delete(folder, true);
            }
            catch (IOException)
            {
            }
        }
    }

    [Fact]
    public void ExportTile_AsksForKeysOnlyWhereTheGameTakesThem()
    {
        ExportGameItem takes = new("X4", "X4", "registry", 3, 2, true, false) { KeyBinds = 1, WritesKeys = true };
        ExportGameItem none = new("AceCombat7", "Ace Combat 7", "registry", 3, 2, true, false) { KeyBinds = 1, WritesKeys = true, TakesKeys = false };
        Assert.True(takes.CanWriteKeys && takes.KeysNote.Length == 0);
        Assert.False(none.CanWriteKeys);
        Assert.NotEmpty(none.KeysNote);
    }

    [Fact]
    public void WriteKeys_StartFromTheImportBoxesOnce()
    {
        ExportSettings settings = new();
        settings.Import.RegistryKeyboard["EliteDangerous"] = true;
        settings.Import.StarCitizenKeyboard = true;
        MainWindowViewModel.SeedWriteKeys(settings);
        Assert.True(settings.WriteKeys["elitedangerous"]);
        Assert.True(settings.WriteKeys["StarCitizen"]);

        // From then on the import's box no longer decides about the export.
        settings.Import.RegistryKeyboard["X4"] = true;
        MainWindowViewModel.SeedWriteKeys(settings);
        Assert.False(settings.WriteKeys.ContainsKey("X4"));
    }

    [Fact]
    public Task ExportPage_ListsTheGamesKeys_AndSavesTheChoice() => UiThread.RunAsync(async () =>
    {
        KeysEngine engine = new();
        MainWindowViewModel vm = new(engine, new FollowInputTests.FollowCapture(), loadPersistedUiSettings: false)
        {
            EnginePath = typeof(MainWindowViewModel).Assembly.Location,
            ProfilePath = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "keys.pr0file")
        };
        await vm.RefreshExportGamesCommand.ExecuteAsync(null);
        ExportGameItem x4 = Assert.Single(vm.ExportGames);
        // Off: said on the tile, nothing asked.
        Assert.False(x4.WritesKeys);
        Assert.Contains("2", x4.KeysNote);
        Assert.False(vm.HasGameKeyRows);

        x4.WritesKeys = true;
        Assert.True(vm.WritesKeys("X4"));
        Assert.Equal(string.Empty, x4.KeysNote);
        await vm.RefreshGameKeysCommand.ExecuteAsync(null);
        GameKeyRow row = Assert.Single(vm.GameKeyRows);   // two aircraft, one question; the ignored one is only counted
        Assert.Equal(1, vm.IgnoredGameKeyCount);
        Assert.Equal(["k1", "k2"], row.Keys);
        Assert.StartsWith("LCtrl + Num1", row.InputText);
        Assert.Contains("Boost", row.Sentence);
        Assert.Equal(["keep", "replace", "move"], row.Choices.Select(c => c.Id));
        Assert.Null(row.SelectedChoice);

        engine.Calls.Clear();
        row.SelectedChoice = row.Choices[2];
        Assert.True(row.IsMoving);
        Assert.DoesNotContain(engine.Calls, c => c.Contains("keys choose"));   // waits for the new key
        row.MoveTo = "LAlt+G";
        await vm.ChooseGameKeyCommand.ExecuteAsync(row);
        Assert.Contains(engine.Calls, c => c.Contains("keys choose --game X4 --key k1 --key k2 --choice move --to LAlt+G"));

        vm.ShowIgnoredGameKeys = true;
        Assert.Equal(2, vm.GameKeyRows.Count);
        await vm.IgnoreGameKeyCommand.ExecuteAsync(vm.GameKeyRows.Single(r => r.IsIgnored));
        Assert.Contains(engine.Calls, c => c.Contains("keys show --game X4 --key k3"));
    });

    // PNGs of the record card with the mouse field, the Export page's tile and its list of the games' keys, without a
    // window; only when JOYPRO_KEYS_PREVIEW names an output folder, and then it must run alone (filter RenderKeysPages).
    [Fact]
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public void RenderKeysPages()
    {
        string? outDir = Environment.GetEnvironmentVariable("JOYPRO_KEYS_PREVIEW");
        if (string.IsNullOrWhiteSpace(outDir))
            return;
        Directory.CreateDirectory(outDir);
        AvaloniaRenderThread.Run(() =>
        {
            foreach (string language in new[] { "en", "de" })
            {
                MainWindowViewModel binds = AvaloniaRenderThread.Wait(FollowInputTests.CreateBindsPageAsync()).Vm;
                binds.ApplyLanguageChoice(language);
                binds.SelectedBind = binds.Binds.Single(b => b.RelationName == "Fire");
                binds.RecordKeysAndMouse = true;
                binds.IsRecordingMouse = true;
                Save(binds, Path.Combine(outDir, language + "-record.png"));

                MainWindowViewModel export = new(new KeysEngine(), new FollowInputTests.FollowCapture(), loadPersistedUiSettings: false)
                {
                    EnginePath = typeof(MainWindowViewModel).Assembly.Location,
                    ProfilePath = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "keys.pr0file")
                };
                AvaloniaRenderThread.Wait(GuiParityRenderTests.Done(export.RefreshExportGamesCommand.ExecuteAsync(null)));
                export.CurrentStage = UiStage.Export;
                Save(export, Path.Combine(outDir, language + "-export-off.png"));
                export.ExportGames[0].WritesKeys = true;
                export.ShowIgnoredGameKeys = true;
                AvaloniaRenderThread.Wait(GuiParityRenderTests.Done(export.RefreshGameKeysCommand.ExecuteAsync(null)));
                export.GameKeyRows[0].SelectedChoice = export.GameKeyRows[0].Choices[2];
                Save(export, Path.Combine(outDir, language + "-export-on.png"));
            }
        });
    }

    private static void Save(MainWindowViewModel vm, string file)
    {
        Avalonia.Size size = new(1500, 1500);
        JoyPro.Gui.Views.MainWindow main = new() { DataContext = vm, Width = size.Width, Height = size.Height };
        main.Measure(size);
        main.Arrange(new Avalonia.Rect(size));
        Avalonia.Controls.Control page = (Avalonia.Controls.Control)main.Content!;
        for (int i = 0; i < 2; i++)
        {
            RenderPanels.UnvirtualizeItemsControls(page);
            page.Measure(size);
            page.Arrange(new Avalonia.Rect(size));
            AvaloniaRenderThread.Pump();
        }
        using Avalonia.Media.Imaging.RenderTargetBitmap whole = new(new Avalonia.PixelSize(1500, 1500));
        using (Avalonia.Media.DrawingContext context = whole.CreateDrawingContext())
            context.FillRectangle(new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#202020")), new Avalonia.Rect(size));
        whole.Render(page);
        whole.Save(file);
    }

    private sealed class FakeSource(IEnumerable<KeyMouseEvent> events) : IKeyMouseSource
    {
        private readonly Queue<KeyMouseEvent> queue = new(events);
        public bool Disposed { get; private set; }
        public bool TryRead(out KeyMouseEvent keyEvent) => queue.TryDequeue(out keyEvent);
        public void Dispose() => Disposed = true;
    }

    private sealed class KeysEngine : IEngineCliClient
    {
        public List<string> Calls { get; } = [];

        public Task<EngineCommandResult> RunAsync(string engineExePath, IReadOnlyList<string> arguments, CancellationToken cancellationToken = default)
        {
            string call = string.Join(" ", arguments);
            lock (Calls)
                Calls.Add(call);
            string Conflict(string key, string aircraft, string relation, bool ignored) =>
                "{\"Key\":\"" + key + "\",\"Game\":\"X4\",\"GameName\":\"X4: Foundations\",\"Aircraft\":\"" + aircraft + "\",\"Relation\":\"" + relation + "\",\"Action\":\"Fire\",\"Device\":\"Keyboard\",\"Input\":\"NumberPad1\"," +
                "\"Modifiers\":[\"LeftControl\"],\"Press\":\"KEYBOARD|LeftControl+NumberPad1\",\"GameActionId\":\"boost\",\"GameAction\":\"Boost\",\"IsDefault\":true,\"Answer\":\"\",\"MoveTo\":\"\",\"Effect\":\"keep\"," +
                "\"CanReplace\":true,\"CanMove\":true,\"Problem\":\"\",\"Ignored\":" + (ignored ? "true" : "false") + "}";
            string output = call.Contains("profile games") ? "{\"Games\":[{\"GameId\":\"X4\",\"Name\":\"X4: Foundations\",\"Exporter\":\"registry\",\"Relations\":3,\"Bound\":3,\"KeyBinds\":2,\"Installed\":true}]}"
                : call.Contains("keys ") ? "{\"Conflicts\":[" + Conflict("k1", "A", "Fire", false) + "," + Conflict("k2", "B", "Fire", false) + "," + Conflict("k3", "", "Other", true) + "],\"NotChecked\":[]}"
                : "{}";
            return Task.FromResult(new EngineCommandResult { ExitCode = 0, StandardOutput = output, StandardError = string.Empty });
        }
    }
}
