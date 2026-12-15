using Loc = SackSpace.Core.Loc;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using SackSpace.Core.Hotkeys;
using SackSpace.Core.Model;
using SackSpace.Core.Profiles;
using SackSpace.Core.Storage;
using SackSpace.Core.Themes;
using SackSpace.Interop;
using SackSpace.Services;
using SackSpace.Shell;

namespace SackSpace.Settings;

/// <summary>
/// The Personalization Centre (it was «Ajustes»): a normal Windows 11 window (Mica, dark or light like the theme)
/// with a page list on the left. Every change applies and saves at once; there is no
/// "Save" button.
/// </summary>
public sealed partial class SettingsWindow : Window
{
    private static readonly (string Id, string Glyph, string Title)[] Pages =
    [
        ("general", Glyphs.Settings, Loc.T("General")),
        ("apariencia", Glyphs.Color, Loc.T("Apariencia")),
        ("espacios", Glyphs.Grid, Loc.T("Espacios")),
        ("dock", Glyphs.Apps, Loc.T("Dock")),
        ("widgets", Glyphs.Gauge, Loc.T("Widgets")),
        ("atajos", Glyphs.Keyboard, Loc.T("Atajos de teclado")),
        ("perfiles", Glyphs.Document, Loc.T("Perfiles")),
        ("datos", Glyphs.Shield, Loc.T("Datos y privacidad")),
        ("acerca", Glyphs.Info, Loc.T("Acerca de")),
    ];

    public static readonly string[] Swatches =
        ["#7C9CFF", "#4FD1C5", "#FF5C8A", "#B48CFF", "#FFB454", "#5CD67A", "#FF7A59", "#4DB8FF", "#E879F9", "#A3A3A3"];

    private readonly AppServices _s;
    private readonly bool _mica = Environment.OSVersion.Version.Build >= 22621;
    private readonly StackPanel _nav = new() { Margin = new Thickness(12, 0, 12, 12) };
    private readonly StackPanel _page = new() { MaxWidth = 820, Margin = new Thickness(36, 48, 36, 36) };
    private readonly ScrollViewer _scroll;
    private string _current = "general";
    private string? _workspaceMonitor;
    private KeyEventHandler? _capture;

    private AppConfig Config => _s.Session.Config;

