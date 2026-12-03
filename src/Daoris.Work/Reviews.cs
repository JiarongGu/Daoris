using Daoris.Access;
using System.Collections.Concurrent;
using Daoris.Kernel;

namespace Daoris.Work;

/// <summary>Delivery's port, answered by this unit: a question to the holder of the role that answers a requirement (through the cast and up the
/// line; vacant where nobody holds it, until its exit reaches the owner, its deadline a day past that; the `owner` requirement theirs at once: whether to
/// land the change, with the line's session as where to look; root's card for a check not given, theirs at once too), at the place of the run's repository (the composition's places), and who the policy makes
/// review a landing (the owner, or a role), judged at that place. Each question has one bus request, opened with it and ended with its answer (who answered, the tier), whose id the port returns; the
/// request ended first withdraws the question. A review of a run whose makers (which Delivery names) are not known is the owner's, never any holder's. A run's questions are asked as the run's own actor
/// (a job scoped to Delivery and the run, minted once per run in this process), each about one candidate and what is asked of it (its subject is `run/commit/requirement`, or `/land` for a decision).</summary>
public sealed class Reviews(Work work, ISeats seats, IClock? clock = null) : IReviews
{
    /// <summary>The act of landing a run's candidate on its line; the owner's card for it decides on the repository and the commit, as its evidence. A requirement
    /// passed up (a reader's, a declared check's) is a check of that commit: yes passes the check, no sends the change back to its builder.</summary>
    public const string Check = "change.check";

    readonly IClock time = clock ?? new SystemClock();
    readonly ConcurrentDictionary<string, Actor> runs = new();

    Actor Asker(RunId run) => runs.GetOrAdd(run.Value, r => work.Actors.Mint(ActorKind.Job, null, false, new ActorScope("delivery", r)));

    public async Task<string> AskAsync(RunId run, RepoId repo, string commit, string role, string why, CancellationToken ct, string ifYes = "", string ifNo = "", string? kind = null, IReadOnlyList<string>? paths = null, IReadOnlyList<string>? makers = null, string? requirement = null)
    {
        var (place, deadline, subject) = (seats.PlaceOf(repo), work.PastVacancy(time.Now), $"{run.Value}/{commit}/{(kind == IReviews.Land ? "land" : requirement ?? role)}");   // asked whoever holds the role: one nobody holds waits vacant, and its exit reaches the owner
        makers ??= [];   // the sessions that made the run's work: they never answer a question about it
        var unknown = role is not ("owner" or IReviews.Root) && kind is null && (makers.Count == 0 || makers.Any(m => work.Actors.Get(m) is null));   // a check of a run whose makers are not all known (none, or any one unreadable) fails toward the owner, never to anyone
        var question = role == "owner"   // the policy made landing these paths the owner's: theirs at once, never a role's vacancy first
            ? new Question($"delivery:{run.Value}", "none", null, true, $"Land {repo.Value}'s change {commit[..Math.Min(7, commit.Length)]} on its line?", "the change lands on the line",
                "the change does not land and the run stops", "the line's session, where its builder made the change", "the risk policy makes landing these paths the owner's", deadline, subject)
                { ActKind = IReviews.Land, Principal = CastRoles.Builder, Evidence = $"{repo.Value} {commit}", Paths = paths }
            : new Question($"delivery:{run.Value}", "none", role, false, role == IReviews.Root ? why : $"{role}: {why}", ifYes, ifNo, "", "", deadline, subject)
                { ActKind = kind ?? Check, Evidence = $"{repo.Value} {commit}", NoChecker = unknown || role == IReviews.Root };   // a decision code could not make (a conflict, an abandoned route) is a landing's, a requirement a check, both of this commit; root's has no holder to walk to
        question = question with { Place = place, Makers = makers, Reviewed = true };
        var asked = await work.AskAsync(question, Asker(run), ct);   // the one asked before: its request stands
        return work.QuestionOf(asked.Value)?.Review ?? throw new InvalidOperationException($"question {asked.Value} has no request");
    }

    public string? Resolver(RepoId repo, string line, IReadOnlyList<string> paths, string? once = null)
    {
        var call = Call.Of(IReviews.Land, seats.PlaceOf(repo), $"line:{line}", CastRoles.Builder, paths);   // a landing is the line's builder's act
        return (once is null ? work.Access.Explain(call) : work.Access.Decide(call, once)) is var decision && decision.Effect == Effect.Allow ? null : decision.Effect == Effect.Deny ? IReviews.Denied : decision.Resolver;
    }

}

/// <summary>The kernel's seats port, answered by this unit: the seat of a role at a repository's place, read afresh on each call, and the rows a repository's set-up reads
/// and writes there.</summary>
public sealed class Seats(Work work, Func<RepoId, string>? placeOf = null) : ISeats
{
    /// <summary>Where a repository sits ("machine/group/repository"; the machine when the composition names no more).</summary>
    public string PlaceOf(RepoId repo) => placeOf?.Invoke(repo) ?? "machine";

    public SeatTable Read() => work.Casting.Read();

    public bool Write(RepoId repo, IReadOnlyList<Seat> put, IReadOnlyList<string> removed) => work.Casting.Write(PlaceOf(repo), put, removed);
}
