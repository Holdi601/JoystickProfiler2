using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using JoyPro.DeviceReference;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using JoyPro.Gui.ViewModels;
using Xunit;

namespace JoyPro.Gui.Tests;

// (auto-report issue #17, 2.7.9 setup wizard "Wrong device?") A VPforce Rhino FFB Joystick (FFFF:2055, 7 axes, 64
// buttons, 4 hats) next to a VKBsim Gunfighter MCG Ultimate (231D:0125) and a WinCtrl Orion throttle with both F-15EX
// handles was shown as "VKB Gladiator / Gunfighter Grip on Rhino (VKB adapter, Rev. B/C)"; the user said it is the
// plain "VPforce Rhino FFB Base". JoyPro's own identification never picks that grip (the Rhino asks for its grip, the
// VKB device ranks nothing): the model came from the answer kept for the device. With the VKB adapter the grip's buttons
// report through the VKB Black Box as a USB device of its own (catalog "ownDevice"), so the Rhino's device is the plain
// base: that answer now makes it the base everywhere (Start page card, Layout page; the engine's roster likewise,
// engine smoke devicereports277.ps1), with nothing more to ask. The other Rhino grips stay grips.
[SupportedOSPlatform("windows")]
[Collection("ProcessEnvironment")]
public sealed class RhinoIssue17Tests : IDisposable
{
    private const string Rhino = "Rhino FFB Joystick {3C0D0000-0000-0000-0000-000000017001}";
    private const string Gunfighter = "VKBsim Gunfighter MCG Ultimate {3C0D0000-0000-0000-0000-000000017002}";
    private const string Orion = "WINCTRL Orion Throttle Base II + F15EX HANDLE L + F15EX HANDLE R {3C0D0000-0000-0000-0000-000000017003}";
    private const string Adapter = "vpforce-rhino-vkb-adapter";
    private static readonly string[] AllAxes = ["JOY_X", "JOY_Y", "JOY_Z", "JOY_RX", "JOY_RY", "JOY_RZ", "JOY_SLIDER1", "JOY_SLIDER2"];

