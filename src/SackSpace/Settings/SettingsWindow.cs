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
/// The settings window: a normal Windows 11 window (Mica, dark or light like the theme)
/// with a page list on the left. Every change applies and saves at once; there is no
/// "Save" button.
/// </summary>
public sealed class SettingsWindow : Window
{
    private static readonly (string Id, string Glyph, string Title)[] Pages =
    [
        ("general", Glyphs.Settings, Loc.T("General")),
        ("apariencia", Glyphs.Color, Loc.T("Apariencia")),
        ("espacios", Glyphs.Grid, Loc.T("Espacios")),
        ("dock", Glyphs.Apps, Loc.T("Dock")),
        ("atajos", Glyphs.Keyboard, Loc.T("Atajos de teclado")),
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
        Title = Loc.T("Ajustes de SackSpace");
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
        brand.Children.Add(new TextBlock { Text = "SackSpace", FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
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
            case "atajos": Hotkeys(); break;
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

    // ── Pages ────────────────────────────────────────────────

    private void DockPage()
    {
        var d = Config.Dock;
        void Changed() => Notify(ChangeKind.Dock);
        Heading(Loc.T("Dock"), Loc.T("Una barra con tus apps fijadas, las ventanas abiertas y widgets pequeños. Arrastra un icono para moverlo o sácalo de la barra para quitarlo."));
        Card(Loc.T("Mostrar el Dock"), Loc.T("Ctrl+Alt+Shift+D lleva el teclado al Dock: flechas para moverte, Intro para abrir, Esc para salir."),
            Toggle(d.Enabled, v => { d.Enabled = v; Changed(); Refresh(); }));
        if (!d.Enabled) return;

        Group(Loc.T("Posición"));
        Card(Loc.T("Borde"), null, Chips(DockSettings.Edges.Select(e => (e, e switch
        {
            "left" => Loc.T("Izquierda"), "right" => Loc.T("Derecha"), "top" => Loc.T("Arriba"), _ => Loc.T("Abajo"),
        })), d.Edge, v => d.Edge = v));
        var monitors = Interop.Monitors.All();
        var list = d.MonitorList.ToList();
        var mode = d.Monitors is "primary" or "all" ? d.Monitors : "list";
        UIElement? screens = null;
        if (mode == "list")
        {
            var wrap = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            foreach (var (m, i) in monitors.Select((m, i) => (m, i)))
            {
                var on = list.Contains(m.Key);
                wrap.Children.Add(Spaced(Ui.Pill(Loc.T(m.Label(i)), () =>
                {
                    if (on) list.Remove(m.Key); else list.Add(m.Key);
                    d.Monitors = list.Count == 0 ? "primary" : string.Join(';', list);
                    Changed();
                    Refresh();
                }, accent: on)));
            }
            screens = wrap;
        }
        var modes = Chips([("primary", Loc.T("La principal")), ("all", Loc.T("Todas")), ("list", Loc.T("Elegir"))], mode, v =>
            d.Monitors = v == "list" ? string.Join(';', monitors.Where(m => m.IsPrimary).Select(m => m.Key)) : v);
        Card(Loc.T("Pantallas"), monitors.Count > 1 ? null : Loc.T("Solo hay una pantalla conectada."), modes, screens);

        Group(Loc.T("Aspecto"));
        Slide(Loc.T("Tamaño de los iconos"), null, 32, 72, 4, d.IconSize, v => $"{v:0} px", v => d.IconSize = v, ChangeKind.Dock);
        Slide(Loc.T("Separación"), null, 0, 24, 2, d.Spacing, v => $"{v:0} px", v => d.Spacing = v, ChangeKind.Dock);
        Card(Loc.T("Al pasar el puntero"), Anim.Enabled ? null : Loc.T("Con las animaciones apagadas no se nota ningún efecto."),
            Chips([("grow", Loc.T("Crece el icono")), ("magnify", Loc.T("Lupa")), ("none", Loc.T("Nada"))], d.HoverEffect, v => d.HoverEffect = v));
        if (d.HoverEffect == "magnify")
            Slide(Loc.T("Aumento de la lupa"), null, 1.0, 1.8, 0.05, d.Magnification, v => v.ToString("0.00", Ui.Culture) + "×", v => d.Magnification = v, ChangeKind.Dock);

        Group(Loc.T("Comportamiento"));
        Card(Loc.T("Ocultar automáticamente"), Loc.T("Se esconde al apartar el puntero y vuelve al llevarlo al borde."),
            Toggle(d.AutoHide, v => { d.AutoHide = v; Changed(); Refresh(); }));
        if (!d.AutoHide)
        {
            Card(Loc.T("Esconderse si una ventana lo tapa"), null, Toggle(d.IntelliHide, v => { d.IntelliHide = v; Changed(); }));
            Card(Loc.T("Reservar su espacio"), Loc.T("Las ventanas maximizadas se quedan fuera del Dock, como con la barra de tareas."),
                Toggle(d.ReserveSpace, v => { d.ReserveSpace = v; Changed(); }));
        }
        Card(Loc.T("Ocultar la barra de tareas de Windows"), Loc.T("La pone en ocultar automáticamente y la deja como estaba al salir de SackSpace o al apagar el Dock."),
            Toggle(d.HideTaskbar, v => { d.HideTaskbar = v; Changed(); }));

        Group(Loc.T("Ventanas abiertas"));
        Card(Loc.T("Mostrar las apps abiertas que no están fijadas"), null, Toggle(d.ShowRunning, v => { d.ShowRunning = v; Changed(); }));
        Card(Loc.T("Solo las ventanas de cada pantalla"), Loc.T("Con varias pantallas, cada Dock muestra lo que hay en la suya."),
            Toggle(d.RunningOnThisMonitor, v => { d.RunningOnThisMonitor = v; Changed(); }));
        Card(Loc.T("Solo las del escritorio virtual actual"), null, Toggle(d.RunningOnThisDesktop, v => { d.RunningOnThisDesktop = v; Changed(); }));

        Group(Loc.T("Elementos"));
        var add = new WrapPanel();
        add.Children.Add(Spaced(Ui.Pill(Loc.T("App…"), () =>
        {
            var pick = new Microsoft.Win32.OpenFileDialog { Filter = Loc.T("Programas y accesos directos") + "|*.exe;*.lnk;*.url;*.bat;*.cmd" };
            if (pick.ShowDialog(this) != true) return;
            d.Items.Add(new DockEntry { Kind = DockKind.App, Name = ShellNames.DisplayName(pick.FileName), Target = pick.FileName });
            Changed();
            Refresh();
        }, glyph: Glyphs.Add)));
        foreach (var w in Widgets.WidgetRegistry.ForDock)
            add.Children.Add(Spaced(Ui.Pill(w.Name, () =>
            {
                d.Items.Add(new DockEntry { Kind = DockKind.Widget, Widget = w.Id, Zone = "right" });
                d.Normalize();
                Changed();
                Refresh();
            }, glyph: w.Glyph)));
        add.Children.Add(Spaced(Ui.Pill(Loc.T("Separador"), () => { d.Items.Add(new DockEntry { Kind = DockKind.Separator }); d.Normalize(); Changed(); Refresh(); })));
        if (d.Items.All(i => i.Kind != DockKind.Search))
            add.Children.Add(Spaced(Ui.Pill(Loc.T("Buscar"), () => { d.Items.Add(new DockEntry { Kind = DockKind.Search }); d.Normalize(); Changed(); Refresh(); }, glyph: Glyphs.Search)));
        Card(Loc.T("Añadir"), Loc.T("Los widgets abren su vista completa con un clic. Las apps también se fijan con clic derecho sobre una ventana abierta del Dock."), null, add);

        foreach (var item in d.Items.ToList())
        {
            (string title, string? sub) = item.Kind switch
            {
                DockKind.Widget => (Widgets.WidgetRegistry.Find(item.Widget ?? "")?.Descriptor.Name ?? item.Widget ?? "", item.Zone == "left" ? Loc.T("Widget a la izquierda") : Loc.T("Widget a la derecha")),
                DockKind.Separator => (Loc.T("Separador"), null),
                DockKind.Search => (Loc.T("Buscar"), null),
                _ => (Loc.T(item.Name), item.Aumid ?? item.Target),
            };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            if (item.Kind == DockKind.Widget)
                buttons.Children.Add(Ui.IconButton(item.Zone == "left" ? Glyphs.ChevronRight : Glyphs.ChevronLeft,
                    item.Zone == "left" ? "Pasar a la derecha" : "Pasar a la izquierda",
                    () => { item.Zone = item.Zone == "left" ? "right" : "left"; Changed(); Refresh(); }, 32));
            buttons.Children.Add(Ui.IconButton(Glyphs.Delete, "Quitar del Dock", () => { d.Items.Remove(item); Changed(); Refresh(); }, 32));
            Card(title, sub, buttons);
        }

        Group(Loc.T("Lo que el Dock no puede hacer"));
        Card(Loc.T("Windows no lo deja a otras apps"), Loc.T("Los números sobre los iconos (correos sin leer), los iconos de la bandeja junto al reloj y las listas de salto (archivos recientes con clic derecho) solo los tiene la barra de tareas: Windows no da una forma pública de leerlos."), null);
    }

    /// <summary>One pill per choice; the current one in accent. Picking one saves and redraws the page.</summary>
    private WrapPanel Chips(IEnumerable<(string Value, string Label)> choices, string current, Action<string> pick)
    {
        var row = new WrapPanel();
        foreach (var (value, label) in choices)
            row.Children.Add(Spaced(Ui.Pill(label, () => { pick(value); Notify(ChangeKind.Dock); Refresh(); }, accent: value == current)));
        return row;
    }

    private static FrameworkElement Spaced(FrameworkElement e)
    {
        e.Margin = new Thickness(0, 0, 8, 6);
        return e;
    }

    private void General()
    {
        var g = Config.General;
        Heading(Loc.T("General"));
        var languages = new WrapPanel();
        foreach (var (code, name) in new[] { ("auto", Loc.T("El de Windows")) }.Concat(Loc.Languages))
        {
            var chip = Ui.Pill(name, () =>
            {
                if (g.Language == code) return;
                g.Language = code;
                Notify(ChangeKind.General);
                Refresh();
            }, accent: g.Language == code);
            chip.Margin = new Thickness(0, 0, 8, 8);
            languages.Children.Add(chip);
        }
        var applied = Loc.Resolve(g.Language, System.Globalization.CultureInfo.CurrentUICulture) == Loc.Language;
        Card(Loc.T("Idioma"), applied ? Loc.T("Language · Idioma") : Loc.T("Se aplica al reiniciar SackSpace."),
            applied ? null : Ui.Pill(Loc.T("Reiniciar"), () => ((App)Application.Current).Restart(), accent: true), languages);
        var autostart = Toggle(g.StartWithWindows, v => { g.StartWithWindows = v; Notify(ChangeKind.General); });
        autostart.IsEnabled = Autostart.Available;
        Card(Loc.T("Iniciar con Windows"),
            Autostart.Available ? Loc.T("SackSpace se abre solo al entrar en tu sesión.") : Loc.T("No disponible en una compilación de desarrollo (dotnet run)."),
            autostart);
        Card(Loc.T("Usar todas las pantallas"), Loc.T("Cada monitor tiene sus propios paneles. Apagado, solo la pantalla principal."),
            Toggle(g.UseAllMonitors, v => { g.UseAllMonitors = v; Notify(ChangeKind.General); }));
        Card(Loc.T("Barra de espacios"), Loc.T("Las pestañas arriba de la pantalla principal para cambiar de espacio."),
            Toggle(g.ShowWorkspaceBar, v => { g.ShowWorkspaceBar = v; Notify(ChangeKind.General); }));
        Card(Loc.T("Iconos del escritorio por espacio"), Loc.T("Cada espacio muestra solo los iconos que elijas: clic derecho sobre un icono, o el lápiz de la barra › Iconos. SackSpace oculta los de Windows mientras está abierto; al salir vuelven. No se mueve ni cambia ningún archivo."),
            Toggle(g.DesktopIcons, v => { g.DesktopIcons = v; Notify(ChangeKind.General); }));
        Card(Loc.T("Animaciones"), Loc.T("Movimientos suaves al cambiar de espacio y al mover paneles. Se apagan solas si Windows tiene los efectos desactivados."),
            Toggle(g.Animations, v => { g.Animations = v; Notify(ChangeKind.General); }));
        Card(Loc.T("Pausar con pantalla completa"), Loc.T("Relojes y medidores descansan mientras juegas o ves un vídeo a pantalla completa, y con la sesión bloqueada."),
            Toggle(g.PauseInFullscreen, v => { g.PauseInFullscreen = v; Notify(ChangeKind.General); }));
        Card(Loc.T("Descansar detrás de ventanas maximizadas"), Loc.T("Una pantalla tapada por una ventana maximizada o a pantalla completa deja de dibujar sus paneles hasta que se despeje. Ahorra procesador; no cambia nada de lo que ves."),
            Toggle(g.RestBehindWindows, v => { g.RestBehindWindows = v; Notify(ChangeKind.General); }));
        Card(Loc.T("Buscar actualizaciones"), Loc.T("Una vez al día pregunta a GitHub si hay una versión nueva y te avisa; nada se instala sin que lo pidas. Es lo único que sale a internet aparte de los widgets de Clima y Uso de IA."),
            Toggle(g.CheckUpdates, v => { g.CheckUpdates = v; Notify(ChangeKind.General); }));
        Card(Loc.T("Buscar en tus archivos"), Loc.T("El buscador ({0}) encuentra también tus archivos por su nombre exacto o parecido. SackSpace guarda la lista de nombres en su carpeta de datos y la rehace cada 12 h; no lee el contenido de los archivos ni sale de tu PC. Deja fuera Windows, los programas, los juegos instalados, las cachés y las carpetas que empiezan por punto.", Shortcut(HotkeyActions.Search)),
            Toggle(g.FileSearch, v => { g.FileSearch = v; Notify(ChangeKind.General); }));
        Card(Loc.T("Bloquear el diseño"), Loc.T("Mantener pulsado un panel ya no lo pone en modo edición, para no moverlo sin querer. El lápiz de la barra y el atajo siguen funcionando."),
            Toggle(g.LockLayout, v => { g.LockLayout = v; Notify(ChangeKind.General); }));

        Group(Loc.T("Cómo se usa"));
        Card(Loc.T("Mover y cambiar el tamaño"), Loc.T("Mantén pulsado un panel, o usa el lápiz de la barra. Arrastra el panel para moverlo y la esquina para cambiar su tamaño; se alinean solos."), null);
        Card(Loc.T("Ver los paneles sobre las ventanas"), Loc.T("{0} o un clic en el icono de SackSpace junto al reloj. Esc o un clic fuera los vuelve a bajar.", Shortcut(HotkeyActions.Peek)), null);
        Card(Loc.T("Cambiar de espacio"), Loc.T("Las pestañas, la rueda del ratón sobre ellas o {0} / {1}.", Shortcut(HotkeyActions.Previous), Shortcut(HotkeyActions.Next)), null);
    }

    private string Shortcut(string action)
    {
        var s = Config.Hotkeys.GetValueOrDefault(action);
        return string.IsNullOrEmpty(s) ? Loc.T("su atajo") : s;
    }

    private void Appearance()
    {
        var a = Config.Appearance;
        var t = _s.Theme.Current;
        Heading(Loc.T("Apariencia"));

        Group(Loc.T("Tema"));
        var themes = new WrapPanel();
        foreach (var theme in _s.Theme.Catalog.Themes) themes.Children.Add(ThemeCard(theme, theme.Id == t.Base.Id));
        _page.Children.Add(themes);
        var themeTools = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        themeTools.Children.Add(Ui.Pill(Loc.T("Abrir la carpeta de temas"), () => Open(_s.Theme.ThemesFolder), glyph: Glyphs.Folder));
        var reload = Ui.Pill(Loc.T("Recargar"), () => { _s.Theme.ReloadCatalog(); _s.ApplyTheme(false); Refresh(); }, glyph: Glyphs.Undo);
        reload.Margin = new Thickness(8, 0, 0, 0);
        themeTools.Children.Add(reload);
        _page.Children.Add(themeTools);
        var hint = Ui.Text(Loc.T("Para añadir un tema, copia su archivo .json en esa carpeta y pulsa Recargar."), size: 12, wrap: true);
        hint.Margin = new Thickness(2, 8, 0, 0);
        _page.Children.Add(hint);
        foreach (var error in _s.Theme.Catalog.Errors)
        {
            var e = Ui.Text(Loc.T("No se cargó: ") + error, size: 12, wrap: true);
            e.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x7A, 0x7A));
            _page.Children.Add(e);
        }

        Group(Loc.T("Color de acento"));
        var modes = new WrapPanel();
        foreach (var (mode, label) in new[] { (AccentMode.Workspace, Loc.T("El de cada espacio")), (AccentMode.Wallpaper, Loc.T("Del fondo de pantalla")), (AccentMode.Theme, Loc.T("El del tema")), (AccentMode.Custom, Loc.T("Personalizado")) })
        {
            var chip = Ui.Pill(label, () => { a.AccentMode = mode; Notify(ChangeKind.Appearance); Refresh(); }, accent: a.AccentMode == mode);
            chip.Margin = new Thickness(0, 0, 8, 8);
            modes.Children.Add(chip);
        }
        _page.Children.Add(modes);
        if (a.AccentMode == AccentMode.Custom)
        {
            var row = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            foreach (var hex in Swatches)
                row.Children.Add(Swatch(hex, hex.Equals(a.CustomAccent, StringComparison.OrdinalIgnoreCase), 26, () => { a.CustomAccent = hex; Notify(ChangeKind.Appearance); Refresh(); }));
            var box = new TextBox { Style = Ui.Style("FieldTextBox"), Text = a.CustomAccent, Width = 120, Margin = new Thickness(12, 0, 0, 0), MaxLength = 9, VerticalAlignment = VerticalAlignment.Center };
            box.TextChanged += (_, _) =>
            {
                if (!Argb.TryParse(box.Text, out var parsed)) return;
                a.CustomAccent = parsed.WithAlpha(1).ToHex();
                Notify(ChangeKind.Appearance);
            };
            row.Children.Add(box);
            _page.Children.Add(row);
        }

        Group(Loc.T("Cristal"));
        Card(Loc.T("Cristal transparente"), Loc.T("Deja ver el escritorio en vivo, sin difuminar, también los fondos animados de Wallpaper Engine o Lively. Si cuesta leer, sube la opacidad."),
            Toggle(a.ClearGlass, v => { a.ClearGlass = v; Notify(ChangeKind.Appearance); }));
        Slide(Loc.T("Opacidad del cristal"), Loc.T("Más alto, más fácil de leer sobre fondos con mucho detalle."), 0.1, 0.95, 0.05, t.GlassOpacity,
            v => $"{v * 100:0} %", v => a.GlassOpacity = v);
        // One per screen: each may have a busier or calmer wallpaper.
        var monitors = _s.Hosts.Monitors;
        for (var i = 0; i < monitors.Count; i++)
        {
            var key = monitors[i].Key;
            Slide(monitors.Count == 1 ? Loc.T("Desenfoque") : "Desenfoque · " + monitors[i].Label(i),
                Loc.T("En 0 el fondo se ve nítido; más alto, más difuminado detrás de los paneles."), 0, 80, 2,
                a.BlurByMonitor?.GetValueOrDefault(key, t.BlurRadius) ?? t.BlurRadius,
                v => $"{v:0} px", v => (a.BlurByMonitor ??= new())[key] = v);
        }
        Slide(Loc.T("Esquinas"), Loc.T("Radio de los bordes redondeados."), 0, 32, 1, t.CornerRadius,
            v => $"{v:0} px", v => a.CornerRadius = v);
        var reset = Ui.Pill(Loc.T("Volver a los valores del tema"), () =>
        {
            a.GlassOpacity = a.BlurRadius = a.CornerRadius = null;
            a.BlurByMonitor = null;
            Notify(ChangeKind.Appearance);
            Refresh();
        }, glyph: Glyphs.Undo);
        reset.HorizontalAlignment = HorizontalAlignment.Left;
        reset.Margin = new Thickness(0, 6, 0, 0);
        _page.Children.Add(reset);

        Group(Loc.T("Fondo detrás del cristal"));
        var custom = a.CustomWallpaper;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(Ui.Pill(custom is null ? Loc.T("Usar una imagen…") : Loc.T("Cambiar…"), () =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Title = Loc.T("Imagen para el cristal"), Filter = Loc.T("Imágenes|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.webp;*.tif;*.tiff") };
            if (dialog.ShowDialog(this) != true) return;
            a.CustomWallpaper = dialog.FileName;
            Notify(ChangeKind.Appearance);
            Refresh();
        }, glyph: Glyphs.Folder));
        if (custom is not null)
        {
            var auto = Ui.Pill(Loc.T("Automático"), () => { a.CustomWallpaper = null; Notify(ChangeKind.Appearance); Refresh(); }, glyph: Glyphs.Undo);
            auto.Margin = new Thickness(8, 0, 0, 0);
            buttons.Children.Add(auto);
        }
        var screens = _s.Hosts.Views.Select((v, i) => $"{(v.Monitor.IsPrimary ? Loc.T("Pantalla principal") : $"Pantalla {i + 1}")}: {_s.Wallpaper.Get(v.Monitor).Source}");
        Card(custom is null ? Loc.T("Automático") : Loc.T("Imagen propia"),
            custom is null
                ? Loc.T("Se difumina lo que muestra cada pantalla. Con Wallpaper Engine o Lively se usa la vista previa de su fondo.\n") + string.Join("\n", screens)
                : Path.GetFileName(custom) + Loc.T(" en todas las pantallas."),
            buttons);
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

