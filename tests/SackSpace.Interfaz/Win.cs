using System.Runtime.InteropServices;
using System.Text;

namespace SackSpace.Interfaz;

/// <summary>The pointer, the keyboard and what Windows says about its windows.</summary>
internal static class Win
{
    public record struct Box(int Left, int Top, int Right, int Bottom)
    {
        public readonly int X => (Left + Right) / 2;
        public readonly int Y => (Top + Bottom) / 2;
        public readonly int Width => Right - Left;
        public readonly int Height => Bottom - Top;
    }

    public sealed record Window(IntPtr Handle, uint Pid, string Title, Box Box);

    // ── Input ─────────────────────────────────────────────────

    public static void Move(int x, int y, int steps = 14)
    {
        GetCursorPos(out var from);
        for (var i = 1; i <= steps; i++)
        {
            To(from.X + (x - from.X) * i / steps, from.Y + (y - from.Y) * i / steps);
            Thread.Sleep(12);
        }
    }

    private static void To(int x, int y)
    {
        int w = GetSystemMetrics(0), h = GetSystemMetrics(1); // one screen on the runner
        Send(new INPUT { type = 0, mi = new MOUSEINPUT { dx = (x * 65536 + 32768) / w, dy = (y * 65536 + 32768) / h, dwFlags = 0x8001 } });
    }

    public static void Down(string button = "left") => Button(button, down: true);
    public static void Up(string button = "left") => Button(button, down: false);

    public static void Click(string button = "left")
    {
        Down(button);
        Thread.Sleep(60);
        Up(button);
        Thread.Sleep(120);
    }

    private static void Button(string button, bool down) => Send(new INPUT
    {
        type = 0,
        mi = new MOUSEINPUT { dwFlags = (button, down) switch { ("right", true) => 8u, ("right", false) => 16u, ("middle", true) => 32u, ("middle", false) => 64u, (_, true) => 2u, _ => 4u } },
    });

    /// <summary>Presses the keys together, in order, and lets go in reverse.</summary>
    public static void Keys(params ushort[] keys)
    {
        foreach (var k in keys) { Key(k, 0); Thread.Sleep(20); }
        foreach (var k in keys.AsEnumerable().Reverse()) { Key(k, 2); Thread.Sleep(20); }
        Thread.Sleep(150);
    }

    private static void Key(ushort vk, uint flags) =>
        Send(new INPUT { type = 1, ki = new KEYBDINPUT { wVk = vk, dwFlags = flags | (vk is 0x25 or 0x26 or 0x27 or 0x28 or 0x5B ? 1u : 0u) } });

    private static void Send(INPUT i)
    {
        if (SendInput(1, [i], Marshal.SizeOf<INPUT>()) != 1) throw new InvalidOperationException("SendInput: Windows no aceptó la entrada.");
    }

    // ── Windows ───────────────────────────────────────────────

