namespace JoyPro.Gui.Models;

// One export of the open profile on the Export page's Versions list (MainWindowViewModel.ExportVersions.cs).
public sealed class ExportVersionItem
{
    public ExportVersionItem(HistoryVersionItem version, string game, GameBackupItem? backup, bool canRestoreGameFiles)
    {
        Version = version;
        Game = game;
        Backup = backup;
        CanRestoreGameFiles = canRestoreGameFiles;
    }

    public HistoryVersionItem Version { get; }

    public string Game { get; }

    public GameBackupItem? Backup { get; }

    public bool CanRestoreGameFiles { get; }

    public string WhenText => Version.WhenText;

    public string WhenTip => Version.WhenTip;

    public bool IsCurrent => Version.IsCurrent;

    public bool CanRollBack => !Version.IsCurrent;

    public string Title => T("Export to {0}", Game);

    // "12 files backed up" / why the game files cannot be put back.
    public string BackupText => Backup == null
        ? T("No copy of the game files from then")
        : CanRestoreGameFiles
            ? T("{0} game files kept from before", Backup.FileCount)
            : T("{0} game files kept (the game is not installed)", Backup.FileCount);
}
