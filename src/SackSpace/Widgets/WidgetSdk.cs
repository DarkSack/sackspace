using System.Text.Json.Nodes;
using System.Windows;
using SackSpace.Core.Model;
using SackSpace.Core.Widgets;
using SackSpace.Services;
using SackSpace.Shell;

namespace SackSpace.Widgets;

/// <summary>
/// How a widget plugs in: a descriptor (name, icon, sizes, options) and a function that
/// builds its view. A view that subscribes to services implements IDisposable; it is
/// disposed when its panel leaves the screen (another workspace, removed, rebuilt).
/// </summary>
public interface IWidgetFactory
{
    WidgetDescriptor Descriptor { get; }
    FrameworkElement Create(WidgetContext context);
}

public sealed class WidgetFactory(WidgetDescriptor descriptor, Func<WidgetContext, FrameworkElement> create) : IWidgetFactory
{
    public WidgetDescriptor Descriptor { get; } = descriptor;
    public FrameworkElement Create(WidgetContext context) => create(context);
}

/// <summary>
/// The Dock's surfaces (docs/diseno/widgets-v2.md). A factory without it only offers Panel,
/// whatever its descriptor says.
/// </summary>
public interface IWidgetSurfaces
{
    /// <summary>As tall as a Dock icon and DockSlots icons wide.</summary>
    FrameworkElement CreateMini(WidgetContext context);
    /// <summary>The popover's view; null = the panel view at its default size.</summary>
    FrameworkElement? CreatePopover(WidgetContext context);
}

/// <summary>A built-in factory with a Dock mini view; the popover is the panel view.</summary>
public sealed class DockWidgetFactory(WidgetDescriptor descriptor, Func<WidgetContext, FrameworkElement> create, Func<WidgetContext, FrameworkElement> mini)
    : IWidgetFactory, IWidgetSurfaces
{
    public WidgetDescriptor Descriptor { get; } = descriptor;
    public FrameworkElement Create(WidgetContext context) => create(context);
    public FrameworkElement CreateMini(WidgetContext context) => mini(context);
    public FrameworkElement? CreatePopover(WidgetContext context) => null;
}

/// <summary>What a widget can reach: its own panel and data, the shared services and its screen.</summary>
public sealed class WidgetContext(PanelState panel, AppServices services, HostView host)
{
    public PanelState Panel { get; } = panel;
    public JsonObject Settings => Panel.Settings;
    public AppServices Services { get; } = services;
    public HostView Host { get; } = host;

    /// <summary>Pixels per DIP on this monitor, for crisp icons.</summary>
    public double Scale => Host.DpiScale;

    /// <summary>The widget changed its data: saved shortly.</summary>
    public void Save() => Services.Session.MarkDirty();

    public void Toast(string text) => Host.ShowSnackbar(text);

    /// <summary>Makes the panel this tall, and this wide if given (it stays inside the screen).</summary>
    public void Resize(double height, double? width = null) => Host.ResizePanel(Panel, height, width);

    /// <summary>Where this view shows: a panel, the Dock or the Dock's popover.</summary>
    public WidgetSurface Surface { get; init; } = WidgetSurface.Panel;

    /// <summary>Really seen: false while the Dock is hidden. Panels are disposed instead, so for them it stays true.</summary>
    public bool Visible { get; private set; } = true;
    public event Action<bool>? VisibleChanged;

    internal void SetVisible(bool visible)
    {
        if (visible == Visible) return;
        Visible = visible;
        VisibleChanged?.Invoke(visible);
    }

    /// <summary>Runs start now if visible and whenever it becomes visible, stop when it stops being so; the caller still stops on Dispose.</summary>
    public void WhileVisible(Action start, Action stop)
    {
        if (Visible) start();
        VisibleChanged += v => { if (v) start(); else stop(); };
    }
}

/// <summary>
/// A widget view that applies new options itself. Without it, an options change creates
/// the widget again.
/// </summary>
public interface ISettingsListener
{
    /// <summary>WidgetContext.Settings already holds the new options.</summary>
    void SettingsChanged();
}

public static class WidgetRegistry
{
    private static readonly Dictionary<string, IWidgetFactory> Factories = new();

    private static readonly Dictionary<string, string> Origins = new();

    /// <param name="from">For a plugin's widget: «plugin · author», shown in the gallery.</param>
    public static void Register(IWidgetFactory factory, string? from = null)
    {
        Factories[factory.Descriptor.Id] = factory;
        if (from is not null) Origins[factory.Descriptor.Id] = from;
    }

    /// <summary>Who made a plugin's widget; null for the built-in ones.</summary>
    public static string? Origin(string id) => Origins.GetValueOrDefault(id);

    public static IWidgetFactory? Find(string id) => Factories.GetValueOrDefault(id);

