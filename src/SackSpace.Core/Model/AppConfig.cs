using Loc = SackSpace.Core.Loc;
using System.Text.Json.Nodes;

namespace SackSpace.Core.Model;

/// <summary>
/// Everything the user sets up, saved as one JSON file (see ConfigStore).
/// Coordinates are DIPs relative to the top-left of a monitor's work area.
/// </summary>
public sealed class AppConfig
{
    /// <summary>Bumped when the shape changes in a way old files must be migrated from.</summary>
    public int SchemaVersion { get; set; } = CurrentSchema;

    /// <summary>2: the Dock section (docs/diseno/README.md, «Compatibilidad»).</summary>
    public const int CurrentSchema = 2;

    public GeneralSettings General { get; set; } = new();
    public AppearanceSettings Appearance { get; set; } = new();
    public List<Workspace> Workspaces { get; set; } = new();
    public string? ActiveWorkspaceId { get; set; }
    public Dictionary<string, DisplayState> Displays { get; set; } = new();
    public DockSettings Dock { get; set; } = new();

    [System.Text.Json.Serialization.JsonIgnore]
    public IEnumerable<Workspace> AllWorkspaces => Workspaces.Concat(Displays.Values.SelectMany(d => d.OwnWorkspaces ?? []));

    [System.Text.Json.Serialization.JsonIgnore]
    public IEnumerable<Workspace> CurrentWorkspaces => General.IndependentWorkspaces
        ? Displays.Values.SelectMany(d => d.OwnWorkspaces ?? []) : Workspaces;

    /// <summary>Action id (see HotkeyActions) → gesture such as "Ctrl+Alt+Space". Empty = off.</summary>
    public Dictionary<string, string> Hotkeys { get; set; } = new();

    /// <summary>Seconds played per game and day (see Widgets.PlayTime). Kept only on this PC's config.</summary>
    public System.Text.Json.Nodes.JsonObject PlayTime { get; set; } = new();

    [System.Text.Json.Serialization.JsonIgnore]
    public Workspace? ActiveWorkspace =>
        AllWorkspaces.FirstOrDefault(w => w.Id == ActiveWorkspaceId) ?? Workspaces.FirstOrDefault();
}

public sealed class DisplayState
{
    public string Name { get; set; } = "";
    public string? ActiveWorkspaceId { get; set; }
    public List<Workspace>? OwnWorkspaces { get; set; }
    public string? OwnActiveWorkspaceId { get; set; }
}

public sealed class GeneralSettings
{
    public bool StartWithWindows { get; set; }
    /// <summary>Off: only the primary monitor gets panels.</summary>
    public bool UseAllMonitors { get; set; } = true;
    public bool ShowWorkspaceBar { get; set; } = true;
    public bool IndependentWorkspaces { get; set; }
    public bool Animations { get; set; } = true;
    /// <summary>Stop the clocks and meters while a game or video runs full screen.</summary>
    public bool PauseInFullscreen { get; set; } = true;
    /// <summary>SackSpace draws the desktop icons (Windows' own are hidden) and each workspace shows its own.</summary>
    public bool DesktopIcons { get; set; }
    /// <summary>Holding a panel does not start edit mode (the pencil and the shortcut still do).</summary>
    public bool LockLayout { get; set; }
    /// <summary>A screen covered by a maximized window stops drawing its panels (nobody sees them).</summary>
    public bool RestBehindWindows { get; set; } = true;
    /// <summary>Once a day, ask GitHub whether a newer SackSpace was published.</summary>
    public bool CheckUpdates { get; set; } = true;
    /// <summary>Keep a list of the user's files (in the data folder) so the search finds them.</summary>
    public bool FileSearch { get; set; } = true;
    /// <summary>"auto" follows Windows; otherwise a code from Loc.Languages.</summary>
    public string Language { get; set; } = "auto";
    /// <summary>Folder names in &lt;data&gt;\plugins the user allowed to run.</summary>
    public List<string> Plugins { get; set; } = [];
    /// <summary>Isolated plugins (plugin.json) the user trusts to run inside SackSpace, without their own process.</summary>
    public List<string> InProcessPlugins { get; set; } = [];
}

public enum AccentMode
{
    /// <summary>Each workspace has its own colour.</summary>
    Workspace,
    /// <summary>Taken from the wallpaper, like Android's Material You.</summary>
    Wallpaper,
    /// <summary>The theme's own accent.</summary>
    Theme,
    Custom,
}

public sealed class AppearanceSettings
{
    public string ThemeId { get; set; } = "cristal-oscuro";
    public AccentMode AccentMode { get; set; } = AccentMode.Workspace;
    public string CustomAccent { get; set; } = "#7C9CFF";
    /// <summary>Overrides of the theme; null = the theme's value.</summary>
    public double? GlassOpacity { get; set; }
    public double? BlurRadius { get; set; }
    /// <summary>Blur per screen (monitor key), over BlurRadius; 0 = the wallpaper shows sharp.</summary>
    public Dictionary<string, double>? BlurByMonitor { get; set; }
    public double? CornerRadius { get; set; }
    /// <summary>Picture blurred behind the glass instead of each screen's wallpaper; null = automatic.</summary>
    public string? CustomWallpaper { get; set; }
    /// <summary>The panels let the live desktop show through, unblurred, instead of a blurred copy.</summary>
    public bool ClearGlass { get; set; }
}

public sealed class Workspace
{
    public string Id { get; set; } = NewId();
    public string Name { get; set; } = Loc.T("Espacio");
    /// <summary>Segoe Fluent Icons glyph, as text.</summary>
    public string Icon { get; set; } = Glyphs.Home;
    public string Accent { get; set; } = "#7C9CFF";
    public List<PanelState> Panels { get; set; } = new();
    /// <summary>Desktop icons shown here (paths, or "::{CLSID}" for Recycle Bin and the like); null = all of them.</summary>
    public List<string>? DesktopIcons { get; set; }
    /// <summary>"HH:mm": between these hours (on ScheduleDays, or every day) this workspace comes up by itself.</summary>
    public string? ScheduleFrom { get; set; }
    public string? ScheduleTo { get; set; }
    public List<DayOfWeek>? ScheduleDays { get; set; }
    /// <summary>Program names (without .exe) that bring this workspace up when they take the focus.</summary>
    public List<string>? Apps { get; set; }

    public static string NewId() => Guid.NewGuid().ToString("N")[..12];
}

/// <summary>One widget placed on a workspace.</summary>
public sealed class PanelState
{
    public string Id { get; set; } = Workspace.NewId();
    /// <summary>Widget id (see BuiltInWidgets).</summary>
    public string Widget { get; set; } = "";
    /// <summary>Stable monitor key; disconnected screens keep their panels until they return.</summary>
    public string Monitor { get; set; } = MonitorKeys.Primary;
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
    public bool Hidden { get; set; }
    /// <summary>Stacking order: the last panel moved stays on top.</summary>
    public int Z { get; set; }
    /// <summary>The widget's own data (note text, tasks, shortcuts, options).</summary>
    public JsonObject Settings { get; set; } = new();
    /// <summary>This panel's own glass colour ("#RRGGBB") and opacity; null = the theme's.</summary>
    public string? Tint { get; set; }
    public double? Opacity { get; set; }
    /// <summary>Hides the widget's title row (icon and name).</summary>
    public bool HideTitle { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public Rect Bounds
    {
        get => new(X, Y, Width, Height);
        set { X = value.X; Y = value.Y; Width = value.Width; Height = value.Height; }
    }
}

public static class MonitorKeys
{
    public const string Primary = "primary";
}
