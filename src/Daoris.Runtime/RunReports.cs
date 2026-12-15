namespace Daoris.Runtime;

/// <summary>Join a report to the session as folded when it reaches the front of the inbox.
/// The machine settles acts and gives entries their next numbers.</summary>
static class RunReports
{
    public static Input? Read(Session s, Life.FromRun sent, int retries, DateTimeOffset now)
    {
        var opening = sent.From.Opened;
        if (!s.Resident && opening.Summary is { } pressure && sent.What is not Report.Ready)
        {
            // A cancelled opening can return neither a run nor a death report.
            var end = sent.What is Life.SummaryDue ? sent.From.End : sent.What as Report.RunEnded;
            if (sent.What is Life.SummaryDue due && sent.From.Cancelled && end is null)
                return new Input.NoSummary(pressure, opening.Cast, due.Message);
            var closed = end is not null ? Closed(opening, end)
                : new SessionFact.RunClosed(s.Id, opening.Run, (sent.What as Exception)?.Message ?? "its run's first report was not Ready", RunCause.Summary);
            return new Input.NoSummary(pressure, opening.Cast, closed.Reason, closed);
        }
        var run = opening.Run;
        // Before Ready the machine must still see an out-of-order first report.
        if (s.Resident && sent.What switch
        {
            Report.ForTurn t => !s.Turning || t.Turn != s.Turn,
            Report.ForAct a => a.Act.Run != run,
            _ => false,
        }) return null;
        return new Input.FromRun(run, sent.What switch
        {
            Exception error => new Input.Failed(error.Message),
            Life.Due due => new Input.Overdue(s.EndTurn("interrupted") with { Turn = due.Turn }),
            Report.Ready ready => opening with { Mark = ready.Mark, Tree = ready.Tree, Seeded = ready.Seeded },
            Report.RunEnded end => new Input.Died(Closed(opening, end), retries, sent.From.Closing),
            Report.Text or Report.Thought or Report.ActDone => sent.What,
            Report.Ran ran => new SessionFact.TurnRan(s.Id, run, ran.Turn, ran),
            Report.Partial part => new SessionFact.Streamed(s.Id, part.Part),
            Report.SayTaken taken => new SessionFact.Taken(s.Id, taken.Entry),
            Report.SayNotTaken missed => new SessionFact.Deferred(s.Id, missed.Entry),
            Report.ActProposed act => new SessionFact.ActIntended(s.Id, act.Act, act.Class, act.Door, act.Input,
                sent.From.Card.Caught(act.Class) == Catch.Decided ? Catch.Decided : Catch.Seen),
            Report.Usage usage => new SessionFact.Used(s.Id, run, usage.Turn, usage),
            Report.Quota quota => new SessionFact.AccountUsed(s.Id, run, opening.Cast.Account, quota),
            Report.Fill fill => new SessionFact.Filled(s.Id, run, fill),
            Report.ProviderCompacted => new SessionFact.Compacted(s.Id, run, s.Turn),
            Report.LimitHit limit => new SessionFact.Limited(s.Id, run, limit.Account ?? opening.Cast.Account, limit.Resets),
            Report.Malformed bad => new SessionFact.Malformed(s.Id, run, s.Turn, bad.Raw),
            Report.TurnEnded end => s.EndTurn(end.Reason, end.Detail) with { LimitedAt = end.Reason == "limited" ? now : null },
            _ => throw new InvalidOperationException($"{sent.What} is no input from a run"),
        });
    }

    static SessionFact.RunClosed Closed(SessionFact.RunOpened opening, Report.RunEnded end) =>
        new(opening.Session, opening.Run, end.Reason, RunCause.Death)
        {
            Exit = end.Exit,
            LastLines = end.LastLines,
        };
}
