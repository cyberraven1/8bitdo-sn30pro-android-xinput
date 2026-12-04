using System.Runtime.InteropServices;

namespace SN30ProXInput;

/// <summary>Keyboard and mouse output through Windows SendInput.</summary>
static class Input
{
    [StructLayout(LayoutKind.Sequential)]
    struct INPUT { public uint type; public InputUnion u; }

    [StructLayout(LayoutKind.Explicit)]
    struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MOUSEINPUT { public int dx, dy; public int mouseData; public uint dwFlags, time; public IntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }

    [DllImport("user32.dll", SetLastError = true)]
    static extern uint SendInput(uint n, INPUT[] inputs, int size);
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint mapType);

    const uint INPUT_MOUSE = 0, INPUT_KEYBOARD = 1;
    const uint KEYEVENTF_EXTENDEDKEY = 0x1, KEYEVENTF_KEYUP = 0x2;
    const uint MOUSEEVENTF_MOVE = 0x1, MOUSEEVENTF_LEFTDOWN = 0x2, MOUSEEVENTF_LEFTUP = 0x4,
               MOUSEEVENTF_RIGHTDOWN = 0x8, MOUSEEVENTF_RIGHTUP = 0x10, MOUSEEVENTF_MIDDLEDOWN = 0x20,
               MOUSEEVENTF_MIDDLEUP = 0x40, MOUSEEVENTF_WHEEL = 0x800, MOUSEEVENTF_HWHEEL = 0x1000;

    static void Send(params INPUT[] inputs)
    {
        try { SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>()); }
        catch (Exception e) { Log.Error("SendInput failed", e); }
    }

    static INPUT KeyInput(Keys key, bool down)
    {
        ushort vk = (ushort)(key & Keys.KeyCode);
        uint flags = down ? 0 : KEYEVENTF_KEYUP;
        if (IsExtended(key)) flags |= KEYEVENTF_EXTENDEDKEY;
        return new INPUT
        {
            type = INPUT_KEYBOARD,
            u = new InputUnion { ki = new KEYBDINPUT { wVk = vk, wScan = (ushort)MapVirtualKey(vk, 0), dwFlags = flags } },
        };
    }

    static bool IsExtended(Keys k) => k is Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.Insert or Keys.Delete
        or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown or Keys.PrintScreen or Keys.LWin or Keys.RWin
        or Keys.VolumeUp or Keys.VolumeDown or Keys.VolumeMute or Keys.BrowserBack or Keys.BrowserForward;

    public static void Key(Keys key, bool down) => Send(KeyInput(key, down));

    /// <summary>Press keys in order, then release them in reverse (e.g. Win+Alt+PrintScreen).</summary>
    public static void Combo(params Keys[] keys)
    {
        var list = new List<INPUT>();
        foreach (var k in keys) list.Add(KeyInput(k, true));
        foreach (var k in keys.Reverse()) list.Add(KeyInput(k, false));
        Send(list.ToArray());
    }

    public static void MouseMove(int dx, int dy)
    {
        if (dx == 0 && dy == 0) return;
        Send(new INPUT { type = INPUT_MOUSE, u = new InputUnion { mi = new MOUSEINPUT { dx = dx, dy = dy, dwFlags = MOUSEEVENTF_MOVE } } });
    }

    public enum Button { Left, Right, Middle }

    public static void MouseButton(Button b, bool down)
    {
        uint f = b switch
        {
            Button.Left => down ? MOUSEEVENTF_LEFTDOWN : MOUSEEVENTF_LEFTUP,
            Button.Right => down ? MOUSEEVENTF_RIGHTDOWN : MOUSEEVENTF_RIGHTUP,
            _ => down ? MOUSEEVENTF_MIDDLEDOWN : MOUSEEVENTF_MIDDLEUP,
        };
        Send(new INPUT { type = INPUT_MOUSE, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = f } } });
    }

    /// <summary>Scroll: positive = up / right. One notch = 120.</summary>
    public static void Wheel(int amount, bool horizontal)
    {
        if (amount == 0) return;
        Send(new INPUT { type = INPUT_MOUSE, u = new InputUnion { mi = new MOUSEINPUT { mouseData = amount, dwFlags = horizontal ? MOUSEEVENTF_HWHEEL : MOUSEEVENTF_WHEEL } } });
    }
}
