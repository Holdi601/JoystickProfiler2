using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JoyPro.Setup;
using Xunit;

namespace JoyPro.Gui.Tests;

// The cockpit keypads and display keys are laid out too (owner list 2026-11-28): a UFC / ICP keypad panel digits on
// digits, an MFD bezel panel the display keys, the keyboard's number block for the cockpit keypads (DCS only, only when
// the user picks that role) and the letters of a cockpit keyboard with the chosen modifier; they count in the coverage.
public sealed class SetupPlannerKeypadTests
{
    private const string Stick = "VKB Stick {00000000-0000-0000-0000-0000000000b1}";
    private const string Throttle = "VPC Throttle {00000000-0000-0000-0000-0000000000b2}";
    private const string Box = "Button Box {00000000-0000-0000-0000-0000000000b3}";
    private const string Icp = "ICP Panel {00000000-0000-0000-0000-0000000000b4}";

    private static string Folder()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "JoyPro.sln")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return Path.Combine(dir!.FullName, "EngineOnly_Runtime", "DB", "Functions");
    }

    private static SetupInput Axis(string device, string input, string control) => new() { Device = device, Input = input, Control = control, IsAxis = true, Type = "analog" };

    private static SetupInput Button(string device, int number, string control, string label = "") =>
        new() { Device = device, Input = "JOY_BTN" + number, Control = control, Label = label, Type = "momentary" };

    // A stick (trigger, release, two hats, four buttons) and a throttle (lever, two hats, eight buttons).
    private static (List<SetupDevice> Devices, List<SetupInput> Inputs) Hotas()
    {
        List<SetupDevice> devices =
        [
            new() { Device = Stick, Model = "VKB Stick", Kind = "stick", Hand = "right", Connected = true, Role = SetupRoles.MainStick },
            new() { Device = Throttle, Model = "VPC Throttle", Kind = "throttle", Hand = "left", Connected = true, Role = SetupRoles.Throttle }
        ];
        List<SetupInput> inputs = [Axis(Stick, "JOY_X", "stick.axis.roll"), Axis(Stick, "JOY_Y", "stick.axis.pitch"), Axis(Stick, "JOY_RZ", "stick.axis.twist"),
                                   Button(Stick, 1, "stick.trigger.stage1"), Button(Stick, 2, "stick.weapon_release"), Axis(Throttle, "JOY_Z", "throttle.axis.main")];
        int n = 3;
        foreach (string hat in new[] { "tms", "cms" })
            foreach (string dir in new[] { "up", "down", "left", "right", "press" })
                inputs.Add(Button(Stick, n++, "stick.hat." + hat + "." + dir));
        for (int i = 1; i <= 4; i++)
            inputs.Add(Button(Stick, n++, "stick.button.thumb." + i));
        n = 1;
        foreach (string hat in new[] { "1", "2" })
            foreach (string dir in new[] { "up", "down", "left", "right", "press" })
                inputs.Add(Button(Throttle, n++, "throttle.hat." + hat + "." + dir));
        for (int i = 1; i <= 8; i++)
            inputs.Add(Button(Throttle, n++, "throttle.button." + i));
        return (devices, inputs);
    }

    private static (List<SetupDevice> Devices, List<SetupInput> Inputs) With(string role)
    {
        (List<SetupDevice> devices, List<SetupInput> inputs) = Hotas();
        devices.Add(SetupKeyboard.MakeDevice(role));
        inputs.AddRange(SetupKeyboard.Inputs(role));
        return (devices, inputs);
    }

    // A button box with 20 unlabelled buttons in the given role.
    private static (List<SetupDevice> Devices, List<SetupInput> Inputs) WithBox(string role)
    {
        (List<SetupDevice> devices, List<SetupInput> inputs) = Hotas();
        devices.Add(new() { Device = Box, Model = "Button Box", Kind = "buttonbox", Connected = true, Role = role });
        for (int i = 1; i <= 20; i++)
            inputs.Add(Button(Box, i, "panel.button." + i));
        return (devices, inputs);
    }

    private static SetupPlan Plan((List<SetupDevice> Devices, List<SetupInput> Inputs) setup, string keyboardModifier = SetupKeyboard.DefaultModifier, params string[] aircraft)
    {
        List<string> errors = [];
        string folder = Folder();
        Assert.True(SetupCatalog.Load(folder, errors, out Dictionary<string, SetupFunction> functions, out Dictionary<string, SetupAircraft> planes, out List<SetupCommand> commands), string.Join("; ", errors));
        HashSet<string> wanted = new(aircraft.Length > 0 ? aircraft : ["F-16C_50", "A-10C II"], StringComparer.OrdinalIgnoreCase);
        SetupRequest request = new()
        {
            Devices = setup.Devices,
            Inputs = setup.Inputs,
            Functions = functions,
            Aircraft = planes,
            Commands = commands.Where(c => c.Game == "DCS" && wanted.Contains(c.Aircraft)).ToList(),
            Variants = SetupVariantTable.Load(folder, errors),
            Options = new SetupOptions { Games = ["DCS"], Modifiers = 0, PreferFewer = true, Realism = 0.5, Seed = 1, KeyboardModifier = keyboardModifier }
        };
        return SetupPlanner.Plan(request);
    }

    private static SetupPlanRelation? On(SetupPlan plan, string function, string plane) =>
        plan.Placed.FirstOrDefault(r => r.Function == function && r.Aircraft.Contains(plane, StringComparer.OrdinalIgnoreCase));

    [Fact]
    public void Numpad_TakesTheKeypadDigitsEnterAndClear_AndNothingElse()
    {
        SetupPlan plan = Plan(With(SetupRoles.Numpad));
        Assert.Equal("NumberPad1", On(plan, "ufc_1", "F-16C_50")?.Input);
        Assert.Equal("NumberPad2", On(plan, "ufc_2_2", "F-16C_50")?.Input);
        Assert.Equal("NumberPad0", On(plan, "ufc_0", "A-10C II")?.Input);
        Assert.Equal("NumberPadEnter", On(plan, "ufc_enter", "F-16C_50")?.Input);
        List<SetupPlanRelation> keys = plan.Placed.Where(r => SetupKeyboard.IsKeyboard(r.Device)).ToList();
        Assert.All(keys, r => Assert.StartsWith("ufc", r.Function, StringComparison.Ordinal));
        Assert.All(keys, r => Assert.Equal(string.Empty, r.Modifier));
        Assert.Contains(plan.Notes, n => n.StartsWith("Cockpit keypads on your keyboard: ", StringComparison.Ordinal));
        SetupQuality f16 = plan.Quality.Single(q => q.Aircraft == "F-16C_50");
        Assert.True(f16.KeypadTotal > 0 && f16.KeypadPlaced >= 11, f16.KeypadPlaced + " of " + f16.KeypadTotal);
        Assert.Equal("your numpad", f16.KeypadWhere);
    }

    [Fact]
    public void CockpitKeyboard_LettersOnTheLetterKeys_WithTheChosenModifier()
    {
        SetupPlan plan = Plan(With(SetupRoles.CockpitKeyboard), "RAlt");
        SetupPlanRelation? a = On(plan, "ufc_a", "A-10C II");
        Assert.NotNull(a);
        Assert.Equal("A", a!.Input);
        Assert.Equal("RAlt", a.Modifier);
        Assert.Contains(plan.Modifiers, m => m.Name == "RAlt" && m.Device == SetupKeyboard.Device && m.Input == "RightAlt");
        // (the digits stay on the number block, without the modifier)
        Assert.Equal(string.Empty, On(plan, "ufc_1", "A-10C II")?.Modifier);
        Assert.Equal("your numpad + keyboard", plan.Quality.Single(q => q.Aircraft == "A-10C II").KeypadWhere);
    }

    [Fact]
    public void NoKeypadDevice_KeypadsCountAsNotCovered()
    {
        SetupPlan plan = Plan(Hotas());
        SetupQuality f16 = plan.Quality.Single(q => q.Aircraft == "F-16C_50");
        Assert.True(f16.KeypadTotal > 0);
        Assert.Equal(0, f16.KeypadPlaced);
        Assert.Equal(string.Empty, f16.KeypadWhere);
        Assert.True(f16.Total > f16.Placed);
        Assert.DoesNotContain(plan.Placed, r => r.Function.StartsWith("ufc", StringComparison.Ordinal) && r.Device == Stick);
    }

    [Fact]
    public void KeypadPanel_UnlabelledButtonBox_DigitsInOrder_OnlyKeypadFunctions()
    {
        SetupPlan plan = Plan(WithBox(SetupRoles.KeypadPanel));
        Assert.Equal("JOY_BTN1", On(plan, "ufc_1", "F-16C_50")?.Input);
        Assert.Equal("JOY_BTN10", On(plan, "ufc_0", "F-16C_50")?.Input);
        Assert.Equal("JOY_BTN11", On(plan, "ufc_enter", "F-16C_50")?.Input);
        Assert.All(plan.Placed.Where(r => r.Device == Box && int.Parse(r.Input.Substring("JOY_BTN".Length)) <= 15), r => Assert.StartsWith("ufc", r.Function, StringComparison.Ordinal));
    }

    [Fact]
    public void MfdPanel_UnlabelledButtonBox_DisplayKeysInOrder()
    {
        SetupPlan plan = Plan(WithBox(SetupRoles.MfdPanel));
        Assert.Equal("JOY_BTN1", On(plan, "mfd_left_t1", "F-16C_50")?.Input);
        Assert.Equal("JOY_BTN6", On(plan, "mfd_left_r1", "F-16C_50")?.Input);
        Assert.Equal("JOY_BTN20", On(plan, "mfd_left_l5", "F-16C_50")?.Input);
        Assert.All(plan.Placed.Where(r => r.Device == Box), r => Assert.StartsWith("mfd_", r.Function, StringComparison.Ordinal));
    }

    // (panel sweep 2026-11-28) A panel with four encoders and four latched toggles, the third one under a guard: one
    // function per knob (its two turns a pair, increase on clockwise), master arm on the guarded toggle when it is placed.
    [Fact]
    public void PanelKnobs_OneFunctionPerKnob_GuardedSwitchForMasterArm()
    {
        (List<SetupDevice> devices, List<SetupInput> inputs) = Hotas();
        devices.Add(new() { Device = Box, Model = "Panel", Kind = "panel", Connected = true, Role = SetupRoles.Panel });
        int n = 1;
        for (int k = 1; k <= 4; k++)
        {
            inputs.Add(new SetupInput { Device = Box, Input = "JOY_BTN" + n++, Control = "panel.rotary." + k + ".cw", Type = "rotary" });
            inputs.Add(new SetupInput { Device = Box, Input = "JOY_BTN" + n++, Control = "panel.rotary." + k + ".ccw", Type = "rotary" });
        }
        for (int t = 1; t <= 4; t++)
        {
            inputs.Add(new SetupInput { Device = Box, Input = "JOY_BTN" + n++, Control = "panel.toggle." + t + ".up", Type = "latched", Guarded = t == 3 });
            inputs.Add(new SetupInput { Device = Box, Input = "JOY_BTN" + n++, Control = "panel.toggle." + t + ".down", Type = "latched", Guarded = t == 3 });
        }
        List<string> errors = [];
        Assert.True(SetupCatalog.Load(Folder(), errors, out Dictionary<string, SetupFunction> functions, out _, out List<SetupCommand> commands), string.Join("; ", errors));
        SetupPlan plan = Plan((devices, inputs));
        Assert.Empty(SetupEconomy.Check(plan, functions, commands, SetupVariantTable.Load(Folder(), errors)).Where(f => f.Kind == "knob"));
        foreach (SetupPlanRelation turn in plan.Placed.Where(r => r.Device == Box && SetupPlanner.KnobTurn.IsMatch(r.Control)))
        {
            string name = turn.Name;
            if (name.Contains('+') || name.Contains("brighter", StringComparison.OrdinalIgnoreCase) || name.Contains("increase", StringComparison.OrdinalIgnoreCase))
                Assert.EndsWith(".cw", turn.Control, StringComparison.Ordinal);
        }
        foreach (SetupPlanRelation arm in plan.Placed.Where(r => r.Device == Box && r.Function.StartsWith("master_arm", StringComparison.Ordinal)))
            Assert.StartsWith("panel.toggle.3.", arm.Control, StringComparison.Ordinal);
    }

    // (2.7.7, Hoowalt D202 tiller had no axis function) A nose wheel steering tiller's axis takes the steering axis of the
    // aircraft that have one (DCS C-130J nose wheel steering, CH-47F steering control knob); never a knob that stays put.
    [Fact]
    public void TillerAxis_TakesTheNoseWheelSteeringAxis()
    {
        const string Tiller = "Tiller {00000000-0000-0000-0000-0000000000b5}";
        (List<SetupDevice> devices, List<SetupInput> inputs) = Hotas();
        devices.Add(new() { Device = Tiller, Model = "Tiller", Kind = "panel", Connected = true, Role = SetupRoles.Panel });
        inputs.Add(new SetupInput { Device = Tiller, Input = "JOY_X", Control = "panel.axis.1", Label = "tiller (spring-centred, +/-75 degrees)", IsAxis = true, Type = "centring" });
        inputs.Add(Button(Tiller, 1, "panel.button.1", "PEDAL DISC"));
        SetupPlan plan = Plan((devices, inputs), SetupKeyboard.DefaultModifier, "C-130J", "CH-47F");
        foreach (string plane in new[] { "C-130J", "CH-47F" })
        {
            SetupPlanRelation? steer = On(plan, "nosewheel_steering_axis", plane);
            Assert.NotNull(steer);
            Assert.Equal(Tiller, steer!.Device);
            Assert.Equal("JOY_X", steer.Input);
        }
    }

    [Fact]
    public void LabelledIcp_DigitsOnDigits()
    {
        (List<SetupDevice> devices, List<SetupInput> inputs) = Hotas();
        devices.Add(new() { Device = Icp, Model = "WinCtrl F-16 ICP", Kind = "panel", Connected = true, Role = SetupRoles.KeypadPanel });
        string[] labels = ["COM1", "COM2", "IFF", "LIST", "A-A", "A-G", "1 T-ILS", "2 ALOW", "3", "RCL", "4 STPT", "5 CRUS", "6 TIME", "ENTR", "7 MARK", "8 FIX", "9 A-CAL", "0 M-SEL"];
        for (int i = 0; i < labels.Length; i++)
            inputs.Add(Button(Icp, i + 1, "panel.button." + (i + 1), labels[i]));
        Assert.True(SetupRoles.KeypadInputs(inputs.Where(i => i.Device == Icp)));
        SetupPlan plan = Plan((devices, inputs));
        Dictionary<string, string> labelOf = inputs.Where(i => i.Device == Icp).ToDictionary(i => i.Input, i => i.Label);
        foreach ((string function, string digit) in new[] { ("ufc_1", "1"), ("ufc_2_2", "2"), ("ufc_5", "5"), ("ufc_0", "0"), ("ufc_enter", "ENTR") })
        {
            SetupPlanRelation? key = On(plan, function, "F-16C_50");
            Assert.NotNull(key);
            Assert.Equal(Icp, key!.Device);
            Assert.StartsWith(digit, labelOf[key.Input], StringComparison.Ordinal);
        }
        Assert.Equal("a keypad panel", plan.Quality.Single(q => q.Aircraft == "F-16C_50").KeypadWhere);
    }

    // (2.7.7) An F-16 ICP and an F/A-18 UFC in one setup: the F-16's keys all go to the ICP ("1 T-ILS" is key 1 as much as
    // the UFC's bare "1"), the Hornet's to the UFC - the digits never split between the two keypads.
    [Fact]
    public void TwoKeypads_EachAircraftUsesItsOwnReplica()
    {
        const string ufc = "Hornet UFC {00000000-0000-0000-0000-0000000000b5}";
        (List<SetupDevice> devices, List<SetupInput> inputs) = Hotas();
        devices.Add(new() { Device = Icp, Model = "Simgears F16 ICP PRO (F-16 Integrated Control Panel)", Kind = "panel", Connected = true, Role = SetupRoles.KeypadPanel });
        devices.Add(new() { Device = ufc, Model = "MOZA FMP18 FPP Front Panel Module (F/A-18 UFC + HUD control panel)", Kind = "panel", Connected = true, Role = SetupRoles.KeypadPanel });
        string[] icp = ["COM1", "COM2", "IFF", "LIST", "A-A", "A-G", "1 T-ILS", "2 ALOW", "3", "RCL", "4 STPT", "5 CRUS", "6 TIME", "ENTR", "7 MARK", "8 FIX", "9 A-CAL", "0 M-SEL"];
        for (int i = 0; i < icp.Length; i++)
            inputs.Add(Button(Icp, i + 1, "panel.button." + (i + 1), icp[i]));
        string[] keys = ["1", "2 N", "3", "4 W", "5", "6 E", "7", "8 S", "9", "CLR", "0 -", "ENT"];
        for (int i = 0; i < keys.Length; i++)
            inputs.Add(Button(ufc, i + 1, "panel.button." + (i + 1), keys[i]));
        foreach ((string plane, string own) in new[] { ("F-16C_50", Icp), ("FA-18C_hornet", ufc) })
        {
            SetupPlan plan = Plan((devices, inputs), SetupKeyboard.DefaultModifier, plane);
            foreach (string digit in new[] { "1", "5", "7", "9" })
            {
                SetupPlanRelation? key = plan.Placed.FirstOrDefault(r => r.Device != Stick && r.Device != Throttle && r.Aircraft.Contains(plane, StringComparer.OrdinalIgnoreCase) &&
                                                                         inputs.Any(i => i.Device == r.Device && i.Input == r.Input && i.Label.Split(' ')[0] == digit));
                Assert.NotNull(key);
                Assert.Equal(own, key!.Device);
            }
        }
    }
}
