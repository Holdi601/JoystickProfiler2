using System;
using System.IO;
using System.Reflection;
using Xunit.Sdk;

// After every test: a full collection when the test host holds more than 1.25 GB (render garbage); with
// JOYPRO_TEST_MEMPROBE=<file> (diagnostics) after every test a full collection and the live managed heap with the test's
// name, so a test that leaves memory behind for the rest of the run shows as a step.
[assembly: JoyPro.Gui.Tests.MemProbe]

namespace JoyPro.Gui.Tests;

[AttributeUsage(AttributeTargets.Assembly | AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false)]
public sealed class MemProbeAttribute : BeforeAfterTestAttribute
{
    private static readonly string? File = Environment.GetEnvironmentVariable("JOYPRO_TEST_MEMPROBE");
    private const long CollectAbove = 1280L * 1024 * 1024;
    private static long nextCollectAt = CollectAbove;
    // (diagnostics, opt-in) JOYPRO_TEST_MEMSTEPS=<file>: the private bytes after every test, without a collection (the
    // run stays as it is; a test that makes the host jump shows as a step).
    private static readonly string? Steps = Environment.GetEnvironmentVariable("JOYPRO_TEST_MEMSTEPS");

    // The tests that measure time get a collected heap first: a host full of the previous tests' garbage made their
    // collections pause the UI thread past the budget (whole-suite runs only).
    public override void Before(MethodInfo methodUnderTest)
    {
        string name = methodUnderTest.DeclaringType?.Name ?? string.Empty;
        if (string.IsNullOrWhiteSpace(File) && (name.Contains("Speed", StringComparison.Ordinal) || name.Contains("Responsive", StringComparison.Ordinal) ||
                                                name.Contains("Soak", StringComparison.Ordinal)))
        {
            System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
        }
    }

    public override void After(MethodInfo methodUnderTest)
    {
        if (!string.IsNullOrWhiteSpace(Steps))
        {
            using System.Diagnostics.Process stepProcess = System.Diagnostics.Process.GetCurrentProcess();
            System.IO.File.AppendAllText(Steps, (stepProcess.PrivateMemorySize64 >> 20) + " " + methodUnderTest.DeclaringType?.Name + "." + methodUnderTest.Name + Environment.NewLine);
        }
        // The view models a test made with RelationBuilderTests.CreateVmAsync: their work ends, the list lets go of them.
        System.Threading.Tasks.Task.Run(RelationBuilderTests.SettleAllAsync).GetAwaiter().GetResult();
        // The windows the test left open (each held its view model and page for the rest of the run).
        AvaloniaRenderThread.CloseLeftWindows();
        if (string.IsNullOrWhiteSpace(File))
        {
            // (fix 2.7.6: the suite's test host grew past 20 GB) The render tests leave large garbage (bitmaps, pages) the
            // background collector lets pile up: above 1.25 GB of private memory a full compacting collection after the test
            // gives it back, so the test host stays small on the PC it runs on. Aggressive: the collector also gives the freed
            // memory back to Windows (a forced one kept ~3 GB committed after the theme contrast test).
            // The next collection waits until another 512 MB have piled up (a host that holds much for a while is not
            // collected after every test, which made the suite crawl).
            using System.Diagnostics.Process self = System.Diagnostics.Process.GetCurrentProcess();
            if (self.PrivateMemorySize64 > nextCollectAt)
            {
                System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
                GC.WaitForPendingFinalizers();
                self.Refresh();
                nextCollectAt = Math.Max(CollectAbove, self.PrivateMemorySize64 + 512L * 1024 * 1024);
            }
            return;
        }
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        long live = GC.GetTotalMemory(false) >> 20;
        using System.Diagnostics.Process me = System.Diagnostics.Process.GetCurrentProcess();
        System.IO.File.AppendAllText(File, live + " MB " + methodUnderTest.DeclaringType?.Name + "." + methodUnderTest.Name + " private " + (me.PrivateMemorySize64 >> 20) + Environment.NewLine);
    }
}
