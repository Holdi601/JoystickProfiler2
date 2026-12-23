using System;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Styling;
using JoyPro.Gui.Models;
using JoyPro.Gui.ViewModels;
using JoyPro.History;
using Xunit;

namespace JoyPro.Gui.Tests;

// Settings > Game controllers (with the Tuuvas credit) and the Export page's Versions list rendered offscreen at 1280
// wide, light and dark. Opt-in (needs the whole application, must run alone):
// set JOYPRO_PADVER_RENDER_OUT=<folder> & dotnet test --filter PadLayoutVersionsRenderTests
[SupportedOSPlatform("windows")]
public sealed class PadLayoutVersionsRenderTests
{
    [Fact]
    public void RenderPadLayoutAndVersions()
    {
        string? outDir = Environment.GetEnvironmentVariable("JOYPRO_PADVER_RENDER_OUT");
        if (string.IsNullOrWhiteSpace(outDir))
            return;
        Directory.CreateDirectory(outDir);
        AvaloniaRenderThread.Run(() =>
        {
            MainWindowViewModel vm = AvaloniaRenderThread.Wait(UiDesignRenderTests.CreateLoadedVmAsync());
            try
            {
                DateTime now = DateTime.Now;
                HistoryVersionItem V(int id, int minutesAgo, bool current = false) =>
                    new(new ProfileVersion { Id = id, Kind = ProfileVersionKind.Checkpoint, Label = "Before export to DCS", Utc = DateTime.UtcNow.AddMinutes(-minutesAgo) }, current, now);
                void Fill()
                {
                    vm.ExportVersions.Clear();
                    vm.ExportVersions.Add(new ExportVersionItem(V(9, 5, true), "DCS", new GameBackupItem("a", "DCS", "2026-12-22 14:00:01", 12, "engine dcs export"), true));
                    vm.ExportVersions.Add(new ExportVersionItem(V(7, 90), "War Thunder", new GameBackupItem("b", "WarThunder", "2026-12-22 12:30:00", 1, "engine warthunder export"), false));
                    vm.ExportVersions.Add(new ExportVersionItem(V(4, 60 * 26), "IL-2", null, false));
                }
                foreach ((string theme, ThemeVariant variant) in new[] { ("dark", ThemeVariant.Dark), ("light", ThemeVariant.Light) })
                {
                    Application.Current!.RequestedThemeVariant = variant;
                    foreach (SettingsSectionItem section in vm.SettingsSections)
                        section.IsExpanded = section.Id == "pads";
                    vm.CurrentStage = UiStage.Settings;
                    AvaloniaRenderThread.Pump();
                    UiDesignRenderTests.RenderWindow(vm, 1280, 1400, Path.Combine(outDir, "settings-pads-" + theme + ".png"));

                    vm.CurrentStage = UiStage.Export;
                    AvaloniaRenderThread.Pump();
                    UiDesignRenderTests.RenderWindow(vm, 1280, 2600, Path.Combine(outDir, "export-versions-" + theme + ".png"), main =>
                    {
                        Fill();
                        AvaloniaRenderThread.Pump();
                        if (Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(main).OfType<Expander>().FirstOrDefault(e => e.Name == "ExportVersionsExpander") is { } expander)
                            expander.IsExpanded = true;
                    });
                }
            }
            finally
            {
                vm.StopGameConfigWatcher();
                Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
            }
        });
    }
}