    private Button ThemeCard(ThemeDefinition theme, bool selected)
    {
        Color C(string hex) => Argb.TryParse(hex, out var a) ? Color.FromArgb(a.A, a.R, a.G, a.B) : Colors.Gray;
        var accent = C(theme.Accent);
        var tint = C(theme.GlassTint);
        var fg = C(theme.Foreground);

        var glass = new Border
        {
            CornerRadius = new CornerRadius(Math.Min(14, theme.CornerRadius / 1.6)),
            Background = new SolidColorBrush(Color.FromArgb((byte)(Math.Clamp(theme.GlassOpacity + 0.15, 0, 1) * 255), tint.R, tint.G, tint.B)),
            BorderBrush = new SolidColorBrush(C(theme.Border)),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(18, 16, 18, 16),
            Padding = new Thickness(12, 10, 12, 10),
        };
        var lines = new StackPanel();
        lines.Children.Add(new Border { Height = 6, Width = 54, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(fg), HorizontalAlignment = HorizontalAlignment.Left });
        lines.Children.Add(new Border { Height = 5, Width = 80, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromArgb(110, fg.R, fg.G, fg.B)), Margin = new Thickness(0, 7, 0, 9), HorizontalAlignment = HorizontalAlignment.Left });
        lines.Children.Add(new Border { Height = 14, Width = 14, CornerRadius = new CornerRadius(7), Background = new SolidColorBrush(accent), HorizontalAlignment = HorizontalAlignment.Left });
        glass.Child = lines;

