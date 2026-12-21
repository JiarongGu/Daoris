using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;

namespace Daoris.Runtime;

public sealed partial class RuntimeService
{
    // Explain takes configured names. Map the immutable usage snapshot to the names
    // at this place now, including the end being decided before its commit.
    IReadOnlyDictionary<(string Provider, string? Account), AccountUsage> AccountsAt(Session session, AccountUsage.Reset? pending = null)
    {
        var snapshot = Accounts;
        var result = snapshot.Where(p => p.Key.Id is null).ToDictionary(p => (p.Key.Provider, p.Key.Reported), p => p.Value);
        if (pending is { Last.AccountId: null }) result[(pending.Last.Provider!, pending.Last.Account)] = new() { Limit = pending };
        if (logins is not null)
            foreach (var (provider, account, scope) in logins.Scopes(session.Place, session.Role))
            {
                if (scope == pending?.Last.Scope) result[(provider, account)] = new() { Limit = pending };
                else if (snapshot.TryGetValue(scope, out var usage)) result[(provider, account)] = usage;
                else result.Remove((provider, account));
            }
        return result;
    }

    async ValueTask<(Session Before, object? Transition)> LimitInputAsync(Session s, Life life, object? input)
    {
        if (input is Input.FromRun { What: SessionFact.TurnEnded { Reason: "limited" } end } && s.Turning)
        {
            lock (gate) s = table.BeforeEnd(s);
            if (!s.Summarising && !s.Inactive && s.Result is null)
            {
                var steps = s.Limits.OnLimit ?? life.Given!.OnLimit;
                var at = Session.Fold(s, end);
                var choice = await ChooseAsync(at, life, steps, end.LimitedAt.GetValueOrDefault(), at.Limits.Reset.Next).ConfigureAwait(false);
                return (s, new Input.LimitDecided(input, choice, steps));
            }
        }
        if (input is Verb.ChangeLimit change && Machine.Refusal(s, change) is null)
        {
            var beat = s.Limits.Current is null ? s.LimitWait!.Next : s.Limits.Reset.Next;
            var choice = await ChooseAsync(s, life, change.Steps, clock.GetUtcNow(), beat).ConfigureAwait(false);
            return (s, new Input.LimitDecided(change, choice, change.Steps));
        }
        // An agent's hand-over is decided as its turn ends, on the person's plan, among the casts that have not worked on it.
        if (input is Input.FromRun { What: SessionFact.TurnEnded { Reason: "yielded" } ended } && s.Turning
            && !s.Summarising && !s.Inactive && s.Result is null && HandOffs.Made(s, ended) is { } handover)
            return (s, new Input.LimitDecided(input, await HandOverAsync(s, life, handover).ConfigureAwait(false)));
        if (input is Verb.Move move && Machine.Refusal(s, move) is null)
            return (s, new Input.LimitDecided(move, await HandOverAsync(s, life).ConfigureAwait(false)));
        return (s, input);
    }

    // The person's hand-over takes the next cast of the role that can run now: nothing waits for a reset,
    // and an account at its limit stays excluded. A reading keeps away from the makers its start avoided.
    async Task<MovePlan.Decision> HandOverAsync(Session s, Life life, string? handover = null)
    {
        var given = life.Given;
        if (given is null)
        {
            // An idle session need not reattach to a consumer on restart.
            var (role, error) = await ExplainAsync(s, s.Asked, null, life.Token).ConfigureAwait(false);
            if (role is null) return new(null, null, [error ?? "the role is unavailable"]);
            given = role;
        }
        var avoided = s.Avoid.Select(MakerOf).OfType<string>().ToHashSet();
        string? Maker(Cast cast) => Describe(cast) is { } card && card.Resolve(cast.Model) is { } model ? card.FamilyOf(model.Name) : null;
        var kept = avoided.Count == 0 ? given.Next : [.. given.Next.Where(c => Maker(c) is not { } maker || !avoided.Contains(maker))];
        string[] avoiding = [.. given.Next.Except(kept).Select(c => $"{c.Provider} is a maker this reading avoids")];
        if (handover is not null)
        {
            var left = HandOffs.Left(s, given, s.Runs[^1].Cast, Describe);
            kept = [.. kept.Where(left.Contains)];
        }
        var now = clock.GetUtcNow();
        var choice = await ChooseAsync(s, life, [LimitStep.Agent], now, now, given with { Next = kept }, handover).ConfigureAwait(false);
        return choice.Move is { } chosen ? choice with { Move = handover is not null ? chosen with { ByAgent = true } : chosen with { ByPerson = true } }
            : choice with { Passed = [.. avoiding, .. choice.Passed.IsDefault ? [] : choice.Passed] };
    }

