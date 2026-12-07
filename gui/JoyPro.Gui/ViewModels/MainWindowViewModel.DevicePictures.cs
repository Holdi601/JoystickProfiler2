using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;

namespace JoyPro.Gui.ViewModels;

// The picture bars of the main window (DevicePictureBar, docs/device-reference.md "Your choice of picture"): the Layout
// page and Bind on the picture (the shown device), the device cards (Start page, Settings > Devices) and the HUD
// designer (the selected device widget). Each offers "Download the original picture" (exactly this model), "Use my own
// picture..." and the switch back to JoyPro's drawing; the choice is the model's (DevicePictureChoice) and every place
// follows it: the Layout canvas shows that kind of picture, a card shows it as its picture, the HUD shows the own or the
// original picture (JoyPro's drawing: no photo, the HUD's button grid).
public sealed partial class MainWindowViewModel
{
    // The downloader of the picture bars; replaceable for tests.
    internal Func<string, IProgress<double>?, Task<DeviceImageCache.DownloadResult>> DownloadDevicePicture { get; set; } = DeviceImageCache.DownloadToCacheAsync;

    // The HUD's devices with their picture sources (the last engine hud devices answer).
    private List<(HudDevice Device, string Image, string LayoutPicture, List<(string, double, double)> Markers)> lastHudPictures = [];

    // The Layout page's (and Bind on the picture's) bar for the shown device.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLayoutDevicePicture))]
    private DevicePictureItem? layoutDevicePicture;

    public bool HasLayoutDevicePicture => LayoutDevicePicture != null;

    // The HUD designer's bar for the selected device widget.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasHudDevicePicture))]
    private DevicePictureItem? hudDevicePicture;

    public bool HasHudDevicePicture => HudDevicePicture != null;

    // Tests: the last card / Layout / HUD refresh a choice started.
    internal Task DevicePictureRefreshTask { get; private set; } = Task.CompletedTask;

    private void InitializeDevicePictures() => DevicePictureChoice.Listen(this, OnDevicePictureChoiceChanged);

    // A model's choice changed (in any bar, the Layout page's strip, the setup wizard): the places that show it follow.
    private void OnDevicePictureChoiceChanged(string modelId)
    {
        if (LayoutDevicePicture is { } layout && string.Equals(layout.ModelId, modelId, StringComparison.OrdinalIgnoreCase) && deviceReference != null &&
            DevicePictureChoice.ModeOfKind(deviceReference.PictureKind) != DevicePictureChoice.ModeOf(modelId, layout.Device))
        {
            DevicePictures.Refresh(layout);
            _ = ApplyLayoutPictureModeAsync(layout, DevicePictureChoice.ModeOf(modelId, layout.Device));
        }
        if (HudDevicePicture is { } hud && string.Equals(hud.ModelId, modelId, StringComparison.OrdinalIgnoreCase))
            DevicePictures.Refresh(hud, 600);
        Task cards = LoadDeviceCardPicturesAsync(lastCardPictures);
        List<(HudDevice Device, string Image, string LayoutPicture, List<(string, double, double)> Markers)> hudDevices =
            lastHudPictures.Where(d => string.Equals(d.Device.ModelId, modelId, StringComparison.OrdinalIgnoreCase)).ToList();
        Task hudPictures = hudDevices.Count > 0 ? HudPicturesTask = LoadHudPicturesAsync(hudDevices) : Task.CompletedTask;
        DevicePictureRefreshTask = Task.WhenAll(cards, hudPictures);
    }

    // ---- the Layout page and Bind on the picture ----

    // The bar follows the shown device and says what the canvas shows (a pick in the picture strip too).
    private void SyncLayoutDevicePicture()
    {
        DeviceReferenceViewModel? reference = deviceReference;
        if (reference?.Model == null)
        {
            SetLayoutDevicePicture(null);
            return;
        }
        DevicePictureItem? item = LayoutDevicePicture;
        if (item == null || !string.Equals(item.ModelId, reference.Model.Id, StringComparison.OrdinalIgnoreCase) || item.Device != reference.DeviceName)
        {
            item = DevicePictures.Create(reference.DeviceName, reference.Title, reference.Model.Id, download: () => DownloadDevicePicture);
            SetLayoutDevicePicture(item);
        }
        string shown = DevicePictureChoice.ModeOfKind(reference.PictureKind);
        // The canvas shows a maker's photo or the own photo the bar has not loaded (another view, the reference store).
        if (shown == DevicePictureChoice.Photo && reference.Photo is { } photo && !item.HasPicture)
        {
            item.Picture = photo;
            item.File = reference.PhotoFile;
            item.PhotoUrl = reference.SelectedPicture?.Source ?? string.Empty;
        }
        else if (shown == DevicePictureChoice.Own && reference.Photo is { } own && !item.HasOwnPicture)
        {
            item.OwnPicture = own;
            item.OwnFile = reference.PhotoFile;
        }
        item.Mode = shown;
    }

