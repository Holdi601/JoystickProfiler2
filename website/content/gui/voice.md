---
title: Voice commands
status: full
summary: The Voice commands page: JoyPro makes commands for the program VoiceAttack from your profile, so you can say gear down instead of looking for the key.
---
Say it instead of pressing it. The program **VoiceAttack** listens to you and presses a key in your game. JoyPro makes
the commands for it from your profile, so you do not type them in by hand. JoyPro changes nothing in VoiceAttack: it
makes a file, and you import it.

You need VoiceAttack ([voiceattack.com](https://voiceattack.com)). Its trial takes one profile with 20 commands.

Is VoiceAttack on this PC? Then **Voice commands** is in the bottom bar. If not, open **Settings > Devices** and press
**Voice commands...**.

![The Voice commands page: what you say and which key it presses](shot:voice)

:::layer beginner
## Make your voice commands

1. Pick the **game** and, in DCS, the **aircraft**.
2. **Tick an action.** JoyPro proposes what you say and which key is pressed. Change both if you like. Two ways to say
   it: `gear down; wheels down`.
3. Press **Save**. The button shows how many changes there are. Did JoyPro add keys to your profile? Then it says so. Export the profile to the game too, so the game
   knows them.
4. Press **Make the file for VoiceAttack**.
5. In VoiceAttack open **Edit Profile**, press **Import Commands** at the bottom left, choose the file, press **Import**
   and **Done**.

:::ingame Say it
Say "gear down". VoiceAttack presses the key, and the gear comes down.
:::

## Choose the key

A voice command can only press keys. JoyPro takes the key of your profile. Without one it takes the key the game has
for the action, else a free one. You can type the key, or press the round button next to it and then the key.

## Changed something in VoiceAttack?

Press **Compare with VoiceAttack**. JoyPro lists every difference. Tick what you want and take it over. Your own commands
in VoiceAttack stay as they are.

![The comparison with VoiceAttack: every difference with a tick](shot:voice-changes)
:::

:::layer advanced
## Keys JoyPro adds

- A free key is one with Right Ctrl, Right Shift, both, or two keys of the left hand. Right Alt is never used: on many
  keyboards it is AltGr.
- A new key becomes one more input of the relation. Your button stays.
- A game that takes no keys from JoyPro, or keeps one input per action, gets none. The row says so. Then use the key you
  set in the game.

## What the comparison shows

| In VoiceAttack | Here |
|---|---|
| Phrase, key, time or button changed | a change, ticked |
| Command deleted | a change, not ticked; the key stays |
| Command built further, with more steps | JoyPro leaves it out of its files from then on |
| Your own command with a key of your profile | a proposal, not ticked |
| Any other command | not shown |

After you changed a phrase here, VoiceAttack may keep the old command beside the new one. The comparison then names the
old one.

## A command with a button

**Add a button** lets VoiceAttack start the command with a button of your device too. JoyPro reserves the button and puts
nothing else on it. VoiceAttack numbers your devices; choose the number once.

**Another button for a VoiceAttack command** also works for commands you made yourself. Pick the old button and press the
new one. JoyPro makes a file with the changed commands. Hat directions and two buttons together are not moved.
:::

:::layer technical
## Behind the page

- The commands are kept in the profile, per game and aircraft. Undo and the profile history include them.
- Engine: [[cli:voice suggest]], [[cli:voice add]], [[cli:voice set]], [[cli:voice export]], [[cli:voice read]],
  [[cli:voice move-button]].
- VoiceAttack's file format is not documented. JoyPro writes the XML form and reads the XML and the compact form.
  Reference: [[doc:voice-commands]].
:::

<!-- entry: bind:VoiceOnlyChosen -->
<!-- easy: Shows only the actions you ticked. -->
**Only ticked ones**: hides every action without a voice command. Nothing changes; take the tick away to see all again.

<!-- entry: ReloadVoiceCommand -->
<!-- easy: Shows the saved voice commands again. -->
**Read again**: loads the voice commands from the profile again. Changes you did not save are lost.

<!-- entry: bind:IsChosen -->
<!-- easy: Ticked: this one is used. -->
The tick in front of a line: a ticked action gets a voice command, and a ticked change from VoiceAttack is taken over.
Nothing happens until you save or take the changes over.

<!-- entry: label:Press this, then the key -->
<!-- easy: Click it, then press the key on your keyboard. -->
Records the key of this voice command: press it, then the key, with Ctrl, Shift or Alt if you like. Save to keep it.
Nothing is sent to a game while it waits.

<!-- entry: label:Add a button -->
<!-- easy: Click it, then press a button on your stick. -->
**Add a button**: VoiceAttack then starts this command with the button too. JoyPro reserves the button, so nothing else
is put on it.

<!-- entry: SaveVoiceCommand -->
<!-- easy: Keeps your voice commands in the profile. -->
Saves the ticked voice commands in your profile; commands you unticked are removed. The page names the keys that are added
to the profile. One undo step. Engine: [[cli:voice add]], [[cli:voice set]].

<!-- entry: TickVoiceCommand -->
**Tick all** / **Tick none**: ticks or unticks every action the list shows now. Search first to tick only some of them.

<!-- entry: MakeVoiceFileCommand -->
<!-- easy: Makes a file. You import it in VoiceAttack. -->
Writes the saved voice commands of this game and aircraft into a file for VoiceAttack. The steps to import it show
below. Engine: [[cli:voice export]].

<!-- entry: ShowVoiceFileCommand -->
<!-- easy: Opens the folder with the file. -->
**Show the file**: opens the folder with the file for VoiceAttack in Windows Explorer. Nothing changes.

<!-- entry: GoExportCommand -->
**Open the Export page**: goes to the page that writes your profile into the game. Export after keys were added for voice
commands, so the game knows them.

<!-- entry: ReadVoiceBackCommand -->
<!-- easy: Looks for changes you made in VoiceAttack. -->
Reads VoiceAttack's commands and lists what differs from your profile. VoiceAttack is not changed, and nothing here
changes before you take it over. Engine: [[cli:voice read]].

<!-- entry: TakeVoiceChangesCommand -->
<!-- easy: Takes the ticked changes into your profile. -->
Puts the ticked changes from VoiceAttack into your profile. The others stay as they are here. One undo step.

<!-- entry: MoveVoiceButtonCommand -->
<!-- easy: Pick the old button first. Then press the new one. -->
**Press the new button**: the VoiceAttack commands on the old button move to the button you press. JoyPro writes a file
with them to import in VoiceAttack. Engine: [[cli:voice move-button]].

<!-- entry: label:No button for this command any more -->
The bin next to the button: VoiceAttack no longer starts this command with it. JoyPro asks first. The spoken command
stays.

<!-- entry: click:ChooseFileClicked -->
**Choose a file...**: compares with a profile you exported in VoiceAttack, or with a copy of its data file. The file is
only read.

<!-- entry: OpenSettingsSectionCommand -->
**Buttons used by other programs**: opens the settings where all buttons reserved for other programs are listed.
