namespace Daoris.Agents;

public enum AccountState { Off, SignedOut, ExtraBilling, Limited, Unclear, NearLimit, Ready }

/// <summary>The latest reading of one usage window of an account. Source is where it came from: a limit message or a readout.</summary>
public sealed record WindowFact(string Window, double UsedShare, DateTimeOffset? ResetsAt, DateTimeOffset ObservedAt, string Source);

/// <summary>`Label` is what the owner called the account, if they did; the key is `Id` and `Number` is the account's place among those of its kind (1 and up; a record with none is of an earlier shape and is not read). Numbers are not reused: the file keeps the highest each kind issued, so a removed account's number stays spent.</summary>
internal sealed record AccountFact(string Id, string Agent, string? Label, int Number, string Folder, DateTimeOffset Added, bool On, bool SignedIn, bool AllowExtra,
    int FailCount, DateTimeOffset? RetryAt, string? Note, IReadOnlyList<WindowFact> Windows, string? Plan = null, DateTimeOffset? SignedInAt = null);

/// <summary>State and choice are pure functions of the stored facts and the time: nothing derived is stored.</summary>
internal static class AccountJudge
{
    public const string LimitWindow = "limit", ExtraWindow = "extra", FamilyPrefix = "family:", WeeklyPrefix = "seven_day";
    const double NearShare = 0.9, TieShare = 0.05;

    public static AccountState State(AccountFact account, DateTimeOffset now)
    {
        var live = Live(account, now).Where(w => !IsFamily(w)).ToList();
        if (!account.On) return AccountState.Off;
        if (!account.SignedIn) return AccountState.SignedOut;
        if (!account.AllowExtra && live.Any(w => w.Window == ExtraWindow && w.UsedShare > 0)) return AccountState.ExtraBilling;
        var full = live.Where(w => w.Window != ExtraWindow && w.UsedShare >= 1).ToList();
        if (account.RetryAt > now || full.Any(w => w.ResetsAt is not null)) return AccountState.Limited;
        if (full.Count > 0) return AccountState.Unclear;
        return live.Any(w => w.Window != ExtraWindow && w.UsedShare >= NearShare) ? AccountState.NearLimit : AccountState.Ready;
    }

    /// <summary>When a limited account is believed open again: the latest of its stored wait and its full windows' resets.</summary>
    public static DateTimeOffset? LimitedUntil(AccountFact account, DateTimeOffset now) =>
        Live(account, now).Where(w => !IsFamily(w) && w.Window != ExtraWindow && w.UsedShare >= 1 && w.ResetsAt is not null)
            .Select(w => w.ResetsAt).Append(account.RetryAt > now ? account.RetryAt : null).Max();

    /// <summary>The fullest of the live windows, 0 to 1, the extra window and a model family's apart.</summary>
    public static double UsedShare(AccountFact account, DateTimeOffset now) => 1 - Headroom(account, now);

    /// <summary>Most headroom among the accounts of the agent that are on, signed in and unblocked; a tie within five points goes to
    /// the weekly window that lapses first. An account whose own model family is limited is passed over for that family only.</summary>
    public static AccountFact? Choose(IEnumerable<AccountFact> accounts, string accountKey, string? family, DateTimeOffset now)
    {
        var open = accounts
            .Where(a => a.Agent == accountKey && State(a, now) is AccountState.Ready or AccountState.NearLimit)
            .Where(a => family is null || !Live(a, now).Any(w => w.Window.Equals(FamilyPrefix + family, StringComparison.OrdinalIgnoreCase) && w.UsedShare >= 1))
            .Select(a => (Account: a, Headroom: Headroom(a, now)))
            .ToList();
        if (open.Count == 0) return null;
        var best = open.Max(o => o.Headroom);
        return open.Where(o => o.Headroom >= best - TieShare)
            .OrderBy(o => WeeklyLapse(o.Account, now)).ThenBy(o => o.Account.Id, StringComparer.Ordinal)
            .First().Account;
    }

    static double Headroom(AccountFact account, DateTimeOffset now) =>
        1 - Live(account, now).Where(w => !IsFamily(w) && w.Window != ExtraWindow).Select(w => w.UsedShare).DefaultIfEmpty(0).Max();

    static DateTimeOffset WeeklyLapse(AccountFact account, DateTimeOffset now) =>
        Live(account, now).Where(w => w.Window.StartsWith(WeeklyPrefix, StringComparison.Ordinal) && w.ResetsAt is not null)
            .Select(w => w.ResetsAt!.Value).DefaultIfEmpty(DateTimeOffset.MaxValue).Min();

    /// <summary>The windows that hold now: one past its reset has lapsed, counts as empty and is shown nowhere.</summary>
    public static IEnumerable<WindowFact> Live(AccountFact account, DateTimeOffset now) =>
        account.Windows.Where(w => w.ResetsAt is null || w.ResetsAt > now);

    /// <summary>The read windows whose reset has passed: each is free since its reset, which the rows say, and nothing stored is rewritten for it.</summary>
    public static IEnumerable<WindowFact> Lapsed(AccountFact account, DateTimeOffset now) =>
        account.Windows.Where(w => w.Source == "readout" && w.ResetsAt <= now);

    /// <summary>When the account's usage was last read (a limit message is no read), or null for never.</summary>
    public static DateTimeOffset? ReadAt(AccountFact account) =>
        account.Windows.Where(w => w.Source == "readout").Select(w => (DateTimeOffset?)w.ObservedAt).Max();

    /// <summary>The windows an account's closed line shows (at most two), in their slots' order: the five-hour and the weekly where it has them, then the fullest of the rest; a weekly one
    /// last. The rule sits beside the judge, so the line and the judge read the same windows.</summary>
    public static IReadOnlyList<string> Glanced(IEnumerable<WindowFact> windows)
    {
        var all = windows.ToList();
        var known = all.Where(w => w.Window == "five_hour" || IsWeekly(w.Window)).OrderBy(w => IsWeekly(w.Window)).ToList();
        return [.. known.Concat(all.Except(known).OrderByDescending(w => w.UsedShare).ThenBy(w => w.Window, StringComparer.Ordinal)).Take(2).Select(w => w.Window).OrderBy(IsWeekly)];
    }

    /// <summary>The slot a glanced window stands in on the line, by its place in <see cref="Glanced"/>: the second in the late one, and a weekly one alone there too, so the weekly stands in the
    /// same place whether or not the account has a five-hour window. No two share a slot.</summary>
    public static string? GlanceClass(IReadOnlyList<string> glanced, string window) =>
        glanced.ToList().IndexOf(window) switch { < 0 => null, 1 => "glance-late", _ => glanced.Count == 1 && IsWeekly(window) ? "glance-late" : "glance" };

    static bool IsWeekly(string window) => window.StartsWith(WeeklyPrefix, StringComparison.Ordinal);

    static bool IsFamily(WindowFact window) => window.Window.StartsWith(FamilyPrefix, StringComparison.Ordinal);
}
