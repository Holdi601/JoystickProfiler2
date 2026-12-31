namespace JoyPro.Gui.Models;

// The engine's English texts of Auto-Assign, the Setup wizard and Lay out with AI (engine/SetupWizard/SetupPlanner.cs,
// SetupRoles.cs, SetupPlanJson.cs, SetupImportance.cs, SetupPhases.cs, engine/EngineSetupWizard.cs, EngineAutoAssign.cs,
// EngineDeviceKb.cs, EngineLayout.cs, LayoutPhrases.cs) for the localization tool; shown through Services/EngineText.cs,
// which translates a sentence whole or clause by clause.
internal static class EngineTexts
{
    // Why a function is where it is, and why not.
    public static readonly string[] Reasons =
    [
        N("translation on the left stick (space sims)"), N("on a labelled switch ({0}): no free unlabelled input left"), N("the panel label \"{0}\""), N("where the real aircraft has it"),
        N("its own position"), N("a fitting position (preference {0})"), N("a free grip button behind {0}"), N("the best free input left"),
        N("survival-critical: behind {0} (no grip input left without a modifier)"),
        N("an in-flight essential takes the place of a function that is none"),
        N("the whole set on one hat (it outranks what was there)"), N("the whole set on one hat behind {0} (no hat free without a modifier: slower, but looking around stays)"),
        N("your own control from before"), N("on/off pair on one switch"), N("together with its group on one hat"), N("air to air layer of the mode switch"), N("air to ground layer of the mode switch"), N("your preference"),
        N("moved by you"), N("swapped by you"),
        N("needs an MFD device"), N("no axis on the devices the hands reach for {0}"), N("no button on the devices the hands reach for {0}"),
        N("no fitting axis (flight axes only take their own functions)"), N("no fitting input (grips keep cockpit panel functions off; no panel button left)"),
        N("every fitting input is taken by more important functions of {0} (best: {1} = {2})"),
        N("every fitting axis is taken by more important functions of {0} (best: {1} = {2})"),
        N("every fitting input is taken by more important functions of the same aircraft (best: {0} = {1})"),
        N("every fitting input is taken by a function of another aircraft you didn't pick (best: {0} = {1})"),
        N("every fitting axis is taken by a function of another aircraft you didn't pick (best: {0} = {1})"),
        N("no hat with the free up direction for its set ({0}): a set goes together on one hat or not at all"),
        N("no hat with the free down direction for its set ({0}): a set goes together on one hat or not at all"),
        N("no hat with the free left direction for its set ({0}): a set goes together on one hat or not at all"),
        N("no hat with the free right direction for its set ({0}): a set goes together on one hat or not at all"),
        N("no hat with the free press direction for its set ({0}): a set goes together on one hat or not at all"), N("every fitting input is taken"),
        N("your own modifier"), N("the pinky lever / button, the classic shift"), N("a grip button JoyPro reserved as shift"), N("a base button JoyPro reserved as shift"),
        N("the aircraft already have it on another input ({0})"),
        N("mode switch up: the air to air layer"), N("mode switch down: the air to ground layer"), N("mode switch up: the air to ground layer"), N("mode switch down: the air to air layer")
    ];

