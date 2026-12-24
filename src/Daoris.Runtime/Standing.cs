using Daoris.Configuration;
using static Daoris.Runtime.SessionState;

namespace Daoris.Runtime;

/// <summary>Where a session stands (<see cref="Standing"/>), read from what the runtime keeps of it.</summary>
public static class Standings
{
    extension(Standing)
    {
        /// <summary>A session by its id, with each wait for another session followed to where that one stands.</summary>
        public static Standing? Of(string id, Func<string, Session?> find, OpenCards cards)
        {
            const string prefix = "session/";
            // Two sessions can each wait for the other's answer until a deadline.
            var seen = new HashSet<string>();
            Standing? At(string at) => !seen.Add(at) || find(at) is not { } s ? null
                : Of(s, cards.AskedAt(at)) is { Is: Stand.Colleague, On: { } on } wait && on.StartsWith(prefix, StringComparison.Ordinal)
                    ? wait with { Cause = At(on[prefix.Length..]) } : Of(s, cards.AskedAt(at));
            return At(id);
        }

        /// <summary>A session, with the time the person was asked about an act of it that is still held.</summary>
        public static Standing Of(Session s, DateTimeOffset? asked = null)
        {
            var now = Doing(s);
            if (s.Vitals.Silence is { } silence)
                return now with { Is = silence.Programs == 0 ? Stand.Lost : Stand.Unresponsive, Since = silence.Since, Until = null, Busy = silence.Busy };
            return asked is { } at && now.Is == Stand.Progressing
                ? new(Stand.Person, "approval") { On = now.On, Since = at }
                : now with { Since = s.Vitals.Since };
        }

        /// <summary>From when the session owes a sign of life. While it waits for room or for the person nothing is owed, and a helper
        /// answers for itself. A wait with an end is owed its waking from then.</summary>
        internal static DateTimeOffset? Owed(Session s, OpenCards cards)
        {
            var now = Of(s, cards.AskedAt(s.Id));
            if (now.Is != Stand.Progressing && now.Until is null || now.Stalled) return null;
            return new[] { s.Vitals.Sign, s.Vitals.Since, now.Until, cards.ClosedAt(s.Id) }.Max();
        }

        /// <summary>What the facts say it does or waits for, before anyone asks whether it still answers.</summary>
        internal static Standing Doing(Session s)
        {
            if (s.Ended || s.State == Stopped) return new(Stand.Ended, s.State.ToString().ToLowerInvariant());
            if (s.ExitWait || s.State == Stopping) return new(Stand.Progressing, "exit");
            // A start is queued only once admission has said so. Until then it is still being prepared.
            if (s.State == Queued) return s.QueuedAt == 0 ? new(Stand.Progressing, "starting") : new(Stand.Resource, "room");
            if (s.LimitWait is { } limit) return new(Stand.Resource, "limit") { On = limit.Account, Until = limit.Next };
            if (s.PendingActs.MinBy(a => a.Seq) is { Intent: var act })
                return act.Door is { } door ? new(Stand.Progressing, "door") { On = door } : new(Stand.Progressing, "act") { On = act.Class.ToString() };
            if (s.Turning || s.State is Working or Acting) return new(Stand.Progressing, "turn");
            if (s.SittingOut) return new(Stand.Resource, "outage") { On = s.LastWork?.Cast.Provider };
            if (s.State == Starting) return new(Stand.Progressing, "starting");
            if (s.HasNext) return new(Stand.Progressing, "next");
            // The person broke off its turn. No one else sets it going again.
            if (s.HeldByPerson) return new(Stand.Person, "held");
            if (s.Questions.Values.MinBy(q => q.Deadline) is { } question)
                return new(Stand.Colleague, "question") { On = question.Session is { } to ? $"session/{to}" : question.Role, Until = question.Deadline };
            return s.Open.Values.Where(a => a.Child is not null).MinBy(a => a.Seq) is { Child: var helper }
                ? new(Stand.Colleague, "helper") { On = $"session/{helper}" }
                : new(Stand.Person, "reply");
        }
    }
}

/// <summary>When a session last gave a sign of life and when it came to stand where it stands, both by the record's clock, and the
/// sequence of the later one. What others send it is no sign of its own. The silence on record holds until the next sign.</summary>
public sealed record Vitals(DateTimeOffset Sign, DateTimeOffset Since, long Seq)
{
    public SessionFact.Silent? Silence { get; init; }

    internal Vitals After(Session? was, Session next, SessionFact fact, long seq, DateTimeOffset at)
    {
        // A sign after the one it names has ended the silence already. Work reads no live text, so it can know of fewer.
        if (fact is SessionFact.Silent silent) return silent.After >= Seq ? this with { Silence = silent } : this;
        var sign = was is null || Lives(fact);
        var moved = was is null || Standing.Doing(was) != Standing.Doing(next);
        return sign || moved ? new(sign ? at : Sign, moved ? at : Since, seq) : this;
    }

    // Words, a question or an answer handed to a session and the driver's receipt for them say nothing about whether it still works.
    // Neither do the readings of usage, which can come from the account alone.
    static bool Lives(SessionFact fact) => fact is not (SessionFact.Entered { Entry.Kind: Entry.Message or Entry.Question or Entry.Answer }
        or SessionFact.ActEnded { Result.Kind: Entry.Answer } or SessionFact.SteerReceipt or SessionFact.Unconfirmed
        or SessionFact.QuestionSent or SessionFact.Answered or SessionFact.LimitChanged or SessionFact.CompactAsked
        or SessionFact.Used or SessionFact.AccountUsed or SessionFact.Filled);
}
