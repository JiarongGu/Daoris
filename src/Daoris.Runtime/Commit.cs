using System.Text.Json;
using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Runtime;

public sealed partial class RuntimeService
{
    static string ActKey(SessionFact.ActIntended i) => FormattableString.Invariant($"act/{i.Session}/{i.Act.Run}/{i.Act.Turn}/{i.Act.Id}");

    Message Publication(SessionFact.ActIntended i) => new(i.Door is { } door ? Act(door) : Own(i.Class), i.Session)
    {
        Key = ActKey(i), Body = i.Input,
        Request = i.Door is not null, Deadline = i.Door is null ? null : clock.GetUtcNow() + leases.Runtime,
    };

    sealed class FactRefused(string why) : InvalidOperationException(why);

    async Task<int> WriteAsync(Machine.Step step, Func<Unit, bool>? append = null)
    {
        using var unit = handle.BeginUnit();
        var facts = step.Written.ToArray();
        for (var i = 0; i < facts.Length; i++)
        {
            facts[i] = await Kept(facts[i]).ConfigureAwait(false);
            unit.Send(facts[i].ToMessage());
        }
        if (append?.Invoke(unit) != true && facts.Length == 0) return -1;
        var results = await unit.CommitAsync().ConfigureAwait(false);
        var refused = Array.FindIndex(results, r => r.Verdict is Verdict.Denied or Verdict.Unread);
        if (refused >= 0)
        {
            // Handle the unit's refusal even if Hal cannot delete a staged result.
            foreach (var fact in facts)
                if (fact is SessionFact.ActEnded { Result.Kept: { } path })
                    await new HalClient(handle).DeleteAsync($"{home}/{path}", clock.GetUtcNow() + leases.Runtime).ConfigureAwait(false);
            if (refused < facts.Length) throw new FactRefused($"{facts[refused].Kind} was refused: {results[refused].Reason}");
            return refused;
        }
        lock (gate)
            for (var i = 0; i < facts.Length; i++) Fold(facts[i], results[i].Seq);
        foreach (var close in facts.OfType<SessionFact.Closed>())
            if (Table()[close.Session] is { Parent: { } parent } child)
                living.GetValueOrDefault(parent.Session)?.Post(Returned(child)!);
        return -1;
    }

    async Task ApplyAsync(Session s, Life life, Machine.Step step, object? input, Read? read)
    {
        var agent = life.Agent;
        int verb = -1, work = -1, wake = -1, notice = -1, start = -1, withdraw = -1;
        var calls = new Dictionary<int, (Do Action, Task<Input> Answer)>();
        bool Append(Unit unit)
        {
            if (input is Verb.Stop && step.Written.Any(f => f is SessionFact.Became { State: SessionState.Stopped }))
                foreach (var question in s.Questions.Values)
                    if (question.Key is { } key) withdraw = unit.Withdraw(key, agent);
            if (read is { Request: false }) notice = unit.Acknowledge(read.Receipt, by: agent);
            foreach (var action in step.Then)
                switch (action)
                {
                    case Do.Answer or Do.Refuse when life.InHand is { } asked:
                        var replyToVerb = action is Do.Refuse denied ? Refusal(asked.Read.Message.Message, denied.Why) : new Message(CarriedOut, s.Id);
                        verb = unit.Acknowledge(asked.Read.Receipt, replyToVerb);
                        break;
                    case Do.Reply reply:
                        var taken = life.Work!;
                        work = unit.Acknowledge(taken.Receipt, new Message(reply.Kind, taken.Message.Message.Subject) { Body = reply.Body }, agent);
                        break;
                    case Do.GiveBack:
                        work = life.Take == WorkTake.Lost ? unit.Acknowledge(life.Work!.Receipt, by: agent)
                            : unit.GiveBack(life.Work!.Receipt, clock.GetUtcNow(), agent);
                        break;
                    case Do.Turn { Input.Kind: Entry.Question } when life.Work is { Started: false } take:
                        work = unit.Start(take.Receipt, agent);
                        break;
                    case Do.Notify:
                    case Do.Release { Drain: true } when life.Reading is { IsCompleted: false }:
                        wake = unit.Send(new Message(WorkReady, s.Id) { About = agent!.Consumer });
                        break;
                    case Do.Publish p:
                        var act = Publication(p.Intent);
                        var call = unit.Call(act, agent, p.Index, act.Request ? life.Token : life.Current!.Token);
                        async Task<Input> Published() => new Input.Published(p.Intent.Act, await call.Answer.ConfigureAwait(false), p.Index is null);
                        calls.Add(call.Index, (p, Published()));
                        break;
                    case Do.Send q:
                        var request = unit.Call(q.Route.Request, agent, cancel: life.Token);
                        async Task<Input> Reply() => Question.Answered(q.Route.Question, await request.Answer.ConfigureAwait(false));
                        calls.Add(request.Index, (q, Reply()));
                        break;
                }
            if (verb < 0 && input is Verb && life.InHand?.Read is { Started: false } held)
                start = unit.Start(held.Receipt);
            if (!s.Parkable && step.After(s) is { Parkable: true } idle)
                wake = unit.Send(new Message(Park, s.Id)
                {
                    About = idle.Consumer, Due = clock.GetUtcNow() + policy.Park, Body = JsonSerializer.Serialize(new Input.Park(idle.Run, idle.Turn)),
                });

            return notice >= 0 || verb >= 0 || start >= 0 || work >= 0 || wake >= 0 || calls.Count > 0;
        }

        var refused = await WriteAsync(step, Append).ConfigureAwait(false);
        if (refused >= 0 && refused <= withdraw)
        {
            await Refuse(life.Answered()!, "the session could not withdraw its questions").ConfigureAwait(false);
            return;
        }
        if (calls.TryGetValue(refused, out var failed))
        {
            var resolved = step.Resolved(s, failed.Action, await failed.Answer.ConfigureAwait(false));
            await ApplyAsync(s, life, resolved, input, read).ConfigureAwait(false);
            return;
        }
        if (refused < 0 ? verb >= 0 : refused == verb || refused == start) life.Answered()!.Renewal.Dispose();
        if (refused >= 0)
        {
            if (refused == work) life.EndWork();
            else if (refused == wake) throw new InvalidOperationException("the session's wake was refused");
            if (Machine.Retry(input) is { } retry) await StepAsync(s.Id, life, retry).ConfigureAwait(false);
            return;
        }
        foreach (var (_, answer) in calls.Values) _ = life.AwaitAsync(agent!, answer);
        if (step.Written.Any(f => f is SessionFact.Became { State: SessionState.Stopped or SessionState.Done or SessionState.Failed })) EndChildren(s);
        foreach (var action in step.Then) await CarryAsync(s.Id, life, action).ConfigureAwait(false);
    }
}
