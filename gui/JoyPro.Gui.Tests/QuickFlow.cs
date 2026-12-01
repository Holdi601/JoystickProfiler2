using System.Runtime.Versioning;
using System.Threading.Tasks;
using JoyPro.Gui.ViewModels;

namespace JoyPro.Gui.Tests;

// (2.7.6) "Get me going" is the full wizard, filled in: devices -> choices and aircraft -> plan -> review. Next, Next, ...
// up to the review (nothing when the quick path stopped before the wizard: no stick, pad works, its first card).
[SupportedOSPlatform("windows")]
internal static class QuickFlow
{
    public static async Task ToReviewAsync(SetupWizardViewModel wizard)
    {
        for (int i = 0; i < 6 && wizard.StartedQuick && !wizard.IsReviewStep; i++)
            await wizard.NextCommand.ExecuteAsync(null);
    }

    public static void ToReview(SetupWizardViewModel wizard)
    {
        Task task = ToReviewAsync(wizard);
        if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
            AvaloniaRenderThread.Wait(task);
        else
            task.GetAwaiter().GetResult();
    }
}
