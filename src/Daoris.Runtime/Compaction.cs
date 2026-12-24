using System.Collections.Immutable;
using Daoris.Configuration;
using Daoris.Runtime.Protocol;
using static Daoris.Runtime.SessionState;

namespace Daoris.Runtime;

/// <summary>A session's side of making room (note 163). <see cref="WindowBudget"/> decides what gives way. This says what a session has open, whose count
/// holds, and writes the change down.</summary>
static class Compaction
{
    /// <summary><paramref name="asked"/> is the person's wish for room, which is measured in a window of unknown size against what it holds.
    /// <paramref name="given"/> is what the attempt runs with, none where none is held, and <paramref name="account"/> what is known of the models there.</summary>
    internal static WindowBudget? Budget(Session session, Card? card, Cast on, WindowRules rules, bool asked, Given? given = null, AccountModels? account = null)
    {
        if (card?.Resolve(on.Model) is null) return null;
        var size = session.Readings.SizeFor(on, card, rules.Reserve, account);
        // Settled before the step: it can close the run and still finish what that run's count began. A run opened since then has read nothing yet.
        var anew = !session.Resident || session.Limits.Moving is not null || size.Cast != session.Readings.Cast;
        // What a session took along from another one is all behind it before its own first work, so none of those turns has to stay whole.
        if (session is { Origin: not null, LastWork: null }) rules = rules with { Retain = 0 };
        return WindowBudget.Of(size, card.Seeding, rules, asked ? session.Assemble(card.Seeding).Fill : null) is { } budget ? budget with
        {
            // A program that goes on from its own mark has it all already. One that may read no file could not look anything up.
            Anew = anew, LooksUp = !session.Resident && given?.Own[ActClass.Read] == Cell.Allow
                && RunPlan.GoesOn(session, card, size.Cast, given, session.Assemble(card.Seeding)) is null,
        } : null;
    }

    static ContextState State(Session s) => new(s.Line, s.NextInput, s.Limits.Moving is null ? s.Readings.Count : null)
    {
        Asked = s.MakesRoom, Refused = s.Overflowed ? Math.Max(1, s.Overflows) : 0,
        Held = s.Entries.Where(e => e.N == s.TakenQuestion?.Entry.N || e.Act is { } act && s.Open.ContainsKey(act)
            || e.QuestionId is { } id && s.Questions.ContainsKey(id)).Select(e => e.N).ToImmutableHashSet(),
        // A colleague works for whoever asks it, and each question says what the answers have to hold for.
        Directing = s.Colleague ? s.Entries.Where(e => e.Kind == Entry.Message).Select(e => e.N).ToImmutableHashSet() : [],
    };

    extension(WindowBudget budget)
    {
        // A wait at a limit ends first, since a summary may need the same account.
        internal RoomPlan Plan(Session session) => session.Limits.Wait is not null ? RoomPlan.None : budget.Plan(State(session));

        internal string? Excess(Session session) => budget.Excess(State(session));

        // Asked of a session at rest before the ask is on record.
        internal bool HasRoom(Session session) =>
            !budget.Plan(session.RoomAsked is null ? Session.Fold(session, new SessionFact.CompactAsked(session.Id)) : session).IsEmpty;

        /// <summary>What came of the room the person asked for, none where nobody did. The first change since the ask tells how full it was.</summary>
        internal SessionFact.CompactEnded? Ended(Session session, string? failed = null)
        {
            if (session.RoomAsked is not { } from) return null;
            var fill = session.Assemble(budget.Seeding).Fill;
            return new(session.Id, session.Compactions.ElementAtOrDefault(from)?.Why.Fill ?? fill, fill) { Window = budget.Whole, Failed = failed };
        }

        internal SessionFact.Trimmed Finish(Session session, SessionFact.RunOpened opening, SessionFact.TurnEnded end)
        {
            var failed = end.Reason != "yielded" ? end.Detail ?? end.Reason : end.Ran is null ? "no confirmed summary" : null;
            var trim = budget.Finish(State(session), opening.Summary!, opening.Window, session.Summary, failed);
            return Written(trim, session, opening.Run, end.Turn) with { Cast = opening.Cast, Ran = end.Ran };
        }
    }

