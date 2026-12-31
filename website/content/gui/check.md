---
title: Check
status: full
summary: Problems found by the check: errors, warnings and notes as cards in game words, with fixes, search, filters and order.
---
**Check** in the bottom bar runs the profile check and shows the results on the Export page under **Problems found
by the check**. What each kind of card means and how the fixes work: [[page:flows/check.html|The Check]].

:::video check-page "The Check page"
:::

![The Export page](shot:export)

:::layer beginner
## Using the list

- The line at the top counts the cards: "To look at: 0 errors, 1 warning, 0 notes".
- **Search** finds cards by relation, aircraft, button and command.
- The first box shows one kind (All problems, errors, warnings, notes); the second orders them (By relation, By
  aircraft, By game, By confidence).
- **Expand all** / **Collapse all** open or close every section.
- A card's blue button with a tick is JoyPro's suggestion; **More** has the other fixes; **Open '<relation>'** jumps
  to the relation with the card's commands marked.
- **Ignore** on a card keeps the binds as they are and hides the warning. It comes back by itself, marked **New** and
  "Shown again: now also on ...", when the command lands on one more button. So you work through the list once and
  afterwards see only what is new.
- **Reserved for another program**: a button you gave to another program (OpenKneeboard, VoiceAttack ...) also has a
  function in your profile. Move the function to another button, or remove the reservation. When one of your
  own OpenKneeboard binds gives the button to it, **Open the OpenKneeboard bind** leads there instead.
- **Used by another program**: the virtual joystick writes a virtual button that OpenKneeboard or VoiceAttack listens to.
  Change one of the two; JoyPro moves nothing by itself.
- **Ignored warnings (n)** (only while you ignored some) lists the hidden ones with **Show again** for each and
  **Show all again**. Typing "ignore list", "hidden" or "muted" into the search opens it too.
- **Check in its own window** shows the same list in a window of its own: put it next to the main window or on a
  second monitor, press **Open** on a card and fix the relation in the main window while the list stays. A fix in one
  list is a fix in the other; **Check again** in the window checks once more. With **Check opens this window** ticked (also in Settings > Simpler views), the bottom
  bar's **Check** opens it every time.
:::

:::layer advanced
## Fixing many at once

**Fix all with a rule** applies one rule to every card of a section, **Fix with AI** takes an instruction in plain
words; both show a **Preview** with a tick per change,
**Apply the ticked ones** applies them as one undo step. **Also right after imports and take-overs** runs the sure
fixes automatically after an import.
:::

:::layer technical
## Behind the page

`Views/Controls/CheckProblemsPanel.axaml`, `ViewModels/MainWindowViewModel.CheckCards.cs`,
`MainWindowViewModel.Duplicates.cs`, `Models/CheckIssueModels.cs`. Engine: [[cli:profile validate]],
[[cli:relations conflicts]], [[cli:relations duplicates]], [[cli:export-marks list]].
:::

<!-- entry: ValidateProfileCommand -->
<!-- easy: Looks for mistakes, like two jobs on one button. -->
Looks for mistakes and shows each one as a card. It only looks; it changes nothing. It runs the whole check (`engine profile validate --fail-on-warnings false`, then the conflicts, duplicates and export
marks) and builds the cards; nothing in the profile or the games is changed. The bottom bar's **Check** does the same
and opens the Export page.

<!-- entry: RunCheckCommand -->
<!-- easy: Looks for mistakes, like two jobs on one button. -->
The bottom bar's **Check**: runs the check and shows the problems on the Export page, or in their own window when
**Check in its own window** is ticked (Settings > Simpler views). Changes nothing.

<!-- entry: OpenCheckWindowCommand -->
<!-- easy: The list of mistakes in a window of its own. -->
Runs the check and shows the problems in a window of its own (`Views/CheckWindow.axaml`, the same list as here). Put
it next to the main window: **Open** on a card shows the relation there while the list stays. Asked again, the open
window comes to the front.

<!-- entry: bind:CheckInOwnWindow -->
**Check in its own window** / **Check opens this window**: the bottom bar's **Check** shows the problems in a window
of its own instead of on the Export page. Off by default, kept across restarts.

<!-- entry: ExpandAllCheckCardsCommand -->
Opens every section and card of the list.

<!-- entry: CollapseAllCheckCardsCommand -->
Closes every section, so only the section titles with their counts show.

<!-- entry: ToggleIgnoredWarningsCommand -->
"Ignored warnings (n)": opens or closes the list of the warnings you ignored with **Ignore** on their card. It shows
only while there are some. Each one is described with the card's words (the buttons with their relations, the aircraft
and the command) and has **Show again**, which puts the card back on the check (one Ctrl+Z takes it back). The search
above filters the list as well; searching for "ignore list", "hidden warnings", "dismissed" or "muted" opens it. An
ignored warning also comes back on its own when one more button, relation or command joins it: the card then says
"Shown again: now also on ..." and is marked **New**. Engine: [[cli:relations duplicates]] `--list-kept`,
[[cli:relations conflicts]] `--list-kept`, `--forget-kept --keys`.

