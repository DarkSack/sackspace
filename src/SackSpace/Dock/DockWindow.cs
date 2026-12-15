using Loc = SackSpace.Core.Loc;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using SackSpace.Core.Dock;
using SackSpace.Core.Model;
using SackSpace.Core.Widgets;
using SackSpace.Interop;
using SackSpace.Services;
using SackSpace.Shell;
using SackSpace.Widgets;

namespace SackSpace.Docking;

/// <summary>
/// The Dock on one monitor: a small topmost tool window that never takes the focus on click,
/// at an edge of the work area. Spec: docs/diseno/dock.md; measured in docs/diseno/adr-0001-dock.md.
/// </summary>
internal sealed class DockWindow : Window
{
    private readonly DockManager _manager;
    private readonly AppServices _s;
    private readonly StackPanel _row = new();
    private readonly Border _bar = new();
    private readonly Grid _frame = new();
    private readonly TranslateTransform _slide = new();
    private readonly List<Cell> _cells = [];
    private readonly List<WidgetContext> _contexts = [];
    private readonly DispatcherTimer _hideTimer = new() { Interval = TimeSpan.FromMilliseconds(800) };
    private readonly DispatcherTimer _flashTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private EdgeStrip? _strip;
    private Popup? _popover;
    private IntPtr _hwnd;
    private int _appBarMessage;
    private bool _appBar, _concealed, _menuOpen;
    private Native.RECT? _band;
    private IntPtr _returnFocus;
    private Point? _dragStart;
    private Cell? _dragging;

    public MonitorInfo Monitor { get; private set; }
    private DockSettings Settings => _s.Session.Config.Dock;
    private double IconSize => Settings.IconSize;
    private bool Vertical => Settings.Vertical;

    /// <summary>One thing in the Dock as drawn: a config entry, or the windows of an unpinned app.</summary>
    private sealed class Cell
    {
        public required FrameworkElement View;
        public DockEntry? Entry;
        public string Name = "";
        public List<OpenWindow> Windows = [];
        public Ellipse? Dot;
        public readonly ScaleTransform Scale = new();
        public readonly TranslateTransform Shift = new();
        public double Extent;
    }

