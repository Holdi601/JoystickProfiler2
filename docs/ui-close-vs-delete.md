# Close (x) vs delete (bin)

The rule (since 2.7.10), for every place of the app:

- **x (Icon.Close) only closes or cancels**: a window, dialog, panel, popup, notice or hint, a search text, a
  filter / sort / context chip, Cancel Record, Stop the local AI. It never removes data.
- **Everything that deletes, removes, clears, unbinds or resets user data shows the bin (Icon.Delete)**, with a word
  where there is room (Remove, Delete relation, Unbind, Clear input ...; an icon-only bin has a tooltip naming what
  goes), and **asks every time**: `MainWindowViewModel.ConfirmDeleteAsync` (title names what goes, message what goes
  with it, multi-select names the count). No "Do not ask again"; Settings > Confirmations says so. The dialog shows
  the bin on its confirm button (`ConfirmRequest.IsDelete`). Undo (Ctrl+Z) still works after the confirm. The Delete
  key goes through the same command, so it asks too.
- Side view models (FFB graph, vJoy function editor, sheet style, setup wizard, device reference / marker assistant,
  callout sheet) get the same question through their `ConfirmDelete` hook, set by the main view model. Without a
  window (tests, headless) nothing asks.
- Not asked (no data goes): filters, searches, selections, ticks, sort levels, steppers (Row -, count -, Remove the
  last band), "ask again" resets (tours, skipped update, photo answers), text size / UI scale back to 100 %, dropping
  an unsaved draft ("Undo changes" of a HUD style, theme "Reset colours" before Save, Discard of an AI plan or layout
  preview), Dismiss of a suggestion (it is a hint; the x closes it), the Auto Assign planner's device list, force
  feedback effects back to the recommended setting (one effect's **Reset**; **Recommended settings** for all asks
  first) and **No button** for the pause button.

