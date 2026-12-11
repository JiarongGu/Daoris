namespace Daoris.Kernel;

/// <summary>What senders attach to their messages (a stream, a value the record must never hold), in memory only: kept beside a message its send wrote,
/// handed only to the reader the message was sent to where that reader gets the body, that reader's once the kernel accepts its take of the request or its
/// settling of the message, disposed when its message ends before that, and every one disposed when the kernel stops. One the loop steps through a batch
/// with, and changes only once the batch is in the record.</summary>
sealed class Attachments
{
    readonly Dictionary<long, Kept> kept = [];
    readonly List<(IDisposable Item, Message Message, long? Seq)> given = [];
    readonly List<(string Reader, long Seq)> settled = [];

    /// <summary>A step of the batch: a send's attachment, kept only beside a message the send wrote (a resend with a key already used writes none) and the
    /// gate let through (a refused message may not even have an address); a take or settling the core accepted.</summary>
    public void Stepped(Command command, IDisposable? item, Outcome outcome, long last)
    {
        switch (command)
        {
            case Command.Send s when item is not null:
                given.Add((item, s.Message, outcome.Sent is { Verdict: not (Verdict.Denied or Verdict.NoAddress) } sent && sent.Seq > last ? sent.Seq : null));
                break;
            case Command.Begin b when outcome.Sent?.Verdict == Verdict.Delivered: settled.Add((b.Reader, b.Seq)); break;
            case Command.Ack a when outcome.Changes.Done.Contains((a.Reader, a.Seq)): settled.Add((a.Reader, a.Seq)); break;
        }
    }

    /// <summary>The batch is in the record, and its senders not yet answered: so one its message did not carry is gone by the time its sender hears.</summary>
    public void Committed(State state)
    {
        foreach (var (item, m, seq) in given)
            if (seq is { } s) kept[s] = new(m.To, m.Request, item);
            else Drop(item);
        foreach (var (reader, seq) in settled) Let(reader, seq);
        foreach (var (seq, at) in kept.Where(p => !state.Awaits(p.Key, p.Value.To, p.Value.Request)).ToList())
        {
            kept.Remove(seq);
            Drop(at.Item);
        }
        Forget();
    }

    /// <summary>What the batch stepped, forgotten once it is applied, or when the batch was not written (its attachments are then the loop's to drop with its commands).</summary>
    public void Forget()
    {
        given.Clear();
        settled.Clear();
    }

    /// <summary>What goes with a delivery: the attachment of the message, to the reader it was sent to.</summary>
    public IDisposable? Hand(long seq, string reader) => kept.TryGetValue(seq, out var at) && at.To == reader ? at.Hand() : null;

    public void Close()
    {
        foreach (var at in kept.Values) Drop(at.Item);
        kept.Clear();
    }

    public static void Drop(IDisposable? item)
    {
        try { item?.Dispose(); }
        catch (Exception) { }   // a sender's object failing as it closes is the sender's; the loop goes on
    }

    /// <summary>A take or settling by the reader an attachment was sent to: it is the reader's now, or disposed if it was never handed over.</summary>
    void Let(string reader, long seq)
    {
        if (!kept.TryGetValue(seq, out var at) || at.To != reader) return;
        kept.Remove(seq);
        if (!at.Handed) Drop(at.Item);
    }

    sealed record Kept(string To, bool Request, IDisposable Item)
    {
        public bool Handed { get; private set; }

        public IDisposable Hand()
        {
            Handed = true;
            return Item;
        }
    }
}
