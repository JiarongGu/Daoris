using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;

namespace Daoris.Runtime;

public sealed partial class RuntimeService
{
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
            plan = candidate.Check(Accounts);
            while (plan is MovePlan.Explain check)
            {
                var (choice, _) = await ExplainAsync(s, check.Cast, check.Except, ct).ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
                plan = check.Answer(choice);
            }
        }
        return (MovePlan.Decision)plan;
    }

    // Recheck in the waiter's own inbox. A message, stop or changed policy may have won since the probe ended.
    sealed record ProbeChanged(long Wait);

    void NotifyWaiters((string Provider, string? Account) scope)
    {
        foreach (var s in table.Sessions.Values)
            if (s.LimitWait is { } wait && s.Limits.WaitingOn == scope && (wait.Next <= clock.GetUtcNow() || table.ProbeAnswer(s) is not null))
                Post(s.Id, new ProbeChanged(s.Limits.WaitSequence));
    }

    // The machine has checked the timer against this wait. Reserve before submitting the reset
    // entry so two inboxes cannot both dispatch. Replay rebuilds ownership from that entry.
    async Task ResetAsync(Session s, Life life, Input.Reset reset, Machine.Step step, Receipt? receipt)
    {
        var scope = s.Limits.WaitingOn;
        var reserved = false;
        lock (gate)
        {
            if (table.ProbeAnswer(s) is { } answer)
            {
                if (answer.Limit is { } retry)
                    step = new([retry.Waiting(s.Id, s.LimitWait!.OnReset) with { Re = answer.Sequence }], []);
                else
                {
                    var entry = step.Written.OfType<SessionFact.Entered>().Single(e => e.Entry.Kind == Entry.Reset);
                    step = step with { Written = step.Written.Replace(entry, entry with { Re = answer.Sequence }) };
                }
            }
            else if (table.Probes.ContainsValue(scope)) step = Machine.Nothing;
            else
            {
                table = table with { Probes = table.Probes.Add(s.Id, scope) };
                reserved = true;
            }
        }
        try
        {
            if (step.Written.OfType<SessionFact.Moved>().SingleOrDefault() is { } move)
                await AssignAsync(s.Id, _ => Task.FromResult(move), m => m.To, life.Token).ConfigureAwait(false);
            await ApplyAsync(s, life, step, reset, receipt, null).ConfigureAwait(false);
        }
        finally
        {
            // A refused commit leaves the wait unspent. Let another due timer take over.
            if (reserved) lock (gate)
                if (table.Sessions[s.Id].LimitWait == s.LimitWait)
                {
                    table = table with { Probes = table.Probes.Remove(s.Id) };
                    NotifyWaiters(scope);
                }
        }
    }

    static Input.Reset? ReadReset(string body)
    {
        try { return JsonSerializer.Deserialize<Input.Reset>(body, SessionFact.Wire); }
        catch (JsonException) { return null; }
    }

    static readonly Dictionary<string, LimitStep> Steps = Enum.GetValues<LimitStep>().ToDictionary(s => JsonNamingPolicy.CamelCase.ConvertName(s.ToString()));

    static ImmutableArray<LimitStep>? ReadSteps(Message m) =>
        m.Attrs["onLimit"] is Value.Texts { V.IsEmpty: false } list && list.V.All(Steps.ContainsKey)
            ? list.V.Select(name => Steps[name]).ToImmutableArray() : null;
}
