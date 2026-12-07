using System;
using System.IO;
using System.Runtime.InteropServices;

namespace JoyPro.Gui.Services;

// The user's folders the app prefills paths from (Saved Games, Documents, Program Files). With the test sandbox
// (JOYPRO_TEST_SANDBOX=<root>, docs/testing.md "Test sandbox") each one is a folder under <root>\UserFolders instead,
// so a test's default DCS, Star Citizen, profile or report path is never a real game or user folder; the engine
// refuses every write outside the sandbox in the same runs.
internal static class UserFolders
{
    public const string SandboxVariable = "JOYPRO_TEST_SANDBOX";

    public static string? SandboxRoot
    {
        get
        {
            string? root = Environment.GetEnvironmentVariable(SandboxVariable);
            return string.IsNullOrWhiteSpace(root) ? null : root.Trim().Trim('"');
        }
    }

    public static bool IsSandboxed => SandboxRoot != null;

    public static string Get(Environment.SpecialFolder folder)
    {
        string? root = SandboxRoot;
        return root == null ? Environment.GetFolderPath(folder) : Path.Combine(root, "UserFolders", folder.ToString());
    }

    // Windows' Saved Games folder: where Windows keeps it now (moved to another drive, redirected), never
    // "%USERPROFILE%\Saved Games" built by hand; the sandbox: <root>\UserFolders\UserProfile\Saved Games.
    public static string SavedGames
    {
        get
        {
            if (SandboxRoot != null)
                return Path.Combine(Get(Environment.SpecialFolder.UserProfile), "Saved Games");
            string known = KnownFolderPath(new Guid("4C5C32FF-BB9D-43B0-B5B4-2D72E54EAAA4"));
            return known.Length > 0 ? known : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Saved Games");
        }
    }

    private static string KnownFolderPath(Guid id)
    {
        if (!OperatingSystem.IsWindows())
            return string.Empty;
        IntPtr path = IntPtr.Zero;
        try
        {
            return SHGetKnownFolderPath(id, 0, IntPtr.Zero, out path) >= 0 && path != IntPtr.Zero
                ? (Marshal.PtrToStringUni(path) ?? string.Empty).TrimEnd('\\', '/')
                : string.Empty;
        }
        catch (Exception)
        {
            return string.Empty;
        }
        finally
        {
            if (path != IntPtr.Zero)
                Marshal.FreeCoTaskMem(path);
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid rfid, uint dwFlags, IntPtr hToken, out IntPtr ppszPath);

    // True for a path inside the sandbox (always true without one): a game path found on the real PC is not taken over.
    public static bool InSandbox(string? path)
    {
        string? root = SandboxRoot;
        if (root == null)
            return true;
        if (string.IsNullOrWhiteSpace(path))
            return false;
        try
        {
            string full = Path.GetFullPath(path).TrimEnd('\\', '/');
            string top = Path.GetFullPath(root).TrimEnd('\\', '/');
            return full.Equals(top, StringComparison.OrdinalIgnoreCase) ||
                   full.StartsWith(top + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception)
        {
            return false;
        }
    }
}
