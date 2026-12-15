using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Media.Imaging;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using JoyPro.Gui.ViewModels;
using JoyPro.Gui.Views;
using Xunit;

namespace JoyPro.Gui.Tests;

// GitHub #16 (2.7.9 tester): a fully bound profile kept the three big setup buttons at the top of the Binds page, and the
// "What it does" peek could not change the relation's actions. Now the buttons show only while something is left to set
// up (always in the page's More menu), and the peek adds (the relation window's search) and removes (the bin, asked
// first) actions without going to Relations.
[SupportedOSPlatform("windows")]
public sealed class BindPeekEditTests
{
    private static string Unique(string name) => name + "-" + Guid.NewGuid().ToString("N")[..8] + ".pr0file";

    [Fact]
    public async Task SetupButtons_HiddenWhenEverythingIsBound_ShownWhileSomethingIsLeft_AlwaysInMore()
    {
        // Chaff and others have no button: the big buttons stay.
        MainWindowViewModel partly = await RelationBuilderTests.CreateVmAsync(new BuilderFakeEngine(), Unique("setup-partly"));
        // Every relation bound: they go (More keeps them).
        BuilderFakeEngine boundFake = new();
        boundFake.BindEverything();
        MainWindowViewModel bound = await RelationBuilderTests.CreateVmAsync(boundFake, Unique("setup-bound"));
        try
        {
            Assert.True(partly.ProfileUnboundCount > 0);
            Assert.True(partly.ShowBindSetupButtons);

            await RelationEditorRealProfileTests.SettleAsync(bound);
            await bound.RefreshBindsCommand.ExecuteAsync(null);
            Assert.True(bound.ProfileRelationCount > 0);
            Assert.Equal(0, bound.ProfileUnboundCount);
            Assert.False(bound.ShowBindSetupButtons);
            Assert.True(bound.ShowAutoTools);
            // The Start page still offers the Setup wizard (the small button next to Your games).
            Assert.True(bound.ShowsSetupWizardButton);

            // A new profile (nothing in it yet): the buttons are there.
            MainWindowViewModel empty = new(new BuilderFakeEngine(), new AxisTuningFakeCapture(), loadPersistedUiSettings: false);
            Assert.Equal(0, empty.ProfileRelationCount);
            Assert.True(empty.ShowBindSetupButtons);

            // The More menu opens the tools (it does not toggle them shut).
            bound.CurrentStage = UiStage.Start;
            bound.StartAutoAssignCommand.Execute(null);
            Assert.True(bound.IsAutoAssignPanelOpen);
            Assert.Equal(UiStage.Binds, bound.CurrentStage);
            bound.StartAutoAssignCommand.Execute(null);
            Assert.True(bound.IsAutoAssignPanelOpen);
            await bound.OpenLayoutPanelCommand.ExecuteAsync(null);
            Assert.True(bound.IsLayoutPanelOpen);
            await bound.OpenLayoutPanelCommand.ExecuteAsync(null);
            Assert.True(bound.IsLayoutPanelOpen);

            // JoyPro 1 relation windows: no automatic tools at all (neither big nor in More).
            partly.RelationWindowsMode = true;
            Assert.False(partly.ShowBindSetupButtons);
            Assert.False(partly.ShowAutoTools);
            partly.RelationWindowsMode = false;
            Assert.True(partly.ShowBindSetupButtons);
        }
        finally
        {
            partly.RelationWindowsMode = false;
            await RelationBuilderTests.SettleAllAsync();
        }
    }

