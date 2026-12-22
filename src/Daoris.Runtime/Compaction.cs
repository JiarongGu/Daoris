using System.Collections.Immutable;
using Daoris.Configuration;
using Daoris.Runtime.Protocol;
using static Daoris.Runtime.SessionState;

namespace Daoris.Runtime;

public sealed record Pressure(long Fill, long Next, long Threshold, long? Live);

public sealed record WindowBudget(int Limit, Seeding Seeding, int Threshold, int Retain, int Head)
{
    // Settlement finishes the resident run's compaction after folding its close.
    // A fresh admission already targets the next run, even on the same cast.
    (int Run, Cast Cast)? Target { get; init; }
    internal Report.Fill? Live(Session s) => Target is { } target ? s.LiveFor(target.Run, target.Cast) : s.Live;

    internal static WindowBudget? For(Session session, Card? card, Given? given, Policy policy)
    {
        if (card is null || given is null ||
            RunPlan.Resolve(session, card, given.Cast, policy.Reserve) is not { Cast: var cast, Limit: { } limit }) return null;
        var settings = given.Compaction;
        return new(limit, card.Seeding, settings?.Threshold ?? policy.Threshold, settings?.Retain ?? policy.Retain, policy.Head)
            { Target = (session.LogicalRun, cast) };
    }

    Pressure? Measure(Session s, Window window)
    {
        var live = Live(s);
        var (fill, next) = window.Cost(s.NextInput, live);
        var threshold = (long)Limit * Threshold / 100;
        return fill > threshold - next ? new(window.Fill, next, threshold, live?.Tokens) : null;
    }

    internal (ImmutableArray<SessionFact.Trimmed> Changes, Do.Open? Summary) Plan(Session session, Window window)
    {
        if (session.Limits.Wait is not null || session.Inputs.Count <= Retain) return ([], null);
        var pressure = Measure(session, window);
        if (pressure is null) return ([], null);
        var recent = session.Inputs[^Retain];
        var uncovered = session.Delivered.ElementAtOrDefault(session.Covered.Count);
        bool Eligible(Entry e) => !e.Pinned && e.Kind != Entry.CutOff && e.N != session.TakenQuestion?.Entry.N
            && !(e.Act is { } act && session.Open.ContainsKey(act))
            && !(e.QuestionId is { } id && session.Questions.ContainsKey(id));

        var changes = ImmutableArray.CreateBuilder<SessionFact.Trimmed>();
        IEnumerable<Window.Item> Older() => window.Items.TakeWhile(i => i.Entry.N != recent && i.Entry.N != uncovered);

        void Apply(SessionFact.Trimmed change)
        {
            changes.Add(change);
            session = Session.Fold(session, change);
            window = session.Assemble(Seeding);
            pressure = Measure(session, window);
        }

        var heads = window.ShorterHeads(Older().Where(i => Eligible(i.Entry)), Head)
            .Select((n, i) => new EntrySpan(n, n, session.NextNumber + i)).ToImmutableArray();
        if (!heads.IsEmpty) Apply(new(session.Id, session.Run, session.Turn, "heads", pressure, heads, Head));
        if (pressure is not null)
        {
            var thoughts = EntrySpan.Of([.. Older().Where(i => i.Entry.Kind == Entry.Thought && Eligible(i.Entry))]);
            if (!thoughts.IsEmpty) Apply(new(session.Id, session.Run, session.Turn, "thoughts", pressure, thoughts));
        }
        if (pressure is null) return (changes.ToImmutable(), null);
        var source = new List<Window.Item>();
        bool HasWork() => source.Any(i => i.Entry.Kind != Entry.Summary);
        foreach (var item in Older())
        {
            if (Eligible(item.Entry)) source.Add(item);
            else if (HasWork()) break;
            else source.Clear();
        }
        return (changes.ToImmutable(), HasWork() ? new Do.Open(pressure, EntrySpan.Of([.. source])) : null);
    }

    internal SessionFact.Trimmed Finish(Session session, SessionFact.RunOpened opening, SessionFact.TurnEnded end)
    {
        var failed = end.Reason == "yielded" ? null : end.Detail ?? end.Reason;
        var summary = session.Summary;
        if (end.Ran is null || string.IsNullOrWhiteSpace(summary?.Text)) failed ??= "no confirmed summary";
        var change = new SessionFact.Trimmed(session.Id, opening.Run, end.Turn, "summary", opening.Summary!,
            [.. opening.Window.Select(span => span with { Replacement = summary?.N })], Cast: opening.Cast, Ran: end.Ran);
        if (failed is null && Session.Fold(session, change).Assemble(Seeding).Fill >= session.Assemble(Seeding).Fill)
            failed = "the summary did not shorten the window";
        return failed is null ? change : change with { Dropped = [], Failed = failed };
    }
}

public static partial class Machine
{
    static Step? Compact(Session s, SessionFact[] facts, Do[] then, WindowBudget? budget)
    {
        if (budget is null || facts.FirstOrDefault() is SessionFact.RunOpened opened
            && opened.Next == s.NextInput?.N && opened.Window.Sum(span => span.Last - span.First + 1) == s.Delivered.Count) return null;
        var window = s.Assemble(budget.Seeding);
        var (changes, summary) = budget.Plan(s, window);
        if (summary is not null || !changes.IsEmpty)
            return s.Resident ? Write(s, facts, Starting, [.. then, new Do.Close()])
                : Write(s, [.. facts, .. changes], Starting, [.. then, summary ?? new Do.Open()]);
        if (RunPlan.Excess(window, s.NextInput, budget.Limit, budget.Live(s)) is not { } why) return null;
        var failure = Fail(s, null, why, before: facts);
        return failure with { Then = [.. then, .. failure.Then] };
    }

    static Step? Summary(Session s, Verb? held, object input, WindowBudget? budget)
    {
        if (input is Input.NoSummary missing)
            return new([new SessionFact.Trimmed(s.Id, missing.Run, s.Turn, "summary", missing.Pressure, [], Cast: missing.Cast, Failed: missing.Why)],
                [missing.Run is null ? new Do.Open() : new Do.Close()]);
        if (input is Input.FromRun { What: SessionFact.RunOpened { Summary: not null } opening })
        {
            var prompt = RunPlan.Prompt(s.NextNumber);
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
        SessionFact[] facts = [.. TurnEnd(s, end), change];
        if (s.Parent is not null)
        {
            var after = facts.Aggregate(s, (at, fact) => Session.Fold(at, fact));
            if (HandBack(after) is { } result) return HandedBack(after, held, facts, result);
        }
        return Write(s, facts, withdrawn ? WaitingOnPerson : Starting,
            [.. Answered(held is Verb.Interrupt), new Do.Close()]);
    }
}
