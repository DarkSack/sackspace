using System.IO.Compression;
using System.Text.Json.Nodes;
using SackSpace.Core.Model;
using SackSpace.Core.Profiles;

namespace SackSpace.Tests;

public class ProfilePackageTests
{
    private static AppConfig Sample()
    {
        var c = new AppConfig
        {
            Workspaces =
            [
                new Workspace
                {
                    Id = "one", Name = "Uno",
                    Panels =
                    [
                        new PanelState { Widget = "aiusage", Monitor = "A", Width = 316, Height = 420, Settings = new JsonObject { ["claude"] = "X=C:\\secreto", ["title"] = "IA" } },
                        new PanelState { Widget = "storage", Monitor = "B", Width = 400, Height = 400, Settings = new JsonObject { ["scan"] = "{}", ["extra"] = "Juegos=D:\\JUEGOS" } },
                        new PanelState { Widget = "notes", Monitor = MonitorKeys.Primary, Width = 320, Height = 200, Settings = new JsonObject { ["text"] = "hola" } },
                    ],
                },
            ],
            Displays = { ["A"] = new DisplayState { Name = "Principal" }, ["B"] = new DisplayState { Name = "Izquierda" } },
        };
        c.Appearance.CustomWallpaper = "C:\\fondo.png";
        c.Appearance.BlurByMonitor = new() { ["B"] = 0 };
        c.General.Plugins = ["peligroso"];
        c.PlayTime["juego"] = new JsonObject { ["2026-12-14"] = 3600 };
        return c;
    }

    [Fact]
    public void Strip_removes_secrets_and_this_pcs_data_but_keeps_the_original()
    {
        var original = Sample();
        var c = ProfilePackage.Strip(original, includePlayTime: false);
        var panels = c.Workspaces[0].Panels;
        Assert.False(panels[0].Settings.ContainsKey("claude"));
        Assert.Equal("IA", (string?)panels[0].Settings["title"]);
        Assert.False(panels[1].Settings.ContainsKey("scan"));
        Assert.True(panels[1].Settings.ContainsKey("extra"));
        Assert.Empty(c.PlayTime);
        Assert.Empty(c.General.Plugins);
        Assert.Null(c.Appearance.CustomWallpaper);
        Assert.True(original.Workspaces[0].Panels[0].Settings.ContainsKey("claude"));
        Assert.NotEmpty(ProfilePackage.Strip(original, includePlayTime: true).PlayTime);
    }

    [Fact]
    public void A_written_profile_reads_back()
    {
        var profile = new ProfileContents
        {
            Info = new ProfileInfo { Name = "Casa", App = "0.6.0", Monitors = [new("A", "Principal", true, 0, 0, 1920, 1080, 1.25)], Plugins = ["autor.dias"] },
            Config = ProfilePackage.Strip(Sample(), false),
            Themes = { ["mio.json"] = "{\"id\":\"mio\"}" },
            WallpaperExtension = "png",
            Wallpaper = [1, 2, 3],
        };
        using var ms = new MemoryStream();
        ProfilePackage.Write(ms, profile);
        ms.Position = 0;

        var back = ProfilePackage.Read(ms);
        Assert.Equal("Casa", back.Info.Name);
        Assert.Single(back.Info.Monitors);
        Assert.Equal(["autor.dias"], back.Info.Plugins);
        Assert.Equal("{\"id\":\"mio\"}", back.Themes["mio.json"]);
        Assert.Equal("png", back.WallpaperExtension);
        Assert.Equal(new byte[] { 1, 2, 3 }, back.Wallpaper);
        Assert.Equal("hola", (string?)back.Config.Workspaces[0].Panels[2].Settings["text"]);
    }

    private static MemoryStream Zip(params (string Name, string Text)[] entries)
    {
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (name, text) in entries)
                using (var w = new StreamWriter(zip.CreateEntry(name).Open())) w.Write(text);
        ms.Position = 0;
        return ms;
    }

    private const string Info = "{\"format\":1,\"schemaVersion\":1}";
    private const string Config = "{\"workspaces\":[{\"name\":\"Uno\"}]}";

    [Theory]
    [InlineData("../config.json")]
    [InlineData("themes/../../x.json")]
    [InlineData("plugins/x.dll")]
    [InlineData("wallpaper.exe")]
    public void Unknown_or_escaping_paths_are_refused(string path)
    {
        using var ms = Zip(("perfil.json", Info), ("config.json", Config), (path, "x"));
        Assert.Throws<InvalidDataException>(() => ProfilePackage.Read(ms));
    }

    [Fact]
    public void Newer_schema_wrong_format_and_plain_files_are_refused()
    {
        using (var ms = Zip(("perfil.json", "{\"format\":1,\"schemaVersion\":99}"), ("config.json", Config)))
            Assert.Throws<InvalidDataException>(() => ProfilePackage.Read(ms));
        using (var ms = Zip(("perfil.json", "{\"format\":2,\"schemaVersion\":1}"), ("config.json", Config)))
            Assert.Throws<InvalidDataException>(() => ProfilePackage.Read(ms));
        using (var ms = Zip(("config.json", Config)))
            Assert.Throws<InvalidDataException>(() => ProfilePackage.Read(ms));
        using (var ms = new MemoryStream("{}"u8.ToArray()))
            Assert.Throws<InvalidDataException>(() => ProfilePackage.Read(ms));
        using (var ok = Zip(("perfil.json", Info), ("config.json", Config)))
            Assert.Equal("Uno", ProfilePackage.Read(ok).Config.Workspaces[0].Name);
    }

    private static ProfileMonitor M(string key, bool primary, int x, int y = 0, int w = 1920, int h = 1080) => new(key, key, primary, x, y, w, h, 1);

    [Fact]
    public void Monitors_match_by_key_then_main_then_position()
    {
        // Same PC: every key matches.
        var same = ProfilePackage.MapMonitors([M("A", true, 0), M("B", false, -1360)], [M("A", true, 0), M("B", false, -1360)]);
        Assert.Equal("A", same["A"]);
        Assert.Equal("B", same["B"]);

        // Another PC: main with main, the left one with the left one even if the list is in another order.
        var from = new[] { M("A", true, 0), M("R", false, 1920), M("L", false, -1360, 0, 1360, 768) };
        var to = new[] { M("x", false, -1280, 0, 1280, 800), M("y", true, 0), M("z", false, 2560, 0, 2560, 1440) };
        var map = ProfilePackage.MapMonitors(from, to);
        Assert.Equal("y", map["A"]);
        Assert.Equal("x", map["L"]);
        Assert.Equal("z", map["R"]);

        // Fewer screens here: the extra one is left out.
        var fewer = ProfilePackage.MapMonitors(from, [M("y", true, 0)]);
        Assert.Single(fewer);
        Assert.Equal("y", fewer["A"]);
    }

    [Fact]
    public void Remap_moves_panels_lists_and_blur_and_keeps_left_out_screens_apart()
    {
        var c = Sample();
        // This PC calls its main screen "B"; the profile's "B" is left out.
        ProfilePackage.Remap(c, new Dictionary<string, string> { ["A"] = "B" });
        var panels = c.Workspaces[0].Panels;
        Assert.Equal("B", panels[0].Monitor);
        Assert.Equal("B|perfil", panels[1].Monitor);
        Assert.Equal(MonitorKeys.Primary, panels[2].Monitor);
        Assert.Equal("Principal", c.Displays["B"].Name);
        Assert.Equal("Izquierda", c.Displays["B|perfil"].Name);
        Assert.Equal(0, c.Appearance.BlurByMonitor!["B|perfil"]);
    }
}
