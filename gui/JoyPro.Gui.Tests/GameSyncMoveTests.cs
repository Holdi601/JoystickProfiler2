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
using Avalonia.VisualTree;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using JoyPro.Gui.ViewModels;
using JoyPro.Gui.Views;
using Xunit;

namespace JoyPro.Gui.Tests;

// 2.7.17 (docs/sync-watcher.md): a bind moved in the game (same aircraft, same action, another input) is one "moved"
// line that asks whether the whole relation that had the old input moves along (every aircraft and game of it) or only
// this aircraft leaves it. Fake engine, temp folders, hidden render root; no real engine, game or user folder.
[SupportedOSPlatform("windows")]
[Collection("TrayMode")]
public sealed class GameSyncMoveTests : IDisposable
{
    private readonly string temp = Path.Combine(Path.GetTempPath(), "joypro-sync-move-" + Guid.NewGuid().ToString("N"));

    public GameSyncMoveTests()
    {
        Directory.CreateDirectory(Path.Combine(temp, "dcs"));
        Directory.CreateDirectory(Path.Combine(temp, "wt"));
    }

    public void Dispose()
    {
        try { Directory.Delete(temp, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static GameSyncMove Move(string scope = "relation", string onlyTarget = "new", bool single = false, string[]? kept = null, GameSyncMoveConflict[]? conflicts = null) =>
        new("Gear", "F-16C_50", "Stick JOY_BTN5", "Stick JOY_BTN7", single ? ["relation"] : ["relation", "only"], scope, onlyTarget,
            single ? [] : ["FA-18C_hornet", "War Thunder"], kept ?? [], conflicts ?? []);

    [Fact]
    public void WholeRelationPreselected_SendsRelation_OnlySendsWhereItGoes()
    {
        GameSyncChangeItem item = new("m1", "moved", "F-16C_50: Gear moved from Stick JOY_BTN5 to Stick JOY_BTN7", ["Gear", "Hook"], "Gear", "Landing gear",
            Move(onlyTarget: "Hook"));
        Assert.Equal("Bind moved", item.KindLabel);
        Assert.True(item.IsMove && item.HasMoveChoice && !item.IsSingleMove);
        Assert.True(item.MoveWholeRelation);
        Assert.False(item.ShowTargets);
        Assert.Equal(("relation", string.Empty), item.Choice());
        // The relation that had the old input is the "whole relation" choice, not a target of "only".
        Assert.Equal(["Hook", GameSyncChangeItem.NewRelationOption, GameSyncChangeItem.IgnoreOption], item.Targets);
        Assert.Equal("Hook", item.SelectedTarget);
        Assert.Equal("The whole relation 'Gear'", item.MoveWholeLabel);
        Assert.Equal("Only F-16C_50", item.MoveOnlyLabel);
        Assert.Contains("FA-18C_hornet, War Thunder move along", item.MoveWholeHint);
        Assert.Contains("stay on Stick JOY_BTN5", item.MoveOnlyHint);

        item.MoveOnlyThis = true;
        Assert.True(item.ShowTargets);
        Assert.Equal(("Hook", string.Empty), item.Choice());
        item.SelectedTarget = GameSyncChangeItem.NewRelationOption;
        Assert.True(item.IsNewRelation);
        Assert.Equal(("new", "Landing gear"), item.Choice());
        item.MoveWholeRelation = true;
        Assert.False(item.IsNewRelation);
        Assert.Equal(("relation", string.Empty), item.Choice());
        item.IsSelected = false;
        Assert.Equal(("ignore", string.Empty), item.Choice());
    }

    [Fact]
    public void OnlyPreselected_WhenOthersStayedOrTheInputIsTaken_SaysWhy()
    {
        GameSyncChangeItem kept = new("m2", "moved", "F-16C_50: Gear moved", ["Gear"], "new", "Landing gear", Move(scope: "only", kept: ["FA-18C_hornet"]));
        Assert.False(kept.MoveWholeRelation);
        Assert.True(kept.ShowTargets && kept.IsNewRelation);
        Assert.Equal(("new", "Landing gear"), kept.Choice());
        Assert.Equal("In the game, FA-18C_hornet did not move along.", kept.MoveKeptText);
        Assert.Equal(string.Empty, kept.MoveConflictText);

        GameSyncChangeItem taken = new("m3", "moved", "F-16C_50: Gear moved", ["Gear", "Hook"], "Hook", "Landing gear",
            Move(scope: "only", onlyTarget: "Hook", conflicts: [new GameSyncMoveConflict("Hook", ["FA-18C_hornet", "A-10C"])]));
        Assert.Equal(("Hook", string.Empty), taken.Choice());
        Assert.Equal("Stick JOY_BTN7 is already used by 'Hook' in FA-18C_hornet, A-10C. Moving the whole relation would bind two relations to it there.", taken.MoveConflictText);
    }

    [Fact]
    public void RelationOnlyThisAircraftUses_HasNoQuestion_MovesTheRelation()
    {
        GameSyncChangeItem item = new("m4", "moved", "Nuclear Option: Fire moved", ["Fire"], "Fire", "Fire", Move(single: true));
        Assert.True(item.IsSingleMove && !item.HasMoveChoice && item.MoveWholeRelation && !item.ShowTargets);
        Assert.Equal("Only F-16C_50 uses 'Gear': the relation moves to Stick JOY_BTN7.", item.MoveWholeHint);
        Assert.Equal(("relation", string.Empty), item.Choice());
    }

    [Fact]
    public void OtherKinds_Unchanged()
    {
        GameSyncChangeItem item = new("c1", "changed-modifiers", "Gear on Stick JOY_BTN5: modifiers none -> Shift", ["Gear", "Gear Shift"], "Gear", "Gear");
        Assert.False(item.IsMove);
        Assert.True(item.ShowTargets);
        Assert.Equal(["Gear", "Gear Shift", GameSyncChangeItem.NewRelationOption, GameSyncChangeItem.IgnoreOption], item.Targets);
        Assert.Equal(("Gear", string.Empty), item.Choice());
    }

    // DCS changed: the F-16's gear moved; engine sync diff's JSON is read into the line, Take over sends "relation" (the
    // preselection) or, after switching to "Only F-16C_50", the relation picked for it.
    private sealed class MoveFakeEngine : IEngineCliClient
    {
        private readonly GameWatchChoiceTests.WatchFakeEngine inner = new();

        public string Folder { get; init; } = string.Empty;

        public List<string> AppliedChoices { get; } = [];

        public const string Diff = "{\"Game\":\"DCS\",\"DisplayName\":\"DCS World\",\"ProfileBinds\":40,\"Changes\":[" +
                                   "{\"Id\":\"m1\",\"Kind\":\"moved\",\"Plane\":\"F-16C_50\",\"PlaneLabel\":\"F-16C_50\",\"Description\":\"F-16C_50: Gear moved from Stick {11111111-2222-3333-4444-5555555555AA} JOY_BTN5 to Stick {11111111-2222-3333-4444-5555555555AA} JOY_BTN7\"," +
                                   "\"Device\":\"Stick {11111111-2222-3333-4444-5555555555AA}\",\"Input\":\"JOY_BTN7\",\"Modifiers\":[],\"OldDevice\":\"Stick {11111111-2222-3333-4444-5555555555AA}\",\"OldInput\":\"JOY_BTN5\",\"OldModifiers\":[]," +
                                   "\"Relations\":[\"Gear\"],\"Candidates\":[\"Gear\",\"Hook\"],\"Suggested\":\"Gear\",\"NewRelationName\":\"Landing gear\",\"MoveScopes\":[\"relation\",\"only\"],\"MoveScope\":\"relation\"," +
                                   "\"OnlyTarget\":\"Hook\",\"MoveAlong\":[\"FA-18C_hornet\"],\"MoveKept\":[],\"MoveConflicts\":[{\"Relation\":\"Pickle\",\"Places\":[\"A-10C\"]}]}]}";

        public async Task<EngineCommandResult> RunAsync(string engineExePath, IReadOnlyList<string> arguments, CancellationToken cancellationToken = default)
        {
            inner.Status = GameWatchChoiceTests.WatchFakeEngine.SyncStatus(Path.Combine(Folder, "dcs"), Path.Combine(Folder, "wt"))
                .Replace("\"Game\":\"DCS\",\"DisplayName\":\"DCS World\",\"Installed\":true,\"Tracked\":true,\"State\":\"unchanged\"",
                         "\"Game\":\"DCS\",\"DisplayName\":\"DCS World\",\"Installed\":true,\"Tracked\":true,\"State\":\"changed\",\"Fingerprint\":\"sha256:move\"");
            EngineCommandResult result = await inner.RunAsync(engineExePath, arguments, cancellationToken);
            string output = result.StandardOutput;
            if (NoviceGuiTests.Seq(arguments, "sync", "diff"))
                output = Diff;
            else if (NoviceGuiTests.Seq(arguments, "sync", "apply"))
            {
                int at = arguments.ToList().IndexOf("--choices");
                AppliedChoices.Add(at >= 0 && at + 1 < arguments.Count && File.Exists(arguments[at + 1]) ? File.ReadAllText(arguments[at + 1]) : "(no choices file)");
                output = "{\"ChangedRelations\":[\"Gear\"],\"NewRelations\":[]}";
            }
            return new EngineCommandResult { ExitCode = 0, Duration = TimeSpan.FromMilliseconds(1), StandardOutput = output, StandardError = string.Empty, Arguments = arguments.ToArray() };
        }
    }

    private static async Task<bool> WaitFor(Func<bool> condition, int ms = 15000)
    {
        for (int i = 0; i < ms / 10 && !condition(); i++)
            await Task.Delay(10);
        return condition();
    }

    [Fact]
    public void DiffJson_IsReadIntoTheMove()
    {
        using JsonDocument doc = JsonDocument.Parse(MoveFakeEngine.Diff);
        JsonElement change = doc.RootElement.GetProperty("Changes")[0];
        GameSyncMove? move = MainWindowViewModel.ReadGameSyncMove(change);
        Assert.NotNull(move);
        Assert.Equal("Gear", move!.Relation);
        Assert.Equal("F-16C_50", move.Place);
        // Device names without the instance GUID, as the pages show them.
        Assert.Equal("Stick JOY_BTN5", move.OldInput);
        Assert.Equal("Stick JOY_BTN7", move.NewInput);
        Assert.Equal(["relation", "only"], move.Scopes);
        Assert.Equal("Hook", move.OnlyTarget);
        Assert.Equal(["FA-18C_hornet"], move.Along);
        Assert.Equal("Pickle", Assert.Single(move.Conflicts).Relation);
        using JsonDocument added = JsonDocument.Parse("{\"Kind\":\"added\",\"Relations\":[]}");
        Assert.Null(MainWindowViewModel.ReadGameSyncMove(added.RootElement));
    }

    [Fact]
    public async Task TakeOver_SendsRelationOrTheOnlyTarget()
    {
        MoveFakeEngine fake = new() { Folder = temp };
        MainWindowViewModel vm = GameWatchChoiceTests.CreateVm(fake, persist: false);
        vm.GameSyncPost = action => action();
        try
        {
            await vm.RefreshGameCardsCommand.ExecuteAsync(null);
            await vm.StartGameConfigWatcherAsync();
            string profile = Path.Combine(temp, "Main.pr0file");
            File.WriteAllText(profile, "{}");
            vm.ProfilePath = profile;
            await vm.LoadProfileCommand.ExecuteAsync(null);
            Assert.True(await WaitFor(() => vm.HasGameSyncChanges), "the move is offered");
            GameSyncChangeItem line = Assert.Single(vm.GameSyncChanges);
            Assert.True(line.IsMove && line.MoveWholeRelation);
            Assert.Contains("'Pickle' in A-10C", line.MoveConflictText);

            await vm.TakeOverGameChangesCommand.ExecuteAsync(null);
            Assert.Equal(("relation", string.Empty), ChoiceOf(Assert.Single(fake.AppliedChoices), "m1"));

            // Offered again (the fake game keeps its change; else Review), this time only the F-16: it goes into the
            // relation on the new input.
            if (!vm.HasGameSyncChanges)
                vm.ReviewGameChangesCommand.Execute(vm.GameCards.First(c => c.GameId == "DCS"));
            Assert.True(await WaitFor(() => vm.HasGameSyncChanges && vm.GameSyncChanges.Count == 1), "offered again");
            vm.GameSyncChanges[0].MoveOnlyThis = true;
            await vm.TakeOverGameChangesCommand.ExecuteAsync(null);
            Assert.Equal(("Hook", string.Empty), ChoiceOf(fake.AppliedChoices[1], "m1"));
        }
        finally
        {
            vm.StopGameConfigWatcher();
        }
    }

    private static (string Target, string Name) ChoiceOf(string json, string id)
    {
        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement c = doc.RootElement.GetProperty("Choices").EnumerateArray().Single(e => e.GetProperty("Id").GetString() == id);
        return (c.GetProperty("Target").GetString()!, c.GetProperty("Name").GetString()!);
    }

    // The dialog offscreen: the two options with what each does, the conflict in red; the relation list only for
    // "Only F-16C_50"; a relation nothing else uses shows one sentence instead of the question.
    [Fact]
    public void Dialog_ShowsBothChoices_ListOnlyForOnlyThisAircraft()
    {
        AvaloniaRenderThread.Run(() =>
        {
            MainWindowViewModel vm = new(new AxisTuningFakeEngine(), new AxisTuningFakeCapture(), loadPersistedUiSettings: false);
            using HiddenWindow main = HiddenWindow.Create(new MainWindow { DataContext = vm }, new Size(1280, 900));
            GameSyncChangeItem move = new("m1", "moved", "F-16C_50: Gear moved from Stick JOY_BTN5 to Stick JOY_BTN7", ["Gear", "Hook"], "Gear", "Landing gear",
                Move(onlyTarget: "Hook", conflicts: [new GameSyncMoveConflict("Pickle", ["A-10C"])]));
            GameSyncChangeItem single = new("m2", "moved", "Nuclear Option: Fire moved from Stick JOY_BTN1 to Stick JOY_BTN2", ["Fire"], "Fire", "Fire",
                new GameSyncMove("Fire", "Nuclear Option", "Stick JOY_BTN1", "Stick JOY_BTN2", ["relation"], "relation", "new", [], [], []));
            vm.GameSyncChanges.Add(move);
            vm.GameSyncChanges.Add(single);
            vm.GameSyncChanges.Add(new GameSyncChangeItem("c1", "added", "F-16C_50: Fire now on Stick JOY_BTN1", [], "new", "Fire"));
            vm.GameSyncTitle = "DCS World: 3 changes made in the game";
            vm.HasGameSyncChanges = true;
            main.Settle();
            main.Snap("game-sync-move-whole.png");

            List<RadioButton> radios = main.Page.GetVisualDescendants().OfType<RadioButton>().Where(r => r.IsEffectivelyVisible && r.DataContext is GameSyncChangeItem).ToList();
            Assert.Equal(2, radios.Count);
            Assert.All(radios, r => Assert.Same(move, r.DataContext));
            Assert.True(radios[0].IsChecked);
            Assert.False(radios[1].IsChecked);
            IEnumerable<TextBlock> texts = main.Page.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible);
            Assert.Contains(texts, t => t.Text == move.MoveWholeHint);
            Assert.Contains(texts, t => t.Text == move.MoveOnlyHint);
            Assert.Contains(texts, t => t.Text == move.MoveConflictText);
            Assert.Contains(texts, t => t.Text == single.MoveWholeHint);
            List<ComboBox> lists = main.Page.GetVisualDescendants().OfType<ComboBox>().Where(c => c.IsEffectivelyVisible && c.DataContext is GameSyncChangeItem).ToList();
            Assert.Single(lists);
            Assert.Equal("c1", ((GameSyncChangeItem)lists[0].DataContext!).Id);

            radios[1].IsChecked = true;
            main.Settle();
            main.Snap("game-sync-move-only.png");
            Assert.False(move.MoveWholeRelation);
            Assert.False(radios[0].IsChecked);
            ComboBox moveList = main.Page.GetVisualDescendants().OfType<ComboBox>().Single(c => c.IsEffectivelyVisible && ReferenceEquals(c.DataContext, move));
            Assert.Equal("Hook", moveList.SelectedItem);
            Assert.Equal(("Hook", string.Empty), move.Choice());
        });
    }
}
