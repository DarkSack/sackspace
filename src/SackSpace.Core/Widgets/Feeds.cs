using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace SackSpace.Core.Widgets;

public sealed record FeedItem(string Title, string Link, DateTimeOffset? Published, string Source);

/// <summary>RSS 2.0 and Atom, read safely: no DTDs, no external entities, at most 2 MB.</summary>
public static class FeedReader
{
    public const int MaxBytes = 2 * 1024 * 1024;

    /// <summary>The items of one feed; an empty list if it is not RSS or Atom.</summary>
    public static IReadOnlyList<FeedItem> Parse(string xml, string fallbackSource = "")
    {
        if (xml.Length > MaxBytes) return [];
        XDocument doc;
        try
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaxBytes };
            using var reader = XmlReader.Create(new StringReader(xml), settings);
            doc = XDocument.Load(reader);
        }
        catch (XmlException) { return []; }
        var root = doc.Root;
        if (root is null) return [];

        if (root.Name.LocalName == "rss" || root.Name.LocalName == "RDF")
        {
            var channel = root.Element("channel");
            var source = Clean(channel?.Element("title")?.Value) is { Length: > 0 } t ? t : fallbackSource;
            return root.Descendants().Where(e => e.Name.LocalName == "item")
                .Select(i => Item(Child(i, "title"), Child(i, "link"), Date(Child(i, "pubDate") ?? Child(i, "date")), source))
                .OfType<FeedItem>().ToList();
        }
        if (root.Name.LocalName == "feed")
        {
            var source = Clean(Child(root, "title")) is { Length: > 0 } t ? t : fallbackSource;
            return root.Elements().Where(e => e.Name.LocalName == "entry")
                .Select(e => Item(Child(e, "title"),
                    e.Elements().Where(l => l.Name.LocalName == "link" && (string?)l.Attribute("rel") is null or "alternate").Select(l => (string?)l.Attribute("href")).FirstOrDefault(),
                    Date(Child(e, "published") ?? Child(e, "updated")), source))
                .OfType<FeedItem>().ToList();
        }
        return [];
    }

    private static string? Child(XElement e, string name) => e.Elements().FirstOrDefault(c => c.Name.LocalName == name)?.Value;

    private static FeedItem? Item(string? title, string? link, DateTimeOffset? date, string source)
    {
        title = Clean(title);
        // Only web links: a feed must not make the widget open a file or another scheme.
        if (string.IsNullOrEmpty(title) || !Uri.TryCreate(link?.Trim(), UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")) return null;
        return new FeedItem(title.Length > 200 ? title[..200] : title, uri.AbsoluteUri, date, source);
    }

    private static string Clean(string? s) => string.Join(' ', (s ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static DateTimeOffset? Date(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        s = s.Trim();
        if (DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d)) return d;
        // RFC 822 with a zone name («GMT», «EST»): drop it and read the rest as UTC.
        var cut = s.LastIndexOf(' ');
        return cut > 0 && DateTimeOffset.TryParse(s[..cut], CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out d) ? d : null;
    }

    /// <summary>All feeds' items, newest first, without repeated links.</summary>
    public static IReadOnlyList<FeedItem> Merge(IEnumerable<IReadOnlyList<FeedItem>> feeds, int count) =>
        feeds.SelectMany(f => f).DistinctBy(i => i.Link)
            .OrderByDescending(i => i.Published ?? DateTimeOffset.MinValue)
            .Take(count).ToList();

    /// <summary>The feed addresses in the widget's option, separated by ; or spaces.</summary>
    public static IReadOnlyList<Uri> Urls(string? option) =>
        (option ?? "").Split([';', ' ', '\n', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(u => Uri.TryCreate(u, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" ? uri : null)
            .OfType<Uri>().Distinct().Take(10).ToList();
}

public sealed record DateMark(string Name, DateOnly Next, int DaysLeft, int? Years);

/// <summary>Fechas: «Nombre=dd/mm» (every year) or «Nombre=dd/mm/aaaa» (once, or an anniversary counting years).</summary>
public static class DateMarks
{
    /// <param name="yearly">With a full date: true counts it as an anniversary (birthdays), false as a one-off day.</param>
    public static IReadOnlyList<DateMark> Parse(string? option, DateOnly today, bool yearly = true)
    {
        var list = new List<DateMark>();
        foreach (var part in (option ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var eq = part.LastIndexOf('=');
            if (eq <= 0) continue;
            var name = part[..eq].Trim();
            var bits = part[(eq + 1)..].Trim().Split(['/', '-', '.']);
            if (name.Length == 0 || bits.Length is < 2 or > 3
                || !int.TryParse(bits[0], out var day) || !int.TryParse(bits[1], out var month) || month is < 1 or > 12) continue;
            int? year = bits.Length == 3 && int.TryParse(bits[2], out var y) && y is > 1900 and < 3000 ? y : null;
            if (bits.Length == 3 && year is null) continue;

            if (year is { } fixedYear && !yearly)
            {
                if (day < 1 || day > DateTime.DaysInMonth(fixedYear, month)) continue;
                var once = new DateOnly(fixedYear, month, day);
                if (once < today) continue;
                list.Add(new DateMark(name, once, once.DayNumber - today.DayNumber, null));
                continue;
            }
            if (day < 1 || day > (month == 2 ? 29 : DateTime.DaysInMonth(2025, month))) continue;
            var next = OnOrAfter(today, month, day);
            list.Add(new DateMark(name, next, next.DayNumber - today.DayNumber, year is { } born ? next.Year - born : null));
        }
        return list.OrderBy(m => m.DaysLeft).ThenBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>This year's day, or next year's if it has passed; 29/02 falls on 28/02 in other years.</summary>
    private static DateOnly OnOrAfter(DateOnly today, int month, int day)
    {
        DateOnly In(int year) => new(year, month, Math.Min(day, DateTime.DaysInMonth(year, month)));
        var d = In(today.Year);
        return d >= today ? d : In(today.Year + 1);
    }
}
