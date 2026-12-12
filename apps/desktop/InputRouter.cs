using System.Runtime.InteropServices;
using System.Text.Json;
using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client.Targets.Xbox360;

namespace PhoneController.Desktop;

internal static class InputRouter
{
    private const uint MouseMove = 0x0001;
    private const uint LeftDown = 0x0002;
    private const uint LeftUp = 0x0004;
    private const uint RightDown = 0x0008;
    private const uint RightUp = 0x0010;
    private const uint MiddleDown = 0x0020;
    private const uint MiddleUp = 0x0040;
    private const uint Wheel = 0x0800;
    private const uint HorizontalWheel = 0x1000;
    private const uint KeyUp = 0x0002;
    private const uint KeyExtended = 0x0001;
    private const uint KeyUnicode = 0x0004;
    private const uint KeyScanCode = 0x0008;
    private const uint MapVirtualKeyToScanCodeEx = 4;

    private static readonly object Sync = new();
    private static readonly HashSet<ushort> HeldKeys = new();
    private static readonly HashSet<string> HeldMouseButtons = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, (uint Down, uint Up)> MouseButtons = new(StringComparer.OrdinalIgnoreCase)
    {
        ["left"] = (LeftDown, LeftUp), ["right"] = (RightDown, RightUp), ["middle"] = (MiddleDown, MiddleUp)
    };
    private static readonly Dictionary<string, ushort> KeyMap = BuildKeyMap();
    private static readonly (string Name, Xbox360Button Button, uint Mask)[] GamepadButtons =
    [
        ("A", Xbox360Button.A, 1u << 0), ("B", Xbox360Button.B, 1u << 1),
        ("X", Xbox360Button.X, 1u << 2), ("Y", Xbox360Button.Y, 1u << 3),
        ("LB", Xbox360Button.LeftShoulder, 1u << 4), ("RB", Xbox360Button.RightShoulder, 1u << 5),
        ("Back", Xbox360Button.Back, 1u << 6), ("Start", Xbox360Button.Start, 1u << 7),
        ("LeftStick", Xbox360Button.LeftThumb, 1u << 8), ("RightStick", Xbox360Button.RightThumb, 1u << 9),
        ("Guide", Xbox360Button.Guide, 1u << 10), ("Up", Xbox360Button.Up, 1u << 11),
        ("Down", Xbox360Button.Down, 1u << 12), ("Left", Xbox360Button.Left, 1u << 13),
        ("Right", Xbox360Button.Right, 1u << 14)
    ];
    private static readonly Dictionary<string, uint> GamepadButtonMasks = GamepadButtons
        .ToDictionary(item => item.Name, item => item.Mask, StringComparer.OrdinalIgnoreCase);

    private static ViGEmClient? _gamepadClient;
    private static IXbox360Controller? _gamepad;
    private static string _gamepadStatus = "Virtual gamepad is not available";
    private static DateTime _nextGamepadRetry = DateTime.MinValue;
    private static double _mouseRemainderX;
    private static double _mouseRemainderY;

    internal static bool GamepadAvailable
    {
        get { lock (Sync) return _gamepad is not null; }
    }

    internal static string GamepadStatus
    {
        get { lock (Sync) return _gamepad is not null ? "Virtual Xbox controller ready" : _gamepadStatus; }
    }

    internal static bool InitializeGamepad()
    {
        lock (Sync) return EnsureGamepad();
    }

    internal static string RetryGamepad()
    {
        lock (Sync)
        {
            ReleaseAll();
            DisposeGamepad();
            _nextGamepadRetry = DateTime.MinValue;
            EnsureGamepad();
            return _gamepad is not null ? "Virtual Xbox controller ready" : _gamepadStatus;
        }
    }

