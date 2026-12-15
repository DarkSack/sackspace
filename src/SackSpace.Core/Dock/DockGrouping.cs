namespace SackSpace.Core.Dock;

/// <summary>An open app window as the window tracker sees it.</summary>
/// <param name="Path">The exe; null when it could not be read (elevated apps).</param>
/// <param name="Aumid">The window's AppUserModelID; null when it has none.</param>
public sealed record OpenWindow(long Handle, string? Path, string? Aumid, string Title)
{
    /// <summary>How unpinned windows are grouped: AppUserModelID first, then the exe.</summary>
    public string Key => Aumid ?? Path ?? $"hwnd:{Handle}";

    /// <summary>What the window itself says its app is (System.AppUserModel.Relaunch*): two copies of one exe can differ only here.</summary>
    public Relaunch? Relaunch { get; init; }
}

/// <summary>How a window wants its app named, drawn and opened again. Any of them may be missing.</summary>
/// <param name="Name">Plain text; null for a resource reference.</param>
/// <param name="Icon">An icon file.</param>
/// <param name="Target">The exe to open, when the command is an exe and nothing more.</param>
public sealed record Relaunch(string? Name, string? Icon, string? Target)
{
    /// <summary>From the raw properties ("Name" or "@dll,-1"; "file.ico,0"; a command line).</summary>
    public static Relaunch? From(string? name, string? icon, string? command, Func<string, bool> exists)
    {
        name = string.IsNullOrWhiteSpace(name) || name.StartsWith('@') ? null : name.Trim();
        var comma = icon?.LastIndexOf(',') ?? -1;
        if (comma > 0) icon = icon![..comma];
        icon = icon?.Trim().Trim('"');
        if (icon is null || !icon.EndsWith(".ico", StringComparison.OrdinalIgnoreCase) || !exists(icon)) icon = null;
        var exe = command?.Trim().Trim('"');
        if (exe is null || !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !exists(exe)) exe = null;
        return name is null && icon is null && exe is null ? null : new Relaunch(name, icon, exe);
    }
}

/// <summary>A pinned app: an exe or shortcut path, and its AppUserModelID when it has one (Store apps).</summary>
public sealed record PinnedApp(string Name, string Target, string? Aumid = null);

/// <summary>One Dock icon: a pinned app (with or without windows) or the windows of one unpinned app.</summary>
public sealed record DockGroup(PinnedApp? Pinned, string Key, IReadOnlyList<OpenWindow> Windows);

/// <summary>
/// Puts each open window under its pinned app, or under a group of its own.
/// Matching order (docs/diseno/dock.md, «Identidad de una app»): AppUserModelID, then the exe path,
/// then the game folder that holds both the pinned exe and the window's exe.
/// </summary>
public static class DockGrouping
{
    public static IReadOnlyList<DockGroup> Group(IReadOnlyList<PinnedApp> pinned, IEnumerable<OpenWindow> windows, IEnumerable<string>? gameFolders = null)
    {
        var games = gameFolders?.Select(Folder).ToList() ?? [];
        var pinnedWindows = pinned.Select(_ => new List<OpenWindow>()).ToList();
        var others = new List<(string Key, List<OpenWindow> Windows)>();

        foreach (var w in windows)
        {
            var at = IndexOfPinned(pinned, w, games);
            if (at >= 0) { pinnedWindows[at].Add(w); continue; }
            var group = others.FindIndex(g => string.Equals(g.Key, w.Key, StringComparison.OrdinalIgnoreCase));
            if (group < 0) others.Add((w.Key, [w]));
            else others[group].Windows.Add(w);
        }

        return pinned.Select((p, i) => new DockGroup(p, p.Aumid ?? p.Target, pinnedWindows[i]))
            .Concat(others.Select(g => new DockGroup(null, g.Key, g.Windows)))
            .ToList();
    }

    private static int IndexOfPinned(IReadOnlyList<PinnedApp> pinned, OpenWindow w, List<string> games)
    {
        for (var i = 0; i < pinned.Count; i++)
            if (pinned[i].Aumid is { } id && string.Equals(id, w.Aumid, StringComparison.OrdinalIgnoreCase)) return i;
        if (w.Path is null) return -1;
        for (var i = 0; i < pinned.Count; i++)
            if (SamePath(pinned[i].Target, w.Path)) return i;
        var game = games.FirstOrDefault(g => Inside(w.Path, g));
        if (game is null) return -1;
        for (var i = 0; i < pinned.Count; i++)
            if (Inside(pinned[i].Target, game)) return i;
        return -1;
    }

    private static string Folder(string path) => Path.TrimEndingDirectorySeparator(Normalize(path)) + Path.DirectorySeparatorChar;

    private static bool Inside(string path, string folder) => Normalize(path).StartsWith(folder, StringComparison.OrdinalIgnoreCase);

    private static bool SamePath(string a, string b) => string.Equals(Normalize(a), Normalize(b), StringComparison.OrdinalIgnoreCase);

    private static string Normalize(string path)
    {
        try { return Path.GetFullPath(Environment.ExpandEnvironmentVariables(path)); }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { return path; }
    }
}

public static class HelperProcess
{
    /// <summary>
    /// True when a window's process is a helper of its parent app (Steam's «Steam Client WebHelper»,
    /// Electron or CEF helpers): its name says helper and it lives inside the parent's folder.
    /// Then the Dock names and groups the window as the parent.
    /// </summary>
    public static bool BelongsToParent(string childPath, string? childDescription, string? parentPath)
    {
        if (string.IsNullOrEmpty(parentPath)) return false;
        var name = Path.GetFileNameWithoutExtension(childPath);
        var helper = name.EndsWith("helper", StringComparison.OrdinalIgnoreCase)
            || (childDescription?.TrimEnd().EndsWith("Helper", StringComparison.OrdinalIgnoreCase) ?? false);
        var parentFolder = Path.GetDirectoryName(parentPath);
        return helper && parentFolder is { Length: > 3 }
            && childPath.StartsWith(parentFolder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
    }
}
