using System.IO;
using System.Reflection;
using SackSpace.Core.Plugins;
using SackSpace.Core.Widgets;
using SackSpace.Services;

namespace SackSpace.Widgets;

/// <summary>A folder in plugins\ and what came of loading it.</summary>
public sealed record PluginInfo(string Name, string Folder, bool Enabled, IReadOnlyList<string> Widgets, string? Error, PluginManifest? Manifest = null, bool InProcess = false);

/// <summary>
/// Third-party widgets: each plugin is a folder in &lt;data&gt;\plugins. With a plugin.json that
/// says "isolation": "process" (the default) it runs in its own low-rights process (IsolatedPlugin);
/// without one (0.5 plugins) or with "inproc", its DLL's public IWidgetFactory classes run as
/// normal code inside SackSpace. Only the ones the user switched on in Settings are loaded,
/// once, at startup; switching one off takes effect after a restart.
/// </summary>
public static class PluginLoader
{
    public static string Folder(string dataFolder) => Path.Combine(dataFolder, "plugins");

    /// <summary>Every plugin folder found, loading (and registering the widgets of) the enabled ones.</summary>
    public static IReadOnlyList<PluginInfo> Load(string dataFolder, ICollection<string> enabled, ICollection<string>? inProcess = null)
    {
        var root = Folder(dataFolder);
        if (!Directory.Exists(root)) return [];
        var list = new List<PluginInfo>();
        var isolated = new List<(string Name, string Dir, PluginManifest Manifest)>();
        foreach (var dir in Directory.EnumerateDirectories(root).Order(StringComparer.OrdinalIgnoreCase))
        {
            var name = Path.GetFileName(dir);
            PluginManifest? manifest;
            try { manifest = PluginManifest.Read(dir); }
            catch (Exception ex) when (ex is InvalidDataException or IOException)
            {
                list.Add(new PluginInfo(name, dir, enabled.Contains(name), [], ex.Message));
                continue;
            }
            if (!enabled.Contains(name))
            {
                list.Add(new PluginInfo(name, dir, false, [], null, manifest));
                continue;
            }
            if (manifest is { Isolated: true })
            {
                isolated.Add((name, dir, manifest));
                continue;
            }
            try
            {
                var dll = Path.Combine(dir, manifest?.Entry ?? name + ".dll");
                if (!File.Exists(dll)) throw new FileNotFoundException(Core.Loc.T("Falta {0}.", Path.GetFileName(dll)));
                var widgets = new List<string>();
                foreach (var type in Assembly.LoadFrom(dll).GetExportedTypes()
                             .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IWidgetFactory).IsAssignableFrom(t) && t.GetConstructor(Type.EmptyTypes) is not null))
                {
                    var factory = (IWidgetFactory)Activator.CreateInstance(type)!;
                    if (TryRegister(name, factory, manifest)) widgets.Add(factory.Descriptor.Name);
                }
                list.Add(new PluginInfo(name, dir, true, widgets, widgets.Count == 0 ? Core.Loc.T("No trae ningún widget.") : null, manifest));
                Log.Info($"Plugin {name}: {widgets.Count} widget(s)");
            }
            catch (Exception ex)
            {
                Log.Error($"Plugin {name} no se pudo cargar", ex);
                list.Add(new PluginInfo(name, dir, true, [], ex is ReflectionTypeLoadException or BadImageFormatException or FileLoadException
                    ? Core.Loc.T("No es compatible con esta versión de SackSpace.") : ex.Message, manifest));
            }
        }

        // Isolated ones start side by side; each gets 5 s to say which widgets it has.
        // Task.Run: no UI thread to come back to while startup waits.
        var started = Task.Run(() => Task.WhenAll(isolated.Select(async p =>
        {
            try { return (p, Plugin: await IsolatedPlugin.StartAsync(p.Dir, p.Manifest, inProcess?.Contains(p.Name) == true).ConfigureAwait(false), Error: (Exception?)null); }
            catch (Exception ex) { return (p, Plugin: (IsolatedPlugin?)null, Error: ex); }
        }))).GetAwaiter().GetResult();
        foreach (var (p, plugin, error) in started)
        {
            if (plugin is null)
            {
                Log.Error($"Plugin {p.Name} (aislado) no arrancó", error!);
                list.Add(new PluginInfo(p.Name, p.Dir, true, [], error is OperationCanceledException
                    ? Core.Loc.T("No respondió a tiempo.") : Core.Loc.T("No arrancó: {0}", error!.Message), p.Manifest));
                continue;
            }
            var widgets = plugin.Widgets.Where(d => TryRegister(p.Name, new IsolatedWidgetFactory(plugin, d), p.Manifest)).Select(d => d.Name).ToList();
            list.Add(new PluginInfo(p.Name, p.Dir, true, widgets, widgets.Count == 0 ? Core.Loc.T("No trae ningún widget.") : null, p.Manifest, plugin.InProcess));
            Log.Info($"Plugin {p.Name} ({(plugin.InProcess ? "dentro de SackSpace" : "aislado")}): {widgets.Count} widget(s)");
        }
        list.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name));
        return list;
    }

    /// <summary>A plugin cannot replace a built-in widget or another plugin's.</summary>
    private static bool TryRegister(string plugin, IWidgetFactory factory, PluginManifest? manifest)
    {
        if (BuiltInWidgets.Find(factory.Descriptor.Id) is not null || WidgetRegistry.Find(factory.Descriptor.Id) is not null)
        {
            Log.Warn($"Plugin {plugin}: el widget '{factory.Descriptor.Id}' ya existe; se ignora");
            return false;
        }
        var name = string.IsNullOrWhiteSpace(manifest?.Name) ? plugin : manifest.Name;
        WidgetRegistry.Register(factory, string.IsNullOrWhiteSpace(manifest?.Author) ? name : name + " · " + manifest.Author);
        return true;
    }
}
