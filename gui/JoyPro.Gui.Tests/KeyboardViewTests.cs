using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using JoyPro.DeviceReference;
using JoyPro.Gui.Localization;
using JoyPro.Gui.Models;
using JoyPro.Gui.ViewModels;
using Xunit;

namespace JoyPro.Gui.Tests;

// The keyboard and the mouse on the Layout page: picked like a device, filters, modifier buttons, binding, cheat sheets.
[SupportedOSPlatform("windows")]
public sealed class KeyboardViewTests
{
    private static string Work() => Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "keyboard-" + Guid.NewGuid().ToString("N"));

    private static void Run(Func<MainWindowViewModel, KeyboardFakeEngine, Task> test, Services.IGameKeySource? games = null) => AvaloniaRenderThread.Run(() =>
    {
        (MainWindowViewModel vm, KeyboardFakeEngine engine) = AvaloniaRenderThread.Wait(KeyboardFakeEngine.LoadAsync(Work(), games));
        try
        {
            vm.ShowKeyboardOrMouseCommand.Execute("Keyboard");
            vm.KeyboardOverview.LoadSettings("full", "us", "auto", false);
            AvaloniaRenderThread.Wait(test(vm, engine));
        }
        finally
        {
            vm.StopGameConfigWatcher();
        }
    });

    private static KeyCell Cell(MainWindowViewModel vm, string key) => vm.KeyboardOverview.Drawn(false).Cells.Single(c => c.Part.Id == key);

    [Fact]
    public void TheKeyboardIsPickedLikeADevice() => Run((vm, _) =>
    {
        Assert.True(vm.IsKeyboardPicked && !vm.IsMousePicked && !vm.LayoutShowsDevicePicture);
        Assert.Null(vm.SelectedLayoutSuggestion);
        Assert.Equal("Cockpit view", Cell(vm, "F1").Text);
        // Every spelling of a key lands on its key.
        Assert.Equal("Center view", Cell(vm, "NumberPad5").Text);
        Assert.Equal("View left", Cell(vm, "NumberPad4").Text);
        vm.ShowKeyboardOrMouseCommand.Execute("Mouse");
        Assert.True(vm.IsMousePicked);
        Assert.Equal("Look around", Cell(vm, "MOUSE_BTN3").Text);
        // A stick picked: its picture again.
        vm.SelectedLayoutSuggestion = vm.LayoutSuggestions[0];
        Assert.True(vm.LayoutShowsDevicePicture && !vm.IsKeyboardPicked && !vm.IsMousePicked);
        return Task.CompletedTask;
    });

    [Fact]
    public void WithoutTheKeyboardNothingIsMade() => AvaloniaRenderThread.Run(() =>
    {
        (MainWindowViewModel vm, _) = AvaloniaRenderThread.Wait(KeyboardFakeEngine.LoadAsync(Work()));
        Assert.Null(vm.KeyboardPage);
        Assert.True(vm.LayoutShowsDevicePicture);
        vm.StopGameConfigWatcher();
    });

    [Fact]
    public void GamesFreeKeysGroupsAndSearchMarkThem() => Run((vm, _) =>
    {
        KeyboardViewModel view = vm.KeyboardOverview;
        Assert.Equal(KeyState.Profile, Cell(vm, "X").State);
        view.Filter.LoadState(new ListFilterState { Planes = ["DCS|A-10C"] });
        // Star Citizen's and the F-16's keys are free in the A-10C.
        Assert.Equal(KeyState.Free, Cell(vm, "X").State);
        Assert.Equal(KeyState.Free, Cell(vm, "M").State);
        Assert.Equal(KeyState.Profile, Cell(vm, "T").State);
        view.Filter.LoadState(new ListFilterState { Groups = ["Sensors"] });
        Assert.False(Cell(vm, "T").Dim);
        Assert.True(Cell(vm, "M").Dim && Cell(vm, "M").State == KeyState.Profile);
        view.Filter.LoadState(new ListFilterState());
        view.SearchText = "canopy";
        Assert.False(Cell(vm, "C").Dim);
        Assert.True(Cell(vm, "M").Dim);
        // A key's own name finds it too.
        view.SearchText = "F5";
        Assert.False(Cell(vm, "F5").Dim);
        Assert.True(Cell(vm, "F6").Dim);
        // The free keys step back while the search finds something, not when it finds nothing.
        Assert.True(Cell(vm, "S").Dim);
        view.SearchText = "nothing is called this";
        Assert.True(Cell(vm, "F5").Dim && !Cell(vm, "S").Dim);
        return Task.CompletedTask;
    });

    [Fact]
    public void TheButtonsShowOneCombination() => Run((vm, _) =>
    {
        KeyboardViewModel view = vm.KeyboardOverview;
        Assert.Equal(["Ctrl", "Shift", "Alt", "Shift A"], view.Slots.Select(s => s.Slot));
        Assert.True(view.IsPlain);
        Assert.Equal(("TMS up", 4), (Cell(vm, "T").Text, Cell(vm, "T").More));
        view.Slots[0].ToggleCommand.Execute(null);
        Assert.False(view.IsPlain);
        Assert.Equal("Targeting pod power", Cell(vm, "T").Text);
        Assert.True(Cell(vm, "LeftControl").Held);
        view.Slots[0].ToggleCommand.Execute(null);
        view.Slots[3].ToggleCommand.Execute(null);
        Assert.Equal("SPI slew up", Cell(vm, "T").Text);
        view.ShowEveryCombinationCommand.Execute(null);
        Assert.True(view.ShowsAll && view.Slots.All(s => !s.IsOn));
        Assert.Equal(5, Cell(vm, "T").Uses.Count);
        // A click on another combination of the selected key shows that one.
        view.ShowPlainCommand.Execute(null);
        view.Select("T");
        Assert.Equal("TMS up", Assert.Single(view.Rows).Title);
        Assert.Equal(4, view.OtherRows.Count);
        view.ShowCombinationCommand.Execute(view.OtherRows.First(r => r.Title == "Uncage seeker"));
        Assert.Equal("Uncage seeker", Assert.Single(view.Rows).Title);
        Assert.True(view.Slots[2].IsOn);
        return Task.CompletedTask;
    });

    [Fact]
    public void TheGamesOwnKeysAreAskedForThePickedAircraft()
    {
        FakeGameKeys games = new();
        Run((vm, _) =>
        {
            KeyboardViewModel view = vm.KeyboardOverview;
            Assert.Empty(games.Asked);
            Assert.True(view.HasGameHint && !view.ShowsGameKeys);
            KeyboardViewRenderTests.F16(vm);
            Assert.Equal(["DCS|F-16C_50"], games.Asked);
            Assert.True(view.ShowsGameKeys && !view.HasGameHint);
            Assert.Equal(KeyState.Game, Cell(vm, "F4").State);
            Assert.Equal(KeyState.Conflict, Cell(vm, "G").State);
            Assert.Equal(KeyState.Profile, Cell(vm, "F1").State);
            view.Select("G");
            Assert.Equal(["TMS down", "Landing gear"], view.Rows.Select(r => r.Title));
            Assert.All(view.Rows, r => Assert.True(r.IsConflict));
            Assert.Contains("Landing gear", view.TipOf("G"), StringComparison.Ordinal);
            // The search finds the game's own actions too.
            view.SearchText = "chase";
            Assert.True(!Cell(vm, "F4").Dim && Cell(vm, "F8").Dim && Cell(vm, "F1").Dim);
            view.SearchText = string.Empty;
            view.Filter.LoadState(new ListFilterState());
            Assert.Equal(KeyState.Free, Cell(vm, "F4").State);
            return Task.CompletedTask;
        }, games);
    }

    [Fact]
    public void TheEnginesAnswerShowsTheConflictsTheCheckNames()
    {
        List<string> asked = [];
        // G: Landing gear and TMS down meet, the export keeps the game's key; F1 is the relation's own bind; the Lights on
        // F2 belong to another part of the game (the check names no conflict).
        const string answer = """
            {"Game":"DCS","GameName":"DCS World","Missing":"","Uses":[
            {"Action":"d1","Title":"Landing gear","Device":"Keyboard","Input":"G","Modifiers":[],"Aircraft":"F-16C_50","Context":"","IsDefault":true,"Relation":"","Conflicts":["TMS down"],"Effect":"keep","MoveTo":""},
            {"Action":"d1","Title":"Landing gear","Device":"Keyboard","Input":"G","Modifiers":[],"Aircraft":"A-10C","Context":"","IsDefault":true,"Relation":"","Conflicts":["TMS down"],"Effect":"keep","MoveTo":""},
            {"Action":"d2","Title":"F1 view","Device":"Keyboard","Input":"F1","Modifiers":[],"Aircraft":"F-16C_50","Context":"","IsDefault":true,"Relation":"Cockpit view","Conflicts":[],"Effect":"","MoveTo":""},
            {"Action":"d3","Title":"Lights","Device":"Keyboard","Input":"F2","Modifiers":[],"Aircraft":"F-16C_50","Context":"Menu","IsDefault":true,"Relation":"","Conflicts":[],"Effect":"","MoveTo":""},
            {"Action":"d4","Title":"Click","Device":"Mouse","Input":"MOUSE_BTN1","Modifiers":["LeftShift"],"Aircraft":"F-16C_50","Context":"","IsDefault":true,"Relation":"","Conflicts":[],"Effect":"","MoveTo":""}]}
            """;
        Services.EngineGameKeySource source = new((game, planes) =>
        {
            asked.Add(game + ":" + string.Join(",", planes));
            return Task.FromResult(answer);
        });
        Run((vm, _) =>
        {
            KeyboardViewModel view = vm.KeyboardOverview;
            Assert.Empty(asked);
            KeyboardViewRenderTests.F16(vm);
            Assert.Equal(["DCS:F-16C_50"], asked);
            Assert.Equal(KeyState.Conflict, Cell(vm, "G").State);
            Assert.Equal(KeyState.Profile, Cell(vm, "F1").State);
            Assert.Equal(KeyState.Profile, Cell(vm, "F2").State);
            view.Select("G");
            KeyboardUseRow gear = view.Rows.Single(r => r.Title == "Landing gear");
            Assert.True(gear.IsConflict && gear.HasEffect);
            Assert.Contains("F-16C_50, A-10C", gear.Aircraft, StringComparison.Ordinal);
            Assert.Equal("The game keeps the key, your bind is not written.", gear.EffectText);
            view.Select("F1");
            Assert.Single(view.Rows);   // the game's key is the bind itself
            // Another page: nothing is read; back on the page it is read once.
            vm.CurrentStage = UiStage.Export;
            view.ForgetGameKeys();
            Assert.Single(asked);
            vm.CurrentStage = UiStage.Layout;
            Assert.Equal(2, asked.Count);
            vm.ShowKeyboardOrMouseCommand.Execute("Mouse");
            view.ShowsAll = true;
            Assert.Equal("Click", Assert.Single(Cell(vm, "MOUSE_BTN1").Game).Title);
            return Task.CompletedTask;
        }, source);
    }

    [Fact]
    public void AFreeKeyIsBoundWithTheListOfThePage() => Run(async (vm, engine) =>
    {
        KeyboardViewModel view = vm.KeyboardOverview;
        view.Select("S");
        Assert.Contains("Flaps down", vm.LayoutBindCandidates);
        Assert.DoesNotContain("Pitch", vm.LayoutBindCandidates);
        Assert.True(string.IsNullOrEmpty(vm.SelectedLayoutBindCandidate));
        vm.SelectedLayoutBindCandidate = "Flaps down";
        Assert.True(vm.KeyboardPickIsNew && !vm.KeyboardPickIsElsewhere);
        await vm.BindSelectedLayoutMarkerCommand.ExecuteAsync(null);
        Assert.Equal(["binds", "set", "Flaps down", "--device", "Keyboard", "--input", "S", "--clear-modifiers"], Assert.Single(engine.Changes));
        Assert.Equal("Flaps down", Cell(vm, "S").Text);
        Assert.True(vm.VisualAssignPickIsHere);
        // With Ctrl held, before the profile has such a modifier: the key itself.
        engine.Rows.RemoveAll(r => r.Binds.Any(b => b.Mods.Contains("LCtrl") || b.Mods.Contains("RCtrl")));
        await vm.RefreshBindsCommand.ExecuteAsync(null);
        await vm.RefreshModifiersCommand.ExecuteAsync(null);
        engine.Changes.Clear();
        view.Slots[0].ToggleCommand.Execute(null);
        vm.SelectedLayoutBindCandidate = "Canopy";
        Assert.True(vm.KeyboardPickIsElsewhere);
        await vm.BindSelectedLayoutMarkerCommand.ExecuteAsync(null);
        Assert.Equal(["--clear-modifiers", "--modifier", "LCtrl§Keyboard§LCtrl§False"], engine.Changes[^1][^3..]);
        Assert.Equal("Canopy", Cell(vm, "S").Text);
    });

    [Fact]
    public void AKeyJoinsARelationThatKeepsItsStick() => Run(async (vm, engine) =>
    {
        vm.KeyboardOverview.Select("S");
        vm.SelectedLayoutBindCandidate = "Landing gear";
        Assert.True(vm.KeyboardPickIsElsewhere);
        Assert.Contains("Landing gear", vm.KeyboardBindNote, StringComparison.Ordinal);
        await vm.AddKeyToRelationCommand.ExecuteAsync(null);
        KeyboardFakeEngine.Row gear = engine.Rows.First(r => r.Name == "Landing gear");
        Assert.Equal(["JOY_BTN8", "S"], gear.Binds.Select(b => b.Input));
        // The key was picked without modifiers: it has none, though the button has one.
        Assert.Empty(gear.Binds[1].Mods);
        Assert.Equal("Landing gear", Cell(vm, "S").Text);
    });

    [Fact]
    public void UnbindTakesTheKeyAndLeavesTheStick() => Run(async (vm, engine) =>
    {
        vm.KeyboardOverview.Select("Q");
        Assert.True(vm.VisualAssignTargetIsBound);
        await vm.FreeSelectedLayoutMarkerCommand.ExecuteAsync(null);
        Assert.Equal(["binds", "extra", "remove", "Countermeasures dispense", "2"], Assert.Single(engine.Changes));
        Assert.Equal("JOY_BTN14", Assert.Single(engine.Rows.First(r => r.Name == "Countermeasures dispense").Binds).Input);
        Assert.Equal(KeyState.Free, Cell(vm, "Q").State);
    });

    [Fact]
    public void TheMouseMovementTakesAxes() => Run((vm, _) =>
    {
        vm.ShowKeyboardOrMouseCommand.Execute("Mouse");
        vm.KeyboardOverview.Select("MOUSE_X");
        Assert.Contains("Pitch", vm.LayoutBindCandidates);
        Assert.DoesNotContain("Canopy", vm.LayoutBindCandidates);
        vm.KeyboardOverview.Select("MOUSE_BTN5");
        Assert.Contains("Canopy", vm.LayoutBindCandidates);
        return Task.CompletedTask;
    });

    [Fact]
    public void SizeLabelsAndFiltersAreRemembered() => Run((vm, _) =>
    {
        KeyboardViewModel view = vm.KeyboardOverview;
        view.SelectedSize = view.SizeChoices.First(c => c.Id == "75");
        view.SelectedLayout = view.LayoutChoices.First(c => c.Id == "de");
        view.SelectedShape = view.ShapeChoices.First(c => c.Id == "ansi");
        // A box without its list (its flyout closes) changes nothing.
        view.SelectedSize = null;
        view.SelectedLayout = null;
        view.SelectedShape = null;
        List<string> args = [];
        Assert.True(vm.AddKeyboardSheet(args, "Keyboard"));
        Assert.Equal(["--device", "Keyboard", "--keyboard-size", "75", "--keyboard-labels", "de", "--keyboard-shape", "ansi"], args);
        Assert.False(vm.AddKeyboardSheet(args, "Stick"));
        KeyboardViewRenderTests.F16(vm);
        Assert.Equal(["DCS|F-16C_50"], vm.ListPrefs.Filters["keyboard"].Planes);
        Assert.True(view.HasMissing);
        view.ShowFullSizeCommand.Execute(null);
        Assert.False(view.HasMissing);
        return Task.CompletedTask;
    });

    [Fact]
    public void ThePictureIsSaved() => Run((vm, _) =>
    {
        string file = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", Guid.NewGuid().ToString("N") + ".png");
        KeyboardViewRenderTests.F16(vm);
        Assert.Equal("Keyboard · F-16C_50", vm.KeyboardPictureHeading());
        vm.SaveKeyboardPicture(file, false);
        using (Bitmap picture = new(file))
            Assert.True(picture.PixelSize.Width > 2500 && picture.PixelSize.Height > 900);
        File.Delete(file);
        return Task.CompletedTask;
    });
}
