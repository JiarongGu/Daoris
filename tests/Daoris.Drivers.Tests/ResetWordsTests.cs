using Xunit;
using Daoris.Kernel.Rows;

namespace Daoris.Drivers.Tests;

/// <summary>When a window resets, worded: a countdown in floored units and the clock time in the machine's zone (the time alone if today, the weekday or the date with it otherwise).</summary>
public class ResetWordsTests
{
    static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("test", TimeSpan.FromHours(8), "test", "test");
    static readonly DateTimeOffset Now = new(2026, 12, 6, 10, 0, 0, TimeSpan.FromHours(8));   // a Sunday, local

    static Words Part(Words words, string name) => words.Parts![name];

    [Theory]
    [InlineData(47 * 60 + 59, "agents.reset.in.minutes", "m", "47")]
    [InlineData(3 * 3600 + 54 * 60 + 59, "agents.reset.in.hours-minutes", "m", "54")]
    [InlineData(3 * 3600, "agents.reset.in.hours", "h", "3")]
    [InlineData(6 * 86400 + 7 * 3600 + 1800, "agents.reset.in.days-hours", "h", "7")]
    [InlineData(2 * 86400 + 1800, "agents.reset.in.days", "d", "2")]
    [InlineData(30, "agents.reset.in.soon", null, null)]
    public void A_countdown_floors_to_whole_units_and_so_its_words_change_only_at_a_unit_boundary(int seconds, string key, string? arg, string? value)
    {
        var said = Part(ResetWords.Of(Now.AddSeconds(seconds), Now, Zone), "in");
        Assert.Equal((key, value), (said.Key, arg is null ? null : said.Args![arg]));
    }

    [Fact]
    public void The_clock_is_the_time_alone_today_the_weekday_within_the_week_and_the_date_beyond_it_in_the_machine_s_zone()
    {
        var today = Part(ResetWords.Of(Now.AddHours(3).ToUniversalTime(), Now, Zone), "at");   // given in UTC, said in the zone
        Assert.Equal(("agents.reset.today", "13:00"), (today.Key, today.Args!["time"]));

        var tuesday = Part(ResetWords.Of(Now.AddHours(17).AddMinutes(20), Now, Zone), "at");   // Monday 03:20 local
        Assert.Equal(("agents.reset.weekday", "03:20", "agents.weekday.mon"), (tuesday.Key, tuesday.Args!["time"], Part(tuesday, "day").Key));

        var far = Part(ResetWords.Of(new DateTimeOffset(2026, 12, 20, 22, 0, 0, TimeSpan.FromHours(8)), Now, Zone), "at");
        Assert.Equal(("agents.reset.date", "12", "20", "22:00"), (far.Key, far.Args!["month"], far.Args["day"], far.Args["time"]));

        var lateNight = Part(ResetWords.Of(new DateTimeOffset(2026, 12, 6, 23, 0, 0, TimeSpan.FromHours(8)).AddHours(2), Now, Zone), "at");   // past midnight local is tomorrow
        Assert.Equal(("agents.reset.weekday", "01:00"), (lateNight.Key, lateNight.Args!["time"]));
    }

    [Fact]
    public void A_future_reset_says_the_countdown_and_the_clock_a_past_one_says_it_reset_and_an_unknown_one_says_so()
    {
        Assert.Equal(["at", "in"], ResetWords.Of(Now.AddHours(1), Now, Zone).Parts!.Keys.Order(StringComparer.Ordinal));
        var past = ResetWords.Of(Now.AddHours(-1), Now, Zone);
        Assert.Equal(("agents.window.reset", "09:00"), (past.Key, Part(past, "at").Args!["time"]));
        Assert.Equal("agents.window.reset-unknown", ResetWords.Of(null, Now, Zone).Key);
    }
}
