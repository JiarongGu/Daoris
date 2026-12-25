using static Daoris.Runtime.SessionState;

namespace Daoris.Runtime;

public static partial class Machine
{
    // Only a helper ends by the reason it stopped with. A conversation keeps the reason and can be resumed.
    static string? Ending(Session s, string? why) => s.Parent is null ? null : why;

    // Its runs kept dying and no other cast takes the work. The conversation stops with the turn it owes.
    static Step Lost(Session s, Verb? held, string why, SessionFact[] facts)
    {
        if (s.NeedsContinuation && !s.Continuing)
            facts = [.. facts, new SessionFact.Entered(s.Id, Next(s, Entry.Continue, "continue", facts.Count(f => f is SessionFact.CutOff)))];
        return FinishStop(s, held, [.. facts, new SessionFact.Became(s.Id, Stopped, why)], null);
    }

    // An accepted stop can also end a helper. Its answer still waits for the children.
    static Step FinishStop(Session s, Verb? held, IEnumerable<SessionFact> facts, string? failure) =>
        new(failure is null ? [.. facts] : Fail(s, null, failure, [.. facts]).Written, [.. Release(s, held)]);

    // One close for a logical run, including an opening that never reported Ready.
    // The driver supplies evidence. The request that began cleanup determines the charge.
    static Step Settlement(Session s, Verb? held, Input.Settled proof, WindowBudget? budget = null, MovePlan.Decision? choice = null)
    {
        if (proof.Run != s.LogicalRun) return Nothing;
        var lost = proof.Request is null;
        var death = proof.Request is { Unexpected: true };
        var interrupted = !death && (held is Verb.Interrupt or Verb.Stop ||
            s.TakenQuestion is not null && proof.Request is { Failure: null });
        var close = new SessionFact.RunClosed(s.Id, proof.Run, proof.End?.Reason ?? (lost ? "lost" : "closed by the runtime"),
            lost ? RunCause.Lost : death ? RunCause.Death : RunCause.Runtime)
        {
            RuntimeReason = proof.End?.Reason is null,
            Exit = proof.End?.Exit,
            LastLines = proof.End?.LastLines,
        };
        var facts = new List<SessionFact>();
        var turning = s.Turning;
        var asked = turning && s.TakenQuestion is not null;
        if (turning)
        {
            if (Partial(s) is { } part) { facts.Add(part); s = Session.Fold(s, part); }
            var end = interrupted ? MarkInterrupt(s.EndTurn("interrupted"), held, held is null)
                : s.EndTurn("cut") with { QuestionEnded = death && s.TakenQuestion is not null };
            facts.Add(end);
            s = Session.Fold(s, end);
        }
        facts.Add(close);
        var after = Session.Fold(s, close);
        // A reply or continuation must follow every cut in the same commit.
        foreach (var cut in Cuts(s))
        {
            facts.Add(cut);
            after = Session.Fold(after, cut);
        }
        if (after.State == Stopping)
        {
            // A stop between submitting the result and yielding keeps the answer and leaves the queue for resume.
            if (after.Result is not null && (after.OwnConversation || after.HasFollowUp))
                facts.Add(KeptReply(after));
            // Nobody ended the turn a failure cut. It waits for the resume, as it would for another run. One a question came with has had its answer.
            else if (turning && !interrupted && !asked && !s.Summarising && after.Why is not null && Resumes(after) && !after.Continuing)
                facts.Add(new SessionFact.Entered(s.Id, Next(after, Entry.Continue, "continue")));
            facts.Add(new SessionFact.Became(s.Id, Stopped, after.Parent is null ? after.Why : null) { Unfit = after.Unfit });
            return FinishStop(after, held, facts, Ending(after, after.Why) ?? proof.Request?.Failure);
        }
        if (lost) return new([.. facts], []);
        if (proof.Request!.Failure is { } why) return Fail(after, held, why, [.. facts]);
        if (s.ReadOnly && proof.End is { ProtocolFailure: true } broken) return Fail(after, held, broken.Reason, [.. facts]);
        if (HandBack(after) is { } result) return HandedBack(after, held, [.. facts], result);
        if (after.Inactive) return new([.. facts], [.. Release(after, held)]);
        var unopened = proof.Request.Unopened;
        if (death)
        {
            // Asking the same program for the same cast again changes nothing. Any other death can be the moment's.
            var unsuited = proof.End is { Unsuited: true };
            if (!unsuited && (turning || s.State == Starting && s.Continuing) && s.Cuts < proof.Retries)
                return Write(after, [.. facts], Starting, [new Do.Leave(), new Do.Backoff(s.Attempt, proof.Run)]);
            unopened = unsuited ? close.Reason : $"its run ended: {close.Reason}";
        }
        // An idle conversation loses nothing with its run. It is as if it had parked, and the next message opens another.
        if (unopened is not null && !(death && s.State == WaitingOnPerson && !s.ReadOnly))
        {
            if (!s.Resident && Opening(after) is { } handed) return GoBack(after, handed, unopened, [.. facts]);
            var end = Resumes(after) ? Lost(after, held, unopened, [.. facts]) : Fail(after, held, unopened, [.. facts]);
            // A summary's cast is not the one at work, and a question asked of a turn that died has had its answer.
            if (s.Summarising || asked) return end;
            // The person tried another cast, and nobody in the role's order takes the work from it. The one before still can.
            return PassOn(after, choice, unopened, [.. facts], after.Limits.Unproven is { } tried ? GoBack(after, tried, unopened, [.. facts]) : end);
        }
        if (after.Limits.Moving is not null && after.State == Starting)
            return new([.. facts], [Prepare(after)]);
        if (after.State == Starting)
            return Between(after, [.. facts], [], budget, admitted: true);
        if (after.State == WaitingOnPerson)
        {
            Do leave = after.Limits.Current is not null && after.CanRelease ? new Do.Release() : new Do.Leave();
            return new([.. facts], [leave, .. !after.HasNext ? [] : new Do[] { new Do.Notify() }]);
        }
        var answer = Answered(held is Verb.Interrupt);
        return HandingBack(after) || !after.HasNext
            ? Write(after, [.. facts], WaitingOnPerson, [.. answer, .. after.NeedsConsumer ? [new Do.Leave()] : Release(after)])
            : Write(after, [.. facts], Starting, [.. answer, new Do.Leave(), new Do.Admit()]);
    }
}