    // The plan's notes and warnings.
    public static readonly string[] Notes =
    [
        // (2.7.7 Expand: aircraft newer than the catalog)
        N("Newer than JoyPro's catalog ({0}): {1} commands matched by their titles."),
        // (round 8, review 6 M1 / M5: said, never silent)
        N("Countermeasures: no grip button is left for the flares, not even behind a shift ({0}): put them on a button yourself in the review - they keep you alive."),
        N("Countermeasures behind a shift ({0}): no grip button was left for them without a modifier - hold the shift button, then press them."),
        N("Head tracking: no input is left for the view recenter ({0}): use the recenter key of your tracking software (TrackIR, OpenTrack, Tobii, the VR headset)."),
        N("Looking around: no free hat and no button for a shift on your devices ({0}): use the game's own view keys or the mouse, or set up head tracking."),
        N("Looking around: no input is left for the view recenter ({0}): use the game's own recenter key."),
        N("Zoom: no input is left for zooming ({0}): use the game's own zoom keys or the mouse wheel."),
        N("Throttle: no lever, slider or throttle wheel on your devices ({0}): a throttle on a spring-return stick axis would snap back - use the game's throttle keys or add a throttle."),
        N("Looking around in {0}: no spring-centred axis is left for the look axes - {1} stays free for it: turn it into the look axes with Hat to axes (virtual functions) or set it as the view hat in the game."),
        N("Looking around in {0}: no spring-centred axis and no free grip hat on your devices (a hardware limit): use the mouse, the game's view keys or head tracking."),
        N("Only {0} free buttons on the sticks for the {1} most important functions of {2}: JoyPro added {3} modifier although you asked for none."),
        N("Only {0} free buttons on the sticks for the {1} most important functions of {2}: JoyPro added {3} modifiers although you asked for none."),
        N("Only {0} free buttons on the sticks for the {1} most important functions: JoyPro added {2} modifier although you asked for none."),
        N("Only {0} free buttons on the sticks for the {1} most important functions: JoyPro added {2} modifiers although you asked for none."),
        N("Only {0} free buttons on the sticks for the {1} most important functions of {2}: JoyPro added {3} modifier although you asked for at most {4}."),
        N("Only {0} free buttons on the sticks for the {1} most important functions of {2}: JoyPro added {3} modifiers although you asked for at most {4}."),
        N("Only {0} free buttons on the sticks for the {1} most important functions: JoyPro added {2} modifier although you asked for at most {3}."),
        N("Only {0} free buttons on the sticks for the {1} most important functions: JoyPro added {2} modifiers although you asked for at most {3}."),
        N("Only {0} of the {1} modifiers you allowed were needed."),
        N("No free hat for {0} of {1}: JoyPro added {2} modifier although you asked for none."),
        N("No free hat for {0} of {1}: JoyPro added {2} modifiers although you asked for none."),
        N("No free hat for {0} of {1}: JoyPro added {2} modifier although you asked for at most {3}."),
        N("No free hat for {0} of {1}: JoyPro added {2} modifiers although you asked for at most {3}."),
        N("Phase layers: not needed, the functions fit without the mode switch."),
        N("{0} display / keypad commands left out: no MFD or keypad device in this setup."),
        N("{0} display key commands left out: no MFD device in this setup."),
        N("{0} keypad commands left out: no keypad device in this setup."),
        N("{0} new relations for {1} aircraft / games"), N("{0} functions placed, {1} not placed, {2} of your binds kept."),
        N("Placement {0} % toward the real aircraft: the same button for the same job in every aircraft."),
        N("Placement {0} % toward the real aircraft: aircraft whose real HOTAS has a function elsewhere got their own relation ({1} split relations). Positions from the {2}."),
        N("Phase layers on the mode switch {0} ({1})"), N("up = air to air, down = air to ground"), N("up = air to ground, down = air to air"),
        N("up = air to air"), N("up = air to ground"), N("down = air to ground"), N("down = air to air"),
        N("the centre / the other position is the normal layer. Flight, take-off and landing functions stay on the normal layer."),
        N("Modifier \"{0}\" = {1} {2}"), N("{0} functions on its layer."),
        N("Cockpit entry not found: {0}"), N("Not in the local DCS database (refresh it to include them): {0}"),
        N("The function map could not be used: {0}"), N("Function map: {0} more actions the catalog does not list.")
    ];