<!-- entry: ShowAllIgnoredAgainCommand -->
Puts every ignored warning back on the check at once; the binds do not change. One engine command, so one Ctrl+Z
hides them all again. Engine: [[cli:relations duplicates]] `--forget-kept`.

<!-- entry: ToggleDuplicateRuleCommand -->
Opens the rule panel: one rule for every card of the section; **Preview** lists each change with a tick before
anything happens.

<!-- entry: ApplyDuplicatePreviewCommand -->
Applies the ticked changes of the preview in one engine command, so one Ctrl+Z takes them all back. In the game:
after the next export each fixed button does one thing.

<!-- entry: click:MoreFixesClicked -->
The other fixes of the card: switch it off on both buttons, move to another button, remove an unknown command, find
similar commands. Removing an unknown command (the bin) asks first and names the commands.

<!-- entry: ToggleDuplicateAiCommand -->
Opens the box **Fix with AI** (and closes **Fix all with a rule**): describe in a sentence where the actions of
"actions on in several relations" belong, for example "keep trim functions in the Trim relations, everything else in
the Mode Button relations". JoyPro reads simple sentences itself; the optional local AI only helps with the rest.
Nothing changes until you preview and apply.

<!-- entry: PreviewDuplicateRuleCommand -->
Shows what the chosen rule would change (a rule such as "keep it on the device ..." or "keep it in the relations named
..."), as a list of ticked lines "F-16C 'Trim Up': keep in 'Trim', off in 'Hat Up'" with how sure JoyPro is. Changes
nothing. Engine: [[cli:relations duplicates]] `--rule`.

<!-- entry: PreviewDuplicateInstructionCommand -->
Shows what your sentence would change, with "Understood: ..." and "Not understood: ..." lines so you see how JoyPro
read it. Changes nothing. Engine: [[cli:relations duplicates]] `--instruction ... --llm auto` (the local AI is used
only when it is switched on in Settings > Local AI).

<!-- entry: bind:IsTicked -->
One change of the preview. Untick the lines you do not want; **Apply the ticked ones** applies only the ticked lines.

<!-- entry: TickAllDuplicatePreviewCommand -->
Ticks every line of the preview, or unticks all of them when all are ticked already.

<!-- entry: CancelDuplicatePreviewCommand -->
Closes the preview without changing anything.

<!-- entry: Command -->
A fix of a card (the blue one with the tick is JoyPro's suggestion) or an **Open '<relation>'** button. A fix runs one
engine command, so it is one undo step (Ctrl+Z). **Open** shows the relation with exactly the card's commands and
aircraft marked; **Back to the check** above the relation's name (or **Back**, Alt+Left) returns to the card. In the
game: the fix takes effect at the next export.

**Ignore** (on "Same command on two buttons", "One button does two things" and "One button runs two commands"; it
was called "Keep both" before 2.6.1) changes no bind: the card goes away and JoyPro remembers it in the profile. It
comes back when the command lands on one more button (one more relation on the button, one more command in the
relation), marked "Shown again: now also on ...". In the list **Ignored warnings**, **Show again** puts one card back.

On "Same command on two buttons", **Replace '...' on <button> with...** is for the case where one button should do
something else (the [Dec] that should be [Inc]): the relation opens with **Add actions** searching for the command's
name and its aircraft as the filter. Tick the action that belongs there and press **Replace with the ticked**: it takes
the old command's place for those aircraft in one step (one Ctrl+Z).

<!-- entry: ToggleRowsCommand -->
"Show all n" / "Show fewer": the table "aircraft -> command" of a card shows its first rows; this opens the rest or
folds them again.

<!-- entry: bind:IsDetailsOpen -->
Opens the card's details: how sure JoyPro is about the suggestion and why, and where an unknown command came from
(the module version, the import). Built only while open, so a page with many cards stays fast.

<!-- entry: PreviewSureDuplicatesCommand -->
"Fix the sure ones (n of m at 90% or more)": shows a preview of JoyPro's suggested fix for every action on in several
relations that it is at least as sure about as the slider above says. Nothing changes yet; tick the lines you want and
press **Apply the ticked ones** (one undo step). Engine: [[cli:relations duplicates]]
`--rule suggested --min-confidence`.

<!-- entry: bind:AutoFixDuplicatesAfterImport -->
Off by default: when an import or a take-over of game changes puts an action into a second relation, JoyPro applies
its suggested fix at once if it is at least as sure as the slider says; the rest stays on the check for you. The
import's notice says how many were fixed (Ctrl+Z undoes it). Saved in JoyPro's settings.

<!-- entry: click:OpenMenuClicked -->
On a card whose actions are in more than two relations: a menu of those relations. Pick one to open it on the
Relations page with the card's actions marked; **Back** (Alt+Left) returns to the card.

<!-- entry: bind:IsExpanded -->
The arrow at the top right of a card: folds the card to its title or opens it again with the buttons, the sentence,
the table and the fixes. **Expand all** / **Collapse all** do it for every card.

<!-- entry: ShowMoreCommand -->
"Show n more (m not shown yet)": a section with many cards shows one page of them at first, so the page stays fast;
this adds the next page. The search finds every card, shown or not.
