using System.Collections.Immutable;
using System.Globalization;

namespace Daoris.Runtime;

/// <summary>One finished turn, with what its provider last told of it. What nobody told stays unknown. It is never zero.</summary>
public sealed record TurnReading(string Session, int Turn, DateTimeOffset Ended, DateTimeOffset? At,
    long? Input, long? Output, Report.ReportedCost? Cost);

/// <summary>A day's turns of one login, repository, role and model. The sums hold what was told of tokens. A provider's amount of money has a scope of its
/// own and stays with its turn.</summary>
public sealed record UsageDay(string Day, string Provider, string? Account, string? Repository, string Role, string? Model,
    long? Input, long? Output, IReadOnlyList<TurnReading> Readings);

/// <summary>What a turn's use is counted under: the login that paid, whatever its home is called now, and the work it was for.</summary>
public readonly record struct UsageScope(AccountScope Login, string? Repository, string Role, string? Model);

/// <summary>What the turns of every conversation used, added up the same for any host. A provider reports a turn's totals so far, each report in place
/// of the one before, so a turn is counted once, when it ends.</summary>
public sealed class UsageLedger
{
    public readonly record struct Key(string Day, UsageScope Scope);
    readonly Dictionary<string, (int Run, int Turn, Report.Usage Usage, DateTimeOffset At)> latest = [];
    readonly Dictionary<Key, UsageDay> days = [];
    public IReadOnlyDictionary<Key, UsageDay> Days => days;

    /// <summary>What a turn used so far.</summary>
    /// <param name="turn">The turn the report came in. A report read back from a record does not name it itself.</param>
    public void Report(string session, int run, int turn, Report.Usage usage, DateTimeOffset at) => latest[session] = (run, turn, usage, at);

    /// <summary>Count a turn that ended.</summary>
    /// <param name="account">What the login's home is called now.</param>
    /// <returns>Where it was counted.</returns>
    public Key Ended(string session, int run, int turn, DateTimeOffset at, UsageScope scope, string? account)
    {
        latest.Remove(session, out var last);
        var told = (last.Run, last.Turn) == (run, turn) ? last.Usage : null;
        var reading = new TurnReading(session, turn, at, told is null ? null : last.At, told?.Input, told?.Output, told?.Cost);
        var key = new Key(at.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), scope);
        var day = days.GetValueOrDefault(key);
        static long? Add(long? sum, long? count) => count is null ? sum : (sum ?? 0) + count;
        days[key] = new(key.Day, scope.Login.Provider, account, scope.Repository, scope.Role, scope.Model,
            Add(day?.Input, reading.Input), Add(day?.Output, reading.Output),
            (day?.Readings as ImmutableList<TurnReading> ?? []).Add(reading));
        return key;
    }
}
