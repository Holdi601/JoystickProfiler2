using System;
using System.IO;

namespace JoyPro.Gui.Services;

// Is the program VoiceAttack on this PC (its page shows in the bar then)? Only looked at, never started.
public static class VoiceAttackInstall
{
    // Replaced in the tests: the PC they run on does not count.
    public static Func<bool> IsFound { get; set; } = Look;

    private static bool Look()
    {
        try
        {
            return Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VoiceAttack2")) ||
                   File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "VoiceAttack", "VoiceAttack.exe"));
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
