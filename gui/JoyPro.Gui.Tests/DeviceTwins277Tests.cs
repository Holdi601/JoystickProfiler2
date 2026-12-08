using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Styling;
using JoyPro.DeviceReference;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using JoyPro.Gui.ViewModels;
using Xunit;

namespace JoyPro.Gui.Tests;

// (2.7.7, tester report: a MOZA AB9 with the MTP throttle and the MTLP panel on its RJ11 port, and SimHub's Controller
// Remapper; his support file and DCS binds, anonymised) Devices of one name - two "MOZA AB9 FFB Base", three "SimHub
// Controller Remapper Bridge" - each keep their own model and picture (DeviceTwins: per instance), also after a restart;
// a device of the AB9's name is told by its inputs or asked "Which MOZA device is this?" with its binds deciding the
// suggestion; a virtual device asks which real device it stands for, suggested from its binds in the games. Renders of
// the device list: set JOYPRO_TWINS_RENDER_OUT=<folder>.
[SupportedOSPlatform("windows")]
[Collection("ProcessEnvironment")]
public sealed class DeviceTwins277Tests : IDisposable
{
    private const string Ab9 = "MOZA AB9 FFB Base {3C0D0000-0000-0000-0000-000000008001}";
    private const string Ab9Mtp = "MOZA AB9 FFB Base {3C0D0000-0000-0000-0000-000000008002}";
    private const string Ab9Mtlp = "MOZA AB9 FFB Base {3C0D0000-0000-0000-0000-000000008003}";
    private const string Bridge1 = "SimHub Controller Remapper Bridge {3C0D0000-0000-0000-0000-000000008011}";
    private const string Bridge2 = "SimHub Controller Remapper Bridge {3C0D0000-0000-0000-0000-000000008012}";
    private const string Bridge3 = "SimHub Controller Remapper Bridge {3C0D0000-0000-0000-0000-000000008013}";
    private const string R9 = "MOZA R9 Base {3C0D0000-0000-0000-0000-000000008021}";
    private const string Crp = "MOZA CRP pedals {3C0D0000-0000-0000-0000-000000008022}";
    private const string Shifter = "Shifter {3C0D0000-0000-0000-0000-000000008023}";
    private const string Crosswind = "MFG Crosswind V2_3 {3C0D0000-0000-0000-0000-000000008004}";
    private const string Ka50 = "WINCTRL THROTTLE BASE3 + CGRIP-KA50 {3C0D0000-0000-0000-0000-000000008005}";
    private static readonly string[] AllAxes = ["JOY_X", "JOY_Y", "JOY_Z", "JOY_RX", "JOY_RY", "JOY_RZ", "JOY_SLIDER1", "JOY_SLIDER2"];

