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

// (2.7.8, auto-report issue #9) A MOZA AB9 does not say which grip is on it; JoyPro guessed the Tianhang F-16 grip, the
// user had a WinWing ViperAce EX on it and only WinWing devices (panels, the Orion throttle) besides an MFG Crosswind. A
// grip made by the maker of the user's other devices now ranks first (and says why) on the Start page cards and the
// Layout page; the hand and the USB id still win over it.
[SupportedOSPlatform("windows")]
[Collection("ProcessEnvironment")]
public sealed class DeviceGripMaker278Tests : IDisposable
{
    private const string Ab9 = "MOZA AB9 FFB Base {3C0D0000-0000-0000-0000-000000009001}";
    private const string Takeoff = "WINCTRL F18 TAKEOFF PANEL {3C0D0000-0000-0000-0000-000000009002}";
    private const string CombatReady = "WINCTRL F18 COMBAT READY PANEL {3C0D0000-0000-0000-0000-000000009003}";
    private const string Orion = "WINCTRL Orion Throttle Base II + F15EX HANDLE L + F15EX HANDLE R {3C0D0000-0000-0000-0000-000000009004}";
    private const string Crosswind = "MFG Crosswind V2 {3C0D0000-0000-0000-0000-000000009005}";
    private static readonly string[] AllAxes = ["JOY_X", "JOY_Y", "JOY_Z", "JOY_RX", "JOY_RY", "JOY_RZ", "JOY_SLIDER1", "JOY_SLIDER2"];

