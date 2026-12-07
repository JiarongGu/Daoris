using System.Text.Json.Serialization;
using Daoris.Kernel.Rows;

namespace Daoris.Drivers;

public enum UsageSource
{
    [JsonStringEnumMemberName("cli")] Cli,
    [JsonStringEnumMemberName("app-server")] AppServer,
    [JsonStringEnumMemberName("session")] Session,
}

/// <summary>What one read came to. A skipped read can name the source it would have asked.</summary>
public sealed record UsageRead
{
    public Used? Used { get; }
    public UsageFailure? Failure { get; }
    public UsageSource? Source { get; }
    public Words? Why => Failure?.Words;

    public UsageRead(Used used) => (Used, Source) = (used, used.Source);
    public UsageRead(UsageFailure failure, UsageSource? source = null) => (Failure, Source) = (failure, source);
}

/// <summary>An account's usage as reported, with its source and the plan where given. A pay-as-you-go account can report balances alone. SpendCapped is the provider's own word that the workspace's spend cap is reached: a hard block, not a balance.</summary>
public sealed record Used(DateTimeOffset At, IReadOnlyList<WindowUse> Windows, UsageSource Source, string? Plan = null,
    ExtraUsageBalance? Extra = null, IReadOnlyList<PrepaidBalanceEntry>? Prepaid = null, bool SpendCapped = false) : RunFact(At)
{
    internal bool HasUsage => Windows.Count > 0 || Extra is not null || Prepaid is not null;
}

public sealed record UsageBucket(string Name, string? Group = null);

/// <summary>A quota share and its period. A provider can label a period of unknown length. Extra marks the provider's explicit extra-usage share.</summary>
public sealed record WindowUse(TimeSpan? Length, double UsedShare, DateTimeOffset? ResetsAt, string? Label = null, UsageBucket? Bucket = null, bool Extra = false)
{
    internal static readonly TimeSpan FiveHours = TimeSpan.FromHours(5), Week = TimeSpan.FromDays(7);
    public double UsedShare { get; } = double.IsNaN(UsedShare) ? 0 : Math.Clamp(UsedShare, 0, 1);
    internal (TimeSpan? Length, string? Label, UsageBucket? Bucket, bool Extra) Key => (Length, Length is null ? Label : null, Bucket, Extra);
}

/// <summary>The latest reading of a window. A limit message has no reading source.</summary>
public sealed record WindowFact(WindowUse Window, DateTimeOffset ObservedAt, UsageSource? Source);

[JsonPolymorphic(TypeDiscriminatorPropertyName = "unit")]
[JsonDerivedType(typeof(CurrencyBalance), "currency")]
[JsonDerivedType(typeof(CreditBalance), "credits")]
public abstract record ExtraUsageBalance;

public sealed record CurrencyBalance(string CurrencyCode, decimal? Balance, decimal? Spent, decimal? Limit) : ExtraUsageBalance;
public sealed record CreditBalance(decimal? Balance, bool Unlimited) : ExtraUsageBalance;
public sealed record PrepaidBalanceEntry(string CurrencyCode, decimal Total, decimal Granted, decimal ToppedUp);

/// <summary>The balances and their time of observation, which can differ from the latest quota window's.</summary>
public sealed record AccountBalances(DateTimeOffset At, UsageSource Source, ExtraUsageBalance? Extra, IReadOnlyList<PrepaidBalanceEntry>? Prepaid);
