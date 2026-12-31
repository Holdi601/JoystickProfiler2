---
title: OpenKneeboard
status: full
order: 10
category: companion
support: OpenKneeboard
docs: openkneeboard.md
summary: OpenKneeboard with JoyPro: turn pages, show and hide the kneeboard and change its brightness with buttons of your stick, next to every game; which file JoyPro writes and what it never touches.
---
OpenKneeboard is not a game. It is a free Windows program that shows kneeboard pages over your flight sim. It has buttons of
its own, for example **next page** or **show or hide**. JoyPro reads those buttons, lets you bind them like the actions of a
game, and writes them back.

{{game-card}}

:::layer beginner
## Get it working in 3 steps

:::steps
1. **Import**<br>on the OpenKneeboard card of the Start page
2. **Bind its actions**<br>on the Relations page
3. **Export now**<br>keep OpenKneeboard closed
:::

**Before**: start OpenKneeboard once, then close it. It writes its settings then. Connect your devices.

The card is there when OpenKneeboard is installed. If JoyPro does not find it, choose its folder in **Settings > Games**.

## Import your OpenKneeboard buttons

1. Press **Import** on the OpenKneeboard card. Keep **Add to my profile**.
2. Press **Import now**. **See my relations** opens what came in. The names end in "(OpenKneeboard)".

No **Import** on the card? Then OpenKneeboard has no buttons yet. Go on with the next part.

## Bind a new action

1. Open **Relations** and press **New relation**.
2. Search for what it should do, with English words: `next page`, `show kneeboard` or `kneeboard brighter`. Pick the OpenKneeboard action.
3. Open **Binds**, press **Record input** and press the button on your stick.

Your button does its job in every game then. Take a button that no game uses. JoyPro's automatic setup leaves it free from then
on, and **Check** tells you when a game uses it too.

## Export to OpenKneeboard

1. **Close OpenKneeboard.** JoyPro refuses to write while it runs.
2. Open **Export** and tick the OpenKneeboard card.
3. Press **Export now**.
4. Start OpenKneeboard again.

## Common pitfalls

- **"OpenKneeboard is running"**: close it and export again. It reads its buttons only when it starts.
- **Nothing to import**: OpenKneeboard has no buttons yet, or you never started it. It writes its button file after its first start.
- **Wrong OpenKneeboard profile**: JoyPro uses the active one. The card names it when there are several. Switch the profile in
  OpenKneeboard, close it, then press **Look again** on the Start page.
- **A combination was skipped**: buttons pressed together must be on the same device.
- **An axis does not work**: OpenKneeboard knows only buttons and hats.

To put JoyPro's own layout pictures on the kneeboard, see
[[page:how-do-i/dcs-kneeboard.html|See my binds on the DCS kneeboard]].
:::

:::layer advanced
## Files JoyPro reads and writes

| File | What it is |
|---|---|
| `%LOCALAPPDATA%\OpenKneeboard\Settings\Profiles\<id>\DirectInput.json` | the buttons of one OpenKneeboard profile; JoyPro writes only the active one |
| `...\Settings\Profiles.json` | names the active and the default profile; only read |
| `...\DirectInput.json.jpbak` | the copy from before the first write, plus JoyPro's versioned backup store |

Older versions keep the file directly in `Settings` or in `Saved Games\OpenKneeboard`. JoyPro reads it there. It writes only
for the current version.

A profile without buttons of its own uses those of the default profile. The first export into such a profile writes the
complete list, so nothing is lost.

## The export modes

| Mode | What happens |
|---|---|
| **Only add** | Nothing is removed. A bind whose button already does something else is not written and gets a mark "Not written to the game". |
| **Update, keep the game's binds** | Another action on the same button is removed. |
| **Update, my profile wins** | As above, and an action you bind loses its other buttons on connected devices. |
| **Replace on my devices** | The devices you use keep only the actions of your profile. |
| **+ Also clear my other devices** | The same for connected devices your profile does not use. |

## What is never touched

- Devices that are not connected, and devices you told JoyPro to keep.
- Keyboard and mouse entries, and actions or buttons JoyPro does not know.
- Every other setting of OpenKneeboard.

When your profile and the file already agree, the file is not written at all.

## What JoyPro leaves out

OpenKneeboard is no game to fly. It is not in the automatic setup, the watcher, the statistics, the HUD, the cockpits or the
Virtual Joystick page.
:::

:::layer technical
## File format

`Devices` is a map from the DirectInput instance GUID to `ButtonBindings`, `ID`, `Kind` and `Name`. A binding has an `Action`
and `Buttons`. Buttons count from 0. Several numbers are pressed together; JoyPro turns them into a bind with modifiers. Hat
directions are 64-bit values. JoyPro handles buttons 1 to 128 and hats 1 to 4. It edits the text in place, so everything it
does not own stays as it was.

Checked with OpenKneeboard 1.12.16: a button exported by JoyPro switched one tab per press. Hats and buttons pressed together
come from its public source and were not tried in the program.

## Commands

[[cli:openkneeboard paths]] · [[cli:openkneeboard catalog]] · [[cli:openkneeboard scan]] · [[cli:openkneeboard import]] ·
[[cli:openkneeboard export]]
:::
