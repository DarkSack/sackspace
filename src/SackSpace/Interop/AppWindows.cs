using System.Runtime.InteropServices;
using System.Text;

namespace SackSpace.Interop;

/// <summary>What the Dock needs to know about another app's window: title, AppUserModelID, virtual desktop.</summary>
internal static class AppWindows
{
    private static readonly Lazy<IVirtualDesktopManager?> Desktops = new(() =>
    {
        try { return (IVirtualDesktopManager?)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("aa509086-5ca9-4c25-8f95-589d3c07b48a"))!); }
        catch (COMException) { return null; }
    });

    public static string Title(IntPtr hwnd)
    {
        var sb = new StringBuilder(256);
        Native.GetWindowText(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    /// <summary>Shown where the taskbar would show it: visible, titled, unowned, not a tool window, not cloaked, on this virtual desktop
    /// (or on any, when onlyThisDesktop is false: the shell cloaks the windows of the other desktops).</summary>
    public static bool IsAppWindow(IntPtr h, bool onlyThisDesktop = true)
    {
        if (!Native.IsWindowVisible(h) || Native.GetWindowTextLength(h) == 0) return false;
        var owner = Native.GetWindow(h, Native.GW_OWNER);
        if (owner != IntPtr.Zero && Native.IsWindowVisible(owner)) return false;
        var ex = (long)Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE);
        if ((ex & Native.WS_EX_TOOLWINDOW) != 0 && (ex & Native.WS_EX_APPWINDOW) == 0) return false;
        var here = true;
        if (Desktops.Value is { } d)
            try { if (d.IsWindowOnCurrentVirtualDesktop(h, out var on) == 0) here = on; }
            catch (COMException) { }
        var cloaked = Native.DwmGetWindowAttribute(h, Native.DWMWA_CLOAKED, out var c, sizeof(int)) == 0 && c != 0;
        if (cloaked && (onlyThisDesktop || here)) return false;
        return here || !onlyThisDesktop;
    }

    /// <summary>False only when Windows says the window is on another virtual desktop.</summary>
    public static bool OnCurrentDesktop(IntPtr h)
    {
        if (Desktops.Value is not { } d) return true;
        try { return d.IsWindowOnCurrentVirtualDesktop(h, out var on) != 0 || on; }
        catch (COMException) { return true; }
    }

    /// <summary>The window's AppUserModelID (Store apps, and desktop apps that set one); null when it has none.</summary>
    public static string? AppUserModelId(IntPtr hwnd) => Property(hwnd, 5);

    /// <summary>The name, icon and command the window gives for its app (System.AppUserModel.Relaunch*).</summary>
    public static SackSpace.Core.Dock.Relaunch? Relaunch(IntPtr hwnd) =>
        SackSpace.Core.Dock.Relaunch.From(Property(hwnd, 4), Property(hwnd, 3), Property(hwnd, 2), System.IO.File.Exists);

    /// <summary>A text property of the System.AppUserModel set.</summary>
    private static string? Property(IntPtr hwnd, uint pid)
    {
        var iid = typeof(IPropertyStore).GUID;
        if (SHGetPropertyStoreForWindow(hwnd, ref iid, out var store) != 0 || store is null) return null;
        try
        {
            var key = new PropertyKey { Fmtid = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Pid = pid };
            if (store.GetValue(ref key, out var pv) != 0) return null;
            try { return pv.Vt == 31 /* VT_LPWSTR */ ? Marshal.PtrToStringUni(pv.Pointer) : null; }
            finally { PropVariantClear(ref pv); }
        }
        finally { Marshal.ReleaseComObject(store); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey { public Guid Fmtid; public uint Pid; }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropVariant { public ushort Vt; public ushort R1, R2, R3; public IntPtr Pointer; public IntPtr Pointer2; }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
    }

    [ComImport, Guid("a5cd92ff-29be-454c-8d04-d82879fb3f1b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IVirtualDesktopManager
    {
        [PreserveSig] int IsWindowOnCurrentVirtualDesktop(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] out bool onCurrent);
    }

    [DllImport("shell32.dll")]
    private static extern int SHGetPropertyStoreForWindow(IntPtr hwnd, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore? store);

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PropVariant pv);
}
