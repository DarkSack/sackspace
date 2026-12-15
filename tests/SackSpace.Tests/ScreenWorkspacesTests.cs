using System.Text.Json;
using System.Text.Json.Nodes;
using SackSpace.Core;
using SackSpace.Core.Storage;
using SackSpace.Core.Model;

namespace SackSpace.Tests;

public class ScreenWorkspacesTests
{
    private static readonly Dictionary<string, string> Connected = new() { ["main"] = "Principal", ["left"] = "Izquierda" };

    private static AppConfig Original() => new()
    {
        Workspaces =
        [
            new Workspace { Id = "one", Name = "Uno", Panels = [new PanelState { Widget = "notes", Monitor = MonitorKeys.Primary, Width = 320, Height = 200, Settings = new JsonObject { ["text"] = "principal" } }] },
            new Workspace { Id = "two", Name = "Dos", Panels = [new PanelState { Widget = "notes", Monitor = "left", Width = 320, Height = 200, Settings = new JsonObject { ["text"] = "izquierda" } }] },
        ],
        ActiveWorkspaceId = "two",
    };

    [Fact]
    public void A_shared_list_has_a_separate_selection_on_each_display()
    {
        var c = Original();
        ScreenWorkspaces.Initialize(c, "main", Connected);
        Assert.Equal("two", ScreenWorkspaces.Active(c, "main")!.Id);
        Assert.True(ScreenWorkspaces.Select(c, "left", "one"));
        Assert.Equal("two", ScreenWorkspaces.Active(c, "main")!.Id);
        Assert.Equal("one", ScreenWorkspaces.Active(c, "left")!.Id);
        Assert.Same(ScreenWorkspaces.ForMonitor(c, "main"), ScreenWorkspaces.ForMonitor(c, "left"));
        Assert.Equal("main", c.Workspaces[0].Panels[0].Monitor);
    }

    [Fact]
    public void Own_lists_copy_only_that_displays_panels_once_and_do_not_share_objects()
    {
        var c = Original();
        c.General.IndependentWorkspaces = true;
        ScreenWorkspaces.Initialize(c, "main", Connected);
        var main = ScreenWorkspaces.ForMonitor(c, "main");
        var left = ScreenWorkspaces.ForMonitor(c, "left");
        Assert.NotSame(main, left);
        Assert.Single(main[0].Panels);
        Assert.Empty(main[1].Panels);
        Assert.Empty(left[0].Panels);
        Assert.Single(left[1].Panels);
        left[1].Name = "Chat";
        left[1].Panels[0].Settings["text"] = "cambio";
        Assert.Equal("izquierda", c.Workspaces[1].Panels[0].Settings["text"]!.GetValue<string>());
        Assert.Equal("Dos", main[1].Name);
        ScreenWorkspaces.Initialize(c, "main", Connected);
        Assert.Same(left, ScreenWorkspaces.ForMonitor(c, "left"));
        Assert.Equal("Chat", left[1].Name);
    }

    [Fact]
    public void Switching_modes_and_reconnecting_preserve_both_selections_and_data()
    {
        var c = Original();
        ScreenWorkspaces.Initialize(c, "main", Connected);
        ScreenWorkspaces.Select(c, "left", "one");
        c.General.IndependentWorkspaces = true;
        ScreenWorkspaces.Initialize(c, "main", Connected);
        var own = ScreenWorkspaces.ForMonitor(c, "left")[1];
        ScreenWorkspaces.Select(c, "left", own.Id);
        own.Panels[0].Settings["text"] = "guardado";
        ScreenWorkspaces.Initialize(c, "main", new Dictionary<string, string> { ["main"] = "Principal" });
        c = ConfigStore.TryDeserialize(JsonSerializer.Serialize(c, ConfigStore.Json))!;
        ScreenWorkspaces.Initialize(c, "main", Connected);
        Assert.Equal(own.Id, ScreenWorkspaces.Active(c, "left")!.Id);
        Assert.Equal("guardado", ScreenWorkspaces.Active(c, "left")!.Panels[0].Settings["text"]!.GetValue<string>());
        c.General.IndependentWorkspaces = false;
        ScreenWorkspaces.Initialize(c, "main", Connected);
        Assert.Equal("one", ScreenWorkspaces.Active(c, "left")!.Id);
        c.General.IndependentWorkspaces = true;
        ScreenWorkspaces.Initialize(c, "main", Connected);
        Assert.Equal(own.Id, ScreenWorkspaces.Active(c, "left")!.Id);
    }

    [Fact]
    public void Damaged_display_lists_are_repaired_without_discarding_other_displays()
    {
        var c = ConfigStore.TryDeserialize("""
            {"workspaces":[{"id":"one","name":"Uno"}],"displays":{
              "bad":null,"left":{"activeWorkspaceId":"missing","ownWorkspaces":[null],"ownActiveWorkspaceId":"missing"},
              "absent":{"ownWorkspaces":[{"id":"kept","name":"Guardado"}],"ownActiveWorkspaceId":"kept"}}}
            """)!;
        Assert.False(c.Displays.ContainsKey("bad"));
        Assert.Equal("one", c.Displays["left"].ActiveWorkspaceId);
        Assert.Single(c.Displays["left"].OwnWorkspaces!);
        Assert.Equal("kept", c.Displays["absent"].OwnActiveWorkspaceId);
        Assert.Equal("Guardado", c.Displays["absent"].OwnWorkspaces![0].Name);
    }

