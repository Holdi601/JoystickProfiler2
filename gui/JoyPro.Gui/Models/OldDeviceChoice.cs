using CommunityToolkit.Mvvm.ComponentModel;

namespace JoyPro.Gui.Models;

// (2.7.7) One device of "Remove the ones not connected..." (Settings > Devices): ticked = it leaves the profile.
public sealed partial class OldDeviceChoice : ObservableObject
{
    public OldDeviceChoice(string device, string title, string detail)
    {
        Device = device;
        Title = title;
        Detail = detail;
    }

    // The device name the profile uses.
    public string Device { get; }

    public string Title { get; }

    // Where it comes from and how many binds it has.
    public string Detail { get; }

    [ObservableProperty]
    private bool isChecked = true;
}