    Task<MovePlan.Decision> ChooseAsync(Session s, Life life, ImmutableArray<LimitStep> steps, DateTimeOffset now, DateTimeOffset beat,
        Given? given = null, string? handover = null)
    {
        var role = given ?? life.Given!;
        var plan = MovePlan.Choose(s, s.LastWork?.Cast ?? role.Cast, beat, steps, role, now, policy.Reserve,
            Describe, handover);
        return plan is MovePlan.Decision done ? Task.FromResult(done)
            : AssignAsync(s.Id, ct => ResolveAsync(s, plan, ct), decision => decision.Move?.To, life.Token);
    }

    async Task<MovePlan.Decision> ResolveAsync(Session s, MovePlan plan, CancellationToken ct)
    {
        while (plan is MovePlan.Candidate candidate)
        {
            plan = candidate.Check(AccountsAt(s, s.Limits.Current is null ? null : s.Limits.Reset));
            while (plan is MovePlan.Explain check)
            {
                var (choice, why) = await ExplainAsync(s, check.Cast, check.Except, ct).ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
                plan = check.Answer(choice, why);
            }
        }
        return (MovePlan.Decision)plan;
    }

    // Serialize the check through the reset entry's commit only. A failed write leaves
    // no provisional probe to undo. A second caller sees the fold before deciding.
    readonly ConcurrentDictionary<AccountScope, SemaphoreSlim> resetting = new();

    Task<bool> CommitResetAsync(Session s, Machine.Step step, Func<Machine.Step, CancellationToken, Task<bool>> commit, CancellationToken ct) =>
        SerializedAsync(resetting.GetOrAdd(s.Limits.ProbeScope, static _ => new(1, 1)), async until =>
        {
            Machine.Step Decide() { var now = clock.GetUtcNow(); lock (gate) return table.Reset(s, step, now); }
            var chosen = s.LimitWait?.OnReset is null ? Decide()
                : await AssignAsync(s.Id, _ => Task.FromResult(Decide()), choice => choice.Written.OfType<SessionFact.Moved>().SingleOrDefault()?.To, until)
                    .ConfigureAwait(false);
            return await commit(chosen, until).ConfigureAwait(false);
        }, ct);

    static Input.Reset? ReadReset(Session s, Message timer)
    {
        if (timer.Subject != s.Id || s.LimitWait is not { } wait || timer.Due?.ToUnixTimeMilliseconds() != wait.Next.ToUnixTimeMilliseconds()) return null;
        try { return JsonSerializer.Deserialize<Input.Reset>(timer.Body, SessionFact.Wire); }
        catch (JsonException) { return null; }
    }

    static readonly Dictionary<string, LimitStep> Steps = Enum.GetValues<LimitStep>().ToDictionary(s => JsonNamingPolicy.CamelCase.ConvertName(s.ToString()));

    static ImmutableArray<LimitStep>? ReadSteps(Message m) =>
        m.Attrs["onLimit"] is Value.Texts { V.IsEmpty: false } list && list.V.All(Steps.ContainsKey)
            ? list.V.Select(name => Steps[name]).ToImmutableArray() : null;
}
