using SackSpace.Core.Themes;
using System.Windows.Media.Imaging;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using SackSpace.Core;
using SackSpace.Core.Model;
using SackSpace.Core.Widgets;
using SackSpace.Interop;
using SackSpace.Services;
using SackSpace.Theming;
using SackSpace.Widgets;
using Rect = SackSpace.Core.Rect;
using WpfRect = System.Windows.Rect;

namespace SackSpace.Shell;

/// <summary>
/// Everything SackSpace draws on one monitor: the active workspace's panels, the
/// workspace bar (primary monitor), and the edit-mode extras. Coordinates are DIPs
/// from the top-left of the monitor's work area, the same ones PanelState stores.
/// </summary>
public partial class HostView : UserControl
{
    /// <summary>Room kept free under the workspace bar.</summary>
    public const double BarReserve = 72;

    private readonly DispatcherTimer _snackTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private Canvas? _layer;
    private string? _workspaceId;
    /// <summary>
    /// Workspaces seen before, still built but collapsed: going back only shows them (building a
    /// layer and rasterising it in software was most of a switch). Glass: the version they were drawn with.
    /// </summary>
    private readonly Dictionary<string, (Canvas Layer, int Glass)> _kept = new();
    private int _glass;
    private WallpaperImage? _wallpaper;
    private Action? _snackAction;

    public HostManager Manager { get; }
    public AppServices Services { get; }
    public MonitorInfo Monitor { get; private set; }
    public WorkspaceBar? Bar => BarSlot.Content as WorkspaceBar;

    public double DpiScale => VisualTreeHelper.GetDpi(this).DpiScaleX;
    public ImageSource? WallpaperImage => _wallpaper?.Blurred;
    /// <summary>Panels show the live desktop through a tint instead of the blurred copy.</summary>
    /// <summary>The «clear» material: the user's Cristal transparente or the theme's own.</summary>
    public bool ClearGlass => Services.Theme.Current.Material == "clear";
    public IEnumerable<PanelHost> Panels => _layer?.Children.OfType<PanelHost>() ?? [];
    public Workspace? CurrentWorkspace => Manager.WorkspacesOn(Monitor.Key).FirstOrDefault(w => w.Id == _workspaceId);
    public bool SheetOpen => Overlay.Visibility == Visibility.Visible;

    /// <summary>The work area in DIPs (known before the window is laid out).</summary>
    public Size AreaSize => new(Monitor.WorkArea.Width / Monitor.Scale, Monitor.WorkArea.Height / Monitor.Scale);

    /// <summary>Where panels may go: the work area minus the bar's strip.</summary>
    public Rect LayoutBounds
    {
        get
        {
            var top = Bar is not null ? BarReserve : 0;
            return new Rect(0, top, AreaSize.Width, Math.Max(100, AreaSize.Height - top));
        }
    }

    public HostView(HostManager manager, AppServices services, MonitorInfo monitor)
    {
        InitializeComponent();
        Manager = manager;
        Services = services;
        Monitor = monitor;
        DotGrid.Fill = MakeDots();

        AddWidgetButton.Click += (_, _) => OpenGallery();
        ArrangeButton.Click += (_, _) => ArrangePanels();
        IconsButton.Click += (_, _) => { if (CurrentWorkspace is { } ws) OpenSheet(new DesktopIconsSheet(this, ws)); };
        DoneButton.Click += (_, _) => Manager.SetEditing(false);
        // A click on the blurred backdrop is a click "on the desktop": back to normal.
        Backdrop.MouseLeftButtonDown += (_, e) => { e.Handled = true; Manager.SetRaised(false); };
        OverlayScrim.MouseLeftButtonDown += (_, e) => { e.Handled = true; CloseSheet(); };
        SnackAction.Click += (_, _) => { var a = _snackAction; HideSnackbar(); a?.Invoke(); };
        _snackTimer.Tick += (_, _) => HideSnackbar();
    }

