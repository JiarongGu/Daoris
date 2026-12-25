using static Daoris.Runtime.SessionState;

namespace Daoris.Runtime;

public static partial class Machine
{
    static string ParentFailure(Parent parent) => $"parent session {parent.Session} ended or stopped";

    static Step Returned(Session at, Verb? held, Input.Returned r, bool attached) =>
        at.Open.GetValueOrDefault(r.Act)?.Child != r.Close.Session ? Nothing :
            Then(at, held, new SessionFact.ActEnded(at.Id, r.Act, r.Close.Failed is null ? ActEnd.Done : ActEnd.Refused,
                Next(at, Entry.Answer, at.Open[r.Act].Intent.Door == Session.Ask
                    ? Question.Headed(r.Close.Session, r.Close.Failed is null ? r.Close.Session : null, Question.From(r.Close))
                    : $"Helper {r.Close.Session}\n{r.Close.Failed ?? r.Close.Result}") with { Act = r.Act, Files = r.Close.Files }) { Re = r.Seq }, attached);

    static SessionFact.Closed? HandBack(Session s)
    {
        if (s.Ended) return null;
        if (s.Result is not null) return new(s.Id, s.Result, Reader: s.Reader) { Files = s.ResultFiles };
        if (s.Parent is null || s.EndReason is null or "limited" || s.HeldByPerson || s.Inactive
            || !s.Questions.IsEmpty || DoorOpen(s) || !s.Waiting.IsEmpty || s.OpenOffers.Any()) return null;
        if (s.EndReason != "yielded") return new(s.Id, Failed: s.EndReason);
        if (s.PreviousSubmission is not { } prior) return new(s.Id, s.LastText);
        var result = s.LastText.Length == 0 || prior.Text == s.LastText ? prior.Text
            : $"{prior.Text}\n\n[Follow-up]\n{s.LastText}";
        return new(s.Id, result) { Files = prior.Files };
    }

    static SessionFact.Entered KeptReply(Session s) =>
        new(s.Id, Next(s, Entry.Said, s.Result!) with { Files = s.ResultFiles });

    static Step HandedBack(Session s, Verb? held, SessionFact[] facts, SessionFact.Closed close, WindowBudget? budget = null)
    {
        if (close.Failed is { } why) return Fail(s, held, why, before: facts);
        // Settle a steer before closing over it. A driver that did not take it returns it to the ordinary queue.
        if (!s.Inactive && held is not Verb.Stop)
        {
            var then = Answered(held is Verb.Interrupt);
            if (s.HasFollowUp)
            {
                var reply = KeptReply(s);
                return Between(Session.Fold(s, reply), [.. facts, reply], then, budget);
            }
            if (s.OpenOffers.Any()) return Write(s, facts, WaitingOnPerson, then);
        }
        return Write(s, [.. facts, close], Done,
            [.. Answered(held is Verb.Interrupt), .. Release(s),
                .. held is Verb.Stop ? [new Do.Refuse("it has already handed back")] : Array.Empty<Do>()]);
    }
}