    private readonly string temp = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "grip-maker-" + Guid.NewGuid().ToString("N"));
    private readonly string? previousData = Environment.GetEnvironmentVariable("JOYPRO_DATA_DIR");

    public DeviceGripMaker278Tests()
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

    private static HudDeviceInfo Info(string device, string vidPid, int axes, int buttons, int hats) => new()
    {
        Device = device,
        Name = DeviceProbe.RemoveGuid(device),
        VidPid = vidPid,
        Axes = AllAxes.Take(axes).ToList(),
        Buttons = buttons,
        Hats = hats
    };

    private static DeviceProbe Ab9Probe() => new() { VidPid = "346E:1000", ProductName = "MOZA AB9 FFB Base", InstanceName = Ab9, Axes = AllAxes.ToList(), Buttons = 128, Hats = 1 };

    private static readonly List<HudDeviceInfo> Connected =
    [
        Info(Takeoff, "4098:BE04", 0, 64, 0), Info(CombatReady, "4098:BE05", 0, 64, 0), Info(Crosswind, "16D0:0A38", 3, 0, 0),
        Info(Orion, "4098:BD64", 8, 128, 4), Info(Ab9, "346E:1000", 8, 128, 1)
    ];

    [Fact]
    public void Ab9WithWinWingDevices_AsksForTheGrip_WinWingGripFirst_SaysWhy()
    {
        DeviceCatalog catalog = DeviceReferenceService.Catalog;
        DeviceTwins.Note(Connected.Select(c => c.Device));
        List<string> fitsAb9 = catalog.GripsOf("moza-ab9").Select(g => g.Id).ToList();
        Assert.Contains("winwing-viperace-ex-joystick-grip", fitsAb9);

        // Before: no other devices known, the guess is no WinWing grip (the report's Tianhang F-16 grip).
        DeviceProbe alone = Ab9Probe();
        DeviceQuestion before = DeviceChoices.Question(DeviceIdentifier.Identify(catalog, alone), alone, catalog)!;
        Assert.Equal("grip", before.Kind);
        Assert.DoesNotContain(before.Candidates, c => c.Why.Contains("same maker", StringComparison.Ordinal));
        // (the base reports 128 buttons whatever grip is on it: the button count picks none; MOZA's own right-hand grips first)
        Assert.StartsWith("moza-", before.Candidates[0].Model.Id, StringComparison.Ordinal);
        Assert.NotEqual("left", before.Candidates[0].Model.Hand);

        // The Start page card asks for the grip and passes the user's other devices.
        MainWindowViewModel.DeviceCardSet cards = MainWindowViewModel.BuildDeviceCards(Connected, [], DeviceReferenceService.ChoiceOf, catalog);
        DeviceCardItem card = cards.Cards.Single(c => c.Device == Ab9);
        Assert.True(card.NeedsGrip);
        Assert.Equal("grip", card.QuestionKind);

        DeviceProbe probe = Ab9Probe();
        probe.Related = MainWindowViewModel.RelatedModels(Connected, [], DeviceReferenceService.ChoiceOf, catalog);
        Assert.Contains(probe.Related, r => r.Id == "winwing-f18-takeoff-panel");
        Assert.True(DeviceChoices.MayAskGrip(DeviceIdentifier.Identify(catalog, probe)));
        DeviceQuestion question = DeviceChoices.Question(DeviceIdentifier.Identify(catalog, probe), probe, catalog)!;
        Assert.Equal("grip", question.Kind);
        RankedCandidate first = question.Candidates[0];
        Assert.StartsWith("winwing-", first.Model.Id, StringComparison.Ordinal);
        Assert.Contains(first.Model.Id, fitsAb9);
        Assert.Contains("same maker as your WinCtrl", first.Why, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("another USB id", first.Why, StringComparison.Ordinal);
        int viperAceEx = question.Candidates.FindIndex(c => c.Model.Id == "winwing-viperace-ex-joystick-grip");
        int tianhang = question.Candidates.FindIndex(c => c.Model.Id == "tianhang-f16-grip");
        Assert.True(viperAceEx >= 0 && viperAceEx < tianhang);
        // MOZA's own grips get no boost from the AB9 and the add-ons JoyPro lists with it.
        Assert.DoesNotContain(question.Candidates.Where(c => c.Model.Id.StartsWith("moza-", StringComparison.Ordinal)), c => c.Why.Contains("same maker", StringComparison.Ordinal));
    }

    // The hand in the device's name still wins: a left-hand base never gets a right-hand grip first for its maker.
    [Fact]
    public void HandInTheName_WinsOverTheMaker()
    {
        DeviceCatalog catalog = DeviceReferenceService.Catalog;
        DeviceProbe warbrd = new() { VidPid = "3344:80CB", ProductName = "L-VPC Stick WarBRD", InstanceName = "L-VPC Stick WarBRD", Buttons = 31, Hats = 0, Axes = ["JOY_X", "JOY_Y", "JOY_Z", "JOY_RX", "JOY_RY", "JOY_SLIDER1"] };
        warbrd.Related = [catalog.Find("winwing-f18-takeoff-panel")!, catalog.Find("virpil-alpha-prime-r")!];
        DeviceQuestion question = DeviceChoices.Question(DeviceIdentifier.Identify(catalog, warbrd), warbrd, catalog)!;
        Assert.Equal("grip", question.Kind);
        Assert.Equal("virpil-alpha-l-v2", question.Candidates[0].Model.Id);
        Assert.DoesNotContain(question.Candidates.Where(c => c.Model.Hand == "right"), c => c.Why.Contains("same maker", StringComparison.Ordinal));
    }

    // The Layout page (and the setup wizard's picture) asks the same: the WinWing grip first, with the reason.
    [Fact]
    public void LayoutPage_Ab9WithWinWingDevices_WinWingGripFirst()
    {
        AvaloniaRenderThread.Run(() =>
        {
            DeviceCatalog catalog = DeviceReferenceService.Catalog;
            DeviceReferenceViewModel vm = new() { VendorPhotosEnabled = false };
            DeviceProbe probe = Ab9Probe();
            probe.Related = MainWindowViewModel.RelatedModels(Connected, [], DeviceReferenceService.ChoiceOf, catalog);
            Task shown = vm.ShowDeviceAsync(probe, Ab9);
            AvaloniaRenderThread.Wait(shown);
            Assert.True(vm.HasQuestion);
            Assert.Equal("grip", vm.Question!.Kind);
            Assert.StartsWith("winwing-", vm.QuestionCandidates[0].Model.Id, StringComparison.Ordinal);
            Assert.True(vm.QuestionCandidates[0].IsBest);
            Assert.Contains("same maker as your WinCtrl", vm.QuestionCandidates[0].Why, StringComparison.OrdinalIgnoreCase);
        });
    }
}
