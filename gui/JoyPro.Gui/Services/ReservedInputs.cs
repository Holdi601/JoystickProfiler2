using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using JoyPro.Gui.Localization;
using JoyPro.Logging;

namespace JoyPro.Gui.Services;

// An input another program listens to (docs/reserved-inputs.md): the device as the profile names it, the input's token
// ("JOY_BTN17"), the program's name, what the program does with it ("" = not known) and whether the virtual joystick passes
// it on to the game all the same. Owner: the relation of the open profile that binds it for that program itself
// (OpenKneeboard), so it is freed there; FromProfile: only that bind reserves it, it is not in the PC's list.
public sealed record ReservedInput(string Device, string Input, string Program, string Action = "", bool Forward = false, string Owner = "", bool FromProfile = false)
{
    // The program in the app's language ("Other program" is the engine's word for "no name given").
    public string ProgramName => ReservedInputs.ShownProgram(Program);

    // In a sentence: "reserved for OpenKneeboard", "reserved for another program".
    public string ProgramInText => IsOther ? T("another program") : Program;

    private bool IsOther => string.Equals(Program, ReservedInputs.OtherProgram, StringComparison.OrdinalIgnoreCase);
}

// The list <data>\reserved-inputs.json for the pages. Only read here: the engine (devices reserve set / remove) writes it,
// with a copy of a damaged file and as one step beside other JoyPro processes.
public static class ReservedInputs
{
    public const string FileName = "reserved-inputs.json";
    public const string OtherProgram = "Other program";

    public static string FilePath => Path.Combine(JoyProDataFolder.Root(), FileName);

    public static string ShownProgram(string program) =>
        string.Equals(program, OtherProgram, StringComparison.OrdinalIgnoreCase) ? T("Other program") : program;

    // The name as it is stored: the quick choice in the app's language is the engine's "Other program".
    public static string StoredProgram(string? shown)
    {
        string text = (shown ?? string.Empty).Trim();
        return text.Length == 0 || string.Equals(text, T("Other program"), StringComparison.CurrentCultureIgnoreCase) ? OtherProgram : text;
    }

    // The buttons the open profile binds for another program (engine binds list, "ReservedByProfile").
    public static List<ReservedInput> FromProfile(JsonElement root)
    {
        List<ReservedInput> items = [];
        if (!root.TryGetProperty("ReservedByProfile", out JsonElement list) || list.ValueKind != JsonValueKind.Array)
            return items;
        foreach (JsonElement item in list.EnumerateArray().Where(i => i.ValueKind == JsonValueKind.Object))
        {
            string Text(string name) => item.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? (value.GetString() ?? string.Empty).Trim() : string.Empty;
            string owner = item.TryGetProperty("Relations", out JsonElement names) && names.ValueKind == JsonValueKind.Array
                ? names.EnumerateArray().Where(n => n.ValueKind == JsonValueKind.String).Select(n => n.GetString() ?? string.Empty).FirstOrDefault() ?? string.Empty
                : string.Empty;
            if (Text("Device").Length > 0 && Text("Input").Length > 0 && owner.Length > 0)
                items.Add(new ReservedInput(Text("Device"), Text("Input"), Text("Program"), Owner: owner, FromProfile: true));
        }
        return items;
    }

    // The PC's list and the open profile's own: an input on both stays one line, with the relation that binds it.
    public static IReadOnlyList<ReservedInput> Join(IReadOnlyList<ReservedInput> list, IReadOnlyList<ReservedInput> profile, Func<string, string, bool> sameDevice)
    {
        bool Same(ReservedInput a, ReservedInput b) => string.Equals(a.Input, b.Input, StringComparison.OrdinalIgnoreCase) && sameDevice(a.Device, b.Device);
        return list.Select(i => profile.FirstOrDefault(p => Same(i, p) && string.Equals(i.Program, p.Program, StringComparison.OrdinalIgnoreCase)) is { } own ? i with { Owner = own.Owner } : i)
            .Concat(profile.Where(p => !list.Any(i => Same(i, p)))).ToList();
    }

    // A missing, locked or damaged list is an empty one (the engine says so where it matters).
    public static IReadOnlyList<ReservedInput> Read()
    {
        try
        {
            string path = FilePath;
            if (!File.Exists(path))
                return [];
            using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using JsonDocument doc = JsonDocument.Parse(stream);
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("Reserved", out JsonElement list) || list.ValueKind != JsonValueKind.Array)
                return [];
            List<ReservedInput> items = [];
            foreach (JsonElement item in list.EnumerateArray().Where(i => i.ValueKind == JsonValueKind.Object))
            {
                string Text(string name) => item.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? (value.GetString() ?? string.Empty).Trim() : string.Empty;
                string device = Text("Device"), input = Text("Input"), program = Text("Program");
                if (device.Length > 0 && input.Length > 0)
                    items.Add(new ReservedInput(device, input, program.Length > 0 ? program : OtherProgram, Text("Action"),
                        item.TryGetProperty("Forward", out JsonElement forward) && forward.ValueKind == JsonValueKind.True));
            }
            return items;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            JoyProLog.Warn("Reserved", "The list of reserved inputs could not be read", ex);
            return [];
        }
    }
}