    // What the tester's DCS binds show on each instance (names as DCS lists them).
    private static readonly Dictionary<string, Dictionary<string, string>> Binds = new(StringComparer.OrdinalIgnoreCase)
    {
        [Ab9Mtp] = new(StringComparer.OrdinalIgnoreCase) { ["JOY_RY"] = "Thrust", ["JOY_Z"] = "Thrust" },
        [Ab9] = new(StringComparer.OrdinalIgnoreCase) { ["JOY_X"] = "Roll", ["JOY_Y"] = "Pitch", ["JOY_BTN1"] = "Gun Fire" },
        [Bridge1] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["JOY_BTN12"] = "Flaps Up", ["JOY_BTN13"] = "Flaps Down", ["JOY_BTN20"] = "Landing Gear Up", ["JOY_BTN21"] = "Landing Gear Down",
            ["JOY_BTN30"] = "Navigation Lights", ["JOY_BTN40"] = "PTT", ["JOY_BTN87"] = "Flaps Landing"
        },
        [Bridge2] = new(StringComparer.OrdinalIgnoreCase) { ["JOY_BTN1"] = "Gun Fire", ["JOY_BTN5"] = "Gun Sight Mode", ["JOY_BTN7"] = "Padlock" },
        [Bridge3] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["JOY_BTN3"] = "Spot Light On/Off", ["JOY_BTN8"] = "Autopilot Altitude Hold", ["JOY_BTN9"] = "Autopilot Heading Hold",
            ["JOY_BTN10"] = "Hover Mode", ["JOY_BTN11"] = "Free Turbine RPM Up"
        }
    };

    private readonly string temp = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "device-twins-" + Guid.NewGuid().ToString("N"));
    private readonly string? previousData = Environment.GetEnvironmentVariable("JOYPRO_DATA_DIR");

    public DeviceTwins277Tests()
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

    private static DeviceCatalog Catalog => DeviceReferenceService.Catalog;

    private static HudDeviceInfo Info(string device, string vidPid, int axes, int buttons, int hats) => new()
    {
        Device = device,
        Name = DeviceProbe.RemoveGuid(device),
        VidPid = vidPid,
        Axes = AllAxes.Take(axes).ToList(),
        Buttons = buttons,
        Hats = hats
    };

    private static DeviceProbe Probe(string device, string vidPid, IEnumerable<string> axes, int buttons, int hats) =>
        new() { VidPid = vidPid, ProductName = DeviceProbe.RemoveGuid(device), InstanceName = device, Axes = axes.ToList(), Buttons = buttons, Hats = hats };

    [Fact]
    public void TwoAndThreeDevicesOfOneName_KeepTheirOwnModelAndPicture_AcrossARestart()
    {
        DeviceTwins.Note([Ab9, Ab9Mtp, Bridge1, Bridge2, Bridge3, R9]);
        Assert.True(DeviceTwins.IsTwin(Ab9Mtp));
        Assert.True(DeviceTwins.IsTwin(Bridge3));
        Assert.False(DeviceTwins.IsTwin(R9));

        // The model: each instance its own answer (Model... / Which one is it? / Wrong device?).
        DeviceReferenceService.SetChoice(Ab9, "moza-ab9");
        WrongDetection.Remember(Ab9Mtp, "346E:1000", "moza-mtp");
        DeviceReferenceService.SetChoice(Bridge1, "moza-mtp");
        DeviceReferenceService.SetChoice(Bridge2, "moza-ab9");
        // (the third bridge not answered yet)

        // The picture: per instance for devices of one name, the model's choice stays the default of the others.
        DevicePictureChoice.Set("moza-mtp", DevicePictureChoice.Photo, Ab9Mtp);
        DevicePictureChoice.Set("moza-mtp", DevicePictureChoice.Drawing, Bridge1);
        string png = Path.Combine(temp, "mine.png");
        File.WriteAllBytes(png, TinyPng());
        string own = DeviceReferenceService.SetUserPhoto("moza-ab9", png, Ab9);
        DevicePictureChoice.Set("moza-ab9", DevicePictureChoice.Own, Ab9);

        void Check()
        {
            Assert.Equal("moza-ab9", DeviceReferenceService.ChoiceOf(Ab9));
            Assert.Equal("moza-mtp", DeviceReferenceService.ChoiceOf(Ab9Mtp));
            Assert.Equal("moza-mtp", WrongDetection.PickOf(Ab9Mtp, "346E:1000"));
            Assert.Equal("moza-mtp", DeviceReferenceService.ChoiceOf(Bridge1));
            Assert.Equal("moza-ab9", DeviceReferenceService.ChoiceOf(Bridge2));
            // A twin without an answer never takes over its sibling's (neither by name nor by USB id + name).
            Assert.Null(DeviceReferenceService.ChoiceOf(Bridge3));
            Assert.Null(WrongDetection.PickOf(Ab9Mtlp, "346E:1000"));
            Assert.Equal(DevicePictureChoice.Photo, DevicePictureChoice.ModeOf("moza-mtp", Ab9Mtp));
            Assert.Equal(DevicePictureChoice.Drawing, DevicePictureChoice.ModeOf("moza-mtp", Bridge1));
            Assert.Equal(DevicePictureChoice.Own, DevicePictureChoice.ModeOf("moza-ab9", Ab9));
            Assert.Equal(string.Empty, DevicePictureChoice.ModeOf("moza-ab9", Bridge2));
            Assert.Equal(own, DeviceReferenceService.UserPhoto("moza-ab9", Ab9));
            Assert.Null(DeviceReferenceService.UserPhoto("moza-ab9", Bridge2));
            Assert.Null(DeviceReferenceService.UserPhoto("moza-ab9"));
            Assert.Equal("MOZA R9 Base", DisplayText.ShortDeviceTagged(R9));
        }
        Check();
        // A restart: nothing connected yet (the device list is read later), the names of devices seen twice are kept.
        DeviceTwins.Reset();
        Check();

        // A single device keeps the per-name answer (Windows gave it a new GUID).
        const string single = "VKB-Sim Gunfighter Modern Combat Pro Twist {3C0D0000-0000-0000-0000-00000000A001}";
        DeviceReferenceService.SetChoice(single, "vkb-gunfighter-mcg-pro");
        Assert.Equal("vkb-gunfighter-mcg-pro", DeviceReferenceService.ChoiceOf("VKB-Sim Gunfighter Modern Combat Pro Twist {3C0D0000-0000-0000-0000-00000000A002}"));
        DevicePictureChoice.Set("vkb-gunfighter-mcg-pro", DevicePictureChoice.Drawing, single);
        Assert.Equal(DevicePictureChoice.Drawing, DevicePictureChoice.ModeOf("vkb-gunfighter-mcg-pro"));
        // Forgetting a twin's answer keeps its siblings'.
        DeviceReferenceService.ClearChoice(Bridge1);
        Assert.Null(DeviceReferenceService.ChoiceOf(Bridge1));
        Assert.Equal("moza-ab9", DeviceReferenceService.ChoiceOf(Bridge2));
    }

    // (2.7.8, tester screenshot: "MOZA AB9 FFB Base · 0000" on both cards, "· 0000" on all three SimHub bridges) Real
    // DirectInput instance GUIDs differ in their first group and all end in ...444553540000: the lists show where they differ.
    [Fact]
    public void RealInstanceGuids_ShowDifferentTags_AndKeepTheirOwnPictures()
    {
        const string first = "MOZA AB9 FFB Base {534F0E90-8D0C-11f1-8001-444553540000}";
        const string second = "MOZA AB9 FFB Base {072C2740-0D8D-11f1-8021-444553540000}";
        const string other = "MOZA R9 Base {11AA2740-0D8D-11f1-8021-444553540000}";
        DeviceTwins.Note([first, second, other]);
        Assert.Equal("MOZA AB9 FFB Base · 534F", DisplayText.ShortDeviceTagged(first));
        Assert.Equal("MOZA AB9 FFB Base · 072C", DisplayText.ShortDeviceTagged(second));
        Assert.Equal("MOZA R9 Base", DisplayText.ShortDeviceTagged(other));
        Assert.NotEqual(DeviceTwins.Tag(first), DeviceTwins.Tag(second));
        // Made-up GUIDs that differ only at the end are told apart there.
        DeviceTwins.Note([Ab9, Ab9Mtp]);
        Assert.NotEqual(DisplayText.ShortDeviceTagged(Ab9), DisplayText.ShortDeviceTagged(Ab9Mtp));
        Assert.EndsWith(" · 8002", DisplayText.ShortDeviceTagged(Ab9Mtp));

        // Each one's own photo is its own (up to 2.7.7 both had the same file name).
        DeviceTwins.Note([first, second]);
        string png = Path.Combine(Path.GetTempPath(), "jp-twin-" + Guid.NewGuid().ToString("N") + ".png");
        File.WriteAllBytes(png, TinyPng());
        string mine = DeviceReferenceService.SetUserPhoto("moza-ab9", png, first);
        Assert.Equal(mine, DeviceReferenceService.UserPhoto("moza-ab9", first));
        Assert.NotEqual(mine, DeviceReferenceService.UserPhoto("moza-ab9", second));
    }

    [Fact]
    public void Ab9Twin_OffersTheCombinedMtpMtlp_AndAnMtpStaysToldByItsInputs()
    {
        DeviceCatalog catalog = Catalog;
        DeviceProbe twin = Probe(Ab9Mtp, "346E:1000", AllAxes, 128, 1);
        twin.Twins = 1;
        DeviceQuestion? asked = DeviceChoices.Question(DeviceIdentifier.Identify(catalog, twin), twin, catalog);
        Assert.NotNull(asked);
        Assert.Contains(asked!.Candidates, c => c.Model.Id == "moza-mtp-mtlp");
        RefDevice combo = catalog.Find("moza-mtp-mtlp")!;
        Assert.Equal(["moza-mtp", "moza-mtlp"], combo.Combines);
        Assert.Contains(combo.Controls, c => c.Control.StartsWith("throttle.", StringComparison.Ordinal) && c.Input.Length > 0);
        Assert.Contains(combo.Controls, c => c.Control.StartsWith("panel.", StringComparison.Ordinal));
        // The combined entry never turns a plain MTP (told by its inputs) into a question.
        DeviceMatch mtp = DeviceIdentifier.Identify(catalog, Probe(Ab9Mtp, "346E:1000", ["JOY_Z", "JOY_RY", "JOY_RX"], 72, 0));
        Assert.Equal("moza-mtp", mtp.Model?.Id);
    }

    [Fact]
    public void Ab9MtpMtlp_OnOneName_ToldByInputsOrAsked_TheBindsSuggest()
    {
        DeviceCatalog catalog = Catalog;
        // The AB9 itself (8 axes, 128 buttons, 1 hat): the base, its grip asked for.
        DeviceMatch baseMatch = DeviceIdentifier.Identify(catalog, Probe(Ab9, "346E:1000", AllAxes, 128, 1));
        Assert.Equal("moza-ab9", baseMatch.BaseModel?.Id);
        // An add-on on its RJ11 port with other inputs: told by them.
        DeviceMatch mtp = DeviceIdentifier.Identify(catalog, Probe(Ab9Mtp, "346E:1000", ["JOY_Z", "JOY_RY", "JOY_RX"], 72, 0));
        Assert.Equal("moza-mtp", mtp.Model?.Id);
        Assert.Equal("addon", mtp.Method);
        Assert.Null(DeviceChoices.Question(mtp, Probe(Ab9Mtp, "346E:1000", ["JOY_Z", "JOY_RY", "JOY_RX"], 72, 0), catalog));
        DeviceMatch mtlp = DeviceIdentifier.Identify(catalog, Probe(Ab9Mtlp, "346E:1000", [], 32, 0));
        Assert.Equal("moza-mtlp", mtlp.Model?.Id);

        // Two of the AB9's name with the AB9's inputs: "Which MOZA device is this?", the MTP first where a lever is bound
        // to thrust, the AB9 itself offered too.
        DeviceProbe twin = Probe(Ab9Mtp, "346E:1000", AllAxes, 128, 1);
        twin.Twins = 1;
        twin.Binds = Binds[Ab9Mtp];
        DeviceQuestion? asked = DeviceChoices.Question(DeviceIdentifier.Identify(catalog, twin), twin, catalog);
        Assert.NotNull(asked);
        Assert.Equal("Which MOZA device is this?", asked!.Title);
        Assert.Equal("moza-mtp", asked.Candidates[0].Model.Id);
        Assert.Contains(asked.Candidates, c => c.Model.Id == "moza-ab9");
        Assert.Contains(asked.Candidates, c => c.Model.Id == "moza-mtlp");

        // The cards: never two stick bases; each asks; the answer is the instance's own and survives a restart.
        List<HudDeviceInfo> connected = [Info(Ab9, "346E:1000", 8, 128, 1), Info(Ab9Mtp, "346E:1000", 8, 128, 1), Info(Ab9Mtlp, "346E:1000", 0, 32, 0)];
        DeviceTwins.Note(connected.Select(c => c.Device));
        MainWindowViewModel.DeviceCardSet cards = MainWindowViewModel.BuildDeviceCards(connected, [], DeviceReferenceService.ChoiceOf, catalog, d => Binds.TryGetValue(d, out Dictionary<string, string>? b) ? b : []);
        DeviceCardItem first = cards.Cards.Single(c => c.Device == Ab9);
        DeviceCardItem second = cards.Cards.Single(c => c.Device == Ab9Mtp);
        DeviceCardItem third = cards.Cards.Single(c => c.Device == Ab9Mtlp);
        Assert.Equal("twin", second.QuestionKind);
        Assert.Equal("moza-mtp", second.ModelId);
        Assert.Equal("moza-mtlp", third.ModelId);
        Assert.Equal("moza-ab9", first.ModelId);
        Assert.Contains("· 8002", second.DeviceName, StringComparison.Ordinal);

        DeviceReferenceService.SetChoice(Ab9Mtp, "moza-mtp");
        DeviceReferenceService.SetChoice(Ab9, "moza-ab9");
        DeviceTwins.Reset();
        cards = MainWindowViewModel.BuildDeviceCards(connected, [], DeviceReferenceService.ChoiceOf, catalog);
        Assert.Equal("moza-mtp", cards.Cards.Single(c => c.Device == Ab9Mtp).ModelId);
        Assert.False(cards.Cards.Single(c => c.Device == Ab9Mtp).NeedsGrip);
        // The AB9 named as the base: its grip is asked next.
        DeviceCardItem ab9 = cards.Cards.Single(c => c.Device == Ab9);
        Assert.Equal("moza-ab9", ab9.ModelId);
        Assert.True(ab9.NeedsGrip);
        Assert.Equal("grip", ab9.QuestionKind);
    }

    [Fact]
    public void ThreeSimHubBridges_EachAsksWhichRealDevice_SuggestedByItsBinds_KeptPerBridge()
    {
        DeviceCatalog catalog = Catalog;
        List<HudDeviceInfo> connected =
        [
            Info(R9, "346E:0002", 8, 128, 1), Info(Crp, "346E:0001", 3, 0, 0), Info(Shifter, "0079:0006", 2, 12, 0),
            Info(Bridge1, "8888:9778", 8, 128, 4), Info(Bridge2, "8888:9778", 8, 128, 4), Info(Bridge3, "8888:9778", 8, 128, 4)
        ];
        List<string> profile = [Ab9, Ab9Mtp, Crosswind, Ka50];
        DeviceTwins.Note(connected.Select(c => c.Device));
        Func<string, Dictionary<string, string>> binds = d => Binds.TryGetValue(d, out Dictionary<string, string>? b) ? b : [];

        // The catalog: the bridge is a virtual device; the wheel base, car pedals and the shifter are no flight devices.
        Assert.True(DeviceIdentifier.Identify(catalog, Probe(Bridge1, "8888:9778", AllAxes, 128, 4)).Model?.Virtual);
        Assert.Equal("wheel", DeviceClasses.Of(catalog.Find("moza-r9")));
        Assert.Equal("moza-crp-pedals", DeviceIdentifier.Identify(catalog, Probe(Crp, "346E:0001", ["JOY_X"], 0, 0)).Model?.Id);
        Assert.Equal("wheel", DeviceClasses.Guess(Probe(Shifter, "0079:0006", ["JOY_X", "JOY_Y"], 12, 0)));
        // His other devices are known: the Crosswind by its name in DCS, the KA-50 collective grip by its part of the name.
        Assert.StartsWith("mfg-crosswind-v", DeviceIdentifier.Identify(catalog, new DeviceProbe { InstanceName = Crosswind }).Model?.Id ?? string.Empty);
        Assert.Equal("winwing-ka50-collective-grip", DeviceIdentifier.Identify(catalog, new DeviceProbe { InstanceName = Ka50 }).Model?.Id);

        MainWindowViewModel.DeviceCardSet cards = MainWindowViewModel.BuildDeviceCards(connected, profile, DeviceReferenceService.ChoiceOf, catalog, binds);
        foreach (string bridge in new[] { Bridge1, Bridge2, Bridge3 })
        {
            DeviceCardItem card = cards.Cards.Single(c => c.Device == bridge);
            Assert.True(card.IsVirtual);
            Assert.True(card.NeedsGrip);
            Assert.Equal("virtual", card.QuestionKind);
        }
        Assert.DoesNotContain(cards.Cards, c => c.Device == R9 && c.Kind is "stick" or "base");

        // The suggestion of each bridge from its binds: throttle functions -> the MTP, guns / sight / padlock -> the AB9,
        // hover / holds / turbine RPM / spot light -> the KA-50 collective.
        List<RefDevice> related = MainWindowViewModel.RelatedModels(connected, profile, DeviceReferenceService.ChoiceOf, catalog);
        string Suggested(string bridge)
        {
            DeviceProbe probe = Probe(bridge, "8888:9778", AllAxes, 128, 4);
            probe.Related = related;
            probe.Binds = binds(bridge);
            DeviceQuestion question = DeviceChoices.Question(DeviceIdentifier.Identify(catalog, probe), probe, catalog)!;
            Assert.Equal("Which real device does this stand for?", question.Title);
            return question.Candidates[0].Model.Id;
        }
        Assert.Equal("moza-mtp", Suggested(Bridge1));
        Assert.Equal("moza-ab9", Suggested(Bridge2));
        Assert.Equal("winwing-ka50-collective-grip", Suggested(Bridge3));

        // The user confirms: each bridge shows its real device (its model and picture), also after a restart.
        DeviceReferenceService.SetChoice(Bridge1, "moza-mtp");
        DeviceReferenceService.SetChoice(Bridge2, "moza-ab9");
        DeviceReferenceService.SetChoice(Bridge3, "winwing-ka50-collective-grip");
        DeviceTwins.Reset();
        cards = MainWindowViewModel.BuildDeviceCards(connected, profile, DeviceReferenceService.ChoiceOf, catalog, binds);
        Assert.Equal("moza-mtp", cards.Cards.Single(c => c.Device == Bridge1).ModelId);
        Assert.Equal("moza-ab9", cards.Cards.Single(c => c.Device == Bridge2).ModelId);
        Assert.Equal("winwing-ka50-collective-grip", cards.Cards.Single(c => c.Device == Bridge3).ModelId);
        Assert.Equal(3, cards.Pictures.Where(p => p.Card.Device.StartsWith("SimHub", StringComparison.Ordinal)).Select(p => p.Plan.ModelId).Distinct().Count());
        Assert.NotEqual(cards.Cards.Single(c => c.Device == Bridge1).DeviceName, cards.Cards.Single(c => c.Device == Bridge2).DeviceName);
    }

    // The device list (Start page, Settings > Devices) with the tester's devices, light and dark: distinct pictures and
    // names for the bridges and both AB9 devices.
    [Fact]
    public void Render_DeviceListOfOneNameDevices()
    {
        string? outDir = Environment.GetEnvironmentVariable("JOYPRO_TWINS_RENDER_OUT");
        if (string.IsNullOrWhiteSpace(outDir))
            return;
        Directory.CreateDirectory(outDir);
        DeviceReferenceService.SetChoice(Bridge1, "moza-mtp");
        DeviceReferenceService.SetChoice(Bridge2, "moza-ab9");
        DeviceReferenceService.SetChoice(Ab9Mtp, "moza-mtp");
        AvaloniaRenderThread.Run(() =>
        {
            TwinsFakeEngine fake = new();
            MainWindowViewModel vm = new(fake, new AxisTuningFakeCapture(), loadPersistedUiSettings: false) { EnginePath = typeof(MainWindowViewModel).Assembly.Location };
            AvaloniaRenderThread.Wait(vm.RefreshDevicesCommand.ExecuteAsync(null));
            AvaloniaRenderThread.Wait(vm.LoadDeviceCardsCommand.ExecuteAsync(null));
            AvaloniaRenderThread.Wait(vm.DevicePictureRefreshTask);
            try
            {
                Assert.Equal(5, vm.DeviceCards.Count(c => c.Device.StartsWith("SimHub", StringComparison.Ordinal) || c.Device.StartsWith("MOZA AB9", StringComparison.Ordinal)));
                foreach ((string theme, ThemeVariant variant) in new[] { ("dark", ThemeVariant.Dark), ("light", ThemeVariant.Light) })
                {
                    Application.Current!.RequestedThemeVariant = variant;
                    vm.EngineOutputExpanded = false;
                    vm.CurrentStage = UiStage.Start;
                    AvaloniaRenderThread.Pump();
                    UiDesignRenderTests.RenderWindow(vm, 1280, 1500, Path.Combine(outDir, "twins-start-" + theme + ".png"));
                    vm.CurrentStage = UiStage.Settings;
                    foreach (SettingsSectionItem section in vm.SettingsSections)
                        section.IsExpanded = section.Id == "devices";
                    AvaloniaRenderThread.Pump();
                    UiDesignRenderTests.RenderWindow(vm, 1280, 2400, Path.Combine(outDir, "twins-settings-devices-" + theme + ".png"));
                }
            }
            finally
            {
                vm.StopGameConfigWatcher();
                Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
            }
        });
    }

    private static byte[] TinyPng() => Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    // engine devices list / hud devices with the tester's devices: both sessions at once (the AB9 pair and the bridges).
    private sealed class TwinsFakeEngine : IEngineCliClient
    {
        private static readonly (string Device, string VidPid, int Axes, int Buttons, int Hats)[] Connected =
        [
            (Ab9, "346E:1000", 8, 128, 1), (Ab9Mtp, "346E:1000", 8, 128, 1), (R9, "346E:0002", 8, 128, 1), (Crp, "346E:0001", 3, 0, 0),
            (Shifter, "0079:0006", 2, 12, 0), (Bridge1, "8888:9778", 8, 128, 4), (Bridge2, "8888:9778", 8, 128, 4), (Bridge3, "8888:9778", 8, 128, 4)
        ];

        public Task<EngineCommandResult> RunAsync(string engineExePath, IReadOnlyList<string> arguments, CancellationToken cancellationToken = default) =>
            Task.FromResult(new EngineCommandResult
            {
                ExitCode = 0,
                Duration = TimeSpan.FromMilliseconds(1),
                StandardOutput = Output(arguments),
                StandardError = string.Empty,
                Arguments = arguments.ToArray()
            });

        private static string Output(IReadOnlyList<string> args)
        {
            if (NoviceGuiTests.Seq(args, "devices", "list"))
                return string.Join(Environment.NewLine, new[] { "Connected:" }.Concat(Connected.Select(c => "  - " + c.Device)).Concat(["Profile:", "  - " + Crosswind, "  - " + Ka50]));
            if (NoviceGuiTests.Seq(args, "hud", "devices"))
            {
                return "{\"Devices\":[" + string.Join(",", Connected.Select(c =>
                    "{\"Device\":\"" + c.Device + "\",\"Name\":\"" + DeviceProbe.RemoveGuid(c.Device) + "\",\"VidPid\":\"" + c.VidPid + "\",\"Model\":\"\",\"ModelId\":\"\",\"Kind\":\"other\",\"Hand\":\"\",\"Generic\":false,\"Image\":\"\",\"Buttons\":" +
                    c.Buttons + ",\"Hats\":" + c.Hats + ",\"Axes\":[" + string.Join(",", AllAxes.Take(c.Axes).Select(a => "{\"Input\":\"" + a + "\",\"Control\":\"\",\"Label\":\"\"}")) +
                    "],\"Labels\":{},\"GripChoices\":[],\"Layout\":null}")) + "],\"Warnings\":[]}";
            }
            return "ok";
        }
    }
}