    internal static ImmutableArray<SessionFact.Trimmed> Written(this RoomPlan plan, Session session) =>
        [.. plan.Trims.Select(trim => Written(trim, session, session.Run, session.Turn))];

    static SessionFact.Trimmed Written(ContextTrim trim, Session session, int? run, int turn) =>
        new(session.Id, run, turn, trim.Step, trim.Why, trim.Dropped, trim.Head, Failed: trim.Failed);
}

public static partial class Machine
{
    static Step? Compact(Session s, SessionFact[] facts, Do[] then, WindowBudget? budget)
    {
        // An open program has read it all, so nothing is saved by closing it.
        if (s.Resident) budget = budget is null ? null : budget with { LooksUp = false };
        if (budget is null || !s.MakesRoom && facts.FirstOrDefault() is SessionFact.RunOpened opened
            && opened.Next == s.NextInput?.N && opened.Window.Sum(span => span.Last - span.First + 1) == s.Delivered.Count) return null;
        var plan = budget.Plan(s);
        if (!plan.IsEmpty)
        {
            if (s.Resident) return Write(s, facts, Starting, [.. then, new Do.Close()]);
            SessionFact[] changes = [.. plan.Written(s)];
            return plan.Summary is { } summary ? Write(s, [.. facts, .. changes], Starting, [.. then, new Do.Open(summary.Why, summary.Source)])
                : Write(s, [.. facts, .. Told(s, budget, null, changes)], Starting, [.. then, new Do.Open()]);
        }
        if (budget.Excess(s) is not { } why) return null;
        var failure = Fail(s, null, why, before: facts);
        return failure with { Then = [.. then, .. failure.Then] };
    }

    // The changes, and beside the last of them what came of the room the person asked for.
    static SessionFact[] Told(Session s, WindowBudget? budget, string? failed, params SessionFact[] changes) =>
        [.. changes, .. budget?.Ended(changes.Aggregate(s, (at, fact) => Session.Fold(at, fact)), failed) is { } ended ? [ended] : Array.Empty<SessionFact>()];

    static Step? Summary(Session s, Verb? held, object input, WindowBudget? budget)
    {
        if (input is Input.NoSummary missing)
            return new([.. Told(s, budget, missing.Why,
                    new SessionFact.Trimmed(s.Id, missing.Run, s.Turn, "summary", missing.Pressure, [], Cast: missing.Cast, Failed: missing.Why))],
                [missing.Run is null ? new Do.Open() : new Do.Close()]);
        if (input is Input.FromRun { What: SessionFact.RunOpened { Summary: not null } opening })
        {
            var prompt = SummaryPlan.Request(s.NextNumber);
            return Write(s, [opening, new SessionFact.Entered(s.Id, prompt), new SessionFact.TurnStarted(s.Id, opening.Run, s.Turn + 1, prompt.N)],
                Working, [new Do.Turn(s.Turn + 1, prompt)]);
        }
        if (!s.Summarising) return null;
        if (s.Inactive) return input is Input.FromRun { What: Input.Failed f } ? InterruptEnded(s, held, s.EndTurn("interrupted", f.Why)) : null;
        var end = input switch
        {
            Input.Withdrawn => s.EndTurn("interrupted", "question withdrawn"),
            Input.FromRun { What: Report.RunEnded d } => s.EndTurn("cut", d.Reason),
            Input.FromRun { What: Input.Failed e } => s.EndTurn("providerFailed", e.Why),
            Input.FromRun { What: SessionFact.TurnEnded t } => t,
            Input.FromRun { What: Input.Overdue o } when o.Ended.Turn == s.Turn => o.Ended,
            _ => null,
        };
        if (end is null) return null;
        var withdrawn = input is Input.Withdrawn;
        end = MarkInterrupt(end, held, withdrawn);
        var change = budget!.Finish(s, s.Runs[^1], end);
        var facts = Told(s, budget, change.Failed, [.. TurnEnd(s, end), change]);
        if (s.Parent is not null)
        {
            var after = facts.Aggregate(s, (at, fact) => Session.Fold(at, fact));
            if (HandBack(after) is { } result) return HandedBack(after, held, facts, result);
        }
        return Write(s, facts, withdrawn ? WaitingOnPerson : Starting,
            [.. Answered(held is Verb.Interrupt), new Do.Close()]);
    }
}
