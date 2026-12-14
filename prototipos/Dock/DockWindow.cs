using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using SackSpace.Core.Dock;
using SackSpace.Interop;
using SackSpace.Services;
using SackSpace.Shell;

namespace DockPrototipo;

internal static class Win32
{
    public const int GWL_EXSTYLE = Native.GWL_EXSTYLE, SW_MINIMIZE = Native.SW_MINIMIZE, SW_RESTORE = Native.SW_RESTORE;
    public const long WS_EX_TOOLWINDOW = Native.WS_EX_TOOLWINDOW, WS_EX_NOACTIVATE = 0x08000000;
    public static bool ShowWindow(IntPtr h, int cmd) => Native.ShowWindow(h, cmd);
    public static string Title(IntPtr h) => AppWindows.Title(h);
}

/// <summary>One icon in the Dock: a pinned app (maybe running) or a running app that is not pinned.</summary>
internal sealed class DockItem
{
    public required string Name;
    public required string IconSource;
    public PinnedApp? Pin;
    public List<OpenWindow> Windows = new();
    public readonly ScaleTransform Scale = new();
    public readonly TranslateTransform Shift = new();
    public FrameworkElement View = null!;
    public Ellipse Dot = null!;
}

/// <summary>
/// The Dock prototype: a small topmost tool window at the bottom of the primary screen's work area,
/// with pinned and running apps and macOS-style magnification. Spec: docs/diseno/dock.md.
/// </summary>
internal sealed class DockWindow : Window
{
    private const double IconSize = 48, Gap = 8, Magnification = 1.45, Radius = 2, PadX = 70, PadTop = 40, PadBottom = 10;

