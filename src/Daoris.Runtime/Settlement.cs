using static Daoris.Runtime.SessionState;

namespace Daoris.Runtime;

public static partial class Machine
{
    // One close for a logical run, including an opening that never reported Ready.
    // The driver supplies evidence. The request that began cleanup determines the charge.
    static Step Settlement(Session s, Verb? held, Input.Settled proof, WindowBudget? budget = null)
    {
        if (proof.Run != s.LogicalRun) return Nothing;
        var lost = proof.Request is null;
        var death = proof.Request is { Unexpected: true };
        var interrupted = !death && (held is Verb.Interrupt or Verb.Stop ||
            !proof.Shutdown && s.TakenQuestion is not null && proof.Request is { Failure: null });
        var close = new SessionFact.RunClosed(s.Id, proof.Run, proof.End?.Reason ?? (lost ? "lost" : "closed by the runtime"),
            lost ? RunCause.Lost : death ? RunCause.Death : RunCause.Runtime)
        { Exit = proof.End?.Exit, LastLines = proof.End?.LastLines };
        var facts = new List<SessionFact>();
        var turning = s.Turning;
        if (turning)
        {
            if (Partial(s) is { } part) { facts.Add(part); s = Session.Fold(s, part); }
            var end = interrupted ? MarkInterrupt(s.EndTurn("interrupted"), held, held is null)
                : s.EndTurn("cut") with { QuestionEnded = death && s.TakenQuestion is not null };
            facts.Add(end);
            s = Session.Fold(s, end);
        }
        facts.Add(close);
        facts.AddRange(Cuts(s));
        var after = Session.Fold(s, close);
        if (after.State == Stopping)
        {
            // A parent's end during disposal still needs the child's close.
            // The accepted stop has also succeeded, even if the child cannot resume.
            var stopped = new SessionFact.Became(s.Id, Stopped);
            facts.Add(stopped);
            if ((after.Why ?? proof.Request?.Failure) is { } failure)
                return Fail(Session.Fold(after, stopped), held, failure, [.. facts]);
            return new([.. facts], lost || proof.Shutdown ? [] : [.. Release(after, held)]);
        }
        if (lost || proof.Shutdown) return new([.. facts], []);
        if (proof.Request!.Failure is { } why) return Fail(after, held, why, [.. facts]);
        if (HandBack(after) is { } result) return HandedBack(after, held, [.. facts], result);
        if (after.Inactive) return new([.. facts], [.. Release(after, held)]);
        if (death)
        {
            if (!(turning || s.State == Starting && s.Continuing) || s.Cuts >= proof.Retries)
                return Fail(after, held, $"its run ended: {close.Reason}", [.. facts]);
            return Write(after, [.. facts], Starting, [new Do.Leave(), new Do.Backoff(s.Attempt, proof.Run)]);
        }
        if (after.Limits.Moving is not null && after.State == Starting)
            return new([.. facts], [new Do.Leave(), Prepare(after)]);
        if (after.State == Starting)
            return Between(s with { Resident = false }, [.. facts], [], budget, admitted: true);
        if (after.State == WaitingOnPerson)
        {
            Do leave = after.Limits.Current is not null && after.CanRelease ? new Do.Release() : new Do.Leave();
            return new([.. facts], [leave, .. after.NextInput is null ? [] : new Do[] { new Do.Notify() }]);
        }
        var answer = Answered(held is Verb.Interrupt);
        return HandingBack(after) || after.NextInput is null
            ? Write(after, [.. facts], WaitingOnPerson, [.. answer, .. after.NeedsConsumer ? [new Do.Leave()] : Release(after)])
            : Write(after, [.. facts], Starting, [.. answer, new Do.Leave(), new Do.Admit()]);
    }
}
