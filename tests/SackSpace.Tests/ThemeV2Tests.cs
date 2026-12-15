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
