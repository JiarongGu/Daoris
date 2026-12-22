namespace Daoris.Runtime;

/// <summary>Join a report to the session as folded when it reaches the front of the inbox.
/// The machine settles acts and gives entries their next numbers.</summary>
static class RunReports
{
    public static Input? Read(Session s, Life.FromRun sent, DateTimeOffset now, Func<string, string, string> reportedFile)
    {
        var opening = sent.From.Opened;
        if (!s.Resident && opening.Summary is { } pressure && sent.What is not Report.Ready)
        {
            var why = (sent.What as Report.RunEnded)?.Reason ?? (sent.What as Exception)?.Message ?? "its run's first report was not Ready";
            return new Input.NoSummary(pressure, opening.Cast, why, opening.Run);
        }
        var run = opening.Run;
        // Before Ready the machine must still see an out-of-order first report.
        if (s.Resident && sent.What switch
        {
            Report.ForTurn t => !s.Turning || t.Turn != s.Turn,
            Report.ForAct a => a.Act.Run != run,
            Life.OfferDue due => s.Offers.GetValueOrDefault(due.Entry) is not { Outcome: null },
            _ => false,
        }) return null;
        return new Input.FromRun(run, sent.What switch
        {
            Exception error => new Input.Failed(error.Message),
            Life.Due due => new Input.Overdue(s.EndTurn("interrupted") with { Turn = due.Turn }),
            Life.OfferDue due => new SessionFact.Unconfirmed(s.Id, due.Entry),
            Report.Ready ready => opening with { Mark = ready.Mark, Tree = ready.Tree, Seeded = ready.Seeded },
            Report.RunEnded or Report.Text or Report.Thought or Report.ActDone => sent.What,
            Report.Ran ran => new SessionFact.TurnRan(s.Id, run, ran.Turn,
                s.ReadOnly && ran.Model is { } model ? ran with { Family = sent.From.Card.FamilyOf(model) } : ran)
                { FullTier = sent.From.Card.ReportsFullTier },
            Report.Partial part => new SessionFact.Streamed(s.Id, part.Part),
            Report.SayTaken taken => new SessionFact.Taken(s.Id, taken.Entry),
            Report.SayNotTaken missed => new SessionFact.Deferred(s.Id, missed.Entry),
            Report.ActProposed act => new SessionFact.ActIntended(s.Id, act.Act, act.Class, act.Door, act.Input,
                sent.From.Card.Caught(act.Class) == Catch.Decided ? Catch.Decided : Catch.Seen)
                { Files = act.Files?.Select(f => f with { Path = reportedFile(s.Folder, f.Path) }).ToArray() },
            Report.Progress p => new SessionFact.Reported(s.Id, run, p.Turn, p.Steps, p.Patch),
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
}