    public SettingsWindow(AppServices services)
    {
        _s = services;
        Title = Loc.T("Centro de personalización");
        Width = 980;
        Height = 700;
        MinWidth = 760;
        MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        UseLayoutRounding = true;
        Icon = BitmapFrame.Create(new Uri("pack://application:,,,/Assets/sackspace.ico"));
        SetResourceReference(FontFamilyProperty, "AppFont");
        SetResourceReference(ForegroundProperty, "TextBrush");
        if (_mica)
        {
            // The whole window is "frame", so Mica shows through; DWM still draws the caption buttons.
            WindowChrome.SetWindowChrome(this, new WindowChrome { GlassFrameThickness = new Thickness(-1), CaptionHeight = 40, ResizeBorderThickness = new Thickness(6) });
            Background = Brushes.Transparent;
        }

        var root = new Grid();
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(260) });
        root.ColumnDefinitions.Add(new ColumnDefinition());

        var left = new DockPanel();
        var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(24, 14, 0, 22) };
        brand.Children.Add(new Image { Source = Icon, Width = 20, Height = 20, Margin = new Thickness(0, 0, 10, 0) });
        brand.Children.Add(new TextBlock { Text = Loc.T("Personalizar SackSpace"), FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        DockPanel.SetDock(brand, Dock.Top);
        left.Children.Add(brand);
        left.Children.Add(_nav);
        root.Children.Add(left);

        _scroll = new ScrollViewer { Content = _page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var pageBg = new Border { CornerRadius = new CornerRadius(10, 0, 0, 0), Child = _scroll, Margin = new Thickness(0, 40, 0, 0) };
        pageBg.SetResourceReference(Border.BackgroundProperty, "HoverBrush");
        Grid.SetColumn(pageBg, 1);
        root.Children.Add(pageBg);
        Content = root;

        _s.Theme.Changed += ApplyBackdrop;
        Closed += (_, _) => { _s.Theme.Changed -= ApplyBackdrop; EndCapture(); };
        ShowPage("general");
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ApplyBackdrop();
    }

    private void ApplyBackdrop()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        var dark = _s.Theme.Current.IsDark ? 1 : 0;
        Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
        if (_mica)
        {
            HwndSource.FromHwnd(hwnd)!.CompositionTarget!.BackgroundColor = Colors.Transparent;
            var mica = 2;
            Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_SYSTEMBACKDROP_TYPE, ref mica, sizeof(int));
        }
        else
        {
            var t = _s.Theme.Current.GlassTint;
            Background = new SolidColorBrush(Color.FromRgb(t.R, t.G, t.B));
        }
    }

    // ── Navigation ───────────────────────────────────────────

    public void ShowPage(string id)
    {
        EndCapture();
        if (Pages.All(p => p.Id != id)) id = "general";
        _current = id;
        RenderNav();
        _page.Children.Clear();
        switch (id)
        {
            case "general": General(); break;
            case "apariencia": Appearance(); break;
            case "espacios": Workspaces(); break;
            case "dock": DockPage(); break;
            case "widgets": WidgetsPage(); break;
            case "atajos": Hotkeys(); break;
            case "perfiles": ProfilesPage(); break;
            case "datos": Data(); break;
            default: About(); break;
        }
    }

    private void Refresh()
    {
        var offset = _scroll.VerticalOffset;
        ShowPage(_current);
        _scroll.ScrollToVerticalOffset(offset);
    }

    private void RenderNav()
    {
        _nav.Children.Clear();
        foreach (var (id, glyph, title) in Pages)
        {
            var selected = id == _current;
            var row = new Grid();
            var bar = new Border { Width = 3, Height = 16, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Visibility = selected ? Visibility.Visible : Visibility.Hidden };
            bar.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
            var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(14, 0, 0, 0) };
            var icon = Ui.Glyph(glyph, 15, selected ? "AccentBrush" : "TextSecondaryBrush");
            icon.Margin = new Thickness(0, 0, 14, 0);
            line.Children.Add(icon);
            line.Children.Add(new TextBlock { Text = title, FontSize = 13.5, VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(bar);
            row.Children.Add(line);
            var face = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(0, 9, 0, 9), Margin = new Thickness(0, 0, 0, 2), Child = row, Background = Brushes.Transparent };
            if (selected) face.SetResourceReference(Border.BackgroundProperty, "HoverBrush");
            var b = new Button { Content = face, Template = GallerySheet.BareButton(), Cursor = Cursors.Hand, HorizontalContentAlignment = HorizontalAlignment.Stretch };
            System.Windows.Automation.AutomationProperties.SetName(b, title);
            b.MouseEnter += (_, _) => face.SetResourceReference(Border.BackgroundProperty, "HoverBrush");
            b.MouseLeave += (_, _) => { if (!selected) face.Background = Brushes.Transparent; };
            b.Click += (_, _) => ShowPage(id);
            _nav.Children.Add(b);
        }
    }

    // ── Building blocks ──────────────────────────────────────

    private void Heading(string text, string? subtitle = null)
    {
        var t = new TextBlock { Text = text, FontSize = 28, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, subtitle is null ? 22 : 6) };
        t.SetResourceReference(TextBlock.FontFamilyProperty, "DisplayFont");
        _page.Children.Add(t);
        if (subtitle is not null)
        {
            var s = Ui.Text(subtitle, size: 13, wrap: true);
            s.Margin = new Thickness(0, 0, 0, 22);
            _page.Children.Add(s);
        }
    }

    private void Group(string text) =>
        _page.Children.Add(new TextBlock { Text = text, FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 18, 0, 10) });

    /// <summary>A Windows 11 style settings card: title, description, control on the right.</summary>
    private Border Card(string title, string? description, UIElement? right, UIElement? below = null)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 24, 0) };
        texts.Children.Add(new TextBlock { Text = title, FontSize = 14, TextWrapping = TextWrapping.Wrap });
        if (description is not null)
        {
            var d = Ui.Text(description, size: 12.5, wrap: true);
            d.Margin = new Thickness(0, 3, 0, 0);
            texts.Children.Add(d);
        }
        grid.Children.Add(texts);
        if (right is not null)
        {
            Grid.SetColumn(right, 1);
            if (right is FrameworkElement fe) fe.VerticalAlignment = VerticalAlignment.Center;
            grid.Children.Add(right);
        }
        var stack = new StackPanel();
        stack.Children.Add(grid);
        if (below is not null) stack.Children.Add(below);
        var card = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(20, 16, 20, 16), Margin = new Thickness(0, 0, 0, 6), Child = stack };
        card.SetResourceReference(Border.BackgroundProperty, "HoverBrush");
        _page.Children.Add(card);
        return card;
    }

    private static CheckBox Toggle(bool value, Action<bool> changed)
    {
        var t = new CheckBox { Style = Ui.Style("ToggleSwitch"), IsChecked = value };
        // Checked/Unchecked, not Click: keyboard, mouse and accessibility tools all toggle it.
        t.Checked += (_, _) => changed(true);
        t.Unchecked += (_, _) => changed(false);
        return t;
    }

    private void Notify(ChangeKind kind) => _s.Session.Notify(kind);

    /// <summary>A button that asks "¿Seguro?" on the first click and acts on the second.</summary>
    private static Button Confirm(string text, string confirmText, Action act)
    {
        var armed = false;
        var b = Ui.Pill(text, () => { });
        b.Click += (_, _) =>
        {
            if (armed) { act(); return; }
            armed = true;
            b.Content = confirmText;
            b.Style = Ui.Style("AccentPillButton");
        };
        b.MouseLeave += (_, _) => { if (!armed) return; armed = false; b.Content = text; b.Style = Ui.Style("PillButton"); };
        return b;
    }

    public static Button Swatch(string hex, bool selected, double size, Action pick)
    {
        var color = Argb.TryParse(hex, out var a) ? Color.FromArgb(a.A, a.R, a.G, a.B) : Colors.Gray;
        var dot = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Background = new SolidColorBrush(color) };
        var ring = new Border { CornerRadius = new CornerRadius(size / 2 + 4), Padding = new Thickness(2), BorderThickness = new Thickness(2), Child = dot, Margin = new Thickness(0, 0, 4, 0) };
        if (selected) ring.SetResourceReference(Border.BorderBrushProperty, "TextBrush");
        else ring.BorderBrush = Brushes.Transparent;
        var b = new Button { Content = ring, Template = GallerySheet.BareButton(), Cursor = Cursors.Hand, ToolTip = hex };
        b.Click += (_, _) => pick();
        return b;
    }

    // ── Shared by the pages ──────────────────────────────────

    private static FrameworkElement Spaced(FrameworkElement e)
    {
        e.Margin = new Thickness(0, 0, 8, 6);
        return e;
    }

    private void Slide(string title, string? description, double min, double max, double step, double value, Func<double, string> format, Action<double> set, ChangeKind kind = ChangeKind.Appearance)
    {
        var shown = new TextBlock { Text = format(value), FontSize = 13, Width = 56, TextAlignment = TextAlignment.Right };
        var slider = new Slider
        {
            Style = Ui.Style("AccentSlider"), Minimum = min, Maximum = max, Value = value, Width = 220,
            TickFrequency = step, IsSnapToTickEnabled = true, SmallChange = step, LargeChange = step * 4,
        };
        slider.ValueChanged += (_, e) =>
        {
            shown.Text = format(e.NewValue);
            set(Math.Round(e.NewValue, 3));
            Notify(kind);
        };
        var right = new StackPanel { Orientation = Orientation.Horizontal };
        right.Children.Add(slider);
        right.Children.Add(shown);
        Card(title, description, right);
    }

    private static T WithMargin<T>(T e, double l, double t, double r, double b) where T : FrameworkElement
    {
        e.Margin = new Thickness(l, t, r, b);
        return e;
    }

    private static void Open(string path)
    {
        try
        {
            if (Directory.Exists(path) || File.Exists(path))
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex) { Log.Warn($"No se pudo abrir '{path}'", ex); }
    }
}