    // Device roles, the reasons JoyPro proposed them, and the rules of the plan.
    public static readonly string[] Roles =
    [
        N("Main stick (right hand)"), N("Stick for helicopters"), N("Left stick (space sims)"), N("Throttle (left hand)"), N("Collective (helicopters)"),
        N("Pedals"), N("Panel / button box"), N("Keyboard joystick (extra)"), N("Virtual device (kept as is)"), N("Not used"),
        N("virtual device: binds on it are kept, the plan does not use it"), N("keyboard with joystick mode: an extra, kept for your keyboard binds"),
        N("rudder pedals: yaw / rudder and toe brakes"), N("collective: the helicopters' collective and throttle"), N("throttle: the left hand for aircraft"),
        N("main stick: the right hand in every aircraft"), N("left-hand stick: translation in space sims"), N("also the throttle side (no throttle)"),
        N("panel / button box: system switches where their type and label fit"),
        N("a second left-hand stick: an alternative (one device per hand)"), N("a second right-hand stick: an alternative (one device per hand)"),
        N("a second {0}: an alternative (one device per hand)"), N("choose \"Stick for helicopters\" to fly helicopters with it"),
        N("unknown device: used like a button box"),
        N("gamepad: both hands (no joystick connected): left stick pitch and roll, triggers rudder, right stick throttle"),
        N("gamepad: a joystick is connected, which flies better"), N("a second gamepad: an alternative (one device for both hands)"),
        N("Button numbers not published for {0}: JoyPro assumed the usual order (button 1 = trigger, hat 1 = the first hat). Check them in the review."),
        N("JoyPro does not know the exact model of {0}. It is set up like a usual joystick: moving it steers, button 1 fires, the first hat trims. Check it in the review."),
        N("JoyPro does not know the exact model of {0}. It is set up like a usual throttle: its first lever is the throttle, its buttons get the other functions. Check it in the review."),
        N("JoyPro does not know the exact model of {0}. Its buttons get functions by their numbers. Check it in the review."),
        N("Right hand: {0} in every aircraft."), N("Right hand: {0} in every aircraft except helicopters ({1})."), N("Right hand: no main stick chosen."),
        N("Left hand in aircraft: {0} (throttle, airbrake, sensors)."), N("Left hand: no throttle: throttle functions go on the main stick and panels."),
        N("Helicopters: the collective is {0}"), N("the throttle {0} stays with the aircraft."), N("the throttle is not used."),
        N("Helicopters: no collective: the collective goes on the throttle axis of {0}."),
        N("Space sims: translation on the left stick {0} (X = strafe left/right, Y = forward/back, twist = up/down), its buttons for the ship."),
        N("Space sims: no left stick: translation on the throttle's mini-stick, axes and hats ({0})."),
        N("Pedals: yaw / rudder and toe brakes on {0}."), N("Panels: system switches (gear, lights, master arm ...) where their type and label fit: {0}."),
        N("{0}: an extra, kept for your keyboard binds (the plan does not bind it)."), N("{0}: virtual, its binds are kept."), N("Not used: {0}."),
        N("Flight controls"), N("Weapons, countermeasures, sensors"), N("Systems"), N("Views and comms"), N("Display keys"),
        N("Flying"), N("Take-off and landing"), N("Navigation"), N("Air to air"), N("Air to ground"), N("Comms"), N("Views"),
        // (owner list 2026-11-28: keypads and display keys laid out)
        N("UFC / keypad panel"), N("MFD bezel panel"), N("Numpad (for cockpit keypads)"),
        N("Keyboard for cockpit keyboards"), N("MFD bezel panel: the display keys (OSB) and rockers of the aircraft's displays"), N("UFC / keypad panel: the cockpit keypad's keys, digits on digits"),
        N("the keyboard: the cockpit keypads' keys in the game's keyboard column (only when you choose it)"), N("Keypads and display keys: the cockpit keypads' keys (digits on digits) and the displays' keys: {0}."), N("A panel with the role \"UFC / keypad panel\" or \"MFD bezel panel\", or the keyboard as \"Numpad (for cockpit keypads)\", lays them out."),
        N("Cockpit keypads on your keyboard: {0}"), N("They go into DCS's keyboard column. Export with \"DCS: keep keyboard defaults\" off; only DCS's default keys on these keys go, for these aircraft only, after a backup."), N("the modifier you chose for the letters of the cockpit keyboards"),
        N("a keypad panel"), N("an MFD bezel panel"), N("your numpad"),
        N("your numpad + keyboard"), N("other panel buttons"),
        // (2.7.7) neutral throttle title, a second throttle / quadrant, pedals JoyPro cannot name
        N("Throttle"), N("Second throttle / quadrant"),
        N("throttle: the aircraft's throttle (and the helicopters' collective when there is no collective)"),
        N("second throttle / quadrant: its levers and switches take extra functions where they fit (flaps, speed brake, engines); the main throttle keeps the throttle"),
        N("Second throttle / quadrant: {0} takes extra functions on its levers and switches where they fit; the throttle stays on {1}."), N("the main throttle"),
        N("a second set of rudder pedals: an alternative (one set for the feet)"), N("Rudder pedals (model unknown)"),
        // (2.7.7) the numbered drawing beside a photo without known spots (CalloutBeside)
        N("Where each number is (JoyPro's drawing)")
    ];