    [Fact]
    public void SetupButtons_BigOnlyWhileSomethingIsLeft_MoreMenuHasAllThree()
    {
        string axaml = File.ReadAllText(Path.Combine(GuiFolder(), "Views", "MainWindow.axaml"));
        int more = axaml.IndexOf("ToolTip.Tip=\"{l:T 'Setup tools, refresh, import and export binds, save'}\"", StringComparison.Ordinal);
        Assert.True(more > 0, "the Binds page's More button");
        int wrap = axaml.LastIndexOf("<WrapPanel", more, StringComparison.Ordinal);
        string bar = axaml[wrap..more];
        string menu = axaml[more..axaml.IndexOf("</MenuFlyout>", more, StringComparison.Ordinal)];
        foreach (string command in new[] { "ToggleAutoAssignPanelCommand", "ToggleLayoutPanelCommand", "OpenSetupWizardCommand" })
        {
            Match big = Regex.Match(bar, "<(?:Toggle)?Button[^>]*Command=\"\\{Binding " + command + "\\}\"[^>]*>", RegexOptions.Singleline);
            Assert.True(big.Success, command + " on the bar");
            Assert.Contains("IsVisible=\"{Binding ShowBindSetupButtons}\"", big.Value);
        }
        foreach (string command in new[] { "StartAutoAssignCommand", "OpenLayoutPanelCommand", "OpenSetupWizardCommand" })
        {
            Match item = Regex.Match(menu, "<MenuItem[^>]*Command=\"\\{Binding " + command + "\\}\"[^>]*>", RegexOptions.Singleline);
            Assert.True(item.Success, command + " in More");
            Assert.Contains("IsVisible=\"{Binding ShowAutoTools}\"", item.Value);
        }
    }

    [Fact]
    public async Task Peek_AddsFromTheSearch_RemovesAfterAsking_IntoTheSelectedRelation()
    {
        BuilderFakeEngine fake = new() { ModelItemChanges = true };
        MainWindowViewModel vm = await RelationBuilderTests.CreateVmAsync(fake, Unique("bind-peek-edit"));
        List<ConfirmRequest> asked = [];
        bool answer = false;
        vm.ConfirmHandler = r =>
        {
            asked.Add(r);
            return Task.FromResult(answer);
        };
        try
        {
            await RelationEditorRealProfileTests.SettleAsync(vm);
            vm.CurrentStage = UiStage.Binds;
            await vm.RefreshBindsCommand.ExecuteAsync(null);
            vm.IsBindPeekOpen = true;
            vm.SelectedBind = vm.Binds.Single(b => b.RelationName == "Flare");
            await RelationBuilderTests.WaitForAsync(() => vm.BindPeekActionCount == 1);

            // Add action...: the relation window's search (every game, button relations get buttons).
            // With nothing typed it lists the relation's suggestions.
            vm.ToggleBindPeekAddCommand.Execute(null);
            Assert.True(vm.ShowBindPeekAdd);
            await RelationBuilderTests.WaitForAsync(() => vm.IsBindPeekSuggesting);
            Assert.NotEmpty(vm.BindPeekSearchResults);
            Assert.Contains(fake.Calls, c => AxisTuningTests.Seq(c, "relations", "suggest", "Flare", "--min", "medium"));
            vm.BindPeekSearchText = "flare";
            await vm.SearchBindPeekActionsCommand.ExecuteAsync(null);
            Assert.Contains("--button", fake.Calls.Last(c => AxisTuningTests.Seq(c, "relations", "search")));
            BuilderSearchResultItem falcon = vm.BindPeekSearchResults.Single(r => r.Game == "FalconBMS");
            await vm.AddBindPeekActionCommand.ExecuteAsync(falcon);
            IReadOnlyList<string> add = fake.Calls.Last(c => AxisTuningTests.Seq(c, "relations", "item", "add"));
            Assert.True(AxisTuningTests.Seq(add, "add", "Flare", "--node"));
            Assert.StartsWith("FalconBMS:SimCMSUp", add[add.ToList().IndexOf("--node") + 1]);
            await RelationBuilderTests.WaitForAsync(() => vm.BindPeekActionCount == 2);
            Assert.Equal(2, vm.BindPeekActionCount);
            Assert.DoesNotContain(falcon, vm.BindPeekSearchResults);
            Assert.Contains("Ctrl+Z", vm.BindPeekAddStatus);
            Assert.Equal("Flare", vm.SelectedBind?.RelationName);

            // The bin asks, naming the action and the relation; No keeps it (the engine is not asked).
            BindPeekAction added = vm.BindPeekGroups.SelectMany(g => g.Actions).Single(a => a.Game == "FalconBMS");
            await vm.RemoveBindPeekActionCommand.ExecuteAsync(added);
            ConfirmRequest question = Assert.Single(asked);
            Assert.Equal("Remove the action '" + added.Title + "' from 'Flare'?", question.Title);
            Assert.Contains("Ctrl+Z", question.Message);
            Assert.True(question.IsDelete);
            Assert.DoesNotContain(fake.Calls, c => AxisTuningTests.Seq(c, "relations", "item", "remove"));
            Assert.Equal(2, vm.BindPeekActionCount);

            // Yes: it goes, and the peek shows the relation without it.
            answer = true;
            await vm.RemoveBindPeekActionCommand.ExecuteAsync(added);
            IReadOnlyList<string> remove = fake.Calls.Last(c => AxisTuningTests.Seq(c, "relations", "item", "remove"));
            Assert.True(AxisTuningTests.Seq(remove, "remove", "Flare", "--node"));
            Assert.StartsWith("FalconBMS:SimCMSUp", remove[remove.ToList().IndexOf("--node") + 1]);
            await RelationBuilderTests.WaitForAsync(() => vm.BindPeekActionCount == 1);
            Assert.Equal(1, vm.BindPeekActionCount);

            // Another row: the open search follows it and adds there, not to the relation before.
            vm.SelectedBind = vm.Binds.Single(b => b.RelationName == "Chaff");
            await RelationBuilderTests.WaitForAsync(() => vm.BindPeekSearchResults.Count > 0 && !vm.IsBindPeekSearching);
            await vm.AddBindPeekActionCommand.ExecuteAsync(vm.BindPeekSearchResults.First(r => r.Game == "WarThunder"));
            IReadOnlyList<string> toChaff = fake.Calls.Last(c => AxisTuningTests.Seq(c, "relations", "item", "add"));
            Assert.True(AxisTuningTests.Seq(toChaff, "add", "Chaff", "--node"));
            await RelationBuilderTests.WaitForAsync(() => vm.BindPeekActionCount == 2);
            Assert.Contains(vm.BindPeekGroups, g => g.Game == "WarThunder");

            // Close: the search goes away and forgets its hits.
            vm.ToggleBindPeekAddCommand.Execute(null);
            Assert.False(vm.ShowBindPeekAdd);
            Assert.Empty(vm.BindPeekSearchResults);
        }
        finally
        {
            await RelationBuilderTests.SettleAllAsync();
        }
    }