    private void SetLayoutDevicePicture(DevicePictureItem? item)
    {
        if (ReferenceEquals(item, LayoutDevicePicture))
            return;
        if (LayoutDevicePicture != null)
            LayoutDevicePicture.ModeChosen -= OnLayoutDevicePictureChosen;
        if (item != null)
            item.ModeChosen += OnLayoutDevicePictureChosen;
        LayoutDevicePicture = item;
    }

    private void OnLayoutDevicePictureChosen(object? sender, string mode)
    {
        if (sender is DevicePictureItem item)
            DevicePictureRefreshTask = ApplyLayoutPictureModeAsync(item, mode);
    }

    // The bar's pick on the canvas: the reference picture of that kind (the layout file gives way to it).
    private async Task ApplyLayoutPictureModeAsync(DevicePictureItem item, string mode)
    {
        if (deviceReference?.Model == null || !string.Equals(deviceReference.Model.Id, item.ModelId, StringComparison.OrdinalIgnoreCase))
            return;
        try
        {
            LayoutShowsLayoutFile = false;
            bool shown = await deviceReference.ApplyPictureModeAsync(mode, item.PhotoUrl);
            RebuildWorkspacePictures();
            if (!shown)
            {
                item.StatusIsError = true;
                item.Status = T("This picture could not be shown here; JoyPro's drawing stays.");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            JoyPro.Logging.JoyProLog.Warn("Layout", "The picture could not be shown: " + ex.Message);
        }
        SyncLayoutDevicePicture();
    }

    // ---- the device cards ----

    // A card's bar (built with its pictures at card size) and what the model's choice shows on the card; false = the
    // card's own order decides (no choice made, or the chosen picture is not there).
    private bool ApplyCardPictureChoice(DeviceCardItem card, DevicePicturePlan plan)
    {
        if (card.ModelId.Length == 0 || card.IsVirtual)
            return false;
        DevicePictureItem item;
        if (card.PictureChoice == null || card.PictureChoice.ModelId != card.ModelId)
        {
            item = DevicePictures.Create(card.Device, card.Title, card.ModelId, download: () => DownloadDevicePicture, decodeWidth: 240);
            card.PictureChoice = item;
        }
        else
        {
            item = card.PictureChoice;
            DevicePictures.Refresh(item, 240);
        }
        if (DevicePictureChoice.ModeOf(card.ModelId, card.Device).Length == 0)
            return false;
        if (item.ShownPicture is { } picture)
        {
            card.Picture = picture;
            card.PictureSource = item.ShowsOwn ? T("Your photo") : T("Maker's photo");
            return true;
        }
        // JoyPro's drawing: the line drawing of the model, else the drawing the card was made with.
        card.Picture = plan.LineArt != null ? new Views.Controls.LineArtImage(plan.LineArt, DeviceReferenceService.ScreenDrawingStyle) : null;
        card.PictureSource = plan.LineArt != null ? T("JoyPro line drawing") : card.Schematic != null ? T("JoyPro drawing") : string.Empty;
        return true;
    }

    // ---- the HUD ----

    // The HUD widget's photo: the user's own picture or the maker's photo by the model's choice; JoyPro's drawing = no
    // photo (the HUD draws no drawings: its button grid shows).
    internal static string HudPhotoSourceOf(HudDevice device, string image)
    {
        string mode = DevicePictureChoice.ModeOf(device.ModelId, device.Device);
        if (mode == DevicePictureChoice.Own && DeviceReferenceService.UserPhoto(device.ModelId, device.Device) is { } own)
            return own;
        return mode == DevicePictureChoice.Drawing ? string.Empty : image;
    }

    // The designer's bar follows the selected device widget.
    private void SyncHudDevicePicture()
    {
        HudDevice? device = SelectedHudWidget?.IsDevice == true ? SelectedHudWidget.Device : null;
        if (device == null || device.ModelId.Length == 0)
        {
            HudDevicePicture = null;
            return;
        }
        if (HudDevicePicture is { } current && current.ModelId == device.ModelId && current.Device == device.Device)
            return;
        HudDevicePicture = DevicePictures.Create(device.Device, device.Name, device.ModelId, download: () => DownloadDevicePicture, decodeWidth: 600);
    }
}
