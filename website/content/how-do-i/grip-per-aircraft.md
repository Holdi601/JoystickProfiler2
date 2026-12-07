---
title: Fly each aircraft with its own grip
status: full
order: 12
summary: You change the grip on your stick base between aircraft, for example the F-16 grip for the Viper and the Hornet grip for the F/A-18. Tick one box, and JoyPro plans and draws each aircraft with its grip.
---
Some stick bases take several grips. You fly the F-16C with the Viper grip and the F/A-18C with the Hornet grip on
the same base. Tell JoyPro once which grip goes with which aircraft. Then every aircraft gets the buttons of its own
grip, and the pictures show the right grip.

Most people have one grip on their base. Then there is nothing to do here: leave the box unticked, and JoyPro uses
that grip for every aircraft.

:::steps
1. **Pick the grip**<br>that is on the base now
2. **Tick the box**<br>I swap grips on this base between aircraft
3. **Which grip for which aircraft?**<br>one answer per aircraft
4. **Use these buttons**<br>then write to your game
:::

:::layer beginner
## In the setup

1. Start the setup: **Set up step by step...** on the Start page.
2. On the **Devices** step, your base has a **Grip:** list. Pick the grip that is on the base now.
3. Tick **I swap grips on this base between aircraft** next to it. You only see this box for a base that takes more
   than one grip.
4. Go to the **Priorities** step and tick the aircraft you fly. The card **Which grip for which aircraft?** asks for
   each of them: "Which grip do you fly the F/A-18C with?". The grip on the base is picked already. Change it where
   you fly another grip.
5. Press **Next** up to the review. Each aircraft is planned on the buttons of its own grip. Then press **Use these
   buttons** and **Write to my game**.

**Always this grip** under an answer uses that grip for every aircraft and stops asking. **Ask per aircraft** asks
again.

## On the Layout page

You can also do it later on the **Layout** page:

1. Click your base on the left.
2. Tick **I swap grips on this base between aircraft** under the picture.
3. Above the tables, pick the game and the aircraft, for example "DCS · FA-18C_hornet".
4. Choose **For the FA-18C_hornet only**, then pick the grip in the grip list.

The page now says "The FA-18C_hornet has a grip of its own on this base." **Use the grip of all aircraft** takes it
back. **For all aircraft** changes the grip of every aircraft that has no grip of its own.

## What follows the grip

When you fly an aircraft, JoyPro shows the grip of that aircraft: the picture and the tables on the Layout page, the
cheat sheets, the DCS kneeboard, the HUD and **Where is what?**.

## A new aircraft

**Expand to a new aircraft or game...** asks too: "Which grip do you fly the F/A-18C with?". Your binds go to the new
grip by what they do, not by the button number. Your sensor switch on the Viper's DMS hat goes to the sensor switch
of the Hornet grip. See [[page:how-do-i/expand-to-new-aircraft.html|Give a new aircraft or game my buttons]].

:::tip You stopped swapping grips?
Untick the box. JoyPro asks "Use one grip for every aircraft?". Say yes, and every aircraft flies one grip again.
Ctrl+Z brings the answers back.
:::
:::

:::layer advanced
## Details

- The box is kept in your profile. It starts ticked when your profile already keeps a grip for an aircraft (also a
  profile from before the box).
- Unticked, the setup, Expand and the Layout page work as for a base with one grip: no grip question anywhere.
- An aircraft without an answer flies the grip picked for the base. When the base has grips only per aircraft (after
  **For the ... only**), JoyPro takes the grip known on that base and the plan says so. Pick another one for that
  aircraft if it is wrong.
- A second seat (WSO, RIO, CPG) flies with the grip of its aircraft.
- A grip without published button numbers gets functions only on its known controls, never on the spare inputs of
  the base.
- When you fly an aircraft with another aircraft's grip (the F/A-18C on the F-16 grip), each function of its own stick
  goes on the control that does the same job: trigger, weapon release, sensor control on the TMS hat, weapon select
  on the DMS hat, trim, nose wheel steering, autopilot disengage on the paddle.
- Expand lists what the other grip has no control for as not placed, with the reason. The binds of your other
  aircraft never change.
:::

:::layer technical
## Behind it

The box is [[cli:devices grips]] `swap <device> on|off`; the answers are `--grip "<device>@<aircraft>=<grip id>"`
(`"<device>@*"` for **Always this grip**) on [[cli:setup plan]] and [[cli:relations expand]]. The profile keeps them
(`AircraftGrips`, `GripSwapBases`). Reference: [[doc:device-reference|Device reference pictures]] and
[[doc:setup-wizard|Setup wizard]].
:::

## Related

- [[page:gui/setup-wizard.html|The setup wizard]]
- [[page:gui/layout.html|The Layout page]]
- [[page:getting-started/supported-devices.html|Supported devices]]
