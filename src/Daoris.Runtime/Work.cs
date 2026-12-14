using static Daoris.Runtime.SessionState;

namespace Daoris.Runtime;

public enum WorkTake { None, Direct, Role, Lost }

public static partial class Machine
{
    public static Input.Withdrawn? BeforeTurn(WorkTake take) => take == WorkTake.Lost ? new(BeforeTurn: true) : null;

    internal static object? Retry(object? input, bool lostWork) => input switch
    {
        Verb.Stop when lostWork => input,
        Input.Prepared => new Do.Release(),
        Input.Offer { Reserved: true } => new Do.Leave(),
        Input.Offer or Input.Park or Input.Wake or Verb or Input.Unprepared => null,
        _ => input,
    };

    public static Step On(Session? s, Verb? held, object input, bool midTurn = false, bool attached = false, WindowBudget? budget = null,
        bool closing = false, WorkTake take = WorkTake.None)
    {
        if (s is null) return Decide(s, held, input, midTurn, attached, budget);
        if (input is Input.Offer offer)
        {
            if (!s.Idle || closing || !s.Waiting.IsEmpty || take == WorkTake.Lost)
            {
                var wake = !closing && s.Idle && !s.Waiting.IsEmpty ? Between(s, [], [], budget) : Nothing;
                return wake with { Then = [new Do.GiveBack(), .. offer.Reserved == true ? [new Do.Leave()] : Array.Empty<Do>(), .. wake.Then] };
            }
            if (take == WorkTake.Role && !s.Resident && offer.Reserved != true)
                return new([], [offer.Reserved is null ? new Do.Reserve(offer) : new Do.GiveBack(Pause: true)]);
            return FinishTake(s, take, Wake(s, new(Entry.Question, offer.Text), budget, offer.Work));
        }
        if (closing && input is Input.Park or Input.Wake) return Nothing;
        if (input is Input.Wake w) return s.Idle ? Wake(s, w, budget) : Nothing;
        if (s.TakenQuestion is not null && take is WorkTake.Lost or WorkTake.None && input is Input.Admission or Input.FromRun { What: SessionFact.RunOpened })
            input = new Input.Withdrawn();
        if (input is Input.Withdrawn lost)
        {
            if (s.Ended || s.State == Stopped) return Nothing;
            var step = s.Summarising ? Summary(s, held, lost, budget)!
                : !s.Turning ? Moved(s, WaitingOnPerson, [new Do.Close(), .. Withdraw(s)])
                : lost.BeforeTurn ? Then(s, held, MarkInterrupt(s.EndTurn("interrupted"), held, withdrawn: true), budget: budget)
                : held is Verb.Interrupt ? Nothing : new Step([], [new Do.Interrupt(s.Turn)]);
            return take == WorkTake.None ? step : step with { Then = [new Do.GiveBack(), .. step.Then] };
        }
        if (!s.Summarising && input is Input.FromRun { What: SessionFact.TurnEnded ended } report)
            input = report with { What = MarkInterrupt(ended, held, s.TakenQuestion is not null && take == WorkTake.None) };
        return FinishTake(s, take, Decide(s, held, input, midTurn, attached, budget));
    }

    static Step FinishTake(Session s, WorkTake take, Step decided)
    {
        if (take == WorkTake.None) return decided;
        var end = s.Summarising ? null : decided.Written.OfType<SessionFact.TurnEnded>().FirstOrDefault();
        if (end is null && (s.Turning && !s.Summarising || decided.Written.LastOrDefault() is not SessionFact.Became { State: Stopped or Done or Failed })) return decided;
        Do finish = take == WorkTake.Lost || end is null && take == WorkTake.Role ? new Do.GiveBack()
            : end?.Reason == "yielded" ? new Do.Reply(RuntimeService.WorkAnswer, s.LastText) : new Do.Reply(RuntimeService.WorkInterrupted);
        return decided with { Then = [finish, .. decided.Then] };
    }

    static Do[] Withdraw(Session s) => s.Waiting.Count > 1 ? [new Do.Leave(), new Do.Notify()] : [new Do.Leave()];

    static Step Wake(Session s, Input.Wake wake, WindowBudget? budget, WorkItem? work = null)
    {
        if (wake.Kind is null) return s.Waiting.IsEmpty ? Nothing : Between(s, [], [], budget);
        var fact = new SessionFact.Entered(s.Id, Next(s, wake.Kind, wake.Text), Work: work);
        return Between(Session.Fold(s, fact), [fact], [], budget);
    }
}
