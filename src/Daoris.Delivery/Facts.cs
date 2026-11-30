using System.Text.Json.Serialization;
using Daoris.Kernel;

namespace Daoris.Delivery;

/// <summary>One fact of a run's log. Nothing else about a run is stored: its state is the fold of these (the judge reads them).</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(Taken), "taken")]
[JsonDerivedType(typeof(Submitted), "submitted")]
[JsonDerivedType(typeof(Answered), "answered")]
[JsonDerivedType(typeof(Blocked), "blocked")]
[JsonDerivedType(typeof(Landed), "landed")]
[JsonDerivedType(typeof(Returned), "returned")]
[JsonDerivedType(typeof(Stopped), "stopped")]
public abstract record RunFact;

/// <summary>The copy the run took; its path goes to the builder, never to a row.</summary>
public sealed record Taken(string Repo, string Quest, string Branch, string Line, string CopyId, string CopyPath) : RunFact;
public sealed record Submitted(Candidate Candidate) : RunFact;
public sealed record Answered(string Requirement, Outcome Outcome, string? Findings) : RunFact;
/// <summary>Why code could not act at a step; written once per reason, so its time is when the wait began.</summary>
public sealed record Blocked(Step Step, string On, string Why, IReadOnlyList<string> Paths) : RunFact;
/// <summary>The first line commit seen with the candidate on the line; written once.</summary>
public sealed record Landed(string Witness) : RunFact;
public sealed record Returned : RunFact;
public sealed record Stopped(string Reason) : RunFact;

/// <summary>A run as its facts leave it.</summary>
internal sealed record RunState(
    Taken Taken, DateTimeOffset TakenAt, Candidate? Candidate, DateTimeOffset CandidateAt, IReadOnlySet<string> Passed,
    Landed? Landed, DateTimeOffset LandedAt, bool Freed, DateTimeOffset FreedAt, Stopped? Stopped, DateTimeOffset StoppedAt,
    Blocked? Block, DateTimeOffset BlockedAt)
{
    public static RunState Of(IEnumerable<(DateTimeOffset At, RunFact Fact)> facts)
    {
        RunState? state = null;
        foreach (var (at, fact) in facts)
        {
            if (fact is Taken taken) { state = new RunState(taken, at, null, at, new HashSet<string>(), null, at, false, at, null, at, null, at); continue; }
            if (state is null) continue;
            if (fact is not Blocked) state = state with { Block = null };
            state = fact switch
            {
                Submitted s => state with { Candidate = s.Candidate, CandidateAt = at, Passed = new HashSet<string>() },
                Answered { Outcome: Outcome.Pass } a => state with { Passed = new HashSet<string>(state.Passed) { a.Requirement } },
                Blocked b => state with { Block = b, BlockedAt = at },
                Landed l => state with { Landed = l, LandedAt = at },
                Returned => state with { Freed = true, FreedAt = at },
                Stopped s => state with { Stopped = s, StoppedAt = at },
                _ => state,
            };
        }
        return state ?? throw new InvalidOperationException("a run's log starts with the copy it took");
    }
}
