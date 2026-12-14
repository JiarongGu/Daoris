namespace Daoris.Kernel;

/// <summary>What senders attach to their messages (a stream, a large content) and takers to their answers, in memory only: kept beside a message its send or
/// answer wrote, given to the reader whose take of it the kernel accepts (never a watching group's read), back in the kernel's keeping when that take is
/// given back, so the next take brings it, an answer's to the call it ends, disposed when its message ends before a take, and every one kept disposed when
/// the kernel stops. One the loop steps through a batch with, and changes only once the batch is in the record.</summary>
sealed class Attachments
{
    readonly Dictionary<long, IDisposable> kept = [];
    readonly Dictionary<long, (long Seq, IDisposable Item)> lent = [];   // by the receipt of the take it went with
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
            if (lent.Remove(receipt, out var l)) kept[l.Seq] = l.Item;   // given back: the kernel's again, before a take of the batch hands it on
        foreach (var take in changes.Taken)
        {
            if (changes.GivenBack.Contains(take.Receipt) || !kept.Remove(take.Seq, out var item)) continue;
            reads.Add(take.Receipt, item);
            lent.Add(take.Receipt, (take.Seq, item));
        }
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
