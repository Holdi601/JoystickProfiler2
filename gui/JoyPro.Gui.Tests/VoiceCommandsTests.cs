using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Styling;
using JoyPro.Gui.Localization;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using JoyPro.Gui.Tests.QualityGate;
using JoyPro.Gui.ViewModels;
using JoyPro.Gui.Views;
using Xunit;

namespace JoyPro.Gui.Tests;

// The Voice commands page (docs/voice-commands.md): pick, save with new keys, make the file, read back, move a button.
// Offscreen pictures (Light and Dark, English and German) when JOYPRO_VOICE_RENDER_OUT names a folder.
[SupportedOSPlatform("windows")]
[Collection("EngineServer")]
public sealed class VoiceCommandsTests
{
    private const string Stick = "VJ Stick {11111111-2222-3333-4444-000000000001}";

    // "voice ..." of the engine with a profile of three actions; everything else is empty.
    private sealed class Engine : IEngineCliClient
    {
        public List<string> Calls { get; } = [];

        public string SentRows { get; private set; } = string.Empty;

        public bool Saved { get; set; }

        public bool KnowsNumber { get; set; }

        public Task<EngineCommandResult> RunAsync(string engineExePath, IReadOnlyList<string> arguments, CancellationToken cancellationToken = default)
        {
            int at = arguments.ToList().IndexOf("voice");
            if (at < 0)
                return Answer(arguments, "{}");
            List<string> args = arguments.Skip(at).TakeWhile(a => a != "--load-corrections").ToList();
            Calls.Add(string.Join("|", args));
            switch (args[1])
            {
                case "list":
                    return Answer(arguments, new { Games = new[] { new { Game = "DCS", Name = "DCS", Planes = new[] { "F-16C_50", "F-4E-45MC" } }, new { Game = "IL2Game", Name = "IL-2 Great Battles", Planes = Array.Empty<string>() } }, Rows = Array.Empty<object>() });
                case "suggest":
                    return Answer(arguments, new { Rows = Rows(), Warnings = Array.Empty<string>() });
                case "add":
                    SentRows = File.ReadAllText(args[args.IndexOf("--from") + 1]);
                    Saved = true;
                    return Answer(arguments, new { Changed = 2, Notes = Array.Empty<string>(), Failed = Array.Empty<string>() });
                case "export":
                    return Answer(arguments, new { Files = new[] { new { File = @"C:\JoyPro\voice\JoyPro F-16C_50 (DCS).vap", Commands = 2 } }, LeftOut = Array.Empty<string>(), Notes = Array.Empty<string>(), NextSteps = new[]
                    {
                        "In VoiceAttack, open your profile (Edit Profile) and click Import Commands at the bottom left. Choose the file.", "Commands in red are there already: leave them ticked to update them. Click Import, then Done."
                    } });
                case "read":
                    bool take = args.Contains("--take");
                    return Answer(arguments, new
                    {
                        Error = string.Empty, OwnCommands = 2, Taken = take ? new[] { "a|phrase" } : [], Warnings = Array.Empty<string>(), Changes = take ? [] : new object[]
                        {
                            new { Key = "a|phrase", Relation = "Gear Handle", Phrase = "gear handle", What = "phrase", InJoyPro = "gear handle", InVoiceAttack = "wheels please", Where = "there", CanTake = true, Note = string.Empty },
                            new { Key = "b|deleted", Relation = "Radio 1", Phrase = "radio", What = "deleted", InJoyPro = "radio", InVoiceAttack = string.Empty, Where = "there", CanTake = true,
                                Note = "The command is not in VoiceAttack: deleted there, or not imported. Taking this over removes it from JoyPro too; the key stays in the profile." },
                            new { Key = "new|c", Relation = string.Empty, Phrase = "lights on", What = "new", InJoyPro = string.Empty, InVoiceAttack = "lights on (L)", Where = "there", CanTake = false,
                                Note = "Your own command. JoyPro does not know which relation it belongs to: choose one to take it over, or leave it." }
                        }
                    });
                case "move-button":
                    return KnowsNumber || args.Contains("--joystick")
                        ? Answer(arguments, new { Files = new[] { new { File = @"C:\JoyPro\voice\My Profile - moved button.vap", Commands = 1 } }, Phrases = new[] { "radio press" }, Notes = Array.Empty<string>(), NextSteps = Array.Empty<string>() })
                        : Task.FromResult(new EngineCommandResult { ExitCode = 1, StandardOutput = string.Empty, StandardError = "JoyPro does not know which joystick number VJ Stick has in VoiceAttack. Name it with --joystick <number>=<device>.", Arguments = arguments.ToArray() });
                default:
                    return Answer(arguments, new { Changed = 1, Notes = Array.Empty<string>() });
            }
        }

