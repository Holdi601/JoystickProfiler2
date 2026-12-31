using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;
using JoyPro.DeviceReference;
using JoyPro.Engine;
using JoyPro.Engine.Games;
using JoyPro.Logging;

namespace JoyPro.Gui.Services;

// A key (DirectInput name of its place, "LeftControl") or mouse button ("MOUSE_BTN4") going down or up. A wheel step
// only goes down.
public readonly record struct KeyMouseEvent(string Input, bool Down)
{
    public bool IsMouse => Input.StartsWith("MOUSE_", StringComparison.Ordinal);
    public bool IsWheel => Input is "MOUSE_WHEEL_UP" or "MOUSE_WHEEL_DOWN";
    // Takes back a "down" nobody pressed: the left Ctrl some layouts add to AltGr.
    public bool TakesBack { get; init; }
}

// The key and mouse events of Windows while a recording runs.
public interface IKeyMouseSource : IDisposable
{
    bool TryRead(out KeyMouseEvent keyEvent);
}

// What a recording makes of key and mouse events (docs/keyboard-and-mouse.md "Record"): the first key or button that goes
// down after the recording armed, with the Ctrl, Shift and Alt keys held then; one of those alone when it is let go.
// A key that was down before is no press.
internal sealed class KeyPressTracker(bool combinations, Func<bool>? keysCount, Func<string, bool>? mouseCounts)
{
    private static readonly string[] Modifiers = ["LeftControl", "RightControl", "LeftShift", "RightShift", "LeftAlt", "RightAlt"];
    private readonly HashSet<string> down = new(StringComparer.Ordinal);
    // The modifier keys pressed since the recording armed, in the order they went down.
    private readonly List<string> held = [];

    public static bool IsModifier(string key) => Modifiers.Contains(key, StringComparer.Ordinal);

    public (string Device, string Input, IReadOnlyList<string> Modifiers)? Feed(KeyMouseEvent e, bool armed)
    {
        if (e.TakesBack)
        {
            held.Remove(e.Input);
            return null;
        }
        if (!e.Down)
        {
            down.Remove(e.Input);
            bool alone = held.Remove(e.Input);
            return alone && armed && combinations && held.Count == 0 && Counts(e) ? (DeviceKinds.Keyboard, e.Input, []) : null;
        }
        // Windows repeats "down" while a key is held.
        if (!e.IsWheel && !down.Add(e.Input))
            return null;
        if (!armed || !Counts(e))
            return null;
        if (combinations && IsModifier(e.Input))
        {
            held.Add(e.Input);
            return null;
        }
        return (e.IsMouse ? DeviceKinds.Mouse : DeviceKinds.Keyboard, e.Input, held.ToList());
    }

    private bool Counts(KeyMouseEvent e) => e.IsMouse ? mouseCounts?.Invoke(e.Input) != false : keysCount?.Invoke() != false;
}

// Layouts with AltGr (German, French ...) can report a left Ctrl in the same instant as the right Alt key. Nobody presses
// two keys within one millisecond step: that Ctrl is not held.
internal sealed class AltGrFilter
{
    private int? ctrlDown;

    public bool TakesBackCtrl(KeyMouseEvent e, int time)
    {
        bool takesBack = e is { Down: true, Input: "RightAlt" } && ctrlDown == time;
        ctrlDown = e is { Down: true, Input: "LeftControl" } ? time : null;
        return takesBack;
    }
}

// Raw input (read only, nothing is held back from Windows or other programs) in a window of its own that is never shown,
// only while a recording runs. It names the key by its place on the keyboard, whatever the Windows layout prints on it.
[SupportedOSPlatform("windows")]
internal sealed class RawKeyMouseSource : IKeyMouseSource
{
    private const uint WmInput = 0x00FF, WmQuit = 0x0012;
    private const uint RidevInputSink = 0x00000100, RidevRemove = 0x00000001, RidInput = 0x10000003;
    private static readonly IntPtr HwndMessage = new(-3);

    private readonly ConcurrentQueue<KeyMouseEvent> events = new();
    private readonly HashSet<string> downAtStart = new(StringComparer.Ordinal);
    private readonly ManualResetEventSlim started = new();
    private readonly Thread thread;
    private readonly bool mouse;
    private readonly AltGrFilter altGr = new();
    private WndProc? windowProc;
    private uint threadId;
    private bool failed;

    // Null when Windows refuses (the caller records with the devices only).
    public static RawKeyMouseSource? TryOpen(bool mouse)
    {
        if (DirectInputDeviceDiscovery.NoControllers)
            return null;
        RawKeyMouseSource source = new(mouse);
        source.started.Wait(TimeSpan.FromSeconds(2));
        if (!source.failed && source.threadId != 0)
            return source;
        source.Dispose();
        return null;
    }

    private RawKeyMouseSource(bool mouse)
    {
        this.mouse = mouse;
        thread = new Thread(Run) { IsBackground = true, Name = "JoyPro key recording" };
        thread.Start();
    }

