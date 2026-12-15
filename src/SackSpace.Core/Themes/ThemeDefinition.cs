using System.Text.Json;
using System.Text.Json.Serialization;
using SackSpace.Core.Model;

namespace SackSpace.Core.Themes;

/// <summary>
/// A theme: the glass, text and accent colours plus blur and corners. Built-in ones
/// live in <see cref="BuiltInThemes"/>; more can be dropped as JSON files in the
/// themes folder (same property names, see docs/TEMAS.md).
/// </summary>
public sealed class ThemeDefinition
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public bool IsDark { get; set; } = true;
    public string Accent { get; set; } = "#7C9CFF";
    /// <summary>Colour laid over the blurred wallpaper inside each panel.</summary>
    public string GlassTint { get; set; } = "#141824";
    /// <summary>How strongly the tint covers the wallpaper, 0–1.</summary>
    public double GlassOpacity { get; set; } = 0.45;
    public double BlurRadius { get; set; } = 40;
    public double CornerRadius { get; set; } = 22;
    public string Foreground { get; set; } = "#F4F6FB";
    public string SecondaryForeground { get; set; } = "#AEB6C8";
    /// <summary>Panel outline; usually white or black at low opacity.</summary>
    public string Border { get; set; } = "#33FFFFFF";
    /// <summary>Shade behind the panels when they are brought to the front.</summary>
    public string Scrim { get; set; } = "#66000000";
    public string FontFamily { get; set; } = "Segoe UI Variable Display, Segoe UI";

    // ── Tema v2 (docs/diseno/liquid-glass.md): all optional ──

    /// <summary>"glass", "glass-night", "clear" or "solid"; null = glass (clear with Appearance.ClearGlass).</summary>
    public string? Material { get; set; }
    /// <summary>Lit edge: light at the top, dimmer at the bottom.</summary>
    public ThemeRim? Rim { get; set; }
    /// <summary>Shine on the top third, 0–0.4.</summary>
    public double? Highlight { get; set; }
    /// <summary>Strength of the panels' shadow, 0–0.6.</summary>
    public double? Shadow { get; set; }
    public ThemeDock? Dock { get; set; }
    /// <summary>"normal", "reducido" or "ninguno".</summary>
    public string? Motion { get; set; }

    public static readonly string[] Materials = ["glass", "glass-night", "clear", "solid"];
    public static readonly string[] Motions = ["normal", "reducido", "ninguno"];

    /// <summary>Problems that keep the theme from loading; empty when valid.</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(Id) || !Id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            errors.Add("id vacío o con caracteres no válidos (letras, números, '-' o '_').");
        if (string.IsNullOrWhiteSpace(Name)) errors.Add("name vacío.");
        foreach (var (name, value) in new[]
                 {
                     ("accent", Accent), ("glassTint", GlassTint), ("foreground", Foreground),
                     ("secondaryForeground", SecondaryForeground), ("border", Border), ("scrim", Scrim),
                 })
            if (!Argb.TryParse(value, out _)) errors.Add($"{name}: color no válido '{value}'.");
        if (GlassOpacity is < 0 or > 1) errors.Add("glassOpacity debe ir de 0 a 1.");
        if (BlurRadius is < 0 or > 120) errors.Add("blurRadius debe ir de 0 a 120.");
        if (CornerRadius is < 0 or > 48) errors.Add("cornerRadius debe ir de 0 a 48.");
        if (Material is not null && !Materials.Contains(Material)) errors.Add($"material: '{Material}' no existe (glass, glass-night, clear o solid).");
        if (Rim?.Top is { } top && !Argb.TryParse(top, out _)) errors.Add($"rim.top: color no válido '{top}'.");
        if (Rim?.Bottom is { } bottom && !Argb.TryParse(bottom, out _)) errors.Add($"rim.bottom: color no válido '{bottom}'.");
        if (Rim?.Width is < 0 or > 4) errors.Add("rim.width debe ir de 0 a 4.");
        if (Highlight is < 0 or > 0.4) errors.Add("highlight debe ir de 0 a 0,4.");
        if (Shadow is < 0 or > 0.6) errors.Add("shadow debe ir de 0 a 0,6.");
        if (Dock?.CornerRadius is < 0 or > 48) errors.Add("dock.cornerRadius debe ir de 0 a 48.");
        if (Dock?.TintBoost is < 0 or > 0.5) errors.Add("dock.tintBoost debe ir de 0 a 0,5.");
        if (Motion is not null && !Motions.Contains(Motion)) errors.Add($"motion: '{Motion}' no existe (normal, reducido o ninguno).");
        return errors;
    }
}

public sealed class ThemeRim
{
    public string? Top { get; set; }
    public string? Bottom { get; set; }
    public double? Width { get; set; }
}

