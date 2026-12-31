#if NET
#nullable disable
#endif
using System;

namespace JoyPro.Engine
{
    internal enum DeviceKind
    {
        None,
        // Sticks, throttles, pedals, gamepads: everything with a device of its own.
        Joystick,
        Keyboard,
        Mouse
    }

    // The kinds of device a bind can be on. "Keyboard" and "Mouse" are devices without a GUID that every PC has: they
    // are never missing, never replaced, have no drawing of their own among the controllers, and a game takes their binds
    // only when the user switched that on (--include-keyboard). Linked into the app.
    internal static class DeviceKinds
    {
        public const string Keyboard = "Keyboard";
        public const string Mouse = "Mouse";

        public static DeviceKind Of(string device)
        {
            string name = (device ?? string.Empty).Trim();
            if (name.Length == 0)
                return DeviceKind.None;
            if (string.Equals(name, Keyboard, StringComparison.OrdinalIgnoreCase))
                return DeviceKind.Keyboard;
            return string.Equals(name, Mouse, StringComparison.OrdinalIgnoreCase) ? DeviceKind.Mouse : DeviceKind.Joystick;
        }

        public static bool IsKeyboard(string device)
        {
            return Of(device) == DeviceKind.Keyboard;
        }

        public static bool IsMouse(string device)
        {
            return Of(device) == DeviceKind.Mouse;
        }

        public static bool IsKeyOrMouse(string device)
        {
            DeviceKind kind = Of(device);
            return kind == DeviceKind.Keyboard || kind == DeviceKind.Mouse;
        }

        public static bool IsJoystick(string device)
        {
            return Of(device) == DeviceKind.Joystick;
        }
    }
}
