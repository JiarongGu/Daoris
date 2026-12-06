using System.Globalization;
using Daoris.Kernel.Rows;

namespace Daoris.Agents;

public enum UsageFailureKind
{
    MissingCredentials, StaleToken, DelegatedRefreshRequired, Network, Server, Parse, RateLimited, CliUnavailable, UsageUnavailable, Unknown,
}

/// <summary>One read failure and the catalogue words for the circumstances in which it happened.</summary>
public sealed record UsageFailure(UsageFailureKind Kind, Words Words)
{
    internal const string MissingCredentialsKey = "agents.read.missing-credentials", StaleTokenKey = "agents.read.dead-login",
        DelegatedRefreshKey = "agents.read.expiring", NetworkKey = "agents.read.network", ServerKey = "agents.read.server",
        ParseKey = "agents.read.parse", RateLimitedKey = "agents.read.rate-limited", CliUnavailableKey = "agents.read.not-started",
        UsageUnavailableKey = "agents.read.empty", UnknownKey = "agents.read.unknown";
    internal const string NoProbeKey = "agents.read.no-probe", MachineExpiringKey = "agents.read.machine-expiring",
        LimitedKey = "agents.read.limited", BackoffKey = "agents.read.backoff", TimeoutKey = "agents.read.timeout",
        ExitedKey = "agents.read.exited", ExitedBareKey = "agents.read.exited-bare";

    public static UsageFailure Of(UsageFailureKind kind) => new(kind, new Words(kind switch
    {
        UsageFailureKind.MissingCredentials => MissingCredentialsKey,
        UsageFailureKind.StaleToken => StaleTokenKey,
        UsageFailureKind.DelegatedRefreshRequired => DelegatedRefreshKey,
        UsageFailureKind.Network => NetworkKey,
        UsageFailureKind.Server => ServerKey,
        UsageFailureKind.Parse => ParseKey,
        UsageFailureKind.RateLimited => RateLimitedKey,
        UsageFailureKind.CliUnavailable => CliUnavailableKey,
        UsageFailureKind.UsageUnavailable => UsageUnavailableKey,
        _ => UnknownKey,
    }));

    internal static UsageFailure NoProbe => new(UsageFailureKind.UsageUnavailable, new Words(NoProbeKey));
    internal static UsageFailure MachineExpiring => new(UsageFailureKind.DelegatedRefreshRequired, new Words(MachineExpiringKey));

    internal static UsageFailure Limited(DateTimeOffset until) =>
        new(UsageFailureKind.RateLimited, new Words(LimitedKey, Times: new Dictionary<string, DateTimeOffset> { ["until"] = until }));

    internal static UsageFailure BackingOff(int count, DateTimeOffset until, UsageFailure last) =>
        last with { Words = new(BackoffKey, new Dictionary<string, string> { ["n"] = count.ToString(CultureInfo.InvariantCulture) },
            new Dictionary<string, Words> { ["last"] = last.Words }, new Dictionary<string, DateTimeOffset> { ["until"] = until }) };

    internal static UsageFailure TimedOut(TimeSpan timeout) =>
        new(UsageFailureKind.Unknown, new Words(TimeoutKey, new Dictionary<string, string> { ["seconds"] = ((int)timeout.TotalSeconds).ToString(CultureInfo.InvariantCulture) }));

    internal static UsageFailure Exited(int code, string? last)
    {
        var args = new Dictionary<string, string> { ["code"] = code.ToString(CultureInfo.InvariantCulture) };
        if (last is not null) args["last"] = Redaction.Line(last);
        return new(UsageFailureKind.Unknown, new Words(last is null ? ExitedBareKey : ExitedKey, args));
    }
}
