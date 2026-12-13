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

// 2.7.11 (docs/sync-watcher.md): the "N changes made in the game" dialog has All / None above its list. They tick or
// untick every change; Take over still sends only the ticked ones to engine sync apply (the others as ignore). The
// warning about removed binds and the default button stay as they were. Fake engine, temp folders, hidden render root.
[SupportedOSPlatform("windows")]
[Collection("TrayMode")]
public sealed class GameSyncSelectAllTests : IDisposable
{
    private readonly string temp = Path.Combine(Path.GetTempPath(), "joypro-sync-select-" + Guid.NewGuid().ToString("N"));

    public GameSyncSelectAllTests()
    {
        Directory.CreateDirectory(Path.Combine(temp, "dcs"));
        Directory.CreateDirectory(Path.Combine(temp, "wt"));
    }

    public void Dispose()
    {
        try { Directory.Delete(temp, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    // DCS changed (three new binds); sync apply's --choices file is kept for the test.
    private sealed class ChangesFakeEngine : IEngineCliClient
    {
        private readonly GameWatchChoiceTests.WatchFakeEngine inner = new();

        public string Folder { get; init; } = string.Empty;

        public string AppliedChoices { get; private set; } = string.Empty;

        public async Task<EngineCommandResult> RunAsync(string engineExePath, IReadOnlyList<string> arguments, CancellationToken cancellationToken = default)
        {
            inner.Status = GameWatchChoiceTests.WatchFakeEngine.SyncStatus(Path.Combine(Folder, "dcs"), Path.Combine(Folder, "wt"))
                .Replace("\"Game\":\"DCS\",\"DisplayName\":\"DCS World\",\"Installed\":true,\"Tracked\":true,\"State\":\"unchanged\"",
                         "\"Game\":\"DCS\",\"DisplayName\":\"DCS World\",\"Installed\":true,\"Tracked\":true,\"State\":\"changed\",\"Fingerprint\":\"sha256:one\"");
            EngineCommandResult result = await inner.RunAsync(engineExePath, arguments, cancellationToken);
            string output = result.StandardOutput;
            if (NoviceGuiTests.Seq(arguments, "sync", "diff"))
            {
                output = "{\"Game\":\"DCS\",\"DisplayName\":\"DCS World\",\"ProfileBinds\":40,\"Changes\":[" +
                         "{\"Id\":\"c1\",\"Kind\":\"added\",\"Description\":\"F-16C_50: Fire now on Stick JOY_BTN1\",\"Candidates\":[],\"Suggested\":\"new\",\"NewRelationName\":\"Fire\"}," +
                         "{\"Id\":\"c2\",\"Kind\":\"added\",\"Description\":\"F-16C_50: Flares now on Stick JOY_BTN2\",\"Candidates\":[],\"Suggested\":\"new\",\"NewRelationName\":\"Flares\"}," +
                         "{\"Id\":\"c3\",\"Kind\":\"added\",\"Description\":\"F-16C_50: Chaff now on Stick JOY_BTN3\",\"Candidates\":[],\"Suggested\":\"new\",\"NewRelationName\":\"Chaff\"}]}";
            }
            else if (NoviceGuiTests.Seq(arguments, "sync", "apply"))
            {
                int at = arguments.ToList().IndexOf("--choices");
                AppliedChoices = at >= 0 && at + 1 < arguments.Count && File.Exists(arguments[at + 1]) ? File.ReadAllText(arguments[at + 1]) : "(no choices file)";
                output = "{\"ChangedRelations\":[],\"NewRelations\":[\"Flares\"]}";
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
    public async Task AllAndNone_TickAndUntickEveryChange_TakeOverSendsOnlyTheTickedOnes()
    {
        ChangesFakeEngine fake = new() { Folder = temp };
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
            Assert.True(await WaitFor(() => vm.HasGameSyncChanges), "the changes are offered");
            Assert.Equal(3, vm.GameSyncChanges.Count);
            Assert.All(vm.GameSyncChanges, c => Assert.True(c.IsSelected));

            vm.SelectNoGameChangesCommand.Execute(null);
            Assert.All(vm.GameSyncChanges, c => Assert.False(c.IsSelected));
            vm.SelectAllGameChangesCommand.Execute(null);
            Assert.All(vm.GameSyncChanges, c => Assert.True(c.IsSelected));
            vm.SelectNoGameChangesCommand.Execute(null);
            vm.GameSyncChanges.Single(c => c.Id == "c2").IsSelected = true;

            await vm.TakeOverGameChangesCommand.ExecuteAsync(null);
            Assert.False(vm.HasGameSyncChanges, "the dialog closes");
            using JsonDocument doc = JsonDocument.Parse(fake.AppliedChoices);
            Dictionary<string, (string Target, string Name)> choices = doc.RootElement.GetProperty("Choices").EnumerateArray()
                .ToDictionary(c => c.GetProperty("Id").GetString()!, c => (c.GetProperty("Target").GetString()!, c.GetProperty("Name").GetString()!));
            Assert.Equal(("ignore", string.Empty), choices["c1"]);
            Assert.Equal(("new", "Flares"), choices["c2"]);
            Assert.Equal(("ignore", string.Empty), choices["c3"]);
        }
        finally
        {
            vm.StopGameConfigWatcher();
        }
    }

    // The dialog offscreen: All / None above the list untick and tick the rows' boxes; with many removed binds the
    // warning and "Keep my JoyPro binds" as the default button stay.
    [Fact]
    public void Dialog_AllNoneButtons_AboveTheList_WarningAndDefaultButtonUnchanged()
    {
        AvaloniaRenderThread.Run(() =>
        {
            MainWindowViewModel vm = new(new AxisTuningFakeEngine(), new AxisTuningFakeCapture(), loadPersistedUiSettings: false);
            using HiddenWindow main = HiddenWindow.Create(new MainWindow { DataContext = vm }, new Size(1280, 900));
            vm.GameSyncChanges.Add(new GameSyncChangeItem("c1", "added", "F-16C_50: Fire now on Stick JOY_BTN1", [], "new", "Fire"));
            vm.GameSyncChanges.Add(new GameSyncChangeItem("c2", "added", "F-16C_50: Flares now on Stick JOY_BTN2", ["Countermeasures"], "Countermeasures", "Flares"));
            vm.GameSyncChanges.Add(new GameSyncChangeItem("r1", "removed", "F-16C_50: 'Pickle' no longer on Stick JOY_BTN5", ["Pickle"], "Pickle", string.Empty));
            vm.GameSyncTitle = "DCS World: 3 changes made in the game";
            vm.GameSyncTarget = "Into your profile 'Main profile'";
            vm.HasGameSyncChanges = true;
            main.Settle();

            StackPanel buttons = main.Page.GetVisualDescendants().OfType<StackPanel>().Single(p => p.Name == "GameSyncSelectButtons");
            Assert.True(buttons.IsEffectivelyVisible);
            Button all = buttons.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, "All"));
            Button none = buttons.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, "None"));
            List<CheckBox> boxes = main.Page.GetVisualDescendants().OfType<CheckBox>().Where(c => c.IsEffectivelyVisible && c.DataContext is GameSyncChangeItem).ToList();
            Assert.Equal(3, boxes.Count);
            // Above the list.
            Assert.True(buttons.TranslatePoint(new Point(0, 0), main.Page)!.Value.Y < boxes.Min(b => b.TranslatePoint(new Point(0, 0), main.Page)!.Value.Y));

            none.Command!.Execute(null);
            main.Settle();
            main.Snap("game-sync-select-none.png");
            Assert.All(boxes, b => Assert.False(b.IsChecked));
            all.Command!.Execute(null);
            main.Settle();
            main.Snap("game-sync-select-all.png");
            Assert.All(boxes, b => Assert.True(b.IsChecked));

            // Many removed binds: the warning and the default button as before.
            vm.GameSyncMassRemoval = true;
            vm.GameSyncMassRemovalWarning = "Taking over would remove binds from JoyPro: 30 of 40 for DCS World.";
            main.Settle();
            main.Snap("game-sync-select-mass-removal.png");
            Button keep = main.Page.GetVisualDescendants().OfType<Button>().Single(b => b.IsEffectivelyVisible && Equals(b.Content, "Keep my JoyPro binds"));
            Assert.True(keep.IsDefault);
            Assert.Contains(main.Page.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible && t.Text == vm.GameSyncMassRemovalWarning);
            Assert.True(buttons.IsEffectivelyVisible);
        });
    }
}