    public void SetMonitor(MonitorInfo monitor)
    {
        Monitor = monitor;
        UpdateWallpaper();
        ReloadPanels();
    }

    // ── Workspaces ───────────────────────────────────────────

    /// <summary>Shows a workspace; with a direction the old one slides out and the new one in.</summary>
    public void ShowWorkspace(Workspace ws, int direction = 0, bool animate = false)
    {
        var old = _layer;
        var oldId = _workspaceId;
        _workspaceId = ws.Id;
        if (_kept.Remove(ws.Id, out var kept) && kept.Layer != old)
        {
            _layer = kept.Layer;
            _layer.Visibility = Visibility.Visible;
            _layer.Opacity = 1;
            // Catch up with what changed while it was hidden.
            foreach (var p in Panels)
            {
                p.SetEditing(Manager.IsEditing);
                if (kept.Glass != _glass) p.UpdateGlass();
            }
            ReloadIcons();
        }
        else
        {
            _layer = BuildLayer(ws);
            Layers.Children.Add(_layer);
        }
        if (animate && direction != 0 && Anim.Enabled) _layer.Opacity = 0;
        if (old is not null && old != _layer)
        {
            if (oldId is not null && oldId != ws.Id) Keep(oldId, old);
            else Retire(old);
        }
        // A workspace deleted since: its layer goes.
        foreach (var gone in _kept.Keys.Where(id => Services.Session.Config.AllWorkspaces.All(w => w.Id != id)).ToList())
            if (_kept.Remove(gone, out var g)) Retire(g.Layer);
        if (!animate) return;
        // Every frame of a full-screen layer is redrawn in software: one short fade, nothing sliding.
        if (direction != 0) Anim.Fade(_layer, 1, 160);
        else foreach (var p in Panels) Anim.Pop(p);
    }

    /// <summary>Rebuilds the current workspace's panels (after a move between monitors or an import).</summary>
    public void ReloadPanels()
    {
        DropKept();
        var ws = Manager.WorkspaceOn(Monitor.Key);
        if (ws is not null) ShowWorkspace(ws);
    }

    private Canvas BuildLayer(Workspace ws)
    {
        var canvas = new Canvas();
        if (ShowsIcons) canvas.Children.Add(new DesktopIconGrid(this, ws));
        foreach (var panel in ws.Panels.Where(p => !p.Hidden && Monitor.Owns(p.Monitor)).OrderBy(p => p.Z))
            canvas.Children.Add(MakeHost(panel));
        return canvas;
    }

    /// <summary>Desktop icons go on the primary monitor, like Windows' own on a fresh setup.</summary>
    private bool ShowsIcons => Services.Icons.Enabled && Monitor.IsPrimary;

    /// <summary>Redraws the desktop icons of the workspace shown, leaving its panels alone.</summary>
    public void ReloadIcons()
    {
        if (_layer is null || CurrentWorkspace is not { } ws) return;
        foreach (var old in _layer.Children.OfType<DesktopIconGrid>().ToList()) _layer.Children.Remove(old);
        if (ShowsIcons) _layer.Children.Insert(0, new DesktopIconGrid(this, ws));
        IconsButton.Visibility = ShowsIcons ? Visibility.Visible : Visibility.Collapsed;
    }

    private PanelHost MakeHost(PanelState panel)
    {
        var descriptor = WidgetRegistry.Find(panel.Widget)?.Descriptor
            ?? new WidgetDescriptor(panel.Widget, Loc.T("Widget no disponible"), "", Glyphs.Info, 300, 200, 160, 110, []);
        var host = new PanelHost(panel, descriptor, this);
        // Off-screen after a resolution change: drawn inside, saved only if the user moves it.
        host.Place(LayoutMath.Clamp(panel.Bounds, LayoutBounds));
        Canvas.SetZIndex(host, panel.Z);
        host.SetEditing(Manager.IsEditing);
        return host;
    }

