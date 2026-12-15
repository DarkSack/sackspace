using SackSpace.Core.Dock;
using SackSpace.Core.Widgets;

namespace SackSpace.Tests;

public class DockGroupingTests
{
    private static readonly PinnedApp Explorer = new("Explorador", @"C:\Windows\explorer.exe");
    private static readonly PinnedApp Calculator = new("Calculadora", @"C:\Program Files\WindowsApps\calc.exe", "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App");
    private static readonly PinnedApp Game = new("Juego", @"D:\Steam\steamapps\common\Juego\Launcher.exe");

    [Fact]
    public void Windows_go_under_their_pinned_app_by_id_path_or_game_folder()
    {
        var groups = DockGrouping.Group([Explorer, Calculator, Game],
        [
            new(1, @"c:\windows\EXPLORER.EXE", null, "Descargas"),
            new(2, @"C:\Windows\System32\ApplicationFrameHost.exe", "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", "Calculadora"),
            new(3, @"D:\Steam\steamapps\common\Juego\bin\Juego-Win64.exe", null, "Juego"),
            new(4, @"C:\Windows\explorer.exe", null, "Documentos"),
        ], [@"D:\Steam\steamapps\common\Juego"]);

        Assert.Equal(3, groups.Count);
        Assert.Equal([1L, 4L], groups[0].Windows.Select(w => w.Handle));
        Assert.Equal(2, Assert.Single(groups[1].Windows).Handle);
        Assert.Equal(3, Assert.Single(groups[2].Windows).Handle);
    }

    [Fact]
    public void Unpinned_windows_group_by_app_id_then_exe_and_pinned_apps_stay_first_without_windows()
    {
        var groups = DockGrouping.Group([Explorer],
        [
            new(10, @"C:\Brave\brave.exe", "Brave", "Uno"),
            new(11, @"C:\Code\Code.exe", null, "Proyecto"),
            new(12, @"C:\Brave\brave.exe", "Brave", "Dos"),
            new(13, null, null, "Elevada"),
        ]);

        Assert.Same(Explorer, groups[0].Pinned);
        Assert.Empty(groups[0].Windows);
        Assert.Equal(["Brave", @"C:\Code\Code.exe", "hwnd:13"], groups.Skip(1).Select(g => g.Key));
        Assert.Equal([10L, 12L], groups[1].Windows.Select(w => w.Handle));
    }

    [Fact]
    public void A_folder_name_prefix_is_not_the_same_game()
    {
        var groups = DockGrouping.Group([Game], [new(5, @"D:\Steam\steamapps\common\Juego2\Juego2.exe", null, "Otro")],
            [@"D:\Steam\steamapps\common\Juego", @"D:\Steam\steamapps\common\Juego2"]);

        Assert.Empty(groups[0].Windows);
        Assert.Single(groups[1].Windows);
    }

    [Fact]
    public void Descriptor_v2_keeps_v1_defaults_and_built_ins_declare_their_surfaces()
    {
        var v1 = new WidgetDescriptor("x", "X", "", "", 100, 100, 50, 50, []);
        Assert.Equal(WidgetSurface.Panel, v1.Surfaces);
        Assert.Equal(WidgetPermission.None, v1.Permissions);
        Assert.All(BuiltInWidgets.All, d => Assert.True(d.Surfaces.HasFlag(WidgetSurface.Panel), d.Id));
        Assert.True(BuiltInWidgets.Find(BuiltInWidgets.Weather)!.Permissions.HasFlag(WidgetPermission.Internet));
    }

    [Fact]
    public void A_window_can_say_what_its_app_is()
    {
        var r = Relaunch.From("Claude Cuenta 2", @"C:\c2\c2.ico,0", "\"C:\\c2\\Claude Cuenta 2.exe\"", _ => true);
        Assert.Equal(new Relaunch("Claude Cuenta 2", @"C:\c2\c2.ico", @"C:\c2\Claude Cuenta 2.exe"), r);
        // A resource name, an icon inside a dll and a command with arguments are not usable as they come.
        Assert.Null(Relaunch.From("@app.dll,-5", @"C:\a\app.dll,3", @"C:\a\app.exe --profile x", _ => true));
        Assert.Null(Relaunch.From(null, @"C:\gone.ico,0", @"C:\gone.exe", _ => false));
    }
}
