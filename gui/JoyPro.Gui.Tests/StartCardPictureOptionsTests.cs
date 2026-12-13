using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using JoyPro.DeviceReference;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using JoyPro.Gui.ViewModels;
using JoyPro.Gui.Views;
using Xunit;

namespace JoyPro.Gui.Tests;

// 2.7.11 (docs/device-reference.md, Device cards): the Start page's device cards fold the picture bar and "Wrong
// device?" away (used maybe once per device, they made the list long). "Picture and model" opens them for one card and
// closes them again; the open cards are remembered (list-preferences.json). The photo question, a running or failed
// download and the card's question chip ("Which grip?") stay visible on a folded card. Settings > Devices keeps the bar
// on every card. Fake engine and hidden render roots only; images in JOYPRO_GUI_PARITY_PREVIEW when set.
[SupportedOSPlatform("windows")]
public sealed class StartCardPictureOptionsTests : IDisposable
{
    private const string Throttle = "LEFT VPC Throttle MT-50 CM {42CEC570-0A3F-11f0-800B-444553540000}";
    private const string Vkb = "VKB-Sim Gunfighter Modern Combat Pro Twist {42CF1390-0A3F-11f0-8011-444553540000}";

    private readonly string temp = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "card-picture-options-" + Guid.NewGuid().ToString("N"));

    public StartCardPictureOptionsTests()
    {
        Directory.CreateDirectory(temp);
        DeviceReferenceService.CatalogFolderOverride = () => DeviceReferenceTests.ShippedCatalog;
        DeviceReferenceService.Reload();
    }

    public void Dispose()
    {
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

    private static MainWindowViewModel CreateVm(IEngineCliClient fake) =>
        new(fake, new AxisTuningFakeCapture(), loadPersistedUiSettings: false) { EnginePath = typeof(MainWindowViewModel).Assembly.Location };

    [Fact]
    public async Task Cards_AreFoldedByDefault_TheToggleOpensOneCard_AndItIsRememberedAfterARestart()
    {
        MainWindowViewModel vm = CreateVm(new DeviceCardsTests.RealPcFakeEngine { ProfileDevices = [Throttle] });
        await vm.LoadDeviceCardsCommand.ExecuteAsync(null);
        Assert.NotEmpty(vm.DashboardDevices);
        foreach (DeviceCardItem card in vm.DashboardDevices)
        {
            Assert.True(card.HasPictureOptions, card.Title + " has something to open");
            Assert.False(card.PictureOptionsOpen, card.Title + " starts folded");
            Assert.False(card.ShowsWrongDevice, card.Title + ": Wrong device? is folded away");
            Assert.False(card.ShowsPictureBar, card.Title + ": the picture bar is folded away");
        }

        DeviceCardItem throttle = vm.DashboardDevices.Single(c => c.Device == Throttle);
        // A model the catalog knows gets its bar (as LoadDeviceCardPicturesAsync builds it).
        throttle.PictureChoice ??= new DevicePictureItem(throttle.Device, throttle.Title, throttle.ModelId, []);
        List<string> changed = [];
        throttle.PropertyChanged += (_, e) => changed.Add(e.PropertyName ?? string.Empty);
        vm.ToggleDeviceCardPictureOptionsCommand.Execute(throttle);
        Assert.True(throttle.PictureOptionsOpen);
        Assert.True(throttle.ShowsWrongDevice);
        Assert.True(throttle.ShowsPictureBar);
        Assert.Contains(nameof(DeviceCardItem.ShowsPictureBar), changed);
        Assert.Contains(nameof(DeviceCardItem.ShowsWrongDevice), changed);
        // Only this card opened.
        Assert.All(vm.DashboardDevices.Where(c => c != throttle), c => Assert.False(c.ShowsWrongDevice));
        Assert.Equal([Throttle], vm.ListPrefs.DeviceCardPicturesOpen);

        // A restart: the preferences come from the file, the card is built open, the others folded.
        string file = Path.Combine(temp, "list-preferences.json");
        vm.ListPrefs.Save(file);
        MainWindowViewModel again = CreateVm(new DeviceCardsTests.RealPcFakeEngine { ProfileDevices = [Throttle] });
        again.ListPrefs = ListPreferences.Load(file);
        await again.LoadDeviceCardsCommand.ExecuteAsync(null);
        DeviceCardItem reopened = again.DashboardDevices.Single(c => c.Device == Throttle);
        Assert.True(reopened.PictureOptionsOpen, "the opened card is remembered");
        Assert.True(reopened.ShowsWrongDevice);
        Assert.All(again.DashboardDevices.Where(c => c.Device != Throttle), c => Assert.False(c.PictureOptionsOpen));

        // A second click folds it again and forgets it.
        again.ToggleDeviceCardPictureOptionsCommand.Execute(reopened);
        Assert.False(reopened.PictureOptionsOpen);
        Assert.False(reopened.ShowsWrongDevice);
        Assert.Empty(again.ListPrefs.DeviceCardPicturesOpen);
        // An old preferences file without the entry reads as "all folded".
        File.WriteAllText(file, "{\"BindPeekOpen\":true}");
        Assert.Empty(ListPreferences.Load(file).DeviceCardPicturesOpen);
    }

    [Fact]
    public void FoldedCard_StillShowsARunningOrFailedDownload_AndThePhotoQuestion()
    {
        DeviceCardItem card = new(Vkb, "VKB Gunfighter", string.Empty, "stick", 3, 128, 2, connected: true, inProfile: true) { ModelId = "vkb-gunfighter-mcg-pro" };
        Assert.True(card.HasPictureOptions);
        Assert.False(card.ShowsPictureBar);
        DevicePictureItem bar = new(card.Device, card.Title, card.ModelId, []);
        card.PictureChoice = bar;
        Assert.False(card.ShowsPictureBar, "folded: no bar");

        List<string> changed = [];
        card.PropertyChanged += (_, e) => changed.Add(e.PropertyName ?? string.Empty);
        bar.IsDownloading = true;
        Assert.True(card.ShowsPictureBar, "a running download is shown");
        Assert.Contains(nameof(DeviceCardItem.ShowsPictureBar), changed);
        bar.IsDownloading = false;
        Assert.False(card.ShowsPictureBar);
        bar.StatusIsError = true;
        bar.Status = "The download failed. JoyPro's drawing stays.";
        Assert.True(card.ShowsPictureBar, "an error is shown");
        bar.Status = string.Empty;
        Assert.False(card.ShowsPictureBar);
        // A finished download's "Done" message is no reason to open the card.
        bar.StatusIsError = false;
        bar.Status = "Done: the original picture is on this PC.";
        Assert.False(card.ShowsPictureBar);

        // The photo question is the card's own, not part of the folded options.
        card.AsksPhotoConsent = true;
        Assert.False(card.PictureOptionsOpen);
        Assert.True(card.AsksPhotoConsent);

        // A new bar (the cards' pictures were loaded again): the old one no longer reaches the card.
        DevicePictureItem next = new(card.Device, card.Title, card.ModelId, []);
        card.PictureChoice = next;
        bar.IsDownloading = true;
        Assert.False(card.ShowsPictureBar);
        next.IsDownloading = true;
        Assert.True(card.ShowsPictureBar);
    }

    // The Start page with four cards (offscreen): three folded (one asks the photo question, one asks for the grip), one
    // opened; then the photo question's card shows a running download while folded.
    [Fact]
    public void StartPage_RendersFoldedAndOpenCards()
    {
        AvaloniaRenderThread.Run(() =>
        {
            MainWindowViewModel vm = CreateVm(new AxisTuningFakeEngine());
            List<DeviceCardItem> cards =
            [
                Card("VKB-Sim Gunfighter {1}", "VKB Gunfighter Modern Combat Grip Pro", "vkb-gunfighter-mcg-pro", "stick", "Stick"),
                Card("LEFT VPC Throttle MT-50 CM {2}", "Virpil VPC MongoosT-50CM Throttle", "virpil-mongoost-50cm-throttle", "throttle", "Throttle"),
                Card("MFG Crosswind V2 {3}", "MFG Crosswind V2 Rudder Pedals", "mfg-crosswind-v2", "pedals", "Pedals"),
                Card("L-VPC Stick WarBRD {4}", "Virpil WarBRD Base", "virpil-warbrd-base", "stick", "Base", needsGrip: true)
            ];
            cards[2].AsksPhotoConsent = true;
            cards[2].PhotoConsentText = "JoyPro found the maker's photo of your MFG Crosswind V2. Download it and show it here?";
            foreach (DeviceCardItem card in cards)
            {
                vm.DeviceCards.Add(card);
                vm.DashboardDevices.Add(card);
            }
            vm.CurrentStage = UiStage.Start;
            using HiddenWindow main = HiddenWindow.Create(new MainWindow { DataContext = vm }, new Size(1280, 1000));
            vm.ToggleDeviceCardPictureOptionsCommand.Execute(cards[1]);
            main.Settle();
            List<Button> toggles = Visible<Button>(main).Where(b => b.Name == "DeviceCardPictureToggle").ToList();
            // The "Your devices" list at the top of the picture.
            ScrollViewer scroller = toggles[0].GetVisualAncestors().OfType<ScrollViewer>().First();
            scroller.Offset = new Vector(0, Math.Max(0, toggles[0].TranslatePoint(new Point(0, 0), (Visual)scroller.Content!)!.Value.Y - 160));
            main.Settle();
            main.Snap("start-cards-picture-options.png");

            Assert.Equal(4, toggles.Count);
            Assert.All(toggles, t => Assert.True(t.Bounds.Height < 26, "the toggle is small: " + t.Bounds));
            Assert.Single(Visible<Button>(main), b => Equals(b.Content, "Wrong device?"));
            Assert.Same(cards[1], Visible<Button>(main).Single(b => Equals(b.Content, "Wrong device?")).CommandParameter);
            Assert.Single(Visible<Views.Controls.DevicePictureBar>(main), b => b.DataContext == cards[1].PictureChoice);
            Assert.Single(Visible<Views.Controls.DevicePictureBar>(main), b => cards.Any(c => c.PictureChoice == b.DataContext));
            // The photo question and the grip question stay without a click.
            Assert.Single(Visible<Button>(main), b => Equals(b.Content, "Always for all my devices"));
            Assert.Contains(Visible<TextBlock>(main), t => t.Text == "Which grip?");

            // A download started before folding keeps its bar on the folded card.
            cards[2].PictureChoice!.IsDownloading = true;
            main.Settle();
            main.Snap("start-cards-picture-options-downloading.png");
            Assert.Single(Visible<Views.Controls.DevicePictureBar>(main), b => b.DataContext == cards[2].PictureChoice);
            Assert.Single(Visible<Button>(main), b => Equals(b.Content, "Wrong device?"));

            // The toggle's click folds the open card.
            Button open = toggles.Single(t => t.CommandParameter == cards[1]);
            open.Command!.Execute(open.CommandParameter);
            cards[2].PictureChoice!.IsDownloading = false;
            main.Settle();
            Assert.DoesNotContain(Visible<Button>(main), b => Equals(b.Content, "Wrong device?"));
            Assert.DoesNotContain(Visible<Views.Controls.DevicePictureBar>(main), b => cards.Any(c => c.PictureChoice == b.DataContext));
        });
    }

    private static DeviceCardItem Card(string device, string model, string modelId, string kind, string kindLabel, bool needsGrip = false)
    {
        DeviceCardItem card = new(device, device, model, kind, 3, 32, 1, connected: true, inProfile: true)
        {
            ModelName = model,
            ModelId = modelId,
            KindLabel = kindLabel,
            NeedsGrip = needsGrip
        };
        card.Schematic = DeviceClasses.Drawing(kind, string.Empty, null);
        card.PictureChoice = new DevicePictureItem(device, model, modelId, []);
        return card;
    }

    private static IEnumerable<T> Visible<T>(HiddenWindow main) where T : Control =>
        main.Page.GetVisualDescendants().OfType<T>().Where(c => c.IsEffectivelyVisible);
}
