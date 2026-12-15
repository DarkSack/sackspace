using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using SackSpace.Core;
using SackSpace.Core.Model;
using SackSpace.Interop;
using SackSpace.Services;
using SackSpace.Settings;
using Rect = SackSpace.Core.Rect;

namespace SackSpace.Shell;

/// <summary>
/// One DesktopHost per monitor, and the state they share: which workspace is shown,
/// whether the panels are raised over the windows, and edit mode.
/// </summary>
public sealed class HostManager
{
    private readonly AppServices _services;
    private readonly List<DesktopHost> _hosts = new();
    private readonly DispatcherTimer _displayDebounce = new() { Interval = TimeSpan.FromMilliseconds(900) };
    private SettingsWindow? _settings;
    private bool _show = true;
    private HashSet<string> _resting = [];

    /// <summary>Monitors that have a host, primary first.</summary>
    public IReadOnlyList<MonitorInfo> Monitors { get; private set; } = [];
    public IReadOnlyList<DesktopHost> Hosts => _hosts;
    public IEnumerable<HostView> Views => _hosts.Select(h => h.View);
    public HostView? PrimaryView => _hosts.FirstOrDefault()?.View;

    public bool IsEditing { get; private set; }
    public bool IsRaised { get; private set; }
    /// <summary>When the panels last went down because another app took the focus.</summary>
    public DateTime LastAutoLower { get; private set; }

    /// <summary>Raised, edit mode or the active workspace changed.</summary>
    public event Action? StateChanged;
    /// <summary>Another workspace came up (by hand, shortcut or automatically).</summary>
    public event Action<Workspace>? WorkspaceSwitched;

    private AppConfig Config => _services.Session.Config;
    private string PrimaryKey => Monitors.FirstOrDefault()?.Key ?? MonitorKeys.Primary;
    public List<Workspace> WorkspacesOn(string monitor) => ScreenWorkspaces.ForMonitor(Config, monitor);
    public Workspace? WorkspaceOn(string monitor) => ScreenWorkspaces.Active(Config, monitor);

    public HostManager(AppServices services)
    {
        _services = services;
        _displayDebounce.Tick += (_, _) => { _displayDebounce.Stop(); OnDisplaysChanged(); };
        // Monitors plugged, unplugged, resized, rescaled; the taskbar moved.
        SystemEvents.DisplaySettingsChanged += (_, _) => Restart(_displayDebounce);
        SystemEvents.UserPreferenceChanged += (_, e) => { if (e.Category == UserPreferenceCategory.Desktop) Restart(_displayDebounce); };
    }

    private static void Restart(DispatcherTimer t) =>
        Application.Current?.Dispatcher.BeginInvoke(() => { t.Stop(); t.Start(); });

    /// <param name="show">False for --snapshot: the views are built and laid out but no window appears.</param>
    public void Build(bool show = true) => Build(Interop.Monitors.All(), show);

    private void Build(IReadOnlyList<MonitorInfo> all, bool show)
    {
        _show = show;
        Monitors = Config.General.UseAllMonitors ? all : all.Take(1).ToList();
        InitializeWorkspaces();
        foreach (var m in Monitors)
        {
            var host = new DesktopHost(this, _services, m);
            _hosts.Add(host);
            if (show) host.Show();
            else
            {
                host.View.Measure(host.View.AreaSize);
                host.View.Arrange(new System.Windows.Rect(host.View.AreaSize));
            }
        }
        UpdateBar();
        foreach (var v in Views)
        {
            v.UpdateWallpaper();
            if (WorkspaceOn(v.Monitor.Key) is { } ws) v.ShowWorkspace(ws, 0, animate: show);
        }
        Log.Info($"Escritorio listo en {Monitors.Count} pantalla(s)");
    }

    public void CloseAll()
    {
        IsRaised = IsEditing = false;
        _resting = []; // new views start visible
        foreach (var h in _hosts)
        {
            h.View.DisposeAll();
            h.AllowClose = true;
            h.Close();
        }
        _hosts.Clear();
    }

    /// <summary>New monitors or work areas: rebuilt only if something really changed.</summary>
    private void OnDisplaysChanged()
    {
        var all = Interop.Monitors.All();
        var wanted = Config.General.UseAllMonitors ? all : all.Take(1).ToList();
        if (wanted.SequenceEqual(Monitors)) return;
        Rebuild();
    }

    public void Rebuild()
    {
        var previous = Config.ActiveWorkspaceId;
        Log.Info("Las pantallas cambiaron: se rehace el escritorio");
        CloseAll();
        Build(_show);
        _services.ApplyTheme(false);
        StateChanged?.Invoke();
        if (Config.ActiveWorkspaceId != previous && Config.ActiveWorkspace is { } active) WorkspaceSwitched?.Invoke(active);
    }