    [Fact]
    public void PeekRemove_ShowsTheBin_AndAWord()
    {
        string axaml = File.ReadAllText(Path.Combine(GuiFolder(), "Views", "MainWindow.axaml"));
        Match remove = Regex.Match(axaml, "<Button[^>]*Command=\"\\{Binding #RootWindow.DataContext.RemoveBindPeekActionCommand\\}\"[^>]*>", RegexOptions.Singleline);
        Assert.True(remove.Success);
        string start = axaml[..remove.Index];
        string tag = axaml[start.LastIndexOf("<Button", StringComparison.Ordinal)..(remove.Index + remove.Length)];
        Assert.Contains("Icon.Delete", tag);
        Assert.Contains("Content=\"{l:T 'Remove'}\"", tag);
    }

    private static string GuiFolder()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "JoyPro.sln")))
            dir = dir.Parent;
        return Path.Combine(dir!.FullName, "gui", "JoyPro.Gui");
    }
}

// The peek with the real engine: a removed action comes back with Undo, an added one lands in the selected relation only.
// Renders for a look by hand (JOYPRO_BINDPEEK_OUT): the Binds page fully bound with the peek and its search open, and with
// a relation left unbound (the setup buttons back).
[SupportedOSPlatform("windows")]
[Collection("ProcessEnvironment")]
public sealed class BindPeekEditRealEngineTests
{
    private const string Panel = "Test Panel #2 {03725130-D2C1-11F0-8003-444553540000}";

