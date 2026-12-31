---
title: Supported devices
status: full
order: 40
summary: Is my stick, throttle or pedal supported? Every device in JoyPro's catalog, by maker.
---
**Every joystick, throttle, pedal, button box and game controller that Windows sees works with JoyPro**, also when it is
not in this list. JoyPro reads all of them the same way: you press a button, JoyPro sees it.

The list below is JoyPro's device catalog. For a device in it, JoyPro also knows:

- what the device is (stick, throttle, pedals ...), so **Set it all up for me** can plan which hand does what;
- often a picture with the buttons marked, so the Layout page shows your binds on the device;
- the names of its buttons ("Trigger", "TMS forward") instead of "Button 3". TMS, DMS and CMS hats read forward / aft
  / left / right / depress, as printed on the grips.

A device that is not in the list still works for binding, import and export. JoyPro asks you once what it is (stick,
throttle, pedals ...), and the Layout page draws a plain picture for it. **Use my own picture...** puts a photo of your
device in its place.

JoyPro shows the wrong model? Press **Wrong device?** on the device's card (on the Start page under **Picture and
model**) and pick the real one from the list. JoyPro remembers it.

Is only the grip on your base wrong? Press **Wrong device?** and pick your grip: the grips that fit the base are at
the top of the list. JoyPro sets the grip and sends no report.

Some products report the same name and USB id, for example the WinCtrl F/A-18 UFC1 + HUD1 and the CarrierAce
UFC 2.0 + HUD, or a MOZA MTP throttle with the MTLP panel on the AB9's port. JoyPro then asks once which one you have (the
orange **Which model?** on the device card).

A stick base that takes several grips asks which grip is on it. Do you change grips between aircraft? See
[[page:how-do-i/grip-per-aircraft.html|Fly each aircraft with its own grip]].

:::tip My device is missing
Tell us on the [Discord](https://discord.gg/yK4gQA9xgk) or in a GitHub issue. The **support file** (**Send report** on the **Reports** page)
lists your devices with their USB ids; that is all we need to add one.
:::

## The catalog

"USB id" is the number pair Windows reports for the device (vendor and product). "By name" means JoyPro recognises the
device by the name Windows shows. "Buttons marked" means JoyPro has a picture of this model with every button marked.

{{device-list}}
