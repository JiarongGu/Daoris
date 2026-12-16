namespace Daoris.Kernel.Tests;

/// <summary>The in-memory record for service tests that hold, refuse or count commits.</summary>
abstract class CommitStore : IStore
{
    readonly SqliteStore store = new(":memory:");
    public virtual bool IsTransient(Exception failure) => store.IsTransient(failure);
    public virtual void Commit(Changes changes) => store.Commit(changes);
    public Loaded Load() => store.Load();
    public Sent? Find(string key) => store.Find(key);
    public Answer? Ending(long seq) => store.Ending(seq);
    public IRequestHistory History => store.History;
    public IReadOnlyList<(long Pos, Stored Message)> Broadcasts(string subject, string links, long through) =>
        store.Broadcasts(subject, links, through);
    public IReadOnlyList<(long Pos, long Seq, string Kind)> Broadcasts(long after, long through) => store.Broadcasts(after, through);
    public Stored? Get(long seq) => store.Get(seq);
    public void Dispose() => store.Dispose();
}
