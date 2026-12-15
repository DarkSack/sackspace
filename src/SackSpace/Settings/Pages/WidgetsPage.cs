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
    private void WidgetsPage()
    {
        Heading(Loc.T("Widgets"), Loc.T("Para añadir un widget, haz clic derecho en un panel, elige «Editar el diseño» y pulsa «Añadir widget». Aquí se activan los de terceros."));
        Plugins();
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
            var trusted = g.InProcessPlugins.Contains(name);
            pending |= info?.Manifest is { Isolated: true } && info.Enabled && trusted != IsolatedTrusted(info);
            var text = info is null || on != info.Enabled ? Loc.T("Se aplica al reiniciar SackSpace.")
                : info.Error ?? (info.Enabled ? string.Join(", ", info.Widgets) : Loc.T("Apagado."));
            if (info?.Manifest is { } m)
                text += " · " + (m.Isolated && !trusted ? Loc.T("Aislado") : Loc.T("Dentro de SackSpace"))
                    + (m.Permissions.Count > 0 ? " · " + Loc.T("Pide: {0}", string.Join(", ", m.Permissions)) : "");
            else if (info is { Error: null }) text += " · " + Loc.T("Dentro de SackSpace");
            Card(info?.Manifest is { } named ? $"{named.Name} {named.Version}".Trim() : name, text, Toggle(on, v =>
            {
                g.Plugins.RemoveAll(p => string.Equals(p, name, StringComparison.OrdinalIgnoreCase));
                if (v) g.Plugins.Add(name);
                Notify(ChangeKind.General);
                Refresh();
            }));
            // Only a plugin made to be isolated can be brought inside; the old ones already are.
            if (info?.Manifest is { Isolated: true } && on)
                Card(Loc.T("Correr «{0}» dentro de SackSpace", name),
                    Loc.T("Sin proceso propio: gasta menos memoria, pero corre con todos tus permisos y, si falla, puede cerrar SackSpace. Solo si confías en quien lo hizo. Se aplica al reiniciar."),
                    Toggle(trusted, v =>
                    {
                        g.InProcessPlugins.RemoveAll(p => string.Equals(p, name, StringComparison.OrdinalIgnoreCase));
                        if (v) g.InProcessPlugins.Add(name);
                        Notify(ChangeKind.General);
                        Refresh();
                    })).Margin = new Thickness(24, 0, 0, 6);
        }
        if (pending)
            _page.Children.Add(WithMargin(Ui.Pill(Loc.T("Reiniciar"), () => ((App)Application.Current).Restart(), accent: true, glyph: Glyphs.Refresh), 0, 0, 0, 8));
    }

    /// <summary>Whether the running copy of this plugin was started inside SackSpace.</summary>
    private static bool IsolatedTrusted(SackSpace.Widgets.PluginInfo info) => info.InProcess;
}