    private static Dictionary<string, ushort> BuildKeyMap()
    {
        var map = new Dictionary<string, ushort>(StringComparer.OrdinalIgnoreCase)
        {
            ["Backspace"] = 0x08, ["Tab"] = 0x09, ["Enter"] = 0x0D,
            ["Shift"] = 0x10, ["LeftShift"] = 0xA0, ["RightShift"] = 0xA1,
            ["Ctrl"] = 0x11, ["LeftCtrl"] = 0xA2, ["RightCtrl"] = 0xA3,
            ["Alt"] = 0x12, ["LeftAlt"] = 0xA4, ["RightAlt"] = 0xA5,
            ["Escape"] = 0x1B, ["Space"] = 0x20, ["PageUp"] = 0x21,
            ["PageDown"] = 0x22, ["End"] = 0x23, ["Home"] = 0x24,
            ["ArrowLeft"] = 0x25, ["ArrowUp"] = 0x26, ["ArrowRight"] = 0x27,
            ["ArrowDown"] = 0x28, ["PrintScreen"] = 0x2C, ["Insert"] = 0x2D,
            ["Delete"] = 0x2E, ["CapsLock"] = 0x14, ["LeftWin"] = 0x5B,
            ["RightWin"] = 0x5C, ["-"] = 0xBD, ["="] = 0xBB, ["["] = 0xDB,
            ["]"] = 0xDD, ["\\"] = 0xDC, [";"] = 0xBA, ["'"] = 0xDE,
            [","] = 0xBC, ["."] = 0xBE, ["/"] = 0xBF, ["`"] = 0xC0,
            ["NumpadAdd"] = 0x6B, ["NumpadSubtract"] = 0x6D,
            ["NumpadMultiply"] = 0x6A, ["NumpadDivide"] = 0x6F, ["NumpadDecimal"] = 0x6E
        };
        for (ushort key = (ushort)'A'; key <= 'Z'; key++) map[((char)key).ToString()] = key;
        for (ushort key = (ushort)'0'; key <= '9'; key++) map[((char)key).ToString()] = key;
        for (ushort index = 0; index < 10; index++) map[$"F{index + 1}"] = (ushort)(0x70 + index);
        map["F11"] = 0x7A;
        map["F12"] = 0x7B;
        for (ushort index = 0; index < 10; index++) map[$"Numpad{index}"] = (ushort)(0x60 + index);
        return map;
    }

    internal static void Dispatch(JsonElement message)
    {
        if (!message.TryGetProperty("type", out var typeValue) || typeValue.ValueKind != JsonValueKind.String) return;
        lock (Sync)
        {
            switch (typeValue.GetString())
            {
                case "key": DispatchKey(message); break;
                case "text": DispatchText(message); break;
                case "mouse": DispatchMouse(message); break;
                case "gamepad": DispatchGamepad(message); break;
            }
        }
    }

    private static void DispatchKey(JsonElement message)
    {
        if (!TryString(message, "key", out var name) || !TryString(message, "action", out var action)) return;
        if (!KeyMap.TryGetValue(name, out var key)) return;
        if (action == "down" && HeldKeys.Add(key)) SendKeyboard(key, false);
        else if (action == "up" && HeldKeys.Remove(key)) SendKeyboard(key, true);
    }

    private static void DispatchText(JsonElement message)
    {
        if (!TryString(message, "value", out var value)) return;
        var heldShiftKeys = HeldKeys.Where(key => key is 0x10 or 0xA0 or 0xA1).ToArray();
        foreach (var key in heldShiftKeys) SendKeyboard(key, true);
        foreach (var character in value.Take(256))
        {
            var input = new INPUT
            {
                type = 1,
                data = new INPUTUNION { keyboard = new KEYBDINPUT { wScan = character, dwFlags = KeyUnicode } }
            };
            SendInputSafe(input);
            input.data.keyboard.dwFlags = KeyUnicode | KeyUp;
            SendInputSafe(input);
        }
        foreach (var key in heldShiftKeys) SendKeyboard(key, false);
    }

