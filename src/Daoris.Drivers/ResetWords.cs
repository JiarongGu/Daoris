using System.Globalization;
using Daoris.Kernel.Rows;

namespace Daoris.Drivers;

/// <summary>When a usage window resets, worded for the catalogue: a countdown in floored units ("resets in 3h 54m", which changes only where a minute, or past a day an hour,
/// turns) and the clock time in the machine's zone (the time alone if today, the weekday within the week, the date beyond it). The countdown and the clock follow Orca's reset
/// copy (`rate-limit-reset-format.ts`: floored units, the time today, else the weekday and time); the words are the catalogue's.</summary>
internal static class ResetWords
{
    static readonly string[] Days = [AccountWords.Sun, AccountWords.Mon, AccountWords.Tue, AccountWords.Wed, AccountWords.Thu, AccountWords.Fri, AccountWords.Sat];

    public static Words Of(DateTimeOffset? at, DateTimeOffset now, TimeZoneInfo zone)
    {
        if (at is not { } when) return new(AccountWords.WindowResetUnknown);
        var clock = Clock(when, now, zone);
        return when > now
            ? new(AccountWords.WindowResets, null, new Dictionary<string, Words> { ["in"] = Countdown(when - now), ["at"] = clock })
            : new(AccountWords.WindowReset, null, new Dictionary<string, Words> { ["at"] = clock });
    }

    static Words Countdown(TimeSpan left)
    {
        var minutes = (long)left.TotalMinutes;
        static Words In(string key, params (string, long)[] args) => new(key, args.ToDictionary(a => a.Item1, a => a.Item2.ToString(CultureInfo.InvariantCulture)));
        var (days, hours, mins) = (minutes / 1440, minutes / 60 % 24, minutes % 60);
        return minutes < 1 ? new(AccountWords.InSoon)
            : minutes < 60 ? In(AccountWords.InMinutes, ("m", mins))
            : minutes < 1440 ? mins > 0 ? In(AccountWords.InHoursMinutes, ("h", minutes / 60), ("m", mins)) : In(AccountWords.InHours, ("h", minutes / 60))
            : hours > 0 ? In(AccountWords.InDaysHours, ("d", days), ("h", hours)) : In(AccountWords.InDays, ("d", days));
    }

    static Words Clock(DateTimeOffset at, DateTimeOffset now, TimeZoneInfo zone)
    {
        var (local, today) = (TimeZoneInfo.ConvertTime(at, zone), TimeZoneInfo.ConvertTime(now, zone));
        var time = new Dictionary<string, string> { ["time"] = local.ToString("HH:mm", CultureInfo.InvariantCulture) };
        var ahead = (local.Date - today.Date).Days;
        if (ahead == 0) return new(AccountWords.AtToday, time);
        if (ahead is > 0 and < 7) return new(AccountWords.AtWeekday, time, new Dictionary<string, Words> { ["day"] = new(Days[(int)local.DayOfWeek]) });
        time["month"] = local.Month.ToString(CultureInfo.InvariantCulture);
        time["day"] = local.Day.ToString(CultureInfo.InvariantCulture);
        return new(AccountWords.AtDate, time);
    }
}
