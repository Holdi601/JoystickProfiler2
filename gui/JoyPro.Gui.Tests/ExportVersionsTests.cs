using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using JoyPro.Gui.Models;
using JoyPro.Gui.ViewModels;
using JoyPro.History;
using Xunit;

namespace JoyPro.Gui.Tests;

// Export page > Versions (MainWindowViewModel.ExportVersions.cs): every "Before export to <game>" version of the open
// profile becomes a row, paired with the game backup the export took (same game, taken within minutes after it).
// The profile lives in a temp folder; its history goes to the test run's data folder (JOYPRO_DATA_DIR).
[SupportedOSPlatform("windows")]
public sealed class ExportVersionsTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "jp-exportversions-" + Guid.NewGuid().ToString("N"));

    public ExportVersionsTests() => Directory.CreateDirectory(folder);

    public void Dispose()
    {
        try
        {
            Directory.Delete(folder, true);
        }
        catch (IOException)
        {
        }
    }

    private static readonly (string, string)[] Cards = [("DCS", "DCS World"), ("IL2Game", "IL-2 Sturmovik: Great Battles"), ("WarThunder", "War Thunder")];

    private static GameBackupItem Set(string game, string created, string command = "engine dcs export") =>
        new("id-" + game + created, game, created, 3, command);

    [Fact]
    public void MatchExportBackup_SameGameShortlyAfter_TheFirstOne()
    {
        DateTime checkpoint = new(2026, 12, 22, 14, 0, 0);
        List<GameBackupItem> sets =
        [
            Set("DCS", "2026-12-22 13:59:00"),                 // before the export: an older one
            Set("DCS", "2026-12-22 14:00:01"),                 // this export
            Set("DCS", "2026-12-22 14:03:00"),                 // later, still in the window: not the first
            Set("WarThunder", "2026-12-22 14:00:01"),          // another game
            Set("DCS", "2026-12-22 14:00:02", "restore 123"),  // a restore's backup, not an export's
        ];
        Assert.Equal("2026-12-22 14:00:01", MainWindowViewModel.MatchExportBackup(sets, "DCS", checkpoint, Cards)?.Created);
        Assert.Equal("WarThunder", MainWindowViewModel.MatchExportBackup(sets, "War Thunder", checkpoint, Cards)?.Game);
        // IL-2: the engine names the game "IL-2", its backups "IL2Game".
        Assert.NotNull(MainWindowViewModel.MatchExportBackup([Set("IL2Game", "2026-12-22 14:00:05")], "IL-2", checkpoint, Cards));
        // Too late: another export.
        Assert.Null(MainWindowViewModel.MatchExportBackup([Set("DCS", "2026-12-22 14:30:00")], "DCS", checkpoint, Cards));
        Assert.Null(MainWindowViewModel.MatchExportBackup(sets, "", checkpoint, Cards));
    }

    [Fact]
    public void ExportVersionItem_Texts()
    {
        ExportVersionItem none = new(Version(1, "Before export to DCS"), "DCS", null, false);
        Assert.Equal("Export to DCS", none.Title);
        Assert.Contains("No copy", none.BackupText, StringComparison.Ordinal);
        Assert.False(none.CanRestoreGameFiles);
        ExportVersionItem kept = new(Version(2, "Before export to DCS"), "DCS", Set("DCS", "2026-12-22 14:00:01"), true);
        Assert.Contains("3 game files", kept.BackupText, StringComparison.Ordinal);
    }

    private static HistoryVersionItem Version(int id, string label) =>
        new(new ProfileVersion { Id = id, Kind = ProfileVersionKind.Checkpoint, Label = label, Utc = DateTime.UtcNow }, false, DateTime.Now);

    [Fact]
    public void OpenProfile_ListsItsExportsNewestFirst_NotOtherVersions()
    {
        string profile = Path.Combine(folder, "versions.pr0file");
        File.WriteAllText(profile, "{\"Relations\":[]}");
        ProfileHistory.Checkpoint(profile, "Before export to DCS");
        File.WriteAllText(profile, "{\"Relations\":[],\"x\":1}");
        ProfileHistory.Checkpoint(profile, "Before import from IL-2");
        File.WriteAllText(profile, "{\"Relations\":[],\"x\":2}");
        ProfileHistory.Checkpoint(profile, "Before export to War Thunder");

        MainWindowViewModel vm = new(new NoviceGuiTests.NoviceFakeEngine(), new AxisTuningFakeCapture(), loadPersistedUiSettings: false)
        {
            EnginePath = typeof(MainWindowViewModel).Assembly.Location,
            ProfilePath = profile
        };
        vm.RefreshHistoryState();

        Assert.True(vm.HasExportVersions);
        Assert.Equal(["War Thunder", "DCS"], vm.ExportVersions.Select(v => v.Game).ToArray());
        Assert.All(vm.ExportVersions, v => Assert.Null(v.Backup));
    }
}