        private object[] Rows() =>
        [
            new { Relation = "Gear Handle", Category = "F-16C_50 - Systems", Phrase = "gear handle", KeysText = "Right Ctrl + A", KeySource = Saved ? "profile" : "new", Note = string.Empty, Id = Saved ? "a" : string.Empty, Device = Saved ? Stick : string.Empty,
                Input = Saved ? "JOY_BTN5" : string.Empty, Joystick = 0, OwnInVoiceAttack = false, Pending = Saved },
            new { Relation = "Lights", Category = "F-16C_50 - Systems", Phrase = "lights", KeysText = "L", KeySource = "game", Note = "The same key is also used by: Landing light.", Id = string.Empty, Device = string.Empty, Input = string.Empty, Joystick = 0, OwnInVoiceAttack = false, Pending = false },
            new { Relation = "Radio 1", Category = "F-16C_50 - Radio", Phrase = "radio", KeysText = "K", KeySource = "profile", Note = string.Empty, Id = Saved ? "b" : string.Empty, Device = string.Empty, Input = string.Empty, Joystick = 0, OwnInVoiceAttack = Saved, Pending = false }
        ];

        private static Task<EngineCommandResult> Answer(IReadOnlyList<string> arguments, object payload) =>
            Task.FromResult(new EngineCommandResult { ExitCode = 0, StandardOutput = payload as string ?? JsonSerializer.Serialize(payload), StandardError = string.Empty, Arguments = arguments.ToArray() });
    }

    private sealed class Capture(string device, string input) : IJoystickCaptureService
    {
        public string LastDiagnostics => string.Empty;

        public Task<JoystickCaptureService.CaptureResult?> CaptureNextAsync(JoystickCaptureService.CaptureOptions options, CancellationToken cancellationToken) =>
            Task.FromResult<JoystickCaptureService.CaptureResult?>(options.OnlyKeys
                ? options.IncludeKeyboard && options.KeysByPlace && options.KeyCombinations && !options.IncludeMouse ? new JoystickCaptureService.CaptureResult { Device = "Keyboard", Input = "G", Modifiers = ["RCtrl"] } : null
                : new JoystickCaptureService.CaptureResult { Device = device, Input = input });

        public Task MonitorAsync(Action<JoystickInputEvent> onEvent, Action<JoystickAxisSnapshot>? onAxes, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private static MainWindowViewModel NewViewModel(Engine engine)
    {
        string profile = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "voice-" + Guid.NewGuid().ToString("N"), "My Sticks.pr0file");
        Directory.CreateDirectory(Path.GetDirectoryName(profile)!);
        File.WriteAllText(profile, "{}");
        return new MainWindowViewModel(engine, new Capture(Stick, "JOY_BTN7"), loadPersistedUiSettings: false) { EnginePath = typeof(MainWindowViewModel).Assembly.Location, ProfilePath = profile };
    }

    // The page with two chosen actions ("pick") or the comparison ("changes"), for the website's pictures.
    internal static async Task<MainWindowViewModel> PageForPicturesAsync(string step)
    {
        MainWindowViewModel vm = await OnPageAsync(new Engine { Saved = step != "pick" });
        if (step == "pick")
        {
            vm.VoiceRows[0].IsChosen = vm.VoiceRows[1].IsChosen = true;
            vm.VoiceRows[1].Phrase = "lights; lights on";
        }
        vm.CurrentStage = UiStage.VoiceCommands;
        await LayoutRedesignRenderTests.WaitForAsync(() => !vm.IsBusy);
        if (step == "changes")
            await vm.ReadVoiceBackCommand.ExecuteAsync(null);
        return vm;
    }

    private static async Task<MainWindowViewModel> OnPageAsync(Engine engine)
    {
        MainWindowViewModel vm = NewViewModel(engine);
        await vm.RefreshVoiceAsync();
        vm.SelectedVoicePlane = vm.VoicePlanes.Single(p => p.Plane == "F-16C_50");
        await LayoutRedesignRenderTests.WaitForAsync(() => !vm.IsBusy && vm.VoiceRows.Count == 3 && engine.Calls.Last().Contains("F-16C_50", StringComparison.Ordinal));
        return vm;
    }

