using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using JoyPro.DeviceReference;
using JoyPro.Gui.Services;

namespace JoyPro.Gui.Models;

// One device on the Start page ("Your devices") and in Settings > Devices: connected and/or used by the profile, with
// the model the device reference found for it (docs/device-reference.md: VID:PID and HID name; a configured grip on a
// base), the picture the Layout page shows (the user's layout or photo, the maker's photo, else JoyPro's drawing) and
// how many axes, buttons and hats it has.
public sealed partial class DeviceCardItem : ObservableObject
{
    public DeviceCardItem(string device, string title, string model, string kind, int axes, int buttons, int hats, bool connected, bool inProfile)
    {
        Device = device;
        // The instance GUID ({...}) means nothing to the user; the tooltip shows the full name.
        string name = title.Length > 0 && title != device ? title : device;
        int guid = name.LastIndexOf(" {", System.StringComparison.Ordinal);
        DeviceName = guid > 0 && name.EndsWith('}') ? name[..guid] : name;
        // (one of several devices of this name: the end of its instance GUID tells them apart)
        if (DisplayText.ShortDeviceTagged(device) is { } tagged && tagged.StartsWith(DisplayText.ShortDevice(device) + " · ", System.StringComparison.Ordinal))
            DeviceName += tagged[DisplayText.ShortDevice(device).Length..];
        Model = model;
        Kind = kind;
        Axes = axes;
        Buttons = buttons;
        Hats = hats;
        Connected = connected;
        InProfile = inProfile;
    }

    // The device name the games and the profile use (DirectInput name with its instance GUID).
    public string Device { get; }

    // What Windows calls the device (HID product name, without the GUID).
    public string DeviceName { get; }

    // The model from the device catalog ("Virpil VPC MongoosT-50CM2 Throttle"), else the device's name.
    // The device's alias when it has one (Services/DeviceAliases) and Settings shows aliases.
    public string Title => DeviceAliases.Shown(Device) is { Length: > 0 } alias ? alias : ModelName.Length > 0 ? ModelName : DeviceName;

    // The alias shown as the title: the real name and model stay visible under it.
    public bool ShowsAlias => DeviceAliases.Shown(Device).Length > 0;

