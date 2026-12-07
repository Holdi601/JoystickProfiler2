using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading.Tasks;
using JoyPro.Gui.Services;
using JoyPro.Gui.ViewModels;
using JoyPro.Logging;
using SkiaSharp;
using Xunit;

namespace JoyPro.Gui.Tests;

// The user's steps with folders Windows refuses (2.7.7, a tester could not write anything): a real deny rule (write,
// append, create denied for this user) on a temp Documents folder, then on a temp data folder; never a real folder.
// Each step either works or asks the one folder question / says it in plain words: never a raw Windows message
// ("Access to the path ... is denied", "Could not find file"), never an exception out of the app. The engine's side of
// the same walk (new profile, save, DCS export, layout pictures, kneeboard, cockpit PDF, logs) is
// engine/tests/smoke/unwritable.ps1.
[SupportedOSPlatform("windows")]
[Collection("JoyProDataDir")]
public sealed class UnwritableFoldersWalkTests : IDisposable
{
    private readonly string temp = Path.Combine(TestEnvironment.SandboxRoot, "unwritable-" + Guid.NewGuid().ToString("N"));
    private readonly string? dataBefore = Environment.GetEnvironmentVariable("JOYPRO_DATA_DIR");
    private readonly string me = WindowsIdentity.GetCurrent().Name;
    private readonly List<(string Folder, FileSystemAccessRule Rule)> locks = [];
    private readonly List<FolderProbe> told = [];

    public UnwritableFoldersWalkTests()
    {
        Directory.CreateDirectory(temp);
        Environment.SetEnvironmentVariable("JOYPRO_DATA_DIR", Path.Combine(temp, "data"));
        JoyProLocations.Reset();
        JoyProLocations.ControlledFolderAccessOverride = () => false;
        UiErrors.ForgetTold();
        UiErrors.WriteBlocked = told.Add;
    }

