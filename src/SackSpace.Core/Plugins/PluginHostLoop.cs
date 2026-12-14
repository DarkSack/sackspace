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
                var widgets = new JsonArray(factories.Select(f => JsonSerializer.SerializeToNode(f.Descriptor, ConfigStore.Json)).ToArray());
                await rpc.SendAsync(RpcChannel.Result(message["id"], new JsonObject { ["widgets"] = widgets }), ct).ConfigureAwait(false);
                break;

            case "create":
                var factory = factories.FirstOrDefault(f => f.Descriptor.Id == (string?)p["widget"]);
                if (factory is null || _widgets.ContainsKey(instance)) break;
                var context = new IsolatedContext(instance, (string?)p["surface"] ?? "panel", p["settings"]?.DeepClone() as JsonObject ?? [], Send);
                try { _widgets[instance] = factory.Create(context); }
                catch (Exception ex)
                {
                    context.Log($"{factory.Descriptor.Id}: {ex.GetType().Name}: {ex.Message}");
                    context.Render(ViewNode.Label("Este widget no se pudo cargar."));
                }
                break;

            case "event":
                if (_widgets.TryGetValue(instance, out var w))
                    Try(() => w.OnEvent((string?)p["target"] ?? "", (string?)p["kind"] ?? "", (string?)p["value"]));
                break;

            case "dispose":
                if (_widgets.Remove(instance, out var gone)) Try(gone.Dispose);
                break;
        }
    }

    private void Try(Action a)
    {
        try { a(); }
        catch (Exception ex) { Send("log", new JsonObject { ["text"] = $"{ex.GetType().Name}: {ex.Message}" }); }
    }
}
