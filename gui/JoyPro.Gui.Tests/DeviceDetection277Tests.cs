using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using JoyPro.DeviceReference;
using JoyPro.Gui.Services;
using JoyPro.Gui.ViewModels;
using JoyPro.Setup;
using Xunit;

namespace JoyPro.Gui.Tests;

// (2.7.7) Device detection with the real USB ids and HID names of tester reports (support files of 2026-12-02/03 and a
// tester's screenshots of 2026-12-01): MOZA AB9 asks for its grip (MOZA and adapter grips), WinWing's combined sets,
// pedals never another maker's model by a generic name, the second throttle, "Wrong device?".
public sealed class DeviceDetection277Tests
{
    private static readonly DeviceCatalog Catalog = DeviceCatalog.Load(DeviceReferenceTests.ShippedCatalog);

    private static DeviceMatch Identify(string vidPid, string name, int buttons = -1, int hats = -1, params string[] axes) =>
        DeviceIdentifier.Identify(Catalog, new DeviceProbe { VidPid = vidPid, ProductName = name, InstanceName = name, Buttons = buttons, Hats = hats, Axes = axes.Length > 0 ? axes.ToList() : null });

    [Fact]
    public void MozaAb9_IsTheBase_AndAsksForItsGrip_MozaAndAdapterGrips()
    {
        // Both reports: "MOZA AB9 FFB Base" 346E:1000, 8 axes, 128 buttons, 1 hat (an MH16-less AB9 with a Virpil FLNKR,
        // another with a WinWing JGRIP-F16EX).
        DeviceMatch match = Identify("346E:1000", "MOZA AB9 FFB Base", 128, 1, "JOY_X", "JOY_Y", "JOY_Z", "JOY_RX", "JOY_RY", "JOY_RZ", "JOY_SLIDER1", "JOY_SLIDER2");
        Assert.Null(match.Model);
        Assert.Equal("choice", match.Method);
        Assert.Equal("moza-ab9", match.BaseModel?.Id);
        List<string> choices = match.Choices.Select(c => c.Id).ToList();
        Assert.Equal("moza-mh16", choices[0]);
        Assert.Contains("moza-mhg", choices);
        Assert.Contains("winwing-viperace-ex-joystick-grip", choices);
        Assert.Contains("virpil-flnkr-grip", choices);
        Assert.Contains("thrustmaster-f16c-viper-grip", choices);
        // The grip is never "named" by the base's name: no MOZA grip carries the AB9's name or USB id.
        Assert.All(Catalog.GripsOf("moza-ab9").Where(g => g.Base == "moza-ab9"), g =>
        {
            Assert.DoesNotContain("346E:1000", g.VidPids);
            Assert.DoesNotContain(g.Names, n => n.StartsWith("MOZA AB9", StringComparison.OrdinalIgnoreCase));
        });
        // A grip on an adapter sits on the AB9, not on the base it was made for.
        DeviceQuestion? question = DeviceChoices.Question(match, new DeviceProbe { VidPid = "346E:1000", ProductName = "MOZA AB9 FFB Base", Buttons = 128 }, Catalog);
        Assert.Equal("grip", question?.Kind);
    }

    [Fact]
    public void WinWingOrionThrottle_WithBothF15exHandles_IsTheCombinedGrip()
    {
        DeviceMatch match = Identify("4098:BD64", "WINCTRL Orion Throttle Base II + F15EX HANDLE L + F15EX HANDLE R", 128, 0);
        Assert.Equal("winwing-strikeace-ex-throttle-grip-pair", match.Model?.Id);
        Assert.Equal("winwing-orion2-throttle-base", match.BaseModel?.Id);
        // Named by its parts too (another firmware's prefix).
        List<RefDevice> grips = Catalog.GripsOf("winwing-orion2-throttle-base");
        List<RefDevice> parts = DeviceIdentifier.ByNameParts(Catalog, "SOME BASE + F15EX HANDLE L + F15EX HANDLE R", grips, new HashSet<string>());
        Assert.Equal("winwing-strikeace-ex-throttle-grip-pair", Assert.Single(parts).Id);
    }