    [Fact]
    public async Task PeekRemove_UndoBringsItBack_AddGoesIntoTheSelectedRelation()
    {
        string? engine = FindEngine();
        if (engine == null)
            return;
        using Folder folder = new();
        string profile = folder.Profile();
        Engine(engine, folder, "--profile", profile, "relations", "add", "Parking brake", "--button", "--node", "MSFS2024:KEY_PARKING_BRAKES",
            "--node", "MSFS2024:KEY_MASTER_WARNING_TOGGLE", "--device", Panel, "--input", "JOY_BTN1");
        Engine(engine, folder, "--profile", profile, "relations", "add", "Canopy", "--button", "--node", "MSFS2024:KEY_TOGGLE_AIRCRAFT_EXIT",
            "--device", Panel, "--input", "JOY_BTN2");
        MainWindowViewModel vm = folder.Vm(engine, profile);
        List<ConfirmRequest> asked = [];
        vm.ConfirmHandler = r =>
        {
            asked.Add(r);
            return Task.FromResult(true);
        };
        await vm.RefreshRelationsCommand.ExecuteAsync(null);
        await vm.RefreshBindsCommand.ExecuteAsync(null);
        Assert.False(vm.ShowBindSetupButtons);
        vm.CurrentStage = UiStage.Binds;
        await Idle(vm);
        vm.IsBindPeekOpen = true;
        vm.SelectedBind = vm.Binds.Single(b => b.RelationName == "Parking brake");
        await WaitLong(() => vm.BindPeekActionCount == 2);
        Assert.Equal(2, vm.BindPeekActionCount);

        BindPeekAction warning = vm.BindPeekGroups.SelectMany(g => g.Actions).Single(a => a.Id == "KEY_MASTER_WARNING_TOGGLE");
        await vm.RemoveBindPeekActionCommand.ExecuteAsync(warning);
        Assert.StartsWith("Remove the action", Assert.Single(asked).Title);
        Assert.Contains("Parking brake", asked[0].Title);
        await WaitLong(() => vm.BindPeekActionCount == 1);
        Assert.Equal(1, vm.BindPeekActionCount);
        Assert.DoesNotContain(vm.BindPeekGroups.SelectMany(g => g.Actions), a => a.Id == "KEY_MASTER_WARNING_TOGGLE");

        // Ctrl+Z: the action is back, in the profile and in the peek.
        await vm.UndoLastChangeCommand.ExecuteAsync(null);
        await Idle(vm);
        await WaitLong(() => vm.BindPeekActionCount == 2);
        Assert.Equal(2, vm.BindPeekActionCount);
        Assert.Contains(vm.BindPeekGroups.SelectMany(g => g.Actions), a => a.Id == "KEY_MASTER_WARNING_TOGGLE");
        Assert.Equal("Parking brake", vm.SelectedBind?.RelationName);

        // Add: into the selected row's relation, the other relation stays as it was.
        await vm.AddBindPeekActionCommand.ExecuteAsync(new BuilderSearchResultItem("MSFS2024", "KEY_GEAR_TOGGLE", "Gear Toggle", string.Empty, false, ["MSFS2024"], [], string.Empty));
        await WaitLong(() => vm.BindPeekActionCount == 3);
        Assert.Equal(3, vm.BindPeekActionCount);
        string parking = Engine(engine, folder, "--profile", profile, "relations", "show", "Parking brake", "--text");
        string canopy = Engine(engine, folder, "--profile", profile, "relations", "show", "Canopy", "--text");
        Assert.Contains("KEY_GEAR_TOGGLE", parking);
        Assert.DoesNotContain("KEY_GEAR_TOGGLE", canopy);
        Assert.Single(Regex.Matches(canopy, "id="));
    }

