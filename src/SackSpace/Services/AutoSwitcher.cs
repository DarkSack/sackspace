using SackSpace.Core.Model;
using SackSpace.Interop;

namespace SackSpace.Services;

/// <summary>
/// Brings a workspace up by itself: when its hours begin, or when one of its programs
/// comes to the front. Only on a change (a new slot, an app of other workspaces), so
/// switching by hand afterwards sticks. A program can belong to several workspaces:
/// if the one shown is among them nothing moves; otherwise the first of them comes up.
/// </summary>
public sealed class AutoSwitcher
{
    private readonly AppServices _s;
    private readonly Dictionary<string, string?> _lastScheduled = [], _lastApp = [];

    public AutoSwitcher(AppServices services)
    {
        _s = services;
        _s.Clock.Minute += OnMinute;
        _s.Governor.Foreground += OnForeground;
        OnMinute(DateTime.Now); // starting inside working hours opens the right workspace
    }

    private IEnumerable<MonitorInfo> Displays => _s.Session.Config.General.IndependentWorkspaces ? _s.Hosts.Monitors : _s.Hosts.Monitors.Take(1);

    private void OnMinute(DateTime now)
    {
        foreach (var m in Displays)
        {
            var ws = AutoSwitch.Scheduled(_s.Hosts.WorkspacesOn(m.Key), now);
            if (ws?.Id == _lastScheduled.GetValueOrDefault(m.Key)) continue;
            _lastScheduled[m.Key] = ws?.Id;
            if (ws is not null) Switch(ws, m.Key, "horario");
        }
    }

    private void OnForeground(IntPtr hwnd)
    {
        if (!Displays.Any(m => _s.Hosts.WorkspacesOn(m.Key).Any(w => w.Apps is { Count: > 0 }))) return;
        Native.GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == 0 || pid == Environment.ProcessId) return;
        var path = Native.ProcessPath(pid);
        if (path is null) return; // gone already, or a protected process
        foreach (var m in Displays)
        {
            var matches = AutoSwitch.ForApp(_s.Hosts.WorkspacesOn(m.Key), path, path);
            var key = string.Join(",", matches.Select(w => w.Id));
            if (key == _lastApp.GetValueOrDefault(m.Key)) continue;
            _lastApp[m.Key] = key;
            if (matches.Count == 0 || matches.Any(w => w.Id == _s.Hosts.WorkspaceOn(m.Key)?.Id)) continue;
            Switch(matches[0], m.Key, System.IO.Path.GetFileName(path));
        }
    }

    private void Switch(Workspace ws, string monitor, string why)
    {
        if (ws.Id == _s.Hosts.WorkspaceOn(monitor)?.Id || _s.Hosts.IsEditing) return;
        Log.Info($"Espacio automático: {ws.Name} ({why})");
        _s.Hosts.SwitchTo(ws.Id, monitor);
    }
}
