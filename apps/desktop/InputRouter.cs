using System.Runtime.InteropServices;
using System.Text.Json;
using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client.Targets.Xbox360;

internal static class InputRouter {
    private static readonly HashSet<ushort> HeldKeys = new();
    private static readonly HashSet<uint> HeldMouse = new();
    private static readonly Dictionary<string, ushort> KeyMap = BuildKeyMap();
    private static ViGEmClient? GamepadClient;
    private static IXbox360Controller? Gamepad;
    internal static bool GamepadAvailable => Gamepad is not null;

    static InputRouter() {
        try {
            GamepadClient = new ViGEmClient();
            Gamepad = GamepadClient.CreateXbox360Controller();
            Gamepad.Connect();
        } catch (Exception ex) {
            Console.WriteLine($"Virtual gamepad unavailable: {ex.Message}");
            Gamepad = null;
        }
    }
    private static Dictionary<string, ushort> BuildKeyMap() {
        var map = new Dictionary<string, ushort>(StringComparer.OrdinalIgnoreCase) {
            ["Backspace"] = 0x08, ["Tab"] = 0x09, ["Enter"] = 0x0D, ["Shift"] = 0x10,
            ["Ctrl"] = 0x11, ["Alt"] = 0x12, ["Escape"] = 0x1B, ["Space"] = 0x20,
            ["PageUp"] = 0x21, ["PageDown"] = 0x22, ["End"] = 0x23, ["Home"] = 0x24,
            ["ArrowLeft"] = 0x25, ["ArrowUp"] = 0x26, ["ArrowRight"] = 0x27, ["ArrowDown"] = 0x28,
            ["Insert"] = 0x2D, ["Delete"] = 0x2E, ["CapsLock"] = 0x14,
            ["-"] = 0xBD, ["="] = 0xBB, ["["] = 0xDB, ["]"] = 0xDD, ["\\"] = 0xDC,
            [";"] = 0xBA, ["'"] = 0xDE, [","] = 0xBC, ["."] = 0xBE, ["/"] = 0xBF, ["`"] = 0xC0
        };
        for (ushort c = (ushort)'A'; c <= 'Z'; c++) map[((char)c).ToString()] = c;
        for (ushort c = (ushort)'0'; c <= '9'; c++) map[((char)c).ToString()] = c;
        return map;
    }

