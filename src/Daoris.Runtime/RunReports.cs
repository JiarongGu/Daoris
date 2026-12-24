using Daoris.Configuration;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime;

/// <summary>Join a report to the session as folded when it reaches the front of the inbox, and an own act to the rules its run was opened with.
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
        string? Placed(string? path) => path is null ? null : reportedFile(s.Folder, sent.From.Machine.FromSite(path));
        ActAbout? About(ActAbout? about) => about is null ? null : about with { Within = Placed(about.Within) };
        // Before Ready the machine must still see an out-of-order first report.
        if (s.Resident && sent.What switch
        {
            // A driver can finish the answer before its breakdown arrives. Only refine
            // the measurement still in force, never restore one cleared by compaction.
            Report.Fill { Categories: { IsEmpty: false } } fill when !s.Turning =>
                fill.Turn != s.Turn || s.Live?.Model != fill.Model,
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
            Report.Ready ready => opening with { Mark = ready.Mark, Tree = ready.Tree, Seeded = ready.Seeded, Expects = ready.Expects,
                Brought = ready.Brought.Count == 0 ? null : [.. ready.Brought.Select(b => b with { Path = Placed(b.Path) })] },
            Report.RunEnded or Report.Text or Report.Thought or Report.ActDone => sent.What,
            Report.Ran ran => new SessionFact.TurnRan(s.Id, run, ran.Turn,
                s.ReadOnly && ran.Model is { } model ? ran with { Family = sent.From.Card.FamilyOf(model) } : ran),
            Report.Partial part => new SessionFact.Streamed(s.Id, part.Part),
            Report.SayTaken taken => new SessionFact.Taken(s.Id, taken.Entry),
            Report.SayNotTaken missed => new SessionFact.Deferred(s.Id, missed.Entry),
            Report.ActProposed act => Judged(sent.From, new SessionFact.ActIntended(s.Id, act.Act, act.Class, act.Door, act.Input,
                act.Door is not null || act.NeedsDecision ? Catch.Decided : Catch.Seen)
                {
                    About = About(act.About),
                    Files = act.Files?.Select(f => f with { Path = Placed(f.Path)!, To = Placed(f.To) }).ToArray(),
                }),
            Report.ActTurnedAway away => new Input.TurnedAway(
                new(s.Id, away.Act, away.Class, null, away.Input, Catch.TurnedAway) { About = About(away.About) }, away.Why, away.Tokens),
            Report.Progress p => new SessionFact.Reported(s.Id, run, p.Turn, p.Steps, p.Patch),
            Report.Usage usage => new SessionFact.Used(s.Id, run, usage.Turn, usage),
            Report.Quota quota => new SessionFact.AccountUsed(s.Id, run, opening.Cast.Account, quota),
            Report.Fill fill => new SessionFact.Filled(s.Id, run, fill),
            Report.ProviderCompacted => new SessionFact.Compacted(s.Id, run, s.Turn),
            Report.LimitHit limit => new SessionFact.Limited(s.Id, run, limit.Account ?? opening.Cast.Account, limit.Resets),
            Report.Malformed bad => new SessionFact.Malformed(s.Id, run, s.Turn, bad.Raw),
            Report.TurnEnded end => s.EndTurn(end.Reason, end.Detail) with { LimitedAt = end.Reason == "limited" ? now : null, Outage = end.Outage },
            _ => throw new InvalidOperationException($"{sent.What} is no input from a run"),
        });
    }

    // The gate judges a waiting act by the rules in force now. A run that only reads is held to that beside them, and an act
    // that asked no one is held to the rules the launch promised to keep.
    static object Judged(Life.Running run, SessionFact.ActIntended intent)
    {
        if (intent.Door is not null) return intent;
        var of = intent.Class.ToString().ToLowerInvariant();
        if (run.Start.ReadOnly && !run.Card.ReadOnly.Contains(intent.Class)) return new Input.Barred(intent, $"a reading does no {of} act");
        return intent.Caught == Catch.Seen && !run.Start.Allows(intent.Class)
            ? new Input.Barred(intent, $"{run.Opened.Provider} went ahead with a {of} act its role does not allow unasked") : intent;
    }
}