    [Fact]
    public void Runtime_enumeration_excludes_the_inactive_layout_but_keeps_disconnected_displays()
    {
        var c = Original();
        ScreenWorkspaces.Initialize(c, "main", Connected);
        Assert.Equal(2, c.CurrentWorkspaces.Count());
        c.General.IndependentWorkspaces = true;
        ScreenWorkspaces.Initialize(c, "main", Connected);
        Assert.Equal(4, c.CurrentWorkspaces.Count());
        Assert.Equal(6, c.AllWorkspaces.Count());
        Assert.DoesNotContain(c.Workspaces[0], c.CurrentWorkspaces);
        ScreenWorkspaces.Initialize(c, "main", new Dictionary<string, string> { ["main"] = "Principal" });
        Assert.Equal(4, c.CurrentWorkspaces.Count());
        Assert.False(ScreenWorkspaces.Select(c, "left", "one"));
    }

    [Fact]
    public void Deleting_a_selected_space_repairs_its_selection_without_deleting_the_other_layout()
    {
        var c = Original();
        c.General.IndependentWorkspaces = true;
        ScreenWorkspaces.Initialize(c, "main", Connected);
        var left = c.Displays["left"];
        left.OwnWorkspaces!.RemoveAll(w => w.Id == left.OwnActiveWorkspaceId);
        ScreenWorkspaces.Initialize(c, "main", Connected);
        Assert.Single(left.OwnWorkspaces);
        Assert.Equal(left.OwnWorkspaces[0].Id, left.OwnActiveWorkspaceId);
        Assert.Equal(2, c.Workspaces.Count);
        Assert.Equal(2, c.Displays["main"].OwnWorkspaces!.Count);
        c.Workspaces.RemoveAll(w => w.Id == left.ActiveWorkspaceId);
        ScreenWorkspaces.Initialize(c, "main", Connected);
        Assert.Equal(c.Workspaces[0].Id, left.ActiveWorkspaceId);
        Assert.Single(left.OwnWorkspaces);
    }

    [Fact]
    public void Panels_of_a_missing_display_come_to_another_without_overlapping()
    {
        var area = new Rect(0, 0, 1536, 816);
        var c = Original();
        ScreenWorkspaces.Initialize(c, "main", Connected);
        c.Workspaces[1].Panels.Add(new PanelState { Widget = "clock", Monitor = "main", Bounds = new Rect(1192, 24, 320, 200) });
        c.Workspaces[1].Panels.Add(new PanelState { Widget = "obs", Monitor = "left", Bounds = new Rect(0, 0, 4000, 300) });
        Assert.Equal(2, ScreenWorkspaces.PanelCount(c, "left"));
        ScreenWorkspaces.BringPanels(c, "left", "main", area);
        Assert.Equal(0, ScreenWorkspaces.PanelCount(c, "left"));
        Assert.Single(c.Workspaces[0].Panels);
        Assert.Equal(3, c.Workspaces[1].Panels.Count);
        Assert.Equal("izquierda", c.Workspaces[1].Panels[0].Settings["text"]!.GetValue<string>());
        Assert.False(LayoutMath.Overlaps(c.Workspaces[1].Panels.Take(2).Select(p => p.Bounds).ToList()));
        Assert.True(c.Workspaces[1].Panels[2].Width <= area.Width);
    }

    [Fact]
    public void With_separate_lists_they_go_to_the_same_name_or_the_active_workspace()
    {
        var c = Original();
        c.General.IndependentWorkspaces = true;
        ScreenWorkspaces.Initialize(c, "main", Connected);
        var main = ScreenWorkspaces.ForMonitor(c, "main");
        var left = ScreenWorkspaces.ForMonitor(c, "left");
        left[0].Name = "Chat";
        left[0].Panels.Add(new PanelState { Widget = "clock", Monitor = "left", Width = 200, Height = 100 });
        ScreenWorkspaces.BringPanels(c, "left", "main", new Rect(0, 0, 1536, 816));
        Assert.All(left, w => Assert.Empty(w.Panels));
        Assert.Equal("Dos", ScreenWorkspaces.Active(c, "main")!.Name);
        Assert.Equal(["clock", "notes"], main[1].Panels.Select(p => p.Widget).Order());
        Assert.Equal("left", c.Workspaces[1].Panels[0].Monitor); // the shared layout is another one
    }

    [Fact]
    public void Saved_screen_lists_and_both_selections_survive_a_round_trip()
    {
        var config = ConfigStore.TryDeserialize("""
            {"general":{"independentWorkspaces":true},"workspaces":[{"id":"shared","name":"Compartido"}],
             "displays":{"left":{"name":"Izquierda","activeWorkspaceId":"shared","ownActiveWorkspaceId":"chat",
               "ownWorkspaces":[{"id":"chat","name":"Chat","panels":[{"widget":"notes","monitor":"left","settings":{"text":"conservar"}}]}]}}}
            """)!;
        var saved = JsonSerializer.SerializeToNode(config, ConfigStore.Json)!;
        Assert.NotNull(saved["displays"]);
        Assert.True(saved["general"]!["independentWorkspaces"]!.GetValue<bool>());
        Assert.Equal("shared", saved["displays"]!["left"]!["activeWorkspaceId"]!.GetValue<string>());
        Assert.Equal("chat", saved["displays"]!["left"]!["ownActiveWorkspaceId"]!.GetValue<string>());
        Assert.Equal("conservar", saved["displays"]!["left"]!["ownWorkspaces"]![0]!["panels"]![0]!["settings"]!["text"]!.GetValue<string>());
    }
}
