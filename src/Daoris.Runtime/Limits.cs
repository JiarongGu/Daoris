using System.Collections.Immutable;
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

    /// <summary>The person's hand-over continues the work with the chosen cast, or leaves the session as it was and says why.</summary>
    static Step HandOver(Session s, MovePlan.Decision? choice)
    {
        if (choice?.Move is { } move) return Move(s, move, [], [new Do.Answer()]);
        var none = choice?.Passed is not { IsDefaultOrEmpty: false };
        var why = none ? "the role names no other cast in next" : string.Join("; ", choice!.Passed);
        return new([], [new Do.Refuse($"no other cast of the {s.Role} role can take it now ({why}); it goes on as it was")
            { Move = none ? "none" : "unavailable" }]);
    }

    static Step KeepWork(Session s, MovePlan.Decision plan, SessionFact[] facts, Do[] then, WindowBudget? budget)
    {
        var reason = plan.Passed.IsDefaultOrEmpty ? "" : " " + string.Join("; ", plan.Passed);
        var keep = new SessionFact.Entered(s.Id, Next(s, Entry.Continue, HandOffs.None(s.Role) + "." + reason));
        return Between(Session.Fold(s, keep), [.. facts, keep], then, budget);
    }

    /// <summary>A hand-over whose new cast cannot be prepared returns to the cast it left, once.</summary>
    static Step GoBack(Session s, SessionFact.Moved handed, string why)
    {
        var back = new SessionFact.Moved(s.Id, handed.To, handed.From, handed.Why, true, []) { Back = why };
        return new([back], [Prepare(Session.Fold(s, back))]);
    }

    static Step LimitStop(Session s, SessionFact[] facts) =>
        new([.. facts, new SessionFact.Became(s.Id, Stopped, s.Parent is null ? null : "limited")], []);

    static Step Move(Session s, SessionFact.Moved move, SessionFact[] facts, Do[] then, string? text = null, bool reset = false)
    {
        var entry = Next(s, reset ? Entry.Reset : Entry.Continue, text ?? "continue");
        Do next = s.Resident ? new Do.Close() : Prepare(Session.Fold(s, move));
        return Write(s, [.. facts, move, new SessionFact.Entered(s.Id, entry)], Starting, [.. then, next]);
    }
}
