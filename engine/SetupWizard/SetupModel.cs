#if NET
#nullable disable
#endif
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

// The Setup wizard (docs/setup-wizard.md): games -> devices and roles -> priorities -> plan -> review. This folder is
// plain C# 7.3 without engine dependencies: the engine runs it (engine setup plan / apply), the GUI links the files to
// read and edit a plan and its tests run the planner on fake devices and a fake cockpit database.
namespace JoyPro.Setup
{
    // One device of the user's setup with the role the wizard gives it.
    public sealed class SetupDevice
    {
        public string Device = string.Empty;      // JoyPro device name ("VKB-Sim Gunfighter ... {GUID}"), the key
        public string Model = string.Empty;       // catalog model name, or what Windows reports
        public string ModelId = string.Empty;     // device catalog id (DB\Devices), empty for unknown devices
        public string Kind = string.Empty;        // catalog kind (stick, throttle, hotas, base, pedals, collective, yoke, quadrant, panel,
                                                  // mfd, buttonbox, controller) or keyboard, virtual, wheel, gamepad, other
        public string Hand = "none";              // right, left, either, none
        public bool Connected = true;
        public bool Generic;                      // not in the catalog: layout from what Windows reports
        public bool ForceFeedback;
        public bool NeedsGrip;                    // a base that takes several grips: the user picks one
        public bool Assumed;                      // the catalog does not publish its numbers: the usual order was assumed
        public bool Keypad;                       // its keys are a keypad's: digits (labels 0-9 or panel.key.*), set from its inputs
        public string VidPid = string.Empty;
        public int Buttons;
        public int Hats;
        public int Axes;
        public int KnownInputs;                   // inputs JoyPro knows of it (catalog layout of the model / picked grip and base)
        public int ProfileUses;                   // binds of the profile on this product (the user's own layout)
        public string Role = string.Empty;        // the role the plan uses (proposed, or the user's choice)
        public string ProposedRole = string.Empty;
        public string Reason = string.Empty;      // why this role was proposed
        public List<SetupGripChoice> Grips = new List<SetupGripChoice>();
        public string Grip = string.Empty;        // the grip the user picked (catalog id)
    }

    public sealed class SetupGripChoice
    {
        public string Id = string.Empty;
        public string Name = string.Empty;
        public string Image = string.Empty;
    }

    // One physical input of a device: what DirectInput calls it and what it is (device vocabulary, docs/devices.md).
    public sealed class SetupInput
    {
        public string Device = string.Empty;
        public string Input = string.Empty;       // JOY_BTN5, JOY_X, JOY_BTN_POV1_U ...
        public string Control = string.Empty;     // stick.hat.tms.up, throttle.axis.main, panel.toggle.2.up ...
        public string Label = string.Empty;       // printed label of panel switches
        public string Type = "momentary";         // momentary, latched, detent, selector, rotary, analog
        public bool IsAxis;
        public bool Guarded;                      // under a guard / cover: master arm, jettison, eject and the like prefer it
        // The real-HOTAS positions this input stands in for (device catalog "hotas", e.g. a T.16000M's only hat = the trim
        // hat): the real-position match of "Where should functions go?" uses these instead of Control.
        public List<string> Hotas = new List<string>();
        // The program this input is reserved for (docs/reserved-inputs.md): never planned on, only by hand; "" = free.
        public string Reserved = string.Empty;
    }

    // A function of the knowledge map (DB\Functions\slots.json + slot_controls.tsv): "TMS up", "Gear up", "Pitch".
    public sealed class SetupFunction
    {
        // A copy to change for one demand (a directional set held the other way round: its positions flipped).
        internal SetupFunction CloneShallow()
        {
            SetupFunction copy = (SetupFunction)MemberwiseClone();
            copy.Prefs = Prefs.ToList();
            return copy;
        }

