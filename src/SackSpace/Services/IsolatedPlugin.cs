using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using SackSpace.Core.Plugins;
using SackSpace.Core.Storage;
using SackSpace.Core.Widgets;
using SackSpace.Interop;
using SackSpace.Widgets;

namespace SackSpace.Services;

/// <summary>
/// One isolated plugin's process and its pipe (see PluginSandbox and docs/diseno/widgets-v2.md).
/// If the process dies it is started again once; a second death leaves its panels saying
/// «Se detuvo» until SackSpace restarts.
/// </summary>
internal sealed class IsolatedPlugin
{
    private readonly object _gate = new();
    private readonly Dictionary<string, IsolatedWidgetView> _views = [];
    private RpcChannel? _rpc;
    private int _restarts;

    public PluginManifest Manifest { get; }
    public string Folder { get; }
    public IReadOnlyList<WidgetDescriptor> Widgets { get; private set; } = [];
    public bool Stopped { get; private set; } = true;

    private IsolatedPlugin(string folder, PluginManifest manifest)
    {
        Folder = folder;
        Manifest = manifest;
    }

    /// <summary>Starts the process and waits (5 s at most) for the widgets it offers.</summary>
    public static async Task<IsolatedPlugin> StartAsync(string folder, PluginManifest manifest)
    {
        var plugin = new IsolatedPlugin(folder, manifest);
        await plugin.LaunchAsync().ConfigureAwait(false);
        return plugin;
    }

    private async Task LaunchAsync()
    {
        var name = $"SackSpace.Plugin.{Environment.ProcessId}.{Manifest.Id}.{Guid.NewGuid().ToString("N")[..8]}";
        var pipe = PluginSandbox.CreatePipe(name);
        PluginSandbox.Child? child = null;
        try
        {
            child = PluginSandbox.Start(Environment.ProcessPath!, $"--plugin-host --plugin \"{Folder}\" --pipe {name}");
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await pipe.WaitForConnectionAsync(cts.Token).ConfigureAwait(false);
            if (!PluginSandbox.ClientIs(pipe, child.Pid)) throw new InvalidDataException("Otro proceso se conectó a la tubería del plugin.");

            var rpc = new RpcChannel(pipe);
            await rpc.SendAsync(RpcChannel.Request(1, "initialize", new JsonObject { ["contract"] = PluginManifest.Contract, ["locale"] = Core.Loc.Culture.Name }), cts.Token).ConfigureAwait(false);
            JsonObject? reply;
            while ((reply = await rpc.ReadAsync(cts.Token).ConfigureAwait(false)) is not null && reply["result"] is null) Handle(reply);
            if (reply is null) throw new IOException("El plugin se cerró al empezar.");
            if (Widgets.Count == 0) Widgets = ParseWidgets(reply["result"]?["widgets"] as JsonArray);

            lock (_gate) { _rpc = rpc; Stopped = false; }
            var running = child;
            _ = Task.Run(() => ReadLoopAsync(rpc, running));
        }
        catch
        {
            child?.Dispose();
            pipe.Dispose();
            throw;
        }
    }

    /// <summary>What the plugin says it offers, kept inside what SackSpace allows.</summary>
    private List<WidgetDescriptor> ParseWidgets(JsonArray? list)
    {
        var result = new List<WidgetDescriptor>();
        foreach (var node in list ?? [])
        {
            WidgetDescriptor? d;
            try { d = node.Deserialize<WidgetDescriptor>(ConfigStore.Json); }
            catch (JsonException ex) { Log.Warn($"Plugin {Manifest.Id}: un widget no se entiende: {ex.Message}"); continue; }
            if (d is null || string.IsNullOrWhiteSpace(d.Id) || d.Id.Length > 64 || string.IsNullOrWhiteSpace(d.Name) || result.Count >= 20) continue;
            double Size(double v, double fallback) => double.IsFinite(v) ? Math.Clamp(v, 80, 1600) : fallback;
            result.Add(d with
            {
                Name = d.Name.Length > 60 ? d.Name[..60] : d.Name,
                Glyph = string.IsNullOrEmpty(d.Glyph) || d.Glyph.Length > 8 ? Core.Model.Glyphs.Apps : d.Glyph,
                DefaultWidth = Size(d.DefaultWidth, 300), DefaultHeight = Size(d.DefaultHeight, 200),
                MinWidth = Size(d.MinWidth, 120), MinHeight = Size(d.MinHeight, 80),
                Settings = d.Settings ?? [],
                // What plugin.json declares, which Settings shows; the descriptor cannot add to it.
                Permissions = Manifest.PermissionFlags,
                Surfaces = WidgetSurface.Panel,
            });
        }
        return result;
    }

