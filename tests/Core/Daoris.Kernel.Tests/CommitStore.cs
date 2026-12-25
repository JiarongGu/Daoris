namespace Daoris.Kernel.Tests;

/// <summary>The record for tests that hold, refuse or count commits: an in-memory one of its own, or the record given (its opener's to dispose). While
/// told, it refuses every write as a full disk would (counting them) and every load, read or replay as a vanished one.</summary>
class CommitStore(IStore? record = null) : IStore
{
    readonly IStore store = record ?? new SqliteStore(":memory:");
    int refused;
    public bool Refuse { get; set; }
    public bool RefuseLoad { get; set; }
    public bool RefuseGet { get; set; }
    public bool RefuseReplay { get; set; }
    public bool CloseOnFailure { get; init; }
    public bool BreakWake { get; set; }
    public Sent? Found { get; init; }
    public Action? FirstRefusal { get; init; }
    public int Refused => Volatile.Read(ref refused);
    public int Written { get; private set; }
    public Changes? Last { get; private set; }
    public Action<long, long>? Scanned { get; set; }
    public virtual bool IsTransient(Exception failure) => store.IsTransient(failure);
    public Action<Changes>? Writing { get; set; }
    public virtual void Commit(Changes changes)
    {
        if (Refuse)
        {
            if (Interlocked.Increment(ref refused) == 1) FirstRefusal?.Invoke();
            throw new IOException("the disk is full");
        }
        Writing?.Invoke(changes);
        try { store.Commit(changes); }
        catch when (CloseOnFailure)
        {
            store.Dispose();
            throw;
        }
        Last = changes;
        Written++;
        if (BreakWake) changes.Answers.Add(default);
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

    // A direct acknowledgement is memory-only. Redirect the notice once through a taking group.
    // Only the acknowledgement should get a transient failure, or the original sender will retry too.
    public async Task<Changes> RollBackAcknowledgementAsync(Handle sender, Handle reader, string kind,
        Action beforeDelivery, CancellationToken until)
    {
        var notice = new TaskCompletionSource<Message>(TaskCreationOptions.RunContinuationsAsynchronously);
        FailOnce(c => c.Messages.Any(m => m.Message.Kind == kind && m.Message.About == reader.Consumer &&
            notice.TrySetResult(m.Message)), new InvalidOperationException("redirect notice"));
        var message = await notice.Task.WaitAsync(until);
        const string group = "test.notices";
        await reader.DeclareAndJoinAsync(group, [kind], 1, Testing.FakeClock.Lease, until: until);
        var refused = new TaskCompletionSource<Changes>(TaskCreationOptions.RunContinuationsAsynchronously);
        FailOnce(c => c.Untaken.Any(t => t.Group == group) && refused.TrySetResult(c), new IOException("acknowledgement refused"));
        beforeDelivery();
        await sender.SendAdmittedAsync(message with { About = null }).WaitAsync(until);
        return await refused.Task.WaitAsync(until);
    }

    public Loaded Load() => RefuseLoad ? throw new IOException("the disk is gone") : store.Load();
    public Sent? Find(string key) => Found ?? store.Find(key);
    public Answer? Ending(long seq) => store.Ending(seq);
    public IRequestHistory History => store.History;
    public IReadOnlyList<(long Pos, Stored Message)> Broadcasts(string subject, string links, long through) =>
        store.Broadcasts(subject, links, through);
    public IReadOnlyList<(long Pos, long Seq, string Kind)> Broadcasts(long after, long through)
    {
        var rows = RefuseReplay ? throw new IOException("the replay failed") : store.Broadcasts(after, through);
        Scanned?.Invoke(after, through);
        return rows;
    }
    public Stored? Get(long seq) => RefuseGet ? throw new IOException("the disk is gone") : store.Get(seq);
    public void Dispose()
    {
        if (record is null) store.Dispose();
    }
}
