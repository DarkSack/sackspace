using System.Globalization;
using System.Text.Json.Nodes;
using SackSpace.Core.Widgets;

namespace SackSpace.Tests;

public class Tanda1Tests
{
    [Theory]
    [InlineData("2+3*4", 14)]
    [InlineData("(2+3)*4", 20)]
    [InlineData("2^3^2", 512)]
    [InlineData("-3^2", 9)]
    [InlineData("10/4", 2.5)]
    [InlineData("1,5 + 1.5", 3)]
    [InlineData("200*10%", 20)]
    [InlineData("100+10%", 110)]
    [InlineData("100-25%", 75)]
    [InlineData("50%", 0.5)]
    [InlineData("6×7", 42)]
    [InlineData("9÷3", 3)]
    public void Calculator_evaluates(string text, double expected) =>
        Assert.Equal(expected, Calculator.Evaluate(text)!.Value, 9);

    [Theory]
    [InlineData("")]
    [InlineData("2+")]
    [InlineData("1/0")]
    [InlineData("(1+2")]
    [InlineData("2 3")]
    [InlineData("Math.Exit()")]
    public void Calculator_refuses(string text) => Assert.Null(Calculator.Evaluate(text));

    [Fact]
    public void Calculator_formats_in_the_users_culture() =>
        Assert.Equal("1.234,5", Calculator.Format(1234.5, CultureInfo.GetCultureInfo("es-ES")));

    private static readonly DateTime Now = new(2026, 12, 14, 18, 0, 0, DateTimeKind.Local);

    [Theory]
    [InlineData("19:30", "2026-12-14 19:30")]
    [InlineData("9:00", "2026-12-15 09:00")]
    [InlineData("10", "2026-12-15 10:00")]
    [InlineData("en 20 min", "2026-12-14 18:20")]
    [InlineData("1 h 30 min", "2026-12-14 19:30")]
    [InlineData("2h", "2026-12-14 20:00")]
    [InlineData("mañana 9:00", "2026-12-15 09:00")]
    [InlineData("24/12 18:00", "2026-12-24 18:00")]
    [InlineData("1/3 8:15", "2027-03-01 08:15")]
    [InlineData("1/12 8:15", "2027-12-01 08:15")]
    public void Reminder_times_are_understood(string input, string expected) =>
        Assert.Equal(DateTime.ParseExact(expected, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), ReminderLogic.ParseWhen(input, Now));

    [Theory]
    [InlineData("25:00")]
    [InlineData("31/2 10:00")]
    [InlineData("pronto")]
    [InlineData("0 min")]
    public void Reminder_times_that_make_no_sense_are_refused(string input) => Assert.Null(ReminderLogic.ParseWhen(input, Now));

    [Fact]
    public void Reminders_fire_once_and_in_order()
    {
        var s = new JsonObject();
        var t0 = new DateTime(2026, 12, 14, 12, 0, 0, DateTimeKind.Utc);
        ReminderLogic.WriteAll(s, [new("B", t0.AddMinutes(10)), new("A", t0.AddMinutes(5))]);
        Assert.Equal(t0.AddMinutes(5), ReminderLogic.NextDue(s));
        Assert.Empty(ReminderLogic.Fire(s, t0));
        Assert.Equal(["A"], ReminderLogic.Fire(s, t0.AddMinutes(6)));
        Assert.Empty(ReminderLogic.Fire(s, t0.AddMinutes(7)));
        Assert.Equal(t0.AddMinutes(10), ReminderLogic.NextDue(s));
        Assert.Equal(["B"], ReminderLogic.Fire(s, t0.AddHours(1)));
        Assert.Null(ReminderLogic.NextDue(s));
        Assert.All(ReminderLogic.ReadAll(s), r => Assert.True(r.Notified));
    }

    [Fact]
    public void Battery_text()
    {
        Assert.Equal("Cargando", BatteryText.Status(50, true, true, null));
        Assert.Equal("Cargada", BatteryText.Status(100, false, true, null));
        Assert.Equal("Quedan 2 h 5 min", BatteryText.Status(70, false, false, 2 * 3600 + 5 * 60));
        Assert.Equal("Con batería", BatteryText.Status(70, false, false, null));
    }
}
