using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using JoyPro.Gui.ViewModels;

namespace JoyPro.Gui.Tests;

// The website's pictures of 2.8 (group "keys"): the keyboard and the mouse of the Layout page, and the Voice commands page.
// The profiles are those of KeyboardViewRenderTests and VoiceCommandsTests.
public sealed partial class WebsiteScreenshotTests
{
    private static void KeyboardAndVoiceShots(string outDir, List<string> leaks)
    {
        string work = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "website-keys");
        (MainWindowViewModel vm, _) = AvaloniaRenderThread.Wait(KeyboardFakeEngine.LoadAsync(work, new FakeGameKeys()));
        try
        {
            foreach (string theme in Themes)
            {
                SetTheme(theme);
                vm.ShowKeyboardOrMouseCommand.Execute("Keyboard");
                vm.KeyboardOverview.LoadSettings("full", "us", "auto", false);
                KeyboardViewRenderTests.F16(vm);
                vm.KeyboardOverview.Select("G");
                vm.StatusText = "Ready.";
                Shot(vm, "layout-keyboard", theme, 1920, 1150, outDir, leaks);
                vm.ShowKeyboardOrMouseCommand.Execute("Mouse");
                KeyboardViewRenderTests.F16(vm);
                vm.KeyboardOverview.Select("MOUSE_BTN4");
                vm.StatusText = "Ready.";
                Shot(vm, "layout-mouse", theme, 1280, 1100, outDir, leaks);
            }
        }
        finally
        {
            vm.StopGameConfigWatcher();
        }

        foreach (string step in new[] { "pick", "changes" })
        {
            MainWindowViewModel voice = AvaloniaRenderThread.Wait(VoiceCommandsTests.PageForPicturesAsync(step));
            // (the page is in the bottom bar on a PC with VoiceAttack)
            voice.GoVoiceCommandsCommand.Execute(null);
            try
            {
                foreach (string theme in Themes)
                {
                    SetTheme(theme);
                    voice.StatusText = "Ready.";
                    Shot(voice, step == "pick" ? "voice" : "voice-" + step, theme, 1280, step == "pick" ? 1000 : 1500, outDir, leaks, keepProfile: true);
                }
            }
            finally
            {
                voice.StopGameConfigWatcher();
            }
        }
    }
}
