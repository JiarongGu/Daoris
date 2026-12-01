using System.Collections.Concurrent;
using Daoris.Kernel;

namespace Daoris.Work;

/// <summary>Where a run or a repository sits ("machine/workspace/repository"; the machine when the composition names no more), and
/// whose sessions made a run's work (they never answer a question about it).</summary>
public sealed record Places(Func<RunId, string>? OfRun = null, Func<RepoId, string>? OfRepo = null, Func<RunId, IReadOnlyList<string>>? MakersOfRun = null)
{
    public string Of(RunId run) => OfRun?.Invoke(run) ?? "machine";
    public string Of(RepoId repo) => OfRepo?.Invoke(repo) ?? "machine";
    public IReadOnlyList<string> Makers(RunId run) => MakersOfRun?.Invoke(run) ?? [];
}

/// <summary>Delivery's port, answered by this unit: the holder of the role that answers a requirement (through the cast and up the
/// line), and whether the risk policy makes a landing the owner's. A run's questions are asked as the run's own actor, a job scoped to Delivery
/// and the run, minted once per run in this process.</summary>
public sealed class Answerers(Work work, Places? places = null, IClock? clock = null, TimeSpan? patience = null) : IAnswerers
{
    readonly Places where = places ?? new();
    readonly IClock time = clock ?? new SystemClock();
    readonly ConcurrentDictionary<string, Actor> runs = new();

    public async Task<HolderAnswer?> HolderAsync(RunId run, string requirement, string why, CancellationToken ct, string ifYes = "", string ifNo = "")
    {
        var place = where.Of(run);
        if (work.HolderOf(requirement, place) is null) return null;
        var asker = runs.GetOrAdd(run.Value, r => work.Actors.Mint(ActorKind.Job, null, false, new ActorScope("delivery", r)));
        var question = new Question($"delivery:{run.Value}", "none", requirement, false, $"{requirement}: {why}", ifYes, ifNo, "", "", time.Now + (patience ?? TimeSpan.FromDays(1)), run.Value)
        { Place = place, Makers = where.Makers(run) };
        var id = await work.AskAsync(question, asker, ct);   // the one asked before, if a cancelled wait left its answer untaken
        var answered = await work.AnsweredAsync(id, ct);
        await work.TakeAnswerAsync(id, asker, ct);
        return new HolderAnswer(answered.Outcome, answered.Words);
    }

    public bool NeedsOwner(RepoId repo, string line, IReadOnlyList<string> paths) =>
        work.Judge(new Act("line.land", where.Of(repo), $"line:{line}", paths)).Class == Class.Owner;
}

/// <summary>The kernel's casting ports, answered by this unit: the cast row of a role at a repository's place, read afresh on each call, and the rows a
/// repository's set-up reads and writes there.</summary>
public sealed class Casts(Work work, Places? places = null) : ICasting, ICastSetup
{
    readonly Places where = places ?? new();

    public string PlaceOf(RepoId repo) => where.Of(repo);

    public Casted? Of(string role, RepoId repo) =>
        work.HolderOf(role, where.Of(repo)) is { } holder && holder.Role == role ? new Casted(holder.Agent, holder.Account, holder.Model, holder.Effort, holder.Access) : null;

    public CastSeat Seat(string role, RepoId repo) => work.Seat(role, where.Of(repo));

    public bool Write(RepoId repo, IReadOnlyList<(string Role, Casted? Holder)> rows) => work.Cast(where.Of(repo), rows);
}

/// <summary>The kernel's supervisor port, answered by this unit: the question goes to the supervisor the build role reports to, asked as the line's
/// own actor (a job scoped to Lines and the line, minted once per line in this process), at the place of the repository the line's quest works in (the
/// machine for a line whose quest this home does not hold). MakersOf names the sessions that built the line, who never answer for it.</summary>
public sealed class SupervisorQuestions(Work work, Places? places = null, IClock? clock = null, Func<string, IReadOnlyList<string>>? makersOf = null) : ISupervision
{
    readonly Places where = places ?? new();
    readonly IClock time = clock ?? new SystemClock();
    readonly ConcurrentDictionary<string, Actor> lines = new();

    /// <summary>True when a supervisor was asked; false when nobody supervises the role. A line reads no answer to these: one an earlier ask got is
    /// taken unread, and this one is asked anew.</summary>
    public async Task<bool> AskAsync(string role, string line, string question, CancellationToken ct)
    {
        var place = work.RepoOf(line) is { } repo ? where.Of(new RepoId(repo)) : "machine";
        if (work.HolderOf("supervisor", place) is null) return false;
        var asker = lines.GetOrAdd(line, l => work.Actors.Mint(ActorKind.Job, null, false, new ActorScope("lines", l)));
        var asked = new Question($"line:{line}", "none", "supervisor", false, $"{role}: {question}", "", "", "", "", time.Now + TimeSpan.FromDays(1), line)
        { Place = place, Makers = makersOf?.Invoke(line) ?? [] };
        if (await work.TakeAnswerAsync(await work.AskAsync(asked, asker, ct), asker, ct)) await work.AskAsync(asked, asker, ct);
        return true;
    }
}
