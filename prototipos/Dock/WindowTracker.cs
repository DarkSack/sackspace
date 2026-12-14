using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Interop;
using SackSpace.Interop;

namespace DockPrototipo;

/// <summary>A top-level window that counts as an app (the ones the Windows taskbar would show).</summary>
internal sealed record TrackedWindow(IntPtr Hwnd, uint Pid, string? Path, string? Aumid, string Title)
{
    /// <summary>Grouping key: the AppUserModelID when the window has one, else the exe path.</summary>
    public string Key => Aumid ?? Path ?? $"pid:{Pid}";
}

/// <summary>
/// The open app windows, kept current by shell hook messages (no polling).
/// Prototype of IWindowTracker from docs/diseno/dock.md.
/// </summary>
internal sealed class WindowTracker : IDisposable
{
    private const int HSHELL_WINDOWCREATED = 1, HSHELL_WINDOWDESTROYED = 2, HSHELL_WINDOWACTIVATED = 4,
        HSHELL_REDRAW = 6, HSHELL_RUDEAPPACTIVATED = 0x8004, HSHELL_FLASH = 0x8006, HSHELL_WINDOWREPLACED = 13;

    private readonly HwndSource _host;
    private readonly int _shellMessage;
    private readonly uint _ownPid = (uint)Environment.ProcessId;
    private readonly Dictionary<IntPtr, TrackedWindow> _windows = new();
    private readonly IVirtualDesktopManager? _desktops;

    public IReadOnlyCollection<TrackedWindow> Windows => _windows.Values;
    public HashSet<IntPtr> Flashing { get; } = new();
    public event Action? Changed;

    // Bench counters.
    public int Events { get; private set; }
    public double EventMs { get; private set; }
    public double EnumMs { get; }

    public WindowTracker(HwndSource host)
    {
        _host = host;
        try { _desktops = (IVirtualDesktopManager)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("aa509086-5ca9-4c25-8f95-589d3c07b48a"))!)!; }
        catch { _desktops = null; }

        var sw = Stopwatch.StartNew();
        Native.EnumWindows((h, _) => { Consider(h); return true; }, IntPtr.Zero);
        EnumMs = sw.Elapsed.TotalMilliseconds;

        _shellMessage = (int)Native.RegisterWindowMessage("SHELLHOOK");
        Win32.RegisterShellHookWindow(host.Handle);
        host.AddHook(Hook);
    }

    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != _shellMessage) return IntPtr.Zero;
        var sw = Stopwatch.StartNew();
        Events++;
        var code = (int)wParam.ToInt64();
        var target = lParam;
        var changed = code switch
        {
            HSHELL_WINDOWDESTROYED => _windows.Remove(target) | Flashing.Remove(target),
            HSHELL_FLASH => Flashing.Add(target) | Consider(target),
            HSHELL_WINDOWACTIVATED or HSHELL_RUDEAPPACTIVATED => Flashing.Remove(target) | Consider(target),
            HSHELL_WINDOWCREATED or HSHELL_REDRAW or HSHELL_WINDOWREPLACED => Consider(target),
            _ => false,
        };
        // A new window is often still invisible when the message comes: look again shortly.
        if (code == HSHELL_WINDOWCREATED && !_windows.ContainsKey(target))
            _ = Task.Delay(400).ContinueWith(_ => _host.Dispatcher.BeginInvoke(() => { if (Consider(target)) Changed?.Invoke(); }));
        EventMs += sw.Elapsed.TotalMilliseconds;
        if (changed) Changed?.Invoke();
        return IntPtr.Zero;
    }

    /// <summary>Adds, refreshes or drops one window; true when the list changed.</summary>
    private bool Consider(IntPtr h)
    {
        if (!IsAppWindow(h)) return _windows.Remove(h);
        Native.GetWindowThreadProcessId(h, out var pid);
        if (pid == _ownPid) return false;
        var title = Win32.Title(h);
        if (_windows.TryGetValue(h, out var old) && old.Title == title) return false;
        _windows[h] = old is null
            ? new TrackedWindow(h, pid, Native.ProcessPath(pid), Win32.AppUserModelId(h), title)
            : old with { Title = title };
        return true;
    }

    private bool IsAppWindow(IntPtr h)
    {
        if (!Native.IsWindowVisible(h) || Win32.GetWindowTextLength(h) == 0) return false;
        var owner = Win32.GetWindow(h, Win32.GW_OWNER);
        if (owner != IntPtr.Zero && Native.IsWindowVisible(owner)) return false;
        var ex = (long)Native.GetWindowLongPtr(h, Win32.GWL_EXSTYLE);
        if ((ex & Win32.WS_EX_TOOLWINDOW) != 0 && (ex & Win32.WS_EX_APPWINDOW) == 0) return false;
        if (Native.DwmGetWindowAttribute(h, Native.DWMWA_CLOAKED, out var cloaked, sizeof(int)) == 0 && cloaked != 0) return false;
        if (_desktops is not null)
            try { if (_desktops.IsWindowOnCurrentVirtualDesktop(h, out var here) == 0 && !here) return false; }
            catch (COMException) { }
        return true;
    }

    public void Dispose()
    {
        _host.RemoveHook(Hook);
        Win32.DeregisterShellHookWindow(_host.Handle);
    }

    [ComImport, Guid("a5cd92ff-29be-454c-8d04-d82879fb3f1b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IVirtualDesktopManager
    {
        [PreserveSig] int IsWindowOnCurrentVirtualDesktop(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] out bool onCurrent);
    }
}

internal static class Win32
{
    public const uint GW_OWNER = 4;
    public const int GWL_EXSTYLE = -20, SW_MINIMIZE = 6, SW_RESTORE = 9;
    public const long WS_EX_TOOLWINDOW = 0x80, WS_EX_APPWINDOW = 0x40000, WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOPMOST = 0x8;

    [DllImport("user32.dll")] public static extern bool RegisterShellHookWindow(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool DeregisterShellHookWindow(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowTextLength(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int max);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hwnd, int cmd);

    public static string Title(IntPtr h)
    {
        var sb = new StringBuilder(256);
        GetWindowText(h, sb, sb.Capacity);
        return sb.ToString();
    }

    /// <summary>The window's AppUserModelID (Store apps, and desktop apps that set one); null when it has none.</summary>
    public static string? AppUserModelId(IntPtr hwnd)
    {
        var iid = typeof(IPropertyStore).GUID;
        if (SHGetPropertyStoreForWindow(hwnd, ref iid, out var store) != 0 || store is null) return null;
        try
        {
            var key = new PropertyKey(new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), 5);
            if (store.GetValue(ref key, out var pv) != 0) return null;
            try { return pv.Vt == 31 ? Marshal.PtrToStringUni(pv.Pointer) : null; }
            finally { PropVariantClear(ref pv); }
        }
        finally { Marshal.ReleaseComObject(store); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey(Guid fmtid, uint pid) { public Guid Fmtid = fmtid; public uint Pid = pid; }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropVariant { public ushort Vt; public ushort R1, R2, R3; public IntPtr Pointer; public IntPtr Pointer2; }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
    }

    [DllImport("shell32.dll")]
    private static extern int SHGetPropertyStoreForWindow(IntPtr hwnd, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore? store);

    [DllImport("ole32.dll")] private static extern int PropVariantClear(ref PropVariant pv);
}
