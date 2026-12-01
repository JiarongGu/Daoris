using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Work.Tests;

sealed class FakeClock : IClock
{
    public DateTimeOffset Now { get; set; } = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
}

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

    public Work Work(FakeClock? clock = null) => new(new WorkOptions(Path, clock ?? new FakeClock()));

    public void Dispose()
    {
        try { Directory.Delete(Path, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

static class WorkExtensions
{
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Work, Actor> holders = new();

    /// <summary>The one agent actor a Work's tests start as the holder of its questions: its own family.</summary>
    public static Actor Holder(this Work work) => holders.GetValue(work, w => w.Actors.Mint(ActorKind.Agent, null, false, new ActorScope("reader")));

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
