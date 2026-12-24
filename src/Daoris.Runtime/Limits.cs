using System.Collections.Immutable;
using Daoris.Configuration;
using Daoris.Runtime.Protocol;
using static Daoris.Runtime.SessionState;

namespace Daoris.Runtime;

public static partial class Machine
{
    internal static bool Waits(ImmutableArray<LimitStep> steps) => steps.IsDefault ||
        steps.FirstOrDefault(step => step is LimitStep.Wait or LimitStep.Stop) == LimitStep.Wait;

    static Step AtLimit(Session s, SessionFact[] facts, Do[] then, MovePlan.Decision? choice, ImmutableArray<LimitStep> steps)
    {
        if (choice?.Move is { } move) return Move(s, move, facts, then);
        if (!Waits(s.Limits.OnLimit ?? steps)) return LimitStop(s, facts);
        var wait = choice?.Earlier ?? s.Limits.Reset.Waiting(s.Id);
        if (!s.Resident) then = [.. then, new Do.Leave()];
        if (Session.Fold(s, wait).NextInput is not null) then = [.. then, new Do.Notify()];
        return Write(s, [.. facts, wait], WaitingOnPerson, then);
    }

    static Step ChangeLimit(Session s, Verb.ChangeLimit change, MovePlan.Decision? choice)
    {
        var step = choice?.Move is { } move ? Move(s, move, [], [new Do.Answer()])
            : Waits(change.Steps) ? new Step([choice?.Earlier ?? (s.Limits.Current is null ? s.LimitWait! : s.Limits.Reset.Waiting(s.Id))], [new Do.Answer()])
            : s.Parent is not null ? LimitStop(s, [])
            : Asked(s, new Verb.Stop(), false, true);
        return step.VerbAnswer is Do.Refuse ? step : step with { Written = step.Written.Insert(0, new SessionFact.LimitChanged(s.Id, change.Steps)) };
    }

    /// <summary>The person's hand-over continues the work with the chosen cast, or leaves the session as it was and says why. A cast the person named
    /// goes on by itself only with a turn that a limit or a failure cut. After a finished reply or the person's own interrupt the next words are theirs,
    /// and a stopped session goes on with what a resume would.</summary>
    static Step HandOver(Session s, Verb.Move asked, MovePlan.Decision? choice)
    {
        if (choice?.Move is { InPlace: true } effort) return new([], [new Do.Adjust(effort)]);
        if (choice?.Move is { } move) return Move(s, move, [], [new Do.Answer()], rests: asked.To is not null && Rests(s));
        var none = choice?.Passed is not { IsDefaultOrEmpty: false };
        if (asked.To is { } to)
            return Refused($"{(none ? $"{Fitness.Name(to)} could not be asked" : string.Join("; ", choice!.Passed.Distinct()))}; it stays as it was");
        var why = none ? "the role names no other cast in next" : string.Join("; ", choice!.Passed);
        return new([], [new Do.Refuse($"no other cast of the {s.Role} role can take it now ({why}); it goes on as it was")
            { Move = none ? "none" : "unavailable" }]);
    }

    static bool Rests(Session s) => s.State == Stopped || s.EndReason == "yielded" || s.HeldByPerson || s.Continuing;

    /// <summary>The run that waits was asked for another effort (note 199). It goes on with it, or the same move opens it again where it cannot change one.
    /// A refusal leaves everything as it was. Where nobody knows what became of the request, the run closes and the next words open it as recorded.</summary>
    static Step Adjusted(Session s, Verb? held, Input.Adjusted answer, WindowBudget? budget)
    {
        var (move, asking) = (answer.Move, held is Verb.Move);
        Do refused = new Do.Refuse($"{Fitness.Name(move.To)} at {(move.To.Effort is { } level ? $"the effort {level}" : "its own effort")}: {answer.Why}; it stays as it was");
        switch (answer.Outcome)
        {
            case Adjustment.Unsupported: return asking ? Move(s, move with { InPlace = false }, [], [new Do.Answer()], rests: Rests(s)) : Nothing;
            case Adjustment.Refused: return new([], asking ? [refused] : []);
            case Adjustment.Unknown: return new([], asking ? [refused, new Do.Close()] : [new Do.Close()]);
        }
        // After a finished reply the next words are the person's. A turn that was cut is owed, also where the run was sitting out an outage.
        if (s.State == WaitingOnPerson && Rests(s)) return new([move], [.. Answered(asking)]);
        SessionFact[] facts = s.Continuing ? [move] : [move, new SessionFact.Entered(s.Id, Next(s, Entry.Continue, "continue"))];
        return Between(facts.Aggregate(s, (at, fact) => Session.Fold(at, fact)), facts, Answered(asking), budget);
    }

    static Step KeepWork(Session s, MovePlan.Decision plan, SessionFact[] facts, Do[] then, WindowBudget? budget)
    {
        var reason = plan.Passed.IsDefaultOrEmpty ? "" : " " + string.Join("; ", plan.Passed);
        var keep = new SessionFact.Entered(s.Id, Next(s, Entry.Continue, HandOffs.None(s.Role) + "." + reason));
        return Between(Session.Fold(s, keep), [.. facts, keep], then, budget);
    }