    [Fact]
    public void CombinedEntries_HaveExactlyTheirPartsControls()
    {
        foreach (RefDevice set in Catalog.Devices.Where(d => d.Combines.Count > 0))
        {
            List<RefDevice> parts = set.Combines.Select(id => Catalog.Find(id) ?? throw new InvalidOperationException(set.Id + ": unknown part " + id)).ToList();
            Assert.Equal(parts.Sum(p => p.AllControls.Count()), set.AllControls.Count());
            List<string> inputs = set.AllControls.Select(c => c.Input).Where(i => i.Length > 0).ToList();
            Assert.Equal(inputs.Count, inputs.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        }
        Assert.Contains(Catalog.Devices, d => d.Id == "winwing-carrierace-ufc-hud");
        Assert.Contains(Catalog.Devices, d => d.Id == "winwing-fcu-efis-lr");
    }

    [Theory]
    [InlineData("4098:BEE1", "WINCTRL CarrierAce MFD L", "winwing-mfd1")]
    [InlineData("4098:BEE0", "WINCTRL CarrierAce MFD C", "winwing-mfd1")]
    [InlineData("4098:BEE2", "WINCTRL CarrierAce MFD R", "winwing-mfd1")]
    [InlineData("4098:BC1D", "WINWING FCU-320 + EFIS-320L", "winwing-fcu-efis-l")]
    [InlineData("4098:BA01", "WINWING FCU-320 + EFIS-320L + EFIS-320R", "winwing-fcu-efis-lr")]
    [InlineData("4098:BB10", "WINWING FCU", "winwing-fcu")]
    [InlineData("044F:B68F", "T-Pendular-Rudder", "thrustmaster-tpr")]
    [InlineData("044F:0404", "Throttle - HOTAS Warthog", "thrustmaster-hotas-warthog-throttle")]
    public void ReportedDevices_AreTheirExactModel(string vidPid, string name, string expected)
    {
        Assert.Equal(expected, Identify(vidPid, name).Model?.Id);
    }

    // (2.7.8, issue #11) The UFC1 + HUD1 and the CarrierAce UFC 2.0 + HUD report the same USB id and name
    // ("WINCTRL CarrierAce UFC + CarrierAce HUD", 8 axes, 128 buttons): never one of them silently, the user is asked.
    [Fact]
    public void CarrierAceUfcHud_SharedIdAndName_AsksUfc1OrUfc2()
    {
        DeviceProbe probe = new() { VidPid = "4098:BEDE", ProductName = "WINCTRL CarrierAce UFC + CarrierAce HUD", InstanceName = "WINCTRL CarrierAce UFC + CarrierAce HUD", Buttons = 128, Hats = 0,
                                    Axes = ["JOY_X", "JOY_Y", "JOY_Z", "JOY_RX", "JOY_RY", "JOY_RZ", "JOY_SLIDER1", "JOY_SLIDER2"] };
        DeviceMatch match = DeviceIdentifier.Identify(Catalog, probe);
        Assert.Contains(match.Model?.Id, new[] { "winwing-ufc1-hud1", "winwing-carrierace-ufc-hud" });
        DeviceQuestion? question = DeviceChoices.Question(match, probe, Catalog);
        Assert.NotNull(question);
        Assert.Equal("model", question!.Kind);
        List<string> ids = question.Candidates.Select(c => c.Model.Id).ToList();
        Assert.Contains("winwing-ufc1-hud1", ids);
        Assert.Contains("winwing-carrierace-ufc-hud", ids);
        // The UFC1 set has the UFC1's keys (its six top-edge switch positions 33-38), the HUD panel without inputs yet.
        RefDevice v1 = Catalog.Find("winwing-ufc1-hud1")!;
        Assert.Equal(["winwing-ufc1", "winwing-hud1"], v1.Combines);
        Assert.All(Enumerable.Range(33, 6), b => Assert.Contains(v1.AllControls, c => c.Input == "JOY_BTN" + b));
        // The old firmware's name names the set, the single UFC1 keeps its own name.
        Assert.Equal("winwing-ufc1-hud1", Identify(string.Empty, "WINWING UFC1 + HUD1").Model?.Id);
        Assert.Equal("winwing-ufc1", Identify(string.Empty, "WINWING UFC1").Model?.Id);
    }

    [Fact]
    public void WarthogStick_ByItsRealHidName_IsTheWarthogWithItsGripsOffered()
    {
        DeviceMatch match = Identify("044F:0402", "Joystick - HOTAS Warthog", 19, 1, "JOY_X", "JOY_Y");
        Assert.Equal("thrustmaster-warthog-stick", match.Model?.Id);
    }

    [Theory]
    // A generic name or another maker's name never picks another maker's model (the Orion pedals were shown as a TFRP).
    [InlineData("4098:BEF0", "WINCTRL Orion Combat Rudder Pedals Metal", "winwing-orion-combat-rudder-pedals-metal")]
    [InlineData("4098:BEFF", "WINCTRL ORION RUDDER PEDALS", "winwing-orion-metal-rudder-pedals")]
    [InlineData("4098:BEF1", "Rudder Pedals", null)]
    [InlineData("4098:BEF2", "T-Rudder", null)]
    [InlineData("4098:BEF3", "T.Flight Rudder Pedals", null)]
    [InlineData("1209:0001", "Rudder Pedals", null)]
    [InlineData("044F:B678", "T.Flight Rudder Pedals", "thrustmaster-tfrp")]
    [InlineData("04D8:EAB4", "Total Controls MFBB", null)]
    public void Pedals_AndUnknownDevices_NeverAnotherMakersModel(string vidPid, string name, string? expected)
    {
        DeviceMatch match = Identify(vidPid, name);
        Assert.Equal(expected, match.Model?.Id);
        if (expected == null)
            Assert.True(match.Choices.Count == 0 || match.Choices.All(c => DeviceMatchRules.VidOf(vidPid) == "" || c.VidPids.Count == 0 || c.VidPids.Any(v => v.StartsWith(DeviceMatchRules.VidOf(vidPid)))));
    }

    [Fact]
    public void MatchRules_GenericNames_AndMakers()
    {
        Assert.True(DeviceMatchRules.IsGenericName("Rudder Pedals"));
        Assert.True(DeviceMatchRules.IsGenericName("T.Flight Rudder Pedals"));
        Assert.False(DeviceMatchRules.IsGenericName("ORION RUDDER PEDALS"));
        Assert.False(DeviceMatchRules.PartialNameFits("WINWING Rudder Pedals", "Rudder Pedals"));
        Assert.True(DeviceMatchRules.PartialNameFits("MFG Crosswind V2/3", "MFG Crosswind V2"));
        Dictionary<string, string> claimed = DeviceMatchRules.ClaimedVids(Catalog.Devices.Where(d => d.Origin == "catalog"), d => d.Vendor, d => d.VidPids);
        Assert.Equal("WinWing (WinCtrl)", claimed["4098"]);
        Assert.False(claimed.ContainsKey("16D0"));
        Assert.False(DeviceMatchRules.MakerFits("4098:BEF0", "Thrustmaster", ["044F:B678"], claimed));
        Assert.True(DeviceMatchRules.MakerFits("044F:B678", "Thrustmaster", ["044F:B678"], claimed));
    }

    // The five devices of a tester's support file (2026-12-05, devices.txt; names and USB ids exactly, no GUIDs).
    private static readonly (string VidPid, string Name, int Buttons, int Hats, string[] Axes)[] PugDevices =
    [
        ("FFFF:2055", "VPforce Rhino FFB Joystick", 128, 1, ["JOY_X", "JOY_Y"]),
        ("4098:BF05", "WINWING F18 TAKEOFF PANEL 2", 45, 0, ["JOY_X", "JOY_Y"]),
        ("4098:BD64", "WINCTRL Orion Throttle Base II + F15EX HANDLE L + F15EX HANDLE R", 128, 0, ["JOY_X", "JOY_Y", "JOY_Z", "JOY_RX", "JOY_RY", "JOY_RZ", "JOY_SLIDER1", "JOY_SLIDER2"]),
        ("4098:BEF0", "WINCTRL Orion Combat Rudder Pedals Metal", 0, 0, ["JOY_RX", "JOY_RY", "JOY_RZ"]),
        ("294B:1901", "Bravo Throttle Quadrant", 48, 0, ["JOY_X", "JOY_Y", "JOY_Z", "JOY_RX", "JOY_RY", "JOY_RZ"])
    ];

    [Fact]
    public void TesterSet_RhinoOrionF15exBravoPedalsPanel_EachRecognised_RolesSensible()
    {
        List<SetupDevice> devices = [];
        foreach ((string vidPid, string name, int buttons, int hats, string[] axes) in PugDevices)
        {
            DeviceMatch match = Identify(vidPid, name, buttons, hats, axes);
            RefDevice? model = match.Model ?? match.BaseModel;
            devices.Add(new SetupDevice
            {
                Device = name + " {" + devices.Count + "}", VidPid = vidPid, Model = model?.Name ?? name, ModelId = model?.Id ?? string.Empty,
                Kind = model?.Kind ?? string.Empty, Hand = model?.Hand ?? "none", Generic = model == null, NeedsGrip = match.Model == null && match.BaseModel != null,
                Buttons = buttons, Hats = hats, Axes = axes.Length
            });
        }
        Assert.Equal("vpforce-rhino", devices[0].ModelId);
        Assert.True(devices[0].NeedsGrip);
        Assert.Equal("winwing-f18-takeoff-panel-2", devices[1].ModelId);
        Assert.Equal("panel", devices[1].Kind);
        Assert.Equal("winwing-strikeace-ex-throttle-grip-pair", devices[2].ModelId);
        Assert.Equal("winwing-orion-combat-rudder-pedals-metal", devices[3].ModelId);
        Assert.False(devices[3].Generic);
        Assert.Equal("honeycomb-bravo-throttle-quadrant", devices[4].ModelId);
        SetupRoles.Propose(devices);
        Assert.Equal(SetupRoles.MainStick, devices[0].Role);
        Assert.True(SetupRoles.IsPanel(devices[1].Role), devices[1].Role);
        Assert.Equal(SetupRoles.Throttle, devices[2].Role);
        Assert.Equal(SetupRoles.Pedals, devices[3].Role);
        Assert.Equal(SetupRoles.SecondThrottle, devices[4].Role);
        Assert.Equal("Second throttle / quadrant", SetupRoles.Title(SetupRoles.SecondThrottle));
        Assert.True(SetupRoles.Binds(SetupRoles.SecondThrottle));
        // The helicopter collective goes on the main throttle, not on the quadrant.
        Assert.Same(devices[2], SetupRoles.LeftHand(devices, SetupClasses.Rotary));
        Assert.Contains(SetupRoles.Rules(devices), r => r.StartsWith("Second throttle / quadrant:", StringComparison.Ordinal));
    }

    [Fact]
    public void WrongDevice_RemembersThePick_AndQueuesAReport()
    {
        string work = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "wrong-" + Guid.NewGuid().ToString("N"));
        string? previous = Environment.GetEnvironmentVariable("JOYPRO_DATA_DIR");
        Environment.SetEnvironmentVariable("JOYPRO_DATA_DIR", work);
        try
        {
            const string device = "Rudder Pedals {3c0d0000-0000-0000-0000-000000000011}";
            WrongDetectionViewModel question = new(device, "4098:bef1", "Rudder Pedals", 3, 0, 0, ["JOY_X", "JOY_Y", "JOY_Z"], "thrustmaster-tfrp",
                "Thrustmaster TFRP T.Flight Rudder Pedals", "test", Catalog);
            // The maker's devices first (USB vendor 4098 = WinWing).
            Assert.StartsWith("winwing-", question.Results.First().Id);
            question.Query = "orion pedals";
            question.Selected = question.Results.First(r => r.Id == "winwing-orion-metal-rudder-pedals");
            Assert.True(question.CanConfirm);
            Assert.True(question.Confirm());
            Assert.Equal("winwing-orion-metal-rudder-pedals", WrongDetection.PickOf(device, "4098:BEF1"));
            // The same product with a new GUID, by VID:PID + name too.
            Assert.Equal("winwing-orion-metal-rudder-pedals", WrongDetection.PickOf("Rudder Pedals {99999999-0000-0000-0000-000000000000}", "4098:BEF1"));
            string report = Assert.Single(WrongDetection.Pending());
            Assert.StartsWith(Path.Combine(work, "Reports", "pending"), report);
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(report));
            Assert.Equal("4098:BEF1", doc.RootElement.GetProperty("VidPid").GetString());
            Assert.Equal("Rudder Pedals", doc.RootElement.GetProperty("HidName").GetString());
            Assert.Equal(3, doc.RootElement.GetProperty("Axes").GetInt32());
            Assert.Equal("thrustmaster-tfrp", doc.RootElement.GetProperty("GuessedId").GetString());
            Assert.Equal("winwing-orion-metal-rudder-pedals", doc.RootElement.GetProperty("PickedId").GetString());
            Assert.False(WrongDetection.SubmitWrongDetection(report));
            // The Setup wizard passes the pick to the engine.
            Assert.Contains(DeviceReferenceService.AllChoices(), c => c.Value == "winwing-orion-metal-rudder-pedals");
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
}
