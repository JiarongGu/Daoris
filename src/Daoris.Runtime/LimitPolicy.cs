using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;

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
        if (input is Input.FromRun { What: SessionFact.TurnEnded { Outage: { } outage } unserved } && s.Turning && !s.Summarising && !s.Inactive
            && !s.ReadOnly && s.Result is null && s.TakenQuestion is null)
        {
            var at = Session.Fold(s, unserved);
            var waits = outage == Outage.Passing && at.Outages <= policy.Outages && Machine.Waits(s.Limits.OnLimit ?? life.Given!.OnLimit);
            return (s, new Input.LimitDecided(input, await ReplaceAsync(at, life, s.LastWork!.Cast, life.Given!).ConfigureAwait(false))
                { Pause = waits ? policy.Outage * (1 << (at.Outages - 1)) : null });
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
            return (s, new Input.LimitDecided(move, await (move.To is { } to ? DirectAsync(s, life, to) : HandOverAsync(s, life)).ConfigureAwait(false)));
        return (s, input);
    }

    // The person's hand-over takes the next cast of the role that can run now: nothing waits for a reset,
    // and an account at its limit stays excluded. An agent's goes only to a cast that has not worked on the session.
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
        if (handover is not null) given = given with { Next = HandOffs.Left(s, given, s.Runs[^1].Cast, Describe) };
        var now = clock.GetUtcNow();
        var choice = await ChooseAsync(s, life, [LimitStep.Agent], now, now, given, handover, []).ConfigureAwait(false);
        return choice.Move is { } chosen ? choice with { Move = handover is not null ? chosen with { ByAgent = true } : chosen with { ByPerson = true } }
            : choice;
    }

    // The person names who goes on. Only that cast is asked, by the checks every move takes, and the one at work need not be there any more. An account
    // it leaves open is the one the session is bound to on that provider, else the one its role is.
    async Task<MovePlan.Decision> DirectAsync(Session s, Life life, Cast to)
    {
        var (role, error) = await ExplainAsync(s, s.LastWork is null ? s.Asked : null, null, life.Token).ConfigureAwait(false);
        if (role is null) return new(null, null, [error ?? "the role is unavailable"]);
        if (s.LastWork is { Pinned: true } work) to = work.Cast.Binding(to) ?? to;
        if (role.Pinned) to = role.Cast.Binding(to) ?? to;
        var now = clock.GetUtcNow();
        var choice = await ChooseAsync(s, life, [], now, now, role, failed: [], named: to).ConfigureAwait(false);
        return choice.Move is { } chosen ? choice with { Move = chosen with { ByPerson = true, InPlace = StaysOpen(s, life, chosen, choice.Given!) } } : choice;
    }

    // Only the effort differs, and the run that waits is the one that would go on: it can be asked to take the effort itself (note 199). A login that
    // changed under it, a conversation it could not hold and one at a limit need another run anyway.
    bool StaysOpen(Session s, Life life, SessionFact.Moved move, Given given) =>
        move.EffortAlone && life.Current is { Closing: null, End: null }
        && s is { Resident: true, Overflowed: false, Limits: { Wait: null, Current: null }, Runs: [.., { Summary: null } run] } && run.Cast == move.From
        && run.Site == given.Site && ModelsAt(s)(move.To, given.AccountId)?.Is(run.AccountId) != false;

    // Nothing else reaches the run while it is asked, but a stop does not wait for its answer. Only a clear no leaves the run as it is known to be:
    // after silence or a broken connection it may have taken the effort.
    async Task AdjustAsync(string id, Life life, SessionFact.Moved move)
    {
        var (answer, _) = await life.PrepareAsync(null, async ct =>
        {
            try
            {
                var took = await life.Current!.SetEffort(move.To.Effort, ct).WaitAsync(policy.Ending, clock, ct).ConfigureAwait(false);
                return new Input.Adjusted(move, took ? Adjustment.Taken : Adjustment.Unsupported);
            }
            catch (InvalidOperationException no) when (no is not ObjectDisposedException) { return new(move, Adjustment.Refused, no.Message); }
            catch (Exception e) { return new(move, Adjustment.Unknown, ct.IsCancellationRequested ? "the session was stopped first" : e.Message); }
        }).ConfigureAwait(false);
        life.Token.ThrowIfCancellationRequested();
        await StepAsync(id, life, answer).ConfigureAwait(false);
    }

    // The cast at work died, cannot be prepared or run, or cannot hold the conversation. A preparation can also fail for a reason no other cast
    // would escape.
    async Task<Input.LimitDecided> PassOnAsync(Session s, Life life, object cause, Cast? failed)
    {
        var role = life.Given;
        if (cause is Input.FromRun) failed = s.LastWork!.Cast;
        else if (cause is not Input.Settled)
        {
            var selected = s.Selected;
            (role, _) = await ExplainAsync(s, selected?.Cast ?? s.Asked, null, life.Token,
                automatic: selected is { Pinned: false, Cast.Account: not null }).ConfigureAwait(false);
        }
        return new(cause, role is null || cause is Input.Unprepared && role.Refusal is null ? new(null, null)
            : await ReplaceAsync(s, life, failed ?? role.Cast, role).ConfigureAwait(false));
    }

    // The role's order and pins say who takes the work from a cast that failed, as at a limit, but nothing waits for a reset.
    Task<MovePlan.Decision> ReplaceAsync(Session s, Life life, Cast failed, Given role)
    {
        var now = clock.GetUtcNow();
        return ChooseAsync(s, life, s.Limits.OnLimit ?? role.OnLimit, now, now, role, failed: [.. s.Limits.Failed, failed], current: failed);
    }

    Task<MovePlan.Decision> ChooseAsync(Session s, Life life, ImmutableArray<LimitStep> steps, DateTimeOffset now, DateTimeOffset beat,
        Given? given = null, string? handover = null, ImmutableArray<Cast>? failed = null, Cast? current = null, Cast? named = null)
    {
        var role = given ?? life.Given!;
        var plan = MovePlan.Choose(s, current ?? s.LastWork?.Cast ?? role.Cast, beat, steps, role, now, policy.Reserve,
            Describe, [.. Avoided(s).OfType<string>()], failed ?? s.Limits.Failed, handover, ModelsAt(s), named);
        return plan is MovePlan.Decision done ? Task.FromResult(done)
            : AssignAsync(s.Id, ct => ResolveAsync(s, plan, ct), decision => decision.Move?.To, life.Token, resume: s.State == SessionState.Stopped);
    }

    async Task<MovePlan.Decision> ResolveAsync(Session s, MovePlan plan, CancellationToken ct)
    {
        while (plan is MovePlan.Candidate candidate)
        {
            plan = candidate.Check(AccountsAt(s, s.Limits.Current is null ? null : s.Limits.Reset));
            while (plan is MovePlan.Explain check)
            {
                var (choice, why) = await ExplainAsync(s, check.Cast, check.Except, ct, check.Automatic).ConfigureAwait(false);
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
