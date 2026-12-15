using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using JoyPro.Logging;
using Microsoft.Win32;

namespace JoyPro.Gui.Services;

// Who sent a report, without saying who (the Reports page, docs/logging.md "The Reports page"): the reporter key is
// lowercase hex of HMAC-SHA256(key = Windows' MachineGuid, message = "JoyPro2 reports v1"). It is the same on this PC
// after a reinstall of JoyPro (so the relay still knows the reports sent before), it cannot be turned back into the
// MachineGuid, and the MachineGuid itself is never sent or stored. Without a readable MachineGuid a random 32-byte key
// is made once and kept in <data>\Reports\reporter.json. The key goes only to the report relay (HTTPS, header
// x-joypro-reporter), which keeps only a salted hash of it (tools/report-relay/SETUP.md).
public static class ReporterIdentity
{
    public const string Message = "JoyPro2 reports v1"; // nonloc: HMAC message, never translated
    public const string Header = "x-joypro-reporter";

    private static readonly object Gate = new();
    private static string? cached;

    // Tests: the MachineGuid ("" or null: none readable, the random key of reporter.json is used). Under the test sandbox
    // without an override the registry is never read either.
    internal static Func<string?>? MachineGuidOverride { get; set; }

    // Tests: the registry is never read (TestEnvironment sets it for the whole test run).
    internal static bool BlockRegistry { get; set; }

    public static string FallbackFile => Path.Combine(AutoReports.ReportsFolder, "reporter.json");

    // The key (computed once per run). Never throws: without any key it is empty and the header is left out.
    public static string Key()
    {
        lock (Gate)
        {
            if (cached != null)
                return cached;
            try
            {
                string? guid = MachineGuidOverride != null ? MachineGuidOverride() : UserFolders.IsSandboxed || BlockRegistry ? null : ReadMachineGuid();
                cached = !string.IsNullOrWhiteSpace(guid) ? Derive(Encoding.UTF8.GetBytes(guid.Trim())) : Derive(FallbackKey());
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or CryptographicException)
            {
                JoyProLog.Warn("Report", "The reporter key could not be made: " + ex.Message);
                cached = string.Empty;
            }
            return cached;
        }
    }

    // HMAC-SHA256(key, "JoyPro2 reports v1") as 64 lowercase hex digits.
    internal static string Derive(byte[] key) => Convert.ToHexString(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(Message))).ToLowerInvariant();

    internal static string Derive(string machineGuid) => Derive(Encoding.UTF8.GetBytes(machineGuid.Trim()));

    // Tests: the next Key() computes again (another guid, another data folder).
    internal static void Reset()
    {
        lock (Gate)
            cached = null;
    }

    private static string? ReadMachineGuid()
    {
        try
        {
            // (the 64-bit view: a 32-bit process would read the redirected key, which has no MachineGuid)
            using RegistryKey root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default);
            using RegistryKey? crypto = root.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
            return crypto?.GetValue("MachineGuid") as string;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException or PlatformNotSupportedException)
        {
            return null;
        }
    }

    // The random key of reporter.json (made once: { "key": "<base64 of 32 bytes>" }).
    private static byte[] FallbackKey()
    {
        string file = FallbackFile;
        if (File.Exists(file))
        {
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(file));
            if (doc.RootElement.TryGetProperty("key", out JsonElement value) && value.ValueKind == JsonValueKind.String)
            {
                try
                {
                    byte[] bytes = Convert.FromBase64String(value.GetString() ?? string.Empty);
                    if (bytes.Length >= 16)
                        return bytes;
                }
                catch (FormatException)
                {
                }
            }
        }
        byte[] key = RandomNumberGenerator.GetBytes(32);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, JsonSerializer.Serialize(new { key = Convert.ToBase64String(key) }), new UTF8Encoding(false));
        return key;
    }
}
