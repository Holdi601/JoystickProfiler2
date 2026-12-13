using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace JoyPro.Gui.ViewModels;

// A question before something that changes game files or the profile and is hard to take back (restore a backup,
// clean export, remove a device, merge profiles, move DCS defaults). The main window answers it with a dialog
// (ConfirmWindow); without a window (tests, headless) nothing asks and the action runs, as on the command line.
// A question with a DontAskKey shows "Do not ask again": ticked and answered yes, it is not asked again until
// Settings > Confirmations switches it back on (list-preferences.json, MainWindowViewModel.Confirmations.cs).
public sealed record ConfirmRequest(string Title, string Message, string ConfirmLabel, bool IsDanger)
{
    public string DontAskKey { get; init; } = string.Empty;

    // Set by the dialog: "Do not ask again" was ticked.
    public bool DontAskAgain { get; set; }

    // A third answer between the confirm button and Cancel ("Export first").
    public string SecondaryLabel { get; init; } = string.Empty;

    // The third answer is the safe way the dialog recommends ("Import first" before a first export): it is the accent
    // and default button (Enter) and comes first; the confirm button is a plain one. "Do not ask again" still counts for
    // the confirm button's action only.
    public bool SecondaryIsPrimary { get; init; }

    // Set by the dialog: the third answer was picked (the handler returns true then).
    public bool SecondaryChosen { get; set; }

    // A fourth answer, a plain button after the secondary one ("Open Windows Security"); empty: none.
    public string ThirdLabel { get; init; } = string.Empty;

    // Set by the dialog: the fourth answer was picked (the handler returns true then).
    public bool ThirdChosen { get; set; }

    // The Cancel button's text (empty: "Cancel").
    public string CancelLabel { get; init; } = string.Empty;

    // Deletes, removes, clears or unbinds data (ConfirmDeleteAsync): the confirm button shows the bin, never
    // "Do not ask again" (docs/ui-close-vs-delete.md).
    public bool IsDelete { get; init; }
}

public enum ConfirmChoice
{
    Confirm,
    Secondary,
    Cancel
}

public sealed partial class MainWindowViewModel
{
    public Func<ConfirmRequest, Task<bool>>? ConfirmHandler { get; set; }

    // The questions asked so far (newest last), for tests and the problem report.
    internal List<ConfirmRequest> AskedConfirmations { get; } = [];

    internal async Task<bool> ConfirmAsync(string title, string message, string confirmLabel = "Continue", bool isDanger = false, string dontAskKey = "")
    {
        if (dontAskKey.Length > 0 && !ListPrefs.ShouldAsk(dontAskKey))
            return true;
        ConfirmRequest request = new(title, message, T(confirmLabel), isDanger) { DontAskKey = dontAskKey };
        AskedConfirmations.Add(request);
        if (ConfirmHandler == null)
            return true;
        bool ok = await ConfirmHandler(request);
        if (!ok)
            StatusText = T("Cancelled: {0}.", title);
        else if (dontAskKey.Length > 0 && request.DontAskAgain)
            SetConfirmationAsked(dontAskKey, false);
        return ok;
    }

    // Every action that deletes, removes, clears or unbinds data asks with this, every time: a bin on the confirm
    // button and no "Do not ask again" (the owner's rule, docs/ui-close-vs-delete.md). The title names what goes, the
    // message what goes with it. Without a window (tests, headless) nothing asks and the action runs.
    internal async Task<bool> ConfirmDeleteAsync(string title, string message, string confirmLabel = "Delete")
    {
        ConfirmRequest request = new(title, message, T(confirmLabel), IsDanger: true) { IsDelete = true };
        AskedConfirmations.Add(request);
        if (ConfirmHandler == null)
            return true;
        bool ok = await ConfirmHandler(request);
        if (!ok)
            StatusText = T("Cancelled: {0}.", title);
        return ok;
    }

    // Three answers: the confirm button (the action), the secondary one (another way, e.g. "Export first") and Cancel.
    // Without a window (tests, headless) the action runs, as on the command line.
    internal async Task<ConfirmChoice> ConfirmChoiceAsync(string title, string message, string confirmLabel, string secondaryLabel, string dontAskKey = "", bool secondaryIsPrimary = false)
    {
        if (dontAskKey.Length > 0 && !ListPrefs.ShouldAsk(dontAskKey))
            return ConfirmChoice.Confirm;
        ConfirmRequest request = new(title, message, confirmLabel, IsDanger: false) { SecondaryLabel = secondaryLabel, DontAskKey = dontAskKey, SecondaryIsPrimary = secondaryIsPrimary };
        AskedConfirmations.Add(request);
        if (ConfirmHandler == null)
            return ConfirmChoice.Confirm;
        bool ok = await ConfirmHandler(request);
        if (!ok)
            return ConfirmChoice.Cancel;
        if (request.SecondaryChosen)
            return ConfirmChoice.Secondary;
        // "Do not ask again" counts for the action itself (the confirm button), as in every other question.
        if (dontAskKey.Length > 0 && request.DontAskAgain)
            SetConfirmationAsked(dontAskKey, false);
        return ConfirmChoice.Confirm;
    }
}