    public bool TryRead(out KeyMouseEvent keyEvent) => events.TryDequeue(out keyEvent);

    public void Dispose()
    {
        if (threadId != 0)
            PostThreadMessageW(threadId, WmQuit, IntPtr.Zero, IntPtr.Zero);
        thread.Join(500);
    }

    private void Run()
    {
        IntPtr window = IntPtr.Zero;
        string className = "JoyProKeyRecording" + Environment.CurrentManagedThreadId.ToString(CultureInfo.InvariantCulture) + "_" + Environment.TickCount64.ToString(CultureInfo.InvariantCulture);
        IntPtr instance = GetModuleHandleW(null);
        try
        {
            // A key held since before the recording repeats "down": it is no press.
            foreach (int dik in KeyPlaces.All)
            {
                uint vk = MapVirtualKeyW(KeyPlaces.ScanOf(dik), 3);
                if (vk != 0 && (GetAsyncKeyState((int)vk) & 0x8000) != 0)
                    downAtStart.Add(KeyPlaces.NameOf(dik));
            }
            windowProc = OnMessage;
            WndClass windowClass = new() { Proc = Marshal.GetFunctionPointerForDelegate(windowProc), Instance = instance, ClassName = className };
            if (RegisterClassW(ref windowClass) == 0)
            {
                failed = true;
                return;
            }
            window = CreateWindowExW(0, className, string.Empty, 0, 0, 0, 0, 0, HwndMessage, IntPtr.Zero, instance, IntPtr.Zero);
            RawInputDevice[] devices = [new() { UsagePage = 1, Usage = 6, Flags = RidevInputSink, Target = window }, new() { UsagePage = 1, Usage = 2, Flags = RidevInputSink, Target = window }];
            if (window == IntPtr.Zero || !RegisterRawInputDevices(devices, mouse ? 2u : 1u, (uint)Marshal.SizeOf<RawInputDevice>()))
            {
                JoyProLog.Warn("Record", "Raw input for keys refused (Windows error " + Marshal.GetLastWin32Error().ToString(CultureInfo.InvariantCulture) + ")");
                failed = true;
                return;
            }
            threadId = GetCurrentThreadId();
            started.Set();
            while (GetMessageW(out Msg message, IntPtr.Zero, 0, 0) > 0)
                DispatchMessageW(ref message);
            for (int i = 0; i < devices.Length; i++)
                devices[i] = devices[i] with { Flags = RidevRemove, Target = IntPtr.Zero };
            RegisterRawInputDevices(devices, mouse ? 2u : 1u, (uint)Marshal.SizeOf<RawInputDevice>());
        }
        finally
        {
            if (window != IntPtr.Zero)
                DestroyWindow(window);
            UnregisterClassW(className, instance);
            started.Set();
        }
    }

