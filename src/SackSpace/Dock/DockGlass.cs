using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using SackSpace.Interop;
using SackSpace.Services;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using WinRT;

namespace SackSpace.Docking;

/// <summary>
/// Live glass under a layered window: what is behind it, blurred by the DWM, with smooth corners of any
/// radius and the theme's tint. WPF cannot blur what is behind a window, so this is a second window, right
/// under the WPF one and transparent to clicks, that holds only a Windows.UI.Composition backdrop. The
/// DWM draws it: SackSpace's software rendering is not involved (docs/diseno/dock.md, «Material»).
/// </summary>
internal sealed class DockGlass : IDisposable
{
    private static Compositor? _compositor;
    private static IntPtr _queue;
    private static bool _unavailable;

    private readonly IntPtr _hwnd;
    private readonly DesktopWindowTarget _target;
    private readonly SpriteVisual _blur, _tint;
    private readonly CompositionRoundedRectangleGeometry _shape;
    private readonly CompositionColorBrush _color;
    private bool _visible;

    /// <summary>Null when Windows cannot do it (before Windows 11, or composition failed): the caller draws an opaque tint.</summary>
    public static DockGlass? Create()
    {
        if (_unavailable || Environment.OSVersion.Version.Build < 22000) return null;
        try { return new DockGlass(); }
        catch (Exception ex)
        {
            _unavailable = true;
            Log.Warn("Dock: sin cristal en vivo; se usa el tinte opaco", ex);
            return null;
        }
    }

    private DockGlass()
    {
        if (_compositor is null)
        {
            // The compositor needs a DispatcherQueue on this thread; WPF's message loop pumps it.
            Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(new DispatcherQueueOptions { Size = Marshal.SizeOf<DispatcherQueueOptions>(), ThreadType = 2 }, out _queue));
            _compositor = new Compositor();
        }
        _hwnd = CreateWindowEx(WS_EX_NOREDIRECTIONBITMAP | WS_EX_LAYERED | WS_EX_TRANSPARENT | (uint)(Native.WS_EX_TOOLWINDOW | DockNative.WS_EX_NOACTIVATE | DockNative.WS_EX_TOPMOST),
            "Static", "", WS_POPUP, 0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        if (_hwnd == IntPtr.Zero) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        SetLayeredWindowAttributes(_hwnd, 0, 255, LWA_ALPHA);
        var on = 1;
        Marshal.ThrowExceptionForHR(Native.DwmSetWindowAttribute(_hwnd, DWMWA_USE_HOSTBACKDROPBRUSH, ref on, sizeof(int)));

        var interop = (ICompositorDesktopInterop)Marshal.GetObjectForIUnknown(((IWinRTObject)_compositor).NativeObject.ThisPtr);
        Marshal.ThrowExceptionForHR(interop.CreateDesktopWindowTarget(_hwnd, false, out var target));
        try { _target = DesktopWindowTarget.FromAbi(target); }
        finally { Marshal.Release(target); }

        _shape = _compositor.CreateRoundedRectangleGeometry();
        _color = _compositor.CreateColorBrush();
        _blur = _compositor.CreateSpriteVisual();
        _blur.Brush = _compositor.CreateHostBackdropBrush();
        _blur.Clip = _compositor.CreateGeometricClip(_shape);
        _tint = _compositor.CreateSpriteVisual();
        _tint.Brush = _color;
        _blur.Children.InsertAtTop(_tint);
        _target.Root = _blur;
    }

    public void Tint(Color c) => _color.Color = Windows.UI.Color.FromArgb(c.A, c.R, c.G, c.B);

    /// <summary>Covers the same screen rectangle as the window above it and draws the glass at <paramref name="shape"/>, all in physical pixels.</summary>
    public void Place(IntPtr above, int x, int y, int width, int height, Rect shape, double corner)
    {
        var size = new Vector2((float)shape.Width, (float)shape.Height);
        if (_blur.Size != size) _blur.Size = _tint.Size = _shape.Size = size;
        _shape.CornerRadius = new Vector2((float)Math.Min(corner, Math.Min(shape.Width, shape.Height) / 2));
        _blur.Offset = new Vector3((float)shape.X, (float)shape.Y, 0);
        Native.SetWindowPos(_hwnd, above, x, y, width, height, Native.SWP_NOACTIVATE);
    }

    public void Show(bool visible)
    {
        if (visible == _visible) return;
        _visible = visible;
        Native.ShowWindow(_hwnd, visible ? SW_SHOWNOACTIVATE : SW_HIDE);
    }

    public void Dispose()
    {
        _target.Dispose();
        _blur.Dispose();
        _tint.Dispose();
        DestroyWindow(_hwnd);
    }

    private const uint WS_POPUP = 0x80000000, WS_EX_TRANSPARENT = 0x20, WS_EX_LAYERED = 0x80000, WS_EX_NOREDIRECTIONBITMAP = 0x200000, LWA_ALPHA = 2;
    private const int DWMWA_USE_HOSTBACKDROPBRUSH = 17, SW_HIDE = 0, SW_SHOWNOACTIVATE = 4;

    [StructLayout(LayoutKind.Sequential)]
    private struct DispatcherQueueOptions { public int Size, ThreadType, ApartmentType; }

    [DllImport("CoreMessaging.dll")]
    private static extern int CreateDispatcherQueueController(DispatcherQueueOptions options, out IntPtr controller);

    [DllImport("user32.dll", EntryPoint = "CreateWindowExW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowEx(uint exStyle, string className, string title, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint key, byte alpha, uint flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(IntPtr hwnd);

    [ComImport, Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ICompositorDesktopInterop
    {
        [PreserveSig] int CreateDesktopWindowTarget(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool topmost, out IntPtr target);
    }
}
