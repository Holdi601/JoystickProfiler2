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
using SkiaSharp;
using Xunit;

namespace JoyPro.Gui.Tests;

// The picture bar wherever JoyPro shows a device (DevicePictureBar, Services/DevicePictures, DevicePictureChoice;
// docs/device-reference.md "Your choice of picture"): the choice per model survives a restart and lives in the data
// folder, never in the profile; "Download the original picture" only ever asks for photos of exactly this model and
// respects Settings > Privacy "Never"; "Use my own picture..." checks the file, copies it into the data folder and
// shows it; the Layout page follows the model's choice. Nothing is downloaded (fake downloaders).
[SupportedOSPlatform("windows")]
[Collection("ProcessEnvironment")]
public sealed class DevicePictureBarTests : IDisposable
{
    private readonly string temp = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "picture-bar-" + Guid.NewGuid().ToString("N"));
    private readonly string? previousData = Environment.GetEnvironmentVariable("JOYPRO_DATA_DIR");

    public DevicePictureBarTests()
    {
        Directory.CreateDirectory(temp);
        Environment.SetEnvironmentVariable("JOYPRO_DATA_DIR", Path.Combine(temp, "data"));
        DeviceReferenceService.CatalogFolderOverride = () => DeviceReferenceTests.ShippedCatalog;
        DeviceReferenceService.Reload();
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("JOYPRO_DATA_DIR", previousData);
        DeviceReferenceService.CatalogFolderOverride = () => null;
        DeviceReferenceService.Reload();
        try
        {
            Directory.Delete(temp, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public void Choice_KeptPerModelInTheDataFolder_SurvivesARestart_AndIsHeardEverywhere()
    {
        List<string> heard = [];
        object owner = new();
        DevicePictureChoice.Listen(owner, heard.Add);
        DevicePictureChoice.Set("vkb-gunfighter-mcg-pro", DevicePictureChoice.Own);
        DevicePictureChoice.Set("thrustmaster-warthog-stick", DevicePictureChoice.Drawing);
        DevicePictureChoice.Set("thrustmaster-warthog-stick", "nonsense");
        // The same answer again is no change.
        DevicePictureChoice.Set("thrustmaster-warthog-stick", DevicePictureChoice.Drawing);
        Assert.Equal(["vkb-gunfighter-mcg-pro", "thrustmaster-warthog-stick"], heard.ToArray());
        GC.KeepAlive(owner);

        // Read from the file each time: the same after a restart, per model, case does not matter.
        Assert.Equal(DevicePictureChoice.Own, DevicePictureChoice.ModeOf("VKB-Gunfighter-MCG-Pro"));
        Assert.Equal(DevicePictureChoice.Drawing, DevicePictureChoice.ModeOf("thrustmaster-warthog-stick"));
        Assert.Equal(string.Empty, DevicePictureChoice.ModeOf("some-other-model"));
        string file = DevicePictureChoice.File();
        Assert.StartsWith(Path.Combine(temp, "data"), file, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"vkb-gunfighter-mcg-pro\": \"own\"", File.ReadAllText(file), StringComparison.Ordinal);
        // The kinds of the Layout page's picture strip.
        Assert.Equal(DevicePictureChoice.Own, DevicePictureChoice.ModeOfKind("user"));
        Assert.Equal(DevicePictureChoice.Photo, DevicePictureChoice.ModeOfKind("vendor"));
        Assert.Equal(DevicePictureChoice.Drawing, DevicePictureChoice.ModeOfKind("lineart"));
    }

    // A photo recorded for another model (a look-alike), the button map sheet and a catalog entry of another id are never
    // offered; the downloader is asked for the model's own photo address only; Settings > Privacy "Never" downloads
    // nothing and says so.
    [Fact]
    public async Task Download_OnlyTheExactModelsOwnPhotos_AndPrivacyNeverIsRespected()
    {
        RefDevice model = new()
        {
            Id = "vkb-mcg", Name = "VKB MCG", OfficialHosts = ["vkb-sim.pro"],
            Photos =
            [
                new DevicePhoto { Model = "vkb-mcg", Url = "https://www.vkb-sim.pro/mcg.png", View = "main" },
                new DevicePhoto { Model = "vkb-scg", Url = "https://www.vkb-sim.pro/look-alike-scg.png", View = "front" },
                new DevicePhoto { Model = "vkb-mcg", Url = "https://www.vkb-sim.pro/mcg-sheet.png", View = "sheet" }
            ]
        };
        Assert.Equal(["https://www.vkb-sim.pro/mcg.png"], DevicePictures.ExactPhotos(model, "vkb-mcg").Select(p => p.Url).ToArray());
        // Asked for a grip, the catalog answered with its base: no photo at all.
        Assert.Empty(DevicePictures.ExactPhotos(model, "vkb-mcg-pro"));
        DevicePictureItem grip = DevicePictures.Create("VKB {1}", "Stick", "vkb-mcg-pro", _ => model);
        Assert.True(grip.HasNoPhoto);
        Assert.False(grip.CanDownload);
        Assert.Contains("own picture", grip.StateText, StringComparison.Ordinal);

        List<string> asked = [];
        Func<string, IProgress<double>?, Task<DeviceImageCache.DownloadResult>> offline = (url, progress) =>
        {
            asked.Add(url);
            return Task.FromResult(new DeviceImageCache.DownloadResult(null, "offline"));
        };
        DevicePictureItem stick = DevicePictures.Create("VKB {2}", "Stick", "vkb-mcg", _ => model, () => offline);
        Assert.True(stick.CanDownload, stick.StateText);
        await stick.DownloadCommand!.ExecuteAsync(null);
        Assert.Equal(["https://www.vkb-sim.pro/mcg.png"], asked.ToArray());
        Assert.False(stick.HasPicture);
        Assert.True(stick.StatusIsError);
        Assert.True(stick.ShowsDrawing);
        Assert.Equal(string.Empty, DevicePictureChoice.ModeOf("vkb-mcg"));

        // Settings > Privacy "Never": no button, nothing asked, said in plain words.
        DevicePhotoConsent.Mode = DevicePhotoConsent.Never;
        asked.Clear();
        DevicePictureItem never = DevicePictures.Create("VKB {3}", "Stick", "vkb-mcg", _ => model, () => offline);
        Assert.False(never.CanDownload);
        Assert.Contains("Settings > Privacy", never.StateText, StringComparison.Ordinal);
        await DevicePictures.DownloadAsync(never, offline);
        Assert.Empty(asked);
        Assert.Contains("Settings > Privacy", never.Status, StringComparison.Ordinal);
    }

    // (2.7.8) A generic stick comes without a name of its own: "Done: your own picture of your  is on this PC" had a hole.
    [Fact]
    public void OwnPicture_Status_NamesTheDevice_EvenWithoutAModelName()
    {
        AvaloniaRenderThread.Run(() =>
        {
            DevicePictureItem item = DevicePictures.Create("Generic Stick {00000000-0000-0000-0000-0000000000AA}", string.Empty, "generic-stick-own", _ => null);
            string source = WritePicture(Path.Combine(temp, "source", "generic.png"), SKEncodedImageFormat.Png);
            Assert.True(DevicePictures.UseOwnPicture(item, source), item.Status);
            Assert.Contains("Generic Stick", item.Status, StringComparison.Ordinal);
            Assert.DoesNotContain("your  is", item.Status, StringComparison.Ordinal);
        });
    }

    // "Use my own picture...": a text file and a broken picture are refused; a PNG is copied into the data folder for the
    // model (the original may go), shown, remembered after a restart and replaced by a WebP; the switch back to the
    // drawing is kept too, the own picture stays one click away.
    [Fact]
    public void OwnPicture_CopiedIntoTheDataFolder_PerModel_SurvivesARestart()
    {
        AvaloniaRenderThread.Run(() =>
        {
            const string modelId = "thrustmaster-warthog-stick";
            DevicePictureItem item = DevicePictures.Create("Joystick - HOTAS Warthog {1}", "Warthog stick", modelId, _ => null);
            Assert.False(item.HasOwnPicture);
            string text = Path.Combine(temp, "notes.txt");
            File.WriteAllText(text, "not a picture");
            Assert.False(DevicePictures.UseOwnPicture(item, text));
            Assert.True(item.StatusIsError);
            string broken = Path.Combine(temp, "broken.png");
            File.WriteAllText(broken, "not a png either");
            Assert.False(DevicePictures.UseOwnPicture(item, broken));
            Assert.Null(DeviceReferenceService.UserPhoto(modelId));

            string source = WritePicture(Path.Combine(temp, "source", "my stick.png"), SKEncodedImageFormat.Png);
            Assert.True(DevicePictures.UseOwnPicture(item, source), item.Status);
            Assert.True(item.ShowsOwn);
            Assert.True(item.HasShownPicture);
            string stored = item.OwnFile;
            Assert.StartsWith(Path.Combine(temp, "data", "DeviceReference", "Photos"), stored, StringComparison.OrdinalIgnoreCase);
            File.Delete(source);
            Assert.True(File.Exists(stored));
            Assert.Equal(DevicePictureChoice.Own, DevicePictureChoice.ModeOf(modelId));

            // A restart: the same picture, shown at once.
            DevicePictureItem again = DevicePictures.Create("Joystick - HOTAS Warthog {2}", "Warthog stick", modelId, _ => null);
            Assert.True(again.ShowsOwn);
            Assert.Equal(stored, again.OwnFile);
            // Picking the stored file itself keeps it (a copy onto itself would delete it).
            Assert.True(DevicePictures.UseOwnPicture(again, stored));
            Assert.True(File.Exists(stored));

            // A WebP replaces it.
            string webp = WritePicture(Path.Combine(temp, "source", "better.webp"), SKEncodedImageFormat.Webp);
            Assert.True(DevicePictures.UseOwnPicture(again, webp), again.Status);
            Assert.EndsWith(".webp", again.OwnFile, StringComparison.OrdinalIgnoreCase);
            Assert.False(File.Exists(stored));

            // Back to JoyPro's drawing: kept, and the own picture is still offered.
            again.ShowsDrawing = true;
            Assert.Equal(DevicePictureChoice.Drawing, DevicePictureChoice.ModeOf(modelId));
            DevicePictureItem third = DevicePictures.Create("Joystick - HOTAS Warthog {3}", "Warthog stick", modelId, _ => null);
            Assert.True(third.ShowsDrawing);
            Assert.True(third.HasOwnPicture);
            Assert.True(third.HasChoice);
            Assert.Null(third.ShownPicture);
        });
    }

    // (2.7.7 tester report) A device JoyPro has no model for (a panel not in the catalog, a base before its grip is picked):
    // "Use my own picture..." in the setup wizard said "not a picture JoyPro can read" for every PNG. It takes the picture
    // (a cut-out PNG with transparency, as GIMP exports it), keeps it after a restart, and the Layout page's generic model
    // of that device finds it, also when its HID name differs from the Windows name.
    [Fact]
    public void OwnPicture_OfADeviceWithoutAModel_IsTaken_AndTheLayoutPageFindsIt()
    {
        AvaloniaRenderThread.Run(() =>
        {
            const string device = "F-16C SSC {F7864510-7D7A-11f1-8037-444553540000}";
            DevicePictureItem item = DevicePictures.Create(device, "F-16C SSC", string.Empty, _ => null);
            string cutOut = Path.Combine(temp, "gimp", "grip.png");
            Directory.CreateDirectory(Path.GetDirectoryName(cutOut)!);
            using (SKBitmap bitmap = new(new SKImageInfo(300, 400, SKColorType.Rgba8888, SKAlphaType.Unpremul)))
            {
                using (SKCanvas canvas = new(bitmap))
                {
                    canvas.Clear(SKColors.Transparent);
                    using SKPaint paint = new() { Color = new SKColor(60, 60, 60) };
                    canvas.DrawOval(new SKRect(90, 40, 210, 380), paint);
                }
                using SKImage image = SKImage.FromBitmap(bitmap);
                using SKData data = image.Encode(SKEncodedImageFormat.Png, 100);
                File.WriteAllBytes(cutOut, data.ToArray());
            }
            Assert.True(DevicePictures.UseOwnPicture(item, cutOut), item.Status);
            Assert.False(item.StatusIsError);
            Assert.True(item.ShowsOwn);

            DevicePictureItem again = DevicePictures.Create(device, "F-16C SSC", string.Empty, _ => null);
            Assert.True(again.ShowsOwn);
            // The Layout page's generic model is named after the HID product ("RS Keyboard"): it still finds the picture.
            Assert.Equal(item.OwnFile, DeviceReferenceService.UserPhoto("generic-rs-keyboard", device));
        });
    }

    // Tester video 2.7.8: a device JoyPro does not know, set up as its kind ("Joystick / grip"), with the user's own
    // photo on the Layout page (kept under its generic model): the Start page's card shows that photo, not the outline.
    [Fact]
    public void Card_OfADeviceSetUpAsItsKind_ShowsTheOwnPhotoFromTheLayoutPage()
    {
        AvaloniaRenderThread.Run(() =>
        {
            const string device = "HOTAS Stick {0000000A-0000-0000-0000-444553540000}";
            HudDeviceInfo info = new()
            {
                Device = device,
                Name = DeviceProbe.RemoveGuid(device),
                VidPid = "1234:ABCD",
                Axes = ["JOY_X", "JOY_Y"],
                Buttons = 19,
                Hats = 4
            };
            DeviceReferenceService.SetChoice(device, DeviceReferenceService.ClassChoicePrefix + "stick");
            string genericId = DeviceGeneric.Model(new DeviceProbe { ProductName = info.Name, InstanceName = device, VidPid = info.VidPid }, "stick").Id;
            DeviceReferenceService.SetUserPhoto(genericId, WritePicture(Path.Combine(temp, "warthog.png"), SKEncodedImageFormat.Png), device);

            MainWindowViewModel.DeviceCardSet set = MainWindowViewModel.BuildDeviceCards([info], [device], DeviceReferenceService.ChoiceOf, DeviceReferenceService.Catalog);
            (DeviceCardItem card, DevicePicturePlan plan) = Assert.Single(set.Pictures);
            Assert.Equal(genericId, plan.ModelId);
            MainWindowViewModel vm = new(new NoviceGuiTests.NoviceFakeEngine(), new AxisTuningFakeCapture(), loadPersistedUiSettings: false)
            {
                EnginePath = typeof(MainWindowViewModel).Assembly.Location
            };
            AvaloniaRenderThread.Wait(vm.LoadDeviceCardPicturesAsync([.. set.Pictures]));
            Assert.Equal("Your photo", card.PictureSource);
            Assert.NotNull(card.Picture);
        });
    }

    // The Layout page shows what the model's choice says (also when it was made in another place), and the bar's pick
    // there switches the canvas: the own picture, then JoyPro's drawing.
    [Fact]
    public void LayoutPage_FollowsTheModelsChoice()
    {
        AvaloniaRenderThread.Run(() =>
        {
            const string modelId = "thrustmaster-warthog-stick";
            DevicePictureItem bar = DevicePictures.Create("Joystick - HOTAS Warthog {1}", "Warthog stick", modelId, _ => null);
            Assert.True(DevicePictures.UseOwnPicture(bar, WritePicture(Path.Combine(temp, "mine.png"), SKEncodedImageFormat.Png)));
            DeviceReferenceViewModel vm = new() { VendorPhotosEnabled = false };
            AvaloniaRenderThread.Wait(Done(vm.ShowModelAsync(modelId)));
            Assert.Equal("user", vm.PictureKind);

            // The drawing picked in another place (the setup wizard, a device card).
            bar.ShowsDrawing = true;
            DeviceReferenceViewModel again = new() { VendorPhotosEnabled = false };
            AvaloniaRenderThread.Wait(Done(again.ShowModelAsync(modelId)));
            Assert.NotEqual("user", again.PictureKind);
            Assert.Equal(DevicePictureChoice.Drawing, DevicePictureChoice.ModeOfKind(again.PictureKind));

            // The bar's pick on the Layout page: the own picture again, kept for the model.
            Assert.True(AvaloniaRenderThread.Wait(again.ApplyPictureModeAsync(DevicePictureChoice.Own)));
            Assert.Equal("user", again.PictureKind);
            Assert.Equal(DevicePictureChoice.Own, DevicePictureChoice.ModeOf(modelId));
            Assert.True(AvaloniaRenderThread.Wait(again.ApplyPictureModeAsync(DevicePictureChoice.Drawing)));
            Assert.NotEqual("user", again.PictureKind);
            Assert.Equal(DevicePictureChoice.Drawing, DevicePictureChoice.ModeOf(modelId));
            // No photo of the maker without the yes: nothing to show, nothing changes.
            Assert.False(AvaloniaRenderThread.Wait(again.ApplyPictureModeAsync(DevicePictureChoice.Photo)));
            Assert.Equal(DevicePictureChoice.Drawing, DevicePictureChoice.ModeOf(modelId));
        });
    }

    // The device cards and the "Where is what?" window show the model's choice too: a card shows the own picture as its
    // picture (and offers the bar), the layout window gives each device of a catalog model its bar and shows the photo
    // instead of the sheet.
    [Fact]
    public void CardsAndTheLayoutWindow_ShowTheModelsChoice()
    {
        AvaloniaRenderThread.Run(() =>
        {
            const string modelId = "thrustmaster-warthog-stick";
            const string stick = "Joystick - HOTAS Warthog {00000000-0000-0000-0000-0000000000a1}";
            MainWindowViewModel vm = new(new NoviceGuiTests.NoviceFakeEngine(), new AxisTuningFakeCapture(), loadPersistedUiSettings: false)
            {
                EnginePath = typeof(MainWindowViewModel).Assembly.Location
            };
            DeviceCardItem card = new(stick, "Joystick - HOTAS Warthog", modelId, "stick", 2, 19, 4, connected: true, inProfile: true)
            {
                ModelName = "Thrustmaster HOTAS Warthog Joystick",
                ModelId = modelId
            };
            List<(DeviceCardItem, DevicePicturePlan)> plans = [(card, new DevicePicturePlan { ModelId = modelId })];
            AvaloniaRenderThread.Wait(vm.LoadDeviceCardPicturesAsync(plans));
            DevicePictureItem bar = Assert.IsType<DevicePictureItem>(card.PictureChoice);
            Assert.True(bar.ShowsDrawing);

            // The own picture picked on the card's bar: the card shows it at once.
            Assert.True(DevicePictures.UseOwnPicture(bar, WritePicture(Path.Combine(temp, "card.png"), SKEncodedImageFormat.Png)));
            AvaloniaRenderThread.Wait(vm.DevicePictureRefreshTask);
            Assert.Same(card.PictureChoice!.OwnPicture, card.Picture);
            Assert.Equal("Your photo", card.PictureSource);

            // The layout window: the bar for the device, the photo instead of the sheet.
            string sheetFile = Path.Combine(temp, "01-stick.sheet.json");
            File.WriteAllText(sheetFile, new CalloutSheet { Width = 900, Height = 600 }.ToJson());
            SetupWizardViewModel.EngineRunner run = (args, includeProfile, mutatesProfile, label, quiet) => Task.FromResult<EngineCommandResult?>(new EngineCommandResult
            {
                ExitCode = 0,
                StandardOutput = args.Contains("--live-data")
                    ? "{\"Devices\":[{\"Device\":\"" + stick + "\",\"Name\":\"Warthog stick\",\"Role\":\"main-stick\",\"Model\":\"" + modelId + "\",\"Picture\":\"\",\"Sheet\":\"" +
                      sheetFile.Replace("\\", "\\\\") + "\",\"Texts\":{}}]}"
                    : "{\"Games\":[{\"Game\":\"DCS\",\"Aircraft\":[\"F-16C_50\"]}]}",
                Arguments = args.ToArray()
            });
            LayoutWindowViewModel window = new(run, null, id => id, new LayoutWindowSettings { Game = "DCS", Aircraft = "F-16C_50" }, () => { }, false, post: a => a(),
                workFolder: Path.Combine(temp, "layout-window"));
            AvaloniaRenderThread.Wait(window.LoadAsync());
            for (int i = 0; i < 100 && window.IsWorking; i++)
                AvaloniaRenderThread.Pump();
            LayoutWindowDevice device = Assert.Single(window.Devices);
            Assert.True(device.HasPictureChoice);
            Assert.True(device.ShowsPhoto);
            Assert.False(device.ShowsSheet);
            device.PictureChoice!.ShowsDrawing = true;
            Assert.True(device.ShowsSheet);
            vm.StopGameConfigWatcher();
        });
    }

    private static string WritePicture(string file, SKEncodedImageFormat format)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        using SKBitmap bitmap = new(320, 240);
        using (SKCanvas canvas = new(bitmap))
        {
            canvas.Clear(SKColors.White);
            using SKPaint paint = new() { Color = new SKColor(40, 50, 70) };
            canvas.DrawRect(new SKRect(80, 30, 240, 210), paint);
        }
        using SKImage image = SKImage.FromBitmap(bitmap);
        using SKData data = image.Encode(format, 90);
        File.WriteAllBytes(file, data.ToArray());
        return file;
    }

    private static async Task<bool> Done(Task task)
    {
        await task;
        return true;
    }
}
