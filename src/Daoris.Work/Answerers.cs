using Daoris.Copies;
using Daoris.Delivery;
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
/// line), and whether the risk policy makes a landing the owner's.</summary>
public sealed class Answerers(Work work, Places? places = null, IClock? clock = null, TimeSpan? patience = null) : IAnswerers
{
    readonly Places where = places ?? new();
    readonly IClock time = clock ?? new SystemClock();

    public async Task<HolderAnswer?> HolderAsync(RunId run, string requirement, string why, CancellationToken ct)
    {
        var place = where.Of(run);
        if (work.HolderOf(requirement, place) is null) return null;
        var asker = $"delivery:{run.Value}";
        var question = new Question(asker, "none", requirement, false, $"{requirement}: {why}", "", "", "", "", time.Now + (patience ?? TimeSpan.FromDays(1)), run.Value)
        { Place = place, Makers = where.Makers(run) };
        var id = await work.AskAsync(question, ct);
        await foreach (var answered in work.Answers(asker, ct))
            if (answered.Id == id) return new HolderAnswer(answered.Outcome, answered.Words);
        ct.ThrowIfCancellationRequested();
        return null;
    }

    public bool NeedsOwner(RepoId repo, string line, IReadOnlyList<string> paths) =>
        work.Judge(new Act("line.land", where.Of(repo), $"line:{line}", paths)).Class == Class.Owner;
}

/// <summary>Lines' supervisor port, answered by this unit: the question goes to the supervisor the build role reports to. Lines' own
/// interface cannot be implemented here (Lines builds on Work); the composition adapts it with one line. MakersOf names the sessions
/// that built the line, who never answer for it.</summary>
public sealed class SupervisorQuestions(Work work, Func<string, string>? placeOf = null, IClock? clock = null, Func<string, IReadOnlyList<string>>? makersOf = null)
{
    readonly IClock time = clock ?? new SystemClock();

    /// <summary>True when a supervisor was asked; false when nobody supervises the role.</summary>
    public async Task<bool> AskAsync(string role, string line, string question, CancellationToken ct)
    {
        var place = placeOf?.Invoke(line) ?? "machine";
        if (work.HolderOf("supervisor", place) is null) return false;
        await work.AskAsync(new Question($"line:{line}", "none", "supervisor", false, $"{role}: {question}", "", "", "", "", time.Now + TimeSpan.FromDays(1), line)
        { Place = place, Makers = makersOf?.Invoke(line) ?? [] }, ct);
        return true;
    }
}
