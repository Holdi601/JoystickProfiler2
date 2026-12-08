using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.Input;
using JoyPro.DeviceReference;
using JoyPro.Gui.Models;

namespace JoyPro.Gui.Services;

// The picture bar's logic (DevicePictureItem, DevicePictureBar; docs/device-reference.md "Your choice of picture"),
// one for every place that shows a device:
// - "Download the original picture": only photos recorded for exactly this model id in the device catalog (owner rule:
//   a look-alike is worse than none), only when Settings > Privacy does not say never; the click is the yes for this
//   model's photos. Progress and a result in plain words; JoyPro's drawing stays when it fails.
// - "Use my own picture...": a PNG, JPG or WebP file, checked that it reads as a picture, copied into
//   <data>\DeviceReference\Photos\<model>.<ext> (the Layout page's "Your photo" of the model), shown at once.
// - The choice (drawing / original / own) is kept per model (DevicePictureChoice) and shown in every place.
public static class DevicePictures
{
    public static readonly string[] OwnPictureExtensions = [".png", ".jpg", ".jpeg", ".webp"];

    // The catalog model of an id, null when unknown or the catalog cannot be read.
    public static RefDevice? FindModel(string id)
    {
        try
        {
            return DeviceReferenceService.Catalog.Find(id);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return null;
        }
    }

    // The photos of exactly this model: the catalog entry of the device's own id (a grip on a base: the grip), each photo
    // recorded for that model; never the button map sheet, never a photo of another model.
    public static List<DevicePhoto> ExactPhotos(RefDevice? model, string modelId)
    {
        if (model == null || string.IsNullOrWhiteSpace(modelId) || !string.Equals(model.Id, modelId, StringComparison.OrdinalIgnoreCase))
            return [];
        return DevicePhotoDb.UsablePhotos(model)
            .Where(p => p.View != "sheet" && (p.Model.Length == 0 || string.Equals(p.Model, model.Id, StringComparison.OrdinalIgnoreCase)))
            .ToList();
    }

    // The picture bar of a device: its exact photos, the original picture and the own picture when they are on this PC
    // already, and the model's choice. download: the downloader at the time of the click (tests replace it).
    public static DevicePictureItem Create(string device, string name, string modelId, Func<string, RefDevice?>? findModel = null,
        Func<Func<string, IProgress<double>?, Task<DeviceImageCache.DownloadResult>>>? download = null, int decodeWidth = 1600)
    {
        // (2.7.7, a tester's ICP and FSSB before their grip: "not a picture JoyPro can read" for every PNG) A device JoyPro
        // has no model for still takes the user's own picture, kept under the device's name as the Layout page does.
        if (string.IsNullOrWhiteSpace(name))
            name = DisplayText.ShortDevice(device);
        if (modelId.Length == 0 && !string.IsNullOrWhiteSpace(device))
            modelId = DeviceReferenceService.UnknownDeviceKey(device);
        RefDevice? model = modelId.Length > 0 ? (findModel ?? FindModel)(modelId) : null;
        List<DevicePhoto> photos = ExactPhotos(model, modelId);
        DevicePictureItem item = new(device, name, modelId, photos) { PhotosSwitchedOff = SwitchedOff() };
        item.DownloadCommand = new AsyncRelayCommand(() => DownloadAsync(item, download?.Invoke() ?? DeviceImageCache.DownloadToCacheAsync, decodeWidth));
        item.ShowCommand = new RelayCommand(() => OpenFile(item.ShownFile.Length > 0 ? item.ShownFile : item.File.Length > 0 ? item.File : item.OwnFile));
        Refresh(item, decodeWidth);
        return item;
    }

