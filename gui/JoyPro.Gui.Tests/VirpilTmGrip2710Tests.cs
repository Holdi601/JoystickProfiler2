using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using JoyPro.DeviceReference;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using JoyPro.Gui.ViewModels;
using Xunit;

namespace JoyPro.Gui.Tests;

// (2.7.10, auto-report issue #14) "R-VPC Stick MT-50CM3" 3344:838E with 2 axes, 19 buttons and 1 hat (the Warthog's
// shape) next to a Virpil MongoosT-50CM3 throttle, a Thrustmaster TPR and Virpil panels: a Virpil MT-50CM3 base with
// the Thrustmaster F/A-18C Hornet grip on a TM grip adapter. The catalog had no Thrustmaster grip for a Virpil base, so
// the grip question offered only Virpil and Tianhang grips and the user had to search the whole catalog (a Thrustmaster
// grip on a VKB Gunfighter first, then the F/A-18C grip). The Thrustmaster add-on grips now fit the Virpil stick bases
// (like the MOZA AB9 and the RealSimulator FSSB): the question offers them first for this device, never a VKB adapter
// grip, and the user's pick stays after a restart.
[SupportedOSPlatform("windows")]
[Collection("ProcessEnvironment")]
public sealed class VirpilTmGrip2710Tests : IDisposable
{
    private const string Stick = "R-VPC Stick MT-50CM3 {9A100000-0000-0000-0000-000000001401}";
    private const string Throttle = "L-VPC MongoosT-50CM3 {9A100000-0000-0000-0000-000000001402}";
    private const string Pedals = "T-Pendular-Rudder {9A100000-0000-0000-0000-000000001403}";
    private const string Panel1 = "VPC Panel #1 {9A100000-0000-0000-0000-000000001404}";
    private const string Panel2 = "L-VPC Panel #2 {9A100000-0000-0000-0000-000000001405}";

