namespace Daoris.Kernel;

/// <summary>What senders attach to their messages (a stream, a large content) and takers to their answers, in memory only: kept beside a message its send or
/// answer wrote, given to the reader whose take of it the kernel accepts where the message waits (never an observer's), an answer's to the call it ends,
/// disposed when its message ends before that, and every one disposed when the kernel stops. One the loop steps through a batch with, and changes only once
/// the batch is in the record.</summary>
sealed class Attachments
{
    readonly Dictionary<long, (Message Message, IDisposable Item)> kept = [];
    readonly List<(IDisposable Item, Stored? Kept)> given = [];
    readonly List<(string? Reader, long Seq)> taken = [];

    /// <summary>A step of the batch: what a send or an answer carried, kept only beside a message it wrote (a resend with a key already used writes none)
    /// and the kernel accepted (a refused message may not even have an address); a take, and a call's answer, each the reader's.</summary>
    public void Stepped(IDisposable? item, Outcome outcome, long last)
    {
        if (item is not null)
            given.Add((item, outcome.Sent is { Verdict: not (Verdict.Denied or Verdict.Unread) } sent && sent.Seq > last
                ? outcome.Changes.Messages.Find(m => m.Seq == sent.Seq) : null));
        if (outcome.Took is { } took) taken.Add((took.Reader, took.Seq));
        taken.AddRange(outcome.Changes.Answers.Where(a => a.Reply is not null).Select(a => ((string?)null, a.Reply!.Seq)));
    }

    /// <summary>The batch is in the record, and its senders not yet answered: so one its message did not carry is gone by the time its sender hears.
    /// Returns what the batch's takes and answers made their readers'.</summary>
    public Dictionary<(string? Reader, long Seq), IDisposable> Committed(State state)
    {
        foreach (var (item, st) in given)
            if (st is not null) kept[st.Seq] = (st.Message, item);
            else Drop(item);
        var theirs = new Dictionary<(string? Reader, long Seq), IDisposable>();
        foreach (var (reader, seq) in taken)
            if (kept.TryGetValue(seq, out var at) && at.Message.To == reader && kept.Remove(seq)) theirs[(reader, seq)] = at.Item;
        foreach (var (seq, at) in kept.Where(p => !state.Awaits(p.Key, p.Value.Message)).ToList())
        {
            kept.Remove(seq);
            Drop(at.Item);
        }
        Forget();
        return theirs;
    }

    /// <summary>What the batch stepped, forgotten once it is applied, or when the batch was not written (its attachments are then the loop's to drop with its commands).</summary>
    public void Forget()
    {
        given.Clear();
        taken.Clear();
    }

    public void Close()
    {
        foreach (var (_, item) in kept.Values) Drop(item);
        kept.Clear();
    }

    public static void Drop(IDisposable? item)
    {
        try { item?.Dispose(); }
        catch (Exception) { }   // a sender's object failing as it closes is the sender's; the loop goes on
    }
}