        public string Id = string.Empty;
        public string Name = string.Empty;        // the readable name (function-names.tsv in the function catalog), what a new relation is called
        public string CatalogName = string.Empty; // the catalog's own spelling (slots.json "name"): older relations of that name still match
        public string Kind = string.Empty;        // cockpit, hotas, axis, lights, mfd-osb, ufc-key, starcitizen, ns430 ...
        public bool IsAxis;
        public string Side = "any";               // stick, throttle, collective, pedals, panel, any
        public List<string> Prefs = new List<string>();   // controls in order of preference ('*' = any part)
        public string PairGroup = string.Empty;   // latched on/off pair (gear:in / gear:out)
        public string PairRole = string.Empty;
        public List<string> Labels = new List<string>();  // panel label keywords
        public string Frequency = "occasional";   // constant, frequent, occasional, rare
        public string Group = string.Empty;       // functions on one hat / 2D stick (tms:up, tdc_axes:x)
        public string MapFunction = string.Empty; // the function of the knowledge map (function-map.json) this slot belongs to
        public string MapCategory = string.Empty; // its category there (flight, engine, weapons, countermeasures, sensors ...)
        public string MapDir = string.Empty;      // its direction there ("left", "up", "toggle"; "@0.7" = a weaker link)
        public List<string> Phases = new List<string>();  // flight phases (SetupPhases: pilot, tol, nav, a2a, a2g ...)
        public string Crit = string.Empty;        // time criticality: instant, seconds, minutes, idle

        // A shallow copy (the lists are shared): a plan's own name for the function.
        public SetupFunction Copy()
        {
            return (SetupFunction)MemberwiseClone();
        }
    }

    // One game command of one aircraft that does a function (DB\Functions\<Game>.tsv row).
    public sealed class SetupCommand
    {
        public string Function = string.Empty;
        public string Game = "DCS";
        public string Aircraft = string.Empty;    // DCS aircraft, or the game id for games with one config
        public string Action = string.Empty;      // the game's command id
        public string Hotas = string.Empty;       // where it is in the real aircraft: stick, cyclic, throttle, collective, panel ...
        public string Frequency = string.Empty;
        public string Status = string.Empty;      // confirmed, corrected, new, substitute
        public string Control = string.Empty;     // the catalog's description of the real control ("stick: trigger first detent")
        public string Title = string.Empty;       // the game's own title of the action ("Engine start/stop"), where JoyPro has it
    }

    public sealed class SetupAircraft
    {
        public string Key = string.Empty;         // catalog name (F-16C_50, StarCitizen)
        public string Game = "DCS";
        public string Type = string.Empty;        // fixed_wing, rotary_wing, spaceship, layer, ground
        public string VariantOf = string.Empty;
        public string Era = string.Empty;
        public string Role = string.Empty;        // fighter, attack, multirole, transport, helicopter_attack ... (aircraft.json)
        public string Module = string.Empty;      // the DCS module it belongs to (aircraft.json "module"): its seats share it

        // DCS input layers (Default, NS430, voice) serve every aircraft of the game at once.
        public bool SharedLayer { get { return Type == "layer" || Type == "ground"; } }

        public string Class
        {
            get
            {
                switch (Type)
                {
                    case "rotary_wing": return SetupClasses.Rotary;
                    case "spaceship": return SetupClasses.Space;
                    default: return SetupClasses.Fixed;
                }
            }
        }
    }

    public static class SetupClasses
    {
        public const string Fixed = "fixed";
        public const string Rotary = "rotary";
        public const string Space = "space";

        public static string Title(string cls)
        {
            switch (cls)
            {
                case Rotary: return "Helicopters";
                case Space: return "Spaceships";
                default: return "Fixed wing";
            }
        }
    }

    // A command node of a relation.
    public sealed class SetupNode
    {
        public string Game = "DCS";
        public string Action = string.Empty;
        public string Aircraft = string.Empty;
    }

    // A relation the profile already has (its binds are kept unless the user asks to lay them out again).
    public sealed class SetupExistingRelation
    {
        public string Name = string.Empty;
        public bool IsAxis;
        public string Function = string.Empty;    // the function its commands belong to (catalog vote), empty if unknown
        public List<SetupNode> Nodes = new List<SetupNode>();
        public string Device = string.Empty;      // bind, mapped onto a device of the setup (empty = unbound)
        public string Input = string.Empty;
        public string Modifier = string.Empty;    // modifier name of the bind
        public bool OnSetup;                      // the bind is on a device of this setup (else keyboard, vJoy, a missing device)
        public bool Missing;                      // (fix 2.7.6) the bind is on a device that is not connected: kept as it is, but its
                                                  // commands are planned as if unbound (it places nothing on this hardware)
        public bool Everywhere;                   // a program next to the games listens to it (OpenKneeboard): its bind stays, a
                                                  // new one only on an input no game uses
    }

