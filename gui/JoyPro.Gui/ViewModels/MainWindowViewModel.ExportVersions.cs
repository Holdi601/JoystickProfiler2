using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using JoyPro.Gui.Models;

namespace JoyPro.Gui.ViewModels;

// Export page > Versions (docs/export.md "Versions"): every export of the open profile, newest first. Before an export
// the engine keeps the profile as a named version ("Before export to DCS", EngineProfileHistory.CheckpointLabel) and
// copies the game files it changes (engine backups). One row per export: roll the profile back to what was exported,
// put the game's files back to before that export, compare that version with now. The whole history (top bar) and the
// game config backups (Options and paths) stay where they are.
public sealed partial class MainWindowViewModel
{
    private const string ExportCheckpointPrefix = "Before export to "; // nonloc (engine label)

    // A game backup belongs to an export when it was taken within this time after the profile's checkpoint.
    private static readonly TimeSpan ExportBackupWindow = TimeSpan.FromMinutes(10);

    // Shown at most (the history keeps more; the top bar's History lists all).
    private const int ExportVersionLimit = 30;

    public ObservableCollection<ExportVersionItem> ExportVersions { get; } = [];

    public bool HasExportVersions => ExportVersions.Count > 0;

    public string ExportVersionsEmptyText => !HasProfile
        ? T("Open a profile to see its exports.")
        : T("No exports of this profile yet. After the first export it shows here, with a way back.");

    // Every backup set of the last engine backups list (all games, not only the one picked in the backup panel).
    private List<GameBackupItem> allGameBackupSets = [];

    internal void RebuildExportVersions()
    {
        List<ExportVersionItem> items = [];
        if (historyLog != null)
        {
            int cursor = historyLog.CursorVersion?.Id ?? 0;
            DateTime now = DateTime.Now;
            List<JoyPro.History.ProfileVersion> exports = historyLog.Versions
                .Where(v => string.Equals(v.Kind, JoyPro.History.ProfileVersionKind.Checkpoint, StringComparison.OrdinalIgnoreCase) &&
                            (v.Label ?? string.Empty).StartsWith(ExportCheckpointPrefix, StringComparison.Ordinal))
                .OrderByDescending(v => v.Utc).ThenByDescending(v => v.Id).Take(ExportVersionLimit).ToList();
            foreach (JoyPro.History.ProfileVersion version in exports)
            {
                string game = version.Label.Substring(ExportCheckpointPrefix.Length).Trim();
                DateTime local = DateTime.SpecifyKind(version.Utc, DateTimeKind.Utc).ToLocalTime();
                GameBackupItem? backup = MatchExportBackup(allGameBackupSets, game, local, GameCards.Select(c => (c.GameId, c.Name)));
                items.Add(new ExportVersionItem(new HistoryVersionItem(version, version.Id == cursor, now), game, backup,
                    backup != null && IsGameInstalled(backup.Game)));
            }
        }
        ExportVersions.Clear();
        foreach (ExportVersionItem item in items)
            ExportVersions.Add(item);
        OnPropertyChanged(nameof(HasExportVersions));
        OnPropertyChanged(nameof(ExportVersionsEmptyText));
    }

    // The backup set the export wrote: the same game, taken at or after the checkpoint and within the window (the first
    // such set; a later export of the same game has a checkpoint of its own).
    internal static GameBackupItem? MatchExportBackup(IEnumerable<GameBackupItem> sets, string game, DateTime checkpointLocal, IEnumerable<(string Id, string Name)> cards)
    {
        string wanted = Normalize(game);
        if (wanted.Length == 0)
            return null;
        Dictionary<string, string> names = new(StringComparer.OrdinalIgnoreCase);
        foreach ((string id, string name) in cards)
            names.TryAdd(id, name);
        GameBackupItem? best = null;
        DateTime bestTime = DateTime.MaxValue;
        foreach (GameBackupItem set in sets)
        {
            if (set.Kind != "before export") // nonloc
                continue;
            bool sameGame = Normalize(set.Game).StartsWith(wanted, StringComparison.Ordinal) ||
                            (names.TryGetValue(set.Game, out string? display) && Normalize(display) == wanted);
            if (!sameGame || !DateTime.TryParseExact(set.Created, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime taken)) // nonloc
                continue;
            // The checkpoint is written a moment before the first file is copied (seconds of clock rounding allowed).
            TimeSpan after = taken - checkpointLocal;
            if (after < TimeSpan.FromSeconds(-2) || after > ExportBackupWindow || taken >= bestTime)
                continue;
            best = set;
            bestTime = taken;
        }
        return best;

        static string Normalize(string text) => new((text ?? string.Empty).Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
    }

    // "Profile back to this export": the profile becomes exactly what was exported then (Undo brings the rest back).
    [RelayCommand]
    private async Task RollBackToExportAsync(ExportVersionItem? item)
    {
        if (item == null)
            return;
        await RestoreHistoryVersionAsync(item.Version);
        RebuildExportVersions();
    }

    // "Game files back": the game's control files as they were before this export (asks first; the current files are
    // backed up too, so it can be undone).
    [RelayCommand]
    private async Task RestoreGameFilesBeforeExportAsync(ExportVersionItem? item)
    {
        if (item?.Backup == null || !item.CanRestoreGameFiles)
            return;
        await RestoreGameBackupSetAsync(item.Backup);
    }

    // "What changed since": this export's profile against the profile now, in the History panel.
    [RelayCommand]
    private void CompareExportWithNow(ExportVersionItem? item)
    {
        if (item == null)
            return;
        IsHistoryPanelOpen = true;
        CompareHistoryVersion(item.Version);
    }

    [RelayCommand]
    private void OpenAllProfileVersions() => IsHistoryPanelOpen = true;
}
