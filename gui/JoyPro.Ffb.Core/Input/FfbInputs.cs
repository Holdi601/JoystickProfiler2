using System.Globalization;
using System.Text.RegularExpressions;
using JoyPro.Ffb.Core.Output;

namespace JoyPro.Ffb.Core.Input;

/// <summary>Buttons, hat switches and the force feedback stick's own position for the input nodes of a graph.</summary>
/// <remarks>
/// Devices are named as JoyPro's "press the button now" capture names them ("Name {instance guid}", or just the name);
/// "" means the force feedback device itself. <see cref="Poll"/> is called once per tick, before the graph, on the force
/// loop thread; the Try methods then answer from that snapshot. A device that is missing reads as released / centred
/// (false), never as pressed.
/// </remarks>
public interface IFfbInputs
{
    /// <summary>Reads every device the graph asked for once (called by the runtime before each evaluation).</summary>
    void Poll();

    /// <summary>Whether a button or hat direction is held. False when the device or the input is unknown.</summary>
    bool TryGetButton(string device, FfbInputRef input, out bool pressed);

    /// <summary>The stick position on an axis, -1..1, as DirectInput reports it: right and pulled back (towards the pilot)
    /// are positive, which is JoyPro's force convention. The force invert of the device does not apply to positions.
    /// False while it cannot be read (e.g. the force feedback device is not acquired).</summary>
    bool TryGetStick(string device, FfbAxis axis, out double position);
}

/// <summary>What an input node reads: a button (0-based) or a hat direction.</summary>
public enum FfbInputKind
{
    None,
    Button,
    Hat,

    /// <summary>A key of the keyboard (Index = virtual key code); device "Keyboard".</summary>
    Key
}

public enum FfbHatDirection
{
    Up = 0,
    UpRight = 4500,
    Right = 9000,
    DownRight = 13500,
    Down = 18000,
    DownLeft = 22500,
    Left = 27000,
    UpLeft = 31500
}

/// <summary>A parsed input name in JoyPro's (DCS) notation: "JOY_BTN5" (button 5 = index 4), "JOY_BTN_POV1_U" (hat 1 up);
/// or a key by the name JoyPro's key capture gives it ("F9", "CapsLock", "NumPad0").</summary>
public readonly record struct FfbInputRef(FfbInputKind Kind, int Index, FfbHatDirection Direction = FfbHatDirection.Up)
{
    public static readonly FfbInputRef None = default;

    private static readonly Regex ButtonPattern = new(@"^JOY_BTN(\d{1,3})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex HatPattern = new(@"^JOY_BTN_POV(\d)_(U|UR|R|DR|D|DL|L|UL)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public bool IsNone => Kind == FfbInputKind.None;

    /// <summary>"JOY_BTN5", "JOY_BTN_POV1_U"; anything else (also "") is <see cref="None"/>.</summary>
    public static FfbInputRef Parse(string? text)
    {
        var value = (text ?? "").Trim();
        var button = ButtonPattern.Match(value);
        if (button.Success && int.TryParse(button.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) && number is >= 1 and <= 128)
            return new FfbInputRef(FfbInputKind.Button, number - 1);
        var hat = HatPattern.Match(value);
        if (hat.Success && int.TryParse(hat.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var pov) && pov is >= 1 and <= 4)
            return new FfbInputRef(FfbInputKind.Hat, pov - 1, hat.Groups[2].Value.ToUpperInvariant() switch
            {
                "UR" => FfbHatDirection.UpRight,
                "R" => FfbHatDirection.Right,
                "DR" => FfbHatDirection.DownRight,
                "D" => FfbHatDirection.Down,
                "DL" => FfbHatDirection.DownLeft,
                "L" => FfbHatDirection.Left,
                "UL" => FfbHatDirection.UpLeft,
                _ => FfbHatDirection.Up
            });
        if (Keys.TryGetValue(value, out var key))
            return new FfbInputRef(FfbInputKind.Key, key);
        return None;
    }

    public override string ToString() => Kind switch
    {
        FfbInputKind.Button => "JOY_BTN" + (Index + 1).ToString(CultureInfo.InvariantCulture),
        FfbInputKind.Hat => "JOY_BTN_POV" + (Index + 1).ToString(CultureInfo.InvariantCulture) + "_" + Direction switch
        {
            FfbHatDirection.UpRight => "UR",
            FfbHatDirection.Right => "R",
            FfbHatDirection.DownRight => "DR",
            FfbHatDirection.Down => "D",
            FfbHatDirection.DownLeft => "DL",
            FfbHatDirection.Left => "L",
            FfbHatDirection.UpLeft => "UL",
            _ => "U"
        },
        FfbInputKind.Key => KeyName(Index),
        _ => ""
    };

    /// <summary>Key names -> virtual key codes; the same names as the GUI's capture (JoystickCaptureService).</summary>
    public static IReadOnlyDictionary<string, int> Keys { get; } = KeyNames();

    private static string KeyName(int key)
    {
        foreach (var pair in Keys)
        {
            if (pair.Value == key)
                return pair.Key;
        }

        return "";
    }

    private static Dictionary<string, int> KeyNames()
    {
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["LShift"] = 0xA0, ["RShift"] = 0xA1, ["LCtrl"] = 0xA2, ["RCtrl"] = 0xA3, ["LAlt"] = 0xA4, ["RAlt"] = 0xA5,
            ["Space"] = 0x20, ["Tab"] = 0x09, ["Enter"] = 0x0D, ["Backspace"] = 0x08, ["Escape"] = 0x1B, ["CapsLock"] = 0x14,
            ["Left"] = 0x25, ["Up"] = 0x26, ["Right"] = 0x27, ["Down"] = 0x28, ["PageUp"] = 0x21, ["PageDown"] = 0x22, ["End"] = 0x23,
            ["Home"] = 0x24, ["Insert"] = 0x2D, ["Delete"] = 0x2E,
            ["Multiply"] = 0x6A, ["Add"] = 0x6B, ["Subtract"] = 0x6D, ["Decimal"] = 0x6E, ["Divide"] = 0x6F,
            ["Semicolon"] = 0xBA, ["Equals"] = 0xBB, ["Comma"] = 0xBC, ["Minus"] = 0xBD, ["Period"] = 0xBE, ["Slash"] = 0xBF,
            ["Grave"] = 0xC0, ["LBracket"] = 0xDB, ["Backslash"] = 0xDC, ["RBracket"] = 0xDD, ["Apostrophe"] = 0xDE
        };
        for (var i = 0; i < 26; i++)
            map[((char)('A' + i)).ToString()] = 0x41 + i;
        for (var i = 0; i < 10; i++)
        {
            map["D" + i.ToString(CultureInfo.InvariantCulture)] = 0x30 + i;
            map["NumPad" + i.ToString(CultureInfo.InvariantCulture)] = 0x60 + i;
        }

        for (var i = 1; i <= 24; i++)
            map["F" + i.ToString(CultureInfo.InvariantCulture)] = 0x6F + i;
        return map;
    }

    /// <summary>Whether a hat at <paramref name="hundredths"/> of a degree (DirectInput POV; -1 or &gt;= 36000 = centred)
    /// counts as this direction. A straight direction also matches its two diagonals (a trim hat pressed slightly off
    /// still trims), a diagonal only itself.</summary>
    public bool HatMatches(int hundredths)
    {
        if (Kind != FfbInputKind.Hat || hundredths < 0 || hundredths >= 36000)
            return false;
        var target = (int)Direction;
        var distance = Math.Abs(hundredths - target) % 36000;
        if (distance > 18000)
            distance = 36000 - distance;
        var straight = target % 9000 == 0;
        return distance <= (straight ? 4500 : 2250);
    }
}

