using System.IO;
using System.IO.Pipes;
using System.Reflection;
using SackSpace.Core.Plugins;

namespace SackSpace;

/// <summary>
/// Entry point. "SackSpace.exe --plugin-host --plugin DIR --pipe NAME" is the isolated plugin
/// process (low integrity, in a job, see PluginSandbox): it never starts WPF. Being the same exe
/// means no second copy of the .NET runtime on disk.
/// </summary>
public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--plugin-host") return RunPluginHost(args);
        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }

    private static int RunPluginHost(string[] args)
    {
        string? Arg(string name)
        {
            var i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
        var folder = Arg("--plugin");
        var pipe = Arg("--pipe");
        if (folder is null || pipe is null) return 2;

        using var client = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous);
        try { client.Connect(5000); }
        catch (Exception) { return 3; }
        var rpc = new RpcChannel(client);

        List<IIsolatedWidgetFactory> factories = [];
        try
        {
            factories = PluginHostLoop.LoadFactories(folder);
        }
        catch (Exception ex)
        {
            // Told to SackSpace as a log line; initialize then answers with no widgets.
            rpc.SendAsync(RpcChannel.Notification("log", new() { ["text"] = $"{ex.GetType().Name}: {ex.Message}" })).Wait(2000);
        }

        try { new PluginHostLoop(rpc, factories).RunAsync().GetAwaiter().GetResult(); }
        catch (Exception) { return 1; }
        return 0;
    }
}
