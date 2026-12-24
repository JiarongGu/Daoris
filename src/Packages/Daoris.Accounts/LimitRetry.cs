namespace Daoris.Runtime;

/// <summary>When an account at its limit is tried again (note 218). The runtime waits by it and the window shows it.</summary>
public static class LimitRetry
{
    /// <summary>What is allowed past a reset the provider named, for clocks that differ.</summary>
    public static readonly TimeSpan Skew = TimeSpan.FromSeconds(5);

    /// <summary>The next try where no reset is known: 15 minutes on, and twice as long after each try that failed, up to 4 hours.</summary>
    public static DateTimeOffset Probe(DateTimeOffset from, int failed = 0) => from.AddMinutes(15 << Math.Min(failed, 4));
}

/// <summary>Until when an account is at its limit.</summary>
/// <param name="Known">The provider named the time. Otherwise it is when the account is tried again, and may be found full.</param>
public sealed record AccountHold(DateTimeOffset Until, bool Known);
