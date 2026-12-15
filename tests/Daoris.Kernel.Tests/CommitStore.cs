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
    public IReadOnlyList<(long Pos, long Seq, string Kind)> Broadcasts(IReadOnlyCollection<Group> watches) => store.Broadcasts(watches);
    public Stored? Get(long seq) => store.Get(seq);
    public void Dispose() => store.Dispose();
}
