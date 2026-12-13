using CommunityToolkit.Mvvm.Input;

namespace JoyPro.Gui.ViewModels;

// Questions the user can switch off with "Do not ask again" (ConfirmAsync with a key) and switch on again in
// Settings > Confirmations (Views/Controls/ConfirmationSettingsPanel.axaml). Deleting, removing, clearing and unbinding
// always asks (ConfirmDeleteAsync) and is not in this list: it cannot be switched off.
public sealed partial class MainWindowViewModel
{

    // An import while the profile has changes for the game that were never exported (MainWindowViewModel.ImportGuard.cs).
    public const string ConfirmImportUnexportedKey = "games.import-unexported-changes";

    public bool AskBeforeImportDropsChanges
    {
        get => true; // (2.7.10) dropping unexported changes always asks
        set => SetConfirmationAsked(ConfirmImportUnexportedKey, value);
    }

    public bool HasSwitchedOffConfirmations => !AskBeforeImportDropsChanges || !AskBeforeFirstExport ||
                                               !AskBeforeExportRemoves || !ShowWatcherHintInImport;

    internal void SetConfirmationAsked(string key, bool ask)
    {
        if (ListPrefs.ShouldAsk(key) == ask)
            return;
        ListPrefs.Confirmations[key] = ask;
        SaveListPreferences();
        OnPropertyChanged(nameof(AskBeforeImportDropsChanges));
        OnPropertyChanged(nameof(AskBeforeFirstExport));
        OnPropertyChanged(nameof(AskBeforeExportRemoves));
        OnPropertyChanged(nameof(ShowWatcherHintInImport));
        OnPropertyChanged(nameof(HasSwitchedOffConfirmations));
    }

    // Every question asked again.
    [RelayCommand]
    private void AskAllConfirmationsAgain()
    {
        SetConfirmationAsked(ConfirmImportUnexportedKey, true);
        SetConfirmationAsked(ConfirmFirstExportKey, true);
        SetConfirmationAsked(ConfirmExportRemovesKey, true);
        SetConfirmationAsked(WatcherHintKey, true);
        StatusText = T("JoyPro asks every question again.");
    }
}
