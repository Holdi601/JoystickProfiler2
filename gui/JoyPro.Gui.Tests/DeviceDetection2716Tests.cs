using System.Linq;
using JoyPro.DeviceReference;
using Xunit;

namespace JoyPro.Gui.Tests;

// (2.7.16) A tester's "Wrong device?" report: "WINCTRL Orion Joystick Base Metal 2 + ZAXIS + JGRIP-F16" (4098:BEA9; 7 axes,
// 32 buttons, 1 hat on its first HID part) was taken for a CarrierAce F/A-18 grip; the user picked the ViperAce EX. The
// "JGRIP-F16" part names the F-16 grips (ViperAce and ViperAce EX report it), and the axes tell them apart: the EX's
// ministick (Rx/Ry) and lever (Rz). WinWing's bases split their buttons over four HID parts of 32 each.
public sealed class DeviceDetection2716Tests
{
    private static readonly DeviceCatalog Catalog = DeviceCatalog.Load(DeviceReferenceTests.ShippedCatalog);

    private static DeviceMatch Identify(string vidPid, string name, int buttons, int hats, params string[] axes) =>
        DeviceIdentifier.Identify(Catalog, new DeviceProbe { VidPid = vidPid, ProductName = name, InstanceName = name, Buttons = buttons, Hats = hats, Axes = axes.Length > 0 ? axes.ToList() : null });

    private const string WinCtrlName = "WINCTRL Orion Joystick Base Metal 2 + ZAXIS + JGRIP-F16";

    [Fact]
    public void WinCtrlOrionMetal2_WithF16Grip_IsAnF16Grip_TheExWhenItReportsTheMinistickAndLever()
    {
        DeviceMatch match = Identify("4098:BEA9", WinCtrlName, 32, 1, "JOY_X", "JOY_Y", "JOY_Z", "JOY_RX", "JOY_RY", "JOY_RZ", "JOY_SLIDER1");
        Assert.Equal("winwing-viperace-ex-joystick-grip", match.Model?.Id);
        Assert.Equal("winwing-orion2-joystick-base", match.BaseModel?.Id);
        Assert.Equal(["winwing-viperace-ex-joystick-grip", "winwing-viperace-joystick-grip"], match.Choices.Select(c => c.Id).ToArray());
        Assert.DoesNotContain(match.Choices, c => c.Id.Contains("carrierace"));
    }

    [Fact]
    public void OrionWithPlainF16Grip_WithoutMinistickAxes_IsTheViperAce()
    {
        DeviceMatch match = Identify("4098:BEA9", WinCtrlName, 32, 1, "JOY_X", "JOY_Y", "JOY_Z", "JOY_SLIDER1");
        Assert.Equal("winwing-viperace-joystick-grip", match.Model?.Id);
        Assert.Contains(match.Choices, c => c.Id == "winwing-viperace-ex-joystick-grip");

        // The older firmware's name too, and unknown axes: the plain grip first.
        DeviceMatch older = Identify("4098:BEA9", "Orion Joystick Base 2 + ZAXIS + JGRIP-F16", -1, -1);
        Assert.Equal("winwing-viperace-joystick-grip", older.Model?.Id);
    }
}
