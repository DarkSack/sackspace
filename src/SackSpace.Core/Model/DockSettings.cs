using System.Text.Json.Nodes;

namespace SackSpace.Core.Model;

/// <summary>The Dock: a floating bar with pinned apps, open apps and mini-widgets (docs/diseno/dock.md).</summary>
public sealed class DockSettings
{
    public bool Enabled { get; set; }
    /// <summary>"bottom", "left", "right" or "top".</summary>
    public string Edge { get; set; } = "bottom";
    /// <summary>"primary", "all", or monitor keys separated by ";".</summary>
    public string Monitors { get; set; } = "primary";
    public double IconSize { get; set; } = 48;
    public double Spacing { get; set; } = 8;
    /// <summary>"grow" (only the icon under the pointer), "magnify" (macOS style) or "none".</summary>
    public string HoverEffect { get; set; } = "grow";
    public double Magnification { get; set; } = 1.45;
    public bool AutoHide { get; set; }
    /// <summary>Hides when a window covers it.</summary>
    public bool IntelliHide { get; set; }
    /// <summary>Registers as an app bar so maximized windows stop short of it.</summary>
    public bool ReserveSpace { get; set; }
    /// <summary>Puts Windows' taskbar on auto-hide while SackSpace runs (restored on exit).</summary>
    public bool HideTaskbar { get; set; }
    public bool ShowRunning { get; set; } = true;
    public bool RunningOnThisMonitor { get; set; }
    public bool RunningOnThisDesktop { get; set; } = true;
    /// <summary>A saved file replaces this list; configs from before the Dock get the starting items.</summary>
    public List<DockEntry> Items { get; set; } = DefaultItems();

    public static readonly string[] Edges = ["bottom", "left", "right", "top"];
    public static readonly string[] HoverEffects = ["grow", "magnify", "none"];

    [System.Text.Json.Serialization.JsonIgnore]
    public bool Vertical => Edge is "left" or "right";

    /// <summary>Clamps what a hand-edited or older file may get wrong.</summary>
    public void Normalize()
    {
        if (!Edges.Contains(Edge)) Edge = "bottom";
        if (!HoverEffects.Contains(HoverEffect)) HoverEffect = "grow";
        if (string.IsNullOrWhiteSpace(Monitors)) Monitors = "primary";
        IconSize = Clamp(IconSize, 32, 72, 48);
        Spacing = Clamp(Spacing, 0, 24, 8);
        Magnification = Clamp(Magnification, 1.0, 1.8, 1.45);
        Items ??= [];
        Items.RemoveAll(i => i is null || !DockKind.All.Contains(i.Kind)
            || (i.Kind == DockKind.App && string.IsNullOrWhiteSpace(i.Target) && string.IsNullOrWhiteSpace(i.Aumid))
            || (i.Kind == DockKind.Widget && string.IsNullOrWhiteSpace(i.Widget)));
        var ids = new HashSet<string>();
        foreach (var i in Items)
        {
            if (string.IsNullOrWhiteSpace(i.Id) || !ids.Add(i.Id)) { i.Id = Workspace.NewId(); ids.Add(i.Id); }
            i.Settings ??= [];
            if (i.Zone is not ("left" or "right")) i.Zone = "left";
            i.Name ??= "";
        }
    }

    /// <summary>Whether the Dock shows on this monitor.</summary>
    public bool ShowsOn(string key, bool primary) => Monitors switch
    {
        "all" => true,
        "primary" => primary,
        _ => MonitorList.Contains(key) || (primary && MonitorList.Contains(MonitorKeys.Primary)),
    };

    /// <summary>The monitor keys when Monitors is a list; empty for "primary" and "all".</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string[] MonitorList => Monitors is "primary" or "all" ? [] : Monitors.Split(';', StringSplitOptions.RemoveEmptyEntries);

    private static double Clamp(double v, double min, double max, double fallback) =>
        double.IsFinite(v) ? Math.Clamp(v, min, max) : fallback;

    /// <summary>What a new Dock starts with: the clock, File Explorer and the search.</summary>
    public static List<DockEntry> DefaultItems() =>
    [
        new() { Kind = DockKind.Widget, Zone = "left", Widget = "clock" },
        // The full path: File Explorer's windows report it, and they group under this icon.
        new() { Kind = DockKind.App, Name = "Explorador de archivos", Target = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe") },
        new() { Kind = DockKind.Search },
    ];
}

/// <summary>The kinds of Dock entry.</summary>
public static class DockKind
{
    public const string App = "app", Widget = "widget", Separator = "separator", Search = "search";
    public static readonly string[] All = [App, Widget, Separator, Search];
}

/// <summary>One thing in the Dock: a pinned app, a mini-widget, a separator or the search.</summary>
public sealed class DockEntry
{
    public string Id { get; set; } = Workspace.NewId();
    public string Kind { get; set; } = DockKind.App;
    /// <summary>Widgets only: "left" or "right" of the apps.</summary>
    public string Zone { get; set; } = "left";
    /// <summary>Widgets only: the widget id.</summary>
    public string? Widget { get; set; }
    public JsonObject Settings { get; set; } = [];
    /// <summary>Apps only.</summary>
    public string Name { get; set; } = "";
    public string? Target { get; set; }
    public string? Aumid { get; set; }

    private PanelState? _panel;

    /// <summary>Widgets only: the same data as a panel, so the widget views and the timer service can use it. Shares Settings.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public PanelState AsPanel => _panel ??= new PanelState { Id = Id, Widget = Widget ?? "", Settings = Settings };
}
