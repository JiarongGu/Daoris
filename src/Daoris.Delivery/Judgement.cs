namespace Daoris.Delivery;

/// <summary>The judge: one pure function of a run's facts and the requirements its repository declares. `Since` is the time of the
/// fact that began the wait, so a look that finds nothing new never moves it.</summary>
static class Judgement
{
    public static Waiting Of(RunState run, IReadOnlyList<string> requirements)
    {
        if (run.Freed) return new Waiting(run.Stopped is null ? Step.Done : Step.Stopped, "", run.FreedAt, null, null);
        if (run.Stopped is not null) return Blocked(run, Step.Stopped, run.StoppedAt, "return");
        if (run.Landed is not null) return Blocked(run, Step.Return, run.LandedAt, "return");
        if (run.Candidate is null) return new Waiting(Step.Build, "builder", run.TakenAt, null, "submit");
        if (requirements.FirstOrDefault(r => !run.Passed.Contains(r)) is { } open)
            return new Waiting(Step.Prove, "requirement:" + open, run.CandidateAt, null, "answer");
        return Blocked(run, Step.Land, run.CandidateAt, "merge");
    }

    /// <summary>A step code carries out: it waits on code, unless code wrote why it could not.</summary>
    static Waiting Blocked(RunState run, Step step, DateTimeOffset since, string next) =>
        run.Block is { } block && block.Step == step ? new Waiting(step, block.On, run.BlockedAt, null, "retry") : new Waiting(step, "code", since, null, next);
}
