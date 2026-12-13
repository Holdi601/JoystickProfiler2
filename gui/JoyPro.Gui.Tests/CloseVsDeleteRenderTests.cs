using System;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Media.Imaging;
using JoyPro.Gui.Models;
using JoyPro.Gui.ViewModels;
using JoyPro.Gui.Views;
using Xunit;

namespace JoyPro.Gui.Tests;

// GitHub #16: the Relations page's action cards (bin "Remove", "Delete relation"), the Binds page's bind area (bin
// "Unbind selected input", x only on Cancel Record) and a delete question with the bin, against the fake engines; only
// when JOYPRO_XBIN_RENDER_OUT names the folder (hidden windows, never shown).
[SupportedOSPlatform("windows")]
public sealed class CloseVsDeleteRenderTests
{
    [Fact]
    public void Render()
    {
        string? outDir = Environment.GetEnvironmentVariable("JOYPRO_XBIN_RENDER_OUT");
        if (string.IsNullOrWhiteSpace(outDir))
            return;
        Directory.CreateDirectory(outDir);
        AvaloniaRenderThread.Run(() =>
        {
            MainWindowViewModel relations = AvaloniaRenderThread.Wait(RelationsAsync())!;
            using (HiddenWindow main = HiddenWindow.Create(new MainWindow { DataContext = relations }, new Size(1500, 1000)))
            {
                main.Settle();
                Save(main, Path.Combine(outDir, "relations-action-cards.png"));
            }

            MainWindowViewModel binds = AvaloniaRenderThread.Wait(AxisTuningTests.CreateLoadedVmAsync(new AxisTuningFakeEngine { RelationSource = "base" }))!;
            binds.IsAxisTuningExpanded = false;
            binds.CurrentStage = UiStage.Binds;
            using (HiddenWindow main = HiddenWindow.Create(new MainWindow { DataContext = binds }, new Size(1500, 1100)))
            {
                main.Settle();
                Save(main, Path.Combine(outDir, "binds-bind-area.png"));
            }

            ConfirmRequest question = new("Remove the action 'Flare' from 'Flare'?",
                "'Flare' (DCS: F-16C_50) leaves the relation 'Flare'. Its bind stays with the relation. Ctrl+Z undoes it.", "Remove", IsDanger: true) { IsDelete = true };
            using (HiddenWindow dialog = HiddenWindow.Create(new ConfirmWindow(question), new Size(520, 220)))
            {
                dialog.Settle();
                Save(dialog, Path.Combine(outDir, "confirm-delete.png"));
            }
        });
    }

    private static async Task<MainWindowViewModel> RelationsAsync()
    {
        MainWindowViewModel vm = await RelationBuilderTests.CreateVmAsync(new BuilderFakeEngine());
        await RelationBuilderTests.OpenAsync(vm, "Flare");
        await RelationBuilderTests.WaitForAsync(() => vm.RelationNodes.Count > 0);
        return vm;
    }

    private static void Save(HiddenWindow window, string file)
    {
        using RenderTargetBitmap bitmap = window.Render();
        bitmap.Save(file);
    }
}