    private readonly string temp = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "virpil-tm-" + Guid.NewGuid().ToString("N"));
    private readonly string? previousData = Environment.GetEnvironmentVariable("JOYPRO_DATA_DIR");

    public VirpilTmGrip2710Tests()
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

    private static HudDeviceInfo Info(string device, string vidPid, string[] axes, int buttons, int hats) => new()
    {
        Device = device,
        Name = DeviceProbe.RemoveGuid(device),
        VidPid = vidPid,
        Axes = [.. axes],
        Buttons = buttons,
        Hats = hats
    };

    private static readonly List<HudDeviceInfo> Connected =
    [
        Info(Stick, "3344:838E", ["JOY_X", "JOY_Y"], 19, 1),
        Info(Throttle, "3344:8194", ["JOY_X", "JOY_Y", "JOY_Z", "JOY_RX", "JOY_RY", "JOY_RZ"], 93, 0),
        Info(Pedals, "044F:B68F", ["JOY_X", "JOY_Y", "JOY_RZ"], 0, 0),
        Info(Panel1, "3344:0259", [], 48, 0),
        Info(Panel2, "3344:825A", ["JOY_X", "JOY_Y"], 40, 0)
    ];

    private static DeviceProbe StickProbe() => new() { VidPid = "3344:838E", ProductName = "R-VPC Stick MT-50CM3", InstanceName = Stick, Axes = ["JOY_X", "JOY_Y"], Buttons = 19, Hats = 1 };

    private static readonly string[] TmGrips = ["thrustmaster-fa18c-hornet-grip", "thrustmaster-f16c-viper-grip"];

    [Fact]
    public void VirpilBaseWithATmShapedGrip_AsksForTheGrip_TmGripsFirst_NeverAVkbAdapter()
    {
        DeviceCatalog catalog = DeviceReferenceService.Catalog;
        foreach (string virpilBase in new[] { "virpil-mongoost-50cm3-base", "virpil-mongoost-50cm2-base", "virpil-warbrd-base", "virpil-warbrd-d-base" })
            Assert.All(TmGrips, g => Assert.Contains(catalog.GripsOf(virpilBase), m => m.Id == g));
        Assert.Contains("3344:838E", catalog.Find("virpil-mongoost-50cm3-base")!.VidPids);

        // Alone (a new user, nothing else known) and with the report's other devices (a Thrustmaster TPR, Virpil throttle
        // and panels).
        DeviceProbe alone = StickProbe();
        DeviceProbe withOthers = StickProbe();
        withOthers.Related = MainWindowViewModel.RelatedModels(Connected, [], DeviceReferenceService.ChoiceOf, catalog);
        Assert.Contains(withOthers.Related, r => r.Id == "thrustmaster-tpr");
        foreach (DeviceProbe probe in new[] { alone, withOthers })
        {
            DeviceMatch match = DeviceIdentifier.Identify(catalog, probe);
            Assert.True(DeviceChoices.MayAskGrip(match));
            DeviceQuestion question = DeviceChoices.Question(match, probe, catalog)!;
            Assert.Equal("grip", question.Kind);
            Assert.Equal("virpil-mongoost-50cm3-base", question.Base?.Id);
            Assert.Contains(question.Candidates[0].Model.Id, TmGrips);
            RankedCandidate hornet = question.Candidates.Single(c => c.Model.Id == "thrustmaster-fa18c-hornet-grip");
            Assert.True(question.Candidates.IndexOf(hornet) <= 1, string.Join(" | ", question.Candidates.Select(c => c.Score + " " + c.Model.Id)));
            Assert.DoesNotContain("another USB id", hornet.Why, StringComparison.Ordinal);
            Assert.DoesNotContain(question.Candidates, c => c.Model.Id.StartsWith("vkb-", StringComparison.Ordinal) || c.Model.Vendor.Contains("VKB", StringComparison.OrdinalIgnoreCase));
        }

        // The Start page card shows the Virpil base and asks for its grip (never VKB's adapter).
        MainWindowViewModel.DeviceCardSet cards = MainWindowViewModel.BuildDeviceCards(Connected, [], DeviceReferenceService.ChoiceOf, catalog);
        DeviceCardItem card = cards.Cards.Single(c => c.Device == Stick);
        Assert.True(card.NeedsGrip);
        Assert.Equal("grip", card.QuestionKind);
        Assert.Equal("virpil-mongoost-50cm3-base", card.ModelId);
    }

    // A real Virpil grip on the same base (its own button count) is not pushed aside by the Thrustmaster grips.
    [Fact]
    public void VirpilGripOnTheSameBase_StillFirst()
    {
        DeviceCatalog catalog = DeviceReferenceService.Catalog;
        DeviceProbe alpha = new() { VidPid = "3344:4390", ProductName = "R-VPC Stick MT-50CM3", InstanceName = "R-VPC Stick MT-50CM3", Buttons = 32, Hats = 0, Axes = ["JOY_X", "JOY_Y", "JOY_Z", "JOY_RX", "JOY_RY"] };
        DeviceMatch match = DeviceIdentifier.Identify(catalog, alpha);
        DeviceQuestion? question = DeviceChoices.Question(match, alpha, catalog);
        string first = question?.Candidates.FirstOrDefault()?.Model.Id ?? match.Model?.Id ?? string.Empty;
        Assert.StartsWith("virpil-", first, StringComparison.Ordinal);
    }

    // The user's pick ("Wrong device?" on the card) is the card's model after a restart, with the Virpil base kept.
    [Fact]
    public void PickedHornetGrip_StaysAfterARestart()
    {
        DeviceCatalog catalog = DeviceReferenceService.Catalog;
        WrongDetection.Remember(Stick, "3344:838E", "thrustmaster-fa18c-hornet-grip");
        DeviceReferenceService.Reload();
        MainWindowViewModel.DeviceCardSet cards = MainWindowViewModel.BuildDeviceCards(Connected, [], DeviceReferenceService.ChoiceOf, DeviceReferenceService.Catalog);
        DeviceCardItem card = cards.Cards.Single(c => c.Device == Stick);
        Assert.Equal("thrustmaster-fa18c-hornet-grip", card.ModelId);
        Assert.False(card.NeedsGrip);
        Assert.Contains("virpil-mongoost-50cm3-base", catalog.Find("thrustmaster-fa18c-hornet-grip")!.FitsBases);
    }
}