    // Changing the plan by hand.
    public static readonly string[] Edits =
    [
        N("\"{0}\" is your own bind; it stays."), N("That input is not part of the plan's devices."), N("Unknown modifier: {0}"),
        N("That input is a modifier button."), N("Already used for the same aircraft by \"{0}\"; swap them instead."),
        N("Your own binds stay; only the plan's new binds can be swapped."), N("An axis and a button cannot be swapped."),
        N("Both functions need a place to swap; use Move for a function that is not placed."),
        N("The swap would put a function on an input another relation of the same aircraft uses."), N("Its input is used for the same aircraft now; move it instead."),
        N("\"{0}\" and \"{1}\" share {2} in the same aircraft."), N("\"{0}\" on {1} would not work while the mode switch is on \"{2}\" (\"{3}\").")
    ];

    // Auto Assign: devices, warnings, the explanation.
    public static readonly string[] AutoAssign =
    [
        N("grip told apart by the inputs it reports"), N("other grips report the same"), N("pick yours if it is one of them (--grip)"),
        N("several grips fit this base"), N("pick one (--grip)"), N("not in the device catalog"), N("generic layout from its {0} buttons"),
        N("not connected (added from the catalog)"), N("exchange it for the real device once connected"),
        N("Pick the grip of every device with several grip choices (--grip \"<device>=<grip id>\"); those devices are left out until then."),
        N("Devices with the same role as another one are left out (one bind per function): {0}. Use --ignore-device on the other one to use them instead."),
        N("Phase layers: no latched mode switch on your devices (a 2- or 3-position toggle switch on a base or collective)."),
        N("No usable device: connect your devices or add them from the catalog (--add-device)."),
        N("{0} ({1} aircraft)"), N("wanted"), N("before"), N("{0} (with a modifier)"), N("not assigned"), N("{0} (strong match)"), N("used by {0}")
    ];

    // Control names of DeviceVocabulary (engine/DeviceReference/DeviceVocabulary.cs): the parts and their directions
    // (Services/ReadableNames.Vocabulary translates only names of this list).
    public static readonly string[] VocabularyNames =
    [
        N("Button {0}"), N("Hat {0}"), N("Base button {0}"), N("Throttle hat {0}"), N("Thumb button {0}"), N("TMS hat"), N("Selector {0}"),
        N("Trim hat"), N("Trigger"), N("Base toggle {0}"), N("Throttle button {0}"), N("Toggle {0}"), N("CMS hat"), N("DMS hat"), N("Thumb stick"),
        N("Encoder {0}"), N("3-way toggle {0}"), N("Yoke button {0}"), N("Quadrant button {0}"), N("Collective hat {0}"), N("Base encoder {0}"),
        N("Mic switch"), N("Yoke hat {0}"), N("Index button {0}"), N("Pinky button"), N("Weapon release"), N("Quadrant detent {0}"), N("Rotary {0}"),
        N("Key {0}"), N("Pinky lever"), N("Yoke rocker {0}"), N("Gear lever"), N("Base rotary {0}"), N("Collective button {0}"), N("Flaps lever"),
        N("Yoke switch {0}"), N("Quadrant toggle {0}"), N("Flip trigger"), N("Lower index button"), N("Speed brake"), N("Collective switch {0}"),
        N("Dogfight switch"), N("Boat switch"), N("Base selector {0}"), N("China hat"), N("Pinky switch"), N("Quadrant lever {0}"),
        N("Second thumb stick"), N("Cage button"), N("Coolie hat"), N("Brake lever"), N("Twist"), N("Collective ministick"), N("Stick roll"),
        N("Stick pitch"), N("Yoke roll"), N("Yoke pitch"), N("Throttle"), N("Left throttle"), N("Right throttle"), N("Friction"), N("Rudder"),
        N("Left toe brake"), N("Right toe brake"), N("Collective"), N("Throttle twist"), N("Slider"), N("Slider {0}"), N("Wheel {0}"), N("Axis {0}"),
        N("Throttle axis {0}"), N("Stick (roll / pitch)"), N("Yoke (roll / pitch)"), N("Ministick"), N("Throttle ministick")
    ];

