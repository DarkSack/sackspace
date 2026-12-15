using Loc = SackSpace.Core.Loc;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using SackSpace.Core.Dock;
using SackSpace.Core.Model;
using SackSpace.Interop;
using SackSpace.Services;
using SackSpace.Shell;

namespace SackSpace.Docking;

/// <summary>
/// One DockWindow per chosen monitor, the window list they share, the taskbar's auto-hide,
/// the window previews and the Dock's own notices. Event-driven: no timer runs while nothing happens.
/// </summary>
internal sealed class DockManager : IDisposable
{
    private readonly AppServices _s;
    private readonly List<DockWindow> _docks = [];
    private readonly Dictionary<string, string> _names = new(StringComparer.OrdinalIgnoreCase);
    private readonly DispatcherTimer _rebuild = new() { Interval = TimeSpan.FromMilliseconds(120) };
    private readonly DispatcherTimer _previewDelay = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private readonly DispatcherTimer _previewHide = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(6) };
    private WindowTracker? _tracker;
    private IReadOnlyList<string> _games = [];
    private PreviewWindow? _preview;
    private Action? _pendingPreview;
    private Popup? _toast;
    private string _built = "", _shape = "";

    private DockSettings Settings => _s.Session.Config.Dock;
    private string TaskbarFile => Path.Combine(_s.DataFolder, "dock-taskbar.json");
    private string AppBarFile => Path.Combine(_s.DataFolder, "dock-appbar.json");

    public DockManager(AppServices services)
    {
        _s = services;
        _rebuild.Tick += (_, _) => { _rebuild.Stop(); Refresh(); };
        _previewDelay.Tick += (_, _) => { _previewDelay.Stop(); _pendingPreview?.Invoke(); };
        _previewHide.Tick += (_, _) => { _previewHide.Stop(); if (!PreviewHovered) HidePreview(); };
        _toastTimer.Tick += (_, _) => CloseToast();
        _s.Governor.FullscreenChanged += f => { foreach (var d in _docks) d.SetFullscreen(f); };
        _s.Governor.WindowsMayHaveChanged += IntelliHide;
        // Raised panels come up over everything: the Dock goes back on top, except while editing, when it would cover panels.
        _s.Hosts.StateChanged += () => { if (_s.Hosts.IsRaised && !_s.Hosts.IsEditing) foreach (var d in _docks) d.Place(); };
        _s.Governor.Foreground += _ => _tracker?.ForegroundChanged();
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (_, _) => Restart(_rebuild);
        // Also sent when the work area changes (the taskbar moves, hides or comes back).
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += (_, _) => { if (_docks.Count > 0) Restart(_rebuild); };
        // A crash or a kill left the taskbar hidden: give it back before anything else.
        FreeDeadAppBars();
        if (!Settings.Enabled || !Settings.HideTaskbar) RestoreTaskbar();
        _ = LoadGames();
    }

    private async Task LoadGames()
    {
        try { _games = await Task.Run(() => GameLibraries.InstalledGames(new HashSet<string>()).Select(g => g.Folder).ToList()); }
        catch (Exception ex) { Log.Warn("Dock: no se pudieron leer las carpetas de juegos", ex); }
    }

    /// <summary>After the config changed: builds, rebuilds or removes the Docks.</summary>
    public void Apply()
    {
        var d = Settings;
        if (!d.Enabled)
        {
            CloseAll();
            _tracker?.Dispose();
            _tracker = null;
            RestoreTaskbar();
            return;
        }
        if (d.HideTaskbar) HideTaskbar(); else RestoreTaskbar();
        if (_tracker is null)
        {
            _tracker = new WindowTracker();
            _tracker.Changed += () => Restart(_rebuild);
        }
        _tracker.OnlyThisDesktop = d.RunningOnThisDesktop;
        Refresh(force: true);
    }

    private static void Restart(DispatcherTimer t) { t.Stop(); t.Start(); }

    /// <summary>Puts a Dock on each chosen monitor (new ones when the layout changed) and fills them.</summary>
    private void Refresh(bool force = false)
    {
        if (!Settings.Enabled || _tracker is null) return;
        var monitors = Interop.Monitors.All().Where(m => Settings.ShowsOn(m.Key, m.IsPrimary)).ToList();
        if (monitors.Count == 0 && Interop.Monitors.All().FirstOrDefault(m => m.IsPrimary) is { } primary) monitors.Add(primary);
        // Settings that change the window itself (edge, app bar, size) need new windows.
        // As an app bar the Dock shrinks the work area itself, and Windows tells it when to move.
        var appBar = Settings.ReserveSpace && !Settings.AutoHide;
        var layout = string.Join(",", monitors.Select(m => (m, Area: appBar ? m.Bounds : m.WorkArea)).Select(t => $"{t.m.Key}:{t.Area.Left},{t.Area.Top},{t.Area.Right},{t.Area.Bottom}:{t.m.Dpi}"))
            + $"|{Settings.Edge}|{Settings.ReserveSpace}|{Settings.AutoHide}";
        var rebuilt = false;
        if (layout != _built || force && _docks.Count != monitors.Count)
        {
            rebuilt = true;
            CloseAll();
            foreach (var m in monitors) _docks.Add(new DockWindow(this, _s, m));
            _built = layout;
        }
        var windows = _tracker.Windows.ToList();
        // Title changes (a browser tab, a player) do not change any icon: only the attention dots may.
        var shape = string.Join(",", windows.Select(w => $"{w.Handle}:{w.Path}:{w.Aumid}"));
        if (!force && !rebuilt && shape == _shape)
        {
            foreach (var dock in _docks) dock.UpdateFlash();
            return;
        }
        _shape = shape;
        foreach (var dock in _docks)
        {
            dock.Build(windows, _games);
            if (!dock.IsVisible && !dock.Concealed && !_s.Governor.Fullscreen) dock.Show();
            if (!Settings.AutoHide || !force && !rebuilt) continue;
            if (rebuilt) dock.Conceal(); else dock.ConcealSoon();
        }
    }

    private void CloseAll()
    {
        HidePreview();
        CloseToast();
        foreach (var d in _docks) d.Close();
        _docks.Clear();
        _built = "";
    }

    /// <summary>A config change made from the Dock itself (pin, remove, reorder).</summary>
    public void Changed() => _s.Session.Notify(ChangeKind.Dock);

    public HostView? HostFor(MonitorInfo m) => _s.Hosts.Views.FirstOrDefault(v => v.Monitor.Key == m.Key) ?? _s.Hosts.PrimaryView;

    public IReadOnlySet<IntPtr> Flashing => _tracker?.Flashing ?? new HashSet<IntPtr>();
    public IntPtr Active => _snapshotActive ?? _tracker?.Active ?? IntPtr.Zero;
    private IntPtr? _snapshotActive;

    /// <summary>The window is mostly on this monitor.</summary>
    public bool OnMonitor(OpenWindow w, MonitorInfo m)
    {
        var mon = DockNative.MonitorFromWindow((IntPtr)w.Handle, DockNative.MONITOR_DEFAULTTONEAREST);
        var info = new Native.MONITORINFOEX { cbSize = Marshal.SizeOf<Native.MONITORINFOEX>() };
        return Native.GetMonitorInfo(mon, ref info) && info.szDevice == m.DeviceName;
    }

    /// <summary>The app's own name (FileDescription), never the window title (dock.md, «Identidad de una app»).</summary>
    public string NameOf(string? path, string? aumid, Relaunch? relaunch = null)
    {
        var key = aumid ?? path ?? "";
        if (_names.TryGetValue(key, out var known)) return known;
        string? name = null;
        try
        {
            // Packaged apps (Terminal, Store apps) are named by the shell; their exe's description is often internal.
            if (aumid is not null) name = ShellNames.AppName(aumid);
            if (string.IsNullOrWhiteSpace(name)) name = relaunch?.Name;
            if (string.IsNullOrWhiteSpace(name))
                name = path is not null && !path.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase) && File.Exists(path)
                    ? FileVersionInfo.GetVersionInfo(path) is { FileDescription: { Length: > 0 } d } ? d.Trim() : Path.GetFileNameWithoutExtension(path)
                    : null;
        }
        catch (Exception ex) { Log.Warn($"Dock: sin nombre para {key}", ex); }
        return _names[key] = string.IsNullOrWhiteSpace(name) ? Loc.T("Aplicación") : name;
    }

    // ── Keyboard ──────────────────────────────────────────────

    /// <summary>Ctrl+Alt+Shift+D: the Dock on the monitor with the pointer takes the keyboard.</summary>
    public void FocusKeyboard()
    {
        if (!Settings.Enabled || _docks.Count == 0) return;
        var p = System.Windows.Forms.Cursor.Position;
        var dock = _docks.FirstOrDefault(d => p.X >= d.Monitor.Bounds.Left && p.X < d.Monitor.Bounds.Right && p.Y >= d.Monitor.Bounds.Top && p.Y < d.Monitor.Bounds.Bottom) ?? _docks[0];
        dock.FocusFirst();
    }

    // ── Hiding ────────────────────────────────────────────────

    /// <summary>intelliHide: a Dock hides while the window in front overlaps it.</summary>
    private void IntelliHide()
    {
        if (!Settings.IntelliHide || Settings.AutoHide || _docks.Count == 0) return;
        var fg = Native.GetForegroundWindow();
        Native.RECT r = default;
        var has = fg != IntPtr.Zero && Native.GetWindowRect(fg, out r) && !Native.IsIconic(fg) && AppWindows.IsAppWindow(fg);
        foreach (var d in _docks)
        {
            if (d.IsKeyboardFocusWithin || d.IsMouseOver) continue;
            var b = d.Bounds;
            var covered = has && r.Left < b.Right && r.Right > b.Left && r.Top < b.Bottom && r.Bottom > b.Top;
            if (covered) d.Conceal(); else d.Reveal();
        }
    }

    // ── Reserved space (reserveSpace) ─────────────────────────

    private readonly HashSet<long> _appBars = [];

    /// <summary>Notes which windows hold reserved space: older Windows keep a killed app's strip until someone removes it.</summary>
    public void NoteAppBar(IntPtr hwnd, bool on)
    {
        if (on) _appBars.Add(hwnd); else _appBars.Remove(hwnd);
        try
        {
            if (_appBars.Count == 0) File.Delete(AppBarFile);
            else File.WriteAllText(AppBarFile, JsonSerializer.Serialize(_appBars));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Warn("Dock: no se pudo anotar el espacio reservado", ex); }
    }

    /// <summary>Gives back the space a SackSpace that was killed had reserved.</summary>
    private void FreeDeadAppBars()
    {
        if (!File.Exists(AppBarFile)) return;
        try
        {
            foreach (var hwnd in JsonSerializer.Deserialize<long[]>(File.ReadAllText(AppBarFile)) ?? []) DockNative.RemoveAppBar((IntPtr)hwnd);
            File.Delete(AppBarFile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { Log.Warn("Dock: no se pudo liberar el espacio reservado", ex); }
    }

    // ── Taskbar (hideTaskbar) ─────────────────────────────────

    private void HideTaskbar()
    {
        if (File.Exists(TaskbarFile)) return; // already hidden by us; the saved state is the user's
        var before = DockNative.TaskbarState();
        try { File.WriteAllText(TaskbarFile, JsonSerializer.Serialize(new { state = before })); }
        catch (IOException ex) { Log.Warn("Dock: no se pudo guardar el estado de la barra de tareas", ex); return; }
        DockNative.SetTaskbarState(before | DockNative.ABS_AUTOHIDE);
    }

    /// <summary>Puts back the taskbar state saved when the Dock hid it (on exit, on turning it off, after a crash).</summary>
    public void RestoreTaskbar()
    {
        if (!File.Exists(TaskbarFile)) return;
        try
        {
            var state = JsonDocument.Parse(File.ReadAllText(TaskbarFile)).RootElement.GetProperty("state").GetInt32();
            DockNative.SetTaskbarState(state);
            File.Delete(TaskbarFile);
        }
        catch (Exception ex) when (ex is IOException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            Log.Warn("Dock: no se pudo restaurar la barra de tareas", ex);
        }
    }

    // ── Previews ──────────────────────────────────────────────

    public bool PreviewHovered => _preview is { IsVisible: true, IsMouseOver: true };

    /// <summary>Over an icon: its name at once, and after 400 ms live thumbnails of its windows.</summary>
    public void ShowPreview(DockWindow dock, FrameworkElement anchor, string name, IReadOnlyList<OpenWindow> windows)
    {
        _previewHide.Stop();
        _preview ??= new PreviewWindow(this);
        _pendingPreview = windows.Count == 0 ? null : () => { if (anchor.IsMouseOver) _preview.Show(dock, anchor, name, windows, Settings.Edge); };
        // Already looking at windows: the next icon shows its own without waiting.
        if (_preview.ShowsWindows && _pendingPreview is { } now) { now(); return; }
        _preview.Show(dock, anchor, name, [], Settings.Edge);
        _previewDelay.Stop();
        if (_pendingPreview is not null) _previewDelay.Start();
    }

    public void HidePreviewSoon()
    {
        _previewDelay.Stop();
        Restart(_previewHide);
    }

    public void HidePreview()
    {
        _previewDelay.Stop();
        _previewHide.Stop();
        _preview?.Clear();
    }

    // ── Notices with an action (Undo) ─────────────────────────

    public void Toast(string text, string? action = null, Action? onAction = null)
    {
        CloseToast();
        var dock = _docks.FirstOrDefault(d => d.IsVisible) ?? _docks.FirstOrDefault();
        if (dock is null) return;
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var label = Ui.Text(text);
        label.VerticalAlignment = VerticalAlignment.Center;
        label.MaxWidth = 420;
        label.TextWrapping = TextWrapping.Wrap;
        row.Children.Add(label);
        if (action is not null && onAction is not null)
        {
            var b = Ui.Pill(action, () => { CloseToast(); onAction(); }, accent: true);
            b.Margin = new Thickness(14, 0, 0, 0);
            row.Children.Add(b);
        }
        var glass = new Border { CornerRadius = new CornerRadius(14), Padding = new Thickness(16, 10, 10, 10), BorderThickness = new Thickness(1), Child = row, Margin = new Thickness(8) };
        var tint = ((SolidColorBrush)Application.Current.Resources["GlassTintBrush"]).Color;
        glass.Background = new SolidColorBrush(Color.FromArgb(250, tint.R, tint.G, tint.B));
        glass.SetResourceReference(Border.BorderBrushProperty, "GlassBorderBrush");
        System.Windows.Documents.TextElement.SetForeground(glass, (Brush)Application.Current.Resources["TextBrush"]);
        _toast = new Popup
        {
            PlacementTarget = dock,
            Placement = Settings.Edge switch { "top" => PlacementMode.Bottom, "left" => PlacementMode.Right, "right" => PlacementMode.Left, _ => PlacementMode.Top },
            AllowsTransparency = true,
            StaysOpen = true,
            Child = glass,
        };
        _toast.IsOpen = true;
        Restart(_toastTimer);
    }

    private void CloseToast()
    {
        _toastTimer.Stop();
        if (_toast is null) return;
        _toast.IsOpen = false;
        _toast = null;
    }

    /// <summary>--snapshot: each chosen monitor's Dock drawn off screen, with the pointer over its third icon, and with an app in front.</summary>
    public async Task Snapshot(string dir)
    {
        var tracker = _tracker ??= new WindowTracker { OnlyThisDesktop = Settings.RunningOnThisDesktop };
        var i = 0;
        foreach (var m in Interop.Monitors.All().Where(m => Settings.ShowsOn(m.Key, m.IsPrimary)))
        {
            var dock = new DockWindow(this, _s, m);
            dock.Build(tracker.Windows.ToList(), _games);
            dock.UpdateFlash();
            await Task.Delay(1500); // icons load in the background
            i++;
            dock.SaveSnapshot(Path.Combine(dir, $"dock{i}.png"), null);
            dock.SaveSnapshot(Path.Combine(dir, $"dock{i}-encima.png"), 2);
            // And with one of the listed windows in front, for its accent mark.
            if (tracker.Windows.FirstOrDefault() is { } w)
            {
                _snapshotActive = (IntPtr)w.Handle;
                dock.UpdateFlash();
                dock.SaveSnapshot(Path.Combine(dir, $"dock{i}-activa.png"), null);
                _snapshotActive = null;
            }
            dock.Close();
        }
    }

    public void Dispose()
    {
        CloseAll();
        _preview?.Close();
        _tracker?.Dispose();
        RestoreTaskbar();
    }
}

/// <summary>The name over an icon, or a card per window with its title, a live DWM thumbnail and a close button; a click brings that window.</summary>
internal sealed class PreviewWindow : Window
{
    private const double ThumbWidth = 208, ThumbHeight = 124;
    /// <summary>Around the plate, for its shadow.</summary>
    private const double Around = 14;
    /// <summary>From the icon's cell to the plate: past the bar's edge and some air.</summary>
    private const double Gap = 18;
    private readonly DockManager _manager;
    private readonly StackPanel _row = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(6) };
    private readonly TextBlock _name = new() { FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(13, 6, 13, 7), MaxWidth = 360, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly DockPlate _plate = new();
    private readonly List<(IntPtr Thumb, FrameworkElement Slot)> _thumbs = [];
    private DockGlass? _glass;
    private IntPtr _hwnd;

    public PreviewWindow(DockManager manager)
    {
        _manager = manager;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = null;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        _name.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        var frame = new Grid { Margin = new Thickness(Around) };
        frame.Children.Add(_plate);
        frame.Children.Add(_name);
        frame.Children.Add(_row);
        Content = frame;
        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            var ex = (long)Native.GetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE);
            Native.SetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE, (IntPtr)(ex | Native.WS_EX_TOOLWINDOW | DockNative.WS_EX_NOACTIVATE));
        };
        IsVisibleChanged += (_, _) => _glass?.Show(IsVisible);
        Closed += (_, _) => { _glass?.Dispose(); _glass = null; };
        MouseLeave += (_, _) => _manager.HidePreviewSoon();
        LayoutUpdated += (_, _) => PlaceThumbs();
    }

    public bool ShowsWindows => IsVisible && _thumbs.Count > 0;

    /// <summary>With no windows, only the name.</summary>
    public void Show(DockWindow dock, FrameworkElement anchor, string name, IReadOnlyList<OpenWindow> windows, string edge)
    {
        DropThumbs();
        _name.Text = name;
        _name.Visibility = windows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        _row.Visibility = windows.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        foreach (var w in windows.Take(6)) _row.Children.Add(Card(w));
        base.Show();
        for (var i = 0; i < _thumbs.Count; i++)
            if (!Native.IsIconic((IntPtr)windows[i].Handle) && DockNative.DwmRegisterThumbnail(_hwnd, (IntPtr)windows[i].Handle, out var t) == 0) _thumbs[i] = (t, _thumbs[i].Slot);

        var theme = dock.Theme;
        if (theme.Material != "solid") _glass ??= DockGlass.Create();
        else { _glass?.Dispose(); _glass = null; }
        _plate.Corner = windows.Count == 0 ? 14 : 18;
        var tint = ((SolidColorBrush)Application.Current.Resources["GlassTintBrush"]).Color;
        Color At(double opacity) => Color.FromArgb((byte)Math.Round(opacity * 255), tint.R, tint.G, tint.B);
        _plate.Fill = _glass is null ? At(theme.Material == "solid" ? 1 : 0.98) : null;
        // Titles are small: a little denser than the Dock itself.
        _glass?.Tint(At(Math.Min(1, theme.DockGlassOpacity + 0.08)));
        _plate.InvalidateVisual();

        UpdateLayout();
        Place(dock, anchor, edge);
        PlaceThumbs();
        _glass?.Show(true);
    }

    private FrameworkElement Card(OpenWindow w)
    {
        var h = (IntPtr)w.Handle;
        var slot = new Border { Width = ThumbWidth, Height = ThumbHeight, Margin = new Thickness(0, 6, 0, 0) };
        if (Native.IsIconic(h))
        {
            // A minimized window has no picture to show: its icon instead.
            var icon = new Image { Width = 48, Height = 48, Opacity = 0.9, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            slot.Child = icon;
            _ = Load(icon, w.Aumid is { } id ? $"shell:AppsFolder\\{id}" : null, w.Path);
        }
        var title = new TextBlock { Text = w.Title, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 4, 0) };
        title.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        var close = Ui.IconButton(Glyphs.Close, "Cerrar la ventana", () =>
        {
            DockNative.PostMessage(h, DockNative.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
            _manager.HidePreview();
        }, 24);
        close.FontSize = 10;
        close.Opacity = 0;
        var head = new DockPanel { Width = ThumbWidth, Height = 24 };
        DockPanel.SetDock(close, System.Windows.Controls.Dock.Right);
        head.Children.Add(close);
        head.Children.Add(title);
        var body = new StackPanel();
        body.Children.Add(head);
        body.Children.Add(slot);
        var card = new Border { Child = body, Padding = new Thickness(8, 6, 8, 8), CornerRadius = new CornerRadius(12), Background = Brushes.Transparent, Cursor = System.Windows.Input.Cursors.Hand };
        card.MouseEnter += (_, _) => { card.SetResourceReference(Border.BackgroundProperty, "PressedBrush"); close.Opacity = 1; };
        card.MouseLeave += (_, _) => { card.Background = Brushes.Transparent; close.Opacity = 0; };
        card.MouseLeftButtonUp += (_, _) => { _manager.HidePreview(); DockWindow.Bring(h); };
        System.Windows.Automation.AutomationProperties.SetName(card, w.Title);
        _thumbs.Add((IntPtr.Zero, slot));
        return card;
    }

    private static async Task Load(Image image, params string?[] sources)
    {
        foreach (var s in sources.Where(s => s is not null))
            if (await ShellIcons.GetAsync(s!, 96) is { } icon) { image.Source = icon; return; }
    }

    private void Place(DockWindow dock, FrameworkElement anchor, string edge)
    {
        var a = anchor.PointToScreen(new Point(0, 0));
        var dpi = VisualTreeHelper.GetDpi(anchor).DpiScaleX;
        double aw = anchor.ActualWidth * dpi, ah = anchor.ActualHeight * dpi, w = ActualWidth * VisualTreeHelper.GetDpi(this).DpiScaleX, h = ActualHeight * VisualTreeHelper.GetDpi(this).DpiScaleX;
        var off = (Gap - Around) * dpi;
        var (x, y) = edge switch
        {
            "top" => (a.X + aw / 2 - w / 2, a.Y + ah + off),
            "left" => (a.X + aw + off, a.Y + ah / 2 - h / 2),
            "right" => (a.X - w - off, a.Y + ah / 2 - h / 2),
            _ => (a.X + aw / 2 - w / 2, a.Y - h - off),
        };
        // Six windows at the end of the bar would run off the screen.
        var m = dock.Monitor.Bounds;
        x = Math.Max(m.Left, Math.Min(x, m.Right - w));
        y = Math.Max(m.Top, Math.Min(y, m.Bottom - h));
        Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, (int)x, (int)y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        var own = VisualTreeHelper.GetDpi(this).DpiScaleX;
        _glass?.Place(_hwnd, (int)x, (int)y, (int)Math.Ceiling(w), (int)Math.Ceiling(h),
            new Rect(Around * own, Around * own, _plate.ActualWidth * own, _plate.ActualHeight * own), _plate.Corner * own);
    }

    private void PlaceThumbs()
    {
        if (_hwnd == IntPtr.Zero || !IsVisible) return;
        var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        foreach (var (t, slot) in _thumbs)
        {
            if (t == IntPtr.Zero || !slot.IsLoaded) continue;
            var p = slot.TransformToAncestor(this).Transform(new Point(0, 0));
            DockNative.DwmQueryThumbnailSourceSize(t, out var src);
            double sw = Math.Max(1, src.cx), sh = Math.Max(1, src.cy);
            var fit = Math.Min(slot.Width / sw, slot.Height / sh);
            double w = sw * fit, h = sh * fit, x = p.X + (slot.Width - w) / 2, y = p.Y + (slot.Height - h) / 2;
            var props = new DockNative.DWM_THUMBNAIL_PROPERTIES
            {
                dwFlags = DockNative.DWM_TNP_RECTDESTINATION | DockNative.DWM_TNP_VISIBLE | DockNative.DWM_TNP_OPACITY | DockNative.DWM_TNP_SOURCECLIENTAREAONLY,
                rcDestination = new Native.RECT { Left = (int)(x * dpi), Top = (int)(y * dpi), Right = (int)((x + w) * dpi), Bottom = (int)((y + h) * dpi) },
                opacity = 255, fVisible = true, fSourceClientAreaOnly = false,
            };
            DockNative.DwmUpdateThumbnailProperties(t, ref props);
        }
    }

    public void Clear()
    {
        DropThumbs();
        if (IsVisible) Hide();
    }

    private void DropThumbs()
    {
        foreach (var (t, _) in _thumbs) if (t != IntPtr.Zero) DockNative.DwmUnregisterThumbnail(t);
        _thumbs.Clear();
        _row.Children.Clear();
    }
}
