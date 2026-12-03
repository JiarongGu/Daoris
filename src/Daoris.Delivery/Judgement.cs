using Daoris.Kernel;

namespace Daoris.Delivery;

/// <summary>The judge: one pure function of a run's facts and the requirements its repository declares. `Since` is the time of the
/// fact that began the wait, so a look that finds nothing new never moves it.</summary>
static class Judgement
{
    public static Waiting Of(RunState run, IReadOnlyList<Need> requirements)
    {
        if (run.Freed) return new Waiting(run.Stopped is null ? Step.Done : Step.Stopped, "", run.FreedAt, null, null);
        if (run.Stopped is not null) return Blocked(run, Step.Stopped, run.StoppedAt, "return");
        if (run.Landed is not null) return Blocked(run, Step.Return, run.LandedAt, "return");
        if (run.Candidate is null) return new Waiting(Step.Build, "builder", run.TakenAt, null, "submit");
        if (run.Red is not null) return new Waiting(Step.Build, "builder", run.RedAt, null, "fix");
        if (requirements.FirstOrDefault(r => !run.Passes(r)) is { } open) return Proving(run, open.Name);
        return Blocked(run, Step.Land, run.CandidateAt, "merge");
    }

    /// <summary>Waits on a requirement: on its open ask until the deadline, else on the next ask, which a broken answer puts off.</summary>
    static Waiting Proving(RunState run, string open)
    {
        var on = "requirement:" + open;
        if (run.Open is { Requirement: var asked } && asked == open) return new Waiting(Step.Prove, on, run.OpenAt, run.Open.Deadline, "answer");
        var since = run.History.Count > 0 ? run.History[^1].At : run.CandidateAt;
        return new Waiting(Step.Prove, on, since, RetryAt(run.History.Where(h => h.Requirement == open).ToList()), "ask");
    }

    internal static readonly TimeSpan[] Delays = [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(4), TimeSpan.FromMinutes(16)];

    /// <summary>When a broken answer is asked again: after 1, 4 and 16 minutes of the same answerer's breaking, then never (it counts as a
    /// refusal). Null where the last answer was not broken.</summary>
    public static DateTimeOffset? RetryAt(IReadOnlyList<Response> replies)
    {
        if (replies.Count == 0 || replies[^1].Outcome != Outcome.Broken) return null;
        var streak = replies.Reverse().TakeWhile(r => r.Outcome == Outcome.Broken && r.Answerer == replies[^1].Answerer).Count();
        return streak <= Delays.Length ? replies[^1].At + Delays[streak - 1] : null;
    }

    /// <summary>A step code carries out: it waits on code, unless code wrote why it could not.</summary>
    static Waiting Blocked(RunState run, Step step, DateTimeOffset since, string next) =>
        run.Block is { } block && block.Step == step ? new Waiting(step, block.On, run.BlockedAt, null, "retry") : new Waiting(step, "code", since, null, next);
}
