namespace Daoris.Runtime;

/// <summary>Join a report to the session as folded when it reaches the front of the inbox.
/// The machine settles acts and gives entries their next numbers.</summary>
static class RunReports
{
    public static Input Read(Session session, Life.FromRun sent, int retries)
    {
        var opening = sent.From.Opened;
        if (!session.Resident && opening.Summary is { } pressure && sent.What is not Report.Ready)
        {
            var closed = sent.What is Report.RunEnded died ? Closed(opening, died)
                : new SessionFact.RunClosed(session.Id, opening.Run, (sent.What as Exception)?.Message ?? "its run's first report was not Ready");
            return new Input.NoSummary(pressure, opening.Cast, closed.Reason, closed);
        }
        return new Input.FromRun(opening.Run, sent.What switch
        {
            Exception error => new Input.Failed(error.Message),
            Life.Due due => new Input.Overdue(session.EndTurn("interrupted") with { Turn = due.Turn }),
            Report.Ready ready => opening with { Mark = ready.Mark, Tree = ready.Tree, Seeded = ready.Seeded },
            Report.RunEnded end => new Input.Died(Closed(opening, end), retries, sent.From.Closing),
            Report.Text or Report.Thought or Report.ActDone => sent.What,
            Report report => Fact(session, sent.From.Card, opening.Run, report),
            _ => throw new InvalidOperationException($"{sent.What} is no input from a run"),
        });
    }

    static SessionFact Fact(Session s, Card card, int run, Report report) => report switch
    {
        Report.Ran ran => new SessionFact.TurnRan(s.Id, run, s.Turn, ran),
        Report.Partial part => new SessionFact.Streamed(s.Id, part.Part),
        Report.SayTaken taken => new SessionFact.Taken(s.Id, taken.Entry),
        Report.SayNotTaken missed => new SessionFact.Deferred(s.Id, missed.Entry),
        Report.ActProposed act => Intent(s.Id, card, act),
        Report.Usage usage => new SessionFact.Used(s.Id, run, s.Turn, usage),
        Report.Fill fill => new SessionFact.Filled(s.Id, run, fill),
        Report.ProviderCompacted => new SessionFact.Compacted(s.Id, run, s.Turn),
        Report.LimitHit limit => new SessionFact.Limited(s.Id, run, limit.Account, limit.Resets),
        Report.Malformed bad => new SessionFact.Malformed(s.Id, run, s.Turn, bad.Raw),
        Report.TurnEnded end => s.EndTurn(end.Reason, end.Detail),
        _ => throw new InvalidOperationException($"{report} is no report a run makes"),
    };

    static SessionFact.ActIntended Intent(string session, Card card, Report.ActProposed act)
    {
        var caught = card.Caught(act.Class) == Catch.Decided ? Catch.Decided : Catch.Seen;
        return new(session, act.Act, act.Class, act.Door, act.Input, caught);
    }

    static SessionFact.RunClosed Closed(SessionFact.RunOpened opening, Report.RunEnded end) =>
        new(opening.Session, opening.Run, end.Reason)
        {
            Exit = end.Exit,
            LastLines = end.LastLines,
        };
}
