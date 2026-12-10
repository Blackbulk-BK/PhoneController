using System.Runtime.InteropServices;
using System.Text.Json;

internal static class InputRouter {
    private static readonly HashSet<ushort> HeldKeys = new();
    private static readonly HashSet<uint> HeldMouse = new();
    private static readonly Dictionary<string, ushort> KeyMap = BuildKeyMap();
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
        }
    }

    internal static void ReleaseAll() {
        foreach (var key in HeldKeys.ToArray()) { Keyboard(key, true); HeldKeys.Remove(key); }
        foreach (var button in HeldMouse.ToArray()) { Mouse(button); HeldMouse.Remove(button); }
    }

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