public sealed class ThemeDock
{
    public double? CornerRadius { get; set; }
    public double? TintBoost { get; set; }
}

public static class BuiltInThemes
{
    public static IReadOnlyList<ThemeDefinition> All { get; } =
    [
        new() { Id = "cristal-oscuro", Name = "Cristal oscuro", Material = "glass", Rim = new() { Top = "#66FFFFFF", Bottom = "#26FFFFFF" } },
        new()
        {
            Id = "cristal-claro", Name = "Cristal claro", IsDark = false, Accent = "#3D5AFE",
            GlassTint = "#F5F7FC", GlassOpacity = 0.55, Foreground = "#141826", SecondaryForeground = "#4A5266",
            Border = "#66FFFFFF", Scrim = "#40FFFFFF", Material = "glass", Rim = new() { Top = "#B3FFFFFF", Bottom = "#4DFFFFFF" },
        },
        new()
        {
            Id = "medianoche", Name = "Medianoche", Accent = "#8AB4FF",
            GlassTint = "#05070D", GlassOpacity = 0.7, BlurRadius = 60, Border = "#22FFFFFF",
            Foreground = "#EEF2FF", SecondaryForeground = "#98A2BC", Scrim = "#99000000",
            Material = "glass-night", Rim = new() { Top = "#44FFFFFF", Bottom = "#14FFFFFF" },
        },
        new()
        {
            Id = "aurora", Name = "Aurora", Accent = "#5EEAD4",
            GlassTint = "#0E2A33", GlassOpacity = 0.4, BlurRadius = 50, CornerRadius = 26, Border = "#3D9CF5E6",
            Foreground = "#ECFEFF", SecondaryForeground = "#A5D8DD",
            Material = "glass", Rim = new() { Top = "#669CF5E6", Bottom = "#269CF5E6" },
        },
        new()
        {
            Id = "grafito", Name = "Grafito", Accent = "#FFB74D",
            GlassTint = "#1E1E1E", GlassOpacity = 0.6, BlurRadius = 30, CornerRadius = 14, Border = "#26FFFFFF",
            Foreground = "#F5F5F5", SecondaryForeground = "#B0B0B0",
            Material = "glass", Rim = new() { Top = "#40FFFFFF", Bottom = "#1AFFFFFF" },
        },
        new()
        {
            // Legibility first: an opaque surface whatever the wallpaper, strong text and edge.
            Id = "solido", Name = "Sólido", Accent = "#4DA3FF",
            GlassTint = "#16181D", GlassOpacity = 1, CornerRadius = 12, Border = "#80FFFFFF",
            Foreground = "#FFFFFF", SecondaryForeground = "#D0D4DC", Scrim = "#B3000000",
            Material = "solid", Highlight = 0, Shadow = 0.3, Motion = "reducido",
        },
        // ── Added for 0.6 ──
        new()
        {
            Id = "atardecer", Name = "Atardecer", Accent = "#FF8A65",
            GlassTint = "#2A1418", GlassOpacity = 0.5, BlurRadius = 50, CornerRadius = 24, Border = "#40FFB199",
            Foreground = "#FFF4EE", SecondaryForeground = "#E5B9A8",
            Material = "glass", Rim = new() { Top = "#80FFB199", Bottom = "#26FF8A65" }, Highlight = 0.22,
        },
        new()
        {
            Id = "bosque", Name = "Bosque", Accent = "#81C784",
            GlassTint = "#0F2016", GlassOpacity = 0.55, BlurRadius = 45, CornerRadius = 20, Border = "#3381C784",
            Foreground = "#F1F8F1", SecondaryForeground = "#A9C7AC",
            Material = "glass", Rim = new() { Top = "#5981C784", Bottom = "#1A81C784" },
        },
        new()
        {
            Id = "oceano", Name = "Océano", Accent = "#4FC3F7",
            GlassTint = "#0A1F33", GlassOpacity = 0.5, BlurRadius = 55, CornerRadius = 26, Border = "#334FC3F7",
            Foreground = "#EEF8FF", SecondaryForeground = "#9FC4DC",
            Material = "glass", Rim = new() { Top = "#664FC3F7", Bottom = "#1A4FC3F7" }, Highlight = 0.2,
        },
        new()
        {
            Id = "neon", Name = "Neón", Accent = "#FF4FD8",
            GlassTint = "#150A24", GlassOpacity = 0.62, BlurRadius = 40, CornerRadius = 18, Border = "#66FF4FD8",
            Foreground = "#FBF0FF", SecondaryForeground = "#C8A8E0", Scrim = "#99100018",
            Material = "glass-night", Rim = new() { Top = "#B3FF4FD8", Bottom = "#4D7C4DFF", Width = 1.5 }, Highlight = 0.12, Shadow = 0.35,
        },
        new()
        {
            Id = "rubi", Name = "Rubí", Accent = "#FF5370",
            GlassTint = "#24090F", GlassOpacity = 0.58, BlurRadius = 45, CornerRadius = 22, Border = "#40FF5370",
            Foreground = "#FFF0F2", SecondaryForeground = "#DDA5AF",
            Material = "glass", Rim = new() { Top = "#66FF8A9C", Bottom = "#1AFF5370" },
        },
        new()
        {
            Id = "cafe", Name = "Café", Accent = "#D7A86E",
            GlassTint = "#22170F", GlassOpacity = 0.6, BlurRadius = 35, CornerRadius = 16, Border = "#33D7A86E",
            Foreground = "#FBF3EA", SecondaryForeground = "#CDB79F",
            Material = "glass", Rim = new() { Top = "#4DD7A86E", Bottom = "#14D7A86E" }, Highlight = 0.1,
        },
        new()
        {
            Id = "sakura", Name = "Sakura", IsDark = false, Accent = "#E0457B",
            GlassTint = "#FFF1F5", GlassOpacity = 0.6, BlurRadius = 50, CornerRadius = 26, Border = "#80FFFFFF",
            Foreground = "#2A1520", SecondaryForeground = "#6B4A58", Scrim = "#40FFE4EC",
            Material = "glass", Rim = new() { Top = "#CCFFFFFF", Bottom = "#4DFFC9D9" }, Highlight = 0.25,
        },
        new()
        {
            Id = "arena", Name = "Arena", IsDark = false, Accent = "#C2703D",
            GlassTint = "#F7F0E4", GlassOpacity = 0.62, BlurRadius = 40, CornerRadius = 20, Border = "#80FFFFFF",
            Foreground = "#2B2118", SecondaryForeground = "#665544", Scrim = "#40FFF6E8",
            Material = "glass", Rim = new() { Top = "#B3FFFFFF", Bottom = "#40E8D5B5" },
        },
        new()
        {
            Id = "menta", Name = "Menta", IsDark = false, Accent = "#00897B",
            GlassTint = "#EEFAF6", GlassOpacity = 0.58, BlurRadius = 45, CornerRadius = 22, Border = "#80FFFFFF",
            Foreground = "#10251F", SecondaryForeground = "#46635A", Scrim = "#40E6FFF7",
            Material = "glass", Rim = new() { Top = "#CCFFFFFF", Bottom = "#4DB2E8DA" }, Highlight = 0.2,
        },
        new()
        {
            // For animated wallpapers (Wallpaper Engine, Lively): a light tint over the live desktop.
            Id = "transparente", Name = "Cristal transparente", Accent = "#9FB4FF",
            GlassTint = "#0C0F18", GlassOpacity = 0.32, CornerRadius = 22, Border = "#40FFFFFF",
            Foreground = "#FFFFFF", SecondaryForeground = "#D5DBEA",
            Material = "clear", Rim = new() { Top = "#80FFFFFF", Bottom = "#26FFFFFF" }, Shadow = 0,
        },
    ];
}

