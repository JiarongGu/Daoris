namespace Daoris.Kernel;

/// <summary>What senders attach to their messages (a stream, a large content), in memory only: kept beside a message its send wrote,
/// never handed with a delivery, given to the reader the message was sent to once the kernel accepts its take of the request or its settling of the message,
/// disposed when its message ends before that, and every one disposed when the kernel stops. One the loop steps through a batch with, and changes only once
/// the batch is in the record.</summary>
sealed class Attachments
{
    readonly Dictionary<long, (Message Message, IDisposable Item)> kept = [];
    readonly List<(IDisposable Item, Stored? Kept)> given = [];
    readonly List<(string? Reader, long Seq)> settled = [];

    /// <summary>A step of the batch: a send's attachment, kept only beside a message the send wrote (a resend with a key already used writes none) and the
    /// gate let through to a reader (a refused message may not even have an address); a take or settling the core accepted.</summary>
    public void Stepped(Command command, IDisposable? item, Outcome outcome, long last)
    {
        switch (command)
        {
            case Command.Send when item is not null:
                given.Add((item, outcome.Sent is { Verdict: not (Verdict.Denied or Verdict.Unread) } sent && sent.Seq > last
                    ? outcome.Changes.Messages.Find(m => m.Seq == sent.Seq) : null));
                break;
            case Command.Take t when outcome.Sent?.Verdict == Verdict.Delivered: settled.Add((t.Reader, t.Seq)); break;
            case Command.Ack a when outcome.Sent?.Verdict == Verdict.Delivered: settled.Add((a.Reader, a.Seq)); break;
        }
    }

    /// <summary>The batch is in the record, and its senders not yet answered: so one its message did not carry is gone by the time its sender hears.
    /// Returns what the batch's takes and settlings made their readers'.</summary>
    public Dictionary<(string? Reader, long Seq), IDisposable> Committed(State state)
    {
        foreach (var (item, st) in given)
            if (st is not null) kept[st.Seq] = (st.Message, item);
            else Drop(item);
        var theirs = new Dictionary<(string? Reader, long Seq), IDisposable>();
        foreach (var (reader, seq) in settled)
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
        settled.Clear();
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