    public sealed class SetupModifierChoice
    {
        public string Name = string.Empty;
        public string Device = string.Empty;
        public string Input = string.Empty;
        public int Uses;
    }

    public sealed class SetupOptions
    {
        public List<string> Games = new List<string>();
        // Aircraft in order of importance; aircraft in one tier count the same. Unlisted aircraft come after all tiers.
        public List<List<string>> Priorities = new List<List<string>>();
        public int Modifiers;                     // the user's preference: 0 = none, 1, 2, N
        public bool PreferFewer = true;           // use as few of them as possible
        public double Realism = 0.5;              // 0 = group by function, 1 = like the real aircraft's HOTAS
        public int Seed = 1;
        public bool ReplaceExisting;              // lay out the profile's own binds on this setup again
        public int ForcedModifierLimit = 2;       // modifiers JoyPro may add although the user asked for fewer
        // Phase layers on a latched mode switch (docs/auto-assign.md#phase-layers): off, on, auto (when the grips are too
        // few for the functions of one combat phase and the setup has a mode switch).
        public string PhaseLayers = "auto";
        // Preferences in the user's words, read by the phrase engine (docs/layout-with-ai.md): extra rules for the score.
        public List<SetupRule> Rules = new List<SetupRule>();
        // Only the profile's relations, no new relations from the knowledge map (Lay out with AI without "add missing").
        public bool ExistingOnly;
        // With ReplaceExisting: lay out only these bound relations again (null = all); the others keep their binds.
        public HashSet<string> ReplaceOnly;
        // Only these DCS aircraft (the modules the user owns; empty = every aircraft of the local database). The DCS input
        // layers (Default, NS430, voice) and the other games stay.
        public List<string> OnlyAircraft = new List<string>();
        // The wizard's question "Do you use head tracking (TrackIR, face tracking, Tobii) or VR, or do you plan to?"
        // (docs/setup-wizard.md#head-tracking): yes = no buttons for looking around in the sims that support it (only the
        // view recenter); no = looking around goes on a grip hat right after the fight essentials.
        public bool HeadTracking;
        // One way per function (docs/setup-wizard.md#one-way-per-function): auto = the single-input form (toggle, cycle)
        // when the inputs are short, separate buttons (extend / retract, one per position) when there is room; toggle /
        // separate = always that form where the game has it. ActionStyleFor: per family (gear, flaps, airbrake ...), a
        // slot id or a function of the knowledge map -> toggle | separate.
        public string ActionStyle = "auto";
        public Dictionary<string, string> ActionStyleFor = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // (set by the planner's economy pass, not by the user) family id -> aircraft as the user sees them (seats and _easy
        // variants folded) that take the single-input form although the family got separate buttons: there their separate
        // buttons took an input a more important function of the same aircraft needed (the F-5E's flaps up / down while its
        // jettison found none). Only with ActionStyle auto and no ActionStyleFor entry for the family.
        public Dictionary<string, HashSet<string>> SingleInputFor = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        // The modifier the letters of a cockpit keyboard (the keyboard's role "cockpit-keyboard") use: none, RCtrl, RAlt ...
        public string KeyboardModifier = SetupKeyboard.DefaultModifier;
        // A game controller that flies (no joystick): "controller" = the gamepad layout (bumpers as shift buttons, the
        // controller style of docs/gamepad-layout.md), "classic" = the plan JoyPro made before 2.7.17 (Menu / View as shifts).
        public string PadLayout = "controller";
        // A small stick or HOTAS (a dozen push buttons on the hands' devices): its held shift layers take the quick systems,
        // radios and sensors like a pad's bumper layers (SetupPlanner.SmallHands). Off = the plan before 2.7.17.
        public bool SmallLayers = true;
    }

