using System.Collections.Immutable;
using Daoris.Configuration;
using static Daoris.Runtime.SessionState;

namespace Daoris.Runtime;

public sealed record Pressure(long Fill, long Next, long Threshold, long? Live);

public sealed record WindowBudget(int Limit, Seeding Seeding, int Threshold, int Retain, int Head)
{
    internal static WindowBudget? For(Card card, Given given, Policy policy)
    {
        if (RunPlan.Resolve(card, given.Cast, policy.Reserve) is not { } resolved) return null;
        var settings = given.Compaction;
        return new(resolved.Limit, card.Seeding, settings?.Threshold ?? policy.Threshold, settings?.Retain ?? policy.Retain, policy.Head);
    }

    Pressure? Measure(Session s, Window window)
    {
        var (fill, next) = window.Cost(s.NextInput, s.Live);
        var threshold = (long)Limit * Threshold / 100;
        return fill > threshold - next ? new(window.Fill, next, threshold, s.Live?.Tokens) : null;
    }

    internal (ImmutableArray<SessionFact.Trimmed> Changes, Do.Open? Summary) Plan(Session session, Window window)
    {
        if (session.Wait is not null || session.Inputs.Count <= Retain) return ([], null);
        var pressure = Measure(session, window);
        if (pressure is null) return ([], null);
        session = session.ReturnOffers();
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
            .Select((n, i) => new EntrySpan(n, n, session.Entries.Count + i + 1)).ToImmutableArray();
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
            return Write(s, [.. facts, .. Closed(s, new SessionFact.RunClosed(s.Id, s.Run, "compaction")), .. changes], Starting,
                [.. then, .. s.Resident ? [new Do.Close()] : Array.Empty<Do>(), summary ?? new Do.Open()]);
        if (RunPlan.Excess(window, s.NextInput, budget.Limit, s.Live) is not { } why) return null;
        var failure = Fail(s, null, why, before: facts);
        return failure with { Then = [.. then, .. failure.Then] };
    }

    static Step? Summary(Session s, Verb? held, object input, WindowBudget? budget)
    {
        if (input is Input.NoSummary missing)
            return new([.. missing.Closed is { } closed ? new SessionFact[] { closed with { Summary = true } } : [],
                new SessionFact.Trimmed(s.Id, missing.Closed?.Run, s.Turn, "summary", missing.Pressure, [], Cast: missing.Cast, Failed: missing.Why)],
                [new Do.Close(), new Do.Open()]);
        if (input is Input.FromRun { What: SessionFact.RunOpened { Summary: not null } opening })
        {
            var prompt = RunPlan.Prompt(s.Entries.Count + 1);
            return Write(s, [opening, new SessionFact.Entered(s.Id, prompt), new SessionFact.TurnStarted(s.Id, opening.Run, s.Turn + 1, prompt.N)],
                Working, [new Do.Turn(s.Turn + 1, prompt)]);
        }
        if (!s.Summarising) return null;
        if (s.State == Stopped) return input is Input.FromRun { What: Input.Failed f } ? InterruptEnded(s, held, s.EndTurn("interrupted", f.Why)) : null;
        var end = input switch
        {
            Input.Withdrawn => s.EndTurn("interrupted", "question withdrawn"),
            Input.FromRun { What: Input.Died d } => s.EndTurn("cut", d.Closed.Reason),
            Input.FromRun { What: Input.Failed e } => s.EndTurn("providerFailed", e.Why),
            Input.FromRun { What: SessionFact.TurnEnded t } => t,
            Input.FromRun { What: Input.Overdue o } when o.Ended.Turn == s.Turn => o.Ended,
            _ => null,
        };
        if (end is null) return null;
        var withdrawn = input is Input.Withdrawn;
        end = MarkInterrupt(end, held, withdrawn);
        var change = budget!.Finish(s, s.Runs[^1], end);
        var partial = Partial(s);
        var atEnd = partial is null ? s : Session.Fold(s, partial);
        var close = input is Input.FromRun { What: Input.Died death } ? death.Closed : new SessionFact.RunClosed(s.Id, s.Run, "summary");
        SessionFact[] facts = [.. partial is null ? [] : new SessionFact[] { partial }, end, .. Cuts(atEnd, end), change, close with { Summary = true }];
        if (s.Parent is not null || end.Reason == "limited")
        {
            var after = facts.Aggregate(s, (at, fact) => Session.Fold(at, fact));
            if (HandBack(after) is { } result) return HandedBack(after, held, facts, result);
            if (end.Reason == "limited") return AtLimit(after, facts, Answered(held is Verb.Interrupt), (Input.FromRun)input);
        }
        return Write(s, facts, withdrawn ? WaitingOnPerson : Starting,
            [.. Answered(held is Verb.Interrupt), new Do.Close(), .. withdrawn ? Withdraw(s) : [new Do.Open()]]);
    }
}
