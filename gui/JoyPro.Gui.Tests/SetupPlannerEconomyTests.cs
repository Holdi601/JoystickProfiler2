using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JoyPro.Setup;
using Xunit;

namespace JoyPro.Gui.Tests;

// The planner with JoyPro's real function catalog (DB\Functions) on fake devices (owner list 2026-11-28, items 10, 13,
// 14, 17, 18 and the input economy rule): pedals used, the wheel brake fitted to the brake axes, one form per function,
// readable relation names, a sane not-placed list, the same input for every aircraft, the seat grouping.
public sealed class SetupPlannerEconomyTests
{
    private const string Stick = "VKB Stick {00000000-0000-0000-0000-0000000000a1}";
    private const string Throttle = "VPC Throttle {00000000-0000-0000-0000-0000000000a2}";
    private const string Pedals = "MFG Pedals {00000000-0000-0000-0000-0000000000a3}";
    private const string Small = "Small Stick {00000000-0000-0000-0000-0000000000a4}";

    private static string RepoRoot()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "JoyPro.sln")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }

    private static string Folder => Path.Combine(RepoRoot(), "EngineOnly_Runtime", "DB", "Functions");

    private static SetupInput Axis(string device, string input, string control) => new() { Device = device, Input = input, Control = control, IsAxis = true, Type = "analog" };

    private static SetupInput Button(string device, int number, string control, string type = "momentary") =>
        new() { Device = device, Input = "JOY_BTN" + number, Control = control, Type = type };

    // A stick (trigger, release, 3 hats, 4 thumb buttons, a brake lever when asked), a throttle (lever, mini-stick,
    // 2 hats, 8 buttons), pedals (rudder, toe brakes when asked).
    private static (List<SetupDevice>, List<SetupInput>) Hotas(bool brakeLever, bool pedals, bool toeBrakes)
    {
        List<SetupDevice> devices =
        [
            new() { Device = Stick, Model = "VKB Stick", Kind = "stick", Hand = "right", Connected = true, Role = SetupRoles.MainStick },
            new() { Device = Throttle, Model = "VPC Throttle", Kind = "throttle", Hand = "left", Connected = true, Role = SetupRoles.Throttle }
        ];
        List<SetupInput> inputs =
        [
            Axis(Stick, "JOY_X", "stick.axis.roll"), Axis(Stick, "JOY_Y", "stick.axis.pitch"),
            Button(Stick, 1, "stick.trigger.stage1"), Button(Stick, 2, "stick.weapon_release")
        ];
        int n = 3;
        foreach (string hat in new[] { "tms", "dms", "cms" })
            foreach (string dir in new[] { "up", "down", "left", "right", "press" })
                inputs.Add(Button(Stick, n++, "stick.hat." + hat + "." + dir));
        for (int i = 1; i <= 4; i++)
            inputs.Add(Button(Stick, n++, "stick.button.thumb." + i));
        if (brakeLever)
            inputs.Add(Axis(Stick, "JOY_SLIDER2", "stick.axis.brake_lever"));
        inputs.Add(Axis(Throttle, "JOY_Z", "throttle.axis.main"));
        inputs.Add(Axis(Throttle, "JOY_RX", "throttle.axis.ministick.x"));
        inputs.Add(Axis(Throttle, "JOY_RY", "throttle.axis.ministick.y"));
        n = 1;
        foreach (string hat in new[] { "1", "2" })
            foreach (string dir in new[] { "up", "down", "left", "right", "press" })
                inputs.Add(Button(Throttle, n++, "throttle.hat." + hat + "." + dir));
        for (int i = 1; i <= 8; i++)
            inputs.Add(Button(Throttle, n++, "throttle.button." + i));
        if (pedals)
        {
            devices.Add(new() { Device = Pedals, Model = "MFG Pedals", Kind = "pedals", Connected = true, Role = SetupRoles.Pedals });
            inputs.Add(Axis(Pedals, "JOY_RZ", "pedals.axis.rudder"));
            if (toeBrakes)
            {
                inputs.Add(Axis(Pedals, "JOY_X", "pedals.axis.brake_left"));
                inputs.Add(Axis(Pedals, "JOY_Y", "pedals.axis.brake_right"));
            }
        }
        return (devices, inputs);
    }

    // A small stick: X / Y, a twist, a slider, a trigger, one hat, six buttons, four base buttons (a T.16000M-like stick).
    private static (List<SetupDevice>, List<SetupInput>) SmallStick()
    {
        List<SetupDevice> devices = [new() { Device = Small, Model = "Small Stick", Kind = "stick", Hand = "right", Connected = true, Role = SetupRoles.MainStick }];
        List<SetupInput> inputs =
        [
            Axis(Small, "JOY_X", "stick.axis.roll"), Axis(Small, "JOY_Y", "stick.axis.pitch"), Axis(Small, "JOY_RZ", "stick.axis.twist"), Axis(Small, "JOY_SLIDER1", "stick.axis.slider.1"),
            Button(Small, 1, "stick.trigger.stage1")
        ];
        int n = 2;
        foreach (string dir in new[] { "up", "down", "left", "right" })
            inputs.Add(Button(Small, n++, "stick.hat.1." + dir));
        for (int i = 1; i <= 6; i++)
            inputs.Add(Button(Small, n++, "stick.button.thumb." + i));
        for (int i = 1; i <= 4; i++)
            inputs.Add(Button(Small, n++, "stick.base.button." + i));
        return (devices, inputs);
    }

    private static (SetupPlan Plan, SetupRequest Request) Plan((List<SetupDevice> Devices, List<SetupInput> Inputs) setup, params string[] aircraft)
    {
        List<string> errors = [];
        Assert.True(SetupCatalog.Load(Folder, errors, out Dictionary<string, SetupFunction> functions, out Dictionary<string, SetupAircraft> planes, out List<SetupCommand> commands), string.Join("; ", errors));
        HashSet<string> wanted = new(aircraft, StringComparer.OrdinalIgnoreCase);
        SetupRequest request = new()
        {
            Devices = setup.Devices,
            Inputs = setup.Inputs,
            Functions = functions,
            Aircraft = planes,
            Commands = commands.Where(c => c.Game == "DCS" && wanted.Contains(c.Aircraft)).ToList(),
            Variants = SetupVariantTable.Load(Folder, errors),
            Options = new SetupOptions { Games = ["DCS"], Modifiers = 0, PreferFewer = true, Realism = 0.5, Seed = 1 }
        };
        return (SetupPlanner.Plan(request), request);
    }

    private static List<SetupEconomyFinding> Findings(SetupPlan plan, SetupRequest request, string kind) =>
        SetupEconomy.Check(plan, request.Functions, request.Commands, request.Variants).Where(f => f.Kind == kind).ToList();

    // (owner list 2026-11-28, eval regression CH GameStick 3D) A stick with a trigger and one hat: the weapon release takes
    // a hat direction, the flares come back to another one - gun, release and flares all unshifted, trim and the wheel
    // brake button after them.
    [Fact]
    public void OneHatStick_GunReleaseAndFlares_AllUnshifted()
    {
        List<SetupDevice> devices = [new() { Device = Small, Model = "One Hat Stick", Kind = "stick", Hand = "right", Connected = true, Role = SetupRoles.MainStick }];
        List<SetupInput> inputs =
        [
            Axis(Small, "JOY_X", "stick.axis.roll"), Axis(Small, "JOY_Y", "stick.axis.pitch"), Axis(Small, "JOY_Z", "stick.axis.twist"), Axis(Small, "JOY_RX", "stick.axis.slider"),
            Button(Small, 1, "stick.trigger.stage1")
        ];
        int n = 2;
        foreach (string dir in new[] { "up", "down", "left", "right" })
            inputs.Add(Button(Small, n++, "stick.hat.1." + dir));
        (SetupPlan plan, _) = Plan((devices, inputs), "F-16C_50");
        foreach (string function in new[] { "trigger2ndstage", "launchweapon", "cms_fwd_start_program_or_just_flare" })
            Assert.Contains(plan.Placed, r => r.Function == function && r.Modifier.Length == 0 && r.Aircraft.Contains("F-16C_50"));
    }

    // (render review 2026-11-28) The F-16's TDC press goes on the press of the thumb stick that carries its TDC axes.
    [Fact]
    public void TdcPress_OnTheThumbStickPress_WithTheTdcAxes()
    {
        (List<SetupDevice> devices, List<SetupInput> inputs) = Hotas(brakeLever: false, pedals: true, toeBrakes: true);
        inputs.Add(Button(Throttle, 40, "throttle.ministick.press"));
        (SetupPlan plan, _) = Plan((devices, inputs), "F-16C_50");
        string tdc = string.Join("; ", plan.Placed.Where(r => r.Function.StartsWith("tdc", StringComparison.Ordinal) || r.Control == "throttle.ministick.press").Select(r => r.Function + "@" + r.Control + "[" + string.Join(",", r.Aircraft) + "]"))
                     + " | not placed: " + string.Join("; ", plan.NotPlaced.Where(n => n.Function.StartsWith("tdc", StringComparison.Ordinal)).Select(n => n.Function + ": " + n.Reason));
        Assert.True(plan.Placed.Any(r => r.Function == "tdc_horizontal" && r.Control == "throttle.axis.ministick.x"), tdc);
        // (on the press unless a more important function of the F-16 holds it - here the intercom switch outranks it)
        SetupNotPlaced? press = plan.NotPlaced.FirstOrDefault(n => n.Function == "tdc_depress" && n.Aircraft.Contains("F-16C_50"));
        Assert.True(press == null ? plan.Placed.Any(r => r.Function == "tdc_depress" && r.Control == "throttle.ministick.press") :
                    plan.Placed.Where(r => r.Control == "throttle.ministick.press" && r.Aircraft.Contains("F-16C_50")).Any(r => r.Importance >= press.Importance), tdc);
    }

    [Fact]
    public void OneBrakeLever_GetsOneWheelBrakeRelation_ForBothWheels()
    {
        (SetupPlan plan, SetupRequest request) = Plan(Hotas(brakeLever: true, pedals: false, toeBrakes: false), "F-16C_50", "A-10C II");
        List<SetupPlanRelation> brakes = plan.Relations.Where(r => r.IsAxis && r.Function.StartsWith("wheelbrake", StringComparison.Ordinal)).ToList();
        Assert.Single(brakes);
        Assert.Equal("Wheel brake", brakes[0].Name);
        Assert.Equal("stick.axis.brake_lever", brakes[0].Control);
        Assert.Empty(Findings(plan, request, "brakes"));
    }

    [Fact]
    public void ToeBrakes_GetLeftAndRight_OnThePedals_WithTheRudder()
    {
        (SetupPlan plan, SetupRequest request) = Plan(Hotas(brakeLever: false, pedals: true, toeBrakes: true), "F-16C_50", "A-10C II");
        Assert.Contains(plan.Placed, r => r.Function == "wheelbrakeleftanalog" && r.Device == Pedals && r.Name == "Wheel brake left");
        Assert.Contains(plan.Placed, r => r.Function == "wheelbrakerightanalog" && r.Device == Pedals);
        Assert.Contains(plan.Placed, r => r.Function == "rudder" && r.Device == Pedals);
        // (the F-16's inverted toe brake slot is the same function: one relation for both aircraft)
        Assert.DoesNotContain(plan.Relations, r => r.Function.EndsWith("inv", StringComparison.Ordinal));
        Assert.Empty(Findings(plan, request, "pedals"));
    }

    [Fact]
    public void NoBrakeAxis_GetsTheButton_AndNoAxisRelationAtAll()
    {
        (SetupPlan plan, _) = Plan(Hotas(brakeLever: false, pedals: true, toeBrakes: false), "F-16C_50");
        Assert.DoesNotContain(plan.Relations, r => r.IsAxis && r.Function.StartsWith("wheelbrake", StringComparison.Ordinal));
        Assert.Contains(plan.Placed, r => r.Function == "wheelbrakes_button");
        Assert.Contains(plan.Placed, r => r.Function == "rudder" && r.Device == Pedals);
    }

    [Fact]
    public void SmallStick_OneFormPerFunction_GearBeforeFlapsAndSpeedBrake()
    {
        (SetupPlan plan, SetupRequest request) = Plan(SmallStick(), "F-16C_50", "A-10C II");
        Assert.Empty(Findings(plan, request, "b"));
        Assert.Empty(Findings(plan, request, "a"));
        Assert.Empty(Findings(plan, request, "c"));
        // the gear has an input for both aircraft (a toggle when it exists: one button)
        foreach (string plane in new[] { "F-16C_50", "A-10C II" })
            Assert.True(plan.Placed.Any(r => r.Function.StartsWith("gear", StringComparison.Ordinal) && r.Aircraft.Contains(plane)),
                plane + ": " + string.Join(" | ", plan.NotPlaced.Where(n => n.Function.StartsWith("gear", StringComparison.Ordinal)).Select(n => n.Relation + ": " + n.Reason)) + " || " +
                string.Join(" | ", plan.Placed.Where(r => r.Aircraft.Contains(plane)).Select(r => r.Name + "=" + r.Control + "+" + r.Modifier)));
        Assert.Contains(plan.Variants, v => v.Family == "gear" && v.Form == "toggle");
        Assert.True(plan.Notes.Any(n => n.StartsWith("Landing gear: one toggle button; ", StringComparison.Ordinal)), string.Join(" | ", plan.Notes));
    }

    [Fact]
    public void ActionStyleSeparate_GivesSeparateButtons()
    {
        (List<SetupDevice> devices, List<SetupInput> inputs) = Hotas(brakeLever: false, pedals: true, toeBrakes: true);
        List<string> errors = [];
        SetupCatalog.Load(Folder, errors, out Dictionary<string, SetupFunction> functions, out Dictionary<string, SetupAircraft> planes, out List<SetupCommand> commands);
        SetupRequest request = new()
        {
            Devices = devices, Inputs = inputs, Functions = functions, Aircraft = planes, Variants = SetupVariantTable.Load(Folder, errors),
            Commands = commands.Where(c => c.Aircraft == "F-16C_50").ToList(),
            Options = new SetupOptions { Games = ["DCS"], Modifiers = 0, Realism = 0.5, Seed = 1, ActionStyle = "toggle", ActionStyleFor = new(StringComparer.OrdinalIgnoreCase) { ["gear"] = "separate" } }
        };
        SetupPlan plan = SetupPlanner.Plan(request);
        Assert.Contains(plan.Variants, v => v.Family == "gear" && v.Form == "separate");
        Assert.DoesNotContain(plan.Relations, r => r.Function == "gear_toggle");
        Assert.Empty(SetupEconomy.Check(plan, request.Functions, request.Commands, request.Variants).Where(f => f.Kind == "b"));
    }

    [Fact]
    public void RelationNames_AreReadable_NeverTheCatalogsOldSpelling()
    {
        (SetupPlan plan, SetupRequest request) = Plan(Hotas(brakeLever: true, pedals: true, toeBrakes: true), "F-16C_50", "A-10C II", "Mi-24P_pilot", "Mi-24P_operator");
        Assert.Empty(Findings(plan, request, "names"));
        Assert.DoesNotContain(plan.Relations, r => r.Name.Contains("CenterDepress") || r.Name.Contains("Comm3 - Aft") || r.Name.StartsWith("GearIn", StringComparison.Ordinal));
        Assert.Contains(plan.Relations, r => r.Name.StartsWith("Dogfight switch: middle", StringComparison.Ordinal) || r.Function != "f_16_df_center_jf_nav_m2k_cmd_centerdepress");
        // a helicopter's collective is called so
        Assert.Contains(plan.Relations, r => r.Function == "throttleleftnonab" && r.Name.StartsWith("Collective", StringComparison.Ordinal) || r.Function != "throttleleftnonab");
    }

    [Fact]
    public void NotPlaced_OnlyRealGaps_EachOnce()
    {
        (SetupPlan plan, SetupRequest request) = Plan(SmallStick(), "F-16C_50", "A-10C II");
        Assert.Empty(Findings(plan, request, "unplaced"));
        // the A-10C's both-engines throttle next to its levers, the toggle next to its two buttons, the slew buttons next
        // to the slew axes: none of them listed
        Assert.DoesNotContain(plan.NotPlaced, n => n.Reason.StartsWith("the aircraft already have it", StringComparison.Ordinal));
        Assert.Equal(plan.NotPlaced.Count, plan.NotPlaced.Select(n => SetupPlanner.BareName(n.Relation)).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void TdcSlew_SameInputForTheF16AndTheA10()
    {
        (SetupPlan plan, _) = Plan(Hotas(brakeLever: false, pedals: true, toeBrakes: true), "F-16C_50", "A-10C II");
        List<SetupPlanRelation> slew = plan.Placed.Where(r => r.Function == "tdc_vertical").ToList();
        Assert.Single(slew);
        Assert.Contains("F-16C_50", slew[0].Aircraft);
        Assert.Contains("A-10C II", slew[0].Aircraft);
        Assert.DoesNotContain(plan.NotPlaced, n => n.Function.StartsWith("tdc_vertical", StringComparison.Ordinal));
    }

    [Fact]
    public void Taildragger_GetsLeftRightBrakeButtons_WhenThereIsRoom()
    {
        (List<SetupDevice> devices, List<SetupInput> inputs) = Hotas(brakeLever: true, pedals: false, toeBrakes: false);
        // (room: a button box with 40 more buttons)
        devices.Add(new() { Device = "Button Box {00000000-0000-0000-0000-0000000000a5}", Model = "Button Box", Kind = "panel", Connected = true, Role = SetupRoles.Panel });
        for (int i = 1; i <= 40; i++)
            inputs.Add(Button("Button Box {00000000-0000-0000-0000-0000000000a5}", i, "panel.button." + i));
        (SetupPlan plan, _) = Plan((devices, inputs), "P-51D");
        Assert.Contains(plan.Placed, r => r.Function == "wheelbrakesanalog" || r.IsAxis && r.Function.StartsWith("wheelbrake", StringComparison.Ordinal));
        Assert.True(plan.Variants.Any(v => v.Family == "diffbrake" && v.Form == "separate"), string.Join(" | ", plan.Variants.Select(v => v.Family + "=" + v.Form + " " + v.Reason)));
        // (left / right on one hat when a hat has both directions free, else listed as not placed)
        Assert.Contains(plan.Relations, r => r.Function == "wheelbrakeleft_button");
        Assert.Contains(plan.Relations, r => r.Function == "wheelbrakeright_button");
        // a jet with nosewheel steering never gets them
        (SetupPlan jet, _) = Plan(Hotas(brakeLever: true, pedals: false, toeBrakes: false), "F-16C_50");
        Assert.DoesNotContain(jet.Relations, r => r.Function == "wheelbrakeleft_button");
    }

    [Fact]
    public void PlanItems_CarryGamePlaneFunctionAndNames()
    {
        (SetupPlan plan, _) = Plan(Hotas(brakeLever: false, pedals: true, toeBrakes: true), "F-16C_50", "Mi-24P_pilot", "Mi-24P_operator");
        SetupPlanRelation gear = plan.Placed.First(r => r.Function.StartsWith("gear", StringComparison.Ordinal) && r.Aircraft.Contains("Mi-24P_pilot"));
        SetupPlanItem item = gear.Items.First(i => i.Seat == "Mi-24P_pilot");
        Assert.Equal("DCS", item.Game);
        Assert.Equal("Mi-24P", item.Plane);
        Assert.Equal(gear.Name, item.RelationName);
        Assert.False(string.IsNullOrEmpty(item.Function));
        string json = SetupPlanJson.Write(plan, false);
        SetupPlan back = SetupPlanJson.Read(json);
        Assert.Equal(plan.Variants.Count, back.Variants.Count);
        Assert.Equal("Mi-24P", back.Relations.First(r => r.Name == gear.Name).Items.First(i => i.Seat == "Mi-24P_pilot").Plane);
    }

    [Fact]
    public void Seats_FoldIntoOneAircraft_AiMenuIsNoAircraft()
    {
        List<AircraftGrouping.Group> groups = AircraftGrouping.Build(new[] { "Mi-24P_operator", "Mi-24P_pilot", "Mi-24P_AI_Menu", "Mi-24P_AimingStation", "F-16C_50", "AH-64D_BLK_II_CPG", "AH-64D_BLK_II_PLT", "F-15E", "F-15E_WSO" }
            .Select(k => new KeyValuePair<string, string>("DCS", k)));
        AircraftGrouping.Group mi24 = groups.Single(g => g.Parent == "Mi-24P");
        Assert.Equal("Mi-24P_pilot", mi24.Primary);
        Assert.True(mi24.Seats.Single(s => s.Key == "Mi-24P_AI_Menu").Pseudo);
        Assert.Equal("AH-64D_BLK_II_PLT", groups.Single(g => g.Parent == "AH-64D_BLK_II").Primary);
        Assert.Equal(2, groups.Single(g => g.Parent == "F-15E").Seats.Count);
        Assert.Equal("F-16C_50", AircraftGrouping.ParentOf("F-16C_50_easy"));
        Assert.True(AircraftGrouping.IsNonPilotSeat("Mi-24P_operator"));
        Assert.False(AircraftGrouping.IsNonPilotSeat("Mi-24P_pilot"));
        Assert.False(AircraftGrouping.IsNonPilotSeat("F-16C_50"));
    }

    // (fix 2.7.6) What the plan's notes say on toggle or separate buttons is what was placed, per aircraft: the F-16 has no
    // speed brake toggle in DCS - it got extend + retract under "Speed brake: one toggle button". Every aircraft with
    // another form than the one decided is named in a note of its own; gear, flaps, speed brake, master arm, tail hook,
    // gun arm and the other families of the F-16, A-10C and F/A-18C on a small stick.
    [Fact]
    public void SmallStick_NotesSayWhatWasPlaced_ForEveryAircraft()
    {
        (SetupPlan plan, SetupRequest request) = Plan(SmallStick(), "F-16C_50", "A-10C II", "FA-18C_hornet");
        Assert.Empty(Findings(plan, request, "notes").Select(f => f.Plane + ": " + f.Text));
        foreach (SetupVariantFamily family in request.Variants!.Families)
        {
            List<SetupVariantChoice> said = plan.Variants.Where(v => v.Family == family.Id).ToList();
            if (said.Count == 0)
                continue;
            foreach (string plane in new[] { "F-16C_50", "A-10C II", "FA-18C_hornet" })
            {
                List<string> slots = plan.Placed.Where(r => r.Aircraft.Contains(plane) && family.All.Contains(r.Function, StringComparer.OrdinalIgnoreCase)).Select(r => r.Function).ToList();
                if (slots.Count == 0)
                    continue;
                SetupVariantChoice? mine = said.FirstOrDefault(v => v.Planes.Contains(plane));
                Assert.True(mine != null, family.Name + ": no note covers " + plane + " (" + string.Join(", ", slots) + ")");
                Assert.All(slots, s => Assert.True(SetupVariants.FormAllows(family, mine!.Form, s), family.Name + " " + plane + ": " + mine.Form + " but " + s));
                // (a form other than the decided one is named in its note)
                if (mine!.Exception && mine.Form != "single-position")
                    Assert.True(plan.Notes.Any(n => n.StartsWith(family.Name + ": ", StringComparison.Ordinal) && n.Contains(plane, StringComparison.Ordinal)),
                                family.Name + " " + plane + " (" + mine.Form + "): " + string.Join(" | ", plan.Notes.Where(n => n.StartsWith(family.Name + ": ", StringComparison.Ordinal))));
            }
        }
        // the F-16's speed brake: separate buttons, and the note says so for the F-16
        if (plan.Placed.Any(r => r.Function == "airbakeextend" && r.Aircraft.Contains("F-16C_50")))
            Assert.Contains(plan.Notes, n => n.StartsWith("Speed brake: separate buttons for ", StringComparison.Ordinal) && n.Contains("F-16C_50", StringComparison.Ordinal));
        Assert.DoesNotContain(plan.Placed, r => r.Function == "airbrake_toggle" && r.Aircraft.Contains("F-16C_50"));
    }

    // (fix 2.7.6) The MiG-15bis has a speed brake toggle, its _easy variant only extend / retract: one aircraft for the user,
    // one form for both - never "Speed brake retract [MiG-15bis]" alone on a button next to the MiG-15bis' toggle.
    [Fact]
    public void SeatsAndEasyVariant_OneFormPerAircraft()
    {
        (SetupPlan plan, SetupRequest request) = Plan(SmallStick(), "F-16C_50", "A-10C II", "MiG-15bis", "MiG-15bis_easy");
        Assert.Empty(Findings(plan, request, "notes").Select(f => f.Plane + ": " + f.Text));
        Assert.Empty(Findings(plan, request, "b").Select(f => f.Plane + ": " + f.Text));
        SetupVariantFamily airbrake = request.Variants!.Families.First(f => f.Id == "airbrake");
        string FormOf(string plane) => string.Join(",", plan.Relations.Where(r => r.Aircraft.Contains(plane) && airbrake.All.Contains(r.Function)).Select(r => r.Function).Distinct().OrderBy(f => f));
        Assert.Equal(FormOf("MiG-15bis"), FormOf("MiG-15bis_easy"));
        SetupVariantChoice choice = plan.Variants.First(v => v.Family == "airbrake" && v.Planes.Contains("MiG-15bis"));
        Assert.Contains("MiG-15bis_easy", choice.Planes);
        // (a pair: both halves placed or none, on one device)
        List<SetupPlanRelation> halves = plan.Placed.Where(r => r.Aircraft.Contains("MiG-15bis_easy") && airbrake.Separate.Contains(r.Function)).ToList();
        Assert.True(halves.Count == 0 || (halves.Select(r => r.Function).Distinct().Count() == 2 && halves.Select(r => r.Device).Distinct().Count() == 1),
                    string.Join("; ", halves.Select(r => r.Name + "@" + r.Control)));
    }

    // (fix 2.7.6) Elite Dangerous has no speed brake: "Set speed to 0 %" is its own function (throttle to zero / full stop),
    // like X4's "stop engines" and Fate of the Galaxy's "throttle to zero"; none of them is a speed brake.
    [Fact]
    public void SpaceGames_ThrottleToZero_IsNoSpeedBrake()
    {
        List<string> errors = [];
        Assert.True(SetupCatalog.Load(Folder, errors, out Dictionary<string, SetupFunction> functions, out _, out List<SetupCommand> commands), string.Join("; ", errors));
        SetupVariantTable variants = SetupVariantTable.Load(Folder, errors);
        SetupVariantFamily airbrake = variants.Families.First(f => f.Id == "airbrake");
        foreach ((string game, string action) in new[] { ("EliteDangerous", "SetSpeedZero"), ("X4", "INPUT_ACTION_STOP"), ("FateOfTheGalaxy", "ZERO_THROTTLE") })
        {
            List<SetupCommand> rows = commands.Where(c => c.Game == game && c.Action == action).ToList();
            Assert.NotEmpty(rows);
            Assert.All(rows, c => Assert.Equal("throttle_zero", c.Function));
        }
        Assert.DoesNotContain(commands, c => c.Game == "EliteDangerous" && airbrake.All.Contains(c.Function));
        Assert.True(functions.ContainsKey("throttle_zero"));
        Assert.Equal("Throttle to zero (full stop)", SetupCatalog.ReadableNames(Folder)["throttle_zero"]);
        // (Elite's toggles are filed once, as toggles: the ship lights not also as "landing lights on", the HUD mode not as
        // two master modes, supercruise not as cruise control)
        Assert.Single(commands, c => c.Game == "EliteDangerous" && c.Action == "ShipSpotLightToggle");
        Assert.Single(commands, c => c.Game == "EliteDangerous" && c.Action == "PlayerHUDModeToggle");
        Assert.DoesNotContain(commands, c => c.Game == "EliteDangerous" && c.Function == "space_cruise_control");
    }
}
