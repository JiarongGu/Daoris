using Daoris.Access;
using System.Collections.Concurrent;
using Daoris.Kernel;

namespace Daoris.Work;

/// <summary>Where a run or a repository sits ("machine/group/repository"; the machine when the composition names no more), and
/// whose sessions made a run's work (they never answer a question about it).</summary>
public sealed record Places(Func<RepoId, string>? OfRepo = null, Func<RunId, IReadOnlyList<string>>? MakersOfRun = null)
{
    public string Of(RepoId repo) => OfRepo?.Invoke(repo) ?? "machine";
    public IReadOnlyList<string> Makers(RunId run) => MakersOfRun?.Invoke(run) ?? [];
}

/// <summary>Delivery's port, answered by this unit: a question to the holder of the role that answers a requirement (through the cast and up the
/// line; vacant where nobody holds it, until its exit reaches the owner, its deadline a day past that; the `owner` requirement theirs at once: whether to
/// land the change, with the line's session as where to look), at the place of the run's repository (the composition's places), its answer read from
/// the question's facts, the run's receipt, and who the policy makes review a landing (the owner, or a role), judged at that place. A check of a run whose makers (the sessions that made its work, through the composition's places) are not known is the owner's, never any holder's. A run's questions are asked as
/// the run's own actor, a job scoped to Delivery and the run, minted once per run in this process, each about one candidate (its subject is
/// `run/commit`), so an answer about one candidate is never read for the next.</summary>
public sealed class Answerers(Work work, Places? places = null, IClock? clock = null) : IAnswerers
{
    /// <summary>The act of landing a run's candidate on its line; the owner's card for it decides on the repository and the commit, as its evidence. A requirement
    /// passed up (a reader's, a gate's) is a check of that commit: yes passes the check, no sends the change back to its builder.</summary>
    public const string Land = IAnswerers.Land, Check = "change.check";

    readonly Places where = places ?? new();
    readonly IClock time = clock ?? new SystemClock();
    readonly ConcurrentDictionary<string, Actor> runs = new();

    Actor Asker(RunId run) => runs.GetOrAdd(run.Value, r => work.Actors.Mint(ActorKind.Job, null, false, new ActorScope("delivery", r)));

    public async Task<string?> AskAsync(RunId run, RepoId repo, string commit, string role, string why, CancellationToken ct, string ifYes = "", string ifNo = "", string? kind = null, IReadOnlyList<string>? paths = null)
    {
        var (place, deadline, subject) = (where.Of(repo), work.PastVacancy(time.Now), $"{run.Value}/{commit}");   // asked whoever holds the role: one nobody holds waits vacant, and its exit reaches the owner
        var makers = where.Makers(run);
        var unknown = role != "owner" && kind is null && (makers.Count == 0 || makers.Any(m => work.Actors.Get(m) is null));   // a check of a run whose makers are not all known (none, or any one unreadable) fails toward the owner, never to anyone
        var question = role == "owner"   // the policy made landing these paths the owner's: theirs at once, never a role's vacancy first
            ? new Question($"delivery:{run.Value}", "none", null, true, $"Land {repo.Value}'s change {commit[..Math.Min(7, commit.Length)]} on its line?", "the change lands on the line",
                "the change does not land and the run stops", "the line's session, where its builder made the change", "the risk policy makes landing these paths the owner's", deadline, subject)
                { ActKind = Land, Principal = CastRoles.Builder, Evidence = $"{repo.Value} {commit}", Paths = paths }
            : new Question($"delivery:{run.Value}", "none", role, false, $"{role}: {why}", ifYes, ifNo, "", "", deadline, subject)
                { ActKind = kind ?? Check, Evidence = $"{repo.Value} {commit}", NoChecker = unknown };   // a decision code could not make (a conflict, an abandoned route) is a landing's, a requirement a check, both of this commit
        question = question with { Place = place, Makers = makers };
        return (await work.AskAsync(question, Asker(run), ct)).Value;   // the one asked before while its answer is untaken
    }

    public Task<HolderAnswer> AnsweredAsync(string question, CancellationToken ct) => work.HolderAnswerAsync(question, ct);

    public async Task TakeAsync(RunId run, string question, CancellationToken ct) => await work.TakeAnswerAsync(new QuestionId(question), Asker(run), ct);

    public string? Reviewer(RepoId repo, string line, IReadOnlyList<string> paths, string? once = null)
    {
        var call = Call.Of(Land, where.Of(repo), $"line:{line}", CastRoles.Builder, paths);   // a landing is the line's builder's act
        return (once is null ? work.Access.Explain(call) : work.Access.Decide(call, once)) is var decision && decision.Effect == Effect.Allow ? null : decision.Effect == Effect.Deny ? IAnswerers.Denied : decision.Resolver;
    }

}

/// <summary>The kernel's seats port, answered by this unit: the seat of a role at a repository's place, read afresh on each call, and the rows a repository's set-up reads
/// and writes there.</summary>
public sealed class Seats(Work work, Places? places = null) : ISeats
{
    readonly Places where = places ?? new();

    public string PlaceOf(RepoId repo) => where.Of(repo);

    public SeatTable Read()
    {
        var table = work.Casting.Read();
        return new(table.Rows, work.Casting.Fresh, table.Readable);
    }

    public bool Write(RepoId repo, IReadOnlyList<Seat> put, IReadOnlyList<string> removed) => work.Casting.Write(where.Of(repo), put, removed);
}