        var preview = new Border
        {
            Width = 176, Height = 112,
            CornerRadius = new CornerRadius(12),
            Background = new LinearGradientBrush(Color.FromRgb((byte)(accent.R * 0.55), (byte)(accent.G * 0.55), (byte)(accent.B * 0.55)),
                theme.IsDark ? Color.FromRgb(18, 20, 28) : Color.FromRgb(226, 230, 240), 35),
            BorderThickness = new Thickness(2),
            Child = glass,
        };
        if (selected) preview.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
        else preview.BorderBrush = Brushes.Transparent;

        var stack = new StackPanel { Margin = new Thickness(0, 0, 12, 12) };
        stack.Children.Add(preview);
        stack.Children.Add(new TextBlock { Text = Loc.T(theme.Name), FontSize = 13, Margin = new Thickness(4, 8, 0, 0), FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal });
        var b = new Button { Content = stack, Template = GallerySheet.BareButton(), Cursor = Cursors.Hand };
        b.Click += (_, _) =>
        {
            Config.Appearance.ThemeId = theme.Id;
            Notify(ChangeKind.Appearance);
            Refresh();
        };
        return b;
    }

    private void Workspaces()
    {
        Heading(Loc.T("Espacios"), Loc.T("Cada espacio guarda sus propios paneles, accesos y notas. Cambia con las pestañas de arriba, la rueda del ratón sobre ellas o los atajos."));
        if (_workspaceMonitor is null || !Config.Displays.ContainsKey(_workspaceMonitor)) _workspaceMonitor = _s.Hosts.PrimaryView?.Monitor.Key;
        if (_workspaceMonitor is null) return;
        var modes = new WrapPanel();
        foreach (var (text, own) in new[] { ("Lista compartida", false), ("Lista propia por pantalla", true) })
        {
            var mode = Ui.Pill(Loc.T(text), () =>
            {
                if (Config.General.IndependentWorkspaces == own) return;
                Config.General.IndependentWorkspaces = own;
                Notify(ChangeKind.Layout | ChangeKind.WorkspaceList | ChangeKind.Appearance);
                Refresh();
            }, accent: Config.General.IndependentWorkspaces == own);
            mode.Margin = new Thickness(0, 0, 8, 0);
            modes.Children.Add(mode);
        }
        Card(Loc.T("Lista de espacios"), Loc.T("Cada pantalla recuerda su selección. Cada modalidad conserva su distribución. SackMix sigue la pantalla principal."), null, modes);
        var screens = new WrapPanel { Margin = new Thickness(0, 12, 0, 12) };
        foreach (var (key, display) in Config.Displays)
        {
            var label = display.Name.Length > 0 ? display.Name : Loc.T("Pantalla guardada");
            if (_s.Hosts.Monitors.All(m => m.Key != key)) label += Loc.T(" (desconectada)");
            var screen = Ui.Pill(label, () => { _workspaceMonitor = key; Refresh(); }, accent: key == _workspaceMonitor);
            screen.Margin = new Thickness(0, 0, 8, 6);
            screens.Children.Add(screen);
        }
        _page.Children.Add(screens);
        var list = ScreenWorkspaces.ForMonitor(Config, _workspaceMonitor);
        for (var i = 0; i < list.Count; i++)
        {
            var ws = list[i];
            var index = i;

            var iconFace = new Grid { Width = 40, Height = 40 };
            iconFace.Children.Add(new Border { CornerRadius = new CornerRadius(20), Background = new SolidColorBrush(Argb.TryParse(ws.Accent, out var ac) ? Color.FromRgb(ac.R, ac.G, ac.B) : Colors.Gray) });
            iconFace.Children.Add(new TextBlock { Text = ws.Icon, Style = Ui.Style("Icon"), FontSize = 16, Foreground = ac.Luminance > 0.45 ? new SolidColorBrush(Color.FromRgb(16, 19, 26)) : Brushes.White });
            var iconButton = new Button { Content = iconFace, Template = GallerySheet.BareButton(), Cursor = Cursors.Hand, ToolTip = Loc.T("Cambiar el icono"), Margin = new Thickness(0, 0, 16, 0) };
            iconButton.Click += (_, _) =>
            {
                var menu = new ContextMenu { PlacementTarget = iconButton };
                var glyphs = new WrapPanel { Width = 6 * 40 };
                foreach (var g in Glyphs.WorkspaceChoices)
                {
                    var pick = Ui.IconButton(g, "", () => { ws.Icon = g; menu.IsOpen = false; Notify(ChangeKind.WorkspaceList); Refresh(); }, 36);
                    pick.ToolTip = null;
                    pick.FontSize = 16;
                    pick.Margin = new Thickness(2);
                    glyphs.Children.Add(pick);
                }
                menu.Items.Add(glyphs);
                menu.IsOpen = true;
            };

            var name = new TextBox { Style = Ui.Style("FieldTextBox"), Text = ws.Name, Width = 220, MaxLength = 24 };
            name.TextChanged += (_, _) =>
            {
                if (string.IsNullOrWhiteSpace(name.Text)) return;
                ws.Name = name.Text.Trim();
                Notify(ChangeKind.WorkspaceList);
            };
            var colors = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            foreach (var hex in Swatches)
                colors.Children.Add(Swatch(hex, hex.Equals(ws.Accent, StringComparison.OrdinalIgnoreCase), 18, () =>
                {
                    ws.Accent = hex;
                    Notify(ChangeKind.WorkspaceList | ChangeKind.Appearance);
                    Refresh();
                }));
            var middle = new StackPanel { HorizontalAlignment = HorizontalAlignment.Left };
            middle.Children.Add(name);
            middle.Children.Add(colors);
            middle.Children.Add(Automatic(ws));

            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
            if (ws.Id == ScreenWorkspaces.Active(Config, _workspaceMonitor)?.Id) actions.Children.Add(new TextBlock { Text = Loc.T("Seleccionado"), FontSize = 12, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center, Foreground = Ui.Brush("AccentBrush") });
            else actions.Children.Add(WithMargin(Ui.Pill(Loc.T("Mostrar"), () => { _s.Hosts.SwitchTo(ws.Id, _workspaceMonitor); Refresh(); }), 0, 0, 8, 0));
            var up = Ui.IconButton(Glyphs.ChevronUp, Loc.T("Subir"), () => { Swap(index, index - 1); }, 32);
            up.IsEnabled = index > 0;
            var down = Ui.IconButton(Glyphs.ChevronDown, Loc.T("Bajar"), () => { Swap(index, index + 1); }, 32);
            down.IsEnabled = index < list.Count - 1;
            actions.Children.Add(up);
            actions.Children.Add(down);
            var delete = Confirm(Loc.T("Borrar"), Loc.T("¿Borrar con sus paneles?"), () =>
            {
                list.Remove(ws);
                ScreenWorkspaces.Select(Config, _workspaceMonitor, ScreenWorkspaces.Active(Config, _workspaceMonitor)!.Id);
                Notify(ChangeKind.WorkspaceList | ChangeKind.Workspace | ChangeKind.Appearance);
                Refresh();
            });
            delete.IsEnabled = list.Count > 1;
            delete.Margin = new Thickness(8, 0, 0, 0);
            actions.Children.Add(delete);

            var row = new DockPanel();
            DockPanel.SetDock(iconButton, Dock.Left);
            DockPanel.SetDock(actions, Dock.Right);
            row.Children.Add(iconButton);
            row.Children.Add(actions);
            row.Children.Add(middle);
            var card = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(18, 14, 18, 14), Margin = new Thickness(0, 0, 0, 6), Child = row };
            card.SetResourceReference(Border.BackgroundProperty, "HoverBrush");
            _page.Children.Add(card);
        }

        var add = Ui.Pill(Loc.T("Añadir un espacio"), () =>
        {
            var used = list.Select(w => w.Accent).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var ws = new Workspace
            {
                Name = $"Espacio {list.Count + 1}",
                Icon = Glyphs.Star,
                Accent = Swatches.FirstOrDefault(s => !used.Contains(s)) ?? Swatches[0],
            };
            var area = _s.Hosts.Views.FirstOrDefault(v => v.Monitor.Key == _workspaceMonitor)?.LayoutBounds ?? new Core.Rect(0, 0, 1280, 720);
            var clock = Core.Widgets.BuiltInWidgets.Find(Core.Widgets.BuiltInWidgets.Clock)!;
            ws.Panels.Add(new PanelState
            {
                Widget = clock.Id,
                Monitor = _workspaceMonitor,
                Bounds = Core.LayoutMath.FindFreeSpot(clock.DefaultWidth, clock.DefaultHeight, [], area),
            });
            list.Add(ws);
            Notify(ChangeKind.WorkspaceList);
            Refresh();
        }, accent: true, glyph: Glyphs.Add);
        add.HorizontalAlignment = HorizontalAlignment.Left;
        add.Margin = new Thickness(0, 10, 0, 0);
        _page.Children.Add(add);
    }

    private static readonly (DayOfWeek Day, string Letter)[] Week =
        [(DayOfWeek.Monday, "L"), (DayOfWeek.Tuesday, "M"), (DayOfWeek.Wednesday, "X"), (DayOfWeek.Thursday, "J"),
         (DayOfWeek.Friday, "V"), (DayOfWeek.Saturday, "S"), (DayOfWeek.Sunday, "D")];

    /// <summary>"Automático": hours and days, and programs, that bring this workspace up by itself.</summary>
    private FrameworkElement Automatic(Workspace ws)
    {
        var box = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        box.Children.Add(Ui.Text(Loc.T("Se abre solo: en este horario (días marcados, o todos) o al usar estos programas. Una carpeta cuenta todo lo que se abra dentro de ella. Un programa puede estar en varios espacios: si ya estás en uno de ellos, no cambia."), size: 12, wrap: true));

        var hours = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        var from = Ui.TimeBox(ws.ScheduleFrom);
        var to = Ui.TimeBox(ws.ScheduleTo);
        from.ToolTip = to.ToolTip = Loc.T("La misma hora en los dos = sin horario");
        var status = Ui.Text("", size: 12);
        status.VerticalAlignment = VerticalAlignment.Center;
        status.Margin = new Thickness(10, 0, 0, 0);
        void SaveHours()
        {
            if (!AutoSwitch.TryParseTime(AutoSwitch.NormalizeTime(from.Text), out var ta) || !AutoSwitch.TryParseTime(AutoSwitch.NormalizeTime(to.Text), out var tb))
            {
                status.Text = Loc.T("esa hora no existe"); // half typed: keep the last good hours
                return;
            }
            if (ta == tb) { ws.ScheduleFrom = ws.ScheduleTo = null; status.Text = Loc.T("sin horario"); }
            else
            {
                ws.ScheduleFrom = ta.ToString(@"hh\:mm");
                ws.ScheduleTo = tb.ToString(@"hh\:mm");
                status.Text = ta > tb ? Loc.T("pasa la medianoche") : "";
            }
            Notify(ChangeKind.WorkspaceList);
        }
        from.TextChanged += (_, _) => SaveHours();
        to.TextChanged += (_, _) => SaveHours();
        var fromLabel = WithMargin(Ui.Text(Loc.T("De"), size: 13), 0, 0, 8, 0);
        fromLabel.VerticalAlignment = VerticalAlignment.Center;
        hours.Children.Add(fromLabel);
        hours.Children.Add(from);
        var and = WithMargin(Ui.Text("a", size: 13), 8, 0, 8, 0);
        and.VerticalAlignment = VerticalAlignment.Center;
        hours.Children.Add(and);
        hours.Children.Add(to);

        var days = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        foreach (var (day, letter) in Week)
        {
            var on = ws.ScheduleDays?.Contains(day) == true;
            var chip = Ui.Pill(letter, () => { }, accent: on);
            chip.MinWidth = 0;
            chip.Padding = new Thickness(9, 4, 9, 4);
            chip.Margin = new Thickness(0, 0, 4, 0);
            chip.ToolTip = Ui.Capitalize(Ui.Culture.DateTimeFormat.GetDayName(day)) + Loc.T(" (sin ninguno marcado: todos los días)");
            chip.Click += (_, _) =>
            {
                var list = ws.ScheduleDays ?? [];
                if (!list.Remove(day)) list.Add(day);
                ws.ScheduleDays = list.Count == 0 ? null : list;
                chip.Style = Ui.Style(list.Contains(day) ? "AccentPillButton" : "PillButton");
                Notify(ChangeKind.WorkspaceList);
            };
            days.Children.Add(chip);
        }
        hours.Children.Add(status);
        box.Children.Add(hours);
        box.Children.Add(days);

        var apps = new TextBox
        {
            Style = Ui.Style("FieldTextBox"), Text = string.Join(", ", ws.Apps ?? []), Width = 440, MaxHeight = 120,
            TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Left,
        };
        apps.TextChanged += (_, _) =>
        {
            ws.Apps = AutoSwitch.ParseApps(apps.Text);
            Notify(ChangeKind.WorkspaceList);
        };
        box.Children.Add(Ui.WithPlaceholder(apps, Loc.T("Al usar estos programas o carpetas: steam, discord, D:\\Juegos…")));
        return box;
    }

    private static T WithMargin<T>(T e, double l, double t, double r, double b) where T : FrameworkElement
    {
        e.Margin = new Thickness(l, t, r, b);
        return e;
    }

    private void Swap(int a, int b)
    {
        var list = ScreenWorkspaces.ForMonitor(Config, _workspaceMonitor!);
        (list[a], list[b]) = (list[b], list[a]);
        Notify(ChangeKind.WorkspaceList);
        Refresh();
    }

    public void ShowWorkspaces(string monitor)
    {
        _workspaceMonitor = monitor;
        ShowPage("espacios");
    }

    private void Hotkeys()
    {
        Heading(Loc.T("Atajos de teclado"), Loc.T("Funcionan en todo Windows. Pulsa un atajo para cambiarlo: Supr lo quita y Esc cancela."));
        foreach (var action in HotkeyActions.Defaults.Keys)
        {
            var label = HotkeyActions.Label(action);
            if (action.StartsWith("workspace", StringComparison.Ordinal)
                && int.TryParse(action["workspace".Length..], out var n))
                label = Loc.T("Espacio {0} en la pantalla del puntero", n);
            var failed = _s.FailedHotkeys.Contains(action);
            var current = Config.Hotkeys.GetValueOrDefault(action) ?? "";
            var button = Ui.Pill(current.Length == 0 ? Loc.T("Sin atajo") : current, () => { });
            button.MinWidth = 150;
            button.Click += (_, _) => BeginCapture(action, button);
            var card = Card(label, failed ? Loc.T("Otra app ya usa este atajo; elige otro.") : null, button);
            if (failed && ((Grid)((StackPanel)card.Child).Children[0]).Children[0] is StackPanel texts && texts.Children.Count > 1)
                ((TextBlock)texts.Children[1]).Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x7A, 0x7A));
        }
        var reset = Ui.Pill(Loc.T("Restablecer los atajos"), () =>
        {
            Config.Hotkeys = new Dictionary<string, string>(HotkeyActions.Defaults);
            Notify(ChangeKind.Hotkeys);
            Refresh();
        }, glyph: Glyphs.Undo);
        reset.HorizontalAlignment = HorizontalAlignment.Left;
        reset.Margin = new Thickness(0, 10, 0, 0);
        _page.Children.Add(reset);
    }

    private void BeginCapture(string action, Button button)
    {
        EndCapture();
        // Otherwise pressing the current shortcut would run it instead of being recorded.
        _s.Hotkeys?.UnregisterAll();
        button.Content = Loc.T("Pulsa el atajo…");
        button.Style = Ui.Style("AccentPillButton");
        _capture = (_, e) =>
        {
            e.Handled = true;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
            if (key == Key.Escape) { EndCapture(); Refresh(); return; }
            if (key is Key.Delete or Key.Back)
            {
                Config.Hotkeys[action] = "";
            }
            else
            {
                var mods = HotkeyModifiers.None;
                if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) mods |= HotkeyModifiers.Ctrl;
                if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) mods |= HotkeyModifiers.Alt;
                if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) mods |= HotkeyModifiers.Shift;
                if (Keyboard.Modifiers.HasFlag(ModifierKeys.Windows)) mods |= HotkeyModifiers.Win;
                if (!HotkeyGesture.TryParse(new HotkeyGesture(mods, key.ToString()).ToString(), out var gesture))
                {
                    button.Content = Loc.T("Usa Ctrl, Alt o Win con otra tecla");
                    return;
                }
                // One shortcut, one action: take it from whoever had it.
                foreach (var other in Config.Hotkeys.Where(kv => kv.Value == gesture.ToString() && kv.Key != action).Select(kv => kv.Key).ToList())
                    Config.Hotkeys[other] = "";
                Config.Hotkeys[action] = gesture.ToString();
            }
            EndCapture();
            Refresh();
        };
        PreviewKeyDown += _capture;
    }

    private void EndCapture()
    {
        if (_capture is null) return;
        PreviewKeyDown -= _capture;
        _capture = null;
        Notify(ChangeKind.Hotkeys); // registers the shortcuts again
    }

    // Plugins run as code inside SackSpace: each one is off until the user turns it on, and the change waits for a restart.
    private void Plugins()
    {
        var g = Config.General;
        Group(Loc.T("Widgets de terceros"));
        Card(Loc.T("Plugins"), Loc.T("Copia la carpeta de un plugin en «plugins», dentro de la carpeta de datos, y actívalo aquí. Los que traen plugin.json corren aislados: en un proceso aparte que no puede escribir en tus carpetas ni en el registro, con memoria y procesador limitados. Sí pueden leer archivos y usar internet: los permisos que declaran se muestran, pero aún no se imponen. Los antiguos, sin plugin.json, corren dentro de SackSpace con tus permisos. Activa solo los que vengan de alguien de confianza."),
            Ui.Pill(Loc.T("Abrir la carpeta"), () =>
            {
                Directory.CreateDirectory(SackSpace.Widgets.PluginLoader.Folder(_s.DataFolder));
                Open(SackSpace.Widgets.PluginLoader.Folder(_s.DataFolder));
            }, glyph: Glyphs.Folder));
        var found = _s.Plugins.Select(p => p.Name)
            .Concat(Directory.Exists(SackSpace.Widgets.PluginLoader.Folder(_s.DataFolder)) ? Directory.EnumerateDirectories(SackSpace.Widgets.PluginLoader.Folder(_s.DataFolder)).Select(Path.GetFileName).OfType<string>() : [])
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase);
        var pending = false;
        foreach (var name in found)
        {
            var info = _s.Plugins.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            var on = g.Plugins.Contains(name);
            pending |= on != (info?.Enabled ?? false);
            var text = info is null || on != info.Enabled ? Loc.T("Se aplica al reiniciar SackSpace.")
                : info.Error ?? (info.Enabled ? string.Join(", ", info.Widgets) : Loc.T("Apagado."));
            if (info?.Manifest is { } m)
                text += " · " + (m.Isolated ? Loc.T("Aislado") : Loc.T("Dentro de SackSpace"))
                    + (m.Permissions.Count > 0 ? " · " + Loc.T("Pide: {0}", string.Join(", ", m.Permissions)) : "");
            else if (info is { Error: null }) text += " · " + Loc.T("Dentro de SackSpace");
            Card(info?.Manifest is { } named ? $"{named.Name} {named.Version}".Trim() : name, text, Toggle(on, v =>
            {
                g.Plugins.RemoveAll(p => string.Equals(p, name, StringComparison.OrdinalIgnoreCase));
                if (v) g.Plugins.Add(name);
                Notify(ChangeKind.General);
                Refresh();
            }));
        }
        if (pending)
            _page.Children.Add(WithMargin(Ui.Pill(Loc.T("Reiniciar"), () => ((App)Application.Current).Restart(), accent: true, glyph: Glyphs.Refresh), 0, 0, 0, 8));
    }

    private void Data()
    {
        Heading(Loc.T("Datos y privacidad"));
        var path = new TextBox { Text = _s.DataFolder, IsReadOnly = true, Style = Ui.Style("GlassTextBox"), FontSize = 12.5, Margin = new Thickness(0, 8, 0, 0) };
        path.SetResourceReference(ForegroundProperty, "TextSecondaryBrush");
        Card(Loc.T("Todo se queda en este equipo"),
            Loc.T("SackSpace no tiene cuentas ni envía estadísticas. Solo salen a internet el widget de Clima, a Open-Meteo con la ciudad que escribas; el de Uso de IA, a Anthropic con tu sesión de Claude Code; y, una vez al día, la pregunta a GitHub de si hay versión nueva (se apaga en General). Tus espacios, notas y tareas se guardan en esta carpeta, con una copia de seguridad automática del último cambio:"),
            null, path);

        var tools = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        tools.Children.Add(WithMargin(Ui.Pill(Loc.T("Abrir la carpeta"), () => Open(_s.DataFolder), glyph: Glyphs.Folder), 0, 0, 8, 8));
        tools.Children.Add(WithMargin(Ui.Pill(Loc.T("Exportar perfil…"), Export, glyph: Glyphs.Document), 0, 0, 8, 8));
        tools.Children.Add(WithMargin(Ui.Pill(Loc.T("Importar perfil…"), Import, glyph: Glyphs.Undo), 0, 0, 8, 8));
        _page.Children.Add(tools);
        ProfileCards();

        Card(Loc.T("OBS y chat multistream"), Loc.T("El chat se lee de Social Stream Ninja en este equipo (127.0.0.1:17777). Solo se conservan 100 mensajes en memoria; se borran al cerrar SackSpace. No se envían mensajes desde el widget."), null);

        Plugins();

        Group(Loc.T("Empezar de cero"));
        Card(Loc.T("Restablecer SackSpace"), Loc.T("Vuelve a los cuatro espacios de ejemplo y a los ajustes de fábrica. Exporta una copia antes si quieres guardar lo tuyo."),
            Confirm(Loc.T("Restablecer"), Loc.T("¿Seguro? Pulsa otra vez"), () =>
            {
                _s.Session.Replace(_s.CreateDefault());
                Refresh();
            }));
    }

    private ProfileContents? _pendingProfile;
    private Dictionary<string, string> _pendingMap = [];
    private string? _undoPath;

    private void Export()
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = Loc.T("Exportar perfil de SackSpace"),
            FileName = $"sackspace-{DateTime.Now:yyyy-MM-dd}.sackspace",
            Filter = Loc.T("Perfil de SackSpace (*.sackspace)|*.sackspace"),
        };
        if (dialog.ShowDialog(this) != true) return;
        var playTime = Config.PlayTime.Count > 0 && MessageBox.Show(this,
            Loc.T("¿Incluir el tiempo de juego de este equipo en el perfil?"), "SackSpace",
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

        var tmp = dialog.FileName + ".tmp";
        try
        {
            var profile = new ProfileContents
            {
                Info = new ProfileInfo
                {
                    Name = Path.GetFileNameWithoutExtension(dialog.FileName),
                    App = Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "",
                    // No name: Displays only keep the automatic label, which repeats the size shown on import.
                    Monitors = Monitors.All().Select(m => new ProfileMonitor(m.Key, "", m.IsPrimary,
                        m.Bounds.Left, m.Bounds.Top, m.Bounds.Width, m.Bounds.Height, m.Scale)).ToList(),
                    Plugins = [.. Config.General.Plugins],
                },
                Config = ProfilePackage.Strip(Config, playTime),
            };
            if (ThemeFile(Config.Appearance.ThemeId) is { } theme) profile.Themes[Path.GetFileName(theme)] = File.ReadAllText(theme);
            if (Config.Appearance.CustomWallpaper is { } wp && File.Exists(wp) && new FileInfo(wp).Length <= ProfilePackage.MaxWallpaperBytes
                && Path.GetExtension(wp).TrimStart('.').ToLowerInvariant() is var ext && ProfilePackage.WallpaperExtensions.Contains(ext))
            {
                profile.WallpaperExtension = ext;
                profile.Wallpaper = File.ReadAllBytes(wp);
            }
            using (var file = File.Create(tmp)) ProfilePackage.Write(file, profile);
            File.Move(tmp, dialog.FileName, overwrite: true);
        }
        catch (Exception ex)
        {
            try { File.Delete(tmp); } catch (IOException) { }
            MessageBox.Show(this, Loc.T("No se pudo guardar el perfil: ") + ex.Message, "SackSpace", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    /// <summary>The user's own theme file with that id; null for a built-in theme.</summary>
    private string? ThemeFile(string id)
    {
        foreach (var file in Directory.EnumerateFiles(_s.Theme.ThemesFolder, "*.json"))
        {
            try
            {
                if (System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))?["id"]?.GetValue<string>() is { } fileId
                    && fileId.Equals(id, StringComparison.OrdinalIgnoreCase)) return file;
            }
            catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException or IOException) { }
        }
        return null;
    }

    private void Import()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = Loc.T("Importar perfil de SackSpace"),
            Filter = Loc.T("Perfil o copia de SackSpace (*.sackspace;*.json)|*.sackspace;*.json"),
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            if (new FileInfo(dialog.FileName).Length > ProfilePackage.MaxTotalBytes) throw new InvalidDataException(Loc.T("El perfil pesa más de 50 MB."));
            if (dialog.FileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                // Copies made before 0.6: the config alone, no screens to match.
                var config = ConfigStore.TryDeserialize(File.ReadAllText(dialog.FileName)) ?? throw new InvalidDataException(Loc.T("Ese archivo no es una copia válida de SackSpace."));
                _pendingProfile = new ProfileContents { Info = new ProfileInfo { Name = Path.GetFileNameWithoutExtension(dialog.FileName) }, Config = config };
            }
            else
            {
                using var file = File.OpenRead(dialog.FileName);
                _pendingProfile = ProfilePackage.Read(file);
            }
            _pendingMap = ProfilePackage.MapMonitors(_pendingProfile.Info.Monitors, CurrentScreens());
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Log.Warn("No se pudo leer el perfil", ex);
            MessageBox.Show(this, Loc.T(ex is InvalidDataException ? ex.Message : "No se pudo leer el perfil."), "SackSpace", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        Refresh();
    }

    private IReadOnlyList<ProfileMonitor> CurrentScreens() =>
        Monitors.All().Select((m, i) => new ProfileMonitor(m.Key, m.Label(i), m.IsPrimary,
            m.Bounds.Left, m.Bounds.Top, m.Bounds.Width, m.Bounds.Height, m.Scale)).ToList();

    /// <summary>The import waiting for «Importar» (with where each screen goes) and the undo after one.</summary>
    private void ProfileCards()
    {
        if (_undoPath is { } undo && File.Exists(undo))
            Card(Loc.T("Perfil importado"), Loc.T("Tu configuración anterior se guardó en la carpeta de datos."),
                Ui.Pill(Loc.T("Deshacer"), () =>
                {
                    var previous = ConfigStore.TryDeserialize(File.ReadAllText(undo));
                    _undoPath = null;
                    if (previous is not null) _s.Session.Replace(previous);
                    Refresh();
                }, glyph: Glyphs.Undo));

        if (_pendingProfile is not { } p) return;
        var here = CurrentScreens();
        var missing = p.Info.Plugins.Where(id => !Directory.Exists(Path.Combine(_s.DataFolder, "plugins", id))).ToList();
        var text = Loc.T("Reemplaza tus espacios, paneles y apariencia. Antes se guarda una copia de lo actual.");
        if (missing.Count > 0) text += " " + Loc.T("Faltan estos plugins, que no se instalan solos: {0}.", string.Join(", ", missing));

        var below = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        for (var i = 0; i < p.Info.Monitors.Count; i++)
        {
            var from = p.Info.Monitors[i];
            // So nobody hides by mistake the screen that holds the panels.
            var panels = p.Config.AllWorkspaces.SelectMany(w => w.Panels).Count(x => x.Monitor == from.Key);
            below.Children.Add(Ui.Text(Loc.T("Pantalla {0} del perfil", i + 1) + (from.Primary ? Loc.T(" (principal)") : "")
                + $" · {from.Width}×{from.Height}" + (from.Name.Length > 0 ? $" · {from.Name}" : "")
                + " · " + (panels == 1 ? Loc.T("1 panel") : Loc.T("{0} paneles", panels)), size: 12.5));
            var row = new WrapPanel { Margin = new Thickness(0, 4, 0, 8) };
            var current = _pendingMap.GetValueOrDefault(from.Key);
            foreach (var to in here.Append(null))
            {
                var target = to?.Key;
                row.Children.Add(WithMargin(Ui.Pill(to?.Name ?? Loc.T("No mostrar"), () =>
                {
                    // One screen of this PC per profile screen: whoever had it lets it go.
                    foreach (var k in _pendingMap.Where(e => e.Value == target).Select(e => e.Key).ToList()) _pendingMap.Remove(k);
                    _pendingMap.Remove(from.Key);
                    if (target is not null) _pendingMap[from.Key] = target;
                    Refresh();
                }, accent: current == target), 0, 0, 8, 6));
            }
            below.Children.Add(row);
        }
        var actions = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        actions.Children.Add(WithMargin(Ui.Pill(Loc.T("Importar"), ApplyProfile, accent: true, glyph: Glyphs.Undo), 0, 0, 8, 0));
        actions.Children.Add(Ui.Pill(Loc.T("Cancelar"), () => { _pendingProfile = null; Refresh(); }));
        below.Children.Add(actions);
        Card(Loc.T("Importar «{0}»", p.Info.Name), text, null, below);
    }

    private void ApplyProfile()
    {
        if (_pendingProfile is not { } p) return;
        try
        {
            var backup = Path.Combine(_s.DataFolder, $"config.antes-importar-{DateTime.Now:yyyyMMdd-HHmmss}.json");
            File.WriteAllText(backup, ConfigStore.Serialize(Config));

            var c = p.Config;
            ProfilePackage.Remap(c, _pendingMap);
            // This PC decides which plugins run and whether SackSpace starts with Windows.
            c.General.Plugins = Config.General.Plugins;
            c.General.StartWithWindows = Config.General.StartWithWindows;
            if (c.PlayTime.Count == 0) c.PlayTime = Config.PlayTime;

            foreach (var (name, json) in p.Themes)
            {
                var path = Path.Combine(_s.Theme.ThemesFolder, name);
                if (!File.Exists(path)) File.WriteAllText(path, json);
            }
            if (p.Wallpaper is { } picture && p.WallpaperExtension is { } ext)
            {
                var folder = Directory.CreateDirectory(Path.Combine(_s.DataFolder, "wallpapers")).FullName;
                var path = Path.Combine(folder, $"perfil-{DateTime.Now:yyyyMMdd-HHmmss}.{ext}");
                File.WriteAllBytes(path, picture);
                c.Appearance.CustomWallpaper = path;
            }
            _s.Theme.ReloadCatalog();
            _pendingProfile = null;
            _undoPath = backup;
            _s.Session.Replace(ConfigStore.Normalize(c));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("No se pudo importar el perfil", ex);
            MessageBox.Show(this, Loc.T("No se pudo importar el perfil: ") + ex.Message, "SackSpace", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        Refresh();
    }

    private void About()
    {
        var version = Assembly.GetEntryAssembly()?.GetName().Version;
        Heading(Loc.T("Acerca de"));
        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 18) };
        head.Children.Add(new Image { Source = Icon, Width = 56, Height = 56, Margin = new Thickness(0, 0, 18, 0) });
        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        names.Children.Add(new TextBlock { Text = "SackSpace", FontSize = 22, FontWeight = FontWeights.SemiBold });
        names.Children.Add(Ui.Text(Loc.T("Versión {0} · Hecho por Sackito", version?.ToString(3) ?? "?"), size: 13));
        head.Children.Add(names);
        _page.Children.Add(head);
        Card(Loc.T("Tu escritorio, ordenado por espacios"), Loc.T("Paneles de cristal con reloj, calendario, notas, tareas, monitor del sistema, reproductor y accesos, separados en espacios para cada momento del día."), null);
        Card(Loc.T("Registro de errores"), Loc.T("Si algo falla, este archivo ayuda a entender qué pasó. No guarda nada personal."),
            Ui.Pill(Loc.T("Abrir el registro"), () => Open(Path.Combine(_s.DataFolder, "logs", "sackspace.log"))));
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
