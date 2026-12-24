using Daoris.Runtime.Protocol;
using static Daoris.Runtime.SessionState;

namespace Daoris.Runtime;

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

    internal static DateTimeOffset? NextPull(this Do.ReturnOffer offer, Session s, (Input.Park Timer, DateTimeOffset Due)? park, DateTimeOffset now)
    {
        if (park is not { } p || !p.Timer.Matches(s) || offer.Wake is null || p.Due >= offer.Wake) return offer.Wake;
        // A due park for this turn can be behind the returned offer in read order. Let it through.
        return p.Due > now ? p.Due : now;
    }

    static Step WakePending(Session s, bool closing, WindowBudget? budget) =>
        !closing && s.Idle && s.HasNext ? Between(s, [], [], budget) : Nothing;

    static Step Offered(Session s, Input.Offer offer, WorkTake take, bool closing, WindowBudget? budget)
    {
        if (!s.Idle || closing || !s.Waiting.IsEmpty || s.MakesRoom || s.Limits.Wait is not null || s.TakenQuestion is not null || take == WorkTake.Lost)
        {
            var wake = WakePending(s, closing, budget);
            Do back = s.Limits.Wait is null && s.TakenQuestion is null ? new Do.GiveBack() : new Do.ReturnOffer(s.LimitWait?.Next, s.AnswerWaits);
            return wake with { Then = [back, .. offer.Reserved == true ? [new Do.Leave()] : Array.Empty<Do>(), .. wake.Then] };
        }
        if (take == WorkTake.Role && !s.Resident && offer.Reserved != true)
            return new([], [offer.Reserved is null ? new Do.Reserve(offer) : new Do.GiveBack(Pause: true)]);
        return FinishTake(s, take, Wake(s, Entry.Question, offer.Text, budget, offer.Work, offer.Files, offer.From));
    }

    static Step Withdrawn(Session s, Verb? held, Input.Withdrawn lost, WorkTake take, WindowBudget? budget, bool closing)
    {
        if (s.Inactive) return Nothing;
        var step = s.Limits.Moving is not null && s.Resident && !s.Summarising ? Nothing
            : s.Limits.Wait is not null && s.State == WaitingOnPerson ? new Step([LostQuestion(s)], [])
            : s.Summarising ? Summary(s, held, lost, budget)!
            : !s.Turning && s.AnswerWaits ? new Step([LostQuestion(s)], s.State == WaitingOnPerson ? [] : [new Do.Leave()])
            : !s.Turning ? Moved(s, WaitingOnPerson, new Do.Leave())
            : lost.BeforeTurn ? Then(s, held, MarkInterrupt(s.EndTurn("interrupted"), held, withdrawn: true), budget: budget)
            : closing || held is Verb.Interrupt ? Nothing : new Step([], [new Do.Interrupt(s.Turn)]);
        if (step != Nothing && !s.Turning) step = AfterWithdrawal(s, step);
        return take == WorkTake.None ? step : step with { Then = [new Do.GiveBack(), .. step.Then] };
    }

    static SessionFact.Became LostQuestion(Session s) => new(s.Id, WaitingOnPerson, "question withdrawn");

    static Step FinishTake(Session s, WorkTake take, Step decided)
    {
        if (take == WorkTake.None) return decided;
        var end = s.Summarising ? null : decided.Written.OfType<SessionFact.TurnEnded>().FirstOrDefault();
        // The answer to give waits for one this session asked for in turn, or for whoever goes on after a hand-over.
        if (end?.Reason == "yielded" && (s.AnswerWaits || s.HandingOver) && decided.Terminal is null) return decided;
        // What was handed back for the question is its answer, whatever was said after it.
        var (result, files) = s.AnswerGiven is { } given ? (given.Text, given.Files)
            : decided.Written.OfType<SessionFact.Closed>().FirstOrDefault() is { } close ? (close.Result, close.Files) : default;
        if (decided.Written.Any(f => f is SessionFact.Waiting or SessionFact.Moved) || s.QuestionQueued && decided.Terminal is null) return decided;
        if (end is null && (s.Turning && !s.Summarising || decided.Written.LastOrDefault() is not SessionFact.Became { State: Stopped or Done or Failed })) return decided;
        var unstarted = take == WorkTake.Role && (s.QuestionQueued || s.TakenQuestion is null);
        Do finish = take == WorkTake.Lost || unstarted ? new Do.GiveBack()
            : result is not null || end?.Reason == "yielded" ? new Do.Reply(RuntimeProtocol.WorkAnswer, result ?? s.LastText) { Files = files }
            : new Do.Reply(RuntimeProtocol.WorkInterrupted);
        return decided with { Then = [finish, .. decided.Then] };
    }

    static Step AfterWithdrawal(Session s, Step step)
    {
        var after = step.After(s);
        if (after.HasNext) return step with { Then = step.Then.Add(new Do.Notify()) };
        return s.Limits.Wait is not null && after.CanRelease
            ? step with { Then = step.Then.Add(new Do.Release()) } : step;
    }

    static Step Wake(Session s, string kind, string text, WindowBudget? budget, WorkItem? work = null, IReadOnlyList<KeptFile>? files = null,
        string? from = null)
    {
        var fact = new SessionFact.Entered(s.Id, new(s.NextNumber, kind, text, From: from) { Files = files }, Work: work);
        return Between(Session.Fold(s, fact), [fact], [], budget);
    }
}
