using System;
using System.IO;
using System.Linq;
using JoyPro.DeviceReference;
using JoyPro.Gui.Services;
using JoyPro.Gui.ViewModels;
using Xunit;

namespace JoyPro.Gui.Tests;

// (2.7.18) Public device reports of 2026-12: a Virpil Rotor TCS Plus base without a hand prefix in its name, the grip
// picked for a MOZA AB9 through "Wrong device?", and the X52 Pro's rear scroll wheel.
public sealed class DeviceReports2718Tests
{
    private static readonly DeviceCatalog Catalog = DeviceCatalog.Load(DeviceReferenceTests.ShippedCatalog);

    private static DeviceMatch Identify(string vidPid, string name, int buttons = -1, int hats = -1) =>
        DeviceIdentifier.Identify(Catalog, new DeviceProbe { VidPid = vidPid, ProductName = name, InstanceName = name, Buttons = buttons, Hats = hats });

    [Fact]
    public void VirpilRotorTcsPlus_WithoutHandPrefix_IsTheRotorTcsPlusBase()
    {
        // "VPC Rotor TCS PLUS" 3344:032B, 6 axes, 33 buttons, 0 hats (a grip on it, not named).
        DeviceMatch match = Identify("3344:032B", "VPC Rotor TCS PLUS", 33, 0);
        Assert.Equal("virpil-rotor-tcs-plus-base", match.BaseModel?.Id ?? match.Model?.Id);
        // By the name alone too (another firmware's USB id).
        DeviceMatch byName = Identify("3344:7FFF", "VPC Rotor TCS PLUS", 33, 0);
        Assert.Equal("virpil-rotor-tcs-plus-base", byName.BaseModel?.Id ?? byName.Model?.Id);
    }

    [Fact]
    public void WrongDevice_GripOfTheShownBase_IsRemembered_ButNotReported()
    {
        string work = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "wrong2718-" + Guid.NewGuid().ToString("N"));
        string? previous = Environment.GetEnvironmentVariable("JOYPRO_DATA_DIR");
        Environment.SetEnvironmentVariable("JOYPRO_DATA_DIR", work);
        try
        {
            const string device = "MOZA AB9 FFB Base {3c0d0000-0000-0000-0000-000000000046}";
            WrongDetectionViewModel question = new(device, "346E:1000", "MOZA AB9 FFB Base", 8, 128, 1, null, "moza-ab9", "MOZA AB9 FFB Flight Base", "test", Catalog);
            // The base's grips come first.
            Assert.Contains(question.Results.Take(Catalog.GripsOf("moza-ab9").Count), r => r.Id == "moza-mh16");
            question.Selected = question.Results.First(r => r.Id == "moza-mh16");
            Assert.True(question.IsGripOfGuess);
            Assert.True(question.Confirm());
            Assert.False(question.Reported);
            Assert.Equal(string.Empty, question.ReportFile);
            Assert.Equal("moza-mh16", WrongDetection.PickOf(device, "346E:1000"));
            Assert.Empty(WrongDetection.Pending());

            // Another model than a grip of the shown base is still reported.
            question.Query = "MOZA MTP Throttle";
            question.Selected = question.Results.First(r => r.Id == "moza-mtp");
            Assert.False(question.IsGripOfGuess);
            Assert.True(question.Confirm());
            Assert.True(question.Reported);
            Assert.Single(WrongDetection.Pending());
        }
        finally
        {
            Environment.SetEnvironmentVariable("JOYPRO_DATA_DIR", previous);
            try
            {
                Directory.Delete(work, true);
            }
            catch (IOException)
            {
            }
        }
    }

    [Fact]
    public void X52Pro_RearScrollWheel_HasItsClick()
    {
        RefDevice? x52 = Catalog.Find("logitech-x52-pro");
        Assert.NotNull(x52);
        Assert.Contains("06A3:0762", x52!.VidPids);
        Assert.Contains(x52.AllControls, c => c.Input == "JOY_BTN17");
        Assert.Contains(x52.AllControls, c => c.Input == "JOY_BTN18");
        Assert.Contains(x52.AllControls, c => c.Input == "JOY_BTN19" && c.Control == "throttle.button.7");
    }

    // The X52 without Pro numbers its buttons from 16 up differently from the Pro; the throttle hat's first button is up on both.
    [Theory]
    [InlineData("logitech-x52", "JOY_BTN16", "stick.hat.dms.up")]
    [InlineData("logitech-x52", "JOY_BTN18", "stick.hat.dms.down")]
    [InlineData("logitech-x52", "JOY_BTN20", "throttle.hat.1.up")]
    [InlineData("logitech-x52", "JOY_BTN22", "throttle.hat.1.down")]
    [InlineData("logitech-x52", "JOY_BTN24", "throttle.base.button.1")]
    [InlineData("logitech-x52", "JOY_BTN29", "throttle.base.button.6")]
    [InlineData("logitech-x52", "JOY_BTN30", "throttle.button.6")]
    [InlineData("logitech-x52", "JOY_BTN31", "throttle.button.3")]
    [InlineData("logitech-x52", "JOY_BTN32", "throttle.button.7")]
    [InlineData("logitech-x52", "JOY_BTN34", "throttle.button.5")]
    [InlineData("logitech-x52-pro", "JOY_BTN20", "stick.hat.dms.up")]
    [InlineData("logitech-x52-pro", "JOY_BTN24", "throttle.hat.1.up")]
    [InlineData("logitech-x52-pro", "JOY_BTN26", "throttle.hat.1.down")]
    public void X52_And_X52Pro_HaveTheirOwnButtonNumbers(string model, string input, string control)
    {
        RefDevice? device = Catalog.Find(model);
        Assert.NotNull(device);
        Assert.Equal(control, Assert.Single(device!.AllControls, c => c.Input == input).Control);
    }
}
