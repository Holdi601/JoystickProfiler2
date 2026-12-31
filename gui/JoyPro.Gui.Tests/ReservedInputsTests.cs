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
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using JoyPro.Gui.Localization;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using JoyPro.Gui.Tests.QualityGate;
using JoyPro.Gui.ViewModels;
using JoyPro.Gui.Views.Controls;
using Xunit;

namespace JoyPro.Gui.Tests;

// Buttons other programs listen to (docs/reserved-inputs.md): reserved on the Layout page and in Settings > Devices, marked in
// the lists and on the picture, a hint after a bind by hand, still there after a restart, the check's warning with Ignore.
// Offscreen pictures (Light and Dark) when JOYPRO_RESERVED_RENDER_OUT names a folder.
[SupportedOSPlatform("windows")]
[Collection("EngineServer")]
public sealed class ReservedInputsTests
{
    private const string Stick = AxisTuningTests.Stick;

    // The Layout page's fake engine with "devices reserve": it writes the same list the engine writes.
    private sealed class Engine(string work) : IEngineCliClient
    {
        private readonly LayoutRedesignRenderTests.LayoutFakeEngine inner = new(Path.Combine(work, "no-picture.png"), work);

        public List<string> Reserve { get; } = [];

        // What "binds list" says the profile binds for OpenKneeboard: device, input, relation.
        public IReadOnlyList<(string Device, string Input, string Relation)> ByProfile { get; set; } = [];

        private async Task<EngineCommandResult> BindsAsync(string engineExePath, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
        {
            EngineCommandResult answer = await inner.RunAsync(engineExePath, arguments, cancellationToken);
            System.Text.Json.Nodes.JsonObject root = System.Text.Json.Nodes.JsonNode.Parse(answer.StandardOutput)!.AsObject();
            root["ReservedByProfile"] = JsonSerializer.SerializeToNode(ByProfile.Select(p => new { p.Device, p.Input, Program = "OpenKneeboard", Relations = new[] { p.Relation } }));
            return new EngineCommandResult { ExitCode = 0, StandardOutput = root.ToJsonString(), StandardError = string.Empty, Arguments = arguments.ToArray() };
        }

        // What "devices reserve import" answers.
        public Func<IReadOnlyList<string>, string> Import { get; set; } = _ => "{}";

        public Task<EngineCommandResult> RunAsync(string engineExePath, IReadOnlyList<string> arguments, CancellationToken cancellationToken = default)
        {
            if (ByProfile.Count > 0 && AxisTuningTests.Seq(arguments, "binds", "list"))
                return BindsAsync(engineExePath, arguments, cancellationToken);
            int at = arguments.ToList().IndexOf("reserve");
            if (at < 1 || arguments[at - 1] != "devices")
                return inner.RunAsync(engineExePath, arguments, cancellationToken);
            Reserve.Add(string.Join("|", arguments.Skip(at + 1)));
            List<ReservedInput> items = ReservedInputs.Read().ToList();
            if (arguments[at + 1] == "import")
            {
                foreach (string key in arguments.Where((_, i) => i > 0 && arguments[i - 1] == "--take"))
                    items.Add(new ReservedInput(key.Split('\u00a7')[0], key.Split('\u00a7')[1], "VoiceAttack", "Radio"));
                Write(items);
                string output = Import(arguments);
                return Task.FromResult(new EngineCommandResult { ExitCode = output.Contains("\"Error\":\"\"", StringComparison.Ordinal) ? 0 : 1, StandardOutput = output, StandardError = string.Empty, Arguments = arguments.ToArray() });
            }
            string device = arguments[at + 2], input = arguments[at + 3];
            ReservedInput? before = items.FirstOrDefault(i => i.Device == device && i.Input == input);
            items.RemoveAll(i => i.Device == device && i.Input == input);
            if (arguments[at + 1] == "set")
            {
                int forward = arguments.ToList().IndexOf("--forward");
                items.Add(new ReservedInput(device, input, arguments[at + 5], before?.Action ?? string.Empty, forward < 0 ? before?.Forward == true : arguments[forward + 1] == "on"));
            }
            Write(items);
            return Task.FromResult(new EngineCommandResult { ExitCode = 0, StandardOutput = "{\"Reserved\":[]}", StandardError = string.Empty, Arguments = arguments.ToArray() });
        }
    }

    private static void Write(IEnumerable<ReservedInput> items) =>
        File.WriteAllText(ReservedInputs.FilePath, JsonSerializer.Serialize(new { Version = 1, Reserved = items.Select(i => new { i.Device, i.Input, i.Program, i.Action, i.Forward }) }));

    private sealed class Capture(string device, string input) : IJoystickCaptureService
    {
        public string LastDiagnostics => string.Empty;

        public Task<JoystickCaptureService.CaptureResult?> CaptureNextAsync(JoystickCaptureService.CaptureOptions options, CancellationToken cancellationToken) =>
            Task.FromResult<JoystickCaptureService.CaptureResult?>(new JoystickCaptureService.CaptureResult { Device = device, Input = input });