    public void Dispose()
    {
        foreach ((string folder, FileSystemAccessRule rule) in locks)
        {
            DirectorySecurity security = new DirectoryInfo(folder).GetAccessControl();
            security.RemoveAccessRule(rule);
            new DirectoryInfo(folder).SetAccessControl(security);
        }
        UiErrors.WriteBlocked = null;
        UiErrors.ForgetTold();
        JoyProLocations.ControlledFolderAccessOverride = null;
        Environment.SetEnvironmentVariable("JOYPRO_DATA_DIR", dataBefore);
        JoyProLocations.Reset();
        try
        {
            Directory.Delete(temp, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private string Lock(string folder)
    {
        Directory.CreateDirectory(folder);
        FileSystemAccessRule deny = new(me, FileSystemRights.Write | FileSystemRights.AppendData | FileSystemRights.CreateDirectories,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Deny);
        DirectorySecurity security = new DirectoryInfo(folder).GetAccessControl();
        security.AddAccessRule(deny);
        new DirectoryInfo(folder).SetAccessControl(security);
        locks.Add((folder, deny));
        return folder;
    }

    private static void AssertPlain(string text, string step)
    {
        Assert.False(text.Contains("Access to the path", StringComparison.Ordinal), step + ": raw Windows message: " + text);
        Assert.False(text.Contains("Could not find", StringComparison.Ordinal), step + ": raw Windows message: " + text);
        Assert.False(text.Contains("   at ", StringComparison.Ordinal), step + ": stack trace: " + text);
    }

    private static string Picture(string folder)
    {
        Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, "page.png");
        using SKBitmap bitmap = new(64, 48);
        bitmap.Erase(SKColors.SteelBlue);
        using FileStream stream = File.Create(file);
        bitmap.Encode(stream, SKEncodedImageFormat.Png, 90);
        return file;
    }

    [Fact]
    public async Task DocumentsRefused_NewProfileSaveKneeboardPdfAndLogs_AskOrSayItPlainly()
    {
        string documents = Path.Combine(temp, "Documents", "JoyPro2");
        string profiles = Path.Combine(documents, "profiles");
        Directory.CreateDirectory(profiles);
        string existing = Path.Combine(profiles, "My profile.pr0file");
        File.WriteAllText(existing, "profile");
        JoyProLocations.Write(new LocationChoice { DocumentsFolder = documents });
        Lock(Path.Combine(temp, "Documents"));
        NoviceGuiTests.NoviceFakeEngine engine = new();
        MainWindowViewModel vm = new(engine, new AxisTuningFakeCapture(), loadPersistedUiSettings: false) { EnginePath = typeof(MainWindowViewModel).Assembly.Location };
        List<ConfirmRequest> asked = [];
        vm.ConfirmHandler = r =>
        {
            asked.Add(r);
            return Task.FromResult(false);
        };

        // New profile: asked before anything is written, the engine does not run. (The test run's own profiles folder
        // is not used here: the profiles go to Documents\JoyPro2\profiles as for a user.)
        string? profilesBefore = Environment.GetEnvironmentVariable(JoyProFolders.ProfilesVariable);
        Environment.SetEnvironmentVariable(JoyProFolders.ProfilesVariable, null);
        vm.ProfilePath = string.Empty;
        try
        {
            await vm.NewProfileCommand.ExecuteAsync(null);
        }
        finally
        {
            Environment.SetEnvironmentVariable(JoyProFolders.ProfilesVariable, profilesBefore);
        }
        Assert.Single(asked);
        Assert.Contains(profiles, asked[0].Message);
        Assert.Contains("no write permission", asked[0].Message);
        Assert.DoesNotContain(engine.Calls, c => c.Contains("new"));
        AssertPlain(vm.StatusText, "new profile");

        // Save into the refused folder: asked again (a save always checks), the engine does not run.
        vm.ProfilePath = existing;
        await vm.SaveProfileCommand.ExecuteAsync(null);
        Assert.Equal(2, asked.Count);
        Assert.DoesNotContain(engine.Calls, c => c.Contains("save"));
        AssertPlain(vm.StatusText, "save");

        // Kneeboard into a refused folder (any game): asked, a plain status, no engine run.
        vm.KneeboardToFolder = true;
        vm.KneeboardFolder = Path.Combine(temp, "Documents", "Kneeboard");
        (bool ok, string status) = await vm.WriteKneeboardAsync(null, "IL2Game");
        Assert.False(ok);
        Assert.Equal(3, asked.Count);
        Assert.Contains("Pick another folder for the kneeboard pages", status);
        Assert.DoesNotContain(engine.Calls, c => c.Contains("kneeboard"));

        // The layout pictures' PDF (Setup wizard > pictures) into the refused folder: plain words, the folder question once.
        string picture = Picture(Path.Combine(temp, "pictures"));
        string pdf = Path.Combine(temp, "Documents", "JoyPro2", "Layouts", "controls.pdf");
        string first = string.Empty;
        try
        {
            LayoutPicturesPdf.Write([new LayoutPicturesPdf.Page(picture, "Stick")], pdf, "Controls");
            Assert.Fail("the PDF was written into a refused folder");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            first = UiErrors.Text(ex);
        }
        Assert.Contains("JoyPro could not write to", first);
        Assert.Contains("no write permission", first);
        AssertPlain(first, "PDF");
        FolderProbe probe = Assert.Single(told);
        Assert.Equal("access-denied", probe.Problem);
        // The same folder again (a cache, a settings file written again and again): the same words, no second question.
        try
        {
            LayoutPicturesPdf.Write([new LayoutPicturesPdf.Page(picture, "Stick")], pdf, "Controls");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Assert.Equal(first, UiErrors.Text(ex));
        }
        Assert.Single(told);

        // A layout picture (PNG) saved there by the app: the same plain words.
        try
        {
            File.Copy(picture, Path.Combine(temp, "Documents", "JoyPro2", "Layouts", "stick.png"));
            Assert.Fail("the picture was copied into a refused folder");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AssertPlain(UiErrors.Text(ex), "PNG");
        }

        // The start check (every folder JoyPro writes, logs included) names the refused one and asks once.
        int before = asked.Count;
        vm.FolderChecker = () => JoyProFolders.CheckAll();
        Environment.SetEnvironmentVariable(JoyProFolders.ProfilesVariable, null);
        try
        {
            await vm.CheckJoyProFoldersAsync();
        }
        finally
        {
            Environment.SetEnvironmentVariable(JoyProFolders.ProfilesVariable, profilesBefore);
        }
        Assert.Equal(before + 1, asked.Count);
        Assert.Contains(profiles, asked[^1].Message);
        AssertPlain(asked[^1].Message, "start check");
    }

    [Fact]
    public async Task DataFolderRefused_StartCheckAsks_SettingsAndReportsFailQuietly_KneeboardElsewhereWorks()
    {
        string data = Lock(Path.Combine(temp, "data-locked"));
        Environment.SetEnvironmentVariable("JOYPRO_DATA_DIR", data);
        JoyProLocations.Reset();
        {
            NoviceGuiTests.NoviceFakeEngine engine = new();
            MainWindowViewModel vm = new(engine, new AxisTuningFakeCapture(), loadPersistedUiSettings: false) { EnginePath = typeof(MainWindowViewModel).Assembly.Location };
            List<ConfirmRequest> asked = [];
            vm.ConfirmHandler = r =>
            {
                asked.Add(r);
                return Task.FromResult(false);
            };
            vm.FolderChecker = () => JoyProFolders.CheckAll();
            Assert.False(await vm.CheckJoyProFoldersAsync());
            ConfirmRequest question = Assert.Single(asked);
            Assert.Contains(data, question.Message);
            Assert.Contains("Use the suggested folder", question.ConfirmLabel);
            AssertPlain(question.Message, "start check");

            // Settings and crash reports in the refused folder: nothing thrown, the folder question once.
            ExportSettingsStore.Save(Path.Combine(data, "export-settings.json"), new ExportSettings());
            Assert.Single(told);
            Assert.Equal(string.Empty, CrashReporter.Write(new InvalidOperationException("test"), "test"));
            Assert.Single(told);

            // The kneeboard into a writable folder still works (the engine runs).
            string profile = Path.Combine(temp, "profiles-ok", "My profile.pr0file");
            Directory.CreateDirectory(Path.GetDirectoryName(profile)!);
            File.WriteAllText(profile, "profile");
            vm.ProfilePath = profile;
            vm.KneeboardToFolder = true;
            vm.KneeboardFolder = Path.Combine(temp, "Kneeboard-ok");
            await vm.WriteKneeboardAsync(null, "StarCitizen");
            Assert.Contains(engine.Calls, c => c.Contains("kneeboard") && c.Contains("StarCitizen"));
        }
    }
}