    public void OnExplorerRestarted()
    {
        foreach (var h in _hosts)
        {
            h.AttachToDesktop();
            h.Place();
        }
    }

    public void OnWallpaperChanged()
    {
        foreach (var v in Views) v.UpdateWallpaper();
    }

    public void RefreshTints()
    {
        foreach (var v in Views)
        foreach (var p in v.Panels) p.ApplyTint();
    }

    public void ReloadIcons()
    {
        foreach (var v in Views) v.ReloadIcons();
    }

    /// <summary>
    /// A screen hidden behind a maximized or full-screen window stops drawing its panels
    /// (a transparent window is redrawn in software on every change, seen or not).
    /// Raised panels always show.
    /// </summary>
    public void UpdateResting()
    {
        var covered = Config.General.RestBehindWindows && !IsRaised ? CoveringWindows.Monitors(Monitors) : [];
        if (covered.SetEquals(_resting)) return;
        _resting = covered;
        foreach (var v in Views) v.SetResting(covered.Contains(v.Monitor.Key));
        Log.Info($"Pantallas en reposo: {covered.Count} de {Monitors.Count}");
    }

    // ── Bar ──────────────────────────────────────────────────

    /// <summary>Each display has its own selection, even when the list is shared.</summary>
    public void UpdateBar()
    {
        foreach (var v in Views)
        {
            if (Config.General.ShowWorkspaceBar)
            {
                if (v.Bar is null) v.SetBar(new WorkspaceBar(this, _services, v));
                else v.Bar.Rebuild();
            }
            else v.SetBar(null);
        }
    }

    // ── Modes ────────────────────────────────────────────────

    public void SetEditing(bool editing) => ApplyMode(raised: editing, editing: editing);

    /// <summary>Lowering also ends edit mode.</summary>
    public void SetRaised(bool raised) => ApplyMode(raised, editing: raised && IsEditing);

    public void ToggleRaised() => SetRaised(!IsRaised);

    private void ApplyMode(bool raised, bool editing)
    {
        if (raised == IsRaised && editing == IsEditing) return;
        var raiseChanged = raised != IsRaised;
        IsRaised = raised;
        IsEditing = editing;
        foreach (var h in _hosts)
        {
            if (raiseChanged) h.SetRaised(raised);
            h.View.SetMode(raised, editing);
        }
        if (raiseChanged) UpdateResting();
        if (raised && raiseChanged) HostUnderMouse()?.FocusHost();
        StateChanged?.Invoke();
    }

