using System.Globalization;
using System.Text.RegularExpressions;

namespace Daoris.Drivers;

/// <summary>Reads the reset clause of a limit message ("7am (Europe/Berlin)", "Oct 3, 4pm", "Mon 12:00am", "4:05 PM",
/// "Oct 3rd, 2026 4:05 PM") into a moment, and turns a moment into the time the limit is believed to lift.</summary>
static partial class ResetClause
{
    static readonly TimeSpan Past = TimeSpan.FromMinutes(2), DateOnlyGrace = TimeSpan.FromMinutes(15),
        Unknown = TimeSpan.FromMinutes(60), Furthest = TimeSpan.FromDays(8);

    static readonly string[] Days = ["sun", "mon", "tue", "wed", "thu", "fri", "sat"];

    [GeneratedRegex(@"(?<h>\d{1,2})(?::(?<m>\d{2}))?\s*(?<ap>[ap]m)\b", RegexOptions.IgnoreCase)]
    private static partial Regex TimeOfDay();

    [GeneratedRegex(@"\b(?<mon>jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\.?\s+(?<d>\d{1,2})(?:st|nd|rd|th)?(?:,?\s+(?<y>\d{4}))?", RegexOptions.IgnoreCase)]
    private static partial Regex Date();

    [GeneratedRegex(@"\b(?<wd>mon|tue|wed|thu|fri|sat|sun)[a-z]*", RegexOptions.IgnoreCase)]
    private static partial Regex Weekday();

    [GeneratedRegex(@"\((?<zone>[^)]+)\)")]
    private static partial Regex Zone();

    /// <summary>The moment the clause names and whether it named a day without a time; null when it names neither.</summary>
    public static (DateTimeOffset At, bool DateOnly)? Parse(string clause, DateTimeOffset now, TimeZoneInfo fallbackZone)
    {
        var zone = fallbackZone;
        if (Zone().Match(clause) is { Success: true } z)
        {
            try { zone = TimeZoneInfo.FindSystemTimeZoneById(z.Groups["zone"].Value.Trim()); }
            catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException) { }
            clause = clause.Remove(z.Index, z.Length);
        }

        var time = TimeOfDay().Match(clause);
        var hour = 0;
        var minute = 0;
        if (time.Success)
        {
            hour = int.Parse(time.Groups["h"].Value) % 12 + (char.ToLowerInvariant(time.Groups["ap"].Value[0]) == 'p' ? 12 : 0);
            minute = time.Groups["m"].Success ? int.Parse(time.Groups["m"].Value) : 0;
        }

        var localNow = TimeZoneInfo.ConvertTime(now, zone);
        DateTime At(DateTime day) => day.Date.AddHours(hour).AddMinutes(minute);
        DateTimeOffset Place(DateTime local) => new(local, zone.GetUtcOffset(local));

        try
        {
            if (Date().Match(clause) is { Success: true } date)
            {
                var month = DateTime.ParseExact(date.Groups["mon"].Value, "MMM", CultureInfo.InvariantCulture).Month;
                var day = int.Parse(date.Groups["d"].Value);
                var explicitYear = date.Groups["y"].Success;
                var year = explicitYear ? int.Parse(date.Groups["y"].Value) : localNow.Year;
                var moment = Place(At(new DateTime(year, month, day)));
                if (!explicitYear && moment <= now) moment = Place(At(new DateTime(year + 1, month, day)));
                return (moment, !time.Success);
            }
            if (!time.Success) return null;
            if (Weekday().Match(clause) is { Success: true } weekday)
            {
                var wanted = (DayOfWeek)Array.IndexOf(Days, weekday.Groups["wd"].Value.ToLowerInvariant());
                for (var ahead = 0; ahead <= 7; ahead++)
                {
                    var day = localNow.DateTime.Date.AddDays(ahead);
                    if (day.DayOfWeek == wanted && Place(At(day)) > now) return (Place(At(day)), false);
                }
                return null;
            }
            var today = Place(At(localNow.DateTime));
            return (today > now ? today : Place(At(localNow.DateTime.AddDays(1))), false);
        }
        catch (ArgumentOutOfRangeException) { return null; }
    }

    /// <summary>When a limit is believed to lift: the reset plus two minutes, plus fifteen for a date-only reset; an unknown reset or
    /// one past eight days or already past is believed for sixty minutes.</summary>
    public static DateTimeOffset LiftsAt((DateTimeOffset At, bool DateOnly)? reset, DateTimeOffset now)
    {
        if (reset is not { } r || r.At - now > Furthest) return now + Unknown;
        var lifts = r.At + (r.DateOnly ? DateOnlyGrace : Past);
        return lifts > now ? lifts : now + Unknown;
    }
}
