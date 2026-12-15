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

public sealed partial class SettingsWindow
{
    private void Workspaces()
    {
        Heading(Loc.T("Espacios"), Loc.T("Cada espacio guarda sus propios paneles, accesos y notas. Cambia con las pestañas de arriba, la rueda del ratón sobre ellas o los atajos."));
        if (_workspaceMonitor is null || !Config.Displays.ContainsKey(_workspaceMonitor)) _workspaceMonitor = _s.Hosts.PrimaryView?.Monitor.Key;
        if (_workspaceMonitor is null) return;
        var modes = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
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
        if (_s.Hosts.PrimaryView is { } main)
            foreach (var (key, display) in Config.Displays.Where(d => _s.Hosts.Monitors.All(m => m.Key != d.Key)))
            {
                var count = ScreenWorkspaces.PanelCount(Config, key);
                if (count == 0) continue;
                Card(Loc.T("{0}: paneles que no se ven ({1})", display.Name.Length > 0 ? display.Name : Loc.T("Pantalla guardada"), count),
                    Loc.T("Esta pantalla no está conectada. Sus paneles vuelven al conectarla, o puedes pasarlos a la pantalla principal y se quedan ahí."),
                    Ui.Pill(Loc.T("Traer a la principal"), () =>
                    {
                        ScreenWorkspaces.BringPanels(Config, key, main.Monitor.Key, main.LayoutBounds);
                        Notify(ChangeKind.Layout);
                        Refresh();
                    }));
            }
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

            var name = new TextBox { Style = Ui.Style("FieldTextBox"), Text = ws.Name, Width = 220, MaxLength = 24, HorizontalAlignment = HorizontalAlignment.Left };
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
            var middle = new StackPanel { HorizontalAlignment = HorizontalAlignment.Left, MaxWidth = 440 };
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
            Style = Ui.Style("FieldTextBox"), Text = string.Join(", ", ws.Apps ?? []), MaxHeight = 120,
            TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Margin = new Thickness(0, 8, 0, 0),
        };
        apps.TextChanged += (_, _) =>
        {
            ws.Apps = AutoSwitch.ParseApps(apps.Text);
            Notify(ChangeKind.WorkspaceList);
        };
        box.Children.Add(Ui.WithPlaceholder(apps, Loc.T("Al usar estos programas o carpetas: steam, discord, D:\\Juegos…")));
        return box;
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
}