    private static void DispatchMouse(JsonElement message)
    {
        if (!TryString(message, "action", out var action)) return;
        switch (action)
        {
            case "move":
                MoveMouse(ReadFiniteNumber(message, "dx"), ReadFiniteNumber(message, "dy"));
                break;
            case "click":
                if (TryString(message, "button", out var clickButton) && MouseButtons.TryGetValue(clickButton, out var clickFlags))
                {
                    SendMouse(clickFlags.Down);
                    SendMouse(clickFlags.Up);
                }
                break;
            case "button":
                if (!TryString(message, "button", out var button) || !MouseButtons.TryGetValue(button, out var flags)) return;
                var down = message.TryGetProperty("down", out var downValue) && downValue.ValueKind == JsonValueKind.True;
                if (down && HeldMouseButtons.Add(button)) SendMouse(flags.Down);
                else if (!down && HeldMouseButtons.Remove(button)) SendMouse(flags.Up);
                break;
            case "scroll":
                var vertical = (int)Math.Clamp(ReadFiniteNumber(message, "dy"), -1200, 1200);
                var horizontal = (int)Math.Clamp(ReadFiniteNumber(message, "dx"), -1200, 1200);
                if (vertical != 0) SendMouse(Wheel, mouseData: unchecked((uint)vertical));
                if (horizontal != 0) SendMouse(HorizontalWheel, mouseData: unchecked((uint)horizontal));
                break;
        }
    }

    private static void DispatchGamepad(JsonElement message)
    {
        if (!EnsureGamepad()) return;
        try
        {
            var pad = _gamepad!;
            pad.SetAxisValue(Xbox360Axis.LeftThumbX, ReadAxis(message, "leftX"));
            pad.SetAxisValue(Xbox360Axis.LeftThumbY, ReadAxis(message, "leftY"));
            pad.SetAxisValue(Xbox360Axis.RightThumbX, ReadAxis(message, "rightX"));
            pad.SetAxisValue(Xbox360Axis.RightThumbY, ReadAxis(message, "rightY"));
            pad.SetSliderValue(Xbox360Slider.LeftTrigger, ReadTrigger(message, "leftTrigger", "LT"));
            pad.SetSliderValue(Xbox360Slider.RightTrigger, ReadTrigger(message, "rightTrigger", "RT"));

            uint activeMask = 0;
            if (message.TryGetProperty("buttons", out var list) && list.ValueKind == JsonValueKind.Array)
            {
                var count = 0;
                foreach (var item in list.EnumerateArray())
                {
                    if (++count > 32) break;
                    if (item.ValueKind == JsonValueKind.String && item.GetString() is { } name && GamepadButtonMasks.TryGetValue(name, out var mask))
                        activeMask |= mask;
                }
            }

            foreach (var (name, button, mask) in GamepadButtons)
                pad.SetButtonState(button, (activeMask & mask) != 0);
        }
        catch (Exception ex)
        {
            StopGamepad(ex);
        }
    }

    private static bool EnsureGamepad()
    {
        if (_gamepad is not null) return true;
        if (DateTime.UtcNow < _nextGamepadRetry) return false;
        _nextGamepadRetry = DateTime.UtcNow.AddSeconds(5);
        try
        {
            _gamepadClient = new ViGEmClient();
            _gamepad = _gamepadClient.CreateXbox360Controller();
            _gamepad.Connect();
            _gamepadStatus = "Virtual Xbox controller ready";
            return true;
        }
        catch (Exception ex)
        {
            DisposeGamepad();
            _gamepadStatus = "Gamepad unavailable. Install or restart ViGEmBus, then retry.";
            CrashLog.Write(ex);
            return false;
        }
    }

    private static void StopGamepad(Exception exception)
    {
        DisposeGamepad();
        _nextGamepadRetry = DateTime.UtcNow.AddSeconds(5);
        _gamepadStatus = "Gamepad disconnected safely. Retry in a few seconds.";
        CrashLog.Write(exception);
    }

    private static void DisposeGamepad()
    {
        try { _gamepadClient?.Dispose(); } catch { }
        _gamepadClient = null;
        _gamepad = null;
    }

    internal static void ReleaseAll()
    {
        lock (Sync)
        {
            foreach (var key in HeldKeys.ToArray()) SendKeyboard(key, true);
            HeldKeys.Clear();
            foreach (var button in HeldMouseButtons.ToArray())
                if (MouseButtons.TryGetValue(button, out var flags)) SendMouse(flags.Up);
            HeldMouseButtons.Clear();
            _mouseRemainderX = 0;
            _mouseRemainderY = 0;

            if (_gamepad is null) return;
            try
            {
                foreach (var (_, button, _) in GamepadButtons) _gamepad.SetButtonState(button, false);
                _gamepad.SetAxisValue(Xbox360Axis.LeftThumbX, 0);
                _gamepad.SetAxisValue(Xbox360Axis.LeftThumbY, 0);
                _gamepad.SetAxisValue(Xbox360Axis.RightThumbX, 0);
                _gamepad.SetAxisValue(Xbox360Axis.RightThumbY, 0);
                _gamepad.SetSliderValue(Xbox360Slider.LeftTrigger, 0);
                _gamepad.SetSliderValue(Xbox360Slider.RightTrigger, 0);
            }
            catch (Exception ex) { StopGamepad(ex); }
        }
    }