    public static readonly string[] VocabularyDirections =
    [
        N("up"), N("down"), N("left"), N("right"), N("press"), N("first stage"), N("second stage"), N("clockwise"), N("counter-clockwise"),
        N("up-right"), N("up-left"), N("down-right"), N("down-left"), N("forward"), N("back"), N("aft"), N("depress"), N("center"), N("mid"), N("push"), N("pull"), N("in"),
        N("out"), N("X"), N("Y"), N("position {0}")
    ];

    // Lay out with AI: reasons and notes.
    public static readonly string[] Layout =
    [
        N("curvature {0}, dead zone {1}"), N("vJoy, the physical devices hidden from the game"), N("the physical devices"),
        N("the {0} commands of \"{1}\" ({2}) get a relation of their own"),
        N("\"{0}\": some of its DCS commands serve {1} and other aircraft at once ({2}); they stay."),
        N("No {0} in your setup for: {1}"), N("No bound axis relation of that kind for: {0}"),
        N("The local AI model was not asked: {0}"), N("The local AI model did not start: {0}"), N("The local AI model did not answer: {0}")
    ];

    // One way per function, the wheel brake fitted to the hardware, pairs and the same input for every aircraft
    // (engine/SetupWizard/SetupVariants.cs, SetupPlanner.cs; a note is "One way per function; <family>; <form>; <reason>").
    public static readonly string[] Variants =
    [
        N("One way per function"),
        N("Landing gear"), N("Flaps"), N("Speed brake"), N("Master arm"), N("Tail hook"), N("Canopy"), N("Gun arm / safety"), N("Alternator"), N("Battery"),
        N("Master mode (NAV / A-A / A-G)"), N("Night vision"), N("Radar mode"), N("Weapon select"), N("Wing fold"), N("Change seat"), N("Exterior lights"),
        N("one toggle button"), N("next / previous"), N("separate buttons"), N("its most important position only"), N("left out"), N("one button per position"),
        N("inputs are short ({0} buttons for {1} functions of {2})"), N("inputs are short ({0} buttons for {1} functions)"), N("there is room ({0} buttons for {1} functions)"),
        N("you asked for one input (toggle / cycle)"), N("you asked for separate buttons"), N("a switch of your devices is labelled for it"),
        N("both positions fit one latched switch of your devices"), N("separate buttons would have taken an input a more important function needs"),
        N("the game has no one-button command for it"), N("the game has no separate commands for it"), N("the other form found no input"),
        N("One wheel brake on your one brake axis for both wheels (each aircraft's both-brakes command, else its left and right brake together)."),
        N("The wheel brake is a button (no toe brakes or brake lever on your devices)."),
        N("Wheel brake left / right buttons for {0} (they steer on the ground by braking one wheel)."),
        N("Wheel brake left / right (steering on the ground)"), N("the aircraft steer on the ground by braking one wheel, and there is room"),
        N("inputs are short (the one wheel brake input brakes both wheels)"),
        N("No free button for the landing gear of {0}: JoyPro added {1} modifier although you asked for none."),
        N("No free button for the landing gear of {0}: JoyPro added {1} modifiers although you asked for none."),
        N("No free button for the landing gear of {0}: JoyPro added {1} modifier although you asked for at most {2}."),
        N("No free button for the landing gear of {0}: JoyPro added {1} modifiers although you asked for at most {2}."),
        N("the same input as for the other aircraft that have it"), N("the other half of its pair"), N("next to the other half of its pair"),
        N("its other half ({0}) found no input, and one half of a pair alone is no use")
    ];

    // Inputs reserved for other programs (engine/EngineReservedInputs.cs, SetupWizard/SetupReserved.cs, EngineDeviceReplace.cs,
    // EngineExpandGrips.cs).
    public static readonly string[] Reserved =
    [
        N("Left free for other programs: {0}."),
        N("{0} on {1} is reserved for {2}, but {3} uses it"), N("{0} on {1} is reserved for {2}, but {3} use it"),
        N("Reserved for {0}: {1} -> {2} of the new device. Choose the new input in {3} too."),
        N("Reserved for {0}: {1} -> {2} of the new device. Export to {3}, so that it uses the new button."),
        N("Reserved for {0}: {1} has no matching input on the new device. The reservation stays on {2}."),
        N("{0} on the new device is reserved for {1}"),
        N("\"{0}\" would be on {1} of the {2}, which is reserved for {3}"),
        N("Still reserved on the old device, because the new one has another reservation there: {0}."),
        N("The list of reserved inputs could not be saved ({0}): {1}"),
        N("The buttons reserved for other programs are still listed under the old name '{0}'. Reserve them on '{1}' again."),
        N("The list of reserved inputs could not be read ({0}): {1}"),
        N("The list of reserved inputs is damaged and is not used ({0}). JoyPro keeps a copy of it when you reserve an input again."),
        N("The damaged list was kept as {0}."),
        N("another program"), N("the other program"), N("the modifier {0}"),
        N("The buttons reserved for other programs stay on {0}: those programs still listen to it.")
    ];

