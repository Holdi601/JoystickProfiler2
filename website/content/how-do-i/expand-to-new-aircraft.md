---
title: Give a new aircraft or game my buttons
status: full
order: 11
summary: You start flying something new. JoyPro gives it your buttons where your relations already do the same, lays out the rest your way, and shows you the plan first.
---
You fly the F-16 and now you start the F/A-18. Or Falcon BMS. Or you move from Elite Dangerous to Star Citizen. Your
stick already does a lot. JoyPro gives the new one the same buttons where it does the same thing. Only what is new
gets new buttons, placed the way you place yours.

:::steps
1. **Relations**<br>in the bar at the bottom
2. **Expand to a new aircraft or game...**<br>under the list
3. **Tick it**<br>then Make the plan
4. **Insert into profile**<br>then export on the Export page
:::

:::layer beginner
## Step by step

1. Open **Relations** in the bar at the bottom.
2. Press **Expand to a new aircraft or game...** under the list.
3. On the left, tick what you start playing. Open **DCS World** for its aircraft. Open an aircraft for its seats.
4. Press **Make the plan**. Nothing changes yet.
5. Look at the plan on the right. Each line has a tick:
   - **Joins your relation**: your button for this already exists. The new aircraft gets it too.
   - **New relation**: something you have no button for yet. JoyPro shows the free button it picked.
   - **Not placed**: no free button was left. The line says why.
6. Untick what you do not want. The bar at the top shows how many important functions have a button.
7. Press **Insert into profile**. Then open the **Export** page and export the game when you are ready.

Your relations keep their names, groups, modifiers and buttons. Nothing of yours moves.

## The card on the Start page

Did you install a new DCS module or a new game? The Start page shows **Something new to fly**. **Expand my
relations...** opens the same window with it ticked. **Not now** hides the card for it.

## Newer than your JoyPro

A module that came out after your JoyPro version works too. Is it missing from the list? Press **Read the controls
again** under the list. JoyPro reads the controls from the installed game (DCS does not
start). Then the new aircraft is in the list. When JoyPro notices it first, the card on the Start page has a **Read
the controls** button.

JoyPro may not know such an aircraft yet. Then it goes by the names of the commands. Some lines of the plan may say
"matched by its title, please check". Look at these before you insert the plan, and untick what is wrong.

## Another grip for the new aircraft

Do you fly the new aircraft with another grip on your stick base? Tick **I swap grips on this base between aircraft**
first (Layout page or setup). Then the window asks "Which grip do you fly the F/A-18C with?" under the list. Pick the
grip. Your buttons go to that grip by what they do, not by the button number: your sensor switch on the Viper's DMS hat
goes to the sensor switch of the Hornet grip. What that grip has no control for is listed as **Not placed**. The
binds of your other aircraft do not change. See [[page:how-do-i/grip-per-aircraft.html|Fly each aircraft with its
own grip]].

## Undo

Not happy? Press Ctrl+Z. Everything of the expand goes back at once.

## Let JoyPro do it by itself

Tick **Automatically expand new aircraft and new commands** at the bottom left of the window (or in **Settings** >
**Games**). From then on, when you install a new aircraft or game, or an update gives your aircraft new commands,
JoyPro makes the plan by itself. Nothing changes in your profile yet. A notice at the bottom right says what it would
add, for example "F-4E Phantom II: 41 commands ready to place, 3 to check".

- **Insert into profile** puts the sure lines on your buttons in one step. Then **Undo** takes all of it back.
- Lines JoyPro is not sure of are not inserted. They wait for you: press **Review** to see them.
- **Review** opens this window with the plan, so you can check every line first.
- **Not now** closes the notice. It comes again only when something new appears.

Nothing in the game changes until you export it on the **Export** page.

Aircraft you had before you ticked it are not touched. For them, use the window as above.
:::

:::layer advanced
## How JoyPro decides

- **Same function, same button.** A relation of yours that does what the new aircraft has (gear, flaps, trigger,
  countermeasures ...) gets its command. JoyPro knows this from its function catalog, the same one Auto Group uses.
  With the local AI set up, **Also ask the local AI** adds its opinion; what only the AI found is unticked.
- **One button, one job per aircraft.** When your relation's button already does something else in the new aircraft,
  the line is unticked and says so.
- **Your style for the new ones.** JoyPro learns from your profile: the button you use for each function, the device
  you put each kind of function on (weapons on the stick, lights on the throttle ...), how many modifiers you use (none
  if you use none; your modifier buttons never get a function of their own), your name prefix of a game and your
  groups.
- **Important functions** are flight controls, weapons, countermeasures and sensors used often. The numbers at the top
  follow your ticks.
- Relations that are a button position (each aircraft uses the button for something else) are left to you.
- Without a connected device JoyPro plans only the joins.
- **By function, not by command id.** When JoyPro reads the controls of a new aircraft, it can already put some of its
  commands into relations that have the same command id. Expand places these commands again, each where its function
  belongs. What you ticked yourself stays.
- **Newer than JoyPro.** An aircraft or game update JoyPro's function catalog does not know yet is matched by the names
  of its commands. JoyPro looks at every aircraft it knows that has a command of that name: when most of them use it for
  the same function, the new aircraft's command gets that function too. JoyPro's word list for functions fills the rest.
  A match that is not sure says "please check", and the automatic expand does not insert it. A game update that renamed
  its command ids keeps your joins too.
:::

:::layer technical
## Behind it

The window runs [[cli:relations expand]] (the plan, saved as JSON) and `relations expand --apply --only <ticked ids>`
(one profile version). The joins come from the fill of Manage with AI, the new relations from the Setup wizard's
planner with your relations kept as they are. The Start page card reads [[cli:relations expand targets]] in the
background when the Start page is idle. With the automatic expand on, the same look passes `--known` and, when
something is new, [[cli:relations expand auto]] runs in the background (below normal priority). Details:
[[doc:relation-builder]].
:::
