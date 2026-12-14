using System.Text.Json;
using SackSpace.Core.Model;
using SackSpace.Core.Profiles;

namespace SackSpace.Tests;

public class DockSettingsTests
{
    [Fact]
    public void Normalize_clamps_values_and_drops_broken_entries()
    {
        var d = new DockSettings
        {
            Edge = "middle", HoverEffect = "spin", IconSize = 200, Spacing = -3, Magnification = 9,
            Items =
            [
                new DockEntry { Kind = DockKind.App },                              // no target: dropped
                new DockEntry { Kind = DockKind.Widget },                           // no widget: dropped
                new DockEntry { Kind = "boat", Target = "x.exe" },                  // unknown kind: dropped
                new DockEntry { Id = "a", Kind = DockKind.App, Target = "a.exe" },
                new DockEntry { Id = "a", Kind = DockKind.Widget, Widget = "clock", Zone = "up" },
            ],
        };
        d.Normalize();
        Assert.Equal("bottom", d.Edge);
        Assert.Equal("grow", d.HoverEffect);
        Assert.Equal(72, d.IconSize);
        Assert.Equal(0, d.Spacing);
        Assert.Equal(1.8, d.Magnification);
        Assert.Equal(2, d.Items.Count);
        Assert.NotEqual(d.Items[0].Id, d.Items[1].Id);
        Assert.Contains(d.Items[1].Zone, new[] { "left", "right" });
    }

    [Fact]
    public void Monitors_primary_all_or_a_list()
    {
        var d = new DockSettings();
        Assert.True(d.ShowsOn("A", true));
        Assert.False(d.ShowsOn("B", false));
        d.Monitors = "all";
        Assert.True(d.ShowsOn("B", false));
        d.Monitors = "A;B";
        Assert.Equal(["A", "B"], d.MonitorList);
        Assert.True(d.ShowsOn("B", false));
        Assert.False(d.ShowsOn("C", true));
    }

    [Fact]
    public void A_config_from_before_the_Dock_reads_with_it_off()
    {
        var c = JsonSerializer.Deserialize<AppConfig>("""{"schema":1}""", new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.False(c.Dock.Enabled);
    }

    [Fact]
    public void Remap_moves_the_Docks_screens_too()
    {
        var c = new AppConfig();
        c.Dock.Monitors = "A;B";
        ProfilePackage.Remap(c, new Dictionary<string, string> { ["A"] = "B" });
        Assert.Equal("B;B|perfil", c.Dock.Monitors);
    }
}