    // The buttons read from OpenKneeboard and VoiceAttack (engine/EngineReservedImport.cs).
    public static readonly string[] ReservedImport =
    [
        N("Choose which of your devices this joystick is."), N("This device is not connected and not in your profile."), N("Already reserved for {0}."),
        N("{0} shortcut was left out: JoyPro cannot read it (a hat or the mouse wheel). Reserve it by hand if you use it."),
        N("{0} shortcuts were left out: JoyPro cannot read them (a hat or the mouse wheel). Reserve them by hand if you use them."),
        N("OpenKneeboard has no settings on this PC. Start it once, or choose its DirectInput.json."),
        N("OpenKneeboard's button file could not be read."), N("OpenKneeboard's button file was not found: {0}. Start OpenKneeboard once, or choose the file."),
        N("VoiceAttack's commands were not found on this PC ({0}). Choose the file VoiceAttack.dat."),
        N("JoyPro cannot read this file: it is damaged or from another version of VoiceAttack. You can reserve the buttons by hand."),
        N("JoyPro cannot open this file. Close VoiceAttack and try again, or reserve the buttons by hand."),
        N("JoyPro could not read every VoiceAttack profile ({0} left out). Reserve their buttons by hand."),
        N("Joystick {0} is switched off in VoiceAttack's options.")
    ];

    // The virtual joystick beside other programs (engine/VJoy/VJoyReserved.cs).
    public static readonly string[] ReservedVirtual =
    [
        N("vJoy {0} is used by {1} and by the virtual joystick ({2}): {3} reacts to it too. Give one of them another button."),
        N("vJoy {0} is used by {1} and by {2}: {3} reacts to it too. Give one of them another button."), N("the virtual joystick ({0})"),
        N("HidHide on this PC lets only the programs on its list see hidden devices. While the virtual joystick runs, {0} does not see your devices any more, so the buttons there stop working for it. Add the program to HidHide's list of allowed programs."),
        N("HidHide on this PC lets only the programs on its list see hidden devices. While the virtual joystick runs, {0} do not see your devices any more, so the buttons there stop working for them. Add these programs to HidHide's list of allowed programs.")
    ];

    // Programs next to the games (engine/Games/OpenKneeboardProfiles.cs: which profile JoyPro uses).
    public static readonly string[] Companions =
    [
        N("OpenKneeboard has {0} profiles. JoyPro uses the active one, '{1}'. Profiles without buttons of their own follow it, the others stay as they are."),
        N("OpenKneeboard has {0} profiles. JoyPro uses the active one, '{1}'. The other profiles stay as they are."),
        N("These are the buttons of an older OpenKneeboard version. JoyPro reads them, but writes only for the current version: update OpenKneeboard and start it once.")
    ];

