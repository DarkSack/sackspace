using System.Text.Json;
using System.Text.Json.Nodes;
using SackSpace.Core.Storage;

namespace SackSpace.Core.Plugins;

/// <summary>
/// The plugin process's side of the protocol: answers initialize with the widgets and runs
/// create/event/dispose against the plugin's factories until SackSpace closes the pipe.
/// </summary>
public sealed class PluginHostLoop(RpcChannel rpc, IReadOnlyList<IIsolatedWidgetFactory> factories)
{
    private readonly Dictionary<string, IIsolatedWidget> _widgets = [];
    private readonly Dictionary<string, (IsolatedContext Context, IIsolatedWidgetFactory Factory)> _contexts = [];
    private JsonObject _theme = [];

    public async Task RunAsync(CancellationToken ct = default)
    {
        try
        {
            while (await rpc.ReadAsync(ct).ConfigureAwait(false) is { } message)
                await HandleAsync(message, ct).ConfigureAwait(false);
        }
        finally
        {
            foreach (var w in _widgets.Values) Try(w.Dispose);
            _widgets.Clear();
            _contexts.Clear();
        }
    }

    private void Send(string method, JsonObject parameters)
    {
        // Fire and forget: a widget's timer must not wait for the pipe; a closed pipe ends the loop anyway.
        _ = rpc.SendAsync(RpcChannel.Notification(method, parameters)).ContinueWith(_ => { }, TaskContinuationOptions.OnlyOnFaulted);
    }

    private async Task HandleAsync(JsonObject message, CancellationToken ct)
    {
        var p = message["params"] as JsonObject ?? [];
        var instance = (string?)p["instance"] ?? "";
        switch ((string?)message["method"])
        {
            case "initialize":
                if (p["theme"] is JsonObject theme) _theme = (JsonObject)theme.DeepClone();
                var widgets = new JsonArray(factories.Select(f => JsonSerializer.SerializeToNode(f.Descriptor, ConfigStore.Json)).ToArray());
                await rpc.SendAsync(RpcChannel.Result(message["id"], new JsonObject { ["widgets"] = widgets }), ct).ConfigureAwait(false);
                break;

            case "create":
                var factory = factories.FirstOrDefault(f => f.Descriptor.Id == (string?)p["widget"]);
                if (factory is null || _widgets.ContainsKey(instance)) break;
                if (p["theme"] is JsonObject current) _theme = (JsonObject)current.DeepClone();
                var context = new IsolatedContext(instance, (string?)p["surface"] ?? "panel", p["settings"]?.DeepClone() as JsonObject ?? [], Send)
                {
                    Theme = (JsonObject)_theme.DeepClone(),
                };
                if (p["visible"] is JsonValue v && v.TryGetValue(out bool visible)) context.SetVisible(visible);
                _contexts[instance] = (context, factory);
                Create(instance, context, factory);
                break;

            case "visible":
                if (_contexts.TryGetValue(instance, out var seen) && p["visible"] is JsonValue flag && flag.TryGetValue(out bool now))
                    Try(() => seen.Context.SetVisible(now));
                break;

            case "settingsChanged":
                if (!_contexts.TryGetValue(instance, out var entry) || p["settings"] is not JsonObject fresh) break;
                lock (entry.Context.Settings)
                {
                    entry.Context.Settings.Clear();
                    foreach (var (key, value) in fresh) entry.Context.Settings[key] = value?.DeepClone();
                }
                if (_widgets.GetValueOrDefault(instance) is IIsolatedSettingsAware aware) Try(aware.OnSettingsChanged);
                else
                {
                    if (_widgets.Remove(instance, out var old)) Try(old.Dispose);
                    Create(instance, entry.Context, entry.Factory);
                }
                break;

            case "event":
                if (_widgets.TryGetValue(instance, out var w))
                    Try(() => w.OnEvent((string?)p["target"] ?? "", (string?)p["kind"] ?? "", (string?)p["value"]));
                break;

            case "dispose":
                _contexts.Remove(instance);
                if (_widgets.Remove(instance, out var gone)) Try(gone.Dispose);
                break;
        }
    }

    private void Create(string instance, IsolatedContext context, IIsolatedWidgetFactory factory)
    {
        try { _widgets[instance] = factory.Create(context); }
        catch (Exception ex)
        {
            context.Log($"{factory.Descriptor.Id}: {ex.GetType().Name}: {ex.Message}");
            context.Render(ViewNode.Label("Este widget no se pudo cargar."));
        }
    }

    /// <summary>The isolated widget factories in a plugin folder. Its own dependencies load from the folder.</summary>
    public static List<IIsolatedWidgetFactory> LoadFactories(string folder)
    {
        var manifest = PluginManifest.Read(folder) ?? throw new InvalidDataException("Falta plugin.json.");
        var dll = Path.Combine(folder, manifest.Entry);
        // SackSpace.Core comes from the running exe.
        AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
        {
            var path = Path.Combine(folder, new System.Reflection.AssemblyName(e.Name).Name + ".dll");
            return File.Exists(path) ? System.Reflection.Assembly.LoadFrom(path) : null;
        };
        return System.Reflection.Assembly.LoadFrom(dll).GetExportedTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IIsolatedWidgetFactory).IsAssignableFrom(t) && t.GetConstructor(Type.EmptyTypes) is not null)
            .Select(t => (IIsolatedWidgetFactory)Activator.CreateInstance(t)!)
            .ToList();
    }

    private void Try(Action a)
    {
        try { a(); }
        catch (Exception ex) { Send("log", new JsonObject { ["text"] = $"{ex.GetType().Name}: {ex.Message}" }); }
    }
}
