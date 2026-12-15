using static Daoris.Runtime.SessionState;

namespace Daoris.Runtime;

public enum WorkTake { None, Direct, Role, Lost }

public static partial class Machine
{
    public static Input.Withdrawn? BeforeTurn(WorkTake take) => take == WorkTake.Lost ? new(BeforeTurn: true) : null;

    internal static object? Retry(object? input, bool lostWork) => input switch
    {
        Verb.Stop or Verb.ChangeLimit when lostWork => input,
        Input.Prepared => new Do.Release(),
        Input.Offer { Reserved: true } => new Do.Leave(),
        Input.Offer or Input.Park or Input.Wake or Input.Reset or Verb or Input.Unprepared => null,
        _ => input,
    };

    public static Step On(Session? s, Verb? held, object input, bool midTurn = false, bool attached = false, WindowBudget? budget = null,
        bool closing = false, WorkTake take = WorkTake.None)
    {
        var decision = input as Input.LimitDecided;
        input = decision?.Cause ?? input;
        if (s is null) return Decide(s, held, input, midTurn, attached, budget);
        if (input is Input.Offer offer)
        {
            if (!s.Idle || closing || !s.Waiting.IsEmpty || s.Limits.Wait is not null || s.TakenQuestion is not null || take == WorkTake.Lost)
            {
                var wake = !closing && s.Idle && s.NextInput is not null ? Between(s, [], [], budget) : Nothing;
                Do back = s.Limits.Wait is null && s.TakenQuestion is null ? new Do.GiveBack() : new Do.ReturnOffer(s.Listening ? s.Limits.Wait?.Next : null);
                return wake with { Then = [back, .. offer.Reserved == true ? [new Do.Leave()] : Array.Empty<Do>(), .. wake.Then] };
            }
            if (take == WorkTake.Role && !s.Resident && offer.Reserved != true)
                return new([], [offer.Reserved is null ? new Do.Reserve(offer) : new Do.GiveBack(Pause: true)]);
            return FinishTake(s, take, Wake(s, Next(s, Entry.Question, offer.Text), budget, offer.Work));
        }
        if (closing && input is Input.Park or Input.Wake or Input.Reset) return Nothing;
        if (input is Input.Wake) return s.Idle && s.NextInput is not null ? Between(s, [], [], budget) : Nothing;
        if (input is Input.Reset reset)
        {
            if (!s.Idle || !s.Listening || s.Limits.Wait is null || reset.Text != "continue" || (reset.Run, reset.Turn) != (s.Run, s.Turn)) return Nothing;
            return s.Limits.Wait.OnReset is { } move ? Move(s, move, [], [], reset: true) : Wake(s, Next(s, Entry.Reset, reset.Text), budget);
        }
        if (s.TakenQuestion is not null && take is WorkTake.Lost or WorkTake.None && input is Input.Admission or Input.FromRun { What: SessionFact.RunOpened })
            input = new Input.Withdrawn();
        if (input is Input.Withdrawn lost)
        {
            if (s.Ended || s.State == Stopped) return Nothing;
            var step = s.Limits.Moving is not null && s.Resident && !s.Summarising ? Nothing
                : s.Limits.Wait is not null && s.State == WaitingOnPerson ? new Step([LostQuestion(s)], [])
                : s.Summarising ? Summary(s, held, lost, budget)!
                : !s.Turning ? Moved(s, WaitingOnPerson, new Do.Close(), new Do.Leave())
                : lost.BeforeTurn ? Then(s, held, MarkInterrupt(s.EndTurn("interrupted"), held, withdrawn: true), budget: budget)
                : held is Verb.Interrupt ? Nothing : new Step([], [new Do.Interrupt(s.Turn)]);
            if (step != Nothing && (!s.Turning || s.Summarising)) step = AfterWithdrawal(s, step);
            return take == WorkTake.None ? step : step with { Then = [new Do.GiveBack(), .. step.Then] };
        }
        if (!s.Summarising && input is Input.FromRun { What: SessionFact.TurnEnded ended } report)
            input = report with { What = MarkInterrupt(ended, held, s.TakenQuestion is not null && take == WorkTake.None) };
        var decided = Decide(s, held, input, midTurn, attached, budget, decision);
        if (input is Input.Prepared && s.Limits.Wait is not null && s.Listening && s.TakenQuestion is not null && take == WorkTake.None)
            return AfterWithdrawal(s, decided with { Written = decided.Written.Add(LostQuestion(s)) });
        return FinishTake(s, take, decided);
    }

    static SessionFact.Became LostQuestion(Session s) => new(s.Id, WaitingOnPerson, "question withdrawn");

    static Step FinishTake(Session s, WorkTake take, Step decided)
    {
        if (take == WorkTake.None) return decided;
        var end = s.Summarising ? null : decided.Written.OfType<SessionFact.TurnEnded>().FirstOrDefault();
        if (decided.Written.Any(f => f is SessionFact.Waiting or SessionFact.Moved) || s.QuestionQueued && decided.Terminal is null) return decided;
        if (end is null && (s.Turning && !s.Summarising || decided.Written.LastOrDefault() is not SessionFact.Became { State: Stopped or Done or Failed })) return decided;
        var unstarted = take == WorkTake.Role && (s.QuestionQueued || s.TakenQuestion is null);
        Do finish = take == WorkTake.Lost || unstarted ? new Do.GiveBack()
            : end?.Reason == "yielded" ? new Do.Reply(RuntimeService.WorkAnswer, s.LastText) : new Do.Reply(RuntimeService.WorkInterrupted);
        return decided with { Then = [finish, .. decided.Then] };
    }

    static Step AfterWithdrawal(Session s, Step step)
    {
        var after = step.After(s);
        if (after.NextInput is not null) return step with { Then = step.Then.Add(new Do.Notify()) };
        return s.Limits.Wait is not null && after.CanRelease
            ? step with { Then = step.Then.Add(new Do.Release()) } : step;
    }

    static Step Wake(Session s, Entry input, WindowBudget? budget, WorkItem? work = null)
    {
        var fact = new SessionFact.Entered(s.Id, input, Work: work);
        return Between(Session.Fold(s, fact), [fact], [], budget);
    }
}