/// <summary>The built-in themes plus any valid JSON theme in a folder.</summary>
public sealed class ThemeCatalog
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public IReadOnlyList<ThemeDefinition> Themes { get; }

    /// <summary>"file: problem" for each theme file that was skipped.</summary>
    public IReadOnlyList<string> Errors { get; }

    public ThemeCatalog(string? folder)
    {
        var themes = BuiltInThemes.All.ToList();
        var errors = new List<string>();
        if (folder is not null && Directory.Exists(folder))
        {
            foreach (var file in Directory.GetFiles(folder, "*.json").Order(StringComparer.OrdinalIgnoreCase))
            {
                var name = Path.GetFileName(file);
                try
                {
                    var theme = JsonSerializer.Deserialize<ThemeDefinition>(File.ReadAllText(file), Options);
                    var problems = theme?.Validate() ?? ["vacío."];
                    if (problems.Count > 0) { errors.Add($"{name}: {problems[0]}"); continue; }
                    if (themes.Any(t => t.Id.Equals(theme!.Id, StringComparison.OrdinalIgnoreCase)))
                    {
                        errors.Add($"{name}: ya hay un tema con el id '{theme!.Id}'.");
                        continue;
                    }
                    themes.Add(theme!);
                }
                catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
                {
                    errors.Add($"{name}: {ex.Message}");
                }
            }
        }
        Themes = themes;
        Errors = errors;
    }

    public ThemeDefinition Get(string? id) =>
        Themes.FirstOrDefault(t => t.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) ?? Themes[0];
}

