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
}
