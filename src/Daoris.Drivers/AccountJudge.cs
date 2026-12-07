namespace Daoris.Drivers;

public enum AccountState { Off, SignedOut, ExtraBilling, SpendCapped, Limited, Unclear, NearLimit, Ready }

/// <summary>`Label` is what the owner called the account, if they did; the key is `Id` and `Number` is the account's place among those of its kind (1 and up; a record with none is of an earlier shape and is not read). Numbers are not reused: the file keeps the highest each kind issued, so a removed account's number stays spent.</summary>
internal sealed record AccountFact(string Id, string Agent, string? Label, int Number, string Folder, DateTimeOffset Added, bool On, bool SignedIn, bool AllowExtra,
    int FailCount, DateTimeOffset? RetryAt, string? Note, AccountUsage? Usage = null, DateTimeOffset? SignedInAt = null);

internal sealed record AccountUsage(IReadOnlyList<WindowFact> Windows, string? Plan = null, AccountBalances? Balances = null, bool SpendCapped = false);

/// <summary>State and choice are pure functions of the stored facts and the time: nothing derived is stored.</summary>
internal static class AccountJudge
{
    const double NearShare = 0.9, TieShare = 0.05;

    public static AccountState State(AccountFact account, DateTimeOffset now)
    {
        if (!account.On) return AccountState.Off;
        if (!account.SignedIn) return AccountState.SignedOut;
        if (!account.AllowExtra && Live(account, now).Any(w => w.Window.Extra && w.Window.UsedShare > 0)) return AccountState.ExtraBilling;
        if (account.Usage?.SpendCapped == true) return AccountState.SpendCapped;   // blocked with no reset, until a read says otherwise
        var quotas = Quotas(account, now).ToList();
        var full = quotas.Where(w => w.UsedShare >= 1).ToList();
        if (account.RetryAt > now || full.Any(w => w.ResetsAt is not null)) return AccountState.Limited;
        if (full.Count > 0) return AccountState.Unclear;
        return quotas.Any(w => w.UsedShare >= NearShare) ? AccountState.NearLimit : AccountState.Ready;
    }

    /// <summary>When a limited account is believed open again: the latest of its stored wait and its full windows' resets.</summary>
    public static DateTimeOffset? LimitedUntil(AccountFact account, DateTimeOffset now) =>
        Quotas(account, now).Where(w => w.UsedShare >= 1 && w.ResetsAt is not null)
            .Select(w => w.ResetsAt).Append(account.RetryAt > now ? account.RetryAt : null).Max();

    /// <summary>The fullest of the live quota windows, 0 to 1. Explicit extra usage and limit messages for one model family stand apart.</summary>
    public static double UsedShare(AccountFact account, DateTimeOffset now) => 1 - Headroom(account, now);

    /// <summary>Most headroom among the accounts of the agent that are on, signed in and unblocked; a tie within five points goes to
    /// the weekly window that lapses first. An account whose own model family is limited is passed over for that family only.</summary>
    public static AccountFact? Choose(IEnumerable<AccountFact> accounts, string accountKey, string? family, DateTimeOffset now)
    {
        var open = accounts
            .Where(a => a.Agent == accountKey && State(a, now) is AccountState.Ready or AccountState.NearLimit)
            .Where(a => family is null || !Live(a, now).Any(w => IsFamilyLimit(w) && string.Equals(w.Window.Bucket!.Name, family, StringComparison.OrdinalIgnoreCase)))
            .Select(a => (Account: a, Headroom: Headroom(a, now)))
            .ToList();
        if (open.Count == 0) return null;
        var best = open.Max(o => o.Headroom);
        return open.Where(o => o.Headroom >= best - TieShare)
            .OrderBy(o => WeeklyLapse(o.Account, now)).ThenBy(o => o.Account.Id, StringComparer.Ordinal)
            .First().Account;
    }

    static double Headroom(AccountFact account, DateTimeOffset now) =>
        1 - Quotas(account, now).Select(w => w.UsedShare).DefaultIfEmpty(0).Max();

    static IEnumerable<WindowUse> Quotas(AccountFact account, DateTimeOffset now) =>
        Live(account, now).Where(w => !IsFamilyLimit(w) && !w.Window.Extra).Select(w => w.Window);

