using System.Collections.Immutable;
using Daoris.Runtime;

namespace Daoris.Views;

public sealed record TurnReading(string Session, int Turn, DateTimeOffset Ended, DateTimeOffset? At,
    long? Input, long? Output, Report.ReportedCost? Cost);

public sealed record UsageDay(string Day, string Provider, string? Account, string? Repository, string Role, string? Model,
    long? Input, long? Output, IReadOnlyList<TurnReading> Readings);

/// <summary>Usage reports replace one another until the matching turn ends. Only add reported
/// token counts. A provider's monetary total has its own scope and stays with its reading.</summary>
sealed class TurnUsage
{
    readonly Dictionary<string, (SessionFact.Used Used, DateTimeOffset At)> latest = [];
    readonly record struct Key(string Day, string Provider, string? Account, string? Id, string? Repo, string Role, string? Model);
    readonly Dictionary<Key, Row> groups = [];
    public IEnumerable<Row> Rows => groups.Values;

    public void Apply(Session session, Observation read)
    {
        if (read.Fact is SessionFact.Used used)
        {
            latest[session.Id] = (used, read.At);
            return;
        }
        var end = (SessionFact.TurnEnded)read.Fact;
        latest.Remove(session.Id, out var pending);
        if (session.Runs.LastOrDefault() is not { } run || run.Run != end.Run) return;
        var reading = pending.Used is { } last && last.Run == end.Run && last.Turn == end.Turn ? last.Usage : null;
        var turn = new TurnReading(session.Id, end.Turn, read.At, reading is null ? null : pending.At,
            reading?.Input, reading?.Output, reading?.Cost);
        var day = read.At.UtcDateTime.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var scope = session.Limits.Observed(end);
        var provider = scope.Provider;
        var account = end.Ran?.Account ?? run.Cast.Account;
        var key = new Key(day, provider, account, scope.Id,
            session.Place.Repository, session.Role, end.Ran?.Model);
        var prior = groups.GetValueOrDefault(key);
        var totals = prior?.Usage;
        var turns = totals?.Readings as ImmutableList<TurnReading> ?? ImmutableList<TurnReading>.Empty;
        static long? Add(long? sum, long? count) => count is null ? sum : (sum ?? 0) + count;
        groups[key] = new(prior?.Id ?? $"usage/{read.Seq}", "usage", read.Pos, new("usage"),
            prior?.Since ?? read.At, read.At, new(read.Seq))
        {
            Usage = new(day, provider, account, key.Repo, session.Role, key.Model,
                Add(totals?.Input, turn.Input), Add(totals?.Output, turn.Output), turns.Add(turn)),
        };
    }
}
