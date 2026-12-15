using System.Collections.Immutable;
using Daoris.Configuration;
using static Daoris.Runtime.SessionState;

namespace Daoris.Runtime;

public static partial class Machine
{
    static bool Waits(ImmutableArray<LimitStep> steps) => steps.IsDefault ||
        steps.FirstOrDefault(step => step is LimitStep.Wait or LimitStep.Stop) == LimitStep.Wait;

    static Step AtLimit(Session s, SessionFact[] facts, Do[] then, MovePlan.Decision? choice, ImmutableArray<LimitStep> steps)
    {
        if (choice?.Move is { } move) return Move(s, move, facts, then);
        if (!Waits(s.Limits.OnLimit ?? steps))
        {
            if (s.Parent is not null) return LimitedHelper(s, facts, then);
            return Write(s, facts, Stopped, [.. then, .. s.Resident ? [new Do.Close()] : Release(s)]);
        }
        var wait = choice?.Earlier ?? s.Limits.Reset.Waiting(s.Id);
        if (!s.Resident) then = [.. then, new Do.Leave()];
        if (Session.Fold(s, wait).NextInput is not null) then = [.. then, new Do.Notify()];
        return Write(s, [.. facts, wait], WaitingOnPerson, then);
    }

    static Step ChangeLimit(Session s, Verb.ChangeLimit change, MovePlan.Decision? choice)
    {
        if (s.Limits.Wait is null) return Refused("it is not waiting at a limit");
        if (!s.Listening) return Refused("its wait already accepted a wake");
        var step = choice?.Move is { } move ? Move(s, move, [], [new Do.Answer()])
            : Waits(change.Steps) ? new Step([choice?.Earlier ?? s.Limits.Reset.Waiting(s.Id)], [new Do.Answer()])
            : s.Parent is not null ? LimitedHelper(s, [], [new Do.Answer()])
            : Asked(s, new Verb.Stop(), false, true);
        return step.VerbAnswer is Do.Refuse ? step : step with { Written = step.Written.Insert(0, new SessionFact.LimitChanged(s.Id, change.Steps)) };
    }

    static Step LimitedHelper(Session s, SessionFact[] facts, Do[] then)
    {
        // Like a top-level stop, On turns this into Stopping until the run settles.
        if (s.OwnsRun) return new([.. facts, new SessionFact.Became(s.Id, Stopped, "limited")], [.. then]);
        var failure = Fail(s, null, "limited", before: facts);
        return failure with { Then = [.. then, .. failure.Then] };
    }

    static Step Move(Session s, SessionFact.Moved move, SessionFact[] facts, Do[] then, bool reset = false)
    {
        var input = reset ? new SessionFact.Entered(s.Id, Next(s, Entry.Reset, "continue")) : Continue(s);
        Do next = s.Resident ? new Do.Close() : Prepare(Session.Fold(s, move));
        return Write(s, [.. facts, move, input], Starting, [.. then, next]);
    }
}
