using Daoris.Access;
using System.Collections.Concurrent;
using Daoris.Kernel;

namespace Daoris.Work;

/// <summary>Where a run or a repository sits ("machine/workspace/repository"; the machine when the composition names no more), and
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

    public string? Reviewer(RepoId repo, string line, IReadOnlyList<string> paths, bool record = false)
    {
        var call = Call.Of(Land, where.Of(repo), $"line:{line}", CastRoles.Builder, paths);   // a landing is the line's builder's act
        return (record ? work.Access.Decide(call) : work.Access.Explain(call)) is var decision && decision.Effect == Effect.Allow ? null : decision.Effect == Effect.Deny ? IAnswerers.Denied : decision.Resolver;
    }

}

/// <summary>The kernel's casting ports, answered by this unit: the cast row of a role at a repository's place, read afresh on each call, and the rows a
/// repository's set-up reads and writes there.</summary>
public sealed class Casts(Work work, Places? places = null) : ICasting, ICastSetup
{
    readonly Places where = places ?? new();

    public string PlaceOf(RepoId repo) => where.Of(repo);

    public Casted? Of(string role, RepoId repo) =>
        work.HolderOf(role, where.Of(repo)) is { } holder && holder.Role == role ? new Casted(holder.Agent, holder.Account, holder.Model, holder.Effort, holder.Mode) : null;

    public CastSeat Seat(string role, RepoId repo) => work.Seat(role, where.Of(repo));

    public bool Write(RepoId repo, IReadOnlyList<(string Role, Casted? Holder)> rows) => work.Cast(where.Of(repo), rows);
}

/// <summary>The kernel's supervisor port, answered by this unit: the question goes to the supervisor the builder role reports to, asked as the line's
/// own actor (a job scoped to Lines and the line, minted once per line in this process), at the place of the repository the line's quest works in (the
/// machine for a line whose quest this home does not hold). MakersOf names the sessions that built the line, who never answer for it.</summary>
public sealed class SupervisorQuestions(Work work, Places? places = null, IClock? clock = null, Func<string, IReadOnlyList<string>>? makersOf = null) : ISupervision
{
    readonly Places where = places ?? new();
    readonly IClock time = clock ?? new SystemClock();
    readonly ConcurrentDictionary<string, Actor> lines = new();

    Actor Asker(string line) => lines.GetOrAdd(line, l => work.Actors.Mint(ActorKind.Job, null, false, new ActorScope("lines", l)));

    /// <summary>The question's id; null when nobody supervises the role. An ask about nothing in particular reads no answer: one an earlier ask got is
    /// taken unread, and this one is asked anew. One `about` something is its own question, the same one until the line takes its answer.</summary>
    public async Task<string?> AskAsync(string role, string line, string question, CancellationToken ct, string? about = null)
    {
        var place = work.RepoOf(line) is { } repo ? where.Of(new RepoId(repo)) : "machine";
        if (work.HolderOf("supervisor", place) is null) return null;
        var asker = Asker(line);
        var asked = new Question($"line:{line}", "none", "supervisor", false, $"{role}: {question}", "", "", "", "", time.Now + TimeSpan.FromDays(1), about is null ? line : $"{line}/{about}")
        { Place = place, Makers = makersOf?.Invoke(line) ?? [] };
        var id = await work.AskAsync(asked, asker, ct);
        if (about is null && work.QuestionOf(id.Value) is { Answer: not null } && await work.TakeAnswerAsync(id, asker, ct)) id = await work.AskAsync(asked, asker, ct);
        return id.Value;
    }

    /// <summary>The act a builder's `say` is: a word for its supervisor, whose card shows the words as written (its evidence) and says in the catalogue's words
    /// what a yes and a no tell the builder.</summary>
    public const string Said = "line.say";

    public async Task<string?> TellAsync(string role, string line, string words, CancellationToken ct)
    {
        var place = work.RepoOf(line) is { } repo ? where.Of(new RepoId(repo)) : "machine";
        var asked = new Question($"line:{line}", "none", "supervisor", false, $"{role}: {words}", "the builder is told you agree and goes on",
            "the builder is told you do not, and waits for your word in its line", $"line/{line}", "", work.PastVacancy(time.Now), $"{line}/say-{Guid.NewGuid().ToString("N")[..8]}")
        { Place = place, Makers = makersOf?.Invoke(line) ?? [], ActKind = Said, Evidence = words };   // its deadline a day past the vacancy: the exit comes first
        return (await work.AskAsync(asked, Asker(line), ct)).Value;
    }

    public Task<HolderAnswer> AnsweredAsync(string question, CancellationToken ct) => work.HolderAnswerAsync(question, ct);

    public async Task TakeAsync(string line, string question, CancellationToken ct) => await work.TakeAnswerAsync(new QuestionId(question), Asker(line), ct);
}
