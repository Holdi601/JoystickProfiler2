using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JoyPro.Gui.Services;

namespace JoyPro.Gui.ViewModels;

// Settings > Game controllers: how the Setup wizard and Auto Assign lay out a game controller (gamepad) that flies
// (docs/gamepad-layout.md). Controller style (the default since 2.7.17, inspired by the DCS gamepad layouts of Tuuvas):
// the bumpers are two shift layers, the triggers the rudder, A/B the throttle. Classic: the layout before 2.7.17.
// Kept in ui-settings.json "padLayout"; classic gives the engine --pad-layout classic.
public partial class MainWindowViewModel
{
    // The page with Tuuvas's gamepad layouts for DCS (one forum thread lists them all) and his channel.
    public const string TuuvasLayoutsUrl = "https://forum.dcs.world/topic/283264-list-of-xbox-and-playstation-gamepad-layouts-for-dcs-world-aircraft/";
    public const string TuuvasChannelUrl = "https://www.youtube.com/@Tuuvas";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PadLayoutControllerStyle), nameof(PadLayoutClassic))]
    private bool useClassicPadLayout;

    // The two radio buttons of Settings > Game controllers.
    public bool PadLayoutControllerStyle
    {
        get => !UseClassicPadLayout;
        set
        {
            if (value)
                UseClassicPadLayout = false;
        }
    }

    public bool PadLayoutClassic
    {
        get => UseClassicPadLayout;
        set
        {
            if (value)
                UseClassicPadLayout = true;
        }
    }

    // ui-settings.json "padLayout": "controller" or "classic".
    internal string PadLayoutSetting => UseClassicPadLayout ? "classic" : "controller"; // nonloc

    partial void OnUseClassicPadLayoutChanged(bool value)
    {
        SetupWizard?.SetControllerStylePads(!value);
        SaveUiSettings();
    }

    // The commands that lay out a game controller: setup plan / setup aircraft (the Setup wizard and the Start page's
    // auto setup) and relations auto-assign.
    internal static bool UsesPadLayout(IReadOnlyList<string> command)
    {
        (string area, string action, _) = EngineServerCommands.Command(command);
        return (string.Equals(area, "setup", StringComparison.OrdinalIgnoreCase) && (action is "plan" or "aircraft")) ||
               (string.Equals(area, "relations", StringComparison.OrdinalIgnoreCase) && action == "auto-assign");
    }

    // The engine's default is the controller style: only classic is passed.
    internal static void AddPadLayoutArguments(List<string> args, IReadOnlyList<string> command, bool classic)
    {
        if (classic && UsesPadLayout(command) && !command.Contains("--pad-layout"))
        {
            args.Add("--pad-layout");
            args.Add("classic");
        }
    }

    [RelayCommand]
    private void OpenTuuvasLayouts() => CockpitsViewModel.OpenUrl(TuuvasLayoutsUrl);

    [RelayCommand]
    private void OpenTuuvasChannel() => CockpitsViewModel.OpenUrl(TuuvasChannelUrl);
}
