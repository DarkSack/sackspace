using System.Text.Json;
using SackSpace.Core.Storage;

namespace SackSpace.Core.Model;

/// <summary>Two saved layouts: a shared list, or each display's own list. Missing displays are never removed.</summary>
public static class ScreenWorkspaces
{
    public static List<Workspace> ForMonitor(AppConfig config, string monitor) => config.General.IndependentWorkspaces
        ? config.Displays.GetValueOrDefault(monitor)?.OwnWorkspaces ?? []
        : config.Workspaces;

    public static Workspace? Active(AppConfig config, string monitor)
    {
        var state = config.Displays.GetValueOrDefault(monitor);
        var id = config.General.IndependentWorkspaces ? state?.OwnActiveWorkspaceId : state?.ActiveWorkspaceId;
        var list = ForMonitor(config, monitor);
        return list.FirstOrDefault(w => w.Id == id) ?? list.FirstOrDefault();
    }

    public static bool Select(AppConfig config, string monitor, string id)
    {
        if (ForMonitor(config, monitor).All(w => w.Id != id)) return false;
        if (!config.Displays.TryGetValue(monitor, out var state)) config.Displays[monitor] = state = new DisplayState();
        if (config.General.IndependentWorkspaces) state.OwnActiveWorkspaceId = id;
        else state.ActiveWorkspaceId = id;
        return true;
    }

    /// <summary>How many panels of the current mode's lists live on this display.</summary>
    public static int PanelCount(AppConfig config, string monitor) =>
        ForMonitor(config, monitor).Sum(w => w.Panels.Count(p => p.Monitor == monitor));

    /// <summary>
    /// Moves a display's panels to another one, into free places. A shared list keeps each panel in its
    /// workspace; with separate lists it goes to the workspace of the same name, else to the active one.
    /// </summary>
    public static void BringPanels(AppConfig config, string from, string to, Rect area)
    {
        var targets = ForMonitor(config, to);
        if (from == to || Active(config, to) is not { } active) return;
        foreach (var source in ForMonitor(config, from))
        {
            var target = targets.FirstOrDefault(w => w == source) ?? targets.FirstOrDefault(w => w.Name == source.Name) ?? active;
            foreach (var panel in source.Panels.Where(p => p.Monitor == from).OrderBy(p => p.Z).ToList())
            {
                var there = target.Panels.Where(p => p.Monitor == to).ToList();
                var size = LayoutMath.Clamp(panel.Bounds, area);
                panel.Bounds = LayoutMath.FindFreeSpot(size.Width, size.Height, there.Where(p => !p.Hidden).Select(p => p.Bounds), area);
                panel.Z = there.Select(p => p.Z).DefaultIfEmpty(0).Max() + 1;
                panel.Monitor = to;
                if (target == source) continue;
                source.Panels.Remove(panel);
                target.Panels.Add(panel);
            }
        }
    }

    public static void Initialize(AppConfig config, string primary, IReadOnlyDictionary<string, string> connected)
    {
        // Bind legacy "primary" panels once, so unplugging that display cannot adopt another display's layout.
        foreach (var p in config.Workspaces.SelectMany(w => w.Panels).Where(p => p.Monitor == MonitorKeys.Primary)) p.Monitor = primary;
        foreach (var (key, name) in connected)
        {
            if (!config.Displays.TryGetValue(key, out var state))
                config.Displays[key] = state = new DisplayState { ActiveWorkspaceId = config.Workspaces.Any(w => w.Id == config.ActiveWorkspaceId) ? config.ActiveWorkspaceId : config.Workspaces[0].Id };
            state.Name = name;
        }
        if (config.General.IndependentWorkspaces)
            foreach (var (key, state) in config.Displays)
            {
                if (state.OwnWorkspaces is not null) continue;
                state.OwnWorkspaces = config.Workspaces.Select(ws =>
                {
                    var copy = JsonSerializer.Deserialize<Workspace>(JsonSerializer.Serialize(ws, ConfigStore.Json), ConfigStore.Json)!;
                    copy.Id = Workspace.NewId();
                    copy.Panels.RemoveAll(p => p.Monitor != key);
                    foreach (var p in copy.Panels) p.Id = Workspace.NewId();
                    if (key != primary) { copy.Apps = null; copy.ScheduleFrom = copy.ScheduleTo = null; copy.ScheduleDays = null; }
                    if (ws.Id == state.ActiveWorkspaceId) state.OwnActiveWorkspaceId = copy.Id;
                    return copy;
                }).ToList();
            }
        foreach (var state in config.Displays.Values)
        {
            if (config.Workspaces.All(w => w.Id != state.ActiveWorkspaceId)) state.ActiveWorkspaceId = config.Workspaces[0].Id;
            if (state.OwnWorkspaces is { Count: > 0 } own && own.All(w => w.Id != state.OwnActiveWorkspaceId)) state.OwnActiveWorkspaceId = own[0].Id;
        }
        config.ActiveWorkspaceId = Active(config, primary)?.Id ?? config.ActiveWorkspaceId;
    }
}
