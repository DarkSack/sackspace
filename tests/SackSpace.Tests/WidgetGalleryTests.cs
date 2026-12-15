using SackSpace.Core;
using SackSpace.Core.Widgets;

namespace SackSpace.Tests;

public class WidgetGalleryTests
{
    private static WidgetDescriptor W(string name, WidgetCategory c, string description = "") =>
        new("x", name, description, "", 1, 1, 1, 1, []) { Category = c };

    [Fact]
    public void Filters_by_category_and_finds_text_without_case_or_accents()
    {
        var clima = W("Clima", WidgetCategory.Entertainment, "Previsión de Open-Meteo");
        Assert.True(WidgetGallery.Matches(clima, null, null));
        Assert.True(WidgetGallery.Matches(clima, WidgetCategory.Entertainment, "PREVISION"));
        Assert.False(WidgetGallery.Matches(clima, WidgetCategory.System, null));
        Assert.False(WidgetGallery.Matches(clima, null, "batería"));
    }

    [Fact]
    public void Tags_list_dock_then_permissions()
    {
        var d = W("Clima", WidgetCategory.Entertainment) with { Surfaces = WidgetSurface.Panel | WidgetSurface.Dock, Permissions = WidgetPermission.Internet | WidgetPermission.Files };
        Assert.Equal(["Dock", "Internet", "Archivos"], WidgetGallery.Tags(d));
        Assert.Empty(WidgetGallery.Tags(W("Notas", WidgetCategory.Productivity)));
    }

}

/// <summary>The language is one for the whole app: these tests run while no other does.</summary>
[CollectionDefinition("Language", DisableParallelization = true)]
public class LanguageCollection;

[Collection("Language")]
public class WidgetLanguageTests
{
    [Fact]
    public void Widget_names_follow_the_language_chosen_after_the_first_look()
    {
        var before = Loc.Language;
        try
        {
            Loc.Use("en");
            Assert.Equal("Clock", BuiltInWidgets.Find(BuiltInWidgets.Clock)!.Name);
            Loc.Use("es");
            Assert.Equal("Reloj", BuiltInWidgets.Find(BuiltInWidgets.Clock)!.Name);
        }
        finally { Loc.Use(before); }
    }
}