    // The control first (GitHub #16, 2.7.13): a pressed control nothing is bound to gets a card; Add makes the relation
    // on it. A bound control closes the card, unless the user searches in it.
    [Fact]
    public async Task FreeControl_AddMakesTheRelationOnIt_UndoTakesItBack()
    {
        string? engine = FindEngine();
        if (engine == null)
            return;
        using Folder folder = new();
        string profile = folder.Profile();
        Engine(engine, folder, "--profile", profile, "relations", "add", "Canopy", "--button", "--node", "MSFS2024:KEY_TOGGLE_AIRCRAFT_EXIT",
            "--device", Panel, "--input", "JOY_BTN2");
        MainWindowViewModel vm = folder.Vm(engine, profile);
        await vm.RefreshRelationsCommand.ExecuteAsync(null);
        await vm.RefreshBindsCommand.ExecuteAsync(null);
        vm.CurrentStage = UiStage.Binds;
        await Idle(vm);

        vm.FollowInput(Panel, "JOY_BTN7");
        Assert.True(vm.ShowIdleInputCard);
        Assert.Contains("nothing bound", vm.IdleInputTitle);
        // A bound control: the card goes and its row is selected.
        vm.FollowInput(Panel, "JOY_BTN2");
        Assert.False(vm.ShowIdleInputCard);
        Assert.Equal("Canopy", vm.SelectedBind?.RelationName);

        vm.FollowInput(Panel, "JOY_BTN7");
        vm.IdleInputSearchText = "gear";
        // While searching, a touched bound control does not take the card away.
        vm.FollowInput(Panel, "JOY_BTN2");
        Assert.True(vm.ShowIdleInputCard);
        BuilderSearchResultItem gear = new("MSFS2024", "KEY_GEAR_TOGGLE", "Gear Toggle", string.Empty, false, ["MSFS2024"], [], string.Empty);
        await vm.AddIdleInputActionCommand.ExecuteAsync(gear);
        Assert.False(vm.ShowIdleInputCard);
        Assert.Equal("Gear Toggle", vm.SelectedBind?.RelationName);
        Assert.Equal("JOY_BTN7", vm.SelectedBind?.Input);
        string made = Engine(engine, folder, "--profile", profile, "relations", "show", "Gear Toggle", "--text");
        Assert.Contains("KEY_GEAR_TOGGLE", made);

        await vm.UndoLastChangeCommand.ExecuteAsync(null);
        await Idle(vm);
        Assert.DoesNotContain(vm.Binds, b => b.RelationName == "Gear Toggle");
    }

    [Fact]
    public void Render_BindsPage_FullyBound_PeekWithSearch_AndUnbound()
    {
        string? outDir = Environment.GetEnvironmentVariable("JOYPRO_BINDPEEK_OUT");
        if (string.IsNullOrWhiteSpace(outDir))
            return;
        Directory.CreateDirectory(outDir);
        AvaloniaRenderThread.Run(() =>
        {
            BuilderFakeEngine fake = new() { ModelItemChanges = true };
            fake.BindEverything();
            MainWindowViewModel vm = AvaloniaRenderThread.Wait(RelationBuilderTests.CreateVmAsync(fake, "bind-peek-render-" + Guid.NewGuid().ToString("N")[..8] + ".pr0file"));
            AvaloniaRenderThread.Wait(RelationEditorRealProfileTests.SettleAsync(vm));
            using (HiddenWindow main = HiddenWindow.Create(new MainWindow { DataContext = vm }, new Size(1400, 1000)))
            {
                vm.CurrentStage = UiStage.Binds;
                AvaloniaRenderThread.Wait(vm.RefreshBindsCommand.ExecuteAsync(null));
                vm.IsBindPeekOpen = true;
                vm.SelectedBind = vm.Binds.Single(b => b.RelationName == "Flare");
                AvaloniaRenderThread.Wait(RelationBuilderTests.WaitForAsync(() => vm.BindPeekActionCount == 1));
                main.Settle();
                Save(main.Render(), Path.Combine(outDir, "binds-fully-bound.png"));

                vm.ToggleBindPeekAddCommand.Execute(null);
                vm.BindPeekSearchText = "flare";
                AvaloniaRenderThread.Wait(vm.SearchBindPeekActionsCommand.ExecuteAsync(null));
                AvaloniaRenderThread.Wait(vm.AddBindPeekActionCommand.ExecuteAsync(vm.BindPeekSearchResults.Single(r => r.Game == "FalconBMS")));
                AvaloniaRenderThread.Wait(RelationBuilderTests.WaitForAsync(() => vm.BindPeekActionCount == 2));
                main.Settle();
                Save(main.Render(), Path.Combine(outDir, "binds-peek-add.png"));

                vm.ToggleBindPeekAddCommand.Execute(null);
                vm.BindPeekSearchText = string.Empty;
                vm.ToggleBindPeekAddCommand.Execute(null);
                AvaloniaRenderThread.Wait(RelationBuilderTests.WaitForAsync(() => vm.BindPeekSearchResults.Count > 0 && !vm.IsBindPeekSearching));
                vm.FollowInput("Panel {03725130-D2C1-11F0-8003-444553540000}", "JOY_BTN77");
                vm.IdleInputSearchText = "flare";
                AvaloniaRenderThread.Wait(vm.SearchIdleInputCommand.ExecuteAsync(null));
                main.Settle();
                Save(main.Render(), Path.Combine(outDir, "binds-free-control.png"));
            }

            MainWindowViewModel partly = AvaloniaRenderThread.Wait(RelationBuilderTests.CreateVmAsync(new BuilderFakeEngine(), "bind-peek-render-" + Guid.NewGuid().ToString("N")[..8] + ".pr0file"));
            AvaloniaRenderThread.Wait(RelationEditorRealProfileTests.SettleAsync(partly));
            using HiddenWindow second = HiddenWindow.Create(new MainWindow { DataContext = partly }, new Size(1400, 1000));
            partly.CurrentStage = UiStage.Binds;
            AvaloniaRenderThread.Wait(partly.RefreshBindsCommand.ExecuteAsync(null));
            partly.SelectedBind = partly.Binds.Single(b => b.RelationName == "Flare");
            AvaloniaRenderThread.Wait(RelationBuilderTests.WaitForAsync(() => partly.BindPeekActionCount == 1));
            second.Settle();
            Save(second.Render(), Path.Combine(outDir, "binds-unbound-left.png"));
        });
    }

