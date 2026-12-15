using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using SackSpace.Core.Model;
using SackSpace.Core.Storage;

namespace SackSpace.Core.Profiles;

/// <summary>A screen as the profile saw it. Rectangle in physical pixels.</summary>
public sealed record ProfileMonitor(string Key, string Name, bool Primary, int X, int Y, int Width, int Height, double Scale);

/// <summary>perfil.json: what the profile is and where it came from.</summary>
public sealed class ProfileInfo
{
    public int Format { get; set; } = ProfilePackage.Format;
    public string Name { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;
    public string App { get; set; } = "";
    public int SchemaVersion { get; set; } = AppConfig.CurrentSchema;
    public List<ProfileMonitor> Monitors { get; set; } = [];
    /// <summary>Plugin ids only: the binaries never travel.</summary>
    public List<string> Plugins { get; set; } = [];
}

/// <summary>Everything a .sackspace file holds.</summary>
public sealed class ProfileContents
{
    public ProfileInfo Info { get; set; } = new();
    public AppConfig Config { get; set; } = new();
    /// <summary>File name (no folders) → theme JSON.</summary>
    public Dictionary<string, string> Themes { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>"jpg", "png"… and the picture behind the glass; null = none.</summary>
    public string? WallpaperExtension { get; set; }
    public byte[]? Wallpaper { get; set; }
}

/// <summary>
/// The .sackspace profile: a ZIP with perfil.json, config.json (without secrets or this
/// PC's own data), the custom theme in use and the custom wallpaper. See docs/diseno/perfiles.md.
/// </summary>
public static class ProfilePackage
{
    public const int Format = 1;
    public const long MaxTotalBytes = 50L * 1024 * 1024;
    public const long MaxWallpaperBytes = 20L * 1024 * 1024;
    public static readonly string[] WallpaperExtensions = ["jpg", "jpeg", "png", "bmp", "webp"];

    /// <summary>Widget options that point at this PC or hold its own data, by widget id.</summary>
    private static readonly Dictionary<string, string[]> MachineOptions = new()
    {
        ["aiusage"] = ["claude", "chatgpt"],
        ["storage"] = ["scan", "baseline", "open"],
        ["shortcuts"] = ["seenGames"],
    };

    /// <summary>A copy of the config fit to leave this PC.</summary>
    public static AppConfig Strip(AppConfig config, bool includePlayTime)
    {
        var copy = JsonSerializer.Deserialize<AppConfig>(ConfigStore.Serialize(config), ConfigStore.Json)!;
        if (!includePlayTime) copy.PlayTime = [];
        copy.Appearance.CustomWallpaper = null;
        copy.General.Plugins = [];
        copy.General.InProcessPlugins = [];
        foreach (var panel in copy.AllWorkspaces.SelectMany(w => w.Panels))
            if (MachineOptions.TryGetValue(panel.Widget, out var keys))
                foreach (var key in keys) panel.Settings.Remove(key);
        return copy;
    }

    public static void Write(Stream output, ProfileContents profile)
    {
        using var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
        Add(zip, "perfil.json", JsonSerializer.Serialize(profile.Info, ConfigStore.Json));
        Add(zip, "config.json", ConfigStore.Serialize(profile.Config));
        foreach (var (name, json) in profile.Themes)
            if (IsThemeName(name)) Add(zip, "themes/" + name, json);
        if (profile.Wallpaper is { Length: > 0 } picture && picture.Length <= MaxWallpaperBytes && IsWallpaperExtension(profile.WallpaperExtension))
        {
            using var s = zip.CreateEntry("wallpaper." + profile.WallpaperExtension!.ToLowerInvariant(), CompressionLevel.NoCompression).Open();
            s.Write(picture);
        }
    }

    /// <summary>Reads and checks a profile. Throws InvalidDataException with the reason (in Spanish, for the user).</summary>
    public static ProfileContents Read(Stream input)
    {
        ZipArchive zip;
        try { zip = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true); }
        catch (InvalidDataException) { throw new InvalidDataException("No es un perfil de SackSpace."); }
        using var _ = zip;

        var profile = new ProfileContents();
        string? info = null, config = null;
        long total = 0;
        foreach (var entry in zip.Entries)
        {
            if (entry.FullName.EndsWith('/')) continue;
            total += entry.Length;
            if (total > MaxTotalBytes) throw new InvalidDataException("El perfil pesa más de 50 MB.");
            var name = entry.FullName;
            if (name == "perfil.json") info = ReadText(entry);
            else if (name == "config.json") config = ReadText(entry);
            else if (name.StartsWith("themes/", StringComparison.Ordinal) && IsThemeName(name[7..])) profile.Themes[name[7..]] = ReadText(entry);
            else if (name.StartsWith("wallpaper.", StringComparison.Ordinal) && IsWallpaperExtension(name[10..]) && entry.Length <= MaxWallpaperBytes)
            {
                profile.WallpaperExtension = name[10..].ToLowerInvariant();
                profile.Wallpaper = ReadBytes(entry, MaxWallpaperBytes);
            }
            else throw new InvalidDataException($"El perfil trae un archivo que no se esperaba: {name}");
        }

