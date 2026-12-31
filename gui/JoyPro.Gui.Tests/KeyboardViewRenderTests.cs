using System;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using JoyPro.Gui.Localization;
using JoyPro.Gui.Services;
using JoyPro.Gui.ViewModels;
using JoyPro.Gui.Views;
using Xunit;

namespace JoyPro.Gui.Tests;

// The keyboard and the mouse of the Layout page as pictures of the whole window, with a busy profile, when
// JOYPRO_KEYBOARD_RENDER_OUT names a folder (JOYPRO_KEYBOARD_RENDER_ONLY: only the pictures whose name has this).
[SupportedOSPlatform("windows")]
public sealed class KeyboardViewRenderTests
{
    [Fact]
    public void RenderKeyboardPages()
    {
        string? outDir = Environment.GetEnvironmentVariable("JOYPRO_KEYBOARD_RENDER_OUT");
        if (string.IsNullOrWhiteSpace(outDir))
            return;
        Directory.CreateDirectory(outDir);
        string only = Environment.GetEnvironmentVariable("JOYPRO_KEYBOARD_RENDER_ONLY") ?? string.Empty;
        string work = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "keyboard-" + Guid.NewGuid().ToString("N"));
        (string Name, int Width, int Height, bool Dark, string Language, Action<MainWindowViewModel> Setup)[] pictures =
        [
            ("de-1920-dark-all", 1920, 1080, true, "de", vm => { }),
            ("de-1920-light-f16", 1920, 1080, false, "de", vm => F16(vm)),
            ("en-1920-light-every", 1920, 1080, false, "en", vm => { F16(vm); vm.KeyboardOverview.ShowsAll = true; }),
            ("en-1920-dark-key", 1920, 1080, true, "en", vm => { F16(vm); vm.KeyboardOverview.Select("T"); }),
            ("de-1280-light-f16", 1280, 800, false, "de", vm => F16(vm)),
            ("en-1280-dark-key", 1280, 800, true, "en", vm => { F16(vm); vm.KeyboardOverview.Select("G"); }),
            ("de-1280-dark-free", 1280, 800, true, "de", vm => { vm.KeyboardOverview.Select("S"); vm.SelectedLayoutBindCandidate = "Landing gear"; }),
            ("en-1500-light-ctrl", 1500, 950, false, "en", vm => { F16(vm); vm.KeyboardOverview.Slots.First(s => s.Slot == "Ctrl").ToggleCommand.Execute(null); }),
            ("de-2267-dark-search", 2267, 1250, true, "de", vm => { vm.KeyboardOverview.SearchText = "view"; }),
            ("en-1500-dark-tkl-ansi", 1500, 950, true, "en", vm => { Pick(vm, "tkl", "us", "auto"); }),
            ("fr-1500-light-75", 1500, 950, false, "en", vm => { Pick(vm, "75", "fr", "auto"); F16(vm); }),
            ("en-1280-light-60", 1280, 800, false, "en", vm => { Pick(vm, "60", "uk", "auto"); }),
            ("de-1500-light-mouse", 1500, 950, false, "de", vm => { vm.ShowKeyboardOrMouseCommand.Execute("Mouse"); F16(vm); }),
            ("en-1280-dark-mouse", 1280, 800, true, "en", vm => { vm.ShowKeyboardOrMouseCommand.Execute("Mouse"); vm.KeyboardOverview.Select("MOUSE_BTN4"); }),
            ("de-1280-light-minimal", 1280, 800, false, "de", vm => { F16(vm); vm.MinimalistMode = true; }),
            ("de-1200-light-smallest", 1200, 760, false, "de", vm => { F16(vm); vm.KeyboardOverview.Select("Q"); })
        ];
        AvaloniaRenderThread.Run(() =>
        {
            foreach ((string name, int width, int height, bool dark, string language, Action<MainWindowViewModel> setup) in pictures.Where(p => p.Name.Contains(only, StringComparison.Ordinal)))
            {
                Loc.SetLanguage(language);
                Application.Current!.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
                (MainWindowViewModel vm, _) = AvaloniaRenderThread.Wait(KeyboardFakeEngine.LoadAsync(work, GameKeys()));
                try
                {
                    vm.ShowKeyboardOrMouseCommand.Execute("Keyboard");
                    Pick(vm, "full", language == "de" ? "de" : "us", "auto");
                    // Loading takes the theme of the settings: the picture's after it.
                    Application.Current!.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
                    MainWindow main = new() { DataContext = vm, Width = width, Height = height, RequestedThemeVariant = Application.Current.RequestedThemeVariant };
                    using (HiddenWindow hidden = HiddenWindow.Create(main, new Size(width, height)))
                    {
                        hidden.Settle();
                        setup(vm);
                        hidden.Settle();
                        hidden.Settle();
                        using RenderTargetBitmap bitmap = hidden.Render();
                        bitmap.Save(Path.Combine(outDir, "keyboard-" + name + ".png"));
                    }
                    if (name.Contains("all", StringComparison.Ordinal))
                        RenderBoardChoices(vm, Path.Combine(outDir, "choices-" + name + ".png"));
                    if (name.Contains("f16", StringComparison.Ordinal) || name.Contains("mouse", StringComparison.Ordinal))
                        vm.SaveKeyboardPicture(Path.Combine(outDir, "saved-" + name + ".png"), dark);
                    main.DataContext = null;
                    main.Close();
                }
                finally
                {
                    vm.StopGameConfigWatcher();
                    Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
                    Loc.SetLanguage("en");
                }
            }
        });
    }

    // JOYPRO_KEYBOARD_RENDER_KEYS: a saved answer of "engine keys uses", for pictures with the real keys of a game.
    private static IGameKeySource GameKeys()
    {
        string? file = Environment.GetEnvironmentVariable("JOYPRO_KEYBOARD_RENDER_KEYS");
        return string.IsNullOrWhiteSpace(file) ? new FakeGameKeys() : new EngineGameKeySource((_, _) => File.ReadAllTextAsync(file));
    }

    // The flyout with size, labels and shape.
    private static void RenderBoardChoices(MainWindowViewModel vm, string path)
    {
        KeyboardView page = new() { DataContext = vm };
        Flyout flyout = (Flyout)page.FindControl<Button>("KeyboardBoardButton")!.Flyout!;
        Control choices = (Control)flyout.Content!;
        flyout.Content = null;
        Window window = new() { DataContext = vm, Width = 300, Height = 260, RequestedThemeVariant = Application.Current!.RequestedThemeVariant, Content = new Border { Classes = { "surface" }, Child = choices } };
        using (HiddenWindow hidden = HiddenWindow.Create(window, new Size(300, 260)))
        {
            hidden.Settle();
            using RenderTargetBitmap bitmap = hidden.Render();
            bitmap.Save(path);
        }
        window.Close();
    }

    private static void Pick(MainWindowViewModel vm, string size, string labels, string shape) => vm.KeyboardOverview.LoadSettings(size, labels, shape, false);

    internal static void F16(MainWindowViewModel vm) => vm.KeyboardOverview.Filter.LoadState(new Models.ListFilterState { Planes = ["DCS|F-16C_50"] });
}