    private static void Save(RenderTargetBitmap bitmap, string file)
    {
        using (bitmap)
            bitmap.Save(file);
    }

    // The real engine starts a process per command: more time than the fake's waits.
    private static async Task WaitLong(Func<bool> condition)
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (!condition() && watch.Elapsed < TimeSpan.FromSeconds(30))
            await Task.Delay(50);
        Assert.True(condition(), "waited 30 s");
    }

    private static async Task Idle(MainWindowViewModel vm)
    {
        Stopwatch watch = Stopwatch.StartNew();
        await Task.Delay(50);
        while (vm.IsBusy && watch.Elapsed < TimeSpan.FromSeconds(30))
            await Task.Delay(50);
    }

    private static string? FindEngine()
    {
        if (Environment.GetEnvironmentVariable("JOYPRO_TEST_ENGINE") is { Length: > 0 } other)
            return File.Exists(other) ? other : null;
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "JoyPro.sln")))
            dir = dir.Parent;
        string? path = dir == null ? null : Path.Combine(dir.FullName, "engine", "bin", "x64", TestEngine.Configuration, "engine.exe");
        return path != null && File.Exists(path) ? path : null;
    }

    private static string Engine(string engine, Folder folder, params string[] args)
    {
        ProcessStartInfo info = new(engine) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (string arg in args)
            info.ArgumentList.Add(arg);
        info.Environment["JOYPRO_DATA_DIR"] = folder.Data;
        info.Environment["JOYPRO_ENGINE_SERVER"] = "off";
        info.Environment["JOYPRO_TEST_IGNORE_RUNNING_GAMES"] = "1";
        using Process process = Process.Start(info)!;
        string output = process.StandardOutput.ReadToEnd();
        string error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, "engine " + string.Join(" ", args) + " failed: " + output + error);
        return output;
    }

    private sealed class Folder : IDisposable
    {
        private readonly Dictionary<string, string?> previous = new();

        public Folder()
        {
            Root = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "bindpeek-" + Guid.NewGuid().ToString("N"));
            Data = Path.Combine(Root, "data");
            Directory.CreateDirectory(Data);
            foreach ((string name, string value) in new[] { ("JOYPRO_DATA_DIR", Data), ("JOYPRO_ENGINE_SERVER", "off"), ("JOYPRO_TEST_IGNORE_RUNNING_GAMES", "1") })
            {
                previous[name] = Environment.GetEnvironmentVariable(name);
                Environment.SetEnvironmentVariable(name, value);
            }
        }

        public string Root { get; }

        public string Data { get; }

        public string Profile() => Path.Combine(Root, "test.pr0file");

        public MainWindowViewModel Vm(string engine, string profile) =>
            new(new EngineCliClient(), new AxisTuningFakeCapture(), loadPersistedUiSettings: false) { EnginePath = engine, ProfilePath = profile };

        public void Dispose()
        {
            foreach ((string name, string? value) in previous)
                Environment.SetEnvironmentVariable(name, value);
            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch (Exception)
            {
                // A file still open: the temp folder is cleaned later.
            }
        }
    }
}
