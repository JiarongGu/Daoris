using Daoris.Kernel;

namespace Daoris.Delivery;

/// <summary>The judge: one pure function of a landing's facts and the requirements its repository declares. `Since` is the time of the
/// fact that began the wait, so a look that finds nothing new never moves it.</summary>
static class Judgement
{
    public static Waiting Of(LandingState landing, IReadOnlyList<Need> requirements)
    {
        if (landing.Stopped is not null) return new Waiting(Step.Stopped, "", landing.StoppedAt, null, null);
        if (landing.Landed is not null) return new Waiting(Step.Done, "", landing.LandedAt, null, null);
        if (landing.Candidate is null) return new Waiting(Step.Prove, "code", landing.LandAt, null, "submit");   // a kill between the Land and the first candidate: the commit is landed again
        if (landing.Red is not null) return new Waiting(Step.Red, "", landing.RedAt, null, null);
        if (requirements.FirstOrDefault(r => !landing.Passes(r)) is { } open) return Proving(landing, open.Name);
        return Blocked(landing, Step.Land, landing.CandidateAt, "merge");
    }

    /// <summary>Waits on a requirement: on its open ask until the deadline, else on the next ask, which a broken answer puts off.</summary>
    static Waiting Proving(LandingState landing, string open)
    {
        var on = "requirement:" + open;
        if (landing.Open is { Requirement: var asked } && asked == open) return new Waiting(Step.Prove, on, landing.OpenAt, landing.Open.Deadline, "answer");
        var since = landing.History.Count > 0 ? landing.History[^1].At : landing.CandidateAt;
        return new Waiting(Step.Prove, on, since, RetryAt(landing.History.Where(h => h.Requirement == open).ToList()), "ask");
    }

    internal static readonly TimeSpan[] Delays = [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(4), TimeSpan.FromMinutes(16)];

    /// <summary>When a broken answer is asked again: after 1, 4 and 16 minutes of the same answerer's breaking, then never (it counts as a
    /// refusal). Null where the last answer was not broken.</summary>
    public static DateTimeOffset? RetryAt(IReadOnlyList<Given> replies)
    {
        if (replies.Count == 0 || replies[^1].Outcome != Outcome.Broken) return null;
        var streak = replies.Reverse().TakeWhile(r => r.Outcome == Outcome.Broken && r.Answerer == replies[^1].Answerer).Count();
        return streak <= Delays.Length ? replies[^1].At + Delays[streak - 1] : null;
    }

    /// <summary>A step code carries out: it waits on code, unless code wrote why it could not.</summary>
    static Waiting Blocked(LandingState landing, Step step, DateTimeOffset since, string next) =>
        landing.Block is { } block && block.Step == step ? new Waiting(step, block.On, landing.BlockedAt, null, "retry") : new Waiting(step, "code", since, null, next);
}