    // The alias changed or Settings switched between aliases and real names.
    public void RefreshName()
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(ShowsAlias));
        OnPropertyChanged(nameof(ShowsDeviceName));
        OnPropertyChanged(nameof(HasModel));
        OnPropertyChanged(nameof(Tooltip));
    }

    // The engine's model name (hud devices).
    public string Model { get; }

    // The device reference's model (catalog name and id); empty when it is not in the catalog.
    public string ModelName { get; init; } = string.Empty;

    public string ModelId { get; init; } = string.Empty;

    public bool HasModel => Model.Length > 0 && Model != Title;

    // The Windows name under the model name, when it says something else.
    public bool ShowsDeviceName => DeviceName.Length > 0 && DeviceName != Title;

    // stick, throttle, pedals, ... (empty when unknown).
    public string Kind { get; }

    // The chip: "Stick", "Throttle", "Pedals", "Panel", "FFB base", "Virtual", ...
    public string KindLabel { get; init; } = string.Empty;

    public bool HasKindLabel => KindLabel.Length > 0;

    // A virtual joystick (vJoy).
    public bool IsVirtual { get; init; }

    // A base that takes several grips and none is set yet: the card shows the base and asks for the grip.
    public bool NeedsGrip { get; init; }

    // What the question is about: "grip" (a base that does not say which grip is on it) or "model" (one USB id, several
    // products).
    public string QuestionKind { get; init; } = "grip";

    // (2.7.7) "virtual": a virtual device (SimHub bridge, vJoy) asks which real device it stands for; "twin": one of
    // several devices of one name (an AB9 and the MTP on its RJ11 port) asks which device it is.
    public string QuestionChip => QuestionKind switch
    {
        "model" => T("Which model?"),
        "virtual" => T("Which real device?"),
        "twin" => T("Which device is this?"),
        _ => T("Which grip?")
    };

    public string QuestionTip => QuestionKind switch
    {
        "model" => T("Several products report this USB id. Click to pick yours on the Layout page."),
        "virtual" => T("A virtual device passes on a real device's inputs. Click to say which one on the Layout page; it then uses that device's layout and picture."),
        "twin" => T("Several devices report under this name. Click to say which device this one is on the Layout page."),
        _ => T("Which grip is on the base? Click to pick it on the Layout page.")
    };

    // Interfaces of the same device (a keyboard reports several) shown as this one card.
    public int Interfaces { get; init; } = 1;

    public int Axes { get; }

    public int Buttons { get; }

    public int Hats { get; }

    public bool Connected { get; }

    public bool NotConnected => !Connected;

    public bool InProfile { get; }

    public string InputsText => Connected ? T("{0} axes · {1} buttons · {2} hats", Axes, Buttons, Hats)
        : BindCount > 0 ? T("Not connected now · Binds: {0}", BindCount) : T("Not connected now");

    public string ProfileText => !Connected && SourceText.Length > 0 ? SourceText : InProfile ? T("Used in your profile") : T("Not in your profile yet");

    // (2.7.7) A device only in the binds: where it comes from ("From your DCS binds") and how many binds it has.
    public string SourceText { get; init; } = string.Empty;

    public int BindCount { get; init; }

    public string Tooltip => DisplayText.DeviceTip(Device) + (ModelId.Length > 0 ? T("\nModel: {0} ({1})", ModelName, ModelId) : string.Empty) +
                             (PictureSource.Length > 0 ? T("\nPicture: {0}", PictureSource) : string.Empty) +
                             (NeedsGrip ? "\n" + QuestionTip : string.Empty);

    // The user's layout picture or photo, JoyPro's line drawing of the model, or the maker's photo (null = JoyPro's
    // schematic drawing or nothing).
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPicture), nameof(HasNoPicture), nameof(Tooltip))]
    private Avalonia.Media.IImage? picture;

    // JoyPro's drawing of the model (shown while there is no picture).
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPicture), nameof(HasNoPicture), nameof(Tooltip))]
    private DeviceSchematic? schematic;

    // Where the picture comes from: "Your layout", "Your photo", "Maker's photo", "JoyPro drawing" (empty = none).
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Tooltip))]
    private string pictureSource = string.Empty;

    // JoyPro found the maker's photo of this model and the user has not answered yet (DevicePhotoConsent): the card
    // asks "Download it and show it here?" with Yes / No / Always / Never.
    [ObservableProperty]
    private bool asksPhotoConsent;

    [ObservableProperty]
    private string photoConsentText = string.Empty;

    // An analog keyboard (or a keyboard the catalog knows): typing moves its axes, so follow input and recording leave
    // them alone unless UsesAxes (Settings > Devices, "Use this device's axes for follow input and recording").
    public bool IsKeyboardLike { get; init; }

    [ObservableProperty]
    private bool usesAxes;

    // The card's picture bar (download the original picture, use an own picture, back to JoyPro's drawing); null for a
    // device without a catalog model.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPictureOptions), nameof(ShowsPictureBar))]
    private DevicePictureItem? pictureChoice;

    // (2.7.11) The Start page folds the card's picture bar and "Wrong device?" away (used maybe once per device, they
    // made the list long): the small "Picture and model" button under the chips opens them for this card, a second click
    // closes them again. Remembered per device (list-preferences.json "DeviceCardPicturesOpen"). Settings > Devices
    // always shows them.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsPictureBar), nameof(ShowsWrongDevice))]
    private bool pictureOptionsOpen;

    // Something to open: the picture bar (a catalog model) or "Wrong device?" (a connected device).
    public bool HasPictureOptions => PictureChoice != null || Connected;

    // The bar on a folded card too while a download runs or something went wrong (the user has to see it).
    public bool ShowsPictureBar => PictureChoice is { } bar && (PictureOptionsOpen || bar.IsDownloading || (bar.StatusIsError && bar.HasStatus));

    public bool ShowsWrongDevice => Connected && PictureOptionsOpen;

    partial void OnPictureChoiceChanged(DevicePictureItem? oldValue, DevicePictureItem? newValue)
    {
        if (oldValue != null)
            oldValue.PropertyChanged -= OnPictureChoicePropertyChanged;
        if (newValue != null)
            newValue.PropertyChanged += OnPictureChoicePropertyChanged;
    }

    private void OnPictureChoicePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DevicePictureItem.IsDownloading) or nameof(DevicePictureItem.StatusIsError) or nameof(DevicePictureItem.Status))
            OnPropertyChanged(nameof(ShowsPictureBar));
    }

    public bool HasPicture => Picture != null || Schematic != null;

    public bool HasNoPicture => !HasPicture;

    public override string ToString() => Title;
}
