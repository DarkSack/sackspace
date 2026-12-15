using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SackSpace.Core.Widgets;

/// <summary>One reminder of the Recordatorios widget. At is UTC.</summary>
public sealed record Reminder(string Text, DateTime At, bool Notified = false);

/// <summary>Reading, writing, timing and firing the reminders kept in a panel's settings.</summary>
public static partial class ReminderLogic
{
    public static List<Reminder> ReadAll(JsonObject settings) =>
        settings["items"] is JsonArray items
            ? items.OfType<JsonObject>()
                .Select(o => (Text: (string?)o["text"] ?? "", At: (string?)o["at"], Notified: o["notified"] is JsonValue n && n.TryGetValue(out bool b) && b))
                .Where(r => r.Text.Length > 0 && DateTime.TryParse(r.At, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out _))
                .Select(r => new Reminder(r.Text, DateTime.Parse(r.At!, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal), r.Notified))
                .OrderBy(r => r.At)
                .ToList()
            : [];

    public static void WriteAll(JsonObject settings, IEnumerable<Reminder> items) =>
        settings["items"] = new JsonArray(items.OrderBy(r => r.At)
            .Select(r => (JsonNode)new JsonObject { ["text"] = r.Text, ["at"] = r.At.ToString("o", CultureInfo.InvariantCulture), ["notified"] = r.Notified })
            .ToArray());

    /// <summary>
    /// When, from what the user typed, in local time: «15:30» (today, or tomorrow if it has passed),
    /// «10 min», «2 h», «1 h 30 min», «mañana 9:00», «24/12 18:00» (this year, or next if it has passed).
    /// </summary>
    public static DateTime? ParseWhen(string? input, DateTime nowLocal)
    {
        var s = (input ?? "").Trim().ToLowerInvariant();
        if (s.Length == 0) return null;

        var rel = Relative().Match(s);
        if (rel.Success && (rel.Groups["h"].Success || rel.Groups["m"].Success))
        {
            var h = rel.Groups["h"].Success ? int.Parse(rel.Groups["h"].Value, CultureInfo.InvariantCulture) : 0;
            var m = rel.Groups["m"].Success ? int.Parse(rel.Groups["m"].Value, CultureInfo.InvariantCulture) : 0;
            var span = TimeSpan.FromHours(h) + TimeSpan.FromMinutes(m);
            return span > TimeSpan.Zero && span <= TimeSpan.FromDays(366) ? nowLocal + span : null;
        }

        var abs = Absolute().Match(s);
        if (!abs.Success) return null;
        var hour = int.Parse(abs.Groups["hh"].Value, CultureInfo.InvariantCulture);
        var minute = abs.Groups["mm"].Success ? int.Parse(abs.Groups["mm"].Value, CultureInfo.InvariantCulture) : 0;
        if (hour > 23 || minute > 59) return null;
        if (abs.Groups["day"].Success)
        {
            var day = int.Parse(abs.Groups["day"].Value, CultureInfo.InvariantCulture);
            var month = int.Parse(abs.Groups["month"].Value, CultureInfo.InvariantCulture);
            if (month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(nowLocal.Year, month)) return null;
            var at = new DateTime(nowLocal.Year, month, day, hour, minute, 0, DateTimeKind.Local);
            return at > nowLocal ? at : month == 2 && day == 29 && !DateTime.IsLeapYear(nowLocal.Year + 1) ? null : at.AddYears(1);
        }
        var today = new DateTime(nowLocal.Year, nowLocal.Month, nowLocal.Day, hour, minute, 0, DateTimeKind.Local);
        if (abs.Groups["tomorrow"].Success) return today.AddDays(1);
        return today > nowLocal ? today : today.AddDays(1);
    }

    [GeneratedRegex(@"^(?:en\s+|in\s+|em\s+)?(?:(?<h>\d{1,3})\s*h(?:oras?|ours?)?)?\s*(?:(?<m>\d{1,4})\s*m(?:in(?:utos?|utes?)?)?)?$")]
    private static partial Regex Relative();

    [GeneratedRegex(@"^(?:(?<tomorrow>mañana|tomorrow|amanhã)\s+)?(?:(?<day>\d{1,2})[/.-](?<month>\d{1,2})\s+)?(?:a\s+las\s+|at\s+|às\s+)?(?<hh>\d{1,2})(?:[:.](?<mm>\d{2}))?$")]
    private static partial Regex Absolute();

    /// <summary>The earliest reminder still to fire, in UTC.</summary>
    public static DateTime? NextDue(JsonObject settings) =>
        ReadAll(settings).Where(r => !r.Notified).Select(r => (DateTime?)r.At).Min();

    /// <summary>Marks every reminder due at utcNow as notified and returns their texts.</summary>
    public static IReadOnlyList<string> Fire(JsonObject settings, DateTime utcNow)
    {
        var all = ReadAll(settings);
        var due = all.Where(r => !r.Notified && r.At <= utcNow).ToList();
        if (due.Count == 0) return [];
        WriteAll(settings, all.Select(r => due.Contains(r) ? r with { Notified = true } : r));
        return due.Select(r => r.Text).ToList();
    }
}

/// <summary>What the battery widget says.</summary>
public static class BatteryText
{
    /// <param name="percent">0–100, or null if Windows does not know.</param>
    /// <param name="secondsLeft">Estimated time on battery, or null.</param>
    public static string Status(int? percent, bool charging, bool pluggedIn, int? secondsLeft)
    {
        if (pluggedIn) return percent >= 100 ? Loc.T("Cargada") : charging ? Loc.T("Cargando") : Loc.T("Enchufada, sin cargar");
        if (secondsLeft is > 0 and < 7 * 24 * 3600)
        {
            var t = TimeSpan.FromSeconds(secondsLeft.Value);
            return t.TotalHours >= 1
                ? Loc.T("Quedan {0} h {1} min", (int)t.TotalHours, t.Minutes)
                : Loc.T("Quedan {0} min", t.Minutes);
        }
        return Loc.T("Con batería");
    }
}
