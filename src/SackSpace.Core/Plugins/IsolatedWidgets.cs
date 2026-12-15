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

/// <summary>
/// A widget that applies new options itself. Without it, an options change disposes the
/// widget and creates it again with the new Settings.
/// </summary>
public interface IIsolatedSettingsAware
{
    /// <summary>Context.Settings already holds the new options.</summary>
    void OnSettingsChanged();
}

/// <summary>The theme's colours and sizes as plugins see them (docs/diseno/widgets-v2.md, «initialize»).</summary>
public static class PluginTheme
{
    public static JsonObject Tokens(Themes.ResolvedTheme t) => new()
    {
        ["isDark"] = t.IsDark,
        ["material"] = t.Material,
        ["accent"] = t.Accent.ToHex(),
        ["foreground"] = t.Foreground.ToHex(),
        ["secondaryForeground"] = t.SecondaryForeground.ToHex(),
        ["glassTint"] = t.GlassTint.ToHex(),
        ["cornerRadius"] = t.CornerRadius,
        ["motion"] = t.Motion,
    };
}

/// <summary>The widget's side of the panel. Render and Save may be called from any thread.</summary>
public sealed class IsolatedContext(string instance, string surface, JsonObject settings, Action<string, JsonObject> send)
{
    /// <summary>The theme's tokens (PluginTheme): from «initialize», then from each «create».</summary>
    public JsonObject Theme { get; internal set; } = [];

    /// <summary>The panel can be seen. While false, a widget should not poll or redraw.</summary>
    public bool Visible { get; private set; } = true;
    public event Action<bool>? VisibleChanged;

    internal void SetVisible(bool visible)
    {
        if (Visible == visible) return;
        Visible = visible;
        VisibleChanged?.Invoke(visible);
    }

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
