using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using JoyPro.Gui.ViewModels;
using JoyPro.Watch;
using Xunit;

namespace JoyPro.Gui.Tests;

// 2.7.8 (docs/sync-watcher.md#not-now, #several-profiles). The owner's WARDOGS file, changed by the game a month before,
// was offered at every start ("Not now" kept it open); a tester took DCS changes into the wrong profile without noticing.
// Now: Not now snoozes the changes while the game stays as it was (a chip with Review on the game card, kept in
// ui-settings.json), a new change asks again; the dialog names the profile and when the game changed the file; the
// watcher's status and accept calls carry the open profile (the engine compares with the profile's own record). Fake
// engine, temp folders; the settings file is the test run's own (JOYPRO_DATA_DIR), so in the "TrayMode" collection.
[SupportedOSPlatform("windows")]
[Collection("TrayMode")]
public sealed class GameWatchSnoozeTests : IDisposable
{
    private readonly string temp = Path.Combine(Path.GetTempPath(), "joypro-snooze-" + Guid.NewGuid().ToString("N"));

    public GameWatchSnoozeTests()
    {
        Directory.CreateDirectory(Path.Combine(temp, "dcs"));
        Directory.CreateDirectory(Path.Combine(temp, "wt"));
    }

    public void Dispose()
    {
        try { Directory.Delete(temp, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private sealed class SnoozeFakeEngine : IEngineCliClient
    {
        private readonly GameWatchChoiceTests.WatchFakeEngine inner = new();

        public string Fingerprint { get; set; } = "sha256:one";

        public string Folder { get; set; } = string.Empty;

        public List<IReadOnlyList<string>> Calls => inner.Calls;

        public int Count(string area, string action)
        {
            lock (Calls)
                return Calls.Count(c => NoviceGuiTests.Seq(c, area, action));
        }

        public bool AnyWithProfile(string area, string action)
        {
            lock (Calls)
                return Calls.Any(c => NoviceGuiTests.Seq(c, area, action) && c.Contains("--profile"));
        }

        public async Task<EngineCommandResult> RunAsync(string engineExePath, IReadOnlyList<string> arguments, CancellationToken cancellationToken = default)
        {
            inner.Status = GameWatchChoiceTests.WatchFakeEngine.SyncStatus(Path.Combine(Folder, "dcs"), Path.Combine(Folder, "wt"))
                .Replace("\"Game\":\"DCS\",\"DisplayName\":\"DCS World\",\"Installed\":true,\"Tracked\":true,\"State\":\"unchanged\"",
                         "\"Game\":\"DCS\",\"DisplayName\":\"DCS World\",\"Installed\":true,\"Tracked\":true,\"State\":\"changed\",\"Fingerprint\":\"" + Fingerprint + "\"," +
                         "\"RecordedUtc\":\"2026-10-31T15:05:28.0000000Z\",\"Reason\":\"export\",\"ChangedUtc\":\"2026-11-01T12:37:51.0000000Z\"");
            EngineCommandResult result = await inner.RunAsync(engineExePath, arguments, cancellationToken);
            if (NoviceGuiTests.Seq(arguments, "sync", "diff"))
            {
                return new EngineCommandResult
                {
                    ExitCode = 0,
                    Duration = TimeSpan.FromMilliseconds(1),
                    StandardOutput = "{\"Game\":\"DCS\",\"DisplayName\":\"DCS World\",\"ProfileBinds\":40,\"Changes\":[" +
                        "{\"Id\":\"c1\",\"Kind\":\"added\",\"Description\":\"F-16C_50: Fire now on Stick JOY_BTN1\",\"Candidates\":[],\"Suggested\":\"new\",\"NewRelationName\":\"Fire\"}," +
                        "{\"Id\":\"c2\",\"Kind\":\"added\",\"Description\":\"F-16C_50: Flares now on Stick JOY_BTN2\",\"Candidates\":[],\"Suggested\":\"new\",\"NewRelationName\":\"Flares\"}]}",
                    StandardError = string.Empty,
                    Arguments = arguments.ToArray()
                };
            }
            return result;
        }
    }

    private async Task<(MainWindowViewModel Vm, SnoozeFakeEngine Fake)> StartAsync(string profileName, bool persist)
    {
        SnoozeFakeEngine fake = new() { Folder = temp };
        MainWindowViewModel vm = GameWatchChoiceTests.CreateVm(fake, persist);
        vm.GameSyncPost = action => action();
        await vm.RefreshGameCardsCommand.ExecuteAsync(null);
        await vm.StartGameConfigWatcherAsync();
        string profile = Path.Combine(temp, profileName + ".pr0file");
        File.WriteAllText(profile, "{}");
        vm.ProfilePath = profile;
        await vm.LoadProfileCommand.ExecuteAsync(null);
        return (vm, fake);
    }

    private static async Task<bool> WaitFor(Func<bool> condition, int ms = 15000)
    {
        for (int i = 0; i < ms / 10 && !condition(); i++)
            await Task.Delay(10);
        return condition();
    }

    [Fact]
    public async Task NotNow_WaitsUntilTheGameChangesAgain_ChipWithReview_AndTheDialogSaysWhereAndWhen()
    {
        string settingsFile = JoyProPaths.UiSettingsFile(JoyProPaths.SettingsFolder);
        Directory.CreateDirectory(Path.GetDirectoryName(settingsFile)!);
        File.Delete(settingsFile);
        (MainWindowViewModel vm, SnoozeFakeEngine fake) = await StartAsync("Main profile", persist: true);
        try
        {
            Assert.True(await WaitFor(() => vm.HasGameSyncChanges), "the change is offered");
            // The dialog names the profile and when the game changed the file (2.7.8).
            Assert.Contains("Main profile", vm.GameSyncTarget);
            Assert.Contains("last export from JoyPro", vm.GameSyncWhen);
            Assert.Contains(new DateTime(2026, 11, 1, 12, 37, 51, DateTimeKind.Utc).ToLocalTime().ToString("g"), vm.GameSyncWhen);
            // The watcher's status call carries the open profile (its own record).
            Assert.True(fake.AnyWithProfile("sync", "status"), "sync status runs with the open profile");

            vm.PostponeGameChangesCommand.Execute(null);
            Assert.False(vm.HasGameSyncChanges);
            GameCardItem dcs = vm.GameCards.Single(c => c.GameId == "DCS");
            Assert.Equal(2, dcs.ChangesWaiting);
            Assert.True(dcs.HasChangesWaiting);
            Assert.Equal("2 changes waiting", dcs.ChangesWaitingText);
            using (JsonDocument json = JsonDocument.Parse(File.ReadAllText(settingsFile)))
                Assert.Equal(1, json.RootElement.GetProperty("snoozedGameChanges").EnumerateObject().Count());

            // Opening the profile again (as at the next start): the game is as it was, nothing is asked.
            int diffs = fake.Count("sync", "diff");
            int statuses = fake.Count("sync", "status");
            await vm.LoadProfileCommand.ExecuteAsync(null);
            Assert.True(await WaitFor(() => fake.Count("sync", "status") >= statuses + 2), "the game is checked again");
            await Task.Delay(1500);
            Assert.False(vm.HasGameSyncChanges, "a postponed change is not asked again while the game stays as it was");
            Assert.Equal(diffs, fake.Count("sync", "diff"));
            Assert.Equal(2, vm.GameCards.Single(c => c.GameId == "DCS").ChangesWaiting);

            // A new start of JoyPro remembers it.
            (MainWindowViewModel second, SnoozeFakeEngine secondFake) = await StartAsync("Main profile", persist: true);
            try
            {
                Assert.True(await WaitFor(() => secondFake.Count("sync", "status") >= 2));
                await Task.Delay(1500);
                Assert.False(second.HasGameSyncChanges, "not asked at the next start either");
                Assert.Equal(2, second.GameCards.Single(c => c.GameId == "DCS").ChangesWaiting);

                // Review on the card shows them now.
                second.ReviewGameChangesCommand.Execute(second.GameCards.Single(c => c.GameId == "DCS"));
                Assert.True(await WaitFor(() => second.HasGameSyncChanges), "Review shows the waiting changes");
                second.PostponeGameChangesCommand.Execute(null);

                // The game changes its files again: asked again.
                secondFake.Fingerprint = "sha256:two";
                await second.LoadProfileCommand.ExecuteAsync(null);
                Assert.True(await WaitFor(() => second.HasGameSyncChanges), "a new change in the game is asked again");

                // Ignore: the snooze goes, the accept carries the profile.
                await second.IgnoreGameChangesCommand.ExecuteAsync(null);
                Assert.True(secondFake.AnyWithProfile("sync", "accept"), "sync accept runs with the open profile");
                Assert.Equal(0, second.GameCards.Single(c => c.GameId == "DCS").ChangesWaiting);
                Assert.Empty(second.GameChangeSnoozes);
            }
            finally
            {
                second.StopGameConfigWatcher();
            }
        }
        finally
        {
            vm.StopGameConfigWatcher();
            File.Delete(settingsFile);
        }
    }

    // A snooze belongs to the profile it was made in: another profile is still asked (and its card shows nothing).
    [Fact]
    public async Task NotNow_InOneProfile_AnotherProfileIsStillAsked()
    {
        string settingsFile = JoyProPaths.UiSettingsFile(JoyProPaths.SettingsFolder);
        Directory.CreateDirectory(Path.GetDirectoryName(settingsFile)!);
        File.Delete(settingsFile);
        (MainWindowViewModel vm, SnoozeFakeEngine fake) = await StartAsync("First", persist: false);
        try
        {
            Assert.True(await WaitFor(() => vm.HasGameSyncChanges));
            vm.PostponeGameChangesCommand.Execute(null);
            Assert.Equal(2, vm.GameCards.Single(c => c.GameId == "DCS").ChangesWaiting);

            string other = Path.Combine(temp, "Second.pr0file");
            File.WriteAllText(other, "{}");
            vm.ProfilePath = other;
            await vm.LoadProfileCommand.ExecuteAsync(null);
            Assert.Equal(0, vm.GameCards.Single(c => c.GameId == "DCS").ChangesWaiting);
            Assert.True(await WaitFor(() => vm.HasGameSyncChanges), "the other profile is asked");
            Assert.Contains("Second", vm.GameSyncTarget);
        }
        finally
        {
            vm.StopGameConfigWatcher();
            File.Delete(settingsFile);
        }
    }

    [Fact]
    public void StatusDetail_ReadsFingerprintTimesAndTheProfileFlags()
    {
        string json = "{\"Games\":[{\"Game\":\"WarThunder\",\"State\":\"unchanged\",\"Fingerprint\":\"a\"}," +
                      "{\"Game\":\"DCS\",\"State\":\"changed\",\"Fingerprint\":\"sha256:x\",\"RecordedUtc\":\"2026-12-06T21:22:58Z\",\"Reason\":\"apply\"," +
                      "\"ChangedUtc\":\"2026-12-06T21:00:00Z\",\"ProfileRecord\":true,\"ProfileNotSynced\":false}]}";
        SyncStatusDetail? detail = SyncOutput.ParseStatusDetail(json);
        Assert.NotNull(detail);
        Assert.Equal("DCS", detail!.GameId);
        Assert.Equal("sha256:x", detail.Fingerprint);
        Assert.True(detail.ProfileRecord);
        Assert.Contains("took over or ignored", MainWindowViewModel.GameChangeWhenText(detail));
        Assert.Equal(string.Empty, MainWindowViewModel.GameChangeWhenText(detail with { ChangedUtc = string.Empty }));
        Assert.Null(SyncOutput.ParseStatusDetail("no json"));
    }
}