    // A preference rule: functions (by id pattern, category or phase, of aircraft classes) get a bonus on controls that
    // match a pattern, or are kept off them. Made by the phrase engine (LayoutPhrases).
    public sealed class SetupRule
    {
        public string Id = string.Empty;          // the phrase rule that made it (trim-hat, space-yaw-twist ...)
        public string Functions = string.Empty;   // regex over function ids ("^trim"), empty = all
        public string Category = string.Empty;    // flight, weapons, systems, views, displays; empty = any
        public string Class = string.Empty;       // fixed, rotary, space; empty = any
        public string Controls = string.Empty;    // regex over the control vocabulary (stick.hat., \.axis\.twist$)
        public string Role = string.Empty;        // device role the control must belong to (left-stick ...); empty = any
        public double Bonus;                      // added to the comfort (0..1 scale; the user's previous control is +4)
        public bool Forbid;                       // the matching functions never go on these controls
        public bool Only;                         // the matching functions go only on these controls
    }

    public sealed class SetupRequest
    {
        public List<SetupDevice> Devices = new List<SetupDevice>();
        // The inputs the planner may use; ReservedInputs: the devices' other ones, reserved for another program. They only
        // tell what the hardware is (a replica panel, the control of a bind the user has there).
        public List<SetupInput> Inputs = new List<SetupInput>();
        public List<SetupInput> ReservedInputs = new List<SetupInput>();
        public Dictionary<string, SetupFunction> Functions = new Dictionary<string, SetupFunction>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, SetupAircraft> Aircraft = new Dictionary<string, SetupAircraft>(StringComparer.OrdinalIgnoreCase);
        public List<SetupCommand> Commands = new List<SetupCommand>();
        public List<SetupExistingRelation> Existing = new List<SetupExistingRelation>();
        public List<SetupModifierChoice> ExistingModifiers = new List<SetupModifierChoice>();
        // Modifier support per game (engine games support): yes, partial, no. Games not listed: yes.
        public Dictionary<string, string> ModifierSupport = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // Commands the user switched off in a relation ("Game|Action|Aircraft"): never added again.
        public HashSet<string> Disabled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public ICockpitPositions Cockpits;
        // The functions that can be mapped several ways (function-variants.json of the function catalog); null = none known.
        public SetupVariantTable Variants;
        public SetupOptions Options = new SetupOptions();
        public List<string> Warnings = new List<string>();
        public List<string> Notes = new List<string>();

        // (ReservedInputs empty: the same list, nothing changes)
        internal List<SetupInput> AllInputs()
        {
            return ReservedInputs.Count == 0 ? Inputs : Inputs.Concat(ReservedInputs).ToList();
        }

        // An input of the devices, reserved or not (what a bind of the profile sits on).
        internal SetupInput FindInput(string device, string input)
        {
            Func<SetupInput, bool> same = i => i.Device == device && string.Equals(i.Input, input, StringComparison.OrdinalIgnoreCase);
            return Inputs.FirstOrDefault(same) ?? ReservedInputs.FirstOrDefault(same);
        }

        // A name for a new modifier. The profile's modifier of that name on a reserved input is not the new one: the next
        // free number then ("JoyPro Shift 2"), else setup apply would put the layer on the reserved input.
        internal string ModifierName(string name, IEnumerable<string> taken, SetupInput button)
        {
            return SetupReserved.FreeModifierName(name, n => ExistingModifiers.Any(m => string.Equals(m.Name, n, StringComparison.OrdinalIgnoreCase) &&
                ReservedInputs.Any(i => i.Device == m.Device && string.Equals(i.Input, m.Input, StringComparison.OrdinalIgnoreCase))), n => ExistingModifiers.Any(m => string.Equals(m.Name, n, StringComparison.OrdinalIgnoreCase)) || taken.Contains(n, StringComparer.OrdinalIgnoreCase),
                n => !taken.Contains(n, StringComparer.OrdinalIgnoreCase) && ExistingModifiers.Any(m => string.Equals(m.Name, n, StringComparison.OrdinalIgnoreCase) && m.Device == button.Device && string.Equals(m.Input, button.Input, StringComparison.OrdinalIgnoreCase)));
        }
    }

    // ---- The plan ----

