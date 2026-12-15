using SackSpace.Core.Model;
using SackSpace.Core.Themes;

namespace SackSpace.Tests;

public class ThemeV2Tests
{
    private static ThemeDefinition Dark() => BuiltInThemes.All.First(t => t.Id == "cristal-oscuro");

    [Fact]
    public void Built_in_themes_are_valid_and_include_Solid()
    {
        Assert.All(BuiltInThemes.All, t => Assert.Empty(t.Validate()));
        Assert.Equal("solid", BuiltInThemes.All.Single(t => t.Id == "solido").Material);
    }

    [Fact]
    public void Dock_text_reads_on_live_glass_over_any_window()
    {
        Assert.All(BuiltInThemes.All, t =>
        {
            var r = ResolvedTheme.Resolve(t, new AppearanceSettings(), null, null);
            foreach (var behind in new[] { Argb.Parse("#FFFFFF"), Argb.Parse("#000000") })
                Assert.True(Contrast.Ratio(Contrast.Over(behind, r.GlassTint, r.DockGlassOpacity), r.Foreground) >= 4.4, $"{t.Id}: {r.DockGlassOpacity}");
        });
    }

    [Fact]
    public void Bad_v2_fields_are_refused()
    {
        var t = new ThemeDefinition
        {
            Id = "x", Name = "X", Material = "metal", Highlight = 0.9, Shadow = -1, Motion = "rápido",
            Rim = new() { Top = "rojo", Width = 9 }, Dock = new() { TintBoost = 2 },
        };
        Assert.Equal(7, t.Validate().Count);
    }

    [Fact]
    public void Windows_without_transparency_or_with_high_contrast_forces_solid()
    {
        var a = new AppearanceSettings();
        Assert.Equal("glass", ResolvedTheme.Resolve(Dark(), a, null, null).Material);
        var off = ResolvedTheme.Resolve(Dark(), a, null, null, new SystemLook(Transparency: false));
        Assert.Equal("solid", off.Material);
        Assert.Equal(1, off.GlassOpacity);
        Assert.Equal(0, off.Highlight);
        Assert.Equal("solid", ResolvedTheme.Resolve(Dark(), a, null, null, new SystemLook(HighContrast: true)).Material);
    }

    [Fact]
    public void Clear_glass_setting_turns_glass_into_clear_but_not_solid()
    {
        var a = new AppearanceSettings { ClearGlass = true };
        Assert.Equal("clear", ResolvedTheme.Resolve(Dark(), a, null, null).Material);
        Assert.Equal("solid", ResolvedTheme.Resolve(BuiltInThemes.All.Single(t => t.Id == "solido"), a, null, null).Material);
    }

    [Fact]
    public void Defaults_fill_what_a_v1_theme_lacks()
    {
        var v1 = new ThemeDefinition { Id = "v1", Name = "V1", Border = "#33FFFFFF", GlassOpacity = 0.3, CornerRadius = 20 };
        var r = ResolvedTheme.Resolve(v1, new AppearanceSettings(), null, null);
        Assert.Equal(0x66, r.RimTop.A);          // border twice as bright on top
        Assert.Equal(0x33, r.RimBottom.A);
        Assert.Equal(24, r.DockCornerRadius);    // corners + 4
        Assert.Equal(0.8, r.DockOpacity);        // never under 0.80
        Assert.Equal("normal", r.Motion);

        var night = new ThemeDefinition { Id = "n", Name = "N", Material = "glass-night", GlassOpacity = 0.3 };
        Assert.Equal(0.6, ResolvedTheme.Resolve(night, new AppearanceSettings(), null, null).GlassOpacity);
    }
}

public class ContrastTests
{
    private static readonly SackSpace.Core.Themes.Argb White = new(255, 255, 255, 255), Black = new(255, 0, 0, 0), Dark = new(255, 16, 19, 26);

    [Fact]
    public void Ratio_matches_wcag() => Assert.Equal(21, SackSpace.Core.Themes.Contrast.Ratio(White, Black), 1);

    [Fact]
    public void Opacity_rises_only_over_bright_backdrops()
    {
        // Dark glass at 0.45 with white text: already fine over a dark wallpaper, raised over a white one.
        Assert.Equal(0.45, SackSpace.Core.Themes.Contrast.OpacityFor(Dark, Dark, White, 0.45));
        var raised = SackSpace.Core.Themes.Contrast.OpacityFor(White, Dark, White, 0.45);
        Assert.InRange(raised, 0.46, 0.95);
        Assert.True(SackSpace.Core.Themes.Contrast.Ratio(SackSpace.Core.Themes.Contrast.Over(White, Dark, raised), White) >= 4.5);
        // A tint as light as the text can never get there: capped, never above the cap.
        Assert.Equal(0.95, SackSpace.Core.Themes.Contrast.OpacityFor(White, White, White, 0.45));
    }
}

public class BuiltInThemeTests
{
    [Fact]
    public void Every_theme_is_valid_unique_and_its_text_reads_on_its_own_tint()
    {
        var all = SackSpace.Core.Themes.BuiltInThemes.All;
        Assert.Equal(all.Count, all.Select(t => t.Id).Distinct().Count());
        foreach (var t in all)
        {
            Assert.Empty(t.Validate());
            Assert.True(SackSpace.Core.Themes.Argb.TryParse(t.GlassTint, out var tint));
            Assert.True(SackSpace.Core.Themes.Argb.TryParse(t.Foreground, out var fg));
            Assert.True(SackSpace.Core.Themes.Argb.TryParse(t.SecondaryForeground, out var fg2));
            var solid = tint with { A = 255 };
            Assert.True(SackSpace.Core.Themes.Contrast.Ratio(solid, fg) >= 7, $"{t.Id}: texto {SackSpace.Core.Themes.Contrast.Ratio(solid, fg):0.0}");
            Assert.True(SackSpace.Core.Themes.Contrast.Ratio(solid, fg2) >= 4.5, $"{t.Id}: secundario {SackSpace.Core.Themes.Contrast.Ratio(solid, fg2):0.0}");
        }
    }
}
