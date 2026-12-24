using System.Collections.Immutable;

namespace Daoris.Kernel;

/// <summary>What one of the charter's services does on the bus at this moment, itself and through the consumers it opened. Consumer is the service's own id in
/// this run. A service whose handle is gone has none of these, whatever its groups still hold for the next to join.</summary>
public sealed record ServiceStanding(long Consumer, ImmutableArray<GroupStanding> Groups);

/// <summary>One group a service has an attached member in. InHand counts the takes that service's members hold. Waiting counts what the group has yet to begin,
/// and Had what it was given in this run, the last at LastAt: those are the group's, whichever member had them.</summary>
public sealed record GroupStanding(Group Group, int InHand, int Waiting, long Had, DateTimeOffset? LastAt);

public static partial class Core
{
    /// <summary>Who stands where (note 100). A membership counts only with its handle: a detached service keeps its place in a taking group for the rest of the
    /// run, and nobody reads there. An interceptor's place counts by the same rule that decides whom a message is held for.</summary>
    internal static IReadOnlyList<ServiceStanding> Standings(State s, IReadOnlySet<long> attached,
        IReadOnlyDictionary<string, (long Count, DateTimeOffset At)> had)
    {
        var places = s.Joined.Where(j => attached.Contains(j.Key) && s.Live(j.Key))
            .SelectMany(j => j.Value, (j, name) => (Service: Root(s, j.Key), Name: name)).Distinct().ToLookup(p => p.Service, p => p.Name);
        var inHand = s.Takes.Values.Where(t => t.Group is not null && attached.Contains(t.Taker))
            .CountBy(t => (Service: Root(s, t.Taker), Name: t.Group!)).ToDictionary();
        GroupStanding Of(long service, string name) => new(s.Groups[name], inHand.GetValueOrDefault((service, name)), s.Rows(new(name)).Count,
            had.GetValueOrDefault(name).Count, had.TryGetValue(name, out var last) ? last.At : null);
        return [.. s.Members.Where(attached.Contains).Select(service =>
            new ServiceStanding(service, [.. places[service].Order(StringComparer.Ordinal).Select(name => Of(service, name))]))];
    }
}