    private async Task ReadLoopAsync(RpcChannel rpc, PluginSandbox.Child child)
    {
        try
        {
            while (await rpc.ReadAsync().ConfigureAwait(false) is { } message) Handle(message);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ObjectDisposedException)
        {
            Log.Warn($"Plugin {Manifest.Id}: se cortó la conexión ({ex.Message})");
        }
        rpc.Dispose();
        child.Dispose(); // closes the job: the process dies if it was still there
        List<IsolatedWidgetView> views;
        lock (_gate)
        {
            _rpc = null;
            Stopped = true;
            views = [.. _views.Values];
        }
        foreach (var v in views) _ = v.Dispatcher.BeginInvoke(v.ShowStopped);
        if (_restarts++ > 0)
        {
            Log.Warn($"Plugin {Manifest.Id}: se detuvo otra vez; queda parado hasta reiniciar SackSpace");
            return;
        }
        Log.Warn($"Plugin {Manifest.Id}: se detuvo; se reinicia una vez");
        try
        {
            await LaunchAsync().ConfigureAwait(false);
            lock (_gate) views = [.. _views.Values];
            foreach (var v in views) _ = v.Dispatcher.BeginInvoke(v.Attach);
        }
        catch (Exception ex) { Log.Error($"Plugin {Manifest.Id}: no volvió a arrancar", ex); }
    }

    private void Handle(JsonObject message)
    {
        var p = message["params"] as JsonObject ?? [];
        var method = (string?)message["method"];
        if (method == "log")
        {
            var text = (string?)p["text"] ?? "";
            Log.Info($"Plugin {Manifest.Id}: {(text.Length > 500 ? text[..500] : text)}");
            return;
        }
        IsolatedWidgetView? view;
        lock (_gate) view = _views.GetValueOrDefault((string?)p["instance"] ?? "");
        if (view is null) return;
        switch (method)
        {
            case "render":
                ViewNode? tree = null;
                try { tree = p["view"].Deserialize<ViewNode>(ConfigStore.Json); }
                catch (JsonException) { }
                if (ViewNode.Validate(tree) is { } problem)
                {
                    Log.Warn($"Plugin {Manifest.Id}: vista rechazada ({problem})");
                    return;
                }
                view.Dispatcher.BeginInvoke(() => view.Render(tree!));
                break;
            case "save" when p["settings"] is JsonObject settings && settings.ToJsonString().Length <= 256 * 1024:
                var copy = (JsonObject)settings.DeepClone();
                view.Dispatcher.BeginInvoke(() => view.Save(copy));
                break;
            case "toast" when (string?)p["text"] is { Length: > 0 } text:
                view.Dispatcher.BeginInvoke(() => view.Toast(text.Length > 200 ? text[..200] : text));
                break;
        }
    }

    public void Send(string method, JsonObject parameters)
    {
        RpcChannel? rpc;
        lock (_gate) rpc = _rpc;
        rpc?.SendAsync(RpcChannel.Notification(method, parameters))
            .ContinueWith(t => Log.Warn($"Plugin {Manifest.Id}: no se pudo enviar {method}"), TaskContinuationOptions.OnlyOnFaulted);
    }

    public void Add(IsolatedWidgetView view)
    {
        lock (_gate) _views[view.Instance] = view;
        if (Stopped) view.ShowStopped();
        else view.Attach();
    }

    public void Remove(IsolatedWidgetView view)
    {
        lock (_gate) _views.Remove(view.Instance);
        Send("dispose", new JsonObject { ["instance"] = view.Instance });
    }
}
