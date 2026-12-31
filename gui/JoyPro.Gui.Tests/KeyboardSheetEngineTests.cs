using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using Xunit;

namespace JoyPro.Gui.Tests;

// The cheat sheets and kneeboard pages of the keyboard and the mouse with the real engine and a profile of F-16C
// commands on keys: only made when asked for. JOYPRO_KEYBOARD_RENDER_OUT keeps the pictures.
public sealed class KeyboardSheetEngineTests
{
    private const string Stick = "Test Stick {11111111-2222-3333-4444-555555555555}";

    [Fact]
    public async Task KeyboardAndMousePagesOnlyWhenAskedFor()
    {
        string? engine = DuplicateFixture.EnginePath();
        if (engine == null)
            return;
        string root = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "keyboardsheet-" + Guid.NewGuid().ToString("N"));
        string? keep = Environment.GetEnvironmentVariable("JOYPRO_KEYBOARD_RENDER_OUT");
        Directory.CreateDirectory(root);
        try
        {
            string profile = Path.Combine(root, "Keys.pr0file");
            File.WriteAllText(profile, Profile(engine));

            // The stick has no layout file, and nobody asked for the keyboard: nothing to draw, as before.
            string plain = await RunAsync(engine, root, profile, false, "layout", "render", "--path", Path.Combine(root, "plain"), "--game", "DCS", "--plane", "F-16C_50", "--skip-missing-layouts", "true");
            Assert.Empty(Pictures(root, "plain"));
            Assert.DoesNotContain("Keyboard", plain, StringComparison.Ordinal);

            await RunAsync(engine, root, profile, "layout", "render", "--path", Path.Combine(root, "sheets"), "--device", "Keyboard", "--device", "Mouse", "--game", "DCS", "--plane", "F-16C_50", "--style", "light", "--keyboard-labels", "de");
            await RunAsync(engine, root, profile, "layout", "render", "--path", Path.Combine(root, "sheets-dark-tkl"), "--device", "Keyboard", "--game", "DCS", "--plane", "F-16C_50", "--style", "dark", "--keyboard-size", "tkl", "--keyboard-labels", "us");
            List<string> sheets = Pictures(root, "sheets");
            Assert.Contains(sheets, f => Path.GetFileName(f).Contains("Keyboard", StringComparison.Ordinal));
            Assert.Contains(sheets, f => Path.GetFileName(f).Contains("Mouse", StringComparison.Ordinal));
            Assert.All(sheets, IsAPicture);

            foreach (string page in new[] { "list", "portrait" })
            {
                await RunAsync(engine, root, profile, "layout", "kneeboard", "--target", "folder", "--folder", Path.Combine(root, "knee-" + page), "--game", "DCS", "--plane", "F-16C_50", "--device", "Keyboard", "--device", "Mouse", "--page", page, "--keyboard-labels", "de");
                Assert.Equal(2, Pictures(root, "knee-" + page).Count(f => !Path.GetFileName(f).Contains("_p", StringComparison.Ordinal)));
            }
            await RunAsync(engine, root, profile, "layout", "kneeboard", "--target", "folder", "--folder", Path.Combine(root, "knee-default"), "--game", "DCS", "--plane", "F-16C_50");
            Assert.DoesNotContain(Pictures(root, "knee-default"), f => f.Contains("Keyboard", StringComparison.Ordinal));

            string wrong = await RunAsync(engine, root, profile, false, "layout", "render", "--path", Path.Combine(root, "wrong"), "--device", "Keyboard", "--keyboard-size", "huge");
            Assert.Contains("--keyboard-size", wrong, StringComparison.Ordinal);
        }
        finally
        {
            if (!string.IsNullOrWhiteSpace(keep))
                foreach (string file in Directory.GetFiles(root, "*.png", SearchOption.AllDirectories))
                    File.Copy(file, Path.Combine(keep, "engine-" + Path.GetRelativePath(root, file).Replace('\\', '-')), true);
            Directory.Delete(root, true);
        }
    }

    private static void IsAPicture(string file)
    {
        // Width and height of the PNG's header.
        byte[] head = File.ReadAllBytes(file)[..24];
        int width = BinaryPrimitives.ReadInt32BigEndian(head.AsSpan(16)), height = BinaryPrimitives.ReadInt32BigEndian(head.AsSpan(20));
        Assert.True(width > 1000 && height > 300, file + " " + width + "x" + height);
    }

    private static List<string> Pictures(string root, string folder) =>
        Directory.Exists(Path.Combine(root, folder)) ? [.. Directory.GetFiles(Path.Combine(root, folder), "*.png", SearchOption.AllDirectories)] : [];

    private static Task<string> RunAsync(string engine, string root, string profile, params string[] command) => RunAsync(engine, root, profile, true, command);

    private static async Task<string> RunAsync(string engine, string root, string profile, bool works, params string[] command)
    {
        string[] args = ["--profile", profile, "--status", "false", "--benchmark", "false", "--load-corrections", "false", .. command];
        EngineCommandResult result = await new EngineCliClient().RunProcessAsync(engine, args, new EngineRunOptions { Environment = DuplicateFixture.Environment(root) }, CancellationToken.None);
        Assert.True(result.ExitCode == 0 == works, string.Join(" ", command) + ": " + result.StandardError + result.StandardOutput);
        return result.StandardOutput + result.StandardError;
    }

    // Keys in DCS's spelling and in others, layers with Shift and Ctrl, the mouse and a stick, with the F-16C's own commands.
    private static string Profile(string engine)
    {
        string list = File.ReadAllText(Path.Combine(Path.GetDirectoryName(engine)!, "DB", "DCS", "F-16C_50.html"));
        Queue<(string Id, string Title)> commands = new(Regex.Matches(list, "<tr>(.*?)</tr>", RegexOptions.Singleline)
            .Select(r => Regex.Matches(r.Value, "<td.*?>(.*?)</td>", RegexOptions.Singleline).Select(c => Regex.Replace(c.Groups[1].Value, "<.*?>", "").Trim()).ToList())
            .Where(c => c.Count == 4 && c[3].StartsWith("d3", StringComparison.Ordinal) && (c[2].Contains("Stick", StringComparison.Ordinal) || c[2].Contains("Throttle", StringComparison.Ordinal) || c[2].Contains("ICP", StringComparison.Ordinal)))
            .Select(c => (c[3], c[1])).DistinctBy(c => c.Item1).DistinctBy(c => c.Item2));
        List<(string Device, string Input, string? Modifier)> inputs = [];
        foreach (string key in "1 2 3 4 5 Q W E R T A S D F G Y U I H J SPACE Enter Tab F1 F2 F3 F4 F9 Num1 Num5 NumberPad8 Num+ Home PageUp Up Down Left Right".Split(' '))
            inputs.Add(("Keyboard", key, null));
        foreach (string key in "Q W E R T A S D F1 F2".Split(' '))
            inputs.Add(("Keyboard", key, "LShift"));
        inputs.Add(("Keyboard", "T", "LCtrl"));
        inputs.Add(("Keyboard", "G", "LCtrl"));
        foreach (string button in "MOUSE_BTN3 MOUSE_BTN4 MOUSE_WHEEL_UP MOUSE_WHEEL_DOWN".Split(' '))
            inputs.Add(("Mouse", button, null));
        inputs.Add((Stick, "JOY_BTN1", null));
        Dictionary<string, object> relations = [], binds = [];
        foreach ((string device, string input, string? modifier) in inputs)
        {
            (string id, string title) = commands.Dequeue();
            relations[title] = new { NAME = title, ISAXIS = false, Groups = Array.Empty<string>(), NODES = new[] { new { ID = id, Game = "DCS", AIRCRAFT = new Dictionary<string, bool> { ["F-16C_50"] = true } } } };
            binds[title] = new { Joystick = device, JButton = input, JAxis = "", AllReformers = modifier == null ? [] : new[] { modifier + "§Keyboard§" + modifier } };
        }
        return JsonSerializer.Serialize(new { Relations = relations, Binds = binds });
    }
}
