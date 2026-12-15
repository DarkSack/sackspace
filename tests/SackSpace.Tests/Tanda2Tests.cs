using SackSpace.Core.Widgets;

namespace SackSpace.Tests;

public class Tanda2Tests
{
    [Fact]
    public void Rss_and_atom_are_read_and_merged()
    {
        const string rss = """
            <?xml version="1.0"?><rss version="2.0"><channel><title>Diario</title>
            <item><title>Uno  
            nuevo</title><link>https://a.example/1</link><pubDate>Mon, 14 Dec 2026 10:00:00 GMT</pubDate></item>
            <item><title>Malo</title><link>file:///C:/Windows/notepad.exe</link></item>
            <item><title>Sin fecha</title><link>https://a.example/2</link></item>
            </channel></rss>
            """;
        const string atom = """
            <feed xmlns="http://www.w3.org/2005/Atom"><title>Blog</title>
            <entry><title>Dos</title><link rel="alternate" href="https://b.example/2"/><updated>2026-12-14T12:00:00Z</updated></entry>
            </feed>
            """;
        var a = FeedReader.Parse(rss);
        Assert.Equal(["Uno nuevo", "Sin fecha"], a.Select(i => i.Title));
        Assert.Equal("Diario", a[0].Source);
        var b = FeedReader.Parse(atom);
        Assert.Equal("https://b.example/2", b.Single().Link);
        Assert.Equal(["Dos", "Uno nuevo", "Sin fecha"], FeedReader.Merge([a, b, a], 10).Select(i => i.Title));
    }

    [Fact]
    public void Feeds_with_dtds_or_junk_are_refused()
    {
        const string xxe = """<?xml version="1.0"?><!DOCTYPE r [<!ENTITY x SYSTEM "file:///C:/Windows/win.ini">]><rss><channel><item><title>&x;</title><link>https://a/</link></item></channel></rss>""";
        Assert.Empty(FeedReader.Parse(xxe));
        Assert.Empty(FeedReader.Parse("<html><body>no</body></html>"));
        Assert.Empty(FeedReader.Parse("no es xml"));
        Assert.Equal(["https://a.example/feed"], FeedReader.Urls("https://a.example/feed; ftp://x/y ; nada").Select(u => u.AbsoluteUri));
    }

    [Fact]
    public void Dates_count_down_yearly_and_once()
    {
        var today = new DateOnly(2026, 12, 14);
        var marks = DateMarks.Parse("Navidad=25/12; Ana=03/01/1990; Viaje=20/02/2027; Pasado=01/01/2020; Bisiesto=29/02; roto; X=40/1", today, yearly: false);
        // One-off days already gone (Ana 1990, Pasado) drop out; 29/02 falls on 28/02 in 2027.
        Assert.Equal(["Navidad", "Viaje", "Bisiesto"], marks.Select(m => m.Name));
        Assert.Equal(11, marks[0].DaysLeft);
        Assert.Equal(new DateOnly(2027, 2, 28), marks[2].Next);

        var birthdays = DateMarks.Parse("Ana=03/01/1990", today, yearly: true).Single();
        Assert.Equal(37, birthdays.Years);
        Assert.Equal(20, birthdays.DaysLeft);
        Assert.Equal(0, DateMarks.Parse("Hoy=14/12", today).Single().DaysLeft);
    }

    [Fact]
    public void Helpers_inside_the_parent_folder_belong_to_the_parent()
    {
        const string steam = @"C:\Program Files (x86)\Steam\steam.exe";
        Assert.True(SackSpace.Core.Dock.HelperProcess.BelongsToParent(@"C:\Program Files (x86)\Steam\bin\cef\cef.win64\steamwebhelper.exe", "Steam Client WebHelper", steam));
        Assert.False(SackSpace.Core.Dock.HelperProcess.BelongsToParent(@"C:\Program Files\Other\helper.exe", "Helper", steam));
        Assert.False(SackSpace.Core.Dock.HelperProcess.BelongsToParent(@"C:\Program Files (x86)\Steam\game.exe", "Juego", steam));
        Assert.False(SackSpace.Core.Dock.HelperProcess.BelongsToParent(@"C:\x\helper.exe", "Helper", @"C:\explorer.exe"));
    }
}
