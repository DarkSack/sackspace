using System.IO.Pipes;
using System.Text.Json;
using System.Text.Json.Nodes;
using SackSpace.Core.Plugins;
using SackSpace.Core.Storage;
using SackSpace.Core.Widgets;

namespace SackSpace.Tests;

public class PluginHostTests
{
    private sealed class Counter : IIsolatedWidgetFactory
    {
        public WidgetDescriptor Descriptor { get; } = new("prueba.contador", "Contador", "", "", 200, 120, 100, 80, []) { Permissions = WidgetPermission.Internet };
        public IIsolatedWidget Create(IsolatedContext c) => new Widget(c);

        private sealed class Widget : IIsolatedWidget
        {
            private readonly IsolatedContext _c;
            public Widget(IsolatedContext c) { _c = c; Draw(); }
            private int Count => (int?)_c.Settings["n"] ?? 0;
            private void Draw() => _c.Render(ViewNode.Column(ViewNode.Label($"{Count}"), ViewNode.Pill("mas", "+1")));
            public void OnEvent(string target, string kind, string? value)
            {
                if (target != "mas") return;
                _c.Settings["n"] = Count + 1;
                _c.Save();
                Draw();
            }
            public void Dispose() { }
        }
    }

    private static (NamedPipeServerStream Server, NamedPipeClientStream Client) Pipes()
    {
        var name = "SackSpace.Test." + Guid.NewGuid().ToString("N");
        var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        var wait = server.WaitForConnectionAsync();
        client.Connect(2000);
        wait.Wait(2000);
        return (server, client);
    }

    private static async Task<JsonObject> Next(RpcChannel rpc, string method)
    {
        using var cts = new CancellationTokenSource(5000);
        while (await rpc.ReadAsync(cts.Token) is { } m)
            if ((string?)m["method"] == method || (method == "result" && m["result"] is not null)) return m;
        throw new EndOfStreamException();
    }

    [Fact]
    public async Task Initialize_create_event_and_save_round_trip()
    {
        var (server, client) = Pipes();
        using var host = new RpcChannel(server);
        var loop = new PluginHostLoop(new RpcChannel(client), [new Counter()]).RunAsync();

        await host.SendAsync(RpcChannel.Request(1, "initialize", new JsonObject { ["contract"] = 2 }));
        var init = await Next(host, "result");
        var d = init["result"]!["widgets"]![0].Deserialize<WidgetDescriptor>(ConfigStore.Json)!;
        Assert.Equal("prueba.contador", d.Id);
        Assert.Equal(WidgetPermission.Internet, d.Permissions);

        await host.SendAsync(RpcChannel.Notification("create", new JsonObject { ["instance"] = "i1", ["widget"] = "prueba.contador", ["settings"] = new JsonObject { ["n"] = 4 } }));
        var render = await Next(host, "render");
        var view = render["params"]!["view"].Deserialize<ViewNode>(ConfigStore.Json)!;
        Assert.Null(ViewNode.Validate(view));
        Assert.Equal("4", view.Children![0].Text);

        await host.SendAsync(RpcChannel.Notification("event", new JsonObject { ["instance"] = "i1", ["target"] = "mas", ["kind"] = "click" }));
        var save = await Next(host, "save");
        Assert.Equal(5, (int?)save["params"]!["settings"]!["n"]);

        server.Dispose();
        await loop.WaitAsync(TimeSpan.FromSeconds(5));
    }

    /// <summary>Draws its colour, its visibility and its options; counts how many times it was created.</summary>
    private sealed class Echo(bool aware) : IIsolatedWidgetFactory
    {
        public int Created;
        public WidgetDescriptor Descriptor { get; } = new("prueba.eco", "Eco", "", "", 200, 120, 100, 80, []);
        public IIsolatedWidget Create(IsolatedContext c) { Created++; return aware ? new Aware(c) : new Plain(c); }

        private class Plain : IIsolatedWidget
        {
            protected readonly IsolatedContext C;
            public Plain(IsolatedContext c) { C = c; c.VisibleChanged += _ => Draw(); Draw(); }
            protected void Draw() => C.Render(ViewNode.Label($"{(string?)C.Theme["accent"]} {C.Visible} {(string?)C.Settings["t"]}"));
            public void Dispose() { }
        }