        public Task MonitorAsync(Action<JoystickInputEvent> onEvent, Action<JoystickAxisSnapshot>? onAxes, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    // A data folder of its own (the list lies in it); put back at the end.
    private sealed class DataFolder : IDisposable
    {
        private readonly string? previous = Environment.GetEnvironmentVariable("JOYPRO_DATA_DIR");

        public DataFolder()
        {
            Folder = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "reserved-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(Folder, "data"));
            Environment.SetEnvironmentVariable("JOYPRO_DATA_DIR", Path.Combine(Folder, "data"));
        }

        public string Folder { get; }

        public void Dispose()
        {
            Environment.SetEnvironmentVariable("JOYPRO_DATA_DIR", previous);
            try
            {
                Directory.Delete(Folder, true);
            }
            catch (IOException)
            {
            }
        }
    }

    private static MainWindowViewModel NewViewModel(IEngineCliClient engine, string work, IJoystickCaptureService? capture = null)
    {
        string profile = Path.Combine(work, "My Sticks.pr0file");
        if (!File.Exists(profile))
            File.WriteAllText(profile, "{}");
        return new MainWindowViewModel(engine, capture ?? new AxisTuningFakeCapture(), loadPersistedUiSettings: false)
        {
            EnginePath = typeof(MainWindowViewModel).Assembly.Location,
            ProfilePath = profile
        };
    }

    private static async Task<MainWindowViewModel> OnLayoutPageAsync(IEngineCliClient engine, string work)
    {
        MainWindowViewModel vm = NewViewModel(engine, work);
        await vm.LoadDeviceCardsCommand.ExecuteAsync(null);
        await vm.RefreshRelationsCommand.ExecuteAsync(null);
        await vm.RefreshBindsCommand.ExecuteAsync(null);
        await vm.SuggestLayoutsCommand.ExecuteAsync(null);
        vm.CurrentStage = UiStage.Layout;
        vm.SelectedLayoutSuggestion = vm.LayoutSuggestions.Single(s => s.Device == Stick);
        await LayoutRedesignRenderTests.WaitForAsync(() => vm.LayoutEditorMarkers.Count == 47 && vm.HasReferenceModel && vm.DeviceReference.DeviceName == Stick);
        vm.LayoutShowsLayoutFile = false;
        return vm;
    }

    [Fact]
    public async Task OnTheLayoutPage_AButtonIsReserved_Marked_Renamed_AndRemoved()
    {
        using DataFolder data = new();
        Engine engine = new(data.Folder);
        MainWindowViewModel vm = await OnLayoutPageAsync(engine, data.Folder);
        vm.SelectCalloutInput("JOY_BTN5");
        Assert.True(vm.ShowWorkspaceReserveButton);
        Assert.False(vm.WorkspaceIsReserved);

        vm.OpenWorkspaceReserveCommand.Execute(null);
        Assert.True(vm.WorkspaceReserveOpen);
        Assert.False(vm.ShowWorkspaceReserveButton);
        Assert.Equal("OpenKneeboard", vm.WorkspaceReserveProgram);
        await vm.SaveWorkspaceReserveCommand.ExecuteAsync(null);

        Assert.Equal("set|" + Stick + "|JOY_BTN5|--program|OpenKneeboard", engine.Reserve.Single());
        Assert.True(vm.WorkspaceIsReserved);
        Assert.False(vm.WorkspaceReserveOpen);
        Assert.Equal("Reserved for OpenKneeboard", vm.WorkspaceReservedText);
        // The lists, the picture's part, the layout file's marker and the table of the sheet say so.
        ReferenceLegendRow row = vm.DeviceReference.Legend.Single(r => r.Input == "JOY_BTN5");
        Assert.Equal("reserved for OpenKneeboard", row.Reserved);
        Assert.Contains("reserved for OpenKneeboard", row.Marker.Reserved);
        Assert.All(vm.LayoutEditorMarkers.Where(m => m.Token == "JOY_BTN5"), m => Assert.True(m.IsReserved));
        Assert.Equal("reserved for OpenKneeboard", vm.LayoutCallouts.ReservedOf!("JOY_BTN5"));
        Assert.All(vm.DeviceReference.Legend.Where(r => r.Input != "JOY_BTN5"), r => Assert.False(r.IsReserved));

        // Another program: the box starts with the present one; any name goes.
        vm.OpenWorkspaceReserveCommand.Execute(null);
        vm.WorkspaceReserveProgram = "Buttkicker";
        await vm.SaveWorkspaceReserveCommand.ExecuteAsync(null);
        Assert.Equal("Reserved for Buttkicker", vm.WorkspaceReservedText);

        // Another input is another question: the box does not stay open for it.
        vm.OpenWorkspaceReserveCommand.Execute(null);
        vm.SelectCalloutInput("JOY_BTN1");
        Assert.False(vm.WorkspaceReserveOpen);
        Assert.False(vm.WorkspaceIsReserved);

        // The bin asks; Cancel keeps it.
        vm.SelectCalloutInput("JOY_BTN5");
        vm.ConfirmHandler = _ => Task.FromResult(false);
        await vm.RemoveWorkspaceReserveCommand.ExecuteAsync(null);
        Assert.True(vm.WorkspaceIsReserved);
        vm.ConfirmHandler = request =>
        {
            Assert.True(request.IsDelete);
            return Task.FromResult(true);
        };
        await vm.RemoveWorkspaceReserveCommand.ExecuteAsync(null);
        Assert.False(vm.WorkspaceIsReserved);
        Assert.False(row.IsReserved);
        Assert.Empty(ReservedInputs.Read());
    }

    [Fact]
    public async Task InSettings_AButtonIsPressed_Listed_AndStillThereAfterARestart()
    {
        using DataFolder data = new();
        Engine engine = new(data.Folder);
        MainWindowViewModel vm = NewViewModel(engine, data.Folder, new Capture(Stick, "JOY_BTN_POV1_U"));
        await vm.LoadDeviceCardsCommand.ExecuteAsync(null);
        Assert.False(vm.HasReservedInputs);
        Assert.Contains(vm.ReserveDeviceChoices, c => c.Device == Stick);
        Assert.DoesNotContain(vm.ReserveDeviceChoices, c => c.IsKeyboard);
        Assert.False(vm.CanSaveReservedInput);

        await vm.RecordReservedInputCommand.ExecuteAsync(null);
        Assert.Equal(Stick, vm.SelectedReserveDevice!.Device);
        Assert.Equal("JOY_BTN_POV1_U", vm.ReserveInput);
        Assert.Contains("JOY_X", vm.ReserveInputChoices);
        Assert.False(vm.IsRecordingReserve);
        vm.ReserveProgram = "VoiceAttack";
        Assert.Equal("Reserve it", vm.ReserveSaveText);
        await vm.SaveReservedInputCommand.ExecuteAsync(null);
        ReservedInputRow row = Assert.Single(vm.ReservedInputRows);
        Assert.Equal("VoiceAttack", row.ProgramText);
        Assert.Equal("Hat 1 up", row.InputText);
        Assert.False(row.NotConnected);
        Assert.Contains("is reserved for VoiceAttack now", vm.ReserveStatus);

        // JoyPro starts again.
        MainWindowViewModel again = NewViewModel(engine, data.Folder);
        await again.LoadDeviceCardsCommand.ExecuteAsync(null);
        ReservedInputRow kept = Assert.Single(again.ReservedInputRows);
        Assert.Equal(row.Item, kept.Item);

        // Change puts the line back into the boxes; the same input gets the new name, no second line.
        again.EditReservedInputCommand.Execute(kept);
        Assert.Equal("Change the program", again.ReserveSaveText);
        again.ReserveProgram = "Other program";
        await again.SaveReservedInputCommand.ExecuteAsync(null);
        Assert.Equal("Other program", Assert.Single(again.ReservedInputRows).ProgramText);
        Assert.Contains("reserved for another program", again.ReserveStatus);
        await again.RemoveReservedInputCommand.ExecuteAsync(again.ReservedInputRows[0]);
        Assert.False(again.HasReservedInputs);
        Assert.Empty(ReservedInputs.Read());
    }

    [Fact]
    public async Task ABindByHand_IsNeverRefused_AndGetsAHint()
    {
        using DataFolder data = new();
        Write([new ReservedInput(Stick, "JOY_BTN5", "OpenKneeboard")]);
        MainWindowViewModel vm = NewViewModel(new Engine(data.Folder), data.Folder);
        await vm.LoadDeviceCardsCommand.ExecuteAsync(null);
        vm.BindDeviceInput = Stick;
        vm.BindInputValue = "JOY_BTN5";
        Assert.True(vm.HasBindInputReserved);
        Assert.Equal("Note: Button 5 is reserved for OpenKneeboard, so that program reacts to it too.", vm.BindInputReservedText);
        vm.BindInputValue = "JOY_BTN6";
        Assert.False(vm.HasBindInputReserved);

        vm.ModifierCreateName = "Own shift";
        vm.ModifierCreateDevice = Stick;
        vm.ModifierCreateInput = "JOY_BTN5";
        Assert.Contains("reserved for OpenKneeboard", vm.ModifierCreateValidationMessage);
        Assert.True(vm.CanCreateModifier);
    }

    [Fact]
    public async Task ADeviceWithANewId_KeepsItsMarks_ButNotATwin()
    {
        using DataFolder data = new();
        string name = Stick[..Stick.LastIndexOf(" {", StringComparison.Ordinal)];
        Write([new ReservedInput(name + " {99999999-0000-0000-0000-000000000009}", "JOY_BTN5", "VoiceAttack")]);
        MainWindowViewModel vm = NewViewModel(new Engine(data.Folder), data.Folder);
        await vm.LoadDeviceCardsCommand.ExecuteAsync(null);
        // The remembered stick is not connected, one of its name is.
        Assert.NotNull(vm.ReservedFor(Stick, "JOY_BTN5"));
        Assert.True(Assert.Single(vm.ReservedInputRows).NotConnected);
        // A second one of that name: which of the two it is, is not known.
        vm.DeviceCards.Add(new DeviceCardItem(name + " {88888888-0000-0000-0000-000000000008}", name, string.Empty, "stick", 19, 1, 2, true, false));
        Assert.Null(vm.ReservedFor(Stick, "JOY_BTN5"));
    }

    // VoiceAttack's answer: joystick 1 is not known until the user picks a device, joystick 2 is gone.
    private static string VoiceAttackAnswer(IReadOnlyList<string> args)
    {
        bool known = args.Contains("1=" + Stick);
        IReadOnlyList<ReservedInput> list = ReservedInputs.Read();
        object Item(string input, string action)
        {
            bool reserved = known && list.Any(i => i.Input == input);
            return new
            {
                Key = known && !reserved ? Stick + "\u00a7" + input : "", Device = known ? Stick : "", DeviceName = known ? "Stick" : "Joystick 1", Joystick = 1, Input = input, InputName = input, Action = action,
                ReservedFor = reserved ? "VoiceAttack" : "", CanTake = known && !reserved, Reason = reserved ? "Already reserved for VoiceAttack." : known ? "" : "Choose which of your devices this joystick is."
            };
        }
        return JsonSerializer.Serialize(new
        {
            Program = "VoiceAttack", File = @"C:\Users\Pilot\AppData\Roaming\VoiceAttack2\VoiceAttack.dat", Found = true, Error = "",
            Joysticks = new object[] { new { Number = 1, Device = known ? Stick : "", DeviceName = "", FromProgram = false, Buttons = 3 }, new { Number = 2, Device = "", DeviceName = "Old Pad", FromProgram = true, Buttons = 1 } },
            Items = new[]
            {
                Item("JOY_BTN5", "Radio"), Item("JOY_BTN6", "Wingman, attack my target and then come back into formation (together with Button 9)"), Item("JOY_BTN9", "Gear up"),
                new { Key = "", Device = "", DeviceName = "Old Pad", Joystick = 2, Input = "JOY_BTN1", InputName = "Button 1", Action = "Mute", ReservedFor = "", CanTake = false, Reason = "This device is not connected and not in your profile." }
            },
            Skipped = 2, Changed = 0, Warnings = new[] { "2 shortcuts were left out: JoyPro cannot read them (a hat or the mouse wheel). Reserve them by hand if you use them." }
        });
    }

    [Fact]
    public async Task ReadFromVoiceAttack_ShowsAList_AndReservesOnlyWhatIsTicked()
    {
        using DataFolder data = new();
        Engine engine = new(data.Folder) { Import = VoiceAttackAnswer };
        MainWindowViewModel vm = NewViewModel(engine, data.Folder);
        await vm.LoadDeviceCardsCommand.ExecuteAsync(null);
        Assert.False(vm.IsReservedImportOpen);
        await vm.ReadReservedFromCommand.ExecuteAsync("VoiceAttack");
        Assert.Equal("import|voiceattack", engine.Reserve.Single());
        Assert.Equal("Buttons found in VoiceAttack", vm.ReservedImportTitle);
        Assert.Equal(4, vm.ReservedImportRows.Count);
        Assert.False(vm.HasReservedImportChoices);
        Assert.Equal("Choose which of your devices this joystick is.", vm.ReservedImportRows[0].ReasonText);
        Assert.Contains("2 shortcuts were left out", vm.ReservedImportNotes);

        // Only joystick 1 is asked: VoiceAttack's settings name the other one. Picking a device reads again.
        ReservedImportJoystick joystick = Assert.Single(vm.ReservedImportJoysticks);
        joystick.Selected = joystick.Choices.Single(c => c.Device == Stick);
        await LayoutRedesignRenderTests.WaitForAsync(() => vm.HasReservedImportChoices);
        Assert.Equal("import|voiceattack|--joystick|1=" + Stick, engine.Reserve.Last());
        Assert.Equal("Reserve 3 buttons", vm.ReservedImportTakeText);
        Assert.Empty(ReservedInputs.Read());

        vm.TickReservedImportCommand.Execute("none");
        Assert.False(vm.CanTakeReservedImport);
        vm.TickReservedImportCommand.Execute("all");
        vm.ReservedImportRows[1].IsChosen = false;
        Assert.Equal("Reserve 2 buttons", vm.ReservedImportTakeText);
        await vm.TakeReservedImportCommand.ExecuteAsync(null);
        Assert.Equal(["JOY_BTN5", "JOY_BTN9"], ReservedInputs.Read().Select(i => i.Input).Order());
        Assert.False(vm.IsReservedImportOpen);
        Assert.Equal("2 buttons are reserved for VoiceAttack now.", vm.ReserveStatus);
        Assert.Contains(vm.ReservedInputRows, r => r.ProgramText == "VoiceAttack: Radio");

        // Again: what is on the list is marked, the rest can still be taken; X reserves nothing.
        await vm.ReadReservedImportAsync("VoiceAttack", string.Empty);
        ReservedImportJoystick again = Assert.Single(vm.ReservedImportJoysticks);
        again.Selected = again.Choices.Single(c => c.Device == Stick);
        await LayoutRedesignRenderTests.WaitForAsync(() => vm.HasReservedImportChoices);
        Assert.Equal("Already reserved for VoiceAttack.", vm.ReservedImportRows.Single(r => r.Label == vm.ReservedImportRows[0].Label).ReasonText);
        Assert.Equal("Reserve 1 button", vm.ReservedImportTakeText);
        vm.CloseReservedImportCommand.Execute(null);
        Assert.False(vm.IsReservedImportOpen);
        Assert.Equal(2, ReservedInputs.Read().Count);
    }

    [Fact]
    public async Task AFileThatCannotBeRead_IsSaid_AndAnotherOneCanBeChosen()
    {
        using DataFolder data = new();
        const string error = "JoyPro cannot read this file: it is damaged or from another version of VoiceAttack. You can reserve the buttons by hand.";
        Engine engine = new(data.Folder) { Import = args => args.Contains("--file") ? VoiceAttackAnswer(["1=" + Stick]) : JsonSerializer.Serialize(new { Program = "VoiceAttack", File = "x.dat", Found = false, Error = error, Joysticks = Array.Empty<object>(), Items = Array.Empty<object>(), Warnings = Array.Empty<string>() }) };
        MainWindowViewModel vm = NewViewModel(engine, data.Folder);
        await vm.ReadReservedFromCommand.ExecuteAsync("VoiceAttack");
        Assert.Equal(error, vm.ReservedImportError);
        Assert.True(vm.IsReservedImportOpen);
        Assert.False(vm.HasReservedImportRows);
        string language = Loc.Current.Code;
        try
        {
            Loc.SetLanguage("de");
            foreach (string text in new[] { error, "3 shortcuts were left out: JoyPro cannot read them (a hat or the mouse wheel). Reserve them by hand if you use them.", "Already reserved for VoiceAttack.",
                         "vJoy 1 Button 3 is used by OpenKneeboard (Next page) and by the virtual joystick (VKB Gladiator Button 5): OpenKneeboard reacts to it too. Give one of them another button." })
                Assert.DoesNotContain(" the ", EngineText.Tr(text));
        }
        finally
        {
            Loc.SetLanguage(language);
        }
        await vm.ReadReservedImportAsync("VoiceAttack", @"C:\copy\VoiceAttack.dat");
        Assert.False(vm.HasReservedImportError);
        Assert.Contains(@"--file|C:\copy\VoiceAttack.dat", engine.Reserve.Last());
        Assert.Equal(4, vm.ReservedImportRows.Count);
    }

    private const string VirtualStatus = "{\"Games\":[{\"Id\":\"DCS\",\"Name\":\"DCS World\",\"Mode\":\"virtual\"}],\"ReservedInputs\":{\"LeftOut\":[{\"Device\":\"" + Stick +
                                         "\",\"Input\":\"JOY_BTN5\",\"Program\":\"VoiceAttack\",\"Users\":[\"Gear\",\"Flaps\"]}],\"Notes\":[\"vJoy 1 Button 3 is used by OpenKneeboard (Next page) and by the virtual joystick (Stick Button 1): OpenKneeboard reacts to it too. Give one of them another button.\"]}}";

    [Fact]
    public async Task TheVirtualJoystickPage_NamesWhatIsLeftOut_AndTheUserCanAllowIt()
    {
        using DataFolder data = new();
        Write([new ReservedInput(Stick, "JOY_BTN5", "VoiceAttack", "Radio")]);
        Engine engine = new(data.Folder);
        MainWindowViewModel vm = NewViewModel(engine, data.Folder);
        await vm.LoadDeviceCardsCommand.ExecuteAsync(null);
        Assert.False(Assert.Single(vm.ReservedInputRows).ShowForward);
        vm.ApplyVirtualJoystickStatus(VirtualStatus);
        Assert.True(vm.ShowVirtualJoystickReserved);
        VirtualJoystickLeftOutItem item = Assert.Single(vm.VirtualJoystickLeftOut);
        Assert.Contains("is reserved for VoiceAttack", item.Text);
        Assert.Equal("The game does not get: Gear, Flaps", item.UsersText);
        Assert.Contains("Give one of them another button", vm.VirtualJoystickReservedNotes);
        Assert.True(vm.HasVirtualJoystickGames);
        Assert.True(Assert.Single(vm.ReservedInputRows).ShowForward);

        await vm.ForwardReservedCommand.ExecuteAsync(item);
        Assert.Contains("set|" + Stick + "|JOY_BTN5|--program|VoiceAttack|--forward|on", engine.Reserve);
        ReservedInput kept = Assert.Single(ReservedInputs.Read());
        Assert.True(kept.Forward);
        Assert.Equal("Radio", kept.Action);
        // Still on after a restart, and off again in Settings > Devices.
        MainWindowViewModel again = NewViewModel(engine, data.Folder);
        Assert.True(Assert.Single(again.ReservedInputRows).ShowForward);
        await again.ToggleReservedForwardCommand.ExecuteAsync(again.ReservedInputRows[0]);
        Assert.False(Assert.Single(ReservedInputs.Read()).Forward);
        vm.ApplyVirtualJoystickStatus("{\"Games\":[]}");
        Assert.False(vm.ShowVirtualJoystickReserved);
    }

    [Theory]
    [InlineData("{ this is no list")]
    [InlineData("[]")]
    [InlineData("{\"Reserved\":[null,3,{\"Device\":\"\",\"Input\":\"JOY_BTN1\"},{\"Input\":7}]}")]
    public void ADamagedList_IsAnEmptyOne(string text)
    {
        using DataFolder data = new();
        File.WriteAllText(ReservedInputs.FilePath, text);
        Assert.Empty(ReservedInputs.Read());
        Assert.False(NewViewModel(new Engine(data.Folder), data.Folder).HasReservedInputs);
        Assert.Equal(text, File.ReadAllText(ReservedInputs.FilePath));
    }

    // The real engine: the list written from the page, the check's card, Ignore, "Show again", counted as a warning.
    [Fact]
    public void TheCheck_WarnsAboutAReservedButton_AndIgnoreHidesIt()
    {
        string? engine = DuplicateFixture.EnginePath();
        if (engine == null)
            return;
        using DataFolder data = new();
        string root = Path.Combine(data.Folder, "real");
        string profile = DuplicateFixture.PrepareAsync(engine, root).GetAwaiter().GetResult();
        Dictionary<string, string?> previous = new();
        try
        {
            foreach (KeyValuePair<string, string> variable in DuplicateFixture.Environment(root))
            {
                previous[variable.Key] = Environment.GetEnvironmentVariable(variable.Key);
                Environment.SetEnvironmentVariable(variable.Key, variable.Value);
            }
            AvaloniaRenderThread.Run(() =>
            {
                const string moza = "MOZA AB9 FFB Base {021126F0-9255-11f1-8001-444553540000}";
                MainWindowViewModel vm = new(new EngineCliClient(), new AxisTuningFakeCapture(), loadPersistedUiSettings: false) { EnginePath = engine, ProfilePath = profile };
                AvaloniaRenderThread.Wait(vm.RefreshRelationsCommand.ExecuteAsync(null));
                AvaloniaRenderThread.Wait(vm.RefreshBindsCommand.ExecuteAsync(null));
                AvaloniaRenderThread.Wait(vm.ValidateProfileCommand.ExecuteAsync(null));
                Assert.DoesNotContain(vm.CheckSections, s => s.Kind == "reserved-inputs");
                string before = vm.ValidationSummary;
                string hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(profile)));

                // Reserving runs the check again and never changes the profile.
                Assert.True(AvaloniaRenderThread.Wait(vm.ReserveInputAsync(moza, "JOY_BTN4", "OpenKneeboard")), vm.StatusText);
                Assert.Equal(hash, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(profile))));
                CheckIssueSection section = Assert.Single(vm.CheckSections, s => s.Kind == "reserved-inputs");
                CheckIssueCard card = Assert.Single(section.AllCards);
                Assert.Equal("Reserved for OpenKneeboard", card.Title);
                Assert.Contains("BTN 4 is reserved for OpenKneeboard, but 'Trim Right' uses it", card.Sentence);
                Assert.True(card.IsWarning);
                Assert.Empty(CheckTextGate.Problems([card]));
                Assert.NotEqual(before, vm.ValidationSummary);
                // The engine's line of the same finding is not listed a second time.
                Assert.DoesNotContain(vm.CheckSections.Where(s => s.Kind is "notes" or "errors").SelectMany(s => s.AllCards), c => c.SearchText.Contains("OpenKneeboard", StringComparison.Ordinal));
                Assert.Contains("Trim Right", Assert.Single(vm.ReservedInputRows).UsedByText);

                string? render = Environment.GetEnvironmentVariable("JOYPRO_RESERVED_RENDER_OUT");
                if (!string.IsNullOrWhiteSpace(render))
                    Render(vm, () => new CheckProblemsPanel(), render, "check", 1280);

                AvaloniaRenderThread.Wait(((IAsyncRelayCommand)card.Fixes.Single(f => f.Text == "Ignore").Command!).ExecuteAsync(null));
                Assert.DoesNotContain(vm.CheckSections, s => s.Kind == "reserved-inputs");
                Assert.Equal(before, vm.ValidationSummary);
                CheckIssueCard ignored = Assert.Single(vm.IgnoredWarnings);
                AvaloniaRenderThread.Wait(((IAsyncRelayCommand)ignored.ShowAgain!.Command!).ExecuteAsync(null));
                card = Assert.Single(Assert.Single(vm.CheckSections, s => s.Kind == "reserved-inputs").AllCards);

                // "Remove the reservation" on the card.
                AvaloniaRenderThread.Wait(((IAsyncRelayCommand)card.MoreFixes.Single().Command!).ExecuteAsync(null));
                Assert.False(vm.HasReservedInputs);
                Assert.DoesNotContain(vm.CheckSections, s => s.Kind == "reserved-inputs");
            });
        }
        finally
        {
            foreach (KeyValuePair<string, string?> variable in previous)
                Environment.SetEnvironmentVariable(variable.Key, variable.Value);
        }
    }

    // The real engine: a bind for OpenKneeboard in the open profile reserves its button while the PC's list is empty. The app
    // marks and lists it, the check has its card, and both lead to that bind instead of a removal that would do nothing.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ABindForOpenKneeboard_ReservesItsButton_AndIsOpenedInsteadOfRemoved(bool onTheListToo)
    {
        string? engine = DuplicateFixture.EnginePath();
        if (engine == null)
            return;
        using DataFolder data = new();
        string root = Path.Combine(data.Folder, "real");
        string profile = DuplicateFixture.PrepareAsync(engine, root).GetAwaiter().GetResult();
        Dictionary<string, string?> previous = new();
        try
        {
            foreach (KeyValuePair<string, string> variable in DuplicateFixture.Environment(root))
            {
                previous[variable.Key] = Environment.GetEnvironmentVariable(variable.Key);
                Environment.SetEnvironmentVariable(variable.Key, variable.Value);
            }
            AvaloniaRenderThread.Run(() =>
            {
                const string moza = "MOZA AB9 FFB Base {021126F0-9255-11f1-8001-444553540000}";
                AvaloniaRenderThread.Wait(DuplicateFixture.RunAsync(engine, root, profile, "OpenKneeboard", ["relations", "add", "Kneeboard next page", "--button", "--node", "OpenKneeboard:NEXT_PAGE", "--device", moza, "--input", "JOY_BTN4"]));
                if (onTheListToo)
                    Write([new ReservedInput(moza, "JOY_BTN4", "OpenKneeboard")]);
                MainWindowViewModel vm = new(new EngineCliClient(), new AxisTuningFakeCapture(), loadPersistedUiSettings: false) { EnginePath = engine, ProfilePath = profile };
                AvaloniaRenderThread.Wait(vm.RefreshRelationsCommand.ExecuteAsync(null));
                AvaloniaRenderThread.Wait(vm.RefreshBindsCommand.ExecuteAsync(null));
                ReservedInputRow row = Assert.Single(vm.ReservedInputRows);
                Assert.Equal(!onTheListToo, row.Item.FromProfile);
                Assert.True(row.HasOwner);
                Assert.Equal("From the bind 'Kneeboard next page' in your profile", row.OwnerText);
                Assert.Equal("Open the OpenKneeboard bind", row.OpenOwnerText);
                Assert.Equal("Your profile uses it: Trim Right", row.UsedByText);
                Assert.Equal("reserved for OpenKneeboard", vm.ReservedMark(moza, "JOY_BTN4"));

                AvaloniaRenderThread.Wait(vm.ValidateProfileCommand.ExecuteAsync(null));
                CheckIssueCard card = Assert.Single(Assert.Single(vm.CheckSections, s => s.Kind == "reserved-inputs").AllCards);
                Assert.Contains("'Trim Right' uses it", card.Sentence);
                Assert.DoesNotContain(vm.CheckSections.Where(s => s.Kind is "notes" or "errors").SelectMany(s => s.AllCards), c => c.SearchText.Contains("OpenKneeboard", StringComparison.Ordinal));
                Assert.Empty(card.MoreFixes);
                string? render = Environment.GetEnvironmentVariable("JOYPRO_RESERVED_RENDER_OUT");
                if (!string.IsNullOrWhiteSpace(render) && !onTheListToo)
                {
                    Render(vm, () => new CheckProblemsPanel(), render, "own-check", 1280);
                    Render(vm, () => new ReservedInputsPanel(), render, "own-settings", 1100);
                    Render(vm, () => new ReservedInputsPanel(), render, "own-settings-narrow", 620);
                }
                foreach (int width in new[] { 1100, 620 })
                    Check(vm, () => new ReservedInputsPanel(), width);
                AvaloniaRenderThread.Wait(((IAsyncRelayCommand)card.Fixes.Single(f => f.Text == "Open the OpenKneeboard bind").Command!).ExecuteAsync(null));
                Assert.Equal(UiStage.Relations, vm.CurrentStage);
                Assert.Equal("Kneeboard next page", vm.SelectedRelation?.Name);
                vm.CurrentStage = UiStage.Settings;
                vm.SelectedRelation = null;
                AvaloniaRenderThread.Wait(vm.OpenReservedRowBindCommand.ExecuteAsync(row));
                Assert.Equal("Kneeboard next page", vm.SelectedRelation?.Name);
            });
        }
        finally
        {
            foreach (KeyValuePair<string, string?> variable in previous)
                Environment.SetEnvironmentVariable(variable.Key, variable.Value);
        }
    }

    // On the Layout page: the profile's own reservation shows its bind and no Remove; without a bind it is as before.
    [Fact]
    public async Task OnTheLayoutPage_AButtonReservedByABind_LeadsToThatBind()
    {
        using DataFolder data = new();
        Engine engine = new(data.Folder) { ByProfile = [(Stick, "JOY_BTN5", "Gear")] };
        MainWindowViewModel vm = await OnLayoutPageAsync(engine, data.Folder);
        vm.SelectCalloutInput("JOY_BTN5");
        Assert.True(vm.WorkspaceIsReserved && vm.WorkspaceReservedByBind);
        Assert.False(vm.WorkspaceReservedByList);
        Assert.Equal("Open the OpenKneeboard bind", vm.WorkspaceOpenOwnerText);
        Assert.Equal("reserved for OpenKneeboard", vm.DeviceReference.Legend.Single(r => r.Input == "JOY_BTN5").Reserved);
        AvaloniaRenderThread.Run(() =>
        {
            Check(vm, () => new ReserveInputPanel(), 260);
            string? render = Environment.GetEnvironmentVariable("JOYPRO_RESERVED_RENDER_OUT");
            if (!string.IsNullOrWhiteSpace(render))
                Render(vm, () => new ReserveInputPanel(), render, "own-layout", 260);
        });

        // The bind is gone from the profile: so is the reservation.
        engine.ByProfile = [];
        await vm.RefreshBindsCommand.ExecuteAsync(null);
        Assert.False(vm.WorkspaceIsReserved);
    }

    // An import or export of OpenKneeboard writes the list: the pages show it without a restart. A preview writes nothing.
    [Fact]
    public async Task AfterAnExportOrImport_TheListIsReadAgain()
    {
        using DataFolder data = new();
        MainWindowViewModel vm = await OnLayoutPageAsync(new Engine(data.Folder), data.Folder);
        vm.GameSyncPost = action => action();
        vm.SelectCalloutInput("JOY_BTN5");
        Write([new ReservedInput(Stick, "JOY_BTN5", "OpenKneeboard")]);
        vm.OnEngineCommandFinished(["openkneeboard", "export", "--dry-run"], 0);
        Assert.False(vm.HasReservedInputs);
        vm.OnEngineCommandFinished(["openkneeboard", "export"], 0);
        Assert.True(vm.WorkspaceIsReserved);
        Assert.Single(vm.ReservedInputRows);
        // (the binds are read again after an import)
        Write([new ReservedInput(Stick, "JOY_BTN5", "OpenKneeboard"), new ReservedInput(Stick, "JOY_BTN7", "OpenKneeboard")]);
        await vm.RefreshBindsCommand.ExecuteAsync(null);
        Assert.Equal(2, vm.ReservedInputRows.Count);
        Assert.Equal("reserved for OpenKneeboard", vm.ReservedMark(Stick, "JOY_BTN7"));
    }

    // The two panels fit their columns: no cut-off text at the width the pages give them.
    [Fact]
    public void ThePanels_ShowEverything()
    {
        AvaloniaRenderThread.Run(() =>
        {
            using DataFolder data = new();
            Write([new ReservedInput(Stick, "JOY_BTN5", "OpenKneeboard"), new ReservedInput(Stick, "JOY_BTN_POV1_U", "VoiceAttack"), new ReservedInput("Old Button Box {77777777-0000-0000-0000-000000000007}", "JOY_BTN12", "Other program")]);
            MainWindowViewModel vm = AvaloniaRenderThread.Wait(OnLayoutPageAsync(new Engine(data.Folder), data.Folder));
            string? render = Environment.GetEnvironmentVariable("JOYPRO_RESERVED_RENDER_OUT");
            vm.SelectCalloutInput("JOY_BTN1");
            foreach (string step in new[] { "button", "open", "reserved" })
            {
                if (step == "open")
                    vm.OpenWorkspaceReserveCommand.Execute(null);
                if (step == "reserved")
                    vm.SelectCalloutInput("JOY_BTN5");
                Check(vm, () => new ReserveInputPanel(), 260);
                if (!string.IsNullOrWhiteSpace(render))
                    Render(vm, () => new ReserveInputPanel(), render, "layout-" + step, 260);
            }
            vm.EditReservedInputCommand.Execute(vm.ReservedInputRows[0]);
            foreach (int width in new[] { 1100, 620 })
            {
                Check(vm, () => new ReservedInputsPanel(), width);
                if (!string.IsNullOrWhiteSpace(render))
                    Render(vm, () => new ReservedInputsPanel(), render, "settings-" + width, width);
            }
            // The preview of "Read from VoiceAttack", the check box for the virtual joystick.
            Engine reading = new(data.Folder) { Import = VoiceAttackAnswer };
            MainWindowViewModel found = AvaloniaRenderThread.Wait(OnLayoutPageAsync(reading, data.Folder));
            found.ApplyVirtualJoystickStatus(VirtualStatus);
            foreach (string step in new[] { "ask", "found" })
            {
                if (step == "ask")
                    AvaloniaRenderThread.Wait(found.ReadReservedImportAsync("VoiceAttack", string.Empty));
                else
                {
                    found.ReservedImportJoysticks[0].Selected = found.ReservedImportJoysticks[0].Choices.Single(c => c.Device == Stick);
                    AvaloniaRenderThread.Wait(LayoutRedesignRenderTests.WaitForAsync(() => found.HasReservedImportChoices));
                }
                foreach (int width in new[] { 1100, 620 })
                {
                    Check(found, () => new ReservedInputsPanel(), width);
                    if (!string.IsNullOrWhiteSpace(render))
                        Render(found, () => new ReservedInputsPanel(), render, "import-" + step + "-" + width, width);
                }
            }
            if (!string.IsNullOrWhiteSpace(render))
            {
                found.CurrentStage = UiStage.VirtualJoystick;
                foreach ((string theme, ThemeVariant variant) in Themes)
                {
                    found.ApplyVirtualJoystickStatus(VirtualStatus);
                    Application.Current!.RequestedThemeVariant = variant;
                    AvaloniaRenderThread.Pump();
                    UiDesignRenderTests.RenderWindow(found, 1500, 1000, Path.Combine(render, "page-vjoy-" + theme + ".png"));
                }
            }
            if (!string.IsNullOrWhiteSpace(render))
            {
                foreach ((string theme, ThemeVariant variant) in Themes)
                {
                    Application.Current!.RequestedThemeVariant = variant;
                    foreach ((string page, DeviceCanvasMode mode, bool tables) in new[] { ("bind", DeviceCanvasMode.Bind, false), ("view", DeviceCanvasMode.View, false), ("tables", DeviceCanvasMode.Bind, true) })
                    {
                        vm.CurrentStage = UiStage.Layout;
                        vm.LayoutCalloutsEnabled = tables;
                        vm.LayoutCanvasMode = mode;
                        vm.SelectCalloutInput("JOY_BTN5");
                        AvaloniaRenderThread.Pump();
                        UiDesignRenderTests.RenderWindow(vm, 1600, 1000, Path.Combine(render, "page-layout-" + page + "-" + theme + ".png"));
                    }
                }
            }
            Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
        });
    }

    private static readonly (string, ThemeVariant)[] Themes = [("light", ThemeVariant.Light), ("dark", ThemeVariant.Dark)];

    private static HiddenWindow Fit(MainWindowViewModel vm, Func<Control> make, int width, out double height)
    {
        Control measure = make();
        measure.DataContext = vm;
        using (HiddenWindow sized = HiddenWindow.Create(new Window { DataContext = vm, Content = new Border { Padding = new Thickness(12), Child = measure } }, new Size(width + 24, 3000)))
            height = Math.Clamp(Math.Ceiling(measure.DesiredSize.Height + 24), 60, 3000);
        Control shown = make();
        shown.DataContext = vm;
        return HiddenWindow.Create(new Window { DataContext = vm, Content = new Border { Padding = new Thickness(12), Child = shown } }, new Size(width + 24, height));
    }

    private static void Check(MainWindowViewModel vm, Func<Control> make, int width)
    {
        using HiddenWindow window = Fit(vm, make, width, out double height);
        Control root = window.Page;
        Assert.Empty(LayoutChecks.ClippedTexts(root, width + 24, height).Select(c => LayoutChecks.Describe(c.Text)));
    }

    private static void Render(MainWindowViewModel vm, Func<Control> make, string folder, string name, int width)
    {
        Directory.CreateDirectory(folder);
        foreach ((string theme, ThemeVariant variant) in Themes)
        {
            Application.Current!.RequestedThemeVariant = variant;
            using HiddenWindow window = Fit(vm, make, width, out double height);
            GateRender.Save(window, width + 24, height, 1, Path.Combine(folder, name + "-" + theme + ".png"));
        }
        Application.Current!.RequestedThemeVariant = ThemeVariant.Light;
    }
}
