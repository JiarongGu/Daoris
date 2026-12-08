using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Work.Tests;

/// <summary>A folder under the worktree's ignored `_fixtures/`, never OS temp.</summary>
sealed class Scratch : IDisposable
{
    public string Path { get; }

    public Scratch()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(System.IO.Path.Combine(root, "Daoris.Rebuild.slnx"))) root = System.IO.Path.GetDirectoryName(root)!;
        Path = System.IO.Path.Combine(root, "_fixtures", "work-tests", Guid.NewGuid().ToString("N")[..10]);
        Directory.CreateDirectory(Path);
    }

    /// <summary>A work unit over this home as the host composes one: its actors, and a bus of its own under the home.</summary>
    public Work Work(FakeClock? clock = null, (IReadOnlyList<string> Roles, Func<IReadOnlyList<(string Agent, string Account, string? Name)>> Offers)? machine = null, Action<SessionId, RepoId>? start = null, Scheduler? scheduler = null)
    {
        clock ??= new FakeClock();
        var actors = new Actors(System.IO.Path.Combine(Path, "actors"), clock);
        var bus = new Bus(System.IO.Path.Combine(Path, "bus"), clock, actors.Mint(ActorKind.Job, null, new ActorScope("bus")));
        return new(new WorkOptions(Path, bus, clock, actors) { Machine = machine, Start = start, PlaceOf = repo => $"machine/{repo.Value}", Area = new NoCopy(), Scheduler = scheduler ?? new Scheduler(new TestMachine(), clock) });
    }

    public void Dispose()
    {
        try { Directory.Delete(Path, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

/// <summary>The work area of these tests: their acts carry no copy, so no word names a place in it (the copy's own area is Sessions', tested there).</summary>
sealed class NoCopy : IWorkArea
{
    public string? Inside(string word, string? cwd, string? root, bool rootCounts) => null;
}

static class WorkExtensions
{
    /// <summary>Root's words at a repository, opened as a session of the said, as the console's `open` does.</summary>
    public static async Task<SessionId> Opened(this Work work, SaidId said, RepoId repo, string title, string brief) =>
        (await work.PartAsync(new PartAsk(repo, title, brief) { Said = said }, work.Actors.Root, CancellationToken.None)).Session!;

    /// <summary>A part the session <paramref name="from"/> asks of a repository, as root (root's, so nobody is asked).</summary>
    public static async Task<SessionId> Part(this Work work, SessionId from, RepoId repo, string title, string brief) =>
        (await work.PartAsync(new PartAsk(repo, title, brief) { From = from }, work.Actors.Root, CancellationToken.None)).Session!;

    /// <summary>The question's answer, heard from its request within a bound.</summary>
    public static async Task<QuestionAnswer> Answer(this IWork work, Asked asked)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        return await work.HeardAsync(asked, cts.Token);
    }

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Work, Actor> holders = new(), askers = new();

    /// <summary>The one agent actor a Work's tests start as the holder of its questions: its own family.</summary>
    public static Actor Holder(this Work work) => holders.GetValue(work, w => w.Actors.Mint(ActorKind.Agent, null, new ActorScope("reader")));

    /// <summary>The one job actor a Work's tests ask its questions as, where the test is not about who asks (a job outlives a restart; an asking agent does not).</summary>
    public static Actor Asker(this Work work) => askers.GetValue(work, w => w.Actors.Mint(ActorKind.Job, null, new ActorScope("builder")));

    /// <summary>A question asked as the tests' asker.</summary>
    public static Task<Asked> AskAsync(this Work work, Question question, CancellationToken ct) => work.AskAsync(question, work.Asker(), ct);

    /// <summary>A question of a command asked as the tests' asker, as if Work's act had put it: the call its card is judged by is held, each suggested pattern a command of words (its star a word), which a rule's pattern matches as a prefix does.</summary>
    public static Task<Asked> AskRun(this Work work, Question question, CancellationToken ct)
    {
        work.Hold(question, Daoris.Kernel.Act.Running("builder", question.Place!, "line:l", [.. question.Suggestion!.Patterns.Select(c => (IReadOnlyList<string>)[.. c.Split(' ').Select(w => w == "*" ? "x" : w)])]));
        return work.AskAsync(question, ct);
    }

    /// <summary>Binds the holder actor as the holder of an open question, at the holder it now stands at.</summary>
    public static Task BindAsync(this Work work, QuestionId id, string name = "reader") =>
        work.BindHolderAsync(id, work.Holder().Id, work.Unanswered().Single(q => q.Id == id.Value).Holder!, CancellationToken.None);
}

static class Rows
{
    /// <summary>The first <paramref name="count"/> rows of a source's snapshot, by id.</summary>
    public static async Task<Dictionary<string, Row>> Of(IWork work, string kind, int count)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var rows = new Dictionary<string, Row>();
        await foreach (var change in work.Rows.Single(r => r.Kind == kind).Watch(cts.Token))
        {
            if (change is Upserted u) rows[u.Row.Id] = u.Row;
            if (rows.Count == count) break;
        }
        return rows;
    }
}