/// <summary>What Windows asks for: «Efectos de transparencia» off or contraste alto force the solid material.</summary>
public sealed record SystemLook(bool Transparency = true, bool HighContrast = false);

/// <summary>A theme with the user's overrides and the accent already decided.</summary>
public sealed record ResolvedTheme(
    ThemeDefinition Base,
    Argb Accent,
    Argb GlassTint,
    double GlassOpacity,
    double BlurRadius,
    double CornerRadius,
    Argb Foreground,
    Argb SecondaryForeground,
    Argb Border,
    Argb Scrim)
{
    public bool IsDark => Base.IsDark;

    /// <summary>The material in effect: the theme's, the user's clear glass, or solid for accessibility.</summary>
    public string Material { get; init; } = "glass";
    public Argb RimTop { get; init; }
    public Argb RimBottom { get; init; }
    public double RimWidth { get; init; } = 1;
    public double Highlight { get; init; }
    public double Shadow { get; init; } = 0.22;
    public double DockCornerRadius { get; init; }
    /// <summary>Opacity of the Dock's tint: level 1 of liquid-glass.md, never under 0.80.</summary>
    public double DockOpacity { get; init; } = 0.8;
    /// <summary>
    /// The tint over the Dock's live glass: as thin as the text allows with the worst window behind it
    /// (a white one for a dark theme, a black one for a light theme).
    /// </summary>
    public double DockGlassOpacity { get; init; } = 0.6;
    public string Motion { get; init; } = "normal";

    public static ResolvedTheme Resolve(ThemeDefinition theme, AppearanceSettings settings, string? workspaceAccent, Argb? wallpaperColor, SystemLook? systemLook = null)
    {
        var accent = settings.AccentMode switch
        {
            AccentMode.Wallpaper when wallpaperColor is { } w => ColorMath.AsAccent(w, theme.IsDark),
            AccentMode.Custom when Argb.TryParse(settings.CustomAccent, out var c) => c,
            AccentMode.Workspace when Argb.TryParse(workspaceAccent, out var ws) => ws,
            _ => Argb.Parse(theme.Accent),
        };
        var system = systemLook ?? new SystemLook();
        var material = theme.Material ?? "glass";
        if (settings.ClearGlass && material is "glass" or "glass-night") material = "clear";
        if (!system.Transparency || system.HighContrast) material = "solid";

        var opacity = Math.Clamp(settings.GlassOpacity ?? theme.GlassOpacity, 0, 1);
        opacity = material switch { "solid" => 1, "glass-night" => Math.Max(opacity, 0.6), _ => opacity };
        var border = Argb.Parse(theme.Border);
        var corner = Math.Clamp(settings.CornerRadius ?? theme.CornerRadius, 0, 48);
        // Without a rim: the border twice as bright on top. Without a highlight: today's shine.
        var top = theme.Rim?.Top is { } t && Argb.TryParse(t, out var rt) ? rt : border with { A = (byte)Math.Min(255, border.A * 2) };
        var bottom = theme.Rim?.Bottom is { } b && Argb.TryParse(b, out var rb) ? rb : border;
        return new ResolvedTheme(
            theme,
            accent,
            Argb.Parse(theme.GlassTint),
            opacity,
            Math.Clamp(settings.BlurRadius ?? theme.BlurRadius, 0, 120),
            corner,
            Argb.Parse(theme.Foreground),
            Argb.Parse(theme.SecondaryForeground),
            border,
            Argb.Parse(theme.Scrim))
        {
            Material = material,
            RimTop = top,
            RimBottom = bottom,
            RimWidth = Math.Clamp(theme.Rim?.Width ?? 1, 0, 4),
            Highlight = material == "solid" ? 0 : Math.Clamp(theme.Highlight ?? (theme.IsDark ? 0.10 : 0.27), 0, 0.4),
            Shadow = Math.Clamp(theme.Shadow ?? 0.22, 0, 0.6),
            DockCornerRadius = Math.Clamp(theme.Dock?.CornerRadius ?? corner + 4, 0, 48),
            DockOpacity = material == "solid" ? 1 : Math.Clamp(Math.Max(0.8, opacity + (theme.Dock?.TintBoost ?? 0.05)), 0, 1),
            DockGlassOpacity = material == "solid" ? 1 : Contrast.OpacityFor(
                theme.IsDark ? new Argb(255, 255, 255, 255) : new Argb(255, 0, 0, 0), Argb.Parse(theme.GlassTint), Argb.Parse(theme.Foreground), material == "glass-night" ? 0.6 : 0.4),
            Motion = theme.Motion ?? "normal",
        };
    }
}
