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
using SackSpace.Theming;

namespace SackSpace.Settings;

public sealed partial class SettingsWindow
{
    private void Appearance()
    {
        var a = Config.Appearance;
        var t = _s.Theme.Current;
        Heading(Loc.T("Apariencia"));

        Group(Loc.T("Tema"));
        var filters = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        foreach (var (value, label) in new[] { ("all", Loc.T("Todos")), ("dark", Loc.T("Oscuros")), ("light", Loc.T("Claros")) })
            filters.Children.Add(WithMargin(Ui.Pill(label, () => { _themeFilter = value; Refresh(); }, accent: _themeFilter == value), 0, 0, 8, 0));
        _page.Children.Add(filters);
        var themes = new WrapPanel();
        foreach (var theme in _s.Theme.Catalog.Themes.Where(x => _themeFilter switch { "dark" => x.IsDark, "light" => !x.IsDark, _ => true }))
            themes.Children.Add(ThemeCard(theme, theme.Id == t.Base.Id));
        _page.Children.Add(themes);
        var look = ThemeService.ReadSystemLook();
        if (!look.Transparency || look.HighContrast)
        {
            var forced = Ui.Text(look.HighContrast
                ? Loc.T("Windows tiene el contraste alto encendido: SackSpace usa sus colores y el material sólido, sea cual sea el tema.")
                : Loc.T("Windows tiene apagados los efectos de transparencia: SackSpace usa el material sólido, sin cristal."), size: 12.5, wrap: true);
            forced.Margin = new Thickness(2, 0, 0, 8);
            _page.Children.Add(forced);
        }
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

    private Button ThemeCard(ThemeDefinition theme, bool selected)
    {
        Color C(string hex) => Argb.TryParse(hex, out var a) ? Color.FromArgb(a.A, a.R, a.G, a.B) : Colors.Gray;
        var accent = C(theme.Accent);
        var tint = C(theme.GlassTint);
        var fg = C(theme.Foreground);

        var glass = new Border
        {
            CornerRadius = new CornerRadius(Math.Min(14, theme.CornerRadius / 1.6)),
            Background = new SolidColorBrush(Color.FromArgb((byte)(Math.Clamp(theme.Material == "solid" ? 1 : theme.GlassOpacity + 0.15, 0, 1) * 255), tint.R, tint.G, tint.B)),
            BorderBrush = theme.Rim is { Top: { } top, Bottom: { } bottom } ? new LinearGradientBrush(C(top), C(bottom), 90) : new SolidColorBrush(C(theme.Border)),
            BorderThickness = new Thickness(theme.Rim?.Width ?? 1),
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
        var material = Ui.Text(MaterialName(theme.Material ?? "glass"), size: 11.5);
        material.Margin = new Thickness(4, 1, 0, 0);
        stack.Children.Add(material);
        var b = new Button { Content = stack, Template = GallerySheet.BareButton(), Cursor = Cursors.Hand };
        System.Windows.Automation.AutomationProperties.SetName(b, Loc.T(theme.Name));
        b.Click += (_, _) =>
        {
            Config.Appearance.ThemeId = theme.Id;
            Notify(ChangeKind.Appearance);
            Refresh();
        };
        return b;
    }

    private string _themeFilter = "all";

    private static string MaterialName(string material) => material switch
    {
        "glass-night" => Loc.T("Cristal de noche"),
        "clear" => Loc.T("Cristal transparente"),
        "solid" => Loc.T("Sólido"),
        _ => Loc.T("Cristal"),
    };
}
