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
    /// <summary>The window in front. While that is one of SackSpace's own (the desktop, the Dock), the app that was, like the taskbar does.</summary>
    public IntPtr Active { get; private set; }

    /// <summary>Off: windows on the other virtual desktops count too. Setting it lists the windows again.</summary>
    public bool OnlyThisDesktop
    {
        get => _onlyThisDesktop;
        set { if (value != _onlyThisDesktop) { _onlyThisDesktop = value; Refresh(); } }
    }
    private bool _onlyThisDesktop = true;

    /// <summary>Lists every window again (after a switch of virtual desktop, which sends no shell message).</summary>
    public void Refresh()
    {
        _windows.Clear();
        Native.EnumWindows((h, _) => { Consider(h); return true; }, IntPtr.Zero);
        Changed?.Invoke();
    }

    public WindowTracker()
    {
        _source = new HwndSource(new HwndSourceParameters("SackSpaceWindowTracker") { ParentWindow = Native.HWND_MESSAGE, WindowStyle = 0 });
        Native.EnumWindows((h, _) => { Consider(h); return true; }, IntPtr.Zero);
        _shellMessage = (int)Native.RegisterWindowMessage("SHELLHOOK");
        _source.AddHook(Hook);
        Native.RegisterShellHookWindow(_source.Handle);
        ReadActive();
    }

    /// <summary>After a shell message or the foreground event (which also comes when the focus goes back without a message): true if it changed.</summary>
    private bool ReadActive()
    {
        var front = Native.GetForegroundWindow();
        if (front == IntPtr.Zero) return false;
        Native.GetWindowThreadProcessId(front, out var pid);
        if (pid == _ownPid && !AppWindows.IsAppWindow(front))
        {
            if (Active != IntPtr.Zero) return false;
            // Just started: the app on top, because windows are listed from the top down.
            front = _windows.Keys.FirstOrDefault(h => !Native.IsIconic(h));
        }
        if (front == Active) return false;
        Active = front;
        return true;
    }

    public void ForegroundChanged()
    {
        if (ReadActive()) Changed?.Invoke();
    }

    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != _shellMessage) return IntPtr.Zero;
        var code = (int)wParam.ToInt64();
        var target = lParam;
        // Asked, not taken from the message, which can say 0 with the focus still in an app.
        var activated = (code is HSHELL_WINDOWACTIVATED or HSHELL_RUDEAPPACTIVATED) && ReadActive();
        // A switch of virtual desktop sends no shell message, but some window comes to the front (or none, on an
        // empty desktop): a window we did not list, or one of ours now on another desktop, means list again.
        // One IsWindowOnCurrentVirtualDesktop per listed window and activation; the undocumented
        // IVirtualDesktopNotification would avoid even that.
        if (code is HSHELL_WINDOWACTIVATED or HSHELL_RUDEAPPACTIVATED
            && ((target != IntPtr.Zero && !_windows.ContainsKey(target) && AppWindows.IsAppWindow(target))
                || (_onlyThisDesktop && _windows.Keys.Any(h => !AppWindows.OnCurrentDesktop(h)))))
        {
            _flashing.Remove(target);
            Refresh();
            return IntPtr.Zero;
        }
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
        if (changed || activated) Changed?.Invoke();
        return IntPtr.Zero;
    }

    /// <summary>Adds, refreshes or drops one window; true when the list changed.</summary>
    private bool Consider(IntPtr h)
    {
        if (!AppWindows.IsAppWindow(h, _onlyThisDesktop)) return _windows.Remove(h);
        Native.GetWindowThreadProcessId(h, out var pid);
        if (pid == _ownPid) return false;
        var title = AppWindows.Title(h);
        if (_windows.TryGetValue(h, out var old) && old.Title == title) return false;
        _windows[h] = old is null ? Identify(h, pid, title) : old with { Title = title };
        return true;
    }

    /// <summary>Which app a window is: the window's AUMID, else its packaged process's, else the exe (or the parent's, for helpers).</summary>
    private static OpenWindow Identify(IntPtr h, uint pid, string title)
    {
        var path = Native.ProcessPath(pid);
        var aumid = AppWindows.AppUserModelId(h) ?? Native.ProcessAumid(pid);
        // Also with an AUMID: Steam's CEF helper sets one the shell cannot name, so the name came from the helper.
        if (path is not null && System.IO.File.Exists(path))
        {
            var parent = Native.ParentPid(pid);
            var parentPath = parent == 0 ? null : Native.ProcessPath(parent);
            if (HelperProcess.BelongsToParent(path, System.Diagnostics.FileVersionInfo.GetVersionInfo(path).FileDescription, parentPath)) path = parentPath;
        }
        return new OpenWindow(h.ToInt64(), path, aumid, title) { Relaunch = AppWindows.Relaunch(h) };
    }

    public void Dispose()
    {
        Native.DeregisterShellHookWindow(_source.Handle);
        _source.RemoveHook(Hook);
        _source.Dispose();
    }
}
