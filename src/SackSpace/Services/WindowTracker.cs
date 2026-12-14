using System.Windows.Interop;
using SackSpace.Core.Dock;
using SackSpace.Interop;

namespace SackSpace.Services;

/// <summary>
/// The open app windows, kept current by shell hook messages (no polling), for the Dock.
/// Measured in the Phase 2 prototype: 18 ms to list 9 windows at start, nothing while idle (docs/diseno/adr-0001-dock.md).
/// Lives on the UI thread; Changed fires there.
/// </summary>
public sealed class WindowTracker : IDisposable
{
    private const int HSHELL_WINDOWCREATED = 1, HSHELL_WINDOWDESTROYED = 2, HSHELL_WINDOWACTIVATED = 4,
        HSHELL_REDRAW = 6, HSHELL_WINDOWREPLACED = 13, HSHELL_RUDEAPPACTIVATED = 0x8004, HSHELL_FLASH = 0x8006;

    private readonly HwndSource _source;
    private readonly int _shellMessage;
    private readonly uint _ownPid = (uint)Environment.ProcessId;
    private readonly Dictionary<IntPtr, OpenWindow> _windows = new();
    private readonly HashSet<IntPtr> _flashing = new();

    public IReadOnlyCollection<OpenWindow> Windows => _windows.Values;
    /// <summary>Windows asking for attention (their taskbar button would flash) until they come to the front.</summary>
    public IReadOnlySet<IntPtr> Flashing => _flashing;
    public event Action? Changed;

    public WindowTracker()
    {
        _source = new HwndSource(new HwndSourceParameters("SackSpaceWindowTracker") { ParentWindow = Native.HWND_MESSAGE, WindowStyle = 0 });
        Native.EnumWindows((h, _) => { Consider(h); return true; }, IntPtr.Zero);
        _shellMessage = (int)Native.RegisterWindowMessage("SHELLHOOK");
        _source.AddHook(Hook);
        Native.RegisterShellHookWindow(_source.Handle);
    }

    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != _shellMessage) return IntPtr.Zero;
        var code = (int)wParam.ToInt64();
        var target = lParam;
        var changed = code switch
        {
            HSHELL_WINDOWDESTROYED => _windows.Remove(target) | _flashing.Remove(target),
            HSHELL_FLASH => _flashing.Add(target) | Consider(target),
            HSHELL_WINDOWACTIVATED or HSHELL_RUDEAPPACTIVATED => _flashing.Remove(target) | Consider(target),
            HSHELL_WINDOWCREATED or HSHELL_REDRAW or HSHELL_WINDOWREPLACED => Consider(target),
            _ => false,
        };
        // A new window is often still invisible when the message comes: look again shortly.
        if (code == HSHELL_WINDOWCREATED && !_windows.ContainsKey(target))
            _ = Task.Delay(400).ContinueWith(_ => _source.Dispatcher.BeginInvoke(() => { if (Consider(target)) Changed?.Invoke(); }));
        if (changed) Changed?.Invoke();
        return IntPtr.Zero;
    }

    /// <summary>Adds, refreshes or drops one window; true when the list changed.</summary>
    private bool Consider(IntPtr h)
    {
        if (!AppWindows.IsAppWindow(h)) return _windows.Remove(h);
        Native.GetWindowThreadProcessId(h, out var pid);
        if (pid == _ownPid) return false;
        var title = AppWindows.Title(h);
        if (_windows.TryGetValue(h, out var old) && old.Title == title) return false;
        _windows[h] = old is null
            ? new OpenWindow(h.ToInt64(), Native.ProcessPath(pid), AppWindows.AppUserModelId(h), title)
            : old with { Title = title };
        return true;
    }

    public void Dispose()
    {
        Native.DeregisterShellHookWindow(_source.Handle);
        _source.RemoveHook(Hook);
        _source.Dispose();
    }
}
