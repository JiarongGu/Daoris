namespace Daoris.Kernel.Tests;

/// <summary>The in-memory record for service tests that hold, refuse or count commits.</summary>
class CommitStore : IStore
{
    readonly SqliteStore store = new(":memory:");
    public virtual bool IsTransient(Exception failure) => store.IsTransient(failure);
    public Action<Changes>? Writing { get; set; }
    public virtual void Commit(Changes changes)
    {
        Writing?.Invoke(changes);
        store.Commit(changes);
    }

    public void FailOnce(string kind, Exception error) => FailOnce(c => c.Messages.Any(m => m.Message.Kind == kind), error);

    public void FailOnce(Func<Changes, bool> matches, Exception error) => Writing = changes =>
    {
        if (!matches(changes)) return;
        Writing = null;
        throw error;
    };

    // A renewal writes nothing alone. Fire its timer on the kernel loop and
    // enqueue a write beside it before the loop can collect the next batch.
    public async Task<IOException> RollBackBatchAsync(Handle sender, Action enqueue, CancellationToken until)
    {
        var marker = new Message("test.batch@1", "marker");
        Task<Sent>? lost = null;
        Writing = changes =>
        {
            if (!changes.Messages.Any(m => m.Message == marker)) return;
            FailOnce(marker.Kind, new IOException("batch refused"));
            enqueue();
            lost = sender.SendAsync(marker);
        };
        await sender.SendAsync(marker).WaitAsync(until);
        return await Xunit.Assert.ThrowsAsync<IOException>(() => lost!.WaitAsync(until));
    }

    // A direct notice's acknowledgement is memory-only. Deliver the same notice
    // through a taking group so the store can refuse exactly that acknowledgement.
    public async Task<Changes> RollBackAcknowledgementAsync(Handle sender, Handle reader, string kind,
        Action beforeDelivery, CancellationToken until)
    {
        var notice = new TaskCompletionSource<Message>(TaskCreationOptions.RunContinuationsAsynchronously);
        FailOnce(c => c.Messages.Any(m => m.Message.Kind == kind && m.Message.About == reader.Consumer &&
            notice.TrySetResult(m.Message)), new IOException("redirect notice"));
        var message = await notice.Task.WaitAsync(until);
        const string group = "test.notices";
        await reader.DeclareAndJoinAsync(group, [kind], 1, Testing.FakeClock.Lease, until: until);
        var refused = new TaskCompletionSource<Changes>(TaskCreationOptions.RunContinuationsAsynchronously);
        FailOnce(c => c.Untaken.Any(t => t.Group == group) && refused.TrySetResult(c), new IOException("acknowledgement refused"));
        beforeDelivery();
        await sender.SendAdmittedAsync(message with { About = null }).WaitAsync(until);
        return await refused.Task.WaitAsync(until);
    }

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
