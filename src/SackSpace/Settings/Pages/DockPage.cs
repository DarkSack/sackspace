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
}