    private IntPtr OnMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam)
    {
        if (message == WmInput)
        {
            RawInput input = default;
            uint size = (uint)Marshal.SizeOf<RawInput>();
            uint read = GetRawInputData(lParam, RidInput, ref input, ref size, (uint)Marshal.SizeOf<RawInputHeader>());
            if (read != uint.MaxValue)
            {
                foreach (KeyMouseEvent e in input.Header.Type switch
                {
                    1 => KeyPlaces.Keyboard(input.Data.Keyboard.MakeCode, input.Data.Keyboard.Flags),
                    0 => KeyPlaces.MouseButtons(input.Data.Mouse.ButtonFlags, (short)input.Data.Mouse.ButtonData),
                    _ => []
                })
                {
                    if (e.Down && downAtStart.Contains(e.Input))
                        continue;
                    if (!e.Down)
                        downAtStart.Remove(e.Input);
                    if (altGr.TakesBackCtrl(e, GetMessageTime()))
                        events.Enqueue(new KeyMouseEvent("LeftControl", false) { TakesBack = true });
                    events.Enqueue(e);
                }
            }
        }
        return DefWindowProcW(window, message, wParam, lParam);
    }

    private delegate IntPtr WndProc(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WndClass
    {
        public uint Style;
        public IntPtr Proc;
        public int ClassExtra;
        public int WindowExtra;
        public IntPtr Instance;
        public IntPtr Icon;
        public IntPtr Cursor;
        public IntPtr Background;
        [MarshalAs(UnmanagedType.LPWStr)] public string? MenuName;
        [MarshalAs(UnmanagedType.LPWStr)] public string ClassName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Msg
    {
        public IntPtr Window;
        public uint Message;
        public IntPtr WParam;
        public IntPtr LParam;
        public uint Time;
        public int X;
        public int Y;
        public uint Private;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputDevice
    {
        public ushort UsagePage;
        public ushort Usage;
        public uint Flags;
        public IntPtr Target;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputHeader
    {
        public uint Type;
        public uint Size;
        public IntPtr Device;
        public IntPtr WParam;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawKeyboard
    {
        public ushort MakeCode;
        public ushort Flags;
        public ushort Reserved;
        public ushort VKey;
        public uint Message;
        public uint ExtraInformation;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct RawMouse
    {
        [FieldOffset(0)] public ushort Flags;
        [FieldOffset(4)] public ushort ButtonFlags;
        [FieldOffset(6)] public ushort ButtonData;
        [FieldOffset(8)] public uint RawButtons;
        [FieldOffset(12)] public int LastX;
        [FieldOffset(16)] public int LastY;
        [FieldOffset(20)] public uint ExtraInformation;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct RawData
    {
        [FieldOffset(0)] public RawMouse Mouse;
        [FieldOffset(0)] public RawKeyboard Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawInput
    {
        public RawInputHeader Header;
        public RawData Data;
    }

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern ushort RegisterClassW(ref WndClass windowClass);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool UnregisterClassW(string className, IntPtr instance);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWindowExW(uint exStyle, string className, string windowName, uint style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(IntPtr window);

    [DllImport("user32.dll")]
    private static extern IntPtr DefWindowProcW(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern int GetMessageW(out Msg message, IntPtr window, uint min, uint max);

    [DllImport("user32.dll")]
    private static extern int GetMessageTime();

    [DllImport("user32.dll")]
    private static extern IntPtr DispatchMessageW(ref Msg message);

    [DllImport("user32.dll")]
    private static extern bool PostThreadMessageW(uint thread, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterRawInputDevices([In] RawInputDevice[] devices, uint count, uint size);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetRawInputData(IntPtr input, uint command, ref RawInput data, ref uint size, uint headerSize);

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKeyW(uint code, uint mapType);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandleW(string? name);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();
}

// The place of a key: Windows's scan code and flags -> DirectInput's code and name; and what the layout in use prints on it.
internal static class KeyPlaces
{
    private const ushort Break = 1, E0 = 2, E1 = 4;

    // Every key JoyPro has a name for (DirectInput codes).
    public static readonly IReadOnlyList<int> All = Enumerable.Range(1, 0xFF).Where(d => GameKeyCodes.NameFromDik(d).Length > 0).ToList();

    public static string NameOf(int dik) => GameKeyCodes.NameFromDik(dik);

    // For MapVirtualKey: the extended keys carry E0 in the high byte.
    public static uint ScanOf(int dik) => dik == 0xC5 ? 0xE11Du : dik >= 0x80 ? 0xE000u | (uint)(dik & 0x7F) : (uint)dik;

    // One raw keyboard report. Windows adds a Shift that nobody pressed around some keys (E0 2A, E0 36): no key.
    public static IEnumerable<KeyMouseEvent> Keyboard(ushort makeCode, ushort flags)
    {
        bool extended = (flags & E0) != 0;
        int code = makeCode & 0x7F;
        if (makeCode == 0 || makeCode >= 0x80 || extended && code is 0x2A or 0x36)
            return [];
        // Pause is the only key with E1 (1D, then 45); Ctrl+Pause comes as E0 46.
        int dik = (flags & E1) != 0 ? code == 0x1D ? 0xC5 : 0 : extended && code == 0x46 ? 0xC5 : extended ? code | 0x80 : code;
        string name = dik == 0 ? string.Empty : GameKeyCodes.NameFromDik(dik);
        return name.Length == 0 ? [] : [new KeyMouseEvent(name, (flags & Break) == 0)];
    }

    // RAWMOUSE's button flags: left, right, middle, X1, X2 as down/up pairs, then the wheel (usButtonData = its way).
    public static IEnumerable<KeyMouseEvent> MouseButtons(ushort buttonFlags, short data)
    {
        for (int button = 0; button < 5; button++)
        {
            int down = button < 3 ? 1 << (button * 2) : 0x40 << ((button - 3) * 2);
            string name = "MOUSE_BTN" + (button + 1).ToString(CultureInfo.InvariantCulture);
            if ((buttonFlags & down) != 0)
                yield return new KeyMouseEvent(name, true);
            if ((buttonFlags & (down << 1)) != 0)
                yield return new KeyMouseEvent(name, false);
        }
        if ((buttonFlags & 0x0400) != 0 && data != 0)
            yield return new KeyMouseEvent(data > 0 ? "MOUSE_WHEEL_UP" : "MOUSE_WHEEL_DOWN", true);
    }

    // What the Windows layout in use prints on the key ("Z" on a German keyboard's Y place); empty where it is no
    // character key or the label is the name itself.
    [SupportedOSPlatform("windows")]
    public static string LabelOf(string key)
    {
        string label = LabelOf(key, GetKeyboardLayout(0));
        return string.Equals(label, KeyboardKeyNames.ToDcs(key), StringComparison.OrdinalIgnoreCase) ? string.Empty : label;
    }

    internal static string LabelOf(string key, IntPtr layout) => KeyboardBoards.PrintedOn(key, layout);

    [DllImport("user32.dll")]
    private static extern IntPtr GetKeyboardLayout(uint thread);
}