    public sealed class SetupPlan
    {
        public int Version = 1;
        public List<string> Games = new List<string>();
        public List<List<string>> Priorities = new List<List<string>>();
        public int ModifiersWanted;
        public bool PreferFewer;
        public double Realism;
        public int Seed;
        public string PhaseLayers = string.Empty;
        // The head-tracking answer the plan was made with ("yes", "no"; empty = not asked): setup apply keeps it in the
        // profile (Pr0file.HeadTracking), so Auto Group and the suggestions follow it.
        public string HeadTracking = string.Empty;
        public string CockpitSource = string.Empty;
        public List<SetupDevice> Devices = new List<SetupDevice>();
        public List<string> Rules = new List<string>();
        public List<SetupInput> Inputs = new List<SetupInput>();
        public List<SetupPlanModifier> Modifiers = new List<SetupPlanModifier>();
        public List<SetupPlanRelation> Relations = new List<SetupPlanRelation>();
        public List<SetupNotPlaced> NotPlaced = new List<SetupNotPlaced>();
        public List<SetupQuality> Quality = new List<SetupQuality>();
        public string ActionStyle = "auto";
        public Dictionary<string, string> ActionStyleFor = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public string KeyboardModifier = string.Empty;           // the cockpit keyboard's letters: none, RCtrl, RAlt ... (empty = no cockpit keyboard)
        public List<string> OnlyAircraft = new List<string>();   // the plan's --only-aircraft (setup coverage plans again with it)
        // The form chosen per function family (one way per function) and why.
        public List<SetupVariantChoice> Variants = new List<SetupVariantChoice>();
        public List<string> Notes = new List<string>();
        public List<string> Warnings = new List<string>();
        // (2.7.7) A grip per aircraft: the aircraft planned with another grip on a base than Devices / Inputs show, with
        // that grip's inputs (the pictures and tables of those aircraft use them).
        public List<SetupAircraftGrip> AircraftGrips = new List<SetupAircraftGrip>();
        // The answers the plan was made with ("<device>@<aircraft>" -> grip id, "<device>@*" = every aircraft): setup apply
        // keeps them in the profile.
        public Dictionary<string, string> GripAnswers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // The inputs of a device for one aircraft: the grip it is flown with there.
        public List<SetupInput> InputsFor(string device, string aircraft)
        {
            SetupAircraftGrip own = AircraftGrips.FirstOrDefault(g => g.Device == device && g.Aircraft.Any(a => string.Equals(a, aircraft, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(a, AircraftGrouping.PlaneOf("DCS", aircraft ?? string.Empty), StringComparison.OrdinalIgnoreCase)));
            return own != null ? own.Inputs : Inputs.Where(i => i.Device == device).ToList();
        }

        public IEnumerable<SetupPlanRelation> Placed { get { return Relations.Where(r => r.Device.Length > 0 && !r.Removed); } }
    }

    public sealed class SetupPlanRelation
    {
        public string Name = string.Empty;
        public string Function = string.Empty;
        public string FunctionName = string.Empty;
        public string Category = string.Empty;
        public bool IsAxis;
        public bool Existing;                     // the profile already has a relation of this name
        public bool Kept;                         // an existing bind that stays (not part of the new layout)
        // Kept and joined by new commands of other aircraft (JoinKeptRelations): the profile's name of the relation, which
        // setup apply renames to Name (the readable function name, not one aircraft's command title for all of them).
        public string KeptName = string.Empty;
        // Kept: how many binds of the user's own it holds (one per command and aircraft, like the game files count them);
        // "N of your binds kept" adds these up.
        public int OwnBinds;
        public bool Removed;                      // the user removed it in the review
        public List<SetupNode> Nodes = new List<SetupNode>();      // nodes to add (empty for existing relations)
        public List<string> Aircraft = new List<string>();         // its aircraft (input sharing: no aircraft in common)
        public List<string> Overlap = new List<string>();          // aircraft keys it occupies (layers: the whole game)
        public double Importance;
        public string Device = string.Empty;
        public string Input = string.Empty;
        public string Control = string.Empty;
        public string Label = string.Empty;
        public string Modifier = string.Empty;
        public double Score;
        public double RealMatch;                  // 0..1: how much the position is the real aircraft's
        public bool RealKnown;                    // the cockpit database knows where the real aircraft has it (RealMatch means something)
        // Per aircraft with a known real position (cockpit database): 0..1 how close the input is to its own (in memory only)
        public Dictionary<string, double> RealByAircraft = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        public string Phase = string.Empty;       // a2a / a2g: its function is used only in that combat phase
        public string Reason = string.Empty;
        // Per game and aircraft (seats folded): the readable name, the game's own command name and what it does.
        public List<SetupPlanItem> Items = new List<SetupPlanItem>();
        // What it may share an input with across a DCS input layer (SetupPlanner.ShareKey): the same function, or an axis
        // of the same kind ("ax:throttle|right|"). Two relations of one real aircraft never share.
        public string Share = string.Empty;
    }

