using System.Globalization;
using System.Text.Json;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Runtime;
using static Daoris.Runtime.Protocol.RuntimeProtocol;
using static Daoris.Work.WorkProtocol;

namespace Daoris.Work;

/// <summary>The last word about work that stood still since then: who was told, none being the person, and when, or when that lead last acted on it.
/// Times counts the words about one holder, or about the task while it has none.</summary>
sealed record Told(DateTimeOffset? Since, string? To, DateTimeOffset At, string? Holder, int Times);

// One judgement of where a task stands, for its lead, for the person's list and for the shell's timer (note 77).
public sealed partial class Board
{
    /// <summary>Its holder answers for a task until it can do no more alone. Then the board says what has to come next.
    /// A wait carries where the thing it waits for stands, all the way down, so trouble shows once, at the work that has it.</summary>
    public Standing StandingOf(BoardItem task, Func<string, Standing?> session) => StandingOf(task, session, t => t.RetryAt);

    internal Standing StandingOf(BoardItem task, Func<string, Standing?> session, Func<BoardItem, DateTimeOffset?> scheduled)
    {
        Standing Here(Stand stand, string reason, string? on = null) => new(stand, reason) { On = on, Since = task.Since };
        Standing Retry() => new(Stand.Resource, "retry") { Since = task.Failing!.Since, Until = scheduled(task) };
        if (task.Settled) return Here(Stand.Ended, task.Status);
        if (task.Paused)
        {
            var by = task.Notes.FirstOrDefault(n => n.Action == "pause")?.Author;
            var lead = by is not null && SessionOf(by) is { } steering ? RootOf(steering) : null;
            return lead is not null && Answers(lead, session) ? Here(Stand.Colleague, "paused") with { With = $"session/{lead}" } : Here(Stand.Person, "paused");
        }
        if (task.Holder is { } holder)
        {
            // Its session has ended and the board has yet to say so.
            if (session(holder) is not { Is: not Stand.Ended } own) return Here(Stand.Progressing, task.Stopping ? "exit" : "turn");
            if (own is not { Is: Stand.Person, Reason: "reply" }) return InHand(task, own, session);
            if (task.Stopping) return Here(Stand.Progressing, "exit");
            if (Unread(holder)) return task.Failing is null ? own with { Is = Stand.Progressing, Reason = "next" } : Retry();
            if (task.WaitingFor.IsEmpty) return InHand(task, own, session);
        }
        if (!task.WaitingFor.IsEmpty)
        {
            var (id, first) = task.WaitingFor.Select(id => (id, StandingOf(items[id], session, scheduled))).MaxBy(w => w.Item2.Root.Is);
            return Here(Stand.Colleague, "task", $"task/{id}") with { Cause = first };
        }
        if (task.Settling)
        {
            var (id, helper) = Helpers(task.LastSession!).Select(id => (id, session(id))).MaxBy(h => h.Item2?.Root.Is);
            return Here(Stand.Colleague, "settling", $"session/{id}") with { Cause = helper };
        }
        return task.Status switch
        {
            "person" or "readyToLand" => Here(Stand.Person, task.Status),
            "ready" => InHand(task, task.Stopping || task.Delivery == "stopped" ? Here(Stand.Person, "stopped")
                : task.LastSession is null && !task.Notes.Any(n => n is { Action: Freed, Author: Author }) ? Here(Stand.Person, "unstaffed")
                : Here(Stand.Lost, "failed"), session),
            _ when task.Failing is not null => Retry(),
            "checking" => Checked(),
            var other => Here(Stand.Progressing, other),
        };

        Standing Checked()
        {
            // Often nobody reads it, and MaxBy has no answer for an empty list of pairs.
            var (id, reading) = task.Readers.Select(id => (id, session(id))).Where(r => r.Item2 is { Is: not Stand.Ended })
                .OrderByDescending(r => r.Item2!.Root.Is).FirstOrDefault();
            return id is not null ? Here(Stand.Colleague, "reader", $"session/{id}") with { Cause = reading }
                : task.Landings is [{ State: "waiting" or "running" } landing, ..]
                    ? Here(landing.State == "running" ? Stand.Progressing : Stand.Resource, "landing", landing.Line)
                : Here(Stand.Progressing, "checking", task.Requirements.Find(r => r.State == "running")?.Check.Name);
        }
    }

