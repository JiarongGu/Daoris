using System.Collections.Immutable;
using Daoris.Configuration;

namespace Daoris.Runtime;

/// <summary>Walk the allowed casts in order. Each candidate uses one account snapshot
/// for all its explain requests and carries forward the earliest usable reset.</summary>
internal abstract record MovePlan
{
    internal sealed record Candidate(Func<IReadOnlyDictionary<(string Provider, string? Account), AccountUsage>, MovePlan> Check) : MovePlan;
    internal sealed record Explain(Cast Cast, ImmutableArray<string> Except, Func<Given?, MovePlan> Answer) : MovePlan;
    internal sealed record Decision(SessionFact.Moved? Move, SessionFact.Waiting? Earlier) : MovePlan;

    static IEnumerable<(Cast Cast, LimitStep Why)> Candidates(Given given, Cast current, ImmutableArray<LimitStep> steps)
    {
        foreach (var step in steps)
        {
            if (step is LimitStep.Stop or LimitStep.Wait) yield break;
            if (step == LimitStep.Account && current.Account is null) continue;
            var choices = step == LimitStep.Agent ? given.Next : [current with { Account = null }];
            foreach (var cast in choices)
            {
                var candidate = given.Pinned && cast.Provider == current.Provider ? cast.OnAccount(current.Account) : cast;
                if (candidate is not null) yield return (candidate, step);
            }
        }
    }

    internal static MovePlan Choose(Session s, Cast current, AccountUsage.Reset wait, ImmutableArray<LimitStep> steps, Given given,
        DateTimeOffset now, int reserve, Func<Cast, Card?> describe)
    {
        var candidates = Candidates(given, current, steps).ToArray();
        return Next(0, null);

        MovePlan Next(int index, SessionFact.Waiting? earlier)
        {
            for (; index < candidates.Length; index++)
            {
                var (cast, why) = candidates[index];
                if (describe(cast) is not { } card || RunPlan.Resolve(card, cast, reserve) is not { Limit: > 0 } resolved) continue;
                var pinned = Window.Assemble(s.Entries, s.Delivered.Where(n => s.Entries[n - 1].Pinned), card.Seeding);
                if (RunPlan.Excess(pinned, new(s.NextNumber, Entry.Continue, "continue"), resolved.Limit) is not null) continue;
                return new Candidate(accounts => Check(resolved.Cast, card, why, index + 1, earlier, accounts));
            }
            return new Decision(null, earlier);
        }

        MovePlan Check(Cast target, Card card, LimitStep why, int next, SessionFact.Waiting? earlier,
            IReadOnlyDictionary<(string Provider, string? Account), AccountUsage> accounts)
        {
            var spent = accounts.Where(a => a.Key.Provider == target.Provider && a.Value.Limit?.Next > now)
                .Select(a => (a.Key.Account, Reset: a.Value.Limit!)).ToList();
            if (current.Provider == target.Provider)
            {
                spent.RemoveAll(a => a.Account == current.Account);
                spent.Add((current.Account, wait));
            }

            // A future choice is useful only if it beats the best reset already found.
            var times = spent.Select(a => a.Reset.Next).Where(t => t < (earlier?.Next ?? wait.Next)).Distinct().Order().Prepend(now).ToArray();
            return At(0);

            MovePlan At(int i)
            {
                if (i == times.Length) return Next(next, earlier);
                var blocked = spent.Where(a => a.Reset.Next > times[i]).Select(a => a.Account).ToArray();
                ImmutableArray<string> except = [.. blocked.OfType<string>()];
                return new Explain(target, except, choice =>
                {
                    if (choice is null) return Next(next, earlier);
                    if (RunPlan.Unavailable(choice, card) is not null || blocked.Contains(choice.Cast.Account)) return At(i + 1);
                    if (choice.Cast == current) return Next(next, earlier);
                    var move = new SessionFact.Moved(s.Id, current, choice.Cast, why, choice.Pinned, except);
                    if (times[i] == now) return new Decision(move, null);
                    var reset = spent.Single(a => a.Account == choice.Cast.Account).Reset;
                    return Next(next, reset.Waiting(s.Id, move));
                });
            }
        }
    }
}