        private sealed class Aware(IsolatedContext c) : Plain(c), IIsolatedSettingsAware
        {
            public void OnSettingsChanged() => Draw();
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Theme_visible_and_settings_reach_the_widget(bool aware)
    {
        var (server, client) = Pipes();
        using var host = new RpcChannel(server);
        var echo = new Echo(aware);
        var loop = new PluginHostLoop(new RpcChannel(client), [echo]).RunAsync();

        await host.SendAsync(RpcChannel.Request(1, "initialize", new JsonObject { ["contract"] = 2, ["theme"] = new JsonObject { ["accent"] = "#112233" } }));
        await Next(host, "result");
        await host.SendAsync(RpcChannel.Notification("create", new JsonObject { ["instance"] = "i1", ["widget"] = "prueba.eco", ["visible"] = false, ["settings"] = new JsonObject { ["t"] = "a" } }));
        Assert.Equal("#112233 False a", (string?)(await Next(host, "render"))["params"]!["view"]!["text"]);

        await host.SendAsync(RpcChannel.Notification("visible", new JsonObject { ["instance"] = "i1", ["visible"] = true }));
        Assert.Equal("#112233 True a", (string?)(await Next(host, "render"))["params"]!["view"]!["text"]);

        await host.SendAsync(RpcChannel.Notification("settingsChanged", new JsonObject { ["instance"] = "i1", ["settings"] = new JsonObject { ["t"] = "b" } }));
        Assert.Equal("#112233 True b", (string?)(await Next(host, "render"))["params"]!["view"]!["text"]);
        // Without IIsolatedSettingsAware the widget is created again; with it, only told.
        Assert.Equal(aware ? 1 : 2, echo.Created);

        server.Dispose();
        await loop.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Oversize_and_broken_messages_are_refused()
    {
        var big = new string('x', RpcChannel.MaxMessage + 10);
        using var writer = new RpcChannel(new MemoryStream());
        await Assert.ThrowsAsync<InvalidDataException>(() => writer.SendAsync(new JsonObject { ["t"] = big }));

        using var reader = new RpcChannel(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(big + "\n")));
        await Assert.ThrowsAsync<InvalidDataException>(() => reader.ReadAsync());

        using var broken = new RpcChannel(new MemoryStream("{roto\n"u8.ToArray()));
        await Assert.ThrowsAsync<InvalidDataException>(() => broken.ReadAsync());

        using var two = new RpcChannel(new MemoryStream("{\"a\":1}\n{\"a\":2}\n"u8.ToArray()));
        Assert.Equal(1, (int?)(await two.ReadAsync())!["a"]);
        Assert.Equal(2, (int?)(await two.ReadAsync())!["a"]);
        Assert.Null(await two.ReadAsync());
    }

    [Fact]
    public void Views_over_the_limits_are_refused()
    {
        Assert.Null(ViewNode.Validate(ViewNode.Column(ViewNode.Label("hola"), ViewNode.Bar(0.5), ViewNode.Toggle("t", "Algo", true))));
        Assert.NotNull(ViewNode.Validate(new ViewNode { Type = "script" }));
        Assert.NotNull(ViewNode.Validate(new ViewNode { Type = "text", Children = [ViewNode.Spacer()] }));
        Assert.NotNull(ViewNode.Validate(new ViewNode { Type = "image", Image = new string('A', ViewNode.MaxImageChars + 1) }));
        Assert.NotNull(ViewNode.Validate(ViewNode.Bar(double.NaN)));
        var deep = ViewNode.Spacer();
        for (var i = 0; i < ViewNode.MaxDepth; i++) deep = ViewNode.Column(deep);
        Assert.NotNull(ViewNode.Validate(deep));
        Assert.NotNull(ViewNode.Validate(ViewNode.Column(Enumerable.Range(0, ViewNode.MaxNodes).Select(_ => ViewNode.Spacer()).ToArray())));
    }

    private static string Folder(string json, string? dll = "Plugin.dll")
    {
        var dir = Directory.CreateTempSubdirectory("sackspace-plugin-").FullName;
        File.WriteAllText(Path.Combine(dir, "plugin.json"), json);
        if (dll is not null) File.WriteAllText(Path.Combine(dir, dll), "");
        return dir;
    }

    [Fact]
    public void Manifests_are_checked()
    {
        var ok = PluginManifest.Read(Folder("""{ "id": "autor.dias", "name": "Días", "contract": 2, "entry": "Plugin.dll", "permissions": ["Internet", "files"] }"""))!;
        Assert.True(ok.Isolated);
        Assert.Equal(WidgetPermission.Internet | WidgetPermission.Files, ok.PermissionFlags);
        Assert.False(PluginManifest.Read(Folder("""{ "id": "autor.dias", "contract": 1, "isolation": "inproc", "entry": "Plugin.dll" }"""))!.Isolated);

        Assert.Null(PluginManifest.Read(Directory.CreateTempSubdirectory().FullName));
        foreach (var bad in new[]
        {
            """{ "id": "Autor Malo", "contract": 2, "entry": "Plugin.dll" }""",
            """{ "id": "autor.dias", "contract": 2, "entry": "..\\Plugin.dll" }""",
            """{ "id": "autor.dias", "contract": 2, "entry": "Plugin.exe" }""",
            """{ "id": "autor.dias", "contract": 1, "entry": "Plugin.dll" }""",
            """{ "id": "autor.dias", "contract": 3, "entry": "Plugin.dll" }""",
            """{ "id": "autor.dias", "contract": 2, "isolation": "kernel", "entry": "Plugin.dll" }""",
            """{ "id": "autor.dias", "contract": 2, "entry": "Plugin.dll", "permissions": ["Root"] }""",
            """{ "id": "autor.dias", "contract": 2, "entry": "Plugin.dll", "permissions": ["None"] }""",
            "{ roto",
        })
            Assert.Throws<InvalidDataException>(() => PluginManifest.Read(Folder(bad)));
        Assert.Throws<InvalidDataException>(() => PluginManifest.Read(Folder("""{ "id": "autor.dias", "contract": 2, "entry": "Plugin.dll" }""", dll: null)));
    }
}