    internal static void Dispatch(JsonElement message) {
        var type = message.TryGetProperty("type", out var t) ? t.GetString() : "";
        if (type == "key") {
            var name = message.GetProperty("key").GetString() ?? "";
            if (!KeyMap.TryGetValue(name, out var key)) return;
            var down = message.GetProperty("action").GetString() == "down";
            if (down && HeldKeys.Add(key)) Keyboard(key, false);
            else if (!down && HeldKeys.Remove(key)) Keyboard(key, true);
        } else if (type == "mouse") {
            var action = message.GetProperty("action").GetString();
            if (action == "move") {
                var dx = (int)Math.Clamp(message.GetProperty("dx").GetDouble(), -500, 500);
                var dy = (int)Math.Clamp(message.GetProperty("dy").GetDouble(), -500, 500);
                Mouse(0x0001, dx, dy);
            } else if (action == "click") {
                var button = message.GetProperty("button").GetString();
                var flags = button switch { "left" => (0x0002u,0x0004u), "right" => (0x0008u,0x0010u), "middle" => (0x0020u,0x0040u), _ => (0u,0u) };
                if (flags.Item1 != 0) { Mouse(flags.Item1); Mouse(flags.Item2); }
            }
        } else if (type == "gamepad" && Gamepad is not null) {
            var pad = Gamepad;
            pad.SetAxisValue(Xbox360Axis.LeftThumbX, Axis(message, "leftX"));
            pad.SetAxisValue(Xbox360Axis.LeftThumbY, Axis(message, "leftY"));
            pad.SetAxisValue(Xbox360Axis.RightThumbX, Axis(message, "rightX"));
            pad.SetAxisValue(Xbox360Axis.RightThumbY, Axis(message, "rightY"));
            pad.SetSliderValue(Xbox360Slider.LeftTrigger, Trigger(message, "LT"));
            pad.SetSliderValue(Xbox360Slider.RightTrigger, Trigger(message, "RT"));
            var buttons = message.TryGetProperty("buttons", out var list) && list.ValueKind == JsonValueKind.Array
                ? list.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String).Select(item => item.GetString()).ToHashSet(StringComparer.OrdinalIgnoreCase)
                : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in new Dictionary<string, Xbox360Button> {
                ["A"] = Xbox360Button.A, ["B"] = Xbox360Button.B, ["X"] = Xbox360Button.X, ["Y"] = Xbox360Button.Y,
                ["LB"] = Xbox360Button.LeftShoulder, ["RB"] = Xbox360Button.RightShoulder,
                ["Back"] = Xbox360Button.Back, ["Start"] = Xbox360Button.Start,
                ["Up"] = Xbox360Button.Up, ["Down"] = Xbox360Button.Down, ["Left"] = Xbox360Button.Left, ["Right"] = Xbox360Button.Right
            }) pad.SetButtonState(pair.Value, buttons.Contains(pair.Key));
        }
    }

    internal static void ReleaseAll() {
        foreach (var key in HeldKeys.ToArray()) { Keyboard(key, true); HeldKeys.Remove(key); }
        foreach (var button in HeldMouse.ToArray()) { Mouse(button); HeldMouse.Remove(button); }
        if (Gamepad is not null) {
            foreach (var button in new[] { Xbox360Button.A, Xbox360Button.B, Xbox360Button.X, Xbox360Button.Y, Xbox360Button.LeftShoulder, Xbox360Button.RightShoulder, Xbox360Button.Back, Xbox360Button.Start, Xbox360Button.Up, Xbox360Button.Down, Xbox360Button.Left, Xbox360Button.Right }) Gamepad.SetButtonState(button, false);
            Gamepad.SetAxisValue(Xbox360Axis.LeftThumbX, 0); Gamepad.SetAxisValue(Xbox360Axis.LeftThumbY, 0);
            Gamepad.SetAxisValue(Xbox360Axis.RightThumbX, 0); Gamepad.SetAxisValue(Xbox360Axis.RightThumbY, 0);
            Gamepad.SetSliderValue(Xbox360Slider.LeftTrigger, 0); Gamepad.SetSliderValue(Xbox360Slider.RightTrigger, 0);
        }
    }

    private static short Axis(JsonElement message, string name) => message.TryGetProperty(name, out var value) && value.TryGetDouble(out var number) ? (short)Math.Clamp(number * 32767, -32768, 32767) : (short)0;
    private static byte Trigger(JsonElement message, string name) => message.TryGetProperty(name, out var value) && value.TryGetDouble(out var number) ? (byte)Math.Clamp(number * 255, 0, 255) : (byte)0;

    private static void Keyboard(ushort key, bool up) {
        var extended = key is 0x21 or 0x22 or 0x23 or 0x24 or 0x25 or 0x26 or 0x27 or 0x28 or 0x2D or 0x2E;
        var flags = (up ? 0x0002u : 0u) | (extended ? 0x0001u : 0u);
        var input = new INPUT { type = 1, data = new INPUTUNION { keyboard = new KEYBDINPUT { wVk = key, dwFlags = flags } } };
        SendInput(1, new[] { input }, Marshal.SizeOf<INPUT>());
    }
    private static void Mouse(uint flags, int dx = 0, int dy = 0) {
        var input = new INPUT { type = 0, data = new INPUTUNION { mouse = new MOUSEINPUT { dx = dx, dy = dy, dwFlags = flags } } };
        SendInput(1, new[] { input }, Marshal.SizeOf<INPUT>());
    }
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, INPUT[] inputs, int size);
    [StructLayout(LayoutKind.Sequential)] private struct INPUT { public uint type; public INPUTUNION data; }
    [StructLayout(LayoutKind.Explicit)] private struct INPUTUNION { [FieldOffset(0)] public MOUSEINPUT mouse; [FieldOffset(0)] public KEYBDINPUT keyboard; }
    [StructLayout(LayoutKind.Sequential)] private struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public UIntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] private struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public UIntPtr dwExtraInfo; }
}