    // Voice commands (engine/VoiceAttack/EngineVoice.cs, EngineVoiceCli.cs, VoicePhrases.cs, VoiceKeys.cs).
    public static readonly string[] VoiceCommands =
    [
        N("This relation is no longer in the profile."), N("The relation has no key any more. Choose a key again."), N("The game no longer has this key for the action. Choose a key again."),
        N("The same key is also used by: {0}."), N("{0} takes one input per action, and this relation has a joystick button: set the key in the game yourself."),
        N("JoyPro found no free key. Choose one yourself."), N("JoyPro found no free key for '{0}'. Choose one yourself."), N("There is no relation '{0}'."),
        N("'{0}' is an axis. A voice command can only press a button."), N("'{0}' already belongs to another command ({1}). Every phrase must be different."),
        N("'{0}' is no key JoyPro knows. Examples: G, Right Ctrl + G, F5."), N("JoyPro does not know how VoiceAttack names the key {0}. Choose another one."), N("{0} is also used by: {1}."),
        N("VoiceAttack needs a plain button here. JoyPro cannot write hat directions and axes."), N("A button is <device>§<input>, for example \"VKB Gladiator§JOY_BTN5\". Hats and axes do not work here."),
        N("Type what you want to say."), N("The phrase is too long."), N("The square brackets do not match: a choice is written as [one;two]."), N("The phrase has no word in it."),
        N("{0} stays reserved for VoiceAttack until you remove it from the reserved inputs: VoiceAttack listens to it until you import the new file."),
        N("{0} stays reserved for VoiceAttack until you remove it from the reserved inputs."), N("In VoiceAttack the removed commands stay until you delete them there."),
        N("JoyPro has no list of the default keys of {0}."), N("JoyPro cannot read the default keys of {0}. Look in the game whether a key is free."),
        N("The settings of {0} were not found on this PC, so JoyPro does not know its keys."), N("JoyPro found no keys in the settings of {0}. Look in the game whether a key is free."),
        N("The keys of {0} could not be read. Look in the game whether a key is free."),
        N("{0}: you built this command further in VoiceAttack, so JoyPro leaves it alone."), N("{0}: the relation '{1}' is no longer in the profile."), N("{0}: '{1}' has no key VoiceAttack can press."),
        N("{0}: JoyPro does not know which joystick number {1} has in VoiceAttack, so the file has no button for it. Choose the number, then make the file again."),
        N("This file has {0} commands. The free trial of VoiceAttack keeps 20 commands in its one profile and may drop the rest."), N("The file could not be written ({0}): {1}"),
        N("In VoiceAttack, open your profile (Edit Profile) and click Import Commands at the bottom left. Choose the file."),
        N("Commands in red are there already: leave them ticked to update them. Click Import, then Done."), N("When a phrase has changed, VoiceAttack may keep the old command as well: delete the old one."),
        N("Export the profile to the game too, with the keyboard switched on, so that the game knows the new keys."),
        N("VoiceAttack's commands were not found on this PC ({0}). Choose a .vap file or VoiceAttack.dat."), N("JoyPro cannot read this file: it is damaged, or no VoiceAttack profile."), N("JoyPro cannot open this file: {0}"),
        N("JoyPro could not read every VoiceAttack profile ({0} left out)."), N("{0} command comes from JoyPro but not from this profile. JoyPro leaves them alone."), N("{0} commands come from JoyPro but not from this profile. JoyPro leaves them alone."),
        N("None of the voice commands for {0} is in VoiceAttack yet. Import JoyPro's file there first (and click Done)."), N("Several VoiceAttack profiles have JoyPro's commands ({0}). JoyPro compares with '{1}'."),
        N("VoiceAttack has '{0}' {1} times (also as: {2}). Delete the old one there."), N("'{0}' is switched off in VoiceAttack."),
        N("The command is not in VoiceAttack: deleted there, or not imported. Taking this over removes it from JoyPro too; the key stays in the profile."),
        N("You changed what this command does. Taking this over means: JoyPro leaves the command out of its files, so your steps stay."), N("JoyPro does not know this key. Choose another one in VoiceAttack."), N("a key JoyPro does not know"),
        N("Careful, this key is also used by: {0}."), N("JoyPro takes 0.01 to 30 seconds."), N("You changed this in JoyPro. Make a new file and import it in VoiceAttack."), N("Changed in both programs since the last file."),
        N("Changed in both programs since the last file. {0}"), N("JoyPro can only take over a single button (no hat, no two buttons, not on release)."), N("JoyPro does not know which device Joystick {0} is in VoiceAttack. Choose it."),
        N("no button"), N("a hat direction"), N("'{0}' has a voice command already."),
        N("Your own command. JoyPro does not know which relation it belongs to: choose one to take it over, or leave it."), N("Your own command. Its key belongs to this relation. You can take it over, or leave it."),
        N("JoyPro does not know which joystick number {0} has in VoiceAttack. Name it with --joystick <number>=<device>."), N("No command in VoiceAttack listens to {0}."), N("{0} already starts in VoiceAttack: {1}."),
        N("{0} is reserved for {1} already."), N("The two buttons are the same.")
    ];
}
