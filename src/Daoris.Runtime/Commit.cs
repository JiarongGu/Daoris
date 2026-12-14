using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;

namespace Daoris.Runtime;

public sealed partial class RuntimeService
{
    Message Publication(SessionFact.ActIntended i) => new(i.Door is { } door ? Act(door) : Own(i.Class), i.Session)
    {
        Key = FormattableString.Invariant($"act/{i.Session}/{i.Act.Run}/{i.Act.Turn}/{i.Act.Id}"), Body = i.Input,
        Request = i.Door is not null, Deadline = i.Door is null ? null : clock.GetUtcNow() + leases.Runtime,
    };

    async Task<SessionFact[]> StageAsync(Unit unit, Machine.Step step, long? re)
    {
        var facts = step.Written.ToArray();
        for (var i = 0; i < facts.Length; i++)
        {
            facts[i] = await Kept(facts[i], re).ConfigureAwait(false);
            var follows = facts[0] is SessionFact.ActIntended ? facts[i] is SessionFact.ActEnded : i == 0;
            unit.Send(facts[i].ToMessage(follows ? re : null));
        }
        return facts;
    }

    async Task<int> CommitAsync(Unit unit, SessionFact[] facts, Read? start = null)
    {
        var results = await unit.CommitAsync().ConfigureAwait(false);
        var refused = Array.FindIndex(results, r => r.Verdict is Verdict.Denied or Verdict.Unread);
        if (refused >= 0)
        {
            if (refused >= facts.Length) return refused;
            var why = $"{facts[refused].Kind} was refused: {results[refused].Reason}";
            if (start is null) throw new InvalidOperationException(why);
            await handle.Acknowledge(start.Receipt, Refusal(start.Message.Message, why)).ConfigureAwait(false);
            return refused;
        }
        lock (gate)
            for (var i = 0; i < facts.Length; i++) Fold(facts[i], results[i].Seq);
        foreach (var close in facts.OfType<SessionFact.Closed>())
            if (Table()[close.Session] is { Parent: { } parent } child)
                living.GetValueOrDefault(parent.Session)?.Post(Returned(child)!);
        return -1;
    }

    async Task<bool> WriteAsync(Machine.Step step, long? re, Read? read = null)
    {
        if (step.Written.IsEmpty) return true;
        using var unit = handle.BeginUnit();
        var facts = await StageAsync(unit, step, re).ConfigureAwait(false);
        var id = facts[0].Session;
        if (read is not null) unit.Acknowledge(read.Receipt, new Message(Started, id) { Attrs = Attrs.None.With("session", id) });
        return await CommitAsync(unit, facts, read).ConfigureAwait(false) < 0;
    }

    async Task ApplyAsync(Session s, Life life, Machine.Step step, object? input, Read? read)
    {
        var agent = life.Agent;
        long? re = input switch { Input.Published p => p.Answer.Seq, Input.Returned r => r.Seq, _ => null };
        var requests = new Dictionary<Do, Message>();
        foreach (var ask in step.Then.OfType<Do.Ask>())
        {
            var asking = step.After(s);
            Task<Answer> Explain(string role) => Configured(ConfigurationService.Explain, s.Id, asking.Attempt, role, s.Place, life.Token);
            var question = asking.Questions[ask.Question];
            var target = question.Session is { } other ? living.GetValueOrDefault(other) : null;
            var route = await question.RouteAsync(asking, s.Attempt, ask.Question, agent!, target, Explain, clock, life.Token).ConfigureAwait(false);
            if (route.Reply is { } resolved) step = step.Resolved(s, ask, resolved);
            else requests.Add(ask, route.Request!);
        }

        while (true)
        {
            using var unit = handle.BeginUnit();
            var facts = await StageAsync(unit, step, re).ConfigureAwait(false);
            var notice = read is { Request: false } ? unit.Acknowledge(read.Receipt, by: agent) : -1;
            int verb = -1, work = -1;
            var calls = new Dictionary<int, (Do Action, Task<Answer> Answer, Func<Answer, Input> Read)>();
            foreach (var action in step.Then)
                switch (action)
                {
                    case Do.Answer or Do.Refuse when life.InHand is { } asked:
                        verb = unit.Acknowledge(asked.Read.Receipt, Response(asked, (action as Do.Refuse)?.Why));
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
                        unit.Send(new Message(WorkReady, s.Id) { About = agent!.Consumer });
                        break;
                    case Do.Publish p:
                        var index = Array.FindIndex(facts, f => f is SessionFact.ActIntended i && i.Act == p.Act);
                        var act = Publication((SessionFact.ActIntended)facts[index]);
                        var call = unit.Call(act, agent, index, act.Request ? life.Token : life.Current!.Token);
                        calls.Add(call.Index, (p, call.Answer, a => new Input.Published(p.Act, a)));
                        break;
                    case Do.Ask q:
                        var request = unit.Call(requests[q], agent, cancel: life.Token);
                        calls.Add(request.Index, (q, request.Answer, a => Question.Answered(q.Question, a)));
                        break;
                }
            if (!s.Parkable && step.After(s) is { Parkable: true } idle)
                unit.Send(new Message(Park, s.Id)
                {
                    About = idle.Consumer, Due = clock.GetUtcNow() + policy.Park, Body = JsonSerializer.Serialize(new Input.Park(idle.Run, idle.Turn)),
                });

            var refused = await CommitAsync(unit, facts).ConfigureAwait(false);
            if (calls.TryGetValue(refused, out var failed))
            {
                var answer = await failed.Answer.ConfigureAwait(false);
                step = step.Resolved(s, failed.Action, failed.Read(answer));
                if (failed.Action is Do.Publish) re = answer.Seq;
                continue;
            }
            if (verb >= 0 && (refused < 0 || refused == verb)) life.Answered()!.Renewal.Dispose();
            if (refused >= 0)
            {
                if (refused == notice) return;
                if (refused == work)
                {
                    life.EndWork();
                    if (input is Input.Offer offer)
                    {
                        if (offer.Reserved == true) admission.Leave(life);
                        return;
                    }
                    if (input is Input.FromRun { What: SessionFact.RunOpened }) input = new Input.Withdrawn();
                }
                else if (refused != verb) throw new InvalidOperationException("the session's wake was refused");
                else if (input is Verb or Input.Prepared or Input.Unprepared)
                {
                    if (input is Input.Prepared) await CarryAsync(s.Id, life, new Do.Release()).ConfigureAwait(false);
                    return;
                }
                await StepAsync(s.Id, life, input!).ConfigureAwait(false);
                return;
            }
            foreach (var (_, answer, receive) in calls.Values) _ = life.AwaitAsync(agent!, answer, receive);
            if (facts.Any(f => f is SessionFact.Became { State: SessionState.Stopped or SessionState.Done or SessionState.Failed })) EndChildren(s);
            foreach (var action in step.Then) await CarryAsync(s.Id, life, action).ConfigureAwait(false);
            return;
        }
    }
}
