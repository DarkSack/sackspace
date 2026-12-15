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
}
