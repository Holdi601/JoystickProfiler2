using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;

namespace JoyPro.Gui.Models;

// One game on the Start page's "Your games" cards: its cover, whether it is installed, and what JoyPro can do with it
// (import its binds, update its command list, undo the last export). Kind says which engine commands do it:
// dcs, il2, starcitizen, or registry (engine <CommandName> scan|import|export|refresh-db).
public sealed partial class GameCardItem : ObservableObject
{
    public GameCardItem(string gameId, string name, string kind, string commandName, bool installed, bool canRefresh)
    {
        GameId = gameId;
        Name = name;
        Kind = kind;
        CommandName = commandName;
        Installed = installed;
        CanRefresh = canRefresh;
    }

    public string GameId { get; }

    public string Name { get; }

    public string Kind { get; }

    public string CommandName { get; }

    public bool Installed { get; }

    public bool NotInstalled => !Installed;

    // JoyPro can read the game's new commands itself (DCS, IL-2, Star Citizen, registry games with refresh-db).
    public bool CanRefresh { get; }

    public bool CanImport => Installed;

    // A program next to the games (OpenKneeboard): no "Watch for changes", not in the setup.
    public bool Companion { get; init; }

    // Which of the program's profiles JoyPro uses (empty: it has only one).
    public string CompanionNote { get; init; } = string.Empty;

    public bool HasCompanionNote => CompanionNote.Length > 0;

    public bool ShowsWatch => !Companion;

    // The binds of the user's own in the game (engine setup games, the Start page's look at the games): null while
    // unknown. Import is offered only when there is something to take over (the owner, 2026-12-22: ACE COMBAT 8 offered
    // an import that read nothing and still said "Done"); a game with nothing found keeps a small "Import anyway" in
    // case the detection is wrong.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowImport), nameof(ShowImportAnyway))]
    private int? gameBinds;

    public bool ShowImport => Installed && GameBinds is not 0;

    public bool ShowImportAnyway => Installed && GameBinds is 0;

    public string ImportAnywayTip => T("JoyPro found no binds of yours in {0}, so there is nothing to import. If that is wrong (you bound buttons in the game), import anyway.", Name);

    public bool CanRefreshNow => Installed && CanRefresh;

    // VTOL VR's full HOTAS support needs the BYOJoystick mod: the card offers to install it (from the Steam Workshop).
    public bool OffersModInstall => Installed && GameId == "VTOLVR";

    public string InstallText => Installed ? T("Installed") : T("Not found on this PC");

    // Why the card's buttons are off (report 2.2.17: "HLL is greyed out"): the game was not found, so JoyPro has no
    // folder to read or write.
    public string NotInstalledReason => T("JoyPro did not find {0} on this PC (Steam, its launcher, Windows' apps list), so import, export and undo are off. If it is installed, choose its folder in Settings > Games.", Name);

    // The same, short, on the card.
    public string NotInstalledHint => T("Import and export are off until JoyPro finds the game: Settings > Games, choose its folder.");

    public string ImportTip => Installed ? T("Take the binds you made in this game into JoyPro") : NotInstalledReason;

    public string ExportTip => Installed ? T("Write your profile into this game (Export page)") : NotInstalledReason;

    public string UndoTip => Installed ? T("Put the game's control files back from before JoyPro's last export (asks first)") : NotInstalledReason;

    // "Watch for changes" (docs/sync-watcher.md#which-games-are-watched): JoyPro's watcher offers to take over binds the
    // user changes in the game. Ticked for installed games unless the user unticked it; a game not found has nothing
    // to watch (the box is off and greyed, and ticks itself once the game is installed unless the user unticked it).
    [ObservableProperty]
    private bool watch;

    public bool CanWatch => Installed && !Companion;

    public string WatchTip => Installed
        ? T("Watch for changes: JoyPro notices when you change binds in this game and offers to take them over. Untick it and JoyPro leaves this game alone (import and export still work).")
        : T("Not found on this PC: nothing to watch. JoyPro ticks this once the game is installed (unless you unticked it before).");

    // Set by the view model: called when the user ticks or unticks the box (not for the value the card starts with).
    public System.Action<GameCardItem>? WatchChanged { get; set; }

    partial void OnWatchChanged(bool value) => WatchChanged?.Invoke(this);

    // Changes made in the game that the user postponed with "Not now" (2.7.8, docs/sync-watcher.md#not-now): a chip with
    // Review on the card; no question at the start while the game stays as it was.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasChangesWaiting))]
    [NotifyPropertyChangedFor(nameof(ChangesWaitingText))]
    private int changesWaiting;

    public bool HasChangesWaiting => ChangesWaiting > 0;

    public string ChangesWaitingText => Plural("{0} change waiting", "{0} changes waiting", ChangesWaiting);

    [ObservableProperty]
    private Bitmap? cover;

    // The game's executable icon on JoyPro's badge (games without a Steam cover on this PC).
    [ObservableProperty]
    private Bitmap? logo;

    // The game was updated since JoyPro's command list of it was made (engine db check-updates).
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UpdateHint))]
    private bool needsDbUpdate;

    // No command list of the game yet (fresh install; it is built from the game's own files with Update).
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UpdateHint))]
    private bool missingCommandList;

    public string UpdateHint => !NeedsDbUpdate ? string.Empty
        : MissingCommandList ? T("No command list yet: Update builds it from the game")
        : T("Game updated: update its command list");

    // The last thing done from this card ("Imported 14:02", "Command list updated", "Failed: ...").
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasResult))]
    [NotifyPropertyChangedFor(nameof(ResultOk))]
    private string result = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ResultOk))]
    private bool resultFailed;

    public bool HasResult => Result.Length > 0;

    public bool ResultOk => HasResult && !ResultFailed;

    public override string ToString() => Name;
}