    /// <summary>Widgets that can go in the Dock: they say so and their factory has a mini view.</summary>
    public static IReadOnlyList<WidgetDescriptor> ForDock =>
        All.Where(d => d.Surfaces.HasFlag(WidgetSurface.Dock) && Find(d.Id) is IWidgetSurfaces).ToList();

    /// <summary>Registered widgets in the gallery's order.</summary>
    public static IReadOnlyList<WidgetDescriptor> All =>
        BuiltInWidgets.All.Where(d => Factories.ContainsKey(d.Id))
            .Concat(Factories.Values.Select(f => f.Descriptor).Where(d => BuiltInWidgets.Find(d.Id) is null))
            .ToList();

    public static void RegisterBuiltIns()
    {
        WidgetDescriptor D(string id) => BuiltInWidgets.Find(id)!;
        Register(new DockWidgetFactory(D(BuiltInWidgets.Clock), c => new ClockWidget(c), c => new DockMinis.Clock(c)));
        Register(new WidgetFactory(D(BuiltInWidgets.Calendar), c => new CalendarWidget(c)));
        Register(new WidgetFactory(D(BuiltInWidgets.Notes), c => new NotesWidget(c)));
        Register(new WidgetFactory(D(BuiltInWidgets.Tasks), c => new TasksWidget(c)));
        Register(new DockWidgetFactory(D(BuiltInWidgets.SystemMonitor), c => new SystemMonitorWidget(c), c => new DockMinis.Cpu(c)));
        Register(new DockWidgetFactory(D(BuiltInWidgets.Media), c => new MediaWidget(c), c => new DockMinis.Media(c)));
        Register(new WidgetFactory(D(BuiltInWidgets.Shortcuts), c => new ShortcutsWidget(c)));
        Register(new WidgetFactory(D(BuiltInWidgets.Disks), c => new DisksWidget(c)));
        Register(new WidgetFactory(D(BuiltInWidgets.Network), c => new NetworkWidget(c)));
        Register(new DockWidgetFactory(D(BuiltInWidgets.Weather), c => new WeatherWidget(c), c => new DockMinis.Weather(c)));
        Register(new DockWidgetFactory(D(BuiltInWidgets.Timer), c => new TimerWidget(c), c => new DockMinis.Timer(c)));
        Register(new WidgetFactory(D(BuiltInWidgets.Schedule), c => new ScheduleWidget(c)));
        Register(new WidgetFactory(D(BuiltInWidgets.Usage), c => new AiUsageWidget(c)));
        Register(new WidgetFactory(D(BuiltInWidgets.Storage), c => new StorageWidget(c)));
        Register(new WidgetFactory(D(BuiltInWidgets.Obs), c => new ObsWidget(c)));
        Register(new WidgetFactory(D(BuiltInWidgets.PlayTime), c => new PlayTimeWidget(c)));
        Register(new WidgetFactory(D(BuiltInWidgets.Twitch), c => new TwitchWidget(c)));
        Register(new WidgetFactory(D(BuiltInWidgets.Clipboard), c => new ClipboardWidget(c)));
        Register(new DockWidgetFactory(D(BuiltInWidgets.Battery), c => new BatteryWidget(c), c => new DockMinis.Poll(c, TimeSpan.FromMinutes(1), DockMinis.BatteryLine)));
        Register(new DockWidgetFactory(D(BuiltInWidgets.Volume), c => new VolumeWidget(c), c => new DockMinis.Poll(c, TimeSpan.FromSeconds(2), DockMinis.VolumeLine)));
        Register(new DockWidgetFactory(D(BuiltInWidgets.Connection), c => new ConnectionWidget(c), c => new DockMinis.Poll(c, TimeSpan.FromMinutes(1), DockMinis.ConnectionLine)));
        Register(new WidgetFactory(D(BuiltInWidgets.Calculator), c => new CalculatorWidget(c)));
        Register(new WidgetFactory(D(BuiltInWidgets.Reminders), c => new RemindersWidget(c)));
        Register(new WidgetFactory(D(BuiltInWidgets.Processes), c => new ProcessesWidget(c)));
        Register(new DockWidgetFactory(D(BuiltInWidgets.Gpu), c => new GpuWidget(c), c => new DockMinis.Poll(c, TimeSpan.FromSeconds(2), DockMinis.GpuLine)));
        Register(new WidgetFactory(D(BuiltInWidgets.Bluetooth), c => new BluetoothWidget(c)));
        Register(new WidgetFactory(D(BuiltInWidgets.News), c => new NewsWidget(c)));
        Register(new DockWidgetFactory(D(BuiltInWidgets.Dates), c => new DatesWidget(c), c => new DockMinis.Poll(c, TimeSpan.FromMinutes(10), () => DockMinis.DatesLine(c))));
    }
}