Test: `gui/JoyPro.Gui.Tests/CloseVsDeleteTests.cs` (no x on a Remove/Delete/Clear/Unbind command, no drawn x as a delete
mark, no text that names an x glyph as the way to remove, every button whose word removes shows the bin, the
representative deletes ask and declining keeps the data, the vJoy graph's bins have a Remove tooltip and ask).

## Inventory (x -> bin, confirmations)

| Place | Old | New | Question (title) |
|---|---|---|---|
| Relations, action card | x (no label) | bin **Remove** | Remove the action 'A' from 'R'? |
| Relations, open relation | red bin, no label | bin **Delete relation** | Delete the relation "R"? |
| Relations, list right-click Delete; JP1 Binds Delete relation; relation window | text / bin | bin (menu icon) | Delete the relation "R"? |
| Relations, several actions (Remove, Del, menu) | bin / text | bin | Remove N actions? |
| Relations, several relations (Delete, Del) | bin | bin | Delete N relations? |
| Relations, groups Remove Selected / Remove All | text, no question | bin | Remove the group 'G' from 'R'? / Remove N groups / every group |
| Relations, Fits: Remove (misfit) | text, no question | bin | Remove the action 'A' from 'R'? |
| Relation window: Remove (action), Unbind | text | bin | Remove the action ... / Unbind INPUT from 'R'? |
| Binds, What it does: Remove (action, new in 2.7.11) | - | bin | Remove the action 'A' from 'R'? |
| Binds, Unbind selected input | x | bin | Unbind INPUT on DEVICE? (names the relations) |
| Binds, Clear Input | bin, no question | bin | Clear the input of 'R'? |
| Binds, Clear Bind / Clear Modifiers / Clear All On Bind | text / Shift, no question | bin | Clear the bind of 'R'? / Remove every modifier from the bind of 'R'? |
| Binds, Detach Selected From Bind | x | bin | Remove the modifier 'M' (N modifiers) from the bind of 'R'? |
| Binds, extra input Remove (multi-bind) | text | bin | Remove input N (...) from 'R'? |
| Binds, expert Unbind form | text | bin | Unbind INPUT? |
| Binds, Axis response: Remove own curve / Remove stop | text, no question | bin | Remove the own curve of ROW? / Remove curve stop N? |
| Binds, Detent: Game data | text, no question | bin | Remove your detent values of GROUP? |
| Modifiers, Delete Selected (Profile-Wide) | text / bin | bin | Delete M everywhere? |
| Lay out, Free / Unbind (picture, list), "(no relation)", table row Clear | x **Free** / menu | bin **Unbind** | Unbind INPUT from 'R'? |
| Lay out with AI, Forget / Forget all | x / text | bin | Forget the preference 'P'? / Forget all N preferences? |
| Lay out, device name (alias) | x | bin **Remove name** | Remove the name 'N'? |
| Lay out, Remove photo / Reset markers / Remove from picture | text / refresh | bin | Remove your photo of D? / Remove your marker positions ...? / Take 'P' off the picture? |
| Lay out, table row right-click Clear / Clear the modifier bind | text | bin (menu icon, 2.7.11) | Unbind INPUT from 'R'? |
| Lay out, tables: Remove line (and Del) / Reset | text / undo | bin | Remove the line of this table? / Reset the tables of this picture? |
| Lay out, file editor Remove marker / table / connector (and Del) | bin, no question | bin | Remove the marker M? / ... table overlay / ... connector line |
| Lay out, multi view: Remove view / Remove page | text | bin | Remove the view 'V' from the page? / Remove the page with several views? |
| Lay out, Reset to default / Settings Reset all my layout changes | text / refresh | bin | Reset D to JoyPro's default? / Reset all your layout changes? |
| HUD, Reset places / Delete style | text | bin | Reset the HUD places? / Delete your HUD style 'S'? |
| Overlays, DCS hook Remove | text | bin | Remove the DCS overlay hook? |
| FFB: Clear, DCS FFB Clear / Clear Selected / Clear All / row Clear | text | bin | Clear the force feedback settings of X? |
| FFB telemetry export: Remove (2.7.11) | text, no question | bin | Remove the telemetry export of G? |
| Check: Remove the unknown command(s) (More menu, 2.7.11) | text, no question | bin (menu icon, `CheckFix.IsDelete`) | Remove the unknown command 'C'? / Remove N unknown commands? |
| FFB telemetry: aircraft Remove; graph Delete node / wire / Remove point (and Del) | text | bin | Remove the settings of A? / Delete the node 'N'? / Remove the selected wire? / ...curve point? |
| vJoy: function Remove, mode x, graph node x / wire x, step Remove | text / x / drawn x | bin (drawn bin on the graph, tooltip "Remove the function F" / "Remove the wire", hint text names the bin; 2.7.11) | Remove F? / Remove the mode M? / Remove the wire into ROLE of F? / Remove step N? |
| Setup wizard: priority Remove, Remove from the plan | text | bin | Take A out of the priorities? / Leave R out of the plan? |
| Cheat sheet style: preset Delete, modifier colour | bin / x | bin | Delete your preset 'P'? / Remove the modifier colour 'M'? |
| Settings: Reset order (sections), page bar Reset to default | undo | bin | Reset the order of the settings sections? / Reset the page bar? |
| Settings: theme Delete, telemetry recording Delete, pending report Delete | bin / text | bin | Delete the theme T? / Delete recording / Delete this report? |
| Settings: local AI Remove model / Stop using them | text | bin | Remove the model M? / Stop using your own model? |
| Settings > Devices: Remove (card), Remove the ones not connected, Remove Device Refs | bin / text | bin | Remove D (N devices) from your profile? (binds, modifiers, device axis curves, detent calibrations) |

x kept (close / cancel only): dialogs' Cancel, help card, profile options, History panel / compare, import result,
AI plan, relation tools, new relation form (Cancel), Lay out with AI / Auto Assign panels, visual assign picture,
Cancel Record, bind modifiers panel, multi view "Back to one picture", device icon picker, settings search, Stop the
local AI, auto expand notice, ignored warnings list, filter / sort / aircraft-filter chips, assistant context chip,
suggestion Dismiss, Close profile (the file stays).