    private PanelHost AddHost(PanelState panel)
    {
        var host = MakeHost(panel);
        _layer?.Children.Add(host);
        return host;
    }

    private void Keep(string id, Canvas layer)
    {
        layer.Visibility = Visibility.Collapsed;
        _kept[id] = (layer, _glass);
    }

    private void DropKept()
    {
        foreach (var (layer, _) in _kept.Values) Retire(layer);
        _kept.Clear();
    }

    private void Retire(Canvas old)
    {
        Layers.Children.Remove(old);
        foreach (var p in old.Children.OfType<PanelHost>()) p.DisposeWidget();
    }

    public void DisposeAll()
    {
        foreach (var p in Panels) p.DisposeWidget();
        DropKept();
        Layers.Children.Clear();
        _layer = null;
        _snackTimer.Stop();

        BarSlot.Content = null;
    }

    // ── Modes ────────────────────────────────────────────────

    public void SetMode(bool raised, bool editing)
    {
        Backdrop.IsHitTestVisible = raised;
        // Full-screen layers: shown at once, a fade would redraw the whole screen for each frame.
        Anim.Set(Backdrop, raised ? 1 : 0);
        Anim.Set(DotGrid, editing ? 1 : 0);
        if (editing && EditToolbar.Visibility != Visibility.Visible)
        {
            EditToolbar.Visibility = Visibility.Visible;
            Anim.SlideIn(EditToolbar, 0, 30);
        }
        else if (!editing) EditToolbar.Visibility = Visibility.Collapsed;
        IconsButton.Visibility = ShowsIcons ? Visibility.Visible : Visibility.Collapsed;
        foreach (var p in Panels) p.SetEditing(editing);
        Bar?.SetEditing(editing);
        if (!raised) CloseSheet();
    }

    /// <summary>Escape: closes the sheet, then leaves edit mode, then lowers the panels.</summary>
    public void HandleEscape()
    {
        if (SheetOpen) CloseSheet();
        else Manager.SetRaised(false);
    }

    /// <summary>Behind a maximized window: draw nothing until it goes.</summary>
    public void SetResting(bool resting) => Visibility = resting ? Visibility.Hidden : Visibility.Visible;

    public void SetBar(WorkspaceBar? bar)
    {
        if (ReferenceEquals(BarSlot.Content, bar)) return;

        BarSlot.Content = bar;
    }

    // ── Glass ────────────────────────────────────────────────

    public void UpdateWallpaper()
    {
        _wallpaper = Services.Wallpaper.Get(Monitor);
        _pixels = null;
        BackdropBrush.ImageSource = _wallpaper.Blurred;
        BackdropBrush.Viewbox = GlassViewbox(new Rect(0, 0, AreaSize.Width, AreaSize.Height));
        _glass++;
        foreach (var p in Panels) p.UpdateGlass();
        Bar?.UpdateGlass();
    }

    /// <summary>
    /// The part of the small blurred wallpaper that lies behind a rectangle of this view.
    /// The bitmap covers the whole monitor; the view covers the work area.
    /// </summary>
    public WpfRect GlassViewbox(Rect r)
    {
        if (_wallpaper is null) return WpfRect.Empty;
        var b = _wallpaper.Bounds;
        var k = _wallpaper.Blurred.PixelWidth / (double)Math.Max(1, b.Width);
        var s = Monitor.Scale;
        return new WpfRect(
            (Monitor.WorkArea.Left - b.Left + r.X * s) * k,
            (Monitor.WorkArea.Top - b.Top + r.Y * s) * k,
            Math.Max(1, r.Width * s * k),
            Math.Max(1, r.Height * s * k));
    }

    private byte[]? _pixels;
    private int _pixelWidth, _pixelHeight;