    public DockWindow(DockManager manager, AppServices services, MonitorInfo monitor)
    {
        _manager = manager;
        _s = services;
        Monitor = monitor;
        Title = "SackSpace Dock";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true; // layered: transparent pixels let clicks through (ADR 0001)
        Background = null;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        AutomationProperties.SetName(this, "Dock");

        _bar.Child = _row;
        _frame.RenderTransform = _slide;
        _frame.Children.Add(new BakedShadow { Radius = 22 });
        _frame.Children.Add(_bar);
        Content = _frame;
        KeyboardNavigation.SetDirectionalNavigation(_row, KeyboardNavigationMode.Cycle);
        KeyboardNavigation.SetTabNavigation(_row, KeyboardNavigationMode.Cycle);

        _hideTimer.Tick += (_, _) => { _hideTimer.Stop(); if (CanHide()) Conceal(); };
        _flashTimer.Tick += (_, _) =>
        {
            foreach (var c in _cells.Where(c => c.Dot?.Tag is true)) c.Dot!.Opacity = c.Dot.Opacity > 0.5 ? 0.25 : 1;
        };

        SourceInitialized += (_, _) =>
        {
            // With SizeToContent, Loaded comes before SourceInitialized (ADR 0001): HWND work goes here.
            _hwnd = new WindowInteropHelper(this).Handle;
            var ex = (long)Native.GetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE);
            Native.SetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE, (IntPtr)(ex | Native.WS_EX_TOOLWINDOW | DockNative.WS_EX_NOACTIVATE));
            HwndSource.FromHwnd(_hwnd)!.AddHook(Hook);
            // Get this monitor's DPI before measuring.
            Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, Monitor.WorkArea.Left, Monitor.WorkArea.Top, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        };
        // SizeChanged can come before the HWND exists: place again once shown.
        ContentRendered += (_, _) => Place();
        SizeChanged += (_, _) => Place();
        MouseMove += (_, e) => Hover(e.GetPosition(_row));
        MouseLeave += (_, _) =>
        {
            Hover(null);
            if (Settings.AutoHide) _hideTimer.Start();
            _manager.HidePreviewSoon();
        };
        MouseEnter += (_, _) => _hideTimer.Stop();
        // Left with the keyboard (another app took the focus): hide again as after the pointer leaves.
        Deactivated += (_, _) => { if (Settings.AutoHide && !IsMouseOver) _hideTimer.Start(); };
        PreviewKeyDown += OnKey;
        Closed += (_, _) => Teardown();
    }

    // ── Building ──────────────────────────────────────────────

    public void Build(IReadOnlyList<OpenWindow> windows, IReadOnlyList<string> gameFolders)
    {
        foreach (var c in _contexts) c.SetVisible(false);
        foreach (var d in _cells.Select(c => c.View).OfType<FrameworkElement>()) DisposeWidget(d);
        _contexts.Clear();
        _cells.Clear();
        _row.Children.Clear();
        ClosePopover();

        _row.Orientation = Vertical ? Orientation.Vertical : Orientation.Horizontal;
        var pad = 6.0;
        _row.Margin = Vertical ? new Thickness(pad, pad + 2, pad, pad + 2) : new Thickness(pad + 2, pad, pad + 2, pad);
        var theme = _s.Theme.Current;
        _bar.CornerRadius = new CornerRadius(Math.Min(theme.DockCornerRadius, IconSize / 2 + pad));
        var glass = ((SolidColorBrush)Application.Current.Resources["GlassTintBrush"]).Color;
        _bar.Background = new SolidColorBrush(Color.FromArgb((byte)Math.Round(theme.DockOpacity * 255), glass.R, glass.G, glass.B)); // level 1 (liquid-glass.md)
        _bar.SetResourceReference(Border.BorderBrushProperty, "GlassBorderBrush");
        _bar.SetResourceReference(Border.BorderThicknessProperty, "RimThickness");
        // Room for the grown icon on the side away from the edge, and 8 DIP from the edge.
        var room = Settings.HoverEffect == "magnify" ? IconSize * (Settings.Magnification - 1) + 6 : IconSize * 0.25 + 6;
        _frame.Margin = Settings.Edge switch
        {
            "top" => new Thickness(16, 8, 16, room),
            "left" => new Thickness(8, 16, room, 16),
            "right" => new Thickness(room, 16, 8, 16),
            _ => new Thickness(16, room, 16, 8),
        };

        var items = Settings.Items;
        var pinned = items.Where(i => i.Kind == DockKind.App)
            .Select(i => new PinnedApp(i.Name, i.Target ?? "", i.Aumid)).ToList();
        var mine = windows.Where(w => !Settings.RunningOnThisMonitor || _manager.OnMonitor(w, Monitor)).ToList();
        var groups = DockGrouping.Group(pinned, mine, gameFolders);

        foreach (var e in items.Where(i => i.Kind == DockKind.Widget && i.Zone == "left")) AddWidget(e);
        var app = 0;
        foreach (var e in items.Where(i => i.Kind is DockKind.App or DockKind.Separator))
        {
            if (e.Kind == DockKind.Separator) { AddSeparator(e); continue; }
            var g = groups[app++];
            AddApp(e, g.Windows.ToList());
        }
        if (Settings.ShowRunning)
            foreach (var g in groups.Skip(pinned.Count)) AddApp(null, g.Windows.ToList());
        foreach (var e in items.Where(i => i.Kind == DockKind.Widget && i.Zone == "right")) AddWidget(e);
        foreach (var e in items.Where(i => i.Kind == DockKind.Search)) AddSearch(e);
        if (_cells.Count == 0) AddSearch(null);

        UpdateFlash();
        foreach (var c in _contexts) c.SetVisible(!_concealed && IsVisible);
    }

    private Button NewCell(Cell cell, double width)
    {
        var b = new Button
        {
            Template = GallerySheet.BareButton(),
            Width = Vertical ? IconSize : width,
            Height = Vertical ? (width == IconSize ? IconSize : width) : IconSize,
            Margin = Vertical ? new Thickness(0, Settings.Spacing / 2, 0, Settings.Spacing / 2) : new Thickness(Settings.Spacing / 2, 0, Settings.Spacing / 2, 0),
            Background = Brushes.Transparent,
            RenderTransformOrigin = Settings.Edge switch { "top" => new Point(0.5, 0), "left" => new Point(0, 0.5), "right" => new Point(1, 0.5), _ => new Point(0.5, 1) },
            RenderTransform = new TransformGroup { Children = { cell.Scale, cell.Shift } },
            FocusVisualStyle = null,
            Cursor = Cursors.Hand,
        };
        AutomationProperties.SetName(b, cell.Name);
        b.GotKeyboardFocus += (_, _) => b.Opacity = 0.75;
        b.LostKeyboardFocus += (_, _) => b.Opacity = 1;
        b.MouseEnter += (_, _) => _manager.ShowPreview(this, b, cell.Name, cell.Windows);
        cell.Extent = Vertical ? b.Height : b.Width;
        if (cell.Entry is not null)
        {
            b.PreviewMouseLeftButtonDown += (_, e) => _dragStart = e.GetPosition(this);
            b.PreviewMouseMove += (_, e) => DragMove(cell, e);
            b.PreviewMouseLeftButtonUp += (_, e) => { if (_dragging is not null) { e.Handled = true; DropAt(e.GetPosition(this)); } _dragStart = null; };
        }
        _cells.Add(cell);
        _row.Children.Add(b);
        return b;
    }

    private void AddApp(DockEntry? entry, List<OpenWindow> windows)
    {
        var path = entry?.Target ?? windows.FirstOrDefault()?.Path;
        var aumid = entry?.Aumid ?? windows.FirstOrDefault()?.Aumid;
        var cell = new Cell { View = null!, Entry = entry, Windows = windows, Name = entry is { Name.Length: > 0 } ? Loc.T(entry.Name) : _manager.NameOf(path, aumid) };
        var image = new Image { Width = IconSize, Height = IconSize };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        // The packaged app's icon first, then the exe's; a plain glyph when the shell gives neither.
        var sources = new[] { aumid is null ? null : $"shell:AppsFolder\\{aumid}", entry?.Target, path }
            .Where(x => !string.IsNullOrEmpty(x)).Distinct().Cast<string>().ToList();
        var px = (int)Math.Ceiling(IconSize * Math.Max(1.2, Settings.Magnification) * Monitor.Scale);
        var fallback = Ui.Glyph(Glyphs.Apps, IconSize * 0.5, "TextSecondaryBrush");
        fallback.HorizontalAlignment = HorizontalAlignment.Center;
        fallback.VerticalAlignment = VerticalAlignment.Center;
        _ = SetIcon(image, fallback, sources, px);

        cell.Dot = new Ellipse
        {
            Width = 5, Height = 5, Opacity = 0.9,
            HorizontalAlignment = Settings.Edge switch { "left" => HorizontalAlignment.Left, "right" => HorizontalAlignment.Right, _ => HorizontalAlignment.Center },
            VerticalAlignment = Settings.Edge switch { "top" => VerticalAlignment.Top, "left" or "right" => VerticalAlignment.Center, _ => VerticalAlignment.Bottom },
            // Inside the bar's 6 px padding, under the icon.
            Margin = Settings.Edge switch { "top" => new Thickness(0, -5.5, 0, 0), "left" => new Thickness(-5.5, 0, 0, 0), "right" => new Thickness(0, 0, -5.5, 0), _ => new Thickness(0, 0, 0, -5.5) },
            Visibility = windows.Count > 0 ? Visibility.Visible : Visibility.Hidden,
        };
        cell.Dot.SetResourceReference(Shape.FillProperty, "TextBrush");
        var grid = new Grid();
        grid.Children.Add(image);
        grid.Children.Add(cell.Dot);
        var b = NewCell(cell, IconSize);
        b.Content = grid;
        cell.View = b;
        b.Click += (_, _) => { if (!Dragged()) Activate(cell); };
        b.MouseUp += (_, e) => { if (e.ChangedButton == MouseButton.Middle) Launch(cell); };
        b.AllowDrop = true;
        b.Drop += (_, e) => OpenFiles(cell, e);
        b.ContextMenu = AppMenu(cell);
    }

    private void AddWidget(DockEntry entry)
    {
        if (WidgetRegistry.Find(entry.Widget!) is not { } factory || factory is not IWidgetSurfaces surfaces || _manager.HostFor(Monitor) is not { } host) return;
        var d = factory.Descriptor;
        var cell = new Cell { View = null!, Entry = entry, Name = d.Name };
        var context = new WidgetContext(entry.AsPanel, _s, host) { Surface = WidgetSurface.Dock };
        _contexts.Add(context);
        FrameworkElement mini;
        try { mini = surfaces.CreateMini(context); }
        catch (Exception ex) { Log.Warn($"Dock: no se pudo crear {d.Id}", ex); return; }
        var b = NewCell(cell, IconSize * Math.Clamp(d.DockSlots, 1, 4));
        var face = new Border { CornerRadius = new CornerRadius(IconSize / 4), Child = mini };
        face.SetResourceReference(Border.BackgroundProperty, "HoverBrush");
        b.Content = face;
        b.Tag = mini;
        cell.View = b;
        b.Click += (_, _) => { if (!Dragged()) TogglePopover(b, entry, factory, host); };
        var menu = Menu();
        menu.Items.Add(Ui.Item(Loc.T("Quitar del Dock"), Glyphs.Delete, () => Remove(entry)));
        b.ContextMenu = menu;
    }

    private void AddSeparator(DockEntry entry)
    {
        var cell = new Cell { View = null!, Entry = entry, Name = Loc.T("Separador") };
        var line = new Rectangle { Width = Vertical ? IconSize * 0.7 : 1, Height = Vertical ? 1 : IconSize * 0.7, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        line.SetResourceReference(Shape.FillProperty, "TextTertiaryBrush");
        var b = NewCell(cell, 9);
        if (Vertical) b.Height = 9;
        b.Content = line;
        b.Focusable = false;
        cell.View = b;
        var menu = Menu();
        menu.Items.Add(Ui.Item(Loc.T("Quitar el separador"), Glyphs.Delete, () => Remove(entry)));
        b.ContextMenu = menu;
    }

    private void AddSearch(DockEntry? entry)
    {
        var cell = new Cell { View = null!, Entry = entry, Name = Loc.T("Buscar") };
        var face = new Border { CornerRadius = new CornerRadius(IconSize / 4), Child = Ui.Glyph(Glyphs.Search, IconSize * 0.42, "TextBrush") };
        ((TextBlock)face.Child).HorizontalAlignment = HorizontalAlignment.Center;
        ((TextBlock)face.Child).VerticalAlignment = VerticalAlignment.Center;
        face.SetResourceReference(Border.BackgroundProperty, "HoverBrush");
        var b = NewCell(cell, IconSize);
        b.Content = face;
        cell.View = b;
        b.Click += (_, _) => { if (!Dragged()) ((App)Application.Current).OpenSearch(); };
        if (entry is not null)
        {
            var menu = Menu();
            menu.Items.Add(Ui.Item(Loc.T("Quitar del Dock"), Glyphs.Delete, () => Remove(entry)));
            b.ContextMenu = menu;
        }
    }

    private static async Task SetIcon(Image image, TextBlock fallback, List<string> sources, int px)
    {
        foreach (var source in sources)
            if (await ShellIcons.GetAsync(source, px) is { } icon) { image.Source = icon; return; }
        if (image.Parent is Grid g) g.Children.Insert(0, fallback);
    }

    private static void DisposeWidget(FrameworkElement view)
    {
        if (view is Button { Tag: IDisposable d })
            try { d.Dispose(); } catch (Exception ex) { Log.Warn("Dock: al desechar un mini-widget", ex); }
    }

    private ContextMenu Menu()
    {
        var menu = new ContextMenu();
        menu.Opened += (_, _) => { _menuOpen = true; _hideTimer.Stop(); _manager.HidePreview(); };
        menu.Closed += (_, _) => { _menuOpen = false; if (Settings.AutoHide && !IsMouseOver) _hideTimer.Start(); };
        return menu;
    }

    private ContextMenu AppMenu(Cell cell)
    {
        var menu = Menu();
        var target = cell.Entry?.Target ?? cell.Windows.FirstOrDefault()?.Path;
        if (cell.Entry is null)
            menu.Items.Add(Ui.Item(Loc.T("Fijar en el Dock"), Glyphs.Star, () => Pin(cell)));
        if (target is not null && File.Exists(target))
            menu.Items.Add(Ui.Item(Loc.T("Abrir la ubicación"), Glyphs.Folder, () => InstalledApps.ShowInFolder(target)));
        if (cell.Entry is { } entry)
            menu.Items.Add(Ui.Item(Loc.T("Quitar del Dock"), Glyphs.Delete, () => Remove(entry)));
        if (cell.Windows.Count == 1)
            menu.Items.Add(Ui.Item(Loc.T("Cerrar la ventana"), Glyphs.Close, () => CloseWindows(cell)));
        else if (cell.Windows.Count > 1)
            menu.Items.Add(Ui.Item(Loc.T("Cerrar todas ({0})", cell.Windows.Count), Glyphs.Close, () => CloseWindows(cell)));
        return menu;
    }

    // ── Actions ───────────────────────────────────────────────

    /// <summary>Clicked: open it; one window: minimize it if in front, else bring it; several: the next one.</summary>
    private void Activate(Cell cell)
    {
        if (cell.Windows.Count == 0) { Launch(cell); return; }
        var fg = Native.GetForegroundWindow();
        var current = cell.Windows.FindIndex(w => w.Handle == fg.ToInt64());
        if (cell.Windows.Count == 1 && current == 0)
        {
            Native.ShowWindow(fg, Native.SW_MINIMIZE);
            return;
        }
        Bring((IntPtr)cell.Windows[(current + 1) % cell.Windows.Count].Handle);
    }

    public static void Bring(IntPtr hwnd)
    {
        if (Native.IsIconic(hwnd)) Native.ShowWindow(hwnd, Native.SW_RESTORE);
        Native.SetForegroundWindow(hwnd);
    }

    private void Launch(Cell cell)
    {
        string? error = null;
        var ok = cell.Entry is { Aumid: { } aumid } ? InstalledApps.Launch($"shell:AppsFolder\\{aumid}", out error)
            : (cell.Entry?.Target ?? cell.Windows.FirstOrDefault()?.Path) is { } path ? InstalledApps.Launch(path, out error)
            : cell.Windows.FirstOrDefault()?.Aumid is { } running ? InstalledApps.Launch($"shell:AppsFolder\\{running}", out error)
            : false;
        if (!ok) _manager.Toast(Loc.T("No se pudo abrir {0}", cell.Name) + (error is null ? "" : ": " + error));
    }

    private void OpenFiles(Cell cell, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files || files.Length == 0) return;
        var app = cell.Entry?.Target ?? cell.Windows.FirstOrDefault()?.Path;
        if (app is null || !File.Exists(app)) return;
        try
        {
            var psi = new ProcessStartInfo(app) { UseShellExecute = false, WorkingDirectory = System.IO.Path.GetDirectoryName(app) ?? "" };
            foreach (var f in files) psi.ArgumentList.Add(f);
            Process.Start(psi)?.Dispose();
        }
        catch (Exception ex) { _manager.Toast(Loc.T("No se pudo abrir {0}", cell.Name) + ": " + ex.Message); }
    }

    private static void CloseWindows(Cell cell)
    {
        foreach (var w in cell.Windows) DockNative.PostMessage((IntPtr)w.Handle, DockNative.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
    }

    private void Pin(Cell cell)
    {
        var w = cell.Windows.FirstOrDefault();
        if (w is null) return;
        var items = Settings.Items;
        var entry = new DockEntry
        {
            Kind = DockKind.App,
            Name = cell.Name,
            Target = w.Path is { } p && !p.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase) ? p : null,
            Aumid = w.Aumid,
        };
        if (entry.Target is null && entry.Aumid is null) return;
        var after = items.FindLastIndex(i => i.Kind is DockKind.App or DockKind.Separator);
        items.Insert(after + 1, entry);
        _manager.Changed();
    }

    private void Remove(DockEntry entry)
    {
        var items = Settings.Items;
        var at = items.IndexOf(entry);
        if (at < 0) return;
        items.RemoveAt(at);
        _manager.Changed();
        _manager.Toast(Loc.T("Quitado del Dock."), Loc.T("Deshacer"), () =>
        {
            items.Insert(Math.Min(at, items.Count), entry);
            _manager.Changed();
        });
    }

    // ── Dragging to reorder; dropped away from the Dock, the item goes ──

    private bool Dragged()
    {
        var was = _dragging is not null;
        _dragging = null;
        return was;
    }

    private void DragMove(Cell cell, MouseEventArgs e)
    {
        if (_dragStart is not { } start || e.LeftButton != MouseButtonState.Pressed) return;
        var p = e.GetPosition(this);
        if (_dragging is null)
        {
            if ((p - start).Length < 6) return;
            _dragging = cell;
            _manager.HidePreview();
            Hover(null);
            cell.View.CaptureMouse();
            Panel.SetZIndex(cell.View, 1);
        }
        cell.Shift.X = Vertical ? p.X - start.X : p.X - start.X;
        cell.Shift.Y = p.Y - start.Y;
        cell.View.Opacity = Away(p) ? 0.4 : 0.85;
    }

    /// <summary>Pointer far from the bar, across the edge direction.</summary>
    private bool Away(Point p)
    {
        var bar = _bar.TransformToAncestor(this).TransformBounds(new System.Windows.Rect(_bar.RenderSize));
        bar.Inflate(Vertical ? 48 : 4000, Vertical ? 4000 : 48);
        return !bar.Contains(p);
    }

    private void DropAt(Point p)
    {
        var cell = _dragging!;
        cell.View.ReleaseMouseCapture();
        Panel.SetZIndex(cell.View, 0);
        cell.View.Opacity = 1;
        cell.Shift.X = cell.Shift.Y = 0;
        var entry = cell.Entry!;
        _dragStart = null;
        if (Away(p)) { Remove(entry); return; }

        // The config entry of the cell the pointer is over takes the dragged one's place.
        var along = Vertical ? p.Y : p.X;
        var over = _cells.Where(c => c.Entry is not null && c != cell).Select(c => (c, Mid(c)))
            .OrderBy(t => Math.Abs(t.Item2 - along)).FirstOrDefault();
        if (over.c?.Entry is not { } target) return;
        var items = Settings.Items;
        items.Remove(entry);
        var at = items.IndexOf(target);
        items.Insert(along > over.Item2 ? at + 1 : at, entry);
        _manager.Changed();
    }

    private double Mid(Cell c)
    {
        var r = c.View.TransformToAncestor(this).TransformBounds(new System.Windows.Rect(c.View.RenderSize));
        return Vertical ? r.Top + r.Height / 2 : r.Left + r.Width / 2;
    }

    // ── Pointer effect: only the icon under the pointer grows, or macOS magnification ──

    private Cell? _grown;
    private long _lastHover;

    private void Hover(Point? at)
    {
        if (_dragging is not null) return;
        var effect = Anim.Reduced ? "none" : Settings.HoverEffect;
        if (effect == "none") return;
        // At most 30 updates a second (dock.md); leaving always applies, so nothing stays grown.
        if (at is not null && Environment.TickCount64 - _lastHover < 33) return;
        _lastHover = Environment.TickCount64;
        Cell? under = null;
        if (at is { } pt)
            under = _cells.FirstOrDefault(c => c.View.Focusable && c.View.IsMouseOver);
        if (effect == "grow")
        {
            if (under == _grown) return;
            if (_grown is not null) Grow(_grown, 1);
            if (under is not null) Grow(under, 1.2);
            _grown = under;
            return;
        }
        // magnify: cosine falloff over two icons; neighbours slide apart so the grown icon has room.
        const double radius = 2;
        var slot = IconSize + Settings.Spacing;
        var extra = new double[_cells.Count];
        for (var i = 0; i < _cells.Count; i++)
        {
            var s = 1.0;
            if (at is { } p)
            {
                var d = Math.Abs((Vertical ? p.Y : p.X) - SlotMid(_cells[i])) / slot;
                if (d < radius) s = 1 + (Settings.Magnification - 1) * Math.Cos(d * Math.PI / (2 * radius));
            }
            _cells[i].Scale.ScaleX = _cells[i].Scale.ScaleY = s;
            extra[i] = (s - 1) * _cells[i].Extent;
        }
        var total = extra.Sum();
        var before = 0.0;
        for (var i = 0; i < _cells.Count; i++)
        {
            var shift = before + extra[i] / 2 - total / 2;
            if (Vertical) _cells[i].Shift.Y = shift; else _cells[i].Shift.X = shift;
            before += extra[i];
        }
    }

    /// <summary>The cell's centre along the bar where layout put it, before any grow or shift.</summary>
    private double SlotMid(Cell c)
    {
        var slot = LayoutInformation.GetLayoutSlot(c.View);
        return Vertical ? slot.Top + slot.Height / 2 : slot.Left + slot.Width / 2;
    }

    private static void Grow(Cell c, double to)
    {
        var a = new DoubleAnimation(to, Anim.Ms(120)) { EasingFunction = Anim.Ease };
        c.Scale.BeginAnimation(ScaleTransform.ScaleXProperty, a);
        c.Scale.BeginAnimation(ScaleTransform.ScaleYProperty, a);
    }

    // ── Popovers for the mini-widgets ─────────────────────────

    private void TogglePopover(Button anchor, DockEntry entry, IWidgetFactory factory, HostView host)
    {
        var same = _popover is { IsOpen: true } p && p.PlacementTarget == anchor;
        ClosePopover();
        if (same) return;
        _manager.HidePreview();
        var d = factory.Descriptor;
        var context = new WidgetContext(entry.AsPanel, _s, host) { Surface = WidgetSurface.Popover };
        FrameworkElement view;
        try { view = (factory as IWidgetSurfaces)?.CreatePopover(context) ?? factory.Create(context); }
        catch (Exception ex) { Log.Warn($"Dock: no se pudo abrir {d.Id}", ex); return; }
        var body = new DockPanel();
        var head = Ui.Text(d.Name, "Title");
        head.Margin = new Thickness(0, 0, 0, 10);
        DockPanel.SetDock(head, System.Windows.Controls.Dock.Top);
        body.Children.Add(head);
        body.Children.Add(view);
        var glass = new Border
        {
            Width = Math.Min(d.DefaultWidth, 560), Height = Math.Min(d.DefaultHeight, 560) + 34,
            CornerRadius = new CornerRadius(18), Padding = new Thickness(18), BorderThickness = new Thickness(1), Child = body,
            Margin = new Thickness(12),
        };
        var tint = ((SolidColorBrush)Application.Current.Resources["GlassTintBrush"]).Color;
        glass.Background = new SolidColorBrush(Color.FromArgb(250, tint.R, tint.G, tint.B));
        glass.SetResourceReference(Border.BorderBrushProperty, "GlassBorderBrush");
        System.Windows.Documents.TextElement.SetForeground(glass, (Brush)Application.Current.Resources["TextBrush"]);
        _popover = new Popup
        {
            PlacementTarget = anchor,
            Placement = Settings.Edge switch { "top" => PlacementMode.Bottom, "left" => PlacementMode.Right, "right" => PlacementMode.Left, _ => PlacementMode.Top },
            AllowsTransparency = true,
            StaysOpen = false,
            Child = glass,
            PopupAnimation = PopupAnimation.None,
        };
        _popover.Closed += (_, _) =>
        {
            if (view is IDisposable disposable)
                try { disposable.Dispose(); } catch (Exception ex) { Log.Warn("Dock: al cerrar un desplegable", ex); }
            if (Settings.AutoHide && !IsMouseOver) _hideTimer.Start();
        };
        _popover.KeyDown += (_, e) => { if (e.Key == Key.Escape) ClosePopover(); };
        _popover.IsOpen = true;
        _hideTimer.Stop();
    }

    private void ClosePopover()
    {
        if (_popover is null) return;
        _popover.IsOpen = false;
        _popover = null;
    }

    // ── Placement, auto-hide, app bar ─────────────────────────

    public void Place()
    {
        if (_hwnd == IntPtr.Zero || ActualWidth == 0) return;
        var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        int w = (int)Math.Ceiling(ActualWidth * dpi), h = (int)Math.Ceiling(ActualHeight * dpi);
        if (Settings.ReserveSpace && !Settings.AutoHide && !_appBar) RegisterAppBar(w, h);
        var area = _band ?? Monitor.WorkArea;
        var (x, y) = Settings.Edge switch
        {
            "top" => (area.Left + (area.Width - w) / 2, area.Top),
            "left" => (area.Left, area.Top + (area.Height - h) / 2),
            "right" => (area.Right - w, area.Top + (area.Height - h) / 2),
            _ => (area.Left + (area.Width - w) / 2, area.Bottom - h),
        };
        Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, x, y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        _strip?.Place(Settings.Edge, area, x, y, w, h);
    }

    /// <summary>The window's rectangle in physical pixels.</summary>
    public Native.RECT Bounds => Native.GetWindowRect(_hwnd, out var r) ? r : default;

    private bool CanHide() => !_menuOpen && _popover is not { IsOpen: true } && !IsMouseOver && !_manager.PreviewHovered && _dragging is null && !IsKeyboardFocusWithin;

    /// <summary>Slides to the edge and hides; the edge strip brings it back.</summary>
    public void Conceal()
    {
        if (_concealed) return;
        _concealed = true;
        ClosePopover();
        foreach (var c in _contexts) c.SetVisible(false);
        var (dx, dy) = Settings.Edge switch { "top" => (0.0, -ActualHeight), "left" => (-ActualWidth, 0.0), "right" => (ActualWidth, 0.0), _ => (0.0, ActualHeight) };
        Slide(dx, dy, () => { if (_concealed) Hide(); });
        if (Settings.AutoHide) (_strip ??= new EdgeStrip(this)).Show(Settings.Edge, _band ?? Monitor.WorkArea, Bounds);
    }

    public void Reveal()
    {
        if (!_concealed) return;
        _concealed = false;
        _strip?.Hide();
        Show();
        Place();
        Slide(0, 0, null);
        foreach (var c in _contexts) c.SetVisible(true);
        if (Settings.AutoHide && !IsMouseOver) _hideTimer.Start();
    }

    public bool Concealed => _concealed;

    private void Slide(double x, double y, Action? done)
    {
        if (Anim.Reduced)
        {
            // Reduced motion: no slide, it just goes or comes.
            _slide.BeginAnimation(TranslateTransform.XProperty, null);
            _slide.BeginAnimation(TranslateTransform.YProperty, null);
            _slide.X = x;
            _slide.Y = y;
            done?.Invoke();
            return;
        }
        var ax = new DoubleAnimation(x, Anim.Ms(180)) { EasingFunction = Anim.EaseInOut };
        if (done is not null) ax.Completed += (_, _) => done();
        _slide.BeginAnimation(TranslateTransform.XProperty, ax);
        _slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(y, Anim.Ms(180)) { EasingFunction = Anim.EaseInOut });
    }

    /// <summary>Hidden for full screen or brought back; mini-widgets stop meanwhile.</summary>
    public void SetFullscreen(bool fullscreen)
    {
        if (fullscreen) { Hide(); _strip?.Hide(); foreach (var c in _contexts) c.SetVisible(false); }
        else if (!_concealed) { Show(); Place(); foreach (var c in _contexts) c.SetVisible(true); }
        else _strip?.Show(Settings.Edge, _band ?? Monitor.WorkArea, Bounds);
    }

    private void RegisterAppBar(int w, int h)
    {
        _appBarMessage = (int)Native.RegisterWindowMessage("SackSpaceDockAppBar");
        var d = new DockNative.APPBARDATA { cbSize = Marshal.SizeOf<DockNative.APPBARDATA>(), hWnd = _hwnd, uCallbackMessage = (uint)_appBarMessage };
        DockNative.SHAppBarMessage(DockNative.ABM_NEW, ref d);
        _appBar = true;
        SetAppBarPos(w, h);
    }

    private void SetAppBarPos(int w, int h)
    {
        var m = Monitor.Bounds;
        var d = new DockNative.APPBARDATA { cbSize = Marshal.SizeOf<DockNative.APPBARDATA>(), hWnd = _hwnd, uEdge = DockNative.Edge(Settings.Edge), rc = m };
        DockNative.SHAppBarMessage(DockNative.ABM_QUERYPOS, ref d);
        switch (Settings.Edge)
        {
            case "top": d.rc.Bottom = d.rc.Top + h; break;
            case "left": d.rc.Right = d.rc.Left + w; break;
            case "right": d.rc.Left = d.rc.Right - w; break;
            default: d.rc.Top = d.rc.Bottom - h; break;
        }
        DockNative.SHAppBarMessage(DockNative.ABM_SETPOS, ref d);
        _band = d.rc;
    }

    private void RemoveAppBar()
    {
        if (!_appBar) return;
        var d = new DockNative.APPBARDATA { cbSize = Marshal.SizeOf<DockNative.APPBARDATA>(), hWnd = _hwnd };
        DockNative.SHAppBarMessage(DockNative.ABM_REMOVE, ref d);
        _appBar = false;
        _band = null;
    }

    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        // A click must not take the focus from the app the user is in (WS_EX_NOACTIVATE does most; this covers the rest).
        if (msg == DockNative.WM_MOUSEACTIVATE && !IsKeyboardFocusWithin)
        {
            handled = true;
            return DockNative.MA_NOACTIVATE;
        }
        if (_appBar && msg == _appBarMessage && wParam == 1 /* ABN_POSCHANGED */)
        {
            var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
            SetAppBarPos((int)Math.Ceiling(ActualWidth * dpi), (int)Math.Ceiling(ActualHeight * dpi));
            Place();
        }
        return IntPtr.Zero;
    }

    // ── Keyboard (Ctrl+Alt+Shift+D) ───────────────────────────

    public void FocusFirst()
    {
        _returnFocus = Native.GetForegroundWindow();
        Reveal();
        Native.SetForegroundWindow(_hwnd);
        Activate();
        _cells.FirstOrDefault(c => c.View.Focusable)?.View.Focus();
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        if (_popover is { IsOpen: true }) { ClosePopover(); return; }
        Keyboard.ClearFocus();
        if (_returnFocus != IntPtr.Zero) Native.SetForegroundWindow(_returnFocus);
        if (Settings.AutoHide) _hideTimer.Start();
    }

    // ── Attention ─────────────────────────────────────────────

    public void UpdateFlash()
    {
        var flashing = _manager.Flashing;
        var any = false;
        foreach (var c in _cells.Where(c => c.Dot is not null))
        {
            var on = c.Windows.Any(w => flashing.Contains((IntPtr)w.Handle));
            c.Dot!.Tag = on;
            if (on) { c.Dot.SetResourceReference(Shape.FillProperty, "AccentBrush"); c.Dot.Width = c.Dot.Height = 7; any = true; }
            else { c.Dot.SetResourceReference(Shape.FillProperty, "TextBrush"); c.Dot.Width = c.Dot.Height = 5; c.Dot.Opacity = 0.9; }
        }
        if (any) _flashTimer.Start(); else _flashTimer.Stop();
    }

    private void Teardown()
    {
        _hideTimer.Stop();
        _flashTimer.Stop();
        ClosePopover();
        foreach (var c in _contexts) c.SetVisible(false);
        foreach (var c in _cells) DisposeWidget(c.View);
        RemoveAppBar();
        _strip?.Close();
    }

    /// <summary>A 2 px strip at the edge that brings the hidden Dock back (no mouse polling).</summary>
    private sealed class EdgeStrip : Window
    {
        private readonly DockWindow _dock;
        private readonly DispatcherTimer _wait = new() { Interval = TimeSpan.FromMilliseconds(150) };
        private IntPtr _hwnd;

        public EdgeStrip(DockWindow dock)
        {
            _dock = dock;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)); // all but invisible, still hit by the pointer
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            Width = Height = 2;
            SourceInitialized += (_, _) =>
            {
                _hwnd = new WindowInteropHelper(this).Handle;
                var ex = (long)Native.GetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE);
                Native.SetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE, (IntPtr)(ex | Native.WS_EX_TOOLWINDOW | DockNative.WS_EX_NOACTIVATE));
            };
            MouseEnter += (_, _) => _wait.Start();
            MouseLeave += (_, _) => _wait.Stop();
            _wait.Tick += (_, _) => { _wait.Stop(); if (IsMouseOver) { Hide(); _dock.Reveal(); } };
        }

        public void Show(string edge, Native.RECT area, Native.RECT dock)
        {
            Show();
            Place(edge, area, dock.Left, dock.Top, dock.Width, dock.Height);
        }

        public void Place(string edge, Native.RECT area, int x, int y, int w, int h)
        {
            if (_hwnd == IntPtr.Zero || !IsVisible) return;
            var (sx, sy, sw, sh) = edge switch
            {
                "top" => (x, area.Top, w, 2),
                "left" => (area.Left, y, 2, h),
                "right" => (area.Right - 2, y, 2, h),
                _ => (x, area.Bottom - 2, w, 2),
            };
            Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, sx, sy, sw, sh, Native.SWP_NOACTIVATE);
        }
    }
}