    [Fact]
    public async Task Pick_Save_NamesTheNewKeys_AndSendsOnlyWhatChanged()
    {
        Engine engine = new();
        MainWindowViewModel vm = await OnPageAsync(engine);
        Assert.Equal(["DCS", "IL-2 Great Battles"], vm.VoiceGames.Select(g => g.Name));
        Assert.Equal(["", "F-16C_50", "F-4E-45MC"], vm.VoicePlanes.Select(p => p.Plane));
        Assert.False(vm.CanSaveVoice);
        Assert.False(vm.CanMakeVoiceFile);
        VoiceCommandRow gear = vm.VoiceRows.Single(r => r.Relation == "Gear Handle"), radio = vm.VoiceRows.Single(r => r.Relation == "Radio 1");
        gear.Phrase = "wheels";
        Assert.False(vm.CanSaveVoice);
        gear.IsChosen = radio.IsChosen = true;
        Assert.Equal("Save 2 changes", vm.VoiceSaveText);
        // Only the free key is new to the profile; it is named before it is saved.
        Assert.StartsWith("1 action has no key yet.", vm.VoiceSaveHint, StringComparison.Ordinal);
        Assert.Equal("Save your changes first.", vm.VoiceFileHint);
        vm.VoiceSearch = "radio";
        Assert.Equal(["Radio 1"], vm.VoiceRows.Select(r => r.Relation));
        await vm.SaveVoiceCommand.ExecuteAsync(null);
        using JsonDocument sent = JsonDocument.Parse(engine.SentRows);
        Assert.Equal(2, sent.RootElement.GetArrayLength());
        JsonElement row = sent.RootElement.EnumerateArray().Single(r => r.GetProperty("Relation").GetString() == "Gear Handle");
        Assert.Equal("wheels", row.GetProperty("Phrase").GetString());
        Assert.Equal("Right Ctrl + A", row.GetProperty("KeysText").GetString());
        Assert.False(row.GetProperty("Remove").GetBoolean());
        Assert.Contains(engine.Calls, c => c.StartsWith("voice|add|", StringComparison.Ordinal) && c.Contains("--add-keys", StringComparison.Ordinal) && c.Contains("--game|DCS|--plane|F-16C_50", StringComparison.Ordinal));
        vm.VoiceSearch = string.Empty;
        // Unticking takes the command away.
        Assert.False(vm.CanSaveVoice);
        vm.VoiceRows.Single(r => r.Relation == "Radio 1").IsChosen = false;
        await vm.SaveVoiceCommand.ExecuteAsync(null);
        using JsonDocument removed = JsonDocument.Parse(engine.SentRows);
        Assert.True(removed.RootElement.EnumerateArray().Single().GetProperty("Remove").GetBoolean());
    }

    [Fact]
    public async Task TheKey_IsRecordedByPressingIt()
    {
        Engine engine = new();
        MainWindowViewModel vm = await OnPageAsync(engine);
        VoiceCommandRow gear = vm.VoiceRows.Single(r => r.Relation == "Gear Handle");
        gear.IsChosen = true;
        await vm.RecordVoiceKeyCommand.ExecuteAsync(gear);
        Assert.Equal("Right Ctrl + G", gear.Keys);
        Assert.False(vm.IsRecordingKeys);
        Assert.Contains("Right Ctrl + G", vm.VoiceStatus, StringComparison.Ordinal);
        Assert.True(gear.AddsKey && vm.CanSaveVoice);
        Assert.Equal("Num +", MainWindowViewModel.VoiceKeyText(["Num+"]));
        Assert.Equal("Left Shift + Up", MainWindowViewModel.VoiceKeyText(["LShift", "Up"]));
    }

