using System.Collections.Immutable;
using Daoris.Configuration;

namespace Daoris.Runtime;

public sealed partial class RuntimeService
{
    sealed record Spent(string? Account, AccountUsage.Reset Reset);

    IEnumerable<Spent> Excluded(Cast cast, DateTimeOffset now)
    {
        foreach (var ((provider, account), usage) in Accounts)
            if (provider == cast.Provider && usage.For(cast.Model) is { } reset && reset.Next > now)
                yield return new(account, reset);
    }

    async Task<(Given? Choice, string? Error)> ExplainAsync(Session s, Cast cast, IEnumerable<string>? except, CancellationToken ct, bool automatic = false)
    {
        var answer = await Configured(ConfigurationService.Explain, s.Id, s.Attempt, s.Role, s.Place, ct, cast, except, automatic: automatic).ConfigureAwait(false);
        if (answer.Reply?.Message is { Kind: ConfigurationService.Explained } reply) return (Given.FromBody(reply.Body), null);
        return (null, answer.Reply?.Message.Text ?? Machine.Why(answer));
    }

    static IEnumerable<(Cast Cast, LimitStep Why)> Candidates(Given given, Cast current, ImmutableArray<LimitStep> steps)
    {
        foreach (var step in Limit.Moves(steps))
        {
            if (step == LimitStep.Account && current.Account is null) continue;
            var choices = step == LimitStep.Agent ? given.Next : [current with { Account = null }];
            foreach (var cast in choices)
            {
                var candidate = given.Pinned && cast.Provider == current.Provider ? cast.OnAccount(current.Account) : cast;
                if (candidate is not null) yield return (candidate, step);
            }
        }
    }

    async Task<(SessionFact.Moved? Move, SessionFact.Waiting? Earlier)> ChooseAsync(Session s, Life life,
        ImmutableArray<LimitStep> steps, DateTimeOffset now)
    {
        var current = s.Runs[^1].Cast;
        var wait = s.Limit!.Wait(s.LimitedAt);
        SessionFact.Waiting? earlier = null;
        foreach (var (cast, why) in Candidates(life.Given!, current, steps))
        {
            if (Provider(cast).Item2 is not { } card || RunPlan.Resolve(card, cast, policy.Reserve) is not { Limit: > 0 } resolved) continue;
            var pinned = Window.Assemble(s.Entries, s.Delivered.Where(n => s.Entries[n - 1].Pinned), card.Seeding);
            if (RunPlan.Excess(pinned, Machine.Continue(s).Entry, resolved.Limit) is not null) continue;
            var target = resolved.Cast;
            var spent = Excluded(target, now).ToList();
            if (current.Provider == target.Provider && (s.Limit!.Family is null || target.Model == current.Model))
            {
                spent.RemoveAll(a => a.Account == current.Account);
                spent.Add(new(current.Account, wait));
            }
            var times = spent.Select(a => a.Reset.Next).Where(t => t < (earlier?.Next ?? wait.Next)).Distinct().Order().Prepend(now);
            foreach (var time in times)
            {
                var blocked = spent.Where(a => a.Reset.Next > time).Select(a => a.Account).ToArray();
                ImmutableArray<string> except = [.. blocked.OfType<string>()];
                var (choice, _) = await ExplainAsync(s, target, except, life.Token).ConfigureAwait(false);
                life.Token.ThrowIfCancellationRequested();
                if (choice is null) break;
                if (Unavailable(choice, card) is not null || blocked.Contains(choice.Cast.Account)) continue;
                var to = choice.Cast;
                if (to == current) break;
                var move = new SessionFact.Moved(s.Id, current, to, why, choice.Pinned, except);
                if (time == now) return (move, null);
                var reset = spent.Single(a => a.Account == to.Account).Reset;
                earlier = reset.Waiting(s.Id, move);
                break;
            }
        }
        return (null, earlier);
    }
}
