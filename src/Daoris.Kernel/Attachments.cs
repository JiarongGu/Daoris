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
    readonly List<(long Seq, long? Receipt)> taken = [];
    readonly List<long> back = [];

    internal static long? ForCaller(long consumer, Answer answer) =>
        answer.Reply is { } reply && reply.Message.About == consumer ? reply.Seq : null;

    /// <summary>A step of the batch: what a send or an answer carried, kept only beside a message it wrote (a resend with a key already used writes none)
    /// and the kernel accepted; a take, and a call's answer, each the reader's; a give-back accepted.</summary>
    public void Stepped(Command command, IDisposable? item, Outcome outcome, long last)
    {
        if (item is not null)
            given.Add((item, outcome.Sent is { Verdict: not (Verdict.Denied or Verdict.Unread) } sent && sent.Seq > last ? sent.Seq : null));
        if (outcome.Took is { Receipt: not 0 } took) taken.Add((took.Seq, took.Receipt));
        foreach (var (consumer, answer) in outcome.Changes.Answers)
            if (ForCaller(consumer, answer) is { } seq) taken.Add((seq, null));
        if (command is Command.GiveBack giving && outcome.Sent is { Verdict: Verdict.Admitted }) back.Add(giving.Receipt);
    }

    /// <summary>The batch is in the record, and its senders not yet answered: so one its message did not carry is gone by the time its sender hears.
    /// Fills theirs with what the batch's takes and answers made their readers', by the seq of what they took.</summary>
    public void Committed(State state, Changes changes, Dictionary<long, IDisposable> theirs)
    {
        foreach (var (item, seq) in given)
            if (seq is { } written) kept[written] = item;
            else Drop(item);
        foreach (var receipt in back)
            if (lent.Remove(receipt, out var l)) kept[l.Seq] = l.Item;   // given back: the kernel's again, before a take of the batch hands it on
        foreach (var (seq, receipt) in taken)
            if (kept.Remove(seq, out var item))
            {
                theirs[seq] = item;
                if (receipt is { } r) lent[r] = (seq, item);
            }
        foreach (var take in changes.Untaken) lent.Remove(take.Receipt);   // acknowledged or interrupted: its taker's for good
        foreach (var (seq, item) in kept.Where(p => !state.Awaits(p.Key)).ToList())
        {
            kept.Remove(seq);
            Drop(item);
        }
        Forget();
    }

    /// <summary>What the batch stepped, forgotten once it is applied, or when the batch was not written (its attachments are then the loop's to drop with its commands).</summary>
    public void Forget()
    {
        given.Clear();
        taken.Clear();
        back.Clear();
    }

    public void Close()
    {
        foreach (var item in kept.Values) Drop(item);
        kept.Clear();
    }

    public static void Drop(IDisposable? item)
    {
        try { item?.Dispose(); }
        catch (Exception) { }   // a sender's object failing as it closes is the sender's; the loop goes on
    }
}