/// <summary>Matches a device setting ("Name {guid}", "{guid}", "Name") against a device's instance guid and names.</summary>
public static class FfbDeviceMatch
{
    private static readonly Regex GuidPattern = new(@"\{?([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})\}?", RegexOptions.CultureInvariant);

    /// <summary>The instance guid inside a device setting, if it names one.</summary>
    public static Guid? GuidOf(string? setting)
    {
        var match = GuidPattern.Match(setting ?? "");
        return match.Success && Guid.TryParse(match.Groups[1].Value, out var guid) ? guid : null;
    }

    /// <summary>The name part of "Name {guid}" (or the whole text).</summary>
    public static string NameOf(string? setting)
    {
        var text = setting ?? "";
        var match = GuidPattern.Match(text);
        return (match.Success ? text.Remove(match.Index, match.Length) : text).Trim();
    }

    /// <summary>True when the setting names this device: by guid when it has one, else by instance or product name.</summary>
    public static bool Matches(string? setting, Guid instance, string instanceName, string productName)
    {
        if (GuidOf(setting) is { } guid)
            return guid == instance;
        var name = NameOf(setting);
        return name.Length > 0 &&
               (string.Equals(name, instanceName, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, productName, StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>Inputs for tests and the editor preview: values set by hand.</summary>
public sealed class FakeFfbInputs : IFfbInputs
{
    private readonly Dictionary<(string, string), bool> _buttons = new();
    private readonly Dictionary<(string, FfbAxis), double> _stick = new();

    public int Polls { get; private set; }

    public void Poll() => Polls++;

    public void SetButton(string device, string input, bool pressed) => _buttons[(device, FfbInputRef.Parse(input).ToString())] = pressed;

    public void SetStick(string device, FfbAxis axis, double position) => _stick[(device, axis)] = position;

    public void ClearStick() => _stick.Clear();

    public bool TryGetButton(string device, FfbInputRef input, out bool pressed)
    {
        pressed = false;
        if (input.IsNone || !_buttons.TryGetValue((device, input.ToString()), out var value))
            return false;
        pressed = value;
        return true;
    }

    public bool TryGetStick(string device, FfbAxis axis, out double position) => _stick.TryGetValue((device, axis), out position);
}
