using System.Collections.Immutable;
using Daoris.Configuration;

namespace Daoris.Runtime;

/// <summary>Walk the allowed casts in order. Each candidate uses one account snapshot
/// for all its explain requests and carries forward the earliest reset before the one to beat.
/// A decision without a move says why each candidate passed.</summary>
internal abstract record MovePlan
{
    internal sealed record Candidate(Func<IReadOnlyDictionary<(string Provider, string? Account), AccountUsage>, MovePlan> Check) : MovePlan;
    internal sealed record Explain(Cast Cast, ImmutableArray<string> Except, Func<Given?, string?, MovePlan> Answer) : MovePlan;
    internal sealed record Decision(SessionFact.Moved? Move, SessionFact.Waiting? Earlier, ImmutableArray<string> Passed = default) : MovePlan;

    static IEnumerable<(Cast Cast, LimitStep Why)> Candidates(Given given, Cast current, ImmutableArray<LimitStep> steps)
    {
        foreach (var step in steps)
        {
            if (step is LimitStep.Stop or LimitStep.Wait) yield break;
            if (step == LimitStep.Account && current.Account is null) continue;
            var choices = step == LimitStep.Agent ? given.Next : [current with { Account = null }];
            foreach (var cast in choices)
            {
                var candidate = given.Pinned ? Casting.Bind(current, cast) : cast;
                if (candidate is not null) yield return (candidate, step);
            }
        }
    }

    static string Name(Cast cast) => cast.Model is null ? cast.Provider! : $"{cast.Provider}/{cast.Model}";

    internal static MovePlan Choose(Session s, Cast current, DateTimeOffset beat, ImmutableArray<LimitStep> steps, Given given,
        DateTimeOffset now, int reserve, Func<Cast, Card?> describe, string? handover = null)
    {
        var candidates = Candidates(given, current, steps).ToArray();
        var passed = ImmutableArray.CreateBuilder<string>();
        return Next(0, null);

        MovePlan Pass(Cast cast, string why, Func<MovePlan> then)
        {
            passed.Add($"{Name(cast)} {why}");
            return then();
        }

        MovePlan Next(int index, SessionFact.Waiting? earlier)
        {
            for (; index < candidates.Length; index++)
            {
                var (cast, why) = candidates[index];
                if (describe(cast) is not { } card) { passed.Add($"{Name(cast)} has no driver"); continue; }
                if (RunPlan.Resolve(s, card, cast, reserve) is not { } resolved) { passed.Add($"{Name(cast)} does not offer the model"); continue; }
                var window = handover is null ? Window.Assemble(s.Entries, s.Delivered.Where(n => s.Entries[n - 1].Pinned), card.Seeding)
                    : s.Assemble(card.Seeding);
                var input = handover is null ? "continue" : HandOffs.Continue(current, handover);
                if (RunPlan.Excess(window, new(s.NextNumber, Entry.Continue, input), resolved.Limit) is not null)
                {
                    passed.Add($"{Name(cast)} cannot hold the conversation");
                    continue;
                }
                return new Candidate(accounts => Check(resolved.Cast, card, why, index + 1, earlier, accounts));
            }
            return new Decision(null, earlier, passed.ToImmutable());
        }

        MovePlan Check(Cast target, Card card, LimitStep why, int next, SessionFact.Waiting? earlier,
            IReadOnlyDictionary<(string Provider, string? Account), AccountUsage> accounts)
        {
            var spent = accounts.Where(a => a.Key.Provider == target.Provider && a.Value.Limit?.Next > now)
                .Select(a => (a.Key.Account, Reset: a.Value.Limit!)).ToList();
            // A future choice is useful only if it beats the best reset already found.
            var times = spent.Select(a => a.Reset.Next).Where(t => t < (earlier?.Next ?? beat)).Distinct().Order().Prepend(now).ToArray();
            return At(0);

            MovePlan At(int i)
            {
                if (i == times.Length) return Next(next, earlier);
                var blocked = spent.Where(a => a.Reset.Next > times[i]).Select(a => a.Account).ToArray();
                ImmutableArray<string> except = [.. blocked.OfType<string>()];
                return new Explain(target, except, (choice, refused) =>
                {
                    if (choice is null) return Pass(target, $"is not ready: {refused ?? "configuration gave no answer"}", () => Next(next, earlier));
                    if (RunPlan.Unavailable(choice, card) is { } unavailable) return Pass(target, $"is not ready: {unavailable}", () => At(i + 1));
                    if (blocked.Contains(choice.Cast.Account)) return Pass(target, $"has its account {choice.Cast.Account} at a limit", () => At(i + 1));
                    if (choice.Cast == current) return Pass(target, "is the cast already working", () => Next(next, earlier));
                    var move = new SessionFact.Moved(s.Id, current, choice.Cast, why, choice.Pinned, except);
                    if (times[i] == now) return new Decision(move, null);
                    var reset = spent.Single(a => a.Account == choice.Cast.Account).Reset;
                    return Next(next, reset.Waiting(s.Id, move));
                });
            }
        }
    }
}