    private static bool TryString(JsonElement element, string name, out string value)
    {
        value = string.Empty;
        if (!element.TryGetProperty(name, out var property) || property.ValueKind != JsonValueKind.String) return false;
        value = property.GetString() ?? string.Empty;
        return true;
    }

    private static double ReadFiniteNumber(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.TryGetDouble(out var number) && double.IsFinite(number)
            ? Math.Clamp(number, -1200, 1200)
            : 0;

    private static short ReadAxis(JsonElement element, string name) =>
        (short)Math.Round(Math.Clamp(ReadFiniteNumber(element, name), -1, 1) * 32767);

    private static byte ReadTrigger(JsonElement element, string primary, string legacy)
    {
        var value = element.TryGetProperty(primary, out var current) && current.TryGetDouble(out var currentNumber)
            ? currentNumber
            : ReadFiniteNumber(element, legacy);
        return double.IsFinite(value) ? (byte)Math.Round(Math.Clamp(value, 0, 1) * 255) : (byte)0;
    }

    private static void MoveMouse(double dx, double dy)
    {
        const double sensitivity = 1.45;
        var targetX = dx * sensitivity + _mouseRemainderX;
        var targetY = dy * sensitivity + _mouseRemainderY;
        var moveX = (int)Math.Clamp(Math.Truncate(targetX), -900, 900);
        var moveY = (int)Math.Clamp(Math.Truncate(targetY), -900, 900);
        _mouseRemainderX = targetX - moveX;
        _mouseRemainderY = targetY - moveY;
        if (moveX != 0 || moveY != 0) SendMouse(MouseMove, moveX, moveY);
    }

    private static void SendKeyboard(ushort key, bool up)
    {
        var translated = MapVirtualKey(key, MapVirtualKeyToScanCodeEx);
        if (translated == 0) return;

        // Send physical scan-code transitions for held/game keys. Many games read
        // keyboard state rather than Unicode text, so VK-only/Unicode injection can
        // type into chat while leaving gameplay controls untouched.
        var extended = (translated & 0xFF00) == 0xE000;
        var flags = KeyScanCode | (up ? KeyUp : 0) | (extended ? KeyExtended : 0);
        SendInputSafe(new INPUT
        {
            type = 1,
            data = new INPUTUNION
            {
                keyboard = new KEYBDINPUT { wScan = (ushort)(translated & 0xFF), dwFlags = flags }
            }
        });
    }

    [DllImport("user32.dll", EntryPoint = "MapVirtualKeyW", ExactSpelling = true)]
    private static extern uint MapVirtualKey(uint code, uint mapType);

    private static void SendMouse(uint flags, int dx = 0, int dy = 0, uint mouseData = 0) =>
        SendInputSafe(new INPUT { type = 0, data = new INPUTUNION { mouse = new MOUSEINPUT { dx = dx, dy = dy, mouseData = mouseData, dwFlags = flags } } });

    private static void SendInputSafe(INPUT input)
    {
        try { _ = SendInput(1, new[] { input }, Marshal.SizeOf<INPUT>()); }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or MarshalDirectiveException)
        {
            CrashLog.Write(ex);
        }
    }

    [DllImport("user32.dll", SetLastError = true, ExactSpelling = true)]
    private static extern uint SendInput(uint count, INPUT[] inputs, int size);

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT { public uint type; public INPUTUNION data; }

    [StructLayout(LayoutKind.Explicit)]
    private struct INPUTUNION
    {
        [FieldOffset(0)] public MOUSEINPUT mouse;
        [FieldOffset(0)] public KEYBDINPUT keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public UIntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public UIntPtr dwExtraInfo; }
}
