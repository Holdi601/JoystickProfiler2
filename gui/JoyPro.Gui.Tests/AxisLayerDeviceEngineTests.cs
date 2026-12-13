using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using Xunit;

namespace JoyPro.Gui.Tests;

// The device axis curve and the detent calibration are kept per device axis ("<device>|<axis>"): renaming the device
// (devices exchange) moves both, removing it (devices remove) takes both away. The real engine on a profile in a test
// folder (never the user's data).
[SupportedOSPlatform("windows")]
public sealed class AxisLayerDeviceEngineTests
{
    private const string OldStick = "Calib Stick {EEEEEEEE-0000-0000-0000-000000000001}";
    private const string NewStick = "Calib Stick {EEEEEEEE-0000-0000-0000-000000000002}";

    [Fact]
    public void Rename_MovesCurveAndCalibration_Remove_TakesBoth()
    {
        string engine = DeviceRemoveModifierTests.EnginePath();
        string folder = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "axis-layer-device-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string profile = Path.Combine(folder, "calib.pr0file");
        try
        {
            Run(engine, folder, profile, "relations", "add", "Thrust", "--axis", "--node", "DCS:cal_1:F-16C_50", "--device", OldStick, "--input", "JOY_Z");
            Run(engine, folder, profile, "devices", "axis-curve", "set", OldStick, "JOY_Z", "--deadzone", "0.1");
            Run(engine, folder, profile, "binds", "detent", "calibrate", "Thrust", "--idle", "0.05", "--detent", "0.8");

            // Rename (exchange): the curve and the calibration go with the binds to the new name.
            Run(engine, folder, profile, "devices", "exchange", OldStick, NewStick);
            string curves = Run(engine, folder, profile, "devices", "axis-curve", "list");
            Assert.Contains(NewStick + " / JOY_Z: inv=0;sl=0;dz=0.1", curves);
            Assert.DoesNotContain(OldStick, curves);
            string detent = Run(engine, folder, profile, "binds", "detent", "show", "Thrust");
            Assert.Contains("idle=0.05;det=0.8", detent);

            // Remove: both leave the profile with the device.
            string removed = Run(engine, folder, profile, "devices", "remove", NewStick, "--confirm", "false");
            Assert.Contains("Removed Device Axis Curves: 1", removed);
            Assert.Contains("Removed Detent Calibrations: 1", removed);
            Assert.Contains("No device axis curves.", Run(engine, folder, profile, "devices", "axis-curve", "list"));
        }
        finally
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    private static string Run(string engine, string folder, string profile, params string[] args)
    {
        ProcessStartInfo info = new(engine)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(engine)!
        };
        foreach (string arg in new[] { "--profile", profile, "--remap-missing-devices", "false", "--text" })
            info.ArgumentList.Add(arg);
        foreach (string arg in args)
            info.ArgumentList.Add(arg);
        string devices = Path.Combine(folder, "devices.tsv");
        if (!File.Exists(devices))
            File.WriteAllText(devices, string.Empty);
        info.Environment["JOYPRO_DATA_DIR"] = Path.Combine(folder, "data");
        info.Environment["JOYPRO_LOG_DIR"] = Path.Combine(folder, "logs");
        info.Environment["JOYPRO_INSTALL_DETECTION"] = "off";
        info.Environment["JOYPRO_NO_INTERNET_PICTURES"] = "1";
        info.Environment["JOYPRO_FAKE_DEVICES"] = devices;
        using Process process = Process.Start(info)!;
        Task<string> stderr = process.StandardError.ReadToEndAsync();
        string stdout = process.StandardOutput.ReadToEnd();
        Assert.True(process.WaitForExit(120000), "engine " + string.Join(" ", args) + " did not finish.");
        Assert.True(process.ExitCode == 0, "engine " + string.Join(" ", args) + ": " + stdout + stderr.Result);
        return stdout;
    }
}
