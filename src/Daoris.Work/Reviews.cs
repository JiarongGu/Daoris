using Daoris.Access;
using System.Collections.Concurrent;
using Daoris.Kernel;

namespace Daoris.Work;

/// <summary>Delivery's port, answered by this unit: a question to the holder of the role that answers a requirement (through the cast and up the
/// line; vacant where nobody holds it, until its exit reaches root, its deadline a day past that; the `root` requirement theirs at once: whether to
/// land the change, with the line's session as where to look; root's card for a check not given, theirs at once too), at the place of the session's repository (the composition's places), and who the policy makes
/// review a landing (root, or a role), judged at that place. Each question has one bus request, opened with it and ended with its answer (who answered, the tier), whose id the port returns; the
/// request ended first withdraws the question. The asking session is the landing's session, so no actor of it answers. A session's landing questions are asked as the session's own actor
/// (a job scoped to Delivery and carrying the session, minted once per session in this process), each about one candidate and what is asked of it (its subject is `session/commit/requirement`, or `/land` for a decision).</summary>
public sealed class Reviews(Work work, ISeats seats, TimeProvider? clock = null) : IReviews
{
    /// <summary>The act of landing a session's candidate on its line; root's card for it decides on the repository and the commit, as its evidence. A requirement
    /// passed up (a reader's, a declared check's) is a check of that commit: yes passes the check, no sends the change back to its builder.</summary>
    public const string Check = "change.check";

    readonly TimeProvider time = clock ?? TimeProvider.System;
    readonly ConcurrentDictionary<string, Actor> askers = new();

    Actor Asker(SessionId session) => askers.GetOrAdd(session.Value, s => work.Actors.Mint(ActorKind.Job, null, new ActorScope("delivery", s)));

    public async Task<string> AskAsync(SessionId session, RepoId repo, string commit, string role, string why, CancellationToken ct, string ifYes = "", string ifNo = "", string? kind = null, IReadOnlyList<string>? paths = null, string? requirement = null)
    {
        var (place, deadline, subject) = (seats.PlaceOf(repo), work.PastVacancy(time.GetUtcNow()), $"{session.Value}/{commit}/{(kind == IReviews.Land ? "land" : requirement ?? role)}");   // asked whoever holds the role: one nobody holds waits vacant, and its exit reaches root
        var notGiven = role == IReviews.Root && requirement is not null && requirement != role && kind != IReviews.Land;   // root as the role of a check not given (named by its check), not as who the policy made decide
        var question = role == IReviews.Root && !notGiven   // the policy made landing these paths root's: theirs at once, never a role's vacancy first
            ? new Question($"delivery:{session.Value}", "none", null, true, $"Land {repo.Value}'s change {commit[..Math.Min(7, commit.Length)]} on its line?", "the change lands on the line",
                "the change does not land and the landing stops", "the line's session, where its builder made the change", "the risk policy makes landing these paths root's", deadline, subject)
                { ActKind = IReviews.Land, Principal = CastRoles.Builder, Evidence = $"{repo.Value} {commit}", Paths = paths,
                    Named = work.Access.Explain(Call.Of(IReviews.Land, place, $"delivery:{session.Value}", CastRoles.Builder, paths ?? [])).Rule?.Paths is { Count: > 0 } }
            : new Question($"delivery:{session.Value}", "none", role, false, notGiven ? why : $"{role}: {why}", ifYes, ifNo, "", "", deadline, subject)
                { ActKind = kind ?? Check, Evidence = $"{repo.Value} {commit}", NoChecker = notGiven };   // a decision code could not make (a conflict, an abandoned route) is a landing's, a requirement a check, both of this commit; root's has no holder to walk to
        question = question with { Place = place };
        return (await work.AskAsync(question, Asker(session), ct)).Request;   // the one asked before, while it waits: its request stands
    }

    public string? Resolver(RepoId repo, string line, IReadOnlyList<string> paths, string? once = null)
    {
        var call = Call.Of(IReviews.Land, seats.PlaceOf(repo), $"line:{line}", CastRoles.Builder, paths);   // a landing is the line's builder's act
        return (once is null ? work.Access.Explain(call) : work.Access.Decide(call, once, again: true)) is var decision && decision.Effect == Effect.Allow ? null : decision.Effect == Effect.Deny ? IReviews.Denied : decision.Resolver;
    }

}

/// <summary>The kernel's seats port, answered by this unit: the seat of a role at a repository's place, read afresh on each call, and the rows a repository's set-up reads
/// and writes there.</summary>
public sealed class Seats(Work work) : ISeats
{
    /// <summary>Where a repository sits ("machine/group/repository"): Work's one reading, the one the gate decides its acts at.</summary>
    public string PlaceOf(RepoId repo) => work.PlaceOf(repo);

    public SeatTable Read() => work.Casting.Read();

    public bool Write(RepoId repo, IReadOnlyList<Seat> put, IReadOnlyList<string> removed) => work.Casting.Write(PlaceOf(repo), put, removed);
}