    [Fact]
    public async Task TheFile_AsksForTheNumberOfADevice_AndShowsTheSteps()
    {
        Engine engine = new() { Saved = true };
        MainWindowViewModel vm = await OnPageAsync(engine);
        Assert.True(vm.CanMakeVoiceFile);
        Assert.Equal("2 voice commands go into the file.", vm.VoiceFileHint);
        VoiceJoystickRow number = Assert.Single(vm.VoiceJoysticks);
        number.Number = 2;
        await vm.MakeVoiceFileCommand.ExecuteAsync(null);
        Assert.Contains(engine.Calls, c => c.StartsWith("voice|export|", StringComparison.Ordinal) && c.Contains("--joystick|2=" + Stick, StringComparison.Ordinal));
        Assert.Contains("F-16C_50 (DCS).vap", vm.VoiceFileText, StringComparison.Ordinal);
        Assert.Equal(2, vm.VoiceSteps.Count);
        Assert.StartsWith("1. In VoiceAttack", vm.VoiceSteps[0], StringComparison.Ordinal);
        // A button from the device.
        await vm.SetVoiceButtonCommand.ExecuteAsync(vm.VoiceRows.Single(r => r.Relation == "Radio 1"));
        Assert.Contains(engine.Calls, c => c.Contains("voice|set|Radio 1", StringComparison.Ordinal) && c.Contains("--button|" + Stick + "\u00a7JOY_BTN7", StringComparison.Ordinal));
        // Taking it off asks first; Cancel keeps it.
        vm.ConfirmHandler = _ => Task.FromResult(false);
        await vm.ClearVoiceButtonCommand.ExecuteAsync(vm.VoiceRows.Single(r => r.Relation == "Radio 1"));
        Assert.DoesNotContain(engine.Calls, c => c.Contains("--no-button", StringComparison.Ordinal));
        vm.ConfirmHandler = _ => Task.FromResult(true);
        await vm.ClearVoiceButtonCommand.ExecuteAsync(vm.VoiceRows.Single(r => r.Relation == "Radio 1"));
        Assert.Contains(engine.Calls, c => c.Contains("voice|set|Radio 1", StringComparison.Ordinal) && c.Contains("--no-button", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ReadingBack_TicksOnlyWhatLeavesNoQuestion()
    {
        Engine engine = new() { Saved = true };
        MainWindowViewModel vm = await OnPageAsync(engine);
        await vm.ReadVoiceBackCommand.ExecuteAsync(null);
        Assert.Equal([true, false, false], vm.VoiceChanges.Select(c => c.IsChosen));
        Assert.Equal("Take over 1 change", vm.VoiceTakeText);
        VoiceChangeRow own = vm.VoiceChanges[2];
        Assert.False(own.CanTick);
        Assert.Equal(["Lights"], own.Relations);
        own.Relation = "Lights";
        own.IsChosen = true;
        Assert.Equal("Take over 2 changes", vm.VoiceTakeText);
        await vm.TakeVoiceChangesCommand.ExecuteAsync(null);
        Assert.Contains(engine.Calls, c => c.Contains("--take|a|phrase|--take|new|c=Lights", StringComparison.Ordinal));
        Assert.DoesNotContain(engine.Calls, c => c.Contains("deleted", StringComparison.Ordinal));
        Assert.Contains("1 change taken over.", vm.VoiceReadStatus, StringComparison.Ordinal);
        Assert.False(vm.HasVoiceChanges);
    }

    [Fact]
    public async Task MovingAButton_AsksForTheNumbers_ThenMakesTheFile()
    {
        string? previous = Environment.GetEnvironmentVariable("JOYPRO_DATA_DIR");
        string folder = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "voice-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        Environment.SetEnvironmentVariable("JOYPRO_DATA_DIR", folder);
        try
        {
            File.WriteAllText(ReservedInputs.FilePath, JsonSerializer.Serialize(new { Version = 1, Reserved = new[] { new { Device = Stick, Input = "JOY_BTN4", Program = "VoiceAttack", Action = "radio press", Forward = false }, new { Device = Stick, Input = "JOY_BTN9", Program = "OpenKneeboard", Action = "Next page", Forward = false } } }));
            Engine engine = new() { Saved = true };
            MainWindowViewModel vm = await OnPageAsync(engine);
            vm.GoVoiceCommandsCommand.Execute(null);
            Assert.True(vm.IsVoiceStage);
            Assert.True(vm.FindNavPage("voice")!.IsShownInBar);
            await LayoutRedesignRenderTests.WaitForAsync(() => !vm.IsBusy);
            ReservedInputRow from = Assert.Single(vm.VoiceMoveChoices);
            vm.VoiceMoveFrom = from;
            await vm.MoveVoiceButtonCommand.ExecuteAsync(null);
            Assert.Contains("Choose the number", vm.VoiceMoveStatus, StringComparison.Ordinal);
            Assert.True(vm.HasVoiceJoysticks);
            foreach (VoiceJoystickRow joystick in vm.VoiceJoysticks)
                joystick.Number = 1;
            vm.VoiceMoveFrom = vm.VoiceMoveChoices.Single();
            await vm.MoveVoiceButtonCommand.ExecuteAsync(null);
            Assert.Contains("moved button.vap", vm.VoiceMoveStatus, StringComparison.Ordinal);
            Assert.Contains(engine.Calls, c => c.Contains("move-button|--from|" + Stick + "\u00a7JOY_BTN4|--to|" + Stick + "\u00a7JOY_BTN7", StringComparison.Ordinal));
        }
        finally
        {
            Environment.SetEnvironmentVariable("JOYPRO_DATA_DIR", previous);
            Directory.Delete(folder, true);
        }
    }

    // The way to the Export page and back does not lose the steps for VoiceAttack.
    [Fact]
    public async Task ComingBackToThePage_KeepsTheSteps()
    {
        MainWindowViewModel vm = await OnPageAsync(new Engine { Saved = true });
        vm.CurrentStage = UiStage.VoiceCommands;
        await LayoutRedesignRenderTests.WaitForAsync(() => !vm.IsBusy);
        await vm.MakeVoiceFileCommand.ExecuteAsync(null);
        Assert.NotEmpty(vm.VoiceSteps);
        vm.CurrentStage = UiStage.Export;
        vm.CurrentStage = UiStage.VoiceCommands;
        await LayoutRedesignRenderTests.WaitForAsync(() => !vm.IsBusy);
        Assert.NotEmpty(vm.VoiceSteps);
        Assert.True(vm.HasVoiceFile);
    }

    [Fact]
    public async Task AnotherProfile_LeavesNothingOnThePage()
    {
        MainWindowViewModel vm = await OnPageAsync(new Engine());
        vm.VoiceRows[0].IsChosen = true;
        Assert.True(vm.CanSaveVoice);
        vm.ProfilePath = string.Empty;
        Assert.False(vm.CanSaveVoice);
        Assert.Empty(vm.VoiceRows);
        Assert.Null(vm.SelectedVoiceGame);
    }

    // Every step of the page at two widths, in English and German: no cut-off text. The whole window as pictures.
    [Fact]
    public void ThePage_ShowsEverything()
    {
        string? render = Environment.GetEnvironmentVariable("JOYPRO_VOICE_RENDER_OUT");
        AvaloniaRenderThread.Run(() =>
        {
            string language = Loc.Current.Code;
            try
            {
                foreach (string lang in new[] { "en", "de" })
                {
                    Loc.SetLanguage(lang);
                    foreach (string step in new[] { "empty", "pick", "file", "changes" })
                    {
                        Engine engine = new() { Saved = step is "file" or "changes" };
                        MainWindowViewModel vm = step == "empty" ? NewViewModel(engine) : AvaloniaRenderThread.Wait(OnPageAsync(engine));
                        if (step == "pick")
                        {
                            vm.VoiceRows[0].IsChosen = true;
                            vm.VoiceRows[1].IsChosen = true;
                            vm.VoiceRows[1].Phrase = "lights; lights on";
                        }

                        vm.CurrentStage = UiStage.VoiceCommands;
                        AvaloniaRenderThread.Wait(LayoutRedesignRenderTests.WaitForAsync(() => !vm.IsBusy));
                        if (step == "file")
                            AvaloniaRenderThread.Wait(vm.MakeVoiceFileCommand.ExecuteAsync(null));
                        else if (step == "changes")
                            AvaloniaRenderThread.Wait(vm.ReadVoiceBackCommand.ExecuteAsync(null));
                        foreach (int width in new[] { 1240, 900 })
                        {
                            using HiddenWindow window = HiddenWindow.Create(new Window { DataContext = vm, Content = new Border { Child = new VoiceCommandsView { DataContext = vm } } }, new Size(width, 1700));
                            Assert.Empty(LayoutChecks.ClippedTexts(window.Page, width, 1700).Select(c => lang + " " + step + " " + width + ": " + LayoutChecks.Describe(c.Text)));
                        }
                        if (string.IsNullOrWhiteSpace(render))
                            continue;
                        Directory.CreateDirectory(render);
                        foreach ((string theme, ThemeVariant variant) in new[] { ("light", ThemeVariant.Light), ("dark", ThemeVariant.Dark) })
                        {
                            Application.Current!.RequestedThemeVariant = variant;
                            AvaloniaRenderThread.Pump();
                            UiDesignRenderTests.RenderWindow(vm, 1280, step is "file" or "changes" ? 1500 : 1000, Path.Combine(render, "voice-" + step + "-" + lang + "-" + theme + ".png"));
                        }
                    }
                }
            }
            finally
            {
                Loc.SetLanguage(language);
                Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
            }
        });
    }
}