    /// <summary>The move whose new cast has not opened yet, none for one already going back.</summary>
    static SessionFact.Moved? Opening(Session s) => !s.Resident && s.Limits.Moving is { Back: null } move ? move : null;

    /// <summary>A move whose new cast never opened returns to the cast it left, as it held its account, once. At a limit that cast's next preparation
    /// finds the account spent and chooses again without the one that failed. The turn a cast died over goes back with it.</summary>
    static Step GoBack(Session s, SessionFact.Moved handed, string why, SessionFact[]? before = null, Unfit? unfit = null)
    {
        var pinned = s.Runs.LastOrDefault(r => r.Summary is null && r.Cast == handed.From)?.Pinned ?? s.LastWork?.Pinned ?? true;
        var back = new SessionFact.Moved(s.Id, handed.To, handed.From, handed.Why, pinned, []) { Back = why, Unfit = unfit };
        var after = Session.Fold(s, back);
        return ContinueIfNeeded(after, s.NeedsContinuation, Write(s, [.. before ?? [], back], s.State == Queued ? Queued : Starting, [Prepare(after)]));
    }

    /// <summary>The cast at work cannot go on, and no limit is why. Another its role allows takes the work up where it was left, asked nothing again.
    /// With none the session ends as it does <paramref name="alone"/>. The place is the session's, and goes on with it.</summary>
    static Step PassOn(Session s, MovePlan.Decision? choice, string why, SessionFact[] facts, Step alone)
    {
        if (choice is null) return alone with { Stranded = s };
        if (choice.Move is not { } move) return alone;
        move = move with { Failed = why };
        var after = Session.Fold(s, move);
        return ContinueIfNeeded(after, s.NeedsContinuation, Write(s, [.. facts, move], Starting, [Prepare(after) with { TakesOver = true }]));
    }

    // The provider refused a context as too long this often in a row without the turns between getting anything done.
    const int Refusals = 3;

    /// <summary>The turn ended with the provider not serving it, and neither a limit nor a person is why. A context it refused as too long is
    /// shortened for the same cast to go on, and only one that cannot get shorter needs a cast with more room. An outage goes to another cast,
    /// and without one the run sits a passing one out. Null where the turn ends like any other.</summary>
    static Step? Unfinished(Session s, Session after, Verb? held, SessionFact.TurnEnded end, SessionFact[] facts, Do[] then, WindowBudget? budget,
        Input.LimitDecided? decision)
    {
        var full = after.Overflowed;
        if (!full && end.Outage is null && !(s.ReadOnly && end.Reason == "providerFailed")
            || after.Result is not null || HandingBack(after) || s.TakenQuestion is not null) return null;
        // An interrupted reading proves nothing, so whoever asked for it hears at once instead of at its deadline.
        if (s.ReadOnly) return Fail(after, held, end.Detail ?? end.Reason, facts);
        if (decision?.Choice.Move is { } move) return Move(after, move with { Failed = end.Detail ?? end.Reason }, facts, then);
        Step Again(Do next) => Write(s, [.. facts, new SessionFact.Entered(s.Id, Next(after, Entry.Continue, "continue"))], Starting, [.. then, next]);
        if (!full) return decision?.Pause is { } pause ? Again(new Do.Backoff(after.Attempt, after.Run) { Outage = (after.Turn, pause) }) : null;
        if (after.Overflows < Refusals && budget?.Plan(after).IsEmpty == false)
            return Again(new Do.Close());
        // Nothing here would change with another try. The person can still answer, hand it over or branch.
        var alone = HandBack(after) is { } close ? HandedBack(after, held, facts, close)
            : after.NextInput is null ? Write(s, facts, WaitingOnPerson, then) : Between(after, facts, then, budget);
        return decision is null ? alone with { Stranded = after } : alone;
    }

    /// <summary>The person's words end a pause early. The cut turn still goes first.</summary>
    static Step Sooner(Session s, Step said, WindowBudget? budget) =>
        said.Written.IsEmpty ? said : Between(said.After(s), [.. said.Written], [.. said.Then], budget);

    static Step LimitStop(Session s, SessionFact[] facts) =>
        new([.. facts, new SessionFact.Became(s.Id, Stopped, s.Parent is null && !s.Leased ? null : RuntimeProtocol.AtLimit)], []);

    static Step Move(Session s, SessionFact.Moved move, SessionFact[] facts, Do[] then, string? text = null, bool reset = false, bool rests = false)
    {
        Do next = s.Resident ? new Do.Close() : Prepare(Session.Fold(s, move));
        // A change of model keeps a colleague's turn. Their reply or the person's next words wake the new model.
        // An agent's own hand-over, a reset or a cut turn has work to pass on immediately.
        if (rests || move.ByPerson && s.Replied && Standings.Doing(s).Is == Stand.Colleague)
            return Write(s, [.. facts, move], Starting, [.. then, next]);
        var entry = Next(s, reset ? Entry.Reset : Entry.Continue, text ?? "continue");
        return Write(s, [.. facts, move, new SessionFact.Entered(s.Id, entry)], Starting, [.. then, next]);
    }
}
