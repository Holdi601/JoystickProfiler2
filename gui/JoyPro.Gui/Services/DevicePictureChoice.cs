using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace JoyPro.Gui.Services;

// Which picture of a device model the user wants to see (docs/device-reference.md "Your choice of picture"): JoyPro's
// drawing, the maker's original picture or his own picture. Picked in the picture bar (DevicePictureBar: the setup
// wizard, the Layout page, Bind on the picture, the layout window, the device cards, the HUD designer) or in the Layout
// page's picture strip; every place shows the same from then on. Kept per model id in
// <data>\DeviceReference\picture-mode.json, never in the profile (nothing to undo there). No entry = JoyPro picks.
// (2.7.7) A device of several of the same name (DeviceTwins: two "MOZA AB9 FFB Base", three SimHub bridges) has its own
// choice under "@<device>"; the model's choice is its default.
public static class DevicePictureChoice
{
    public const string Drawing = "drawing";
    public const string Photo = "photo";
    public const string Own = "own";

    private static readonly object Gate = new();

    // Who follows a change (the main window: device cards, HUD, Layout page), held weakly: a view model the tests leave
    // behind is not kept alive by this static list.
    private static readonly List<WeakReference<object>> Owners = [];
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, Action<string>> Handlers = new();

    // handler(model id) after a choice changed, as long as owner lives.
    public static void Listen(object owner, Action<string> handler)
    {
        lock (Gate)
        {
            Owners.RemoveAll(o => !o.TryGetTarget(out _));
            Handlers.AddOrUpdate(owner, handler);
            Owners.Add(new WeakReference<object>(owner));
        }
    }

    private static void Raise(string modelId)
    {
        List<Action<string>> handlers = [];
        lock (Gate)
        {
            foreach (WeakReference<object> owner in Owners)
            {
                if (owner.TryGetTarget(out object? target) && Handlers.TryGetValue(target, out Action<string>? handler))
                    handlers.Add(handler);
            }
        }
        foreach (Action<string> handler in handlers)
            handler(modelId);
    }

    public static string File() => Path.Combine(DeviceReferenceService.DataFolder(), "picture-mode.json");

    // drawing, photo, own; empty = none picked.
    public static string ModeOf(string? modelId, string? device = null)
    {
        if (string.IsNullOrWhiteSpace(modelId))
            return string.Empty;
        Dictionary<string, string> modes = Read();
        if (InstanceKey(device) is { } key && modes.TryGetValue(key, out string? own) && IsMode(own))
            return own;
        return modes.TryGetValue(modelId.Trim(), out string? mode) && IsMode(mode) ? mode : string.Empty;
    }

    // The key of a device's own choice: only for a device of several of the same name.
    private static string? InstanceKey(string? device) =>
        !string.IsNullOrWhiteSpace(device) && DeviceTwins.IsTwin(device) ? "@" + device.Trim() : null;

    public static void Set(string? modelId, string mode, string? device = null)
    {
        if (string.IsNullOrWhiteSpace(modelId) || !IsMode(mode))
            return;
        string key = InstanceKey(device) ?? modelId.Trim();
        lock (Gate)
        {
            Dictionary<string, string> modes = Read();
            if (modes.TryGetValue(key, out string? old) && old == mode)
                return;
            modes[key] = mode;
            try
            {
                string file = File();
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                System.IO.File.WriteAllText(file, JsonSerializer.Serialize(modes.OrderBy(m => m.Key, StringComparer.OrdinalIgnoreCase).ToDictionary(m => m.Key, m => m.Value),
                    new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                JoyPro.Gui.Services.UiErrors.Note(ex);
                JoyPro.Logging.JoyProLog.Warn("Layout", "The picture choice could not be kept: " + ex.Message);
                return;
            }
        }
        JoyPro.Logging.JoyProLog.Info("Layout", "Picture of " + (key.StartsWith('@') ? key[1..] + " (" + modelId.Trim() + ")" : key) + ": " + mode);
        Raise(modelId.Trim());
    }

    // The choice a picture of the Layout page's strip stands for: your photo, the maker's photo, else a drawing.
    public static string ModeOfKind(string kind) => kind switch
    {
        "user" => Own,
        "vendor" => Photo,
        _ => Drawing
    };

    public static bool IsMode(string? mode) => mode is Drawing or Photo or Own;

    private static Dictionary<string, string> Read()
    {
        try
        {
            string file = File();
            if (!System.IO.File.Exists(file))
                return new(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string>? read = JsonSerializer.Deserialize<Dictionary<string, string>>(System.IO.File.ReadAllText(file, Encoding.UTF8));
            return read == null ? new(StringComparer.OrdinalIgnoreCase) : new(read, StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new(StringComparer.OrdinalIgnoreCase);
        }
    }
}