        if (info is null || config is null) throw new InvalidDataException("No es un perfil de SackSpace.");
        try
        {
            profile.Info = JsonSerializer.Deserialize<ProfileInfo>(info, ConfigStore.Json) ?? throw new InvalidDataException("No es un perfil de SackSpace.");
        }
        catch (JsonException) { throw new InvalidDataException("No es un perfil de SackSpace."); }
        if (profile.Info.Format != Format) throw new InvalidDataException("Este perfil es de una versión de SackSpace que esta no entiende.");
        if (profile.Info.SchemaVersion > AppConfig.CurrentSchema) throw new InvalidDataException("Este perfil viene de una versión más nueva de SackSpace. Actualiza para importarlo.");
        profile.Info.Monitors ??= [];
        profile.Info.Plugins ??= [];
        profile.Config = ConfigStore.TryDeserialize(config) ?? throw new InvalidDataException("La configuración del perfil está dañada.");
        return profile;
    }

    /// <summary>
    /// Proposes where each screen of the profile goes on this PC: the same monitor key first,
    /// then main with main, then the rest by where they sit around the main one and by size.
    /// Profile screens left out are missing from the result.
    /// </summary>
    public static Dictionary<string, string> MapMonitors(IReadOnlyList<ProfileMonitor> from, IReadOnlyList<ProfileMonitor> to)
    {
        var map = new Dictionary<string, string>();
        var free = to.ToList();
        void Pair(ProfileMonitor a, ProfileMonitor b) { map[a.Key] = b.Key; free.Remove(b); }

        foreach (var a in from)
            if (free.FirstOrDefault(b => b.Key == a.Key) is { } same) Pair(a, same);
        if (from.FirstOrDefault(m => m.Primary) is { } fp && !map.ContainsKey(fp.Key) && free.FirstOrDefault(m => m.Primary) is { } tp) Pair(fp, tp);

        // Greedy by the closest place around the main screen; size breaks ties.
        var pending = from.Where(m => !map.ContainsKey(m.Key)).ToList();
        while (pending.Count > 0 && free.Count > 0)
        {
            var (a, b) = pending.SelectMany(a => free.Select(b => (a, b)))
                .MinBy(p => Distance(Offset(p.a, from), Offset(p.b, to)) * 10 + SizeGap(p.a, p.b));
            Pair(a, b);
            pending.Remove(a);
        }
        return map;
    }

    /// <summary>Moves panels, screen lists, per-screen blur and the Dock's screens from the profile's monitor keys to this PC's.</summary>
    public static void Remap(AppConfig config, IReadOnlyDictionary<string, string> map)
    {
        // A profile screen left out keeps its key; if this PC uses that key for another screen, rename it.
        var targets = map.Values.ToHashSet();
        var keys = config.Displays.Keys
            .Concat(config.AllWorkspaces.SelectMany(w => w.Panels).Select(p => p.Monitor))
            .Concat(config.Appearance.BlurByMonitor?.Keys ?? Enumerable.Empty<string>())
            .Concat(config.Dock.MonitorList)
            .Where(k => k != MonitorKeys.Primary).Distinct().ToList();
        var full = keys.ToDictionary(k => k, k => map.TryGetValue(k, out var to) ? to : targets.Contains(k) ? k + "|perfil" : k);

        string Key(string k) => full.TryGetValue(k, out var to) ? to : k;
        foreach (var panel in config.AllWorkspaces.SelectMany(w => w.Panels)) panel.Monitor = Key(panel.Monitor);
        config.Displays = config.Displays.ToDictionary(p => Key(p.Key), p => p.Value);
        if (config.Appearance.BlurByMonitor is { } blur)
            config.Appearance.BlurByMonitor = blur.ToDictionary(p => Key(p.Key), p => p.Value);
        if (config.Dock.MonitorList is { Length: > 0 } dockScreens) config.Dock.Monitors = string.Join(';', dockScreens.Select(Key));
    }

    private static (double X, double Y) Offset(ProfileMonitor m, IReadOnlyList<ProfileMonitor> all)
    {
        var main = all.FirstOrDefault(x => x.Primary) ?? all[0];
        return ((m.X + m.Width / 2.0 - (main.X + main.Width / 2.0)) / Math.Max(1, main.Width),
                (m.Y + m.Height / 2.0 - (main.Y + main.Height / 2.0)) / Math.Max(1, main.Height));
    }

    private static double Distance((double X, double Y) a, (double X, double Y) b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y);

    private static double SizeGap(ProfileMonitor a, ProfileMonitor b) =>
        Math.Abs(Math.Log((double)Math.Max(1, a.Width * a.Height) / Math.Max(1, b.Width * b.Height)));

    private static bool IsThemeName(string name) =>
        name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && name.Length > 5
        && name.IndexOfAny(['/', '\\', ':']) < 0 && !name.Contains("..") && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

    private static bool IsWallpaperExtension(string? ext) =>
        ext is not null && WallpaperExtensions.Contains(ext.ToLowerInvariant());

    private static void Add(ZipArchive zip, string name, string text)
    {
        using var w = new StreamWriter(zip.CreateEntry(name).Open());
        w.Write(text);
    }

    private static string ReadText(ZipArchiveEntry entry) =>
        System.Text.Encoding.UTF8.GetString(ReadBytes(entry, MaxTotalBytes));

    /// <summary>Stops at the limit even if the entry lies about its size.</summary>
    private static byte[] ReadBytes(ZipArchiveEntry entry, long limit)
    {
        using var s = entry.Open();
        using var ms = new MemoryStream();
        var buffer = new byte[81920];
        int n;
        while ((n = s.Read(buffer)) > 0)
        {
            if (ms.Length + n > limit) throw new InvalidDataException("El perfil pesa más de lo permitido.");
            ms.Write(buffer, 0, n);
        }
        return ms.ToArray();
    }
}