    /// <summary>
    /// Windows will not keep a window owned by the desktop above the others, so raised
    /// panels go down as soon as another app takes the focus (like Windows' own widgets).
    /// </summary>
    public void OnHostDeactivated()
    {
        if (!IsRaised) return;
        Application.Current.Dispatcher.BeginInvoke(() =>
        {
            Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out var pid);
            if (!IsRaised || pid == Environment.ProcessId) return; // another host, a dialog, a menu
            LastAutoLower = DateTime.UtcNow;
            SetRaised(false);
        }, DispatcherPriority.Background);
    }

    private DesktopHost? HostUnderMouse()
    {
        var p = System.Windows.Forms.Cursor.Position;
        return _hosts.FirstOrDefault(h => p.X >= h.Monitor.Bounds.Left && p.X < h.Monitor.Bounds.Right
                                          && p.Y >= h.Monitor.Bounds.Top && p.Y < h.Monitor.Bounds.Bottom)
               ?? _hosts.FirstOrDefault();
    }

    // ── Workspaces ───────────────────────────────────────────

    private void InitializeWorkspaces()
    {
        ScreenWorkspaces.Initialize(Config, PrimaryKey, Monitors.Select((m, i) => (m.Key, Name: m.Label(i))).ToDictionary(m => m.Key, m => m.Name));
        _services.Session.MarkDirty();
    }

    public void SwitchTo(string id, string? monitor = null)
    {
        monitor ??= PrimaryKey;
        var list = WorkspacesOn(monitor);
        var from = list.FindIndex(w => w.Id == WorkspaceOn(monitor)?.Id);
        var to = list.FindIndex(w => w.Id == id);
        if (to < 0 || to == from) return;
        ScreenWorkspaces.Select(Config, monitor, id);
        _services.Session.MarkDirty();
        if (monitor == PrimaryKey)
        {
            Config.ActiveWorkspaceId = id;
            _services.ApplyTheme(animate: true);
        }
        var direction = Math.Sign(to - from);
        var view = Views.FirstOrDefault(v => v.Monitor.Key == monitor);
        view?.ShowWorkspace(list[to], direction, animate: _show);
        view?.Bar?.Update();
        if (!Config.General.ShowWorkspaceBar) view?.ShowSnackbar(list[to].Name);
        StateChanged?.Invoke();
        if (monitor == PrimaryKey) WorkspaceSwitched?.Invoke(list[to]);
    }

    public void SwitchToNumber(int number, string? monitor = null)
    {
        monitor ??= HostUnderMouse()?.Monitor.Key ?? PrimaryKey;
        var list = WorkspacesOn(monitor);
        if (number >= 1 && number <= list.Count) SwitchTo(list[number - 1].Id, monitor);
    }

    public void Next(string? monitor = null) => Step(+1, monitor);
    public void Previous(string? monitor = null) => Step(-1, monitor);

    private void Step(int delta, string? monitor)
    {
        monitor ??= HostUnderMouse()?.Monitor.Key ?? PrimaryKey;
        var list = WorkspacesOn(monitor);
        if (list.Count < 2) return;
        var i = list.FindIndex(w => w.Id == WorkspaceOn(monitor)?.Id);
        SwitchTo(list[((i + delta) % list.Count + list.Count) % list.Count].Id, monitor);
    }

    /// <summary>After the workspace list or the whole config changed.</summary>
    public void ReloadAll()
    {
        var previous = Config.ActiveWorkspaceId;
        InitializeWorkspaces();
        UpdateBar();
        _services.ApplyTheme(animate: false);
        foreach (var v in Views) v.ReloadPanels();
        _services.Timers.Reschedule();
        StateChanged?.Invoke();
        if (Config.ActiveWorkspaceId != previous && Config.ActiveWorkspace is { } active) WorkspaceSwitched?.Invoke(active);
    }

    // ── Panels ───────────────────────────────────────────────

    public (MonitorInfo Monitor, Rect Bounds)? PreviewPanelMove(PanelState panel, MonitorInfo source, Point cursor, Point grab)
    {
        var target = Views.FirstOrDefault(v => v.Monitor.Key != source.Key
            && cursor.X >= v.Monitor.Bounds.Left && cursor.X < v.Monitor.Bounds.Right
            && cursor.Y >= v.Monitor.Bounds.Top && cursor.Y < v.Monitor.Bounds.Bottom);
        Rect? spot = null;
        if (target is not null)
        {
            var m = target.Monitor;
            var area = new Rect(m.WorkArea.Left, m.WorkArea.Top, m.WorkArea.Width, m.WorkArea.Height);
            var raw = LayoutMath.DragToMonitor(panel.Bounds, area, m.Scale, cursor.X, cursor.Y, grab.X, grab.Y);
            spot = LayoutMath.SnapMove(raw, target.Panels.Select(p => p.Bounds), target.LayoutBounds);
        }
        foreach (var view in Views) view.ShowPanelDrop(view == target ? spot : null);
        return target is not null && spot is { } bounds ? (target.Monitor, bounds) : null;
    }

    public void ClearPanelDrop()
    {
        foreach (var view in Views) view.ShowPanelDrop(null);
    }

    public void MovePanel(PanelState panel, MonitorInfo target, Rect? bounds = null)
    {
        var view = Views.FirstOrDefault(v => v.Monitor.Key == target.Key);
        if (view?.CurrentWorkspace is not { } destination) return;
        var others = view.Panels.Where(p => p.Panel != panel).Select(p => p.Bounds);
        var spot = bounds is { } position
            ? LayoutMath.SnapMove(position, others, view.LayoutBounds)
            : LayoutMath.FindFreeSpot(panel.Width, panel.Height, others, view.LayoutBounds);
        panel.Monitor = target.Key;
        panel.Bounds = spot;
        panel.Z = view.NextZ();
        var source = Config.AllWorkspaces.FirstOrDefault(w => w.Panels.Contains(panel));
        if (source != destination)
        {
            source?.Panels.Remove(panel);
            if (destination.Panels.Any(p => p.Id == panel.Id)) panel.Id = Workspace.NewId();
            destination.Panels.Add(panel);
        }
        _services.Session.MarkDirty();
        foreach (var v in Views) v.ReloadPanels();
    }

    // ── Settings window ──────────────────────────────────────

    public void OpenSettings(string? page = null, string? monitor = null)
    {
        SetRaised(false);
        if (_settings is null)
        {
            _settings = new SettingsWindow(_services);
            _settings.Closed += (_, _) => _settings = null;
            _settings.Show();
        }
        if (monitor is not null) _settings.ShowWorkspaces(monitor);
        else if (page is not null) _settings.ShowPage(page);
        if (_settings.WindowState == WindowState.Minimized) _settings.WindowState = WindowState.Normal;
        _settings.Activate();
    }

    public void CloseSettings() => _settings?.Close();
}
