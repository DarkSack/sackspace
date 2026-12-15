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
    private void Data()
    {
        Heading(Loc.T("Datos y privacidad"));
        var path = new TextBox { Text = _s.DataFolder, IsReadOnly = true, Style = Ui.Style("GlassTextBox"), FontSize = 12.5, Margin = new Thickness(0, 8, 0, 0) };
        path.SetResourceReference(ForegroundProperty, "TextSecondaryBrush");
        Card(Loc.T("Todo se queda en este equipo"),
            Loc.T("SackSpace no tiene cuentas ni envía estadísticas. Solo salen a internet los widgets que lo necesitan, si los añades (Clima a Open-Meteo, Uso de IA a Anthropic, Twitch a Twitch, Noticias a las fuentes que escribas e IP pública a api.ipify.org), los plugins de terceros que actives y, una vez al día, la pregunta a GitHub de si hay versión nueva (se apaga en General). Tus espacios, notas y tareas se guardan en esta carpeta, con una copia de seguridad automática del último cambio:"),
            null, path);

        var tools = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        tools.Children.Add(WithMargin(Ui.Pill(Loc.T("Abrir la carpeta"), () => Open(_s.DataFolder), glyph: Glyphs.Folder), 0, 0, 8, 8));
        _page.Children.Add(tools);

        Card(Loc.T("OBS y chat multistream"), Loc.T("El chat se lee de Social Stream Ninja en este equipo (127.0.0.1:17777). Solo se conservan 100 mensajes en memoria; se borran al cerrar SackSpace. No se envían mensajes desde el widget."), null);

        Group(Loc.T("Empezar de cero"));
        Card(Loc.T("Restablecer SackSpace"), Loc.T("Vuelve a los cuatro espacios de ejemplo y a los ajustes de fábrica. Exporta un perfil antes si quieres guardar lo tuyo."),
            Confirm(Loc.T("Restablecer"), Loc.T("¿Seguro? Pulsa otra vez"), () =>
            {
                _s.Session.Replace(_s.CreateDefault());
                Refresh();
            }));
    }
}