    // (2.7.7) The grip a base is flown with in some aircraft, other than the plan's device list shows.
    public sealed class SetupAircraftGrip
    {
        public string Device = string.Empty;
        public string Grip = string.Empty;            // catalog id
        public string Model = string.Empty;           // catalog name
        public List<string> Aircraft = new List<string>();
        public List<SetupInput> Inputs = new List<SetupInput>();
    }

    public sealed class SetupPlanModifier
    {
        public string Name = string.Empty;
        public string Device = string.Empty;
        public string Input = string.Empty;
        public string Control = string.Empty;
        public bool Existing;
        public bool Forced;                       // added although the user asked for fewer
        public bool Switch;                       // a latched mode switch position (a DCS switch modifier): a phase layer
        public string Phase = string.Empty;       // the phase of that layer (a2a, a2g)
        public string Reason = string.Empty;
    }

    public sealed class SetupNotPlaced
    {
        public string Relation = string.Empty;
        public string Function = string.Empty;
        public string Category = string.Empty;
        public double Importance;
        public List<string> Aircraft = new List<string>();
        public string Reason = string.Empty;
        // An essential of its aircraft (flight controls and weapons used often) that no other placed input covers: the
        // quick review counts it as "important, no room".
        public bool Essential;
        public List<SetupPlanItem> Items = new List<SetupPlanItem>();
    }

    // One game command of a plan entry for one aircraft (plan JSON contract, docs/setup-wizard.md#plan-file).
    public sealed class SetupPlanItem
    {
        public string Game = string.Empty;
        public string Plane = string.Empty;           // aircraft / ship id, seats folded (AircraftGrouping.PlaneOf)
        public string Seat = string.Empty;            // the seat's key when the aircraft has several (Mi-24P_operator)
        public string Function = string.Empty;        // the catalog slot
        public string RelationName = string.Empty;    // the readable relation name
        public string Action = string.Empty;          // the game's command id
        public string GameTitle = string.Empty;       // the game's own name of the command
        public string GameDescription = string.Empty; // what it does, when JoyPro knows it
    }

    // The form one function family got in a plan (gear as a toggle, flaps up / down ...).
    public sealed class SetupVariantChoice
    {
        public string Family = string.Empty;
        public string Name = string.Empty;
        public string Form = string.Empty;            // toggle, separate, cycle, positions, single-position
        public string Style = string.Empty;           // the style asked (auto, toggle, separate) and how it was decided
        public string Reason = string.Empty;
        public List<string> Aircraft = new List<string>();
        public List<string> Dropped = new List<string>();   // the slots of the other forms left out
        public List<string> Planes = new List<string>();    // the aircraft ids (seats and variants unfolded) the choice is for
        public bool Exception;                              // a form other than the one decided (the aircraft has no other): named in its note
    }

    public sealed class SetupQuality
    {
        public string Aircraft = string.Empty;
        public string Game = string.Empty;
        public int Tier = -1;                     // index in the priority list, -1 = not listed
        public double Weight;
        public double Score;                      // 0..100: how close every function is to its best position
        public int Placed;
        public int Total;
        public int EssentialPlaced;               // flight controls, weapons, countermeasures, sensors
        public int EssentialTotal;
        // The cockpit keypads and display keys (UFC, ICP, CDU, KU, MFD keys) of this aircraft: placed of all, and where
        // ("a keypad panel", "your numpad", "your numpad + keyboard", "an MFD bezel panel"; empty = nowhere). They count in
        // Placed / Total too.
        public int KeypadPlaced;
        public int KeypadTotal;
        public string KeypadWhere = string.Empty;
    }

    internal static class SetupText
    {
        public static string Num(double value)
        {
            return Math.Round(value, 3).ToString(CultureInfo.InvariantCulture);
        }

        public static string Join(IEnumerable<string> items, int max)
        {
            List<string> list = items.Where(i => !string.IsNullOrEmpty(i)).ToList();
            if (list.Count <= max)
                return string.Join(", ", list);
            return string.Join(", ", list.Take(max)) + " +" + (list.Count - max).ToString(CultureInfo.InvariantCulture);
        }
    }
}
