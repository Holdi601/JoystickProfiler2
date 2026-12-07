using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;

namespace JoyPro.Gui.Models;

// One device and the pictures the user can have of it instead of JoyPro's drawing (the picture bar, DevicePictureBar,
// wherever JoyPro shows a device: the setup wizard, the Layout page, Bind on the picture, the layout window, the device
// cards, the HUD designer): the maker's original photo of exactly this model from the device catalog (never a
// look-alike), downloaded on a click, and the user's own picture (a file he picks, copied into JoyPro's data folder).
// Which one is shown is the model's choice (Services/DevicePictureChoice), shared by every place. Built by
// Services/DevicePictures.
public sealed partial class DevicePictureItem : ObservableObject
{
    public DevicePictureItem(string device, string name, string modelId, IReadOnlyList<JoyPro.DeviceReference.DevicePhoto> photos)
    {
        Device = device;
        Name = name;
        ModelId = modelId;
        Photos = photos;
    }

    public string Device { get; }

    public string Name { get; }

    public string ModelId { get; }

    // The usable photos of the exact model, the main view first.
    public IReadOnlyList<JoyPro.DeviceReference.DevicePhoto> Photos { get; }

    // Settings > Privacy says never: no maker's photo is downloaded (the own picture still works).
    public bool PhotosSwitchedOff { get; set; }

    // The maker's original picture on this PC (its file, the address it came from).
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPicture), nameof(CanDownload), nameof(StateText), nameof(HasNoPhoto), nameof(HasChoice), nameof(ShownPicture), nameof(HasShownPicture), nameof(ShowsPicture))]
    private Avalonia.Media.Imaging.Bitmap? picture;

    [ObservableProperty]
    private string file = string.Empty;

    [ObservableProperty]
    private string photoUrl = string.Empty;

    // The user's own picture of the model.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOwnPicture), nameof(StateText), nameof(HasNoPhoto), nameof(HasChoice), nameof(ShownPicture), nameof(HasShownPicture), nameof(ShowsOwn))]
    private Avalonia.Media.Imaging.Bitmap? ownPicture;

    [ObservableProperty]
    private string ownFile = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanDownload), nameof(StateText))]
    private bool isDownloading;

    // 0..1; -1 while the size is not known.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProgressKnown), nameof(ProgressPercent))]
    private double progress = -1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string status = string.Empty;

    [ObservableProperty]
    private bool statusIsError;

    // What is shown: drawing, photo or own (DevicePictureChoice).
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsPicture), nameof(ShowsDrawing), nameof(ShowsOwn), nameof(ShownPicture), nameof(HasShownPicture), nameof(ShownFile), nameof(StateText))]
    private string mode = Services.DevicePictureChoice.Drawing;

    // Raised when the user picked what is shown (a switch, a finished download, his own picture); never for a change
    // made by the program. The places that show the device follow it; the choice is already kept.
    public event EventHandler<string>? ModeChosen;

    // The switch: JoyPro's drawing / the original picture / my own picture (a radio button that is cleared changes
    // nothing; a test may clear the shown one: the drawing then).
    public bool ShowsDrawing
    {
        get => Mode == Services.DevicePictureChoice.Drawing;
        set
        {
            if (value)
                Choose(Services.DevicePictureChoice.Drawing);
            else if (ShowsDrawing)
                Choose(HasPicture ? Services.DevicePictureChoice.Photo : HasOwnPicture ? Services.DevicePictureChoice.Own : Services.DevicePictureChoice.Drawing);
        }
    }

    public bool ShowsPicture
    {
        get => Mode == Services.DevicePictureChoice.Photo && HasPicture;
        set
        {
            if (value)
                Choose(Services.DevicePictureChoice.Photo);
            else if (ShowsPicture)
                Choose(Services.DevicePictureChoice.Drawing);
        }
    }

    public bool ShowsOwn
    {
        get => Mode == Services.DevicePictureChoice.Own && HasOwnPicture;
        set
        {
            if (value)
                Choose(Services.DevicePictureChoice.Own);
            else if (ShowsOwn)
                Choose(Services.DevicePictureChoice.Drawing);
        }
    }

    // The user's pick: shown, kept for the model, the other places told.
    public void Choose(string mode)
    {
        if (!Services.DevicePictureChoice.IsMode(mode) || (mode == Services.DevicePictureChoice.Photo && !HasPicture) || (mode == Services.DevicePictureChoice.Own && !HasOwnPicture))
            return;
        bool changed = Mode != mode;
        Mode = mode;
        Services.DevicePictureChoice.Set(ModelId, mode, Device);
        if (changed)
            ModeChosen?.Invoke(this, mode);
    }

    // What the place shows instead of the drawing; null = the drawing.
    public Avalonia.Media.Imaging.Bitmap? ShownPicture => Mode == Services.DevicePictureChoice.Own ? OwnPicture : Mode == Services.DevicePictureChoice.Photo ? Picture : null;

    public bool HasShownPicture => ShownPicture != null;

    public string ShownFile => Mode == Services.DevicePictureChoice.Own ? OwnFile : Mode == Services.DevicePictureChoice.Photo ? File : string.Empty;

    public bool HasPicture => Picture != null;

    public bool HasOwnPicture => OwnPicture != null;

    // There is something to switch between.
    public bool HasChoice => HasPicture || HasOwnPicture;

    public bool HasNoPhoto => Photos.Count == 0 && !HasPicture;

    public bool CanDownload => Photos.Count > 0 && !PhotosSwitchedOff && !HasPicture && !IsDownloading;

    public bool ProgressKnown => Progress >= 0;

    public double ProgressPercent => Math.Max(0, Progress) * 100;

    public bool HasStatus => Status.Length > 0;

    public string StateText => IsDownloading ? T("Downloading...")
        : ShowsOwn ? T("Your own picture is shown.")
        : HasPicture ? T("The original picture is on this PC.")
        : Photos.Count == 0 ? T("JoyPro knows no photo of exactly this model. Use your own picture instead of the drawing.")
        : PhotosSwitchedOff ? T("Pictures from the internet are switched off (Settings > Privacy).")
        : T("Only JoyPro's drawing so far.");

    public CommunityToolkit.Mvvm.Input.IAsyncRelayCommand? DownloadCommand { get; set; }

    public CommunityToolkit.Mvvm.Input.IRelayCommand? ShowCommand { get; set; }
}
