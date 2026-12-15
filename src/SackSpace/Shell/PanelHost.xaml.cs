using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using SackSpace.Core;
using SackSpace.Core.Model;
using SackSpace.Core.Themes;
using SackSpace.Core.Widgets;
using SackSpace.Interop;
using SackSpace.Widgets;
using Rect = SackSpace.Core.Rect;
using WpfRect = System.Windows.Rect;

namespace SackSpace.Shell;

/// <summary>
/// One panel on the desktop: glass, shadow, the widget inside, and the edit-mode handles.
/// Positions are DIPs in its HostView; they are written back to the PanelState when a
/// drag ends, so a move costs one save, not one per mouse move.
/// </summary>
public partial class PanelHost : UserControl
{
    private readonly HostView _host;
    private readonly DispatcherTimer _longPress = new() { Interval = TimeSpan.FromMilliseconds(550) };
    private Point _pressAt;
    private Rect _dragStart;
    private Point _mouseStart;
    private int _dragZ;
    private (MonitorInfo Monitor, Rect Bounds)? _drop;
    private FrameworkElement? _widget;

    public PanelState Panel { get; }
    public WidgetDescriptor Descriptor { get; }
    public Rect Bounds { get; private set; }
    /// <summary>The widget has a title row that the panel options can hide.</summary>
    public bool HasTitle { get; private set; }

    public PanelHost(PanelState panel, WidgetDescriptor descriptor, HostView host)
    {
        InitializeComponent();
        Panel = panel;
        Descriptor = descriptor;
        _host = host;

        MoveThumb.DragStarted += (_, _) => BeginDrag();
        MoveThumb.DragDelta += (_, _) => DragMove();
        MoveThumb.DragCompleted += (_, e) => EndDrag(e.Canceled);
        ResizeThumb.DragStarted += (_, _) => BeginDrag();
        ResizeThumb.DragDelta += (_, _) => DragResize();
        ResizeThumb.DragCompleted += (_, e) => EndDrag(e.Canceled);
        SettingsButton.Click += (_, _) => _host.OpenWidgetSettings(this);
        HideButton.Click += (_, _) => _host.HidePanel(this);
        RemoveButton.Click += (_, _) => _host.RemovePanel(this);

        _longPress.Tick += (_, _) => { _longPress.Stop(); Anim.ScaleTo(this, 1); _host.Manager.SetEditing(true); };
        PreviewMouseLeftButtonDown += OnPress;
        PreviewMouseMove += (_, e) => { if (_longPress.IsEnabled && (e.GetPosition(this) - _pressAt).Length > 8) CancelPress(); };
        PreviewMouseLeftButtonUp += (_, _) => CancelPress();
        MouseLeave += (_, _) => CancelPress();
        ContextMenuOpening += (_, _) => ContextMenu = _host.BuildPanelMenu(this);
        ContextMenu = new ContextMenu(); // placeholder so ContextMenuOpening fires

        Bounds = panel.Bounds;
        CreateWidget();
    }

    public void CreateWidget()
    {
        DisposeWidget();
        var factory = WidgetRegistry.Find(Panel.Widget);
        try
        {
            _widget = factory?.Create(new WidgetContext(Panel, _host.Services, _host))
                ?? Ui.Text(Loc.T("Este widget no está disponible en esta versión."), wrap: true);
        }
        catch (Exception ex)
        {
            Log.Error($"El widget '{Panel.Widget}' falló al crearse", ex);
            _widget = Ui.Text(Loc.T("Este widget no se pudo cargar."), wrap: true);
        }
        Body.Content = _widget;
        var headers = (_widget as Panel)?.Children.OfType<FrameworkElement>().Where(e => Equals(e.Tag, Ui.HeaderTag)).ToList() ?? [];
        HasTitle = headers.Count > 0;
        if (Panel.HideTitle) foreach (var header in headers) header.Visibility = Visibility.Collapsed;
    }

    /// <summary>The options changed: the widget applies them, or it is created again.</summary>
    public void SettingsChanged()
    {
        if (_widget is ISettingsListener listener) listener.SettingsChanged();
        else CreateWidget();
    }

    public void DisposeWidget()
    {
        (_widget as IDisposable)?.Dispose();
        _widget = null;
        Body.Content = null;
    }

    /// <summary>Where the panel is drawn (not saved until a drag ends).</summary>
    public void Place(Rect r)
    {
        Bounds = r;
        Canvas.SetLeft(this, r.X);
        Canvas.SetTop(this, r.Y);
        Width = r.Width;
        Height = r.Height;
        UpdateGlass();
    }

    public void UpdateGlass()
    {
        var clear = _host.ClearGlass;
        // The shadow is an opaque shape; clear glass would show it.
        Shadow.Visibility = clear ? Visibility.Collapsed : Visibility.Visible;
        GlassBrush.ImageSource = clear ? null : _host.WallpaperImage;
        var vb = _host.GlassViewbox(Bounds);
        if (!vb.IsEmpty) GlassBrush.Viewbox = vb;
        ApplyTint();
    }