    private readonly List<PinnedApp> _pinned;
    private readonly StackPanel _row = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 7, 0, 7) };
    private readonly List<DockItem> _items = new();
    private readonly DispatcherTimer _rebuild;
    private WindowTracker? _tracker;
    private readonly string? _benchOut;

    public static bool LowQualityIcons, DwmTransparency, SimpleHover;
    public int MagnifyCalls { get; private set; }

    public int Changes { get; private set; }
    public double EnumMs { get; private set; }

    public DockWindow(List<PinnedApp> pinned, string? benchOut)
    {
        _pinned = pinned;
        _benchOut = benchOut;
        Title = "SackSpace Dock (prototipo)";
        WindowStyle = WindowStyle.None;
        // --dwm: a normal (non-layered) window whose transparent pixels the DWM composes, so WPF
        // can redraw only what changed instead of pushing the whole bitmap with UpdateLayeredWindow.
        AllowsTransparency = !DwmTransparency;
        if (DwmTransparency)
            System.Windows.Shell.WindowChrome.SetWindowChrome(this, new System.Windows.Shell.WindowChrome
            { GlassFrameThickness = new Thickness(-1), CaptionHeight = 0, ResizeBorderThickness = new Thickness(0), CornerRadius = new CornerRadius(0) });
        Background = null;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;

        var bar = new Border
        {
            CornerRadius = new CornerRadius(22),
            Background = Glass(),
            BorderBrush = Rim(),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(6, 0, 6, 0),
            Child = _row,
        };
        var stack = new Grid { Margin = new Thickness(PadX, PadTop, PadX, PadBottom), VerticalAlignment = VerticalAlignment.Bottom };
        stack.Children.Add(new BakedShadow { Radius = 22 });
        stack.Children.Add(bar);
        Content = stack;

        _rebuild = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Background, (_, _) => { _rebuild!.Stop(); Rebuild(); }, Dispatcher);
        _rebuild.Stop();

        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (DwmTransparency)
            {
                HwndSource.FromHwnd(hwnd)!.CompositionTarget!.BackgroundColor = Colors.Transparent;
                var m = new Native.MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
                Native.DwmExtendFrameIntoClientArea(hwnd, ref m);
                var none = 1; // DWMSBT_NONE
                Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_SYSTEMBACKDROP_TYPE, ref none, sizeof(int));
            }
            var ex = (long)Native.GetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE);
            Native.SetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE, (IntPtr)(ex | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE));
            var sw = Stopwatch.StartNew();
            _tracker = new WindowTracker();
            EnumMs = sw.Elapsed.TotalMilliseconds;
            _tracker.Changed += () => { Changes++; Bench.Log($"cambio: {_tracker.Windows.Count} ventanas"); _rebuild.Stop(); _rebuild.Start(); };
            Rebuild();
            Bench.Log($"listo {Describe()}");
            // Here and not in Loaded: with SizeToContent this window raises Loaded before SourceInitialized.
            if (_benchOut is not null) _ = Bench.Run(this, _tracker, _benchOut);
        };
        SizeChanged += (_, _) => Place();
        MouseMove += (_, e) => Magnify(e.GetPosition(_row).X);
        MouseLeave += (_, _) => Magnify(null);
        Closed += (_, _) => _tracker?.Dispose();
    }

    private void Place()
    {
        var area = SystemParameters.WorkArea; // primary screen, in DIPs
        Left = area.Left + (area.Width - ActualWidth) / 2;
        Top = area.Bottom - ActualHeight;
    }

    private static Brush Glass()
    {
        // Prototype stand-in for the pre-blurred wallpaper: the theme tint at level 1 (0.45 + 0.05).
        var b = new SolidColorBrush(Color.FromArgb((byte)(255 * 0.80), 0x14, 0x18, 0x24));
        b.Freeze();
        return b;
    }

    private static Brush Rim()
    {
        var b = new LinearGradientBrush(Color.FromArgb(0x66, 255, 255, 255), Color.FromArgb(0x14, 255, 255, 255), 90);
        b.Freeze();
        return b;
    }

    /// <summary>Groups the open windows under their pinned app or by AUMID/exe, then rebuilds the icons.</summary>
    private void Rebuild()
    {
        var items = DockGrouping.Group(_pinned, _tracker!.Windows.OrderBy(w => w.Handle)).Select(g => new DockItem
        {
            Name = g.Pinned?.Name ?? g.Windows[0].Title,
            Pin = g.Pinned,
            Windows = g.Windows.ToList(),
            IconSource = g.Pinned is { } p ? IconSourceOf(p.Target, p.Aumid) : IconSourceOf(g.Windows[0].Path, g.Windows[0].Aumid),
        }).ToList();

        _items.Clear();
        _row.Children.Clear();
        foreach (var item in items)
        {
            item.View = Build(item);
            _items.Add(item);
            _row.Children.Add(item.View);
        }
    }

    private static string IconSourceOf(string? path, string? aumid) =>
        aumid is not null && (path is null || path.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
            ? $"shell:AppsFolder\\{aumid}"
            : path ?? "";

    private FrameworkElement Build(DockItem item)
    {
        var image = new Image { Width = IconSize, Height = IconSize };
        RenderOptions.SetBitmapScalingMode(image, LowQualityIcons ? BitmapScalingMode.Linear : BitmapScalingMode.HighQuality);
        var px = (int)Math.Ceiling(IconSize * Magnification * VisualTreeHelper.GetDpi(this).DpiScaleX);
        _ = SetIcon(image, item.IconSource, px);

        item.Dot = new Ellipse
        {
            Width = 5, Height = 5, Fill = Brushes.White, Opacity = 0.85,
            VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, -6),
            Visibility = item.Windows.Count > 0 ? Visibility.Visible : Visibility.Hidden,
        };
        if (item.Windows.Any(w => _tracker!.Flashing.Contains((IntPtr)w.Handle))) item.Dot.Fill = Brushes.Orange;

        var cell = new Grid
        {
            Width = IconSize, Height = IconSize, Margin = new Thickness(Gap / 2, 0, Gap / 2, 0),
            Background = Brushes.Transparent, // whole cell clickable, not just the icon's pixels
            RenderTransformOrigin = new Point(0.5, 1),
            RenderTransform = new TransformGroup { Children = { item.Scale, item.Shift } },
            ToolTip = item.Windows.Count == 1 ? item.Windows[0].Title : item.Name,
        };
        cell.Children.Add(image);
        cell.Children.Add(item.Dot);
        cell.MouseLeftButtonUp += (_, _) => Activate(item);
        cell.MouseUp += (_, e) => { if (e.ChangedButton == MouseButton.Middle) Launch(item); };
        AutomationProperties_SetName(cell, item.Name);
        return cell;
    }

    private static void AutomationProperties_SetName(DependencyObject o, string name) =>
        System.Windows.Automation.AutomationProperties.SetName(o, name);

    private static async Task SetIcon(Image image, string source, int px)
    {
        if (source.Length == 0) return;
        image.Source = await ShellIcons.GetAsync(source, px);
    }

    /// <summary>Cosine falloff over Radius icons; neighbours slide apart so the grown icon has room.</summary>
    public void Magnify(double? x)
    {
        MagnifyCalls++;
        var slot = IconSize + Gap;
        var extra = new double[_items.Count];
        for (var i = 0; i < _items.Count; i++)
        {
            var s = 1.0;
            if (x is { } mx)
            {
                var d = Math.Abs(mx - (Gap / 2 + i * slot + IconSize / 2)) / slot;
                if (SimpleHover) s = d < 0.5 ? 1.2 : 1;
                else if (d < Radius) s = 1 + (Magnification - 1) * Math.Cos(d * Math.PI / (2 * Radius));
            }
            _items[i].Scale.ScaleX = _items[i].Scale.ScaleY = s;
            extra[i] = (s - 1) * IconSize;
        }
        var total = extra.Sum();
        var before = 0.0;
        for (var i = 0; i < _items.Count; i++)
        {
            _items[i].Shift.X = SimpleHover ? 0 : before + extra[i] / 2 - total / 2;
            before += extra[i];
        }
    }

    public double RowWidth => _row.ActualWidth;

    public string Describe() => string.Join(" | ", _items.Select(i => $"{i.Name}:{i.Windows.Count}"));

    private void Activate(DockItem item)
    {
        Bench.Log($"click {item.Name} windows={item.Windows.Count}");
        if (item.Windows.Count == 0) { Launch(item); return; }
        var fg = Native.GetForegroundWindow();
        var current = item.Windows.FindIndex(w => w.Handle == fg.ToInt64());
        if (item.Windows.Count == 1 && current == 0)
        {
            Win32.ShowWindow(fg, Win32.SW_MINIMIZE);
            Bench.Log($"minimize {item.Name}");
            return;
        }
        var next = (IntPtr)item.Windows[(current + 1) % item.Windows.Count].Handle;
        if (Native.IsIconic(next)) Win32.ShowWindow(next, Win32.SW_RESTORE);
        var ok = Native.SetForegroundWindow(next);
        Bench.Log($"activate {item.Name}: SetForegroundWindow={ok} foreground={(Native.GetForegroundWindow() == next ? "ok" : "otra")} iconic={Native.IsIconic(next)}");
        _ = Task.Delay(400).ContinueWith(_ => Bench.Log($"  +400 ms foreground={(Native.GetForegroundWindow() == next ? "ok" : Win32.Title(Native.GetForegroundWindow()))}"));
    }

    private static void Launch(DockItem item)
    {
        try
        {
            if (item.Pin is { } p)
                Process.Start(new ProcessStartInfo(p.Aumid is null ? p.Target : "explorer.exe", p.Aumid is null ? "" : $"shell:AppsFolder\\{p.Aumid}") { UseShellExecute = true });
            else if (item.Windows.FirstOrDefault()?.Path is { } path)
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception e) { Bench.Log($"launch {item.Name}: {e.Message}"); }
    }
}
