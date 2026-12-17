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
                var choice = await ChooseAsync(Session.Fold(s, end), life, steps, end.LimitedAt.GetValueOrDefault()).ConfigureAwait(false);
                return (s, new Input.LimitDecided(input, choice, steps));
            }
        }
        if (input is Verb.ChangeLimit change && Machine.Refusal(s, change) is null)
        {
            var choice = await ChooseAsync(s, life, change.Steps, clock.GetUtcNow()).ConfigureAwait(false);
            return (s, new Input.LimitDecided(change, choice, change.Steps));
        }
        return (s, input);
    }

    Task<MovePlan.Decision> ChooseAsync(Session s, Life life, ImmutableArray<LimitStep> steps, DateTimeOffset now)
    {
        var plan = MovePlan.Choose(s, s.Runs[^1].Cast, s.Limits.Reset, steps, life.Given!, now, policy.Reserve,
            Describe);
        return plan is MovePlan.Decision done ? Task.FromResult(done)
            : AssignAsync(s.Id, ct => ResolveAsync(s, plan, ct), decision => decision.Move?.To, life.Token);
    }

    async Task<MovePlan.Decision> ResolveAsync(Session s, MovePlan plan, CancellationToken ct)
    {
        while (plan is MovePlan.Candidate candidate)
        {
            plan = candidate.Check(AccountsAt(s, s.Limits.Reset));
            while (plan is MovePlan.Explain check)
            {
                var (choice, _) = await ExplainAsync(s, check.Cast, check.Except, ct).ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
                plan = check.Answer(choice);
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
            Machine.Step Decide() { lock (gate) return table.Reset(s, step); }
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
