namespace Daoris.Kernel;

/// <summary>Live objects move in memory at batch commit. A taker owns its attachment once work starts or the take completes.
/// Until then it borrows the object. A give-back or loss before start passes it to the next taker, so a stale borrower must never
/// dispose it. A watch gets none. An answer's object goes to the call it ends. The kernel disposes what it still keeps when
/// the message ends or the kernel stops.</summary>
sealed class Attachments
{
    readonly Dictionary<long, IDisposable> kept = [];
    readonly Dictionary<long, (Take Take, IDisposable Item)> lent = [];
    readonly List<(IDisposable Item, long? Seq)> given = [];
    readonly Dictionary<long, IDisposable> reads = [];
    readonly Dictionary<(long Consumer, long Request), IDisposable> replies = [];

    public IDisposable? ForRead(long receipt) => reads.Remove(receipt, out var item) ? item : null;

    public IDisposable? ForCaller(long consumer, long request) => replies.Remove((consumer, request), out var item) ? item : null;

    /// <summary>Keep an object only beside a message this step wrote and the kernel accepted. A resend writes none.</summary>
    public void Stepped(IDisposable item, Sent? result, long last) =>
        given.Add((item, result is { Verdict: not (Verdict.Denied or Verdict.Unread) } sent && sent.Seq > last ? sent.Seq : null));

    /// <summary>The batch is in the record, and its senders not yet answered: so one its message did not carry is gone by the time its sender hears.
    /// A message can be taken, returned and taken again in one batch. Only the final receipt brings the object.</summary>
    public void Committed(State state, Changes changes)
    {
        foreach (var (item, seq) in given)
            if (seq is { } written) kept[written] = item;
            else Drop(item);
        foreach (var receipt in changes.GivenBack)
            if (lent.Remove(receipt, out var l)) kept[l.Take.Seq] = l.Item;
        foreach (var take in changes.Taken)
        {
            // An interceptor never gets the object: it stays beside the message for the reader the message goes on to.
            if (take.Offered || changes.GivenBack.Contains(take.Receipt) || !kept.Remove(take.Seq, out var item)) continue;
            reads.Add(take.Receipt, item);
            lent.Add(take.Receipt, (take, item));
        }
        foreach (var receipt in changes.Started) lent.Remove(receipt);
        foreach (var (consumer, answer) in changes.Answers)
            if (answer.Reply is { } reply && reply.Message.About == consumer && kept.Remove(reply.Seq, out var item))
                replies.Add((consumer, answer.Seq), item);
        foreach (var take in changes.Untaken) lent.Remove(take.Receipt);   // acknowledged or interrupted: its taker's for good
        foreach (var (seq, item) in kept.Where(p => !state.Awaits(p.Key)).ToList())
        {
            kept.Remove(seq);
            Drop(item);
        }
        Forget();
    }

    /// <summary>What the batch stepped, forgotten once it is applied, or when the batch was not written (its attachments are then the loop's to drop with its commands).</summary>
    public void Forget() => given.Clear();

    public void Close()
    {
        foreach (var item in kept.Values) Drop(item);
        foreach (var (take, item) in lent.Values)
            if (!take.Started && !reads.ContainsKey(take.Receipt)) Drop(item);
        foreach (var item in reads.Values) Drop(item);
        foreach (var item in replies.Values) Drop(item);
        kept.Clear();
        reads.Clear();
        replies.Clear();
        lent.Clear();
    }

    public static void Drop(IDisposable? item)
    {
        try { item?.Dispose(); }
        catch (Exception) { }   // a sender's object failing as it closes is the sender's; the loop goes on
    }
}
