using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Controls;
using JoyPro.Gui.Models;
using JoyPro.Gui.ViewModels;
using JoyPro.Gui.Views;
using Xunit;
using Xunit.Abstractions;

namespace JoyPro.Gui.Tests;

// A window that was closed must leave the memory although JoyPro (its view model, the shared icons and styles) lives on.
[SupportedOSPlatform("windows")]
public sealed class WindowMemoryTests(ITestOutputHelper output)
{
    private const int Rounds = 4;

    [Fact]
    public void ClosedWindows_LeaveTheMemory()
    {
        List<string> kept = [];
        AvaloniaRenderThread.Run(() =>
        {
            MainWindowViewModel vm = AvaloniaRenderThread.Wait(UiDesignRenderTests.CreateLoadedVmAsync());
            try
            {
                SetupWizardViewModel wizard = vm.CreateSetupWizard();
                Check("confirm", () => new ConfirmWindow(new ConfirmRequest("Title", "Message", "OK", false)), kept);
                Check("game setup", () => new GameSetupWindow { DataContext = vm }, kept);
                Check("replace device", () => new ReplaceDeviceWindow { DataContext = vm }, kept);
                Check("setup wizard", () => new SetupWizardWindow { DataContext = wizard }, kept);
                // (JoyPro has one main window for its whole run; the tests build one per test, each with its own data)
                List<MainWindowViewModel> own = [];
                Check("main", () =>
                {
                    own.Add(AvaloniaRenderThread.Wait(UiDesignRenderTests.CreateLoadedVmAsync()));
                    return new MainWindow { DataContext = own[^1] };
                }, kept, () =>
                {
                    own.ForEach(m => m.StopGameConfigWatcher());
                    own.Clear();
                });
            }
            finally
            {
                vm.StopGameConfigWatcher();
            }
        });
        Assert.True(kept.Count == 0, string.Join(Environment.NewLine, kept));
    }

    // Changing the pages builds and drops lists all the time: that must not add up.
    [Fact]
    public void ChangingPages_DoesNotFillTheMemory()
    {
        double grown = 0;
        AvaloniaRenderThread.Run(() =>
        {
            MainWindowViewModel vm = AvaloniaRenderThread.Wait(UiDesignRenderTests.CreateLoadedVmAsync());
            try
            {
                using HiddenWindow host = HiddenWindow.Create(new MainWindow { DataContext = vm }, new Size(1280, 800));
                Round(vm, host);
                Round(vm, host);
                long before = Collect();
                for (int i = 0; i < 4; i++)
                    Round(vm, host);
                grown = (Collect() - before) / 1048576.0 / 4;
                output.WriteLine($"{grown:0.00} MB more per walk through the pages");
            }
            finally
            {
                vm.StopGameConfigWatcher();
            }
        });
        Assert.True(grown < 2, $"every walk through the pages keeps {grown:0.00} MB");
    }

    private static void Round(MainWindowViewModel vm, HiddenWindow host)
    {
        foreach (System.Windows.Input.ICommand page in new System.Windows.Input.ICommand[] { vm.GoStartCommand, vm.GoRelationsCommand, vm.GoBindsCommand, vm.GoModifiersCommand, vm.GoLayoutCommand, vm.GoExportCommand })
        {
            page.Execute(null);
            host.Settle();
        }
    }

    private void Check(string name, Func<Window> create, List<string> kept, Action? finished = null)
    {
        List<WeakReference> windows = [], pages = [];
        long before = Collect();
        for (int i = 0; i < Rounds; i++)
            OpenAndClose(create, windows, pages);
        finished?.Invoke();
        long after = Collect();
        // (the renderer lets go of a closed window a moment later, on its own thread)
        for (int i = 0; i < 40 && pages.Concat(windows).Any(r => r.IsAlive); i++)
            after = Collect();
        int w = windows.Count(r => r.IsAlive), p = pages.Count(r => r.IsAlive);
        string line = $"{name}: windows still in memory {w} of {Rounds}, pages {p} of {Rounds}, {(after - before) / 1048576.0 / Rounds:0.0} MB per window";
        output.WriteLine(line);
        // The last one may still be held by the toolkit (focus, last pointer position).
        if (w > 1 || p > 1)
            kept.Add(line);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void OpenAndClose(Func<Window> create, List<WeakReference> windows, List<WeakReference> pages)
    {
        Window window = create();
        using HiddenWindow host = HiddenWindow.Create(window, new Size(1280, 800));
        windows.Add(new WeakReference(window));
        pages.Add(new WeakReference(host.Page));
    }

    private static long Collect()
    {
        for (int i = 0; i < 4; i++)
        {
            AvaloniaRenderThread.Pump();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            System.Threading.Thread.Sleep(30);
        }
        AvaloniaRenderThread.Pump();
        return GC.GetTotalMemory(true);
    }
}
