using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using JoyPro.DeviceReference;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using JoyPro.Setup;

namespace JoyPro.Gui.ViewModels;

// The pictures of the plan's devices (docs/setup-wizard.md#pictures): the review and the plan page show, per device, the
// picture bar (DevicePictureBar, Services/DevicePictures): download the maker's photo of exactly this model (the device
// catalog's photos, never a look-alike) with the progress and a result in plain words, or use an own picture; the
// choice is the model's in every place of JoyPro. JoyPro's drawing stays where nothing else is there.
public sealed partial class SetupWizardViewModel
{
    public ObservableCollection<DevicePictureItem> DevicePictures { get; } = [];

    public bool HasDevicePictures => DevicePictures.Count > 0;

    // Downloads a photo into the picture cache; replaceable for tests.
    public Func<string, IProgress<double>?, Task<DeviceImageCache.DownloadResult>> DownloadPicture { get; set; } = DeviceImageCache.DownloadToCacheAsync;

    // The catalog model of an id; replaceable for tests.
    public Func<string, RefDevice?> FindModel { get; set; } = Services.DevicePictures.FindModel;

    // The picture row of the device shown in the review.
    public DevicePictureItem? SelectedDevicePicture => DevicePictures.FirstOrDefault(p => p.Device == SelectedReviewDevice?.Id);

    public bool ShowsReviewPicture => SelectedDevicePicture is { HasShownPicture: true };

    public bool ShowsReviewDrawing => ShowsSheetPanel && !ShowsReviewPicture;

    private void BuildDevicePictures(SetupPlan plan)
    {
        Dictionary<string, DevicePictureItem> before = DevicePictures.ToDictionary(p => p.Device, StringComparer.Ordinal);
        foreach (DevicePictureItem old in DevicePictures)
            old.PropertyChanged -= PictureChanged;
        DevicePictures.Clear();
        foreach (SetupDevice device in plan.Devices.Where(d => SetupRoles.Binds(d.Role)))
        {
            string modelId = device.Grip.Length > 0 ? device.Grip : device.ModelId;
            if (before.TryGetValue(device.Device, out DevicePictureItem? kept) && kept.ModelId == modelId)
            {
                kept.PropertyChanged += PictureChanged;
                DevicePictures.Add(kept);
                continue;
            }
            DevicePictureItem item = Services.DevicePictures.Create(device.Device, SetupRoles.Short(device), modelId, FindModel, () => DownloadPicture);
            item.PropertyChanged += PictureChanged;
            DevicePictures.Add(item);
        }
        OnPropertyChanged(nameof(HasDevicePictures));
        RaisePictureState();
    }

    private void RaisePictureState()
    {
        OnPropertyChanged(nameof(SelectedDevicePicture));
        OnPropertyChanged(nameof(ShowsReviewPicture));
        OnPropertyChanged(nameof(ShowsReviewDrawing));
        OnPropertyChanged(nameof(CanDownloadSomePicture));
    }

    private void PictureChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DevicePictureItem.Mode) or nameof(DevicePictureItem.ShownPicture) or nameof(DevicePictureItem.Picture) or nameof(DevicePictureItem.IsDownloading))
            RaisePictureState();
    }

    // "Download all pictures": every device that has none yet.
    [RelayCommand]
    private async Task DownloadAllPicturesAsync()
    {
        foreach (DevicePictureItem item in DevicePictures.Where(p => p.CanDownload).ToList())
            await item.DownloadCommand!.ExecuteAsync(null);
    }

    public bool CanDownloadSomePicture => DevicePictures.Any(p => p.CanDownload);

    // The devices step: a small picture per device, the same one JoyPro shows everywhere for the model (the user's own
    // picture, the original picture, else JoyPro's drawing of the model or of its kind).
    private void AttachThumbnail(SetupDeviceItem row)
    {
        string modelId = row.Device.Grip.Length > 0 ? row.Device.Grip : row.Device.ModelId;
        try
        {
            RefDevice? model = modelId.Length > 0 ? FindModel(modelId) : null;
            row.Picture = Services.DevicePictures.Create(row.Device.Device, row.Name, modelId, FindModel, () => DownloadPicture, 320);
            DeviceSchematic? drawing = null;
            if (model != null)
            {
                DeviceSchematic built = DeviceReferenceService.Schematic(model);
                if (DeviceClasses.DrawingIsRecognizable(model, built))
                    drawing = built;
            }
            string kind = DeviceClasses.All.Contains(row.Device.Kind) ? row.Device.Kind : model != null ? DeviceClasses.Of(model) : "stick";
            row.Drawing = drawing ?? DeviceClasses.Drawing(kind, row.Device.Hand, null);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // No picture: the row shows the device without one.
            JoyPro.Logging.JoyProLog.Warn("SetupWizard", "No thumbnail for " + row.Device.Device, ex);
        }
    }
}