    /// <summary>
    /// The opacity a tint needs at this rectangle so the text reaches 4.5:1 over the blurred wallpaper
    /// behind it: the worst of a 6×6 grid of samples. The opacity given if there is no wallpaper to read.
    /// </summary>
    public double ReadableOpacity(Rect r, Argb tint, Argb text, double opacity)
    {
        var vb = GlassViewbox(r);
        if (_wallpaper is null || vb.IsEmpty) return opacity;
        if (_pixels is null)
        {
            var bgra = new FormatConvertedBitmap(_wallpaper.Blurred, PixelFormats.Bgra32, null, 0);
            _pixelWidth = bgra.PixelWidth;
            _pixelHeight = bgra.PixelHeight;
            _pixels = new byte[_pixelWidth * _pixelHeight * 4];
            bgra.CopyPixels(_pixels, _pixelWidth * 4, 0);
        }
        var needed = opacity;
        for (var i = 0; i < 6; i++)
        for (var j = 0; j < 6; j++)
        {
            var x = Math.Clamp((int)(vb.X + vb.Width * (i + 0.5) / 6), 0, _pixelWidth - 1);
            var y = Math.Clamp((int)(vb.Y + vb.Height * (j + 0.5) / 6), 0, _pixelHeight - 1);
            var k = (y * _pixelWidth + x) * 4;
            var backdrop = new Argb(255, _pixels[k + 2], _pixels[k + 1], _pixels[k]);
            needed = Math.Max(needed, Contrast.OpacityFor(backdrop, tint, text, opacity));
        }
        return needed;
    }

    // ── Panels ───────────────────────────────────────────────

    public IEnumerable<Rect> OtherBounds(PanelHost except) => Panels.Where(p => p != except).Select(p => p.Bounds);

    public void ShowPanelDrop(Rect? bounds)
    {
        PanelDrop.Visibility = bounds is null ? Visibility.Collapsed : Visibility.Visible;
        if (bounds is not { } r) return;
        Canvas.SetLeft(PanelDrop, r.X);
        Canvas.SetTop(PanelDrop, r.Y);
        PanelDrop.Width = r.Width;
        PanelDrop.Height = r.Height;
    }

    public int NextZ() => Panels.Select(p => p.Panel.Z).DefaultIfEmpty(0).Max() + 1;

    public void AddWidget(WidgetDescriptor d)
    {
        var ws = CurrentWorkspace;
        if (ws is null) return;
        var spot = LayoutMath.FindFreeSpot(d.DefaultWidth, d.DefaultHeight, Panels.Select(p => p.Bounds), LayoutBounds);
        var panel = new PanelState { Widget = d.Id, Monitor = Monitor.Key, Bounds = spot, Z = NextZ() };
        ws.Panels.Add(panel);
        Services.Session.MarkDirty();
        Anim.Pop(AddHost(panel));
    }

    /// <summary>A widget asks for another height (the schedule folding up); kept on screen and saved.</summary>
    public void ResizePanel(PanelState panel, double height, double? width = null)
    {
        var host = Panels.FirstOrDefault(p => p.Panel == panel);
        if (host is null) return;
        var r = LayoutMath.Clamp(host.Bounds with
        {
            Height = Math.Max(host.Descriptor.MinHeight, height),
            Width = Math.Max(host.Descriptor.MinWidth, width ?? host.Bounds.Width),
        }, LayoutBounds);
        host.Place(r);
        panel.Bounds = r;
        Services.Session.MarkDirty();
    }

    public void RestorePanel(PanelState panel)
    {
        panel.Hidden = false;
        panel.Monitor = Monitor.Key;
        var others = Panels.Select(p => p.Bounds).ToList();
        var bounds = LayoutMath.Clamp(panel.Bounds, LayoutBounds);
        panel.Bounds = others.Any(o => o.IntersectsWith(bounds))
            ? LayoutMath.FindFreeSpot(bounds.Width, bounds.Height, others, LayoutBounds)
            : bounds;
        panel.Z = NextZ();
        Services.Session.MarkDirty();
        Anim.Pop(AddHost(panel));
    }

