using System.Globalization;

namespace SackSpace.Core.Widgets;

/// <summary>What the gallery says about a widget and how it filters them (widgets-v2.md, «Galería»).</summary>
public static class WidgetGallery
{
    public static string CategoryName(WidgetCategory c) => c switch
    {
        WidgetCategory.System => Loc.T("Sistema"),
        WidgetCategory.Productivity => Loc.T("Productividad"),
        WidgetCategory.Media => Loc.T("Multimedia"),
        WidgetCategory.Network => Loc.T("Red"),
        WidgetCategory.Personalization => Loc.T("Personalización"),
        WidgetCategory.Entertainment => Loc.T("Entretenimiento"),
        _ => Loc.T("Integraciones"),
    };

    /// <summary>Short tags: where it can go, then what it reaches.</summary>
    public static IReadOnlyList<string> Tags(WidgetDescriptor d)
    {
        var tags = new List<string>();
        if (d.Surfaces.HasFlag(WidgetSurface.Dock)) tags.Add(Loc.T("Dock"));
        foreach (var (flag, name) in PermissionNames)
            if (d.Permissions.HasFlag(flag)) tags.Add(name());
        return tags;
    }

    private static readonly (WidgetPermission Flag, Func<string> Name)[] PermissionNames =
    [
        (WidgetPermission.Internet, () => Loc.T("Internet")),
        (WidgetPermission.LocalNetwork, () => Loc.T("Red local")),
        (WidgetPermission.Files, () => Loc.T("Archivos")),
        (WidgetPermission.Processes, () => Loc.T("Procesos")),
        (WidgetPermission.Clipboard, () => Loc.T("Portapapeles")),
        (WidgetPermission.Audio, () => Loc.T("Audio")),
        (WidgetPermission.Accounts, () => Loc.T("Cuentas")),
    ];

    /// <summary>In the category (null = all) and with the query in its name or description, ignoring case and accents.</summary>
    public static bool Matches(WidgetDescriptor d, WidgetCategory? category, string? query)
    {
        if (category is { } c && d.Category != c) return false;
        if (string.IsNullOrWhiteSpace(query)) return true;
        var q = query.Trim();
        var compare = CultureInfo.InvariantCulture.CompareInfo;
        const CompareOptions options = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
        return compare.IndexOf(d.Name, q, options) >= 0 || compare.IndexOf(d.Description, q, options) >= 0;
    }
}
