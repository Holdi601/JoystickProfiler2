using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Styling;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using JoyPro.Gui.ViewModels;
using JoyPro.Gui.Views;
using JoyPro.Logging;
using Xunit;

namespace JoyPro.Gui.Tests;

// 2.7.7 rendered offscreen (light and dark, 1280 and 2267 wide): the folder question when Windows refuses a write
// (Controlled folder access, a plain permission problem), Settings > Startup with the folder of JoyPro's files, and the
// Export page's Kneeboard target. Opt-in (needs the whole application, must run alone):
// set JOYPRO_FOLDERS_RENDER_OUT=<folder> & dotnet test --filter JoyProFoldersRenderTests
[SupportedOSPlatform("windows")]
public sealed class JoyProFoldersRenderTests
{
    [Fact]
    public void RenderFolderQuestionSettingsAndKneeboardTarget()
    {
        string? outDir = Environment.GetEnvironmentVariable("JOYPRO_FOLDERS_RENDER_OUT");
        if (string.IsNullOrWhiteSpace(outDir))
            return;
        Directory.CreateDirectory(outDir);
        AvaloniaRenderThread.Run(() =>
        {
            MainWindowViewModel vm = AvaloniaRenderThread.Wait(UiDesignRenderTests.CreateLoadedVmAsync());
            try
            {
                // The two questions as the view model builds them (the handler records and says "not now").
                ConfirmRequest? cfa = null, admin = null;
                string documents = Path.Combine(UserFolders.Get(Environment.SpecialFolder.MyDocuments), "JoyPro2", "profiles");
                vm.ConfirmHandler = r =>
                {
                    if (cfa == null)
                        cfa = r;
                    else
                        admin = r;
                    return System.Threading.Tasks.Task.FromResult(false);
                };
                JoyProFolders.ElevatedOverride = () => false;
                AvaloniaRenderThread.Wait(vm.ResolveFolderProblemsAsync([new JoyProFolderCheck(JoyProFolderKind.Documents, "Profiles", documents,
                    new FolderProbe { Folder = documents, Problem = "blocked", ErrorCode = 2, LikelyControlledFolderAccess = true, IsProtectedFolder = true })]));
                AvaloniaRenderThread.Wait(vm.ResolveFolderProblemsAsync([new JoyProFolderCheck(JoyProFolderKind.Documents, "Profiles", documents,
                    new FolderProbe { Folder = documents, Problem = "access-denied", ErrorCode = 5 })]));
                vm.ConfirmHandler = null;

                GameCardItem? dcs = vm.GameCards.FirstOrDefault(c => c.GameId == "DCS");
                if (!vm.ExportGames.Any(g => g.GameId == "DCS"))
                    vm.ExportGames.Add(new ExportGameItem("DCS", "DCS World", "dcs", 10, 2));
                vm.ExportKneeboardWithGames = true;
                vm.ExportKneeboardStatus = "Kneeboard pages written: 6 for 3 aircraft. Folder: " + Path.Combine(UserFolders.Get(Environment.SpecialFolder.MyDocuments), "..", "Saved Games", "DCS", "Kneeboard");

                foreach ((string theme, ThemeVariant variant) in new[] { ("dark", ThemeVariant.Dark), ("light", ThemeVariant.Light) })
                {
                    Application.Current!.RequestedThemeVariant = variant;
                    RenderDialog(new ConfirmWindow(cfa!), 640, 520, Path.Combine(outDir, "folder-question-cfa-" + theme + ".png"));
                    RenderDialog(new ConfirmWindow(admin!), 640, 420, Path.Combine(outDir, "folder-question-admin-" + theme + ".png"));
                    foreach (int width in new[] { 1280, 2267 })
                    {
                        int height = width == 1280 ? 800 : 1250;
                        string Name(string page) => Path.Combine(outDir, page + "-" + width + "-" + theme + ".png");
                        foreach (SettingsSectionItem section in vm.SettingsSections)
                            section.IsExpanded = section.Id is "startup";
                        vm.CurrentStage = UiStage.Settings;
                        AvaloniaRenderThread.Pump();
                        UiDesignRenderTests.RenderWindow(vm, width, height, Name("settings-startup"));

                        vm.CurrentStage = UiStage.Export;
                        AvaloniaRenderThread.Pump();
                        UiDesignRenderTests.RenderWindow(vm, width, 2600, Name("export-kneeboard"));
                    }

                    // Games without a kneeboard of their own: with DCS + IL-2 the line names IL-2; with only IL-2 and
                    // Star Citizen and the DCS target the box is greyed out and says why.
                    List<ExportGameItem> before = vm.ExportGames.ToList();
                    vm.ExportKneeboardStatus = string.Empty;
                    vm.ExportGames.Add(new ExportGameItem("IL2Game", "IL-2 Sturmovik: Great Battles", "il2", 4, 1));
                    AvaloniaRenderThread.Pump();
                    UiDesignRenderTests.RenderWindow(vm, 1280, 2600, Path.Combine(outDir, "export-kneeboard-dcs-il2-" + theme + ".png"));
                    foreach (ExportGameItem item in vm.ExportGames.Where(g => g.GameId == "DCS").ToList())
                        vm.ExportGames.Remove(item);
                    vm.ExportGames.Add(new ExportGameItem("StarCitizen", "Star Citizen", "sc", 6, 1));
                    AvaloniaRenderThread.Pump();
                    UiDesignRenderTests.RenderWindow(vm, 1280, 2600, Path.Combine(outDir, "export-kneeboard-others-" + theme + ".png"));
                    vm.ExportGames.Clear();
                    foreach (ExportGameItem item in before)
                        vm.ExportGames.Add(item);
                }
            }
            finally
            {
                JoyProFolders.ElevatedOverride = null;
                vm.StopGameConfigWatcher();
                Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
            }
        });
    }

    private static void RenderDialog(Window window, int width, int height, string file)
    {
        window.Width = width;
        window.Height = height;
        Size size = new(width, height);
        Control page = (Control)window.Content!;
        Avalonia.Media.IBrush background = window.TryFindResource("JP.PageBackgroundBrush", window.ActualThemeVariant, out object? found) && found is Avalonia.Media.IBrush own
            ? own
            : new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#808080"));
        if (page is Panel panel && panel.Background == null)
            panel.Background = background;
        for (int pass = 0; pass < 6; pass++)
        {
            window.Measure(size);
            window.Arrange(new Rect(size));
            page.Measure(size);
            page.Arrange(new Rect(size));
            AvaloniaRenderThread.Pump();
        }
        using Avalonia.Media.Imaging.RenderTargetBitmap bitmap = new(new PixelSize(width, height));
        bitmap.Render(page);
        bitmap.Save(file);
    }
}