    static DateTimeOffset WeeklyLapse(AccountFact account, DateTimeOffset now) =>
        Live(account, now).Where(w => IsWeekly(w) && w.Window.ResetsAt is not null)
            .Select(w => w.Window.ResetsAt!.Value).DefaultIfEmpty(DateTimeOffset.MaxValue).Min();

    /// <summary>The windows that hold now, before their reset.</summary>
    public static IEnumerable<WindowFact> Live(AccountFact account, DateTimeOffset now) =>
        Windows(account).Where(w => w.Window.ResetsAt is null || w.Window.ResetsAt > now);

    /// <summary>The read windows whose reset has passed: each is free since its reset, which the rows say, and nothing stored is rewritten for it.</summary>
    public static IEnumerable<WindowFact> Lapsed(AccountFact account, DateTimeOffset now) =>
        Windows(account).Where(w => w.Source is not null && w.Window.ResetsAt <= now);

    /// <summary>When the account's usage was last read (a limit message is no read), or null for never.</summary>
    public static DateTimeOffset? ReadAt(AccountFact account) =>
        Windows(account).Where(w => w.Source is not null).Select(w => (DateTimeOffset?)w.ObservedAt).Append(account.Usage?.Balances?.At).Max();

    static IReadOnlyList<WindowFact> Windows(AccountFact account) => account.Usage?.Windows ?? [];

    /// <summary>The windows an account's closed line shows (at most two), in their slots' order: the five-hour and the weekly where it has them, then the fullest of the rest; a weekly one
    /// last. The rule sits beside the judge, so the line and the judge read the same windows.</summary>
    public static List<WindowFact> Glanced(IEnumerable<WindowFact> windows, DateTimeOffset now)
    {
        var all = windows.ToList();
        var known = all.Where(w => IsShort(w) || IsWeekly(w)).OrderBy(IsWeekly).ToList();
        return [.. known.Concat(all.Except(known).OrderByDescending(w => w.Window.ResetsAt <= now ? 0 : w.Window.UsedShare)
            .ThenBy(Name, StringComparer.Ordinal)).Take(2).OrderBy(IsWeekly)];
    }

    /// <summary>The slot a glanced window stands in on the line, by its place in <see cref="Glanced"/>: the second in the late one, and a weekly one alone there too, so the weekly stands in the
    /// same place whether or not the account has a five-hour window. No two share a slot.</summary>
    public static string? GlanceClass(List<WindowFact> glanced, WindowFact window) =>
        glanced.IndexOf(window) switch { < 0 => null, 1 => "glance-late", _ => glanced.Count == 1 && IsWeekly(window) ? "glance-late" : "glance" };

    /// <summary>The slots, by the one rule: a window of five hours or less (bucketless) is the short one, a longer one the weekly, whatever its exact length.</summary>
    static bool IsShort(WindowFact window) => window.Window.Length <= WindowUse.FiveHours && window.Window.Bucket is null;

    static bool IsWeekly(WindowFact window) => window.Window.Length > WindowUse.FiveHours;

    /// <summary>The full name of a window: the row's id and the order of a tie.</summary>
    public static string Name(WindowFact fact)
    {
        var window = fact.Window;
        if (fact.Source is null) return window.Bucket is { } family ? $"family:{family.Name}" : "limit";
        if (window.Extra) return "extra";
        var slot = window.Length switch
        {
            var length when length == WindowUse.FiveHours => "five_hour",
            var length when length == WindowUse.Week => "seven_day",
            { } length => $"duration/{length.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture)}",
            _ when window.Label is { } label => $"label/{Uri.EscapeDataString(label)}",
            _ => "unknown",
        };
        if (window.Bucket is not { } bucket) return slot;
        // The Claude rows keep their identifiers: their per-model weeks are named for the model.
        if (bucket.Group == UsageReads.ClaudeModelGroup && slot is "five_hour" or "seven_day") return $"{slot}_{bucket.Name}";
        return $"bucket/{(bucket.Group is { } group ? $"group-{Uri.EscapeDataString(group)}" : "")}/{Uri.EscapeDataString(bucket.Name)}/{slot}";
    }

    static bool IsFamilyLimit(WindowFact window) => window.Source is null && window.Window.Bucket is not null;
}