    // What is on this PC now (after a choice elsewhere, a download in another place): the pictures and the model's
    // choice; nothing is downloaded.
    public static void Refresh(DevicePictureItem item, int decodeWidth = 1600)
    {
        item.PhotosSwitchedOff = SwitchedOff();
        if (!item.HasPicture && !item.PhotosSwitchedOff)
        {
            foreach (DevicePhoto photo in item.Photos)
            {
                string? cached = null;
                try
                {
                    cached = DeviceImageCache.CachedFile(photo.Url);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                }
                if (cached != null && Decode(cached, decodeWidth) is { } bitmap)
                {
                    item.Picture = bitmap;
                    item.File = cached;
                    item.PhotoUrl = photo.Url;
                    break;
                }
            }
        }
        string? own = null;
        try
        {
            own = item.ModelId.Length > 0 ? DeviceReferenceService.UserPhoto(item.ModelId, item.Device) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        if (own == null)
        {
            item.OwnPicture = null;
            item.OwnFile = string.Empty;
        }
        else if (!string.Equals(own, item.OwnFile, StringComparison.OrdinalIgnoreCase) || item.OwnPicture == null)
        {
            item.OwnPicture = Decode(own, decodeWidth);
            item.OwnFile = item.OwnPicture != null ? own : string.Empty;
        }
        string mode = DevicePictureChoice.ModeOf(item.ModelId, item.Device);
        item.Mode = mode == DevicePictureChoice.Own && item.HasOwnPicture ? DevicePictureChoice.Own
            : mode == DevicePictureChoice.Photo && item.HasPicture ? DevicePictureChoice.Photo
            : DevicePictureChoice.Drawing;
    }

    private static bool SwitchedOff()
    {
        try
        {
            return DevicePhotoConsent.Mode == DevicePhotoConsent.Never;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // "Download the original picture": the model's photos one after the other until one arrives; shown at once.
    public static async Task DownloadAsync(DevicePictureItem item, Func<string, IProgress<double>?, Task<DeviceImageCache.DownloadResult>> download, int decodeWidth = 1600)
    {
        if (item.IsDownloading || item.Photos.Count == 0)
            return;
        if (item.PhotosSwitchedOff)
        {
            item.StatusIsError = true;
            item.Status = T("Pictures from the internet are switched off (Settings > Privacy).");
            return;
        }
        item.IsDownloading = true;
        item.StatusIsError = false;
        item.Progress = -1;
        string error = string.Empty;
        try
        {
            // The click is the yes for this model's photos (Settings > Privacy keeps the answer).
            if (!DevicePhotoConsent.Allows(item.ModelId))
                DevicePhotoConsent.Answer(item.ModelId, "yes");
            foreach (DevicePhoto photo in item.Photos)
            {
                item.Status = T("Downloading the original picture from {0}...", DevicePhotoConsent.SiteOf(photo.Url));
                DeviceImageCache.DownloadResult result;
                try
                {
                    result = await download(photo.Url, new Progress<double>(p => item.Progress = p));
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    result = new DeviceImageCache.DownloadResult(null, T("The download failed: {0}", UiErrors.Text(ex)));
                }
                if (result.File != null && File.Exists(result.File) && Decode(result.File, decodeWidth) is { } bitmap)
                {
                    item.Picture = bitmap;
                    item.File = result.File;
                    item.PhotoUrl = photo.Url;
                    item.Choose(DevicePictureChoice.Photo);
                    item.Status = T("Done: the original picture of your {0} is on this PC and shown wherever JoyPro shows this device. JoyPro's drawing is one click away.", item.Name);
                    return;
                }
                error = result.Error;
            }
            item.StatusIsError = true;
            item.Status = (error.Length > 0 ? error + " " : string.Empty) + T("JoyPro's drawing stays.");
        }
        finally
        {
            item.IsDownloading = false;
        }
    }

    // "Use my own picture...": the picked file checked, copied into JoyPro's data folder for the model and shown. False
    // (and the reason in Status) when it is not a picture JoyPro can read.
    public static bool UseOwnPicture(DevicePictureItem item, string sourceFile, int decodeWidth = 1600)
    {
        item.StatusIsError = false;
        string ext = Path.GetExtension(sourceFile ?? string.Empty).ToLowerInvariant();
        Bitmap? check = null;
        if (item.ModelId.Length == 0 || string.IsNullOrWhiteSpace(sourceFile) || !File.Exists(sourceFile) || !OwnPictureExtensions.Contains(ext) ||
            !IsPicture(sourceFile) || (check = Decode(sourceFile, 64)) == null)
        {
            item.StatusIsError = true;
            item.Status = T("This file is not a picture JoyPro can read. Pick a PNG, JPG or WebP file.");
            return false;
        }
        check.Dispose();
        string stored;
        try
        {
            // (the picture already in JoyPro's folder: kept as it is, copying it onto itself would delete it)
            string? current = DeviceReferenceService.UserPhoto(item.ModelId, item.Device);
            stored = current != null && string.Equals(Path.GetFullPath(current), Path.GetFullPath(sourceFile!), StringComparison.OrdinalIgnoreCase)
                ? current
                : DeviceReferenceService.SetUserPhoto(item.ModelId, sourceFile!, item.Device);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            item.StatusIsError = true;
            item.Status = T("The picture could not be copied: {0}", UiErrors.Text(ex));
            return false;
        }
        item.OwnPicture = Decode(stored, decodeWidth);
        item.OwnFile = item.OwnPicture != null ? stored : string.Empty;
        if (item.OwnPicture == null)
        {
            item.StatusIsError = true;
            item.Status = T("This file is not a picture JoyPro can read. Pick a PNG, JPG or WebP file.");
            return false;
        }
        item.Choose(DevicePictureChoice.Own);
        item.Status = T("Done: your own picture of your {0} is on this PC and shown wherever JoyPro shows this device.", item.Name);
        return true;
    }

    // The file reads as a picture (Skia's decoder knows its format; Avalonia's decoder fails hard on anything else).
    private static bool IsPicture(string file)
    {
        try
        {
            using SkiaSharp.SKCodec? codec = SkiaSharp.SKCodec.Create(file);
            return codec != null && codec.Info.Width > 0 && codec.Info.Height > 0;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return false;
        }
    }

    private static Bitmap? Decode(string file, int width)
    {
        if (!IsPicture(file))
            return null;
        try
        {
            using FileStream stream = File.OpenRead(file);
            return Bitmap.DecodeToWidth(stream, width);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return null;
        }
    }

    private static void OpenFile(string file)
    {
        if (file.Length > 0 && File.Exists(file))
            ExternalProcess.Start(new System.Diagnostics.ProcessStartInfo(file) { UseShellExecute = true });
    }
}
