using static Daoris.Runtime.SessionState;

namespace Daoris.Runtime;

public static partial class Machine
{
    static string ParentFailure(Parent parent) => $"parent session {parent.Session} ended or stopped";

    static Step Returned(Session at, Verb? held, Input.Returned r, bool attached) =>
        at.Open.GetValueOrDefault(r.Act)?.Child != r.Close.Session ? Nothing : Then(at, held, new SessionFact.ActEnded(at.Id, r.Act,
            r.Close.Failed is null ? ActEnd.Done : ActEnd.Refused,
            Next(at, Entry.Answer, $"Helper {r.Close.Session}\n{r.Close.Failed ?? r.Close.Result}") with { Act = r.Act }) { Re = r.Seq }, attached);

    static SessionFact.Closed? HandBack(Session s)
    {
        if (s.Ended) return null;
        if (s.Result is not null) return new(s.Id, s.Result);
        if (s.Parent is null || s.EndReason is null or "limited" || s.HeldByPerson || s.State == Stopped
            || !s.Questions.IsEmpty || DoorOpen(s) || !s.Waiting.IsEmpty || !s.Offered.IsEmpty) return null;
        if (s.EndReason == "yielded") return new(s.Id, s.LastText);
        return new(s.Id, Failed: s.EndReason);
    }

    static Step HandedBack(Session s, Verb? held, SessionFact[] facts, SessionFact.Closed? close = null) =>
        close?.Failed is { } why ? Fail(s, held, why, before: facts) :
        Write(s, [.. facts, close ?? new SessionFact.Closed(s.Id, s.Result)], Done,
            [.. Answered(held is Verb.Interrupt), new Do.Close(DropReports: !s.Resident), .. s.Resident ? [] : Release(s),
                .. held is Verb.Stop ? [new Do.Refuse("it has already handed back")] : Array.Empty<Do>()]);
}