    private readonly string temp = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "rhino17-" + Guid.NewGuid().ToString("N"));
    private readonly string? previousData = Environment.GetEnvironmentVariable("JOYPRO_DATA_DIR");

    public RhinoIssue17Tests()
    {
        Directory.CreateDirectory(temp);
        Environment.SetEnvironmentVariable("JOYPRO_DATA_DIR", Path.Combine(temp, "data"));
        DeviceReferenceService.CatalogFolderOverride = () => DeviceReferenceTests.ShippedCatalog;
        DeviceReferenceService.Reload();
        DeviceTwins.Reset();
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("JOYPRO_DATA_DIR", previousData);
        DeviceReferenceService.CatalogFolderOverride = () => null;
        DeviceReferenceService.Reload();
        DeviceTwins.Reset();
        try
        {
            Directory.Delete(temp, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private static HudDeviceInfo Info(string device, string name, string vidPid, int axes, int buttons, int hats) => new()
    {
        Device = device,
        Name = name,
        VidPid = vidPid,
        Axes = AllAxes.Take(axes).ToList(),
        Buttons = buttons,
        Hats = hats
    };

    // The three devices of the report (names and USB ids exactly, inputs of the Rhino as reported; GUIDs replaced).
    private static readonly List<HudDeviceInfo> Connected =
    [
        Info(Rhino, "VPforce Rhino FFB Joystick", "FFFF:2055", 7, 64, 4),
        Info(Gunfighter, "VKBsim Gunfighter MCG Ultimate", "231D:0125", 6, 128, 1),
        Info(Orion, "WINCTRL Orion Throttle Base II + F15EX HANDLE L + F15EX HANDLE R", "4098:BD64", 8, 128, 4)
    ];

    private static DeviceProbe RhinoProbe() => new()
    {
        VidPid = "FFFF:2055", ProductName = "VPforce Rhino FFB Joystick", InstanceName = Rhino,
        Axes = ["JOY_X", "JOY_Y", "JOY_Z", "JOY_RX", "JOY_RY", "JOY_RZ", "JOY_SLIDER1"], Buttons = 64, Hats = 4
    };

    [Fact]
    public void ReportedSet_NoAnswer_TheRhinoIsThePlainBaseAskingForItsGrip_TheVkbDeviceGuessesNothing()
    {
        DeviceCatalog catalog = DeviceReferenceService.Catalog;
        DeviceTwins.Note(Connected.Select(c => c.Device));

        DeviceMatch match = DeviceIdentifier.Identify(catalog, RhinoProbe());
        Assert.Null(match.Model);
        Assert.Equal("vpforce-rhino", match.BaseModel?.Id);
        Assert.Equal("choice", match.Method);

        // The other devices (a VKB stick, WinWing grips) rank no grip of the Rhino: the same order as without them.
        DeviceProbe alone = RhinoProbe();
        DeviceProbe withOthers = RhinoProbe();
        withOthers.Related = MainWindowViewModel.RelatedModels(Connected, [], DeviceReferenceService.ChoiceOf, catalog);
        Assert.Contains(withOthers.Related, r => r.Id == "vkb-gunfighter-mcg-ultimate");
        DeviceQuestion before = DeviceChoices.Question(DeviceIdentifier.Identify(catalog, alone), alone, catalog)!;
        DeviceQuestion question = DeviceChoices.Question(DeviceIdentifier.Identify(catalog, withOthers), withOthers, catalog)!;
        Assert.Equal("grip", question.Kind);
        Assert.Equal("vpforce-rhino", question.Base?.Id);
        Assert.Equal(before.Candidates.Select(c => c.Model.Id + " " + c.Score), question.Candidates.Select(c => c.Model.Id + " " + c.Score));
        Assert.DoesNotContain(question.Candidates, c => c.Why.Contains("same maker", StringComparison.Ordinal));
        Assert.NotEqual(Adapter, question.Candidates[0].Model.Id);

        // The Start page card: the Rhino base, its grip asked; the VKB device is its own grip.
        MainWindowViewModel.DeviceCardSet cards = MainWindowViewModel.BuildDeviceCards(Connected, [], DeviceReferenceService.ChoiceOf, catalog);
        DeviceCardItem rhino = cards.Cards.Single(c => c.Device == Rhino);
        Assert.Equal("vpforce-rhino", rhino.ModelId);
        Assert.True(rhino.NeedsGrip);
        Assert.Equal("vkb-gunfighter-mcg-ultimate", cards.Cards.Single(c => c.Device == Gunfighter).ModelId);
    }

    [Fact]
    public void Catalog_OnlyTheVkbAdapterReportsAsItsOwnDevice_TheOtherRhinoGripsStayGrips()
    {
        DeviceCatalog catalog = DeviceReferenceService.Catalog;
        RefDevice adapter = catalog.Find(Adapter)!;
        Assert.True(adapter.OwnDevice);
        Assert.Equal("vpforce-rhino", catalog.DeviceModelOf(adapter).Id);
        List<RefDevice> grips = catalog.GripsOf("vpforce-rhino");
        Assert.True(grips.Count > 10);
        foreach (RefDevice grip in grips.Where(g => g.Id != Adapter))
        {
            Assert.False(grip.OwnDevice, grip.Id);
            Assert.Same(grip, catalog.DeviceModelOf(grip));
        }
        RefDevice plainBase = catalog.Find("vpforce-rhino")!;
        Assert.Same(plainBase, catalog.DeviceModelOf(plainBase));
    }

    // The answer of the report's device (the VKB grip on the Rhino's VKB adapter): the Rhino's device is the plain base,
    // nothing more to ask; another Rhino grip picked is still that grip.
    [Fact]
    public void ReportedSet_VkbAdapterAnswer_CardShowsThePlainBase_OtherGripStillTheGrip()
    {
        DeviceCatalog catalog = DeviceReferenceService.Catalog;
        DeviceTwins.Note(Connected.Select(c => c.Device));
        DeviceReferenceService.SetGrip(Rhino, Adapter);
        MainWindowViewModel.DeviceCardSet cards = MainWindowViewModel.BuildDeviceCards(Connected, [], DeviceReferenceService.ChoiceOf, catalog);
        DeviceCardItem rhino = cards.Cards.Single(c => c.Device == Rhino);
        Assert.Equal("vpforce-rhino", rhino.ModelId);
        Assert.Equal("VPforce Rhino FFB Base", rhino.ModelName);
        Assert.False(rhino.NeedsGrip);
        Assert.DoesNotContain(MainWindowViewModel.RelatedModels(Connected, [], DeviceReferenceService.ChoiceOf, catalog), r => r.Id == Adapter);

        DeviceReferenceService.SetGrip(Rhino, "vpforce-rhino-tm-warthog-grip");
        DeviceCardItem warthog = MainWindowViewModel.BuildDeviceCards(Connected, [], DeviceReferenceService.ChoiceOf, catalog).Cards.Single(c => c.Device == Rhino);
        Assert.Equal("vpforce-rhino-tm-warthog-grip", warthog.ModelId);
        Assert.False(warthog.NeedsGrip);
    }

    // The Layout page: the plain base shown, the VKB adapter picked in its grip list, no question; picking it in the list
    // shows the base too, picking another grip shows that grip.
    [Fact]
    public void LayoutPage_VkbAdapterAnswer_ShowsThePlainBase_WithThePickKept()
    {
        AvaloniaRenderThread.Run(() =>
        {
            DeviceReferenceViewModel vm = new() { VendorPhotosEnabled = false };
            AvaloniaRenderThread.Wait(vm.ShowDeviceAsync(RhinoProbe(), Rhino, Adapter, pickedGrip: true));
            Assert.Equal("vpforce-rhino", vm.Model?.Id);
            Assert.False(vm.HasQuestion);
            Assert.Equal(Adapter, vm.SelectedGrip?.Id);
            Assert.Contains(vm.GripChoices, g => g.Id == "vpforce-rhino-tm-warthog-grip");

            List<RefDevice> chosen = [];
            vm.GripChosen += (_, grip) => chosen.Add(grip);
            vm.SelectedGrip = vm.GripChoices.Single(g => g.Id == "vpforce-rhino-tm-warthog-grip");
            AvaloniaRenderThread.Wait(Task.Delay(200));
            Assert.Equal("vpforce-rhino-tm-warthog-grip", vm.Model?.Id);
            vm.SelectedGrip = vm.GripChoices.Single(g => g.Id == Adapter);
            AvaloniaRenderThread.Wait(Task.Delay(200));
            Assert.Equal("vpforce-rhino", vm.Model?.Id);
            Assert.Equal(Adapter, vm.SelectedGrip?.Id);
            Assert.Equal(["vpforce-rhino-tm-warthog-grip", Adapter], chosen.Select(g => g.Id));
        });
    }
}