    /// <summary>The panel's own colour and opacity, or the theme's, raised where the wallpaper behind would make the text hard to read.</summary>
    public void ApplyTint()
    {
        var theme = _host.Services.Theme.Current;
        var solid = theme.Material == "solid";
        // Solid (theme or accessibility) is opaque even where the panel asks for its own opacity.
        if (Panel.Tint is null && (Panel.Opacity is null || solid) && (solid || _host.ClearGlass))
        {
            Tint.SetResourceReference(BackgroundProperty, "GlassTintBrush");
            return;
        }
        var c = Panel.Tint is not null && Argb.TryParse(Panel.Tint, out var own) ? own : theme.GlassTint;
        var opacity = Math.Clamp(solid && Panel.Tint is null ? 1 : Panel.Opacity ?? theme.GlassOpacity, 0, 1);
        // Clear glass shows the live desktop, which cannot be read: only frosted glass is checked.
        if (!_host.ClearGlass && !solid) opacity = _host.ReadableOpacity(Bounds, c, theme.SecondaryForeground, opacity); // the dimmer text: then the main one reads too
        if (Panel.Tint is null && Panel.Opacity is null && opacity <= theme.GlassOpacity)
        {
            Tint.SetResourceReference(BackgroundProperty, "GlassTintBrush");
            return;
        }
        var brush = new SolidColorBrush(Color.FromArgb((byte)Math.Round(opacity * 255), c.R, c.G, c.B));
        brush.Freeze();
        Tint.Background = brush;
    }

    public void SetEditing(bool editing)
    {
        EditLayer.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
        Body.IsHitTestVisible = !editing;
        if (editing) Anim.Fade(EditLayer, 1, 160);
    }

    // ── Long press: like Android, hold a panel to start arranging ──────────

    private void OnPress(object sender, MouseButtonEventArgs e)
    {
        if (_host.Manager.IsEditing || e.ClickCount > 1 || _host.Services.Session.Config.General.LockLayout) return;
        _pressAt = e.GetPosition(this);
        _longPress.Start();
        Anim.ScaleTo(this, 0.985, 400);
    }

    private void CancelPress()
    {
        if (!_longPress.IsEnabled) return;
        _longPress.Stop();
        Anim.ScaleTo(this, 1);
    }

    // ── Drag and resize (mouse position in the host, so snapping never drifts) ──

    private void BeginDrag()
    {
        _dragStart = Bounds;
        _mouseStart = Mouse.GetPosition(_host);
        _dragZ = Panel.Z;
        _drop = null;
        Panel.Z = _host.NextZ();
        Canvas.SetZIndex(this, Panel.Z);
        Shadow.Opacity = 1;
        Anim.ScaleTo(this, 1.015);
    }

    private void DragMove() => DragMove(_host.PointToScreen(Mouse.GetPosition(_host)));

    private void DragMove(Point cursor)
    {
        var grab = new Point(_mouseStart.X - _dragStart.X, _mouseStart.Y - _dragStart.Y);
        _drop = _host.Manager.PreviewPanelMove(Panel, _host.Monitor, cursor, grab);
        var m = _host.Monitor;
        var area = new Rect(m.WorkArea.Left, m.WorkArea.Top, m.WorkArea.Width, m.WorkArea.Height);
        var raw = LayoutMath.DragToMonitor(_dragStart, area, m.Scale, cursor.X, cursor.Y, grab.X, grab.Y);
        Place(LayoutMath.SnapMove(raw, _host.OtherBounds(this), _host.LayoutBounds));
    }

    private void DragResize()
    {
        var p = Mouse.GetPosition(_host);
        var raw = _dragStart with
        {
            Width = _dragStart.Width + p.X - _mouseStart.X,
            Height = _dragStart.Height + p.Y - _mouseStart.Y,
        };
        Place(LayoutMath.SnapResize(raw, _host.OtherBounds(this), _host.LayoutBounds, Descriptor.MinWidth, Descriptor.MinHeight));
    }

    private void EndDrag(bool canceled)
    {
        _host.Manager.ClearPanelDrop();
        Shadow.SetResourceReference(OpacityProperty, "ShadowOpacity"); // back to the theme's strength
        Anim.ScaleTo(this, 1);
        if (canceled)
        {
            Place(_dragStart);
            Panel.Z = _dragZ;
            Canvas.SetZIndex(this, _dragZ);
            _drop = null;
            return;
        }
        if (_drop is { } drop)
        {
            _drop = null;
            _host.Manager.MovePanel(Panel, drop.Monitor, drop.Bounds);
            return;
        }
        Panel.Bounds = Bounds;
        Panel.Monitor = _host.Monitor.Key;
        _host.Services.Session.MarkDirty();
    }

    public static WpfRect ToWpf(Rect r) => new(r.X, r.Y, r.Width, r.Height);
}