    static bool Answers(string holder, Func<string, Standing?> session) => session(holder) is { Stalled: false, Is: not Stand.Ended };

    // Work handed out that cannot go on alone has someone else waiting for it. Its writer is asked once to hand back what it has.
    // After that it is for the nearest lead that still answers, until that lead has been told and let its time pass (D45 leaves the worker alone).
    // A lead and a writer that get no further between them do not go on by turns. After three words it is the person's.
    Standing InHand(BoardItem task, Standing now, Func<string, Standing?> session)
    {
        var idle = now is { Is: Stand.Person, Reason: "reply" };
        if (!task.Part || !(idle || now.Stalled || now is { Is: Stand.Person, Reason: "unstaffed" or "stopped" })
            || LastTold(task, now) is { To: null } || task.Told is { Times: >= 3 } told && told.Holder == task.Holder && LastTold(task, now) is null) return now;
        var with = idle && task.Reminded != task.Holder ? task.Holder
            : Lineage(task).Skip(1).Select(t => t.Holder).Append(ConversationOf(task)).FirstOrDefault(h => h is not null && Answers(h, session));
        if (with is null) return now;
        return (now.Stalled ? now : now with { Is = Stand.Colleague, Reason = idle ? "handBack" : now.Reason }) with { With = $"session/{with}" };
    }

    /// <summary>Whom Work last told about this standstill. One that began at another time is another.</summary>
    internal static Told? LastTold(BoardItem task, Standing now) => task.Told is { } told && told.Since == now.Since ? told : null;

    // The sessions that read a submission belong to its task while it is checked.
    void Join(SessionFact fact)
    {
        if (fact is SessionFact.Requested { ReadOnly: true, Parent: null, Task: { } id } reader && Find(id) is { Status: "checking" } task)
            items[id] = task with { Readers = task.Readers.Add(reader.Session) };
    }

    // A retry owes the same call under its new sequence. Delivery reports on the claim instead.
    void Fail(Message change)
    {
        var task = this[change.Subject];
        if (change.Kind == Offered || change.Kind == DeliveryProtocol.Retrying && (change.Re != task.Claim || task.Status != "checking")) return;
        var prior = change.Re is { } attempt ? task.FailureOf(attempt) : null;
        var left = prior is null ? task.Failures : task.Failures.Remove(prior);
        if (change.Kind is Retrying or DeliveryProtocol.Retrying)
        {
            var id = change.Kind == Retrying ? Latest : task.Claim;
            left = left.Add(new(id, change.Text ?? change.Kind, prior?.Since ?? time, NextTryOf(change)))
                .Sort((a, b) => Nullable.Compare(a.Next, b.Next));
        }
        if (left != task.Failures) items[task.Id] = task with { Failures = left };
    }

    /// <summary>The one moment a refused call is tried again, for the timer that does it and for whoever looks at the task.</summary>
    internal static DateTimeOffset? NextTryOf(Message retry) =>
        retry.Attrs[NextTry] is Value.Text at ? DateTimeOffset.Parse(at.V, CultureInfo.InvariantCulture) : null;

    // Whom a note says was told that the task does not move. What a lead does about it gives it its time again.
    BoardItem Heard(BoardItem task, Note note) => note is { Action: Telling, Standing: { } stood }
        ? task with
        {
            Told = new(stood.Since, stood.With, time, task.Holder, task.Told is { } prior && prior.Holder == task.Holder ? prior.Times + 1 : 1),
            Reminded = task.Holder is { } holder && stood.With == $"session/{holder}" ? holder : task.Reminded,
        }
        : task.Told is { } told && SessionOf(note.Author) is not null ? task with { Told = told with { At = time } } : task;
}
