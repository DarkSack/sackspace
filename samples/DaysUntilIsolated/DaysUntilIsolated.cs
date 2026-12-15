using System.Globalization;
using SackSpace.Core.Model;
using SackSpace.Core.Plugins;
using SackSpace.Core.Widgets;

namespace DaysUntilIsolated;

/// <summary>An isolated plugin is any public IIsolatedWidgetFactory with a parameterless constructor.</summary>
public sealed class DaysUntilFactory : IIsolatedWidgetFactory
{
    public WidgetDescriptor Descriptor { get; } = new(
        "sample.daysuntil-isolated", "Cuenta de días (aislado)", "Cuántos días faltan para una fecha, desde un proceso aparte.", Glyphs.Calendar,
        DefaultWidth: 280, DefaultHeight: 200, MinWidth: 200, MinHeight: 140,
        Settings:
        [
            new WidgetSetting("what", "Para qué", WidgetSettingKind.Text, "Vacaciones"),
            new WidgetSetting("date", "Fecha (AAAA-MM-DD)", WidgetSettingKind.Text, "2026-12-24"),
        ]);

    public IIsolatedWidget Create(IsolatedContext context) => new DaysUntil(context);
}

/// <summary>Draws once, and again when the pill is clicked. Options live in context.Settings.</summary>
public sealed class DaysUntil : IIsolatedWidget
{
    private readonly IsolatedContext _c;

    public DaysUntil(IsolatedContext c)
    {
        _c = c;
        Draw();
    }

    private int Looks => (int?)_c.Settings["looks"] ?? 0;

    private void Draw()
    {
        var what = (string?)_c.Settings["what"] ?? "Vacaciones";
        var text = (string?)_c.Settings["date"] ?? "";
        if (!DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            _c.Render(ViewNode.Label("Escribe la fecha como 2026-12-24 en las opciones."));
            return;
        }
        var days = (date.Date - DateTime.Today).Days;
        var year = DateTime.Today.DayOfYear / (DateTime.IsLeapYear(DateTime.Today.Year) ? 366.0 : 365.0);
        _c.Render(ViewNode.Column(
            ViewNode.Label(what, "body"),
            ViewNode.Label(days switch { 0 => "¡Hoy!", < 0 => $"Hace {-days} días", 1 => "Mañana", _ => $"{days} días" }, "title"),
            ViewNode.Bar(year),
            ViewNode.Row(ViewNode.Pill("look", "Mirado", glyph: Glyphs.Accept), ViewNode.Label($"{Looks} veces"))));
    }

    public void OnEvent(string target, string kind, string? value)
    {
        if (target != "look") return;
        _c.Settings["looks"] = Looks + 1;
        _c.Save();
        Draw();
    }

    /// <summary>New options: redraw with them, keeping the count (without this interface the widget is created again).</summary>
    public void OnSettingsChanged() => Draw();

    public void Dispose() { }
}
