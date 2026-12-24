using System.Collections.Immutable;
using Daoris.Configuration;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime;

/// <summary>Walk the allowed casts in order. Each candidate uses one account snapshot
/// for all its explain requests and carries forward the earliest reset before the one to beat.
/// A candidate must be able to carry the session as it started (<see cref="Fitness"/>), under the role's rules on the provider's own acts:
/// a reading stays read-only and never moves onto a maker it avoids that it is not already on. A decision without a move says why each candidate passed.</summary>
internal abstract record MovePlan
{
    internal sealed record Candidate(Func<IReadOnlyDictionary<(string Provider, string? Account), AccountUsage>, MovePlan> Check) : MovePlan;
    /// <summary><paramref name="Automatic"/> says that nobody named the cast's account, so it binds nothing.</summary>
    internal sealed record Explain(Cast Cast, ImmutableArray<string> Except, bool Automatic, Func<Given?, string?, MovePlan> Answer) : MovePlan;
    internal sealed record Decision(SessionFact.Moved? Move, SessionFact.Waiting? Earlier, ImmutableArray<string> Passed = default) : MovePlan
    {
        /// <summary>What configuration gave the cast the move goes to.</summary>
        public Given? Given { get; init; }
    }

    /// <summary>The accounts the cast, naming none, has just failed on.</summary>
    internal static IEnumerable<string> Fell(IEnumerable<Cast> failed, Cast target) =>
        failed.Where(c => c.Account is not null && c with { Account = null } == target).Select(c => c.Account!);

    static IEnumerable<(Cast Cast, LimitStep Why, bool Automatic)> Candidates(Given given, Cast current, ImmutableArray<LimitStep> steps, Cast? named)
    {
        if (named is not null)
        {
            // Another model or effort is no reason to leave the account at work.
            if (named is { Account: null } && named.Provider == current.Provider && current.Account is { } here)
                yield return (named with { Account = here }, LimitStep.Agent, true);
            yield return (named, LimitStep.Agent, false);
            yield break;
        }
        foreach (var step in steps)
        {
            if (step is LimitStep.Stop or LimitStep.Wait) yield break;
            if (step == LimitStep.Account && current.Account is null) continue;
            var choices = step == LimitStep.Agent ? given.Next : [current with { Account = null }];
            foreach (var cast in current.Following(choices, given.Pinned)) yield return (cast, step, false);
        }
    }

