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

    delegate void Append(Unit unit, Action<int, Func<Task>> onRefusal);

    async Task<bool> WriteAsync(Machine.Step step, Append? append = null, Handle? agent = null)
    {
        using var unit = handle.BeginUnit();
        var facts = step.Written.ToArray();
        for (var i = 0; i < facts.Length; i++)
        {
            facts[i] = await Kept(facts[i]).ConfigureAwait(false);
            unit.Send(facts[i].ToMessage());
        }
        var refusals = new List<(int Index, Func<Task> Handle)>();
        void On(int index, Func<Task> handler) => refusals.Add((index, handler));
        static Task CannotWithdraw() => throw new FactRefused("the session could not withdraw its questions");
        if (step.Terminal is { } id)
            foreach (var key in Table()[id].Withdrawals) On(unit.Withdraw(key, agent, forSubject: id), CannotWithdraw);
        append?.Invoke(unit, On);
        if (facts.Length == 0 && refusals.Count == 0) return true;
        var results = await unit.CommitAsync().ConfigureAwait(false);
        var refused = Array.FindIndex(results, r => r.Verdict is Verdict.Denied or Verdict.Unread);
        if (refused >= 0)
        {
            // Handle the unit's refusal even if Hal cannot delete a staged result.
            foreach (var fact in facts)
                if (fact is SessionFact.ActEnded { Result.Kept: { } path })
                    await new HalClient(handle).DeleteAsync($"{home}/{path}", clock.GetUtcNow() + leases.Runtime).ConfigureAwait(false);
            if (refused < facts.Length) throw new FactRefused($"{facts[refused].Kind} was refused: {results[refused].Reason}");
            await refusals.Single(r => r.Index == refused).Handle().ConfigureAwait(false);
            return false;
        }
        lock (gate)
            for (var i = 0; i < facts.Length; i++) Fold(facts[i], results[i].Seq);
        foreach (var close in facts.OfType<SessionFact.Closed>())
            if (Table()[close.Session] is { Parent: { } parent } child)
                living.GetValueOrDefault(parent.Session)?.Post(Returned(child)!);
        return true;
    }

    async Task ApplyAsync(Session s, Life life, Machine.Step step, object? input, Read? read)
    {
        var agent = life.Agent;
        var calls = new List<Task<Input>>();
        Task Retry(bool work) => Machine.Retry(input, work) is { } retry ? StepAsync(s.Id, life, retry) : Task.CompletedTask;
        Task LostWork() { life.EndWork(); return Retry(true); }
        Task LostVerb() { life.Answered()!.Renewal.Dispose(); return Retry(false); }
        static Task NoWake() => throw new InvalidOperationException("the session's wake was refused");

        void Add(Unit unit, Action<int, Func<Task>> on)
        {
            void Calling(int index, Do action, Task<Input> answer)
            {
                calls.Add(answer);
                on(index, async () =>
                {
                    var resolved = step.Resolved(s, action, await answer.ConfigureAwait(false));
                    await ApplyAsync(s, life, resolved, input, read).ConfigureAwait(false);
                });
            }

            if (read is { Request: false }) on(unit.Acknowledge(read.Receipt, by: agent), () => Retry(false));
            if (step.StartsWork && life.Work is { Started: false } take) on(unit.Start(take.Receipt, agent), LostWork);
            foreach (var action in step.Then)
                switch (action)
                {
                    case Do.Reply reply:
                        var taken = life.Work!;
                        var message = new Message(reply.Kind, taken.Message.Message.Subject) { Body = reply.Body };
                        on(unit.Acknowledge(taken.Receipt, message, agent), LostWork);
                        break;
                    case Do.GiveBack:
                        var receipt = life.Work!.Receipt;
                        on(life.Take == WorkTake.Lost ? unit.Acknowledge(receipt, by: agent)
                            : unit.GiveBack(receipt, clock.GetUtcNow(), agent), LostWork);
                        break;
                    case Do.Notify:
                    case Do.Release { Drain: true } when life.Reading is { IsCompleted: false }:
                        on(unit.Send(new Message(WorkReady, s.Id) { About = agent!.Consumer }), NoWake);
                        break;
                    case Do.Publish p:
                        var act = Publication(p.Intent);
                        var call = unit.Call(act, agent, p.Index, act.Request ? life.Token : life.Current!.Token);
                        async Task<Input> Published() => new Input.Published(p.Intent.Act, await call.Answer.ConfigureAwait(false), p.Index is null);
                        Calling(call.Index, p, Published());
                        break;
                    case Do.Send q:
                        var request = unit.Call(q.Route.Request, agent, cancel: life.Token);
                        async Task<Input> Reply() => Question.Answered(q.Route.Question, await request.Answer.ConfigureAwait(false));
                        Calling(request.Index, q, Reply());
                        break;
                }
            if (life.InHand?.Read is { } verb)
            {
                if (step.VerbAnswer is { } action)
                {
                    var reply = action is Do.Refuse denied ? Refusal(verb.Message.Message, denied.Why) : new Message(CarriedOut, s.Id);
                    on(unit.Acknowledge(verb.Receipt, reply), LostVerb);
                }
                else if (step.StartsVerb(input) && !verb.Started) on(unit.Start(verb.Receipt), LostVerb);
            }
            if (step.Parking(s) is { } idle)
                on(unit.Send(new Message(Park, s.Id)
                {
                    About = idle.Consumer, Due = clock.GetUtcNow() + policy.Park, Body = JsonSerializer.Serialize(new Input.Park(idle.Run, idle.Turn)),
                }), NoWake);
        }

        try
        {
            if (!await WriteAsync(step, Add, agent).ConfigureAwait(false)) return;
        }
        catch (FactRefused e) when (input is Verb.Stop)
        {
            await Refuse(life.Answered()!, e.Message).ConfigureAwait(false);
            return;
        }
        if (step.VerbAnswer is not null) life.Answered()?.Renewal.Dispose();
        foreach (var answer in calls) _ = life.AwaitAsync(agent!, answer);
        if (step.Terminal is not null) EndChildren(s);
        foreach (var action in step.Then) await CarryAsync(s.Id, life, action).ConfigureAwait(false);
    }
}
