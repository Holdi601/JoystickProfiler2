---
title: Dialogs and notices
status: full
summary: What shows over every page: confirmation windows, the game watcher's changes, Move to another button, Move to another relation, and the update prompt.
---
Some windows and panels show over whatever page is open: a question before JoyPro changes game files or the profile,
the changes a game made to its controls (the game watcher), **Move to another button** for a single action, **Move
to...** for several actions or relations, and the update prompt. This page describes each of them and every button in them.

:::video dialogs "Dialogs and notices"
:::

![A confirmation window over the Export page](shot:overlay-confirm)

:::layer beginner
## Confirmation windows

Before JoyPro does something that removes binds, overwrites files or replaces a lot of your profile, it asks. The
window names what happens ("Export to DCS with Replace? Binds of your devices that are not in your profile are
removed.") and offers:

- the main answer (for example **Export**, **Delete**, **Merge**),
- sometimes a second way (for example **Export first**),
- **Cancel**: nothing happens.

Some questions have **Do not ask again**. Settings > Confirmations lists them and switches them back on.

## The game watcher: "DCS changed its controls"

When you change binds inside a game and close it, JoyPro notices (if the game watcher is on, Start page). A panel
lists every change ("Landing Gear Up/Down: now on Throttle BTN 22") with a tick and the relation it belongs to. On top
it names the profile the changes go into ("Into your profile 'My sticks'") and says when the game changed the file and
when JoyPro last exported or read it.

A button you moved in the game ("F-16C_50: Landing Gear moved from Stick JOY_BTN5 to Stick JOY_BTN7") is one line that
asks what you meant:

- **The whole relation 'Gear'**: the relation goes to the new button, so every aircraft and game in it moves along (the
  line names them).
- **Only F-16C_50**: just this aircraft leaves the relation and goes into the relation picked below (the one already on
  the new button, or a new one); the others stay on the old button.

JoyPro picks the whole relation unless other aircraft of it stayed on the old button in the game, or the new button is
used by another relation in some of its aircraft (the line says so in red: taking the whole relation there would put
two relations on that button). A relation that only this aircraft (or game) uses simply moves; then the line says so
instead of asking.

- **Take over**: the ticked changes go into your profile.
- **Not now**: JoyPro keeps them, but does not ask at every start. It asks again when the game changes its files
  again. Until then the game's card on the Start page shows "2 changes waiting" with **Review**, which opens them at
  once.
- **Ignore these**: your profile stays as it is; the next export writes your profile over the game's changes.

Several profiles that export to the same game: each profile keeps its own record of the game. What you took over or
ignored in one profile is still offered to the others. A profile is never asked about a game it was never exported
to, and the export of another profile is not offered as a change.

## Move to another button

A relation is one button with all its actions. To move only one of them (one game's action) to another button, right-click
the action (Relations page) or a bind row (Binds page) and choose **Move to another button...**. Press the new button
(or pick device and input), then **Move**.

## Move to another relation

Selected actions of a relation (Ctrl/Shift+click, **Move to...**) or the actions of several selected relations
(**Move actions to...** in the Relations list) go to another relation. Pick **New relation** and type its name (it gets
the kind, axis or button, of the actions), or **Existing relation (same kind)** and pick it from the list (the search
box narrows it). **Move** does it in one step; Ctrl+Z undoes it.

## Updates

At start (and with **More > Check for updates**) JoyPro asks GitHub for a newer version. The prompt shows what is new
with **Update now**, **Later**, **Skip this version** and **Release page**.
:::

:::layer advanced
## Move to another button in detail

- The action joins the relation that already uses the new button; if none does, it gets a relation of its own named
  after it.
- **Keep the modifiers (Shift)**: the action keeps the shift buttons of its old bind (shown only when it had some).
- When the new button already has an action of the same aircraft, one aircraft cannot have two actions in one relation;
  you choose:
  - **Swap**: the other action goes to the old button.
  - **Replace**: the other action leaves that button and is unbound.
  - **Keep both**: the moved action gets its own relation on the same button; both fire when you press it.
- A preview line says what will happen; **Move** is one undo step (Ctrl+Z).

In four steps:

1. **Move to another button...** on an action or a bind row.
2. Record: press the new button, or type the device and input.
3. Is the button taken for these aircraft? Then choose **Swap**, **Replace** or **Keep both**.
4. **Move**: the action joins the relation on that button, or gets a new relation (one undo step). After the next
   export the action is on the new button in the game.

## The game watcher in detail

After the game closes, the watcher compares its controls with the last export and asks you:

| # | Who | What happens |
|---|---|---|
| 1 | You | Change binds in the game and close it. |
| 2 | JoyPro | Compares the game's controls with the last export or import. |
| 3 | JoyPro | Shows the panel "DCS changed its controls". |
| 4 | You | Tick the changes, pick the relations and press **Take over**. |
| 5 | JoyPro | Updates the profile (one undo step). |

Where several relations use the changed button, each row has a box to pick the relation, or **New relation** with a
name. Unticked rows count as ignored.

Did you bind a new button in several aircraft? JoyPro suggests one new relation for all of them. If one aircraft has
two commands on the button, the second one gets its own relation.

**All** and **None** above the list tick or untick every change at once: untick all, then tick the few you want, or
the other way round.

## Updates in detail

- **Update now** downloads the installer, checks it and starts it; JoyPro closes and starts again. Profiles and
  settings stay.
- **Later** asks again at the next start; **Skip this version** stops the question at start for this version (the
  manual check still shows it).
- After a manual check without news, the prompt says so and has **OK**.
:::

:::layer technical
## Behind the windows

- Confirmations: `Views/ConfirmWindow.axaml`, `MainWindowViewModel.Confirm.cs` (`ConfirmAsync` with an optional third
  answer), the remembered answers in `MainWindowViewModel.Confirmations.cs` (Settings > Confirmations).
- Game watcher: `MainWindowViewModel.GameSync.cs`; engine [[cli:sync status]], [[cli:sync diff]], [[cli:sync apply]],
  [[cli:sync accept]] ([[doc:sync-watcher]]).
- Move to another button: `MainWindowViewModel.MoveAction.cs`; engine [[cli:relations item move-to-input]].
- Move to another relation: `MainWindowViewModel.RelationMultiSelect.cs`; engine [[cli:relations item move-to]],
  [[cli:relations mass move-actions]] ([[doc:relation-multi-select]]).
- Updates: `MainWindowViewModel.Updates.cs`, the GitHub releases API ([[doc:updates]]).
:::

<!-- entry: click:HideClicked -->
<!-- easy: Makes this part go away. Click again to show it. -->
**Hide** / **Show again** while you change your view: the chosen part disappears when you are done, or comes back.
Key: Del. A part of a list row is hidden in every row.

<!-- entry: click:LargerClicked -->
<!-- easy: Picks the bigger box around this part. -->
**Choose the larger part**: picks the group around the chosen part, for example the whole card instead of one button.
Press it again for the next larger group.

<!-- entry: click:OpenClicked -->
<!-- easy: Opens this tab or section. -->
**Open it**: opens the chosen tab or section, so you can change the parts in it.

<!-- entry: click:PutBackClicked -->
<!-- easy: Puts this part back where it was. -->
**Put it back**: the chosen part goes back to the place, size and visibility JoyPro gives it.

<!-- entry: UndoViewChangeCommand -->
<!-- easy: Takes your last change back. -->
**Undo** takes the last change of your view back (Ctrl+Z).

<!-- entry: RedoViewChangeCommand -->
<!-- easy: Makes the change again. -->
**Redo** makes the change again (Ctrl+Y).

<!-- entry: EndViewEditingCommand -->
<!-- easy: Click this when you like your view. -->
**Done** ends changing your view (Esc does the same). It is saved already.

<!-- entry: click:ConfirmClicked -->
The main answer of a confirmation window; its text names the action ("Export", "Delete", "Merge", "Restore"). JoyPro
goes on with it. With **Do not ask again** ticked, this question is answered like this from now on.

<!-- entry: click:SecondaryClicked -->
A second way of going on, shown only where a question has one (for example "Export first" before an import, so changes
made in JoyPro are not lost). Its text says what it does.

<!-- entry: click:ThirdClicked -->
A further way, shown only where a question has one: **Open Windows Security** when Windows' Controlled folder access
blocks JoyPro's folder (allow JoyPro there), or **Start as administrator** when only the permission is missing.

<!-- entry: click:CancelClicked -->
Closes the question; nothing happens (also Esc).

<!-- entry: bind:IsSelected -->
Ticks this game change for **Take over**. Unticked changes are treated as ignored when you take over the others.

<!-- entry: bind:MoveWholeRelation -->
<!-- easy: Moves the whole relation to the new button. -->
**The whole relation '...'** (a button moved in the game): the relation that had the old button goes to the new one,
for all its aircraft and games; the text under it names what moves along. Picked for you unless other aircraft stayed
on the old button in the game or the new button is taken there. If the new button is used by another relation in some
of these aircraft (the red line), both relations are on it there afterwards and the check lists it. Engine:
[[cli:sync apply]] (Target `relation`). In the game: the other aircraft get the new button with the next export.

<!-- entry: bind:MoveOnlyThis -->
<!-- easy: Moves only this aircraft. -->
**Only ...** (for example **Only F-16C_50**, a button moved in the game): only this aircraft (or game) leaves the relation; pick below where its
action goes: the relation already on the new button, or a new relation with the name you type. The other aircraft stay
on the old button. Engine: [[cli:sync apply]] (Target `only` or the relation's name).

<!-- entry: bind:MoveActionKeepModifiers -->
The moved action keeps the modifiers (shift buttons) of its old bind on the new button. Unticked, it is bound to the new
button without them.

<!-- entry: bind:IsMoveActionSwap -->
The new button is taken for these aircraft: the action that is there goes to the old button of the moved action (the
two trade places).

<!-- entry: bind:IsMoveActionReplace -->
The new button is taken: the action that is there leaves it and is not bound any more (in the game it has no button
after the next export).

<!-- entry: bind:IsMoveActionKeepBoth -->
The new button is taken: the moved action gets a relation of its own on the same button, so both actions fire when you
press it in the game.

<!-- entry: bind:IsMoveNodesToNew -->
**New relation** (Move to...): the actions go to a new relation with the name typed below (suggested: the old name with
"(2)"). It has the kind of the actions (axis or button), no bind yet and no groups; bind it on the Binds page. A name
that is taken is refused with a note.

<!-- entry: bind:IsMoveNodesToExisting -->
**Existing relation (same kind)** (Move to...): the actions go to the relation picked in the list below. Only
relations of the same kind are listed, without the ones the actions come from; an action the target already has gains
the aircraft it lacked.

<!-- entry: RecordMoveNodesTargetCommand -->
**Press the button they go to** (Move to...): press it, then press the button (or move the axis, for axis actions)
the actions should go to. The relation of the same kind bound there is picked under **Existing relation**; with several
(e.g. one with a modifier) the list shows just those. Typing in the search shows every relation again. Press again to
stop waiting.

<!-- entry: bind:MoveNodesNewName -->
The name of the new relation (Move to... > New relation).

<!-- entry: bind:MoveNodesSearch -->
Narrows the list of relations (Move to... > Existing relation): every word must be in the name.

<!-- entry: CancelMoveNodesCommand -->
Closes **Move to...** without a change.

<!-- entry: ApplyMoveNodesCommand -->
**Move** (Move to...): moves the actions with their aircraft to the chosen relation in one step (Ctrl+Z undoes it). From
the Relations list, the relations left without an action are deleted with their binds. Engine:
[[cli:relations item move-to]], [[cli:relations mass move-actions]]. In the game: after the next export the actions
are on the input of the relation they went to.

<!-- entry: CancelMoveActionCommand -->
Closes **Move to another button** without a change (a recording that runs is stopped).

<!-- entry: CloseUpdatePromptCommand -->
Closes the update message that has nothing to install (for example "JoyPro is up to date").

<!-- entry: DontAskAgainBox -->
Shown only on questions you may switch off. Tick it and confirm with the main answer: from then on JoyPro does this
without asking (with **Cancel** the tick is not kept). Settings > Confirmations lists these questions and **Ask
everything again** turns them back on.

<!-- entry: ReviewAutoExpandCommand -->
<!-- easy: Shows what JoyPro left for you to check. -->
**Review** (the automatic expand's notice, bottom right): opens the Expand window with that aircraft or game ticked
and what the automatic expand left open as its plan (lines that were not sure, inputs that would do two things,
functions without a free input). Tick what you want and press **Insert into profile**. See
[[page:how-do-i/expand-to-new-aircraft.html|Give a new aircraft my buttons]].

<!-- entry: UndoAutoExpandCommand -->
<!-- easy: Takes the automatic expand back. -->
**Undo** (the automatic expand's notice): takes everything the automatic expand did back in one step, while it is the
last change of the profile. After other changes the notice says to use the history in the top bar. What was taken back
is not expanded again.

<!-- entry: InsertAutoExpandCommand -->
<!-- easy: Puts the new commands into your profile. -->
**Insert into profile** (the automatic expand's notice): places the sure lines of the prepared plan into your profile in
one step; Undo then takes exactly that step back. Nothing is written into a game; export on the Export page when you
are ready.

<!-- entry: NotNowAutoExpandCommand -->
<!-- easy: Hides the notice. -->
**Not now** (the automatic expand's notice): closes the notice. The same offer comes again only when something new appears.

<!-- entry: CloseAutoExpandNoticeCommand -->
<!-- easy: Hides the notice. -->
**Close** (the automatic expand's notice): hides it. The profile keeps what was done; Undo is still in the top bar.

<!-- entry: TakeOverGameChangesCommand -->
Puts the ticked changes the game made into the relations chosen in each row (or a **New relation** with the name you
typed); unticked rows count as ignored. One undo step (Ctrl+Z). If an action ends up in two relations, the notice says
so and the check lists it. Engine: [[cli:sync apply]]. In the game: nothing changes; the game already has these binds.

<!-- entry: PostponeGameChangesCommand -->
Closes the panel and keeps the game's changes as they are: nothing goes into the profile and nothing counts as seen.
JoyPro offers them again after the game's next change or the next start.

<!-- entry: SelectAllGameChangesCommand -->
**All** above the list of game changes: ticks every change. **Take over** then takes all of them.

<!-- entry: SelectNoGameChangesCommand -->
**None** above the list of game changes: unticks every change, so you can tick only the ones you want. **Take over**
takes only the ticked changes; the others count as ignored.

<!-- entry: IgnoreGameChangesCommand -->
Your profile stays as it is and the game's current controls count as known ([[cli:sync accept]]), so JoyPro does not
ask about these changes again. In the game: the next export writes your profile over the changes you made in the game.

<!-- entry: RecordMoveActionInputCommand -->
**Move to another button**: press it, then press the new button (or move the new axis for an axis action) on your
device; device and input are filled in. It uses the same recording settings as the Binds page. Press it again while
it waits to stop the recording.

<!-- entry: ApplyMoveActionCommand -->
Moves the action to the new button: it joins the relation already on that button, or gets a relation of its own, and
with a taken button your choice (swap, replace, keep both) is applied. One undo step (Ctrl+Z). Engine:
[[cli:relations item move-to-input]]. In the game: the action is on the new button after the next export; an import
before that brings the old button back.

<!-- entry: OpenReleasePageCommand -->
Opens the GitHub page of the offered release in your browser, to read the notes or download the installer yourself.
Also offered when an update failed.

<!-- entry: SkipUpdateVersionCommand -->
Closes the offer; JoyPro does not offer this version at start again. **Check for updates** still shows it, and
Settings > About JoyPro and updates > **Offer it again** takes the skip back. Saved in JoyPro's settings.

<!-- entry: UpdateLaterCommand -->
Closes the offer without updating. The check at the next start offers the version again; Settings > About JoyPro and
updates > **Install update** installs it before that.

<!-- entry: UpdateNowCommand -->
Downloads the new version with a progress bar, checks the download, closes JoyPro, installs the version and starts
JoyPro again. Your profiles and settings stay. If the download or the check fails, JoyPro stays as it is and the
message says why, with **Release page** to download it yourself.