    public static List<Window> Windows(int? pid = null)
    {
        var list = new List<Window>();
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h)) return true;
            GetWindowThreadProcessId(h, out var p);
            if (pid is { } only && p != only) return true;
            var t = new StringBuilder(256);
            GetWindowText(h, t, 256);
            GetWindowRect(h, out var r);
            list.Add(new Window(h, p, t.ToString(), r));
            return true;
        }, IntPtr.Zero);
        return list;
    }

    /// <summary>The visible, enabled controls inside a classic window (the install wizard), with their text without access keys.</summary>
    public static List<(string Text, Box Box)> Controls(IntPtr window)
    {
        var list = new List<(string, Box)>();
        EnumChildWindows(window, (h, _) =>
        {
            if (!IsWindowVisible(h) || !IsWindowEnabled(h)) return true;
            var t = new StringBuilder(256);
            GetWindowText(h, t, 256);
            GetWindowRect(h, out var r);
            if (t.Length > 0) list.Add((t.ToString().Replace("&", ""), r));
            return true;
        }, IntPtr.Zero);
        return list;
    }

    public static Window? Titled(string title) => Windows().FirstOrDefault(w => w.Title == title);

    /// <summary>The window seen at that point.</summary>
    public static IntPtr At(int x, int y) => GetAncestor(WindowFromPoint(new POINT { X = x, Y = y }), 2);

    public static string FrontTitle()
    {
        var t = new StringBuilder(256);
        GetWindowText(GetForegroundWindow(), t, 256);
        return t.ToString();
    }

    public static Box WorkArea() { SystemParametersInfo(0x30, 0, out Box b, 0); return b; }
    public static Box Screen() => new(0, 0, GetSystemMetrics(0), GetSystemMetrics(1));

    /// <summary>What Windows tells apps about full screen: 2, 3 and 4 mean someone fills the screen.</summary>
    public static int NotificationState() { SHQueryUserNotificationState(out var s); return s; }

    /// <summary>The main screen's scaling, as Settings changes it: at once, without signing out (a call Windows does not document).</summary>
    public static bool Scale(int percent, out string why)
    {
        int[] steps = [100, 125, 150, 175, 200, 225, 250, 300, 350, 400, 450, 500];
        GetDisplayConfigBufferSizes(2, out var paths, out var modes);
        byte[] path = new byte[paths * 72], mode = new byte[modes * 64];
        var error = QueryDisplayConfig(2, ref paths, path, ref modes, mode, IntPtr.Zero);
        if (error != 0 || paths == 0) { why = $"QueryDisplayConfig: {error}"; return false; }
        // Each packet: type, size, the screen's adapter and id (the path starts with both), then steps from the recommended one.
        int[] Packet(int type, int size) => [type, size, BitConverter.ToInt32(path, 0), BitConverter.ToInt32(path, 4), BitConverter.ToInt32(path, 8), .. new int[(size - 20) / 4]];
        var now = Packet(-3, 32);
        error = DisplayConfigGetDeviceInfo(now);
        var step = Array.IndexOf(steps, percent) + now[5]; // now: minimum, current, maximum
        if (error != 0 || step > now[7]) { why = $"DisplayConfigGetDeviceInfo: {error}; de {now[5]} a {now[7]}, se pide {step}"; return false; }
        var set = Packet(-4, 24);
        set[5] = step;
        error = DisplayConfigSetDeviceInfo(set);
        why = $"DisplayConfigSetDeviceInfo: {error}";
        return error == 0;
    }

    public static int TaskbarState()
    {
        var d = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>() };
        return (int)SHAppBarMessage(4, ref d);
    }

    // ── The runner's own settings ─────────────────────────────

    public static void HighContrast(bool on)
    {
        var hc = new HIGHCONTRAST { cbSize = Marshal.SizeOf<HIGHCONTRAST>() };
        SystemParametersInfo(0x42, hc.cbSize, ref hc, 0);
        hc.dwFlags = on ? hc.dwFlags | 1 : hc.dwFlags & ~1;
        SystemParametersInfo(0x43, hc.cbSize, ref hc, 2);
    }

    public static void Resolution(int w, int h)
    {
        var d = new DEVMODE { dmSize = (short)Marshal.SizeOf<DEVMODE>(), dmPelsWidth = w, dmPelsHeight = h, dmFields = 0x180000 };
        ChangeDisplaySettings(ref d, 0);
    }

    private delegate bool EnumProc(IntPtr h, IntPtr l);
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] private struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Explicit)]
    private struct INPUT
    {
        [FieldOffset(0)] public uint type;
        [FieldOffset(8)] public MOUSEINPUT mi;
        [FieldOffset(8)] public KEYBDINPUT ki;
    }
    [StructLayout(LayoutKind.Sequential)] private struct APPBARDATA { public int cbSize; public IntPtr hWnd; public uint uCallbackMessage, uEdge; public Box rc; public IntPtr lParam; }
    [StructLayout(LayoutKind.Sequential)] private struct HIGHCONTRAST { public int cbSize, dwFlags; public IntPtr lpszDefaultScheme; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency, dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
    }

    [DllImport("user32.dll")] private static extern uint SendInput(uint n, INPUT[] inputs, int size);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int i);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc p, IntPtr l);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumProc p, IntPtr l);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h, out Box r);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr h, uint f);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr c);
    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")] private static extern bool SystemParametersInfo(uint a, int p, out Box b, uint f);
    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")] private static extern bool SystemParametersInfo(uint a, int p, ref HIGHCONTRAST h, uint f);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int ChangeDisplaySettings(ref DEVMODE d, int flags);
    [DllImport("user32.dll")] private static extern int GetDisplayConfigBufferSizes(uint flags, out int paths, out int modes);
    [DllImport("user32.dll")] private static extern int QueryDisplayConfig(uint flags, ref int paths, byte[] path, ref int modes, byte[] mode, IntPtr topology);
    [DllImport("user32.dll")] private static extern int DisplayConfigGetDeviceInfo([In, Out] int[] packet);
    [DllImport("user32.dll")] private static extern int DisplayConfigSetDeviceInfo(int[] packet);
    [DllImport("shell32.dll")] private static extern int SHQueryUserNotificationState(out int state);
    [DllImport("shell32.dll")] private static extern IntPtr SHAppBarMessage(uint m, ref APPBARDATA d);
}