    /// <summary><paramref name="avoided"/> holds the families of the makers a reading avoids, <paramref name="failed"/> the casts that failed this
    /// work since its last good turn, which only a person's request tries again. <paramref name="models"/> says what is known of the models on the account a
    /// cast runs on, by the fingerprint it is given there. Most candidates have no account until configuration names one, so each is measured again then.
    /// <paramref name="named"/> is the one cast a person asks for, in place of the steps.</summary>
    internal static MovePlan Choose(Session s, Cast current, DateTimeOffset beat, ImmutableArray<LimitStep> steps, Given given,
        DateTimeOffset now, int reserve, Func<Cast, Card?> describe, IReadOnlyCollection<string> avoided, IReadOnlyCollection<Cast> failed,
        string? handover = null, Func<Cast, string?, AccountModels?>? models = null, Cast? named = null)
    {
        var candidates = Candidates(given, current, steps, named).ToArray();
        var staying = describe(current)?.Maker(current.Model);
        // A conversation its own cast could not hold needs more room than that one had.
        var outgrown = s.Overflowed && failed.Contains(current) && describe(current) is { } own
            ? Size(current, own, s.LastWork is { } last && last.Cast == current ? last.AccountId : null).Limit : null;
        var passed = ImmutableArray.CreateBuilder<string>();
        return Next(0, null);

        WindowSize Size(Cast cast, Card card, string? id) => s.Readings.SizeFor(cast, card, reserve, models?.Invoke(cast, id));

        // Why this window is too small for the conversation, none where it is large enough or nobody knows its size.
        string? Tight(WindowSize size, Card card)
        {
            if (size.Limit <= outgrown || size.Limit is null && outgrown is not null && HandOffs.Used(size.Cast, card) == HandOffs.Used(current, describe(current)))
                return "has no larger context window";
            var window = handover is null ? Window.Assemble(s.Entries, s.Delivered.Where(n => s.Entries[n - 1].Pinned), card.Seeding)
                : s.Assemble(card.Seeding);
            var input = handover is null ? "continue" : HandoverNote.Write(current, handover);
            return window.Excess(new(s.NextNumber, Entry.Continue, input), size.Limit) is null ? null : "cannot hold the conversation";
        }

        MovePlan Pass(Cast cast, string why, Func<MovePlan> then)
        {
            passed.Add($"{Fitness.Name(cast)} {why}");
            return then();
        }

        MovePlan Next(int index, SessionFact.Waiting? earlier)
        {
            for (; index < candidates.Length; index++)
            {
                var (cast, why, automatic) = candidates[index];
                void Skip(string reason) => passed.Add($"{Fitness.Name(cast)} {reason}");
                var offered = describe(cast);
                if (Fitness.Of(cast, offered, given.Own, s.ReadOnly) is { } unfit) { Skip(unfit.Why); continue; }
                var card = offered!;
                var resolved = Size(cast, card, null);
                if (card.Maker(resolved.Cast.Model) is { } maker && maker != staying && avoided.Contains(maker))
                {
                    Skip("is a maker this reading avoids");
                    continue;
                }
                if (Tight(resolved, card) is { } small) { Skip(small); continue; }
                return new Candidate(accounts => Check(resolved.Cast, card, why, automatic, index + 1, earlier, accounts));
            }
            return new Decision(null, earlier, passed.ToImmutable());
        }

        MovePlan Check(Cast target, Card card, LimitStep why, bool automatic, int next, SessionFact.Waiting? earlier,
            IReadOnlyDictionary<(string Provider, string? Account), AccountUsage> accounts)
        {
            var spent = accounts.Where(a => a.Key.Provider == target.Provider && a.Value.Limit?.Next > now)
                .Select(a => (a.Key.Account, Reset: a.Value.Limit!)).ToList();
            // A future choice is useful only if it beats the best reset already found.
            var times = spent.Select(a => a.Reset.Next).Where(t => t < (earlier?.Next ?? beat)).Distinct().Order().Prepend(now).ToArray();
            // An account the same cast failed on is passed over, so another that is ready is looked at.
            var fell = Fell(failed, target);
            return At(0, []);

            MovePlan At(int i, ImmutableArray<string> tight)
            {
                if (i == times.Length) return Next(next, earlier);
                var blocked = spent.Where(a => a.Reset.Next > times[i]).Select(a => a.Account).ToArray();
                ImmutableArray<string> except = [.. blocked.OfType<string>().Union(fell).Union(tight)];
                return new Explain(target, except, automatic, (choice, refused) =>
                {
                    if (choice is null) return Pass(target, $"is not ready: {refused ?? "configuration gave no answer"}", () => Next(next, earlier));
                    if (Fitness.Unavailable(choice, card, s.ReadOnly) is { } unavailable) return Pass(target, $"is not ready: {unavailable}", () => At(i + 1, tight));
                    if (failed.Contains(choice.Cast)) return Pass(target, "has just failed on this work", () => Next(next, earlier));
                    if (blocked.Contains(choice.Cast.Account)) return Pass(target, $"has its account {choice.Cast.Account} at a limit", () => At(i + 1, tight));
                    if (choice.Cast == current) return Pass(target, "is the cast already working", () => Next(named is null ? next : candidates.Length, earlier));
                    // Only now is its account known. The same model may hold more on another one the cast can go to.
                    if (Tight(Size(choice.Cast, card, choice.AccountId), card) is { } small)
                        return Pass(target, choice.Cast.Account is { } on ? $"{small} on {on}" : small, () => target.Account is null
                            && choice.Cast.Account is { } name && !tight.Contains(name) ? At(i, tight.Add(name)) : Next(next, earlier));
                    var move = new SessionFact.Moved(s.Id, current, choice.Cast, why, choice.Pinned, except);
                    if (times[i] == now) return new Decision(move, null) { Given = choice };
                    var reset = spent.Single(a => a.Account == choice.Cast.Account).Reset;
                    return Next(next, reset.Waiting(s.Id, move));
                });
            }
        }
    }
}
