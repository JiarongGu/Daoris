using System.Collections.Immutable;
using Daoris.Configuration;

namespace Daoris.Runtime;

public sealed partial class RuntimeService
{
    sealed record Spent(string? Account, AccountUsage.Reset Reset);

    Cast Effective(Cast cast) => cast.Model is not null ? cast : cast with { Model = Provider(cast).Item2?.Resolve(null)?.Name };

    IEnumerable<Spent> Excluded(Cast cast, DateTimeOffset now)
    {
        foreach (var ((provider, account), usage) in Accounts)
            if (provider == cast.Provider && usage.For(cast.Model) is { } reset && reset.Next > now)
                yield return new(account, reset);
    }

    IEnumerable<string> SpentNames(Cast cast, DateTimeOffset now) => Excluded(Effective(cast), now).Select(a => a.Account).OfType<string>();

    async Task<Given> ExplainAsync(Session s, Cast? cast, IEnumerable<string> except, CancellationToken ct)
    {
        var answer = await Configured(ConfigurationService.Explain, s.Id, s.Attempt, s.Role, s.Place, ct, cast, except).ConfigureAwait(false);
        if (answer.Reply?.Message is { Kind: ConfigurationService.Explained } reply) return Given.FromBody(reply.Body);
        ct.ThrowIfCancellationRequested();
        throw new InvalidOperationException(answer.Reply?.Message.Text ?? Machine.Why(answer));
    }

    async Task<ImmutableArray<string>> ExclusionsAsync(Session s, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        if (s.Wait is not null || !Accounts.Values.Any(a => a.Limit?.Next > now || a.Families.Values.Any(f => f.Next > now))) return [];
        var cast = s.Asked ?? (await ExplainAsync(s, null, [], ct).ConfigureAwait(false)).Cast;
        return [.. SpentNames(cast, now)];
    }

    static IEnumerable<(Cast Cast, LimitStep Why)> Candidates(Given given, Cast current, ImmutableArray<LimitStep> steps)
    {
        foreach (var step in Limit.Moves(steps))
        {
            if (step == LimitStep.Account && !given.Pinned && current.Account is not null)
                yield return (current with { Account = null }, step);
            if (step == LimitStep.Agent)
                foreach (var cast in given.Next)
                    if (!given.Pinned || cast.Provider != current.Provider || cast.Account == current.Account)
                        yield return (cast, step);
        }
    }

    async Task<(SessionFact.Moved? Move, SessionFact.Waiting? Earlier)> ChooseAsync(Session s, Life life,
        ImmutableArray<LimitStep> steps, DateTimeOffset now)
    {
        var current = s.Runs[^1].Cast;
        var wait = s.Wait ?? s.Limit!.Wait(s.Id, now);
        SessionFact.Waiting? earlier = null;
        foreach (var (cast, why) in Candidates(life.Given!, current, steps))
        {
            var target = Effective(cast);
            var spent = Excluded(target, now).ToList();
            if (current.Provider == target.Provider && (s.Limit!.Family is null || target.Model == current.Model))
            {
                spent.RemoveAll(a => a.Account == current.Account);
                spent.Add(new(current.Account, new(wait.Until, wait.Next)));
            }
            var times = spent.Select(a => a.Reset.Next).Where(t => t < (earlier ?? wait).Next).Distinct().Order().Prepend(now);
            foreach (var time in times)
            {
                var blocked = spent.Where(a => a.Reset.Next > time).Select(a => a.Account).ToArray();
                ImmutableArray<string> except = [.. blocked.OfType<string>()];
                var choice = await ExplainAsync(s, cast, except, life.Token).ConfigureAwait(false);
                if (choice.Refusal is not null || blocked.Contains(choice.Cast.Account)) continue;
                var to = Effective(choice.Cast);
                if (to == current) break;
                var move = new SessionFact.Moved(s.Id, current, to, why, choice.Pinned, except);
                if (time == now) return (move, null);
                var reset = spent.Single(a => a.Account == to.Account).Reset;
                earlier = wait with { Account = to.Account, Until = reset.Until, Probe = reset.Until is null, Next = reset.Next, OnReset = move };
                break;
            }
        }
        return (null, earlier);
    }
}
