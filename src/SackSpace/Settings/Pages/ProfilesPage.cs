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
    private void ProfilesPage()
    {
        Heading(Loc.T("Perfiles"), Loc.T("Un perfil es un archivo .sackspace con tus espacios, paneles, tema, fondo y Dock, para llevarlos a otro PC o guardar una copia. No lleva contraseñas ni sesiones."));
        var tools = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        tools.Children.Add(WithMargin(Ui.Pill(Loc.T("Exportar perfil…"), Export, accent: true, glyph: Glyphs.Document), 0, 0, 8, 8));
        tools.Children.Add(WithMargin(Ui.Pill(Loc.T("Importar perfil…"), Import, glyph: Glyphs.Undo), 0, 0, 8, 8));
        _page.Children.Add(tools);
        ProfileCards();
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
            c.General.InProcessPlugins = Config.General.InProcessPlugins;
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
}
