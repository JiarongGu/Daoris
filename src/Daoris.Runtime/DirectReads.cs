using Daoris.Kernel;

namespace Daoris.Runtime;

/// <summary>Direct requests taken before a question entry. Reclaim all their
/// leases during preparation, then deliver one at a time as the session listens.
/// A replacement life takes over both queues from its predecessor.</summary>
sealed class DirectReads
{
    readonly Queue<WorkItem> pending = new();
    readonly LinkedList<Receipt> ready = new();

    public bool HasLeases => ready.Count != 0;
    public bool NeedsConsumer => HasLeases || pending.Count != 0;

    public void Recover(Session session, Handle handle, IEnumerable<HeldRequest> held)
    {
        // A request already in the inbox at Stop can first be taken after
        // Resume. A give-back can also move it behind a later request.
        var stop = session.StoppedAt == 0 ? 0 : handle.AdmittedAt(session.StoppedAt);
        var entered = session.TakenQuestion?.Work?.Seq;
        foreach (var request in held.OrderBy(r => r.DirectStart))
        {
            if (request.DirectStart <= stop || request.Seq == entered) continue;
            pending.Enqueue(new(request.Seq, null));
        }
    }

    // A read in flight was ahead of any others still waiting for delivery.
    public void Restore(Receipt receipt) => ready.AddFirst(receipt);

    public async Task<bool> ReclaimAsync(Life life, Do.Prepare opening, Func<WorkItem, CancellationToken, Task<Receipt?>> resume)
    {
        while (pending.TryPeek(out var work))
        {
            var (receipt, stopped) = await life.PrepareAsync(opening, ct => resume(work, ct)).ConfigureAwait(false);
            // Cancellation leaves the approval at the front in case Stop is
            // withdrawn. Even a successful read waits for the opening to commit.
            if (receipt is not null) ready.AddLast(receipt);
            if (receipt is not null || !stopped) pending.Dequeue();
            if (stopped) return false;
        }
        return true;
    }

    public Receipt? Take()
    {
        while (ready.First is { Value: var receipt })
        {
            ready.RemoveFirst();
            if (!receipt.Read.Ended.IsCancellationRequested) return receipt;
            receipt.Renewal?.Dispose();
        }
        return null;
    }

    public void Release()
    {
        pending.Clear();
        foreach (var receipt in ready) receipt.Renewal?.Dispose();
        ready.Clear();
    }
}