    public void HidePanel(PanelHost p)
    {
        var ws = CurrentWorkspace;
        p.Panel.Hidden = true;
        Services.Session.MarkDirty();
        DropPanel(p);
        ShowSnackbar(Loc.T("«{0}» oculto. Lo tienes en «Añadir widget».", p.Descriptor.Name), "Deshacer", () =>
        {
            p.Panel.Hidden = false;
            Services.Session.MarkDirty();
            if (ws?.Id == _workspaceId) Anim.Pop(AddHost(p.Panel));
        });
    }

    public void RemovePanel(PanelHost p)
    {
        var ws = CurrentWorkspace;
        if (ws is null) return;
        var index = ws.Panels.IndexOf(p.Panel);
        ws.Panels.Remove(p.Panel);
        Services.Session.MarkDirty();
        DropPanel(p);
        ShowSnackbar(Loc.T("«{0}» quitado.", p.Descriptor.Name), "Deshacer", () =>
        {
            ws.Panels.Insert(Math.Clamp(index, 0, ws.Panels.Count), p.Panel);
            Services.Session.MarkDirty();
            if (ws.Id == _workspaceId) Anim.Pop(AddHost(p.Panel));
        });
    }

    private void DropPanel(PanelHost p)
    {
        p.IsHitTestVisible = false;
        Anim.ScaleTo(p, 0.92, 160);
        Anim.Fade(p, 0, 160, () =>
        {
            (p.Parent as Panel)?.Children.Remove(p);
            p.DisposeWidget();
        });
    }

