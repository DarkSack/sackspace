using System.Text.Json.Nodes;
using SackSpace.Core.Widgets;

namespace SackSpace.Core.Plugins;

/// <summary>
/// What an isolated plugin implements: any public class with a parameterless constructor.
/// It runs in SackSpace's plugin process, never inside SackSpace itself.
/// </summary>
public interface IIsolatedWidgetFactory
{
    WidgetDescriptor Descriptor { get; }
    IIsolatedWidget Create(IsolatedContext context);
}

/// <summary>One widget on one panel. Dispose stops its timers.</summary>
public interface IIsolatedWidget : IDisposable
{
    /// <summary>A pill was clicked ("click"), a toggle changed ("toggle", "true"/"false") or Enter was pressed in an input ("input", its text).</summary>
    void OnEvent(string target, string kind, string? value) { }
}

/// <summary>The widget's side of the panel. Render and Save may be called from any thread.</summary>
public sealed class IsolatedContext(string instance, string surface, JsonObject settings, Action<string, JsonObject> send)
{
    public string Instance { get; } = instance;
    /// <summary>"panel" for now; "dock" and "popover" arrive with the Dock.</summary>
    public string Surface { get; } = surface;
    /// <summary>The panel's options and the widget's own data. Call Save after changing it.</summary>
    public JsonObject Settings { get; } = settings;

    /// <summary>Replaces what the panel shows. SackSpace draws at most 10 a second; the last one wins.</summary>
    public void Render(ViewNode view) =>
        send("render", new JsonObject { ["instance"] = Instance, ["view"] = System.Text.Json.JsonSerializer.SerializeToNode(view, Storage.ConfigStore.Json) });

    public void Save()
    {
        JsonNode copy;
        lock (Settings) copy = Settings.DeepClone();
        send("save", new JsonObject { ["instance"] = Instance, ["settings"] = copy });
    }

    /// <summary>A short message at the bottom of the screen.</summary>
    public void Toast(string text) => send("toast", new JsonObject { ["instance"] = Instance, ["text"] = text });

    /// <summary>A line in SackSpace's log.</summary>
    public void Log(string text) => send("log", new JsonObject { ["text"] = text });
}
