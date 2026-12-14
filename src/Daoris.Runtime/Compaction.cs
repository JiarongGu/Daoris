using System.Collections.Immutable;
using Daoris.Configuration;

namespace Daoris.Runtime;

public sealed record Pressure(long Fill, long Next, long Threshold, long? Live);

public sealed record WindowBudget(int Limit, Seeding Seeding, int Threshold, int Retain, int Head, Cast SummaryCast)
{
    internal static WindowBudget? For(Card card, Given given, Policy policy)
    {
        if (RunPlan.Resolve(card, given.Cast, policy.Reserve) is not { } resolved) return null;
        var settings = given.Compaction;
        return new(resolved.Limit, card.Seeding, settings?.Threshold ?? policy.Threshold, settings?.Retain ?? policy.Retain,
            policy.Head, settings?.Cast ?? policy.CompactionCast ?? resolved.Cast);
    }

    Pressure? Measure(Session s, Window window)
    {
        var next = window.With(s.NextInput) - window.Fill;
        var threshold = (long)Limit * Threshold / 100;
        var live = s.Live?.Tokens;
        return Math.Max(window.Fill, live ?? 0) + next > threshold ? new(window.Fill, next, threshold, live) : null;
    }

    internal (ImmutableArray<SessionFact.Trimmed> Changes, Do.Open? Summary) Plan(Session session, Window window)
    {
        if (session.Inputs.Count <= Retain) return ([], null);
        session = session.ReturnOffers();
        var recent = session.Inputs[^Retain];
        var uncovered = session.Delivered.ElementAtOrDefault(session.Covered.Count);
        bool Eligible(Entry e) => !e.Pinned && e.Kind != Entry.CutOff && e.N != session.TakenQuestion
            && !(e.Act is { } act && session.Open.ContainsKey(act))
            && !(e.QuestionId is { } id && session.Questions.ContainsKey(id));

        var changes = ImmutableArray.CreateBuilder<SessionFact.Trimmed>();
        var pressure = Measure(session, window);
        IEnumerable<Window.Item> Older() => window.Items.TakeWhile(i => i.Entry.N != recent && i.Entry.N != uncovered);

        void Apply(SessionFact.Trimmed change)
        {
            changes.Add(change);
            session = Session.Fold(session, change);
            window = session.Assemble(Seeding);
            pressure = Measure(session, window);
        }

        if (pressure is not null)
        {
            var heads = ImmutableArray.CreateBuilder<EntrySpan>();
            foreach (var item in Older())
            {
                var e = item.Entry;
                if (e.Kind != Entry.ActResult || !Eligible(e) || e.Reference.HasValue || e.Text.Length <= Head) continue;
                var head = e.Head(Head) with { Reference = e.N };
                if (Seeding == Seeding.Native ? Window.Native(head).Size >= item.Size : Window.Text(head).Length >= Window.Text(e).Length) continue;
                heads.Add(new(e.N, e.N, session.Entries.Count + heads.Count + 1));
            }
            if (heads.Count > 0) Apply(new(session.Id, session.Run, session.Turn, "heads", pressure, heads.ToImmutable(), Head));
        }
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