    /// <summary>"Ordenar": every panel into a free place, no overlaps, right side first.</summary>
    public void ArrangePanels()
    {
        var hosts = Panels.OrderByDescending(p => p.Bounds.Right).ThenBy(p => p.Bounds.Y).ToList();
        var rects = LayoutMath.Arrange(hosts.Select(h => h.Bounds).ToList(), LayoutBounds);
        for (var i = 0; i < hosts.Count; i++)
        {
            var h = hosts[i];
            var from = h.Bounds;
            h.Place(rects[i]);
            h.Panel.Bounds = rects[i];
            h.Panel.Monitor = Monitor.Key;
            if (Anim.Enabled)
            {
                var t = Anim.Translate(h);
                t.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(from.X - rects[i].X, 0, Anim.Ms(320)) { EasingFunction = Anim.EaseInOut });
                t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(from.Y - rects[i].Y, 0, Anim.Ms(320)) { EasingFunction = Anim.EaseInOut });
            }
        }
        Services.Session.MarkDirty();
    }

    public ContextMenu BuildPanelMenu(PanelHost p)
    {
        var menu = new ContextMenu();
        menu.Items.Add(Manager.IsEditing
            ? Ui.Item(Loc.T("Terminar de editar"), Glyphs.Accept, () => Manager.SetEditing(false))
            : Ui.Item(Loc.T("Editar el diseño"), Glyphs.Edit, () => Manager.SetEditing(true)));
        menu.Items.Add(Ui.Item(Loc.T("Opciones"), Glyphs.Settings, () => OpenWidgetSettings(p)));
        menu.Items.Add(new Separator());
        for (var i = 0; i < Manager.Monitors.Count; i++)
        {
            var m = Manager.Monitors[i];
            if (m.Key == Monitor.Key) continue;
            menu.Items.Add(Ui.Item(Loc.T("Mover a {0}", m.Label(i)), Glyphs.Monitor, () => Manager.MovePanel(p.Panel, m)));
        }
        menu.Items.Add(Ui.Item(Loc.T("Ocultar"), Glyphs.Hide, () => HidePanel(p)));
        menu.Items.Add(Ui.Item(Loc.T("Quitar"), Glyphs.Delete, () => RemovePanel(p)));
        menu.Items.Add(new Separator());
        menu.Items.Add(Ui.Item(Loc.T("Personalizar SackSpace"), Glyphs.Settings, () => Manager.OpenSettings()));
        return menu;
    }

    // ── Sheets ───────────────────────────────────────────────

    public void OpenGallery() => OpenSheet(new GallerySheet(this));

    public void OpenWidgetSettings(PanelHost p) => OpenSheet(new WidgetSettingsSheet(p, this));

    /// <summary>Shows a card over the raised desktop (it needs the keyboard, so the panels come up).</summary>
    public void OpenSheet(FrameworkElement sheet)
    {
        if (!Manager.IsRaised)
        {
            _cameFrom = Native.GetForegroundWindow();
            Manager.SetRaised(true);
        }
        (Window.GetWindow(this) as DesktopHost)?.FocusHost();
        // The sheet's shadow, sized and placed with it.
        var card = new Grid { HorizontalAlignment = sheet.HorizontalAlignment, VerticalAlignment = sheet.VerticalAlignment };
        var shadow = new BakedShadow();
        shadow.SetResourceReference(BakedShadow.RadiusProperty, "PanelCornerRadiusValue"); // the Sheet style's corners
        card.Children.Add(shadow);
        card.Children.Add(sheet);
        SheetSlot.Content = card;
        Overlay.Visibility = Visibility.Visible;
        Anim.Set(OverlayScrim, 1);
        Anim.SlideIn(card, 0, 40);
    }

    /// <summary>The window that was in front when a sheet brought the panels up; zero when they already were.</summary>
    private IntPtr _cameFrom;

    public void CloseSheet() => CloseSheet(dismissed: true);

    /// <param name="dismissed">Closed without choosing anything: everything goes back to where it was.</param>
    public void CloseSheet(bool dismissed)
    {
        if (!SheetOpen) return;
        Anim.Set(OverlayScrim, 0);
        Overlay.Visibility = Visibility.Collapsed;
        SheetSlot.Content = null;
        var back = _cameFrom;
        _cameFrom = IntPtr.Zero;
        if (!dismissed || back == IntPtr.Zero || !Manager.IsRaised || Manager.IsEditing) return;
        Manager.SetRaised(false);
        Native.SetForegroundWindow(back);
    }

    // ── Snackbar ─────────────────────────────────────────────

    public void ShowSnackbar(string text) => ShowSnackbar(text, null, null);

    public void ShowSnackbar(string text, string? action, Action? onAction)
    {
        SnackText.Text = Loc.T(text);
        _snackAction = onAction;
        SnackAction.Content = action is null ? null : Loc.T(action);
        SnackAction.Visibility = action is null ? Visibility.Collapsed : Visibility.Visible;
        Snackbar.Visibility = Visibility.Visible;
        Anim.SlideIn(Snackbar, 0, 24);
        _snackTimer.Stop();
        _snackTimer.Interval = TimeSpan.FromSeconds(action is null ? 4 : 7);
        _snackTimer.Start();
    }

    private void HideSnackbar()
    {
        _snackTimer.Stop();
        _snackAction = null;
        Anim.Fade(Snackbar, 0, 180, () => Snackbar.Visibility = Visibility.Collapsed);
    }

    // ── Helpers ──────────────────────────────────────────────

    private static Brush MakeDots()
    {
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new WpfRect(0, 0, 24, 24))));
        group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromArgb(80, 255, 255, 255)), null,
            new EllipseGeometry(new Point(12, 12), 1.4, 1.4)));
        var brush = new DrawingBrush(group)
        {
            TileMode = TileMode.Tile,
            Viewbox = new WpfRect(0, 0, 24, 24),
            ViewboxUnits = BrushMappingMode.Absolute,
            Viewport = new WpfRect(0, 0, 24, 24),
            ViewportUnits = BrushMappingMode.Absolute,
        };
        brush.Freeze();
        return brush;
    }
}
