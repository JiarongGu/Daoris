using System.Collections.Frozen;
using System.Threading.Channels;

namespace Daoris.Kernel;

/// <summary>The microkernel running (design 52): one loop, the record's one writer. It takes what the seats send in batches (group commit), steps the
/// core through each, writes the batch in one transaction and only then answers the senders and hands out what is owed: no record, no delivery. A batch that
/// cannot be written is undone by reading the record again, and each of its senders is told. Delivery is from the record, at least once, in order: a reader is handed
/// each message owed to it once, settles it (done, or given back with the time to hand it over again), and how it orders its own work is its own. One timer,
/// set to what falls due next and never further than a minute, ticks the core. What a sender attaches to a message (a stream, a value the record must never
/// hold) stays in memory, goes only to the reader the message was sent to, and is that reader's once it takes or settles the message; the kernel disposes one
/// whose message ends before that, and every one it holds when it stops.</summary>
public sealed class Microkernel : IAsyncDisposable
{
    const int Batch = 256;
    static readonly TimeSpan Nap = TimeSpan.FromMinutes(1);

    readonly IStore store;
    readonly TimeProvider clock;
    readonly Charter charter;
    readonly FrozenDictionary<string, long> members;
    readonly Channel<Work> inbox = Channel.CreateUnbounded<Work>(new UnboundedChannelOptions { SingleReader = true });
    readonly List<Seat> seats = [];
    readonly Dictionary<(string Reader, long Seq), Seat> lent = [];
    readonly Dictionary<long, Attached> attached = [];
    readonly ITimer timer;
    readonly Task loop;
    State state;
    volatile Exception? fault;

    Microkernel(IStore store, TimeProvider clock, Charter charter, State state)
    {
        this.store = store;
        this.clock = clock;
        this.charter = charter;
        this.state = state;
        members = charter.Members.ToFrozenDictionary(m => m.Name, m => state.Principals.Values.Single(a => a.Name == m.Name).Id, StringComparer.Ordinal);
        timer = clock.CreateTimer(_ => inbox.Writer.TryWrite(new Work.Do(new Command.Tick(), null)), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        loop = Task.Run(RunAsync);
    }

    /// <summary>Opens the kernel on its record with the opener's charter: what it held is read back, the run's start written (the charter's members made or
    /// revived, the unnamed principals of the last run ended), and the loop started. The store stays its opener's to dispose, after the kernel.</summary>
    public static Microkernel Open(IStore store, TimeProvider clock, Charter charter)
    {
        var state = State.From(store.Load());
        var start = Core.Open(state, charter, clock.GetUtcNow());
        if (!start.Empty) store.Commit(start);
        return new Microkernel(store, clock, charter, state);
    }

    /// <summary>The id of a charter member, for the opener to attach its seat.</summary>
    public long Member(string name) => members[name];

    /// <summary>A seat for the principal: what it sends is stamped as the principal's, and it reads the principal's boxes. Who gets which seat is the opener's to decide; the
    /// kernel trusts the code that attaches, never what a message says.</summary>
    public Seat Attach(long principal)
    {
        var seat = new Seat(this, principal);
        if (!inbox.Writer.TryWrite(new Work.Join(seat))) throw Stopped();
        return seat;
    }

    internal void Leave(Seat seat) => inbox.Writer.TryWrite(new Work.Leave(seat));

    internal async Task<Sent?> Run(Command command, IDisposable? attachment = null)
    {
        var done = new TaskCompletionSource<Sent?>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!inbox.Writer.TryWrite(new Work.Do(command, done, attachment)))
        {
            Drop(attachment);
            throw Stopped();
        }
        return await done.Task.ConfigureAwait(false);
    }

    Exception Stopped() => fault is { } f ? new InvalidOperationException($"the kernel stopped: {f.Message}", f) : new ObjectDisposedException(nameof(Microkernel));

    /// <summary>The record can no longer be read back: the kernel stops, and every send waiting or still to come learns it at once.</summary>
    void Stop(Exception e)
    {
        fault = e;
        inbox.Writer.TryComplete();
        while (inbox.Reader.TryRead(out var w))
            if (w is Work.Do d)
            {
                Drop(d.Attachment);
                d.Done?.TrySetException(Stopped());
            }
        foreach (var seat in seats) seat.Close();
        DropAll();
    }

    void DropAll()
    {
        foreach (var at in attached.Values) Drop(at.Item);
        attached.Clear();
    }

    static void Drop(IDisposable? item)
    {
        try { item?.Dispose(); }
        catch (Exception) { }   // a sender's object failing as it closes is the sender's; the loop goes on
    }

    async Task RunAsync()
    {
        var batch = new List<Work>(Batch);
        Arm(clock.GetUtcNow());
        while (await inbox.Reader.WaitToReadAsync().ConfigureAwait(false))
        {
            batch.Clear();
            while (batch.Count < Batch && inbox.Reader.TryRead(out var w)) batch.Add(w);
            var now = clock.GetUtcNow();
            var changes = new Changes();
            var answers = new List<(TaskCompletionSource<Sent?> Done, Sent? Sent)>();
            var given = new List<(IDisposable Item, Message Message, long? Kept)>();
            var settled = new List<(string Reader, long Seq)>();
            foreach (var w in batch)   // seats come and go whatever becomes of the batch's commands
                switch (w)
                {
                    case Work.Join j:
                        seats.Add(j.Seat);
                        break;
                    case Work.Leave l:
                        seats.Remove(l.Seat);
                        foreach (var key in lent.Where(p => p.Value == l.Seat).Select(p => p.Key).ToList()) lent.Remove(key);
                        l.Seat.Close();
                        break;
                }
            try
            {
                foreach (var d in batch.OfType<Work.Do>())
                {
                    var last = state.LastSeq;
                    var outcome = Core.Step(state, d.Command, now);
                    changes.Add(outcome.Changes);
                    if (d.Done is { } done) answers.Add((done, outcome.Sent));
                    switch (d.Command)
                    {
                        case Command.Send s when d.Attachment is { } item:   // kept only beside a message this send wrote and the gate let through
                            given.Add((item, s.Message, outcome.Sent is { Verdict: not (Verdict.Denied or Verdict.NoAddress) } sent && sent.Seq > last ? sent.Seq : null));
                            break;
                        case Command.Begin b when outcome.Sent?.Verdict == Verdict.Delivered: settled.Add((b.Reader, b.Seq)); break;
                        case Command.Ack a when outcome.Changes.Done.Contains((a.Reader, a.Seq)): settled.Add((a.Reader, a.Seq)); break;
                    }
                }
                if (!changes.Empty) store.Commit(changes);
            }
            catch (Exception e)
            {
                foreach (var d in batch.OfType<Work.Do>())
                {
                    Drop(d.Attachment);
                    d.Done?.TrySetException(e);
                }
                try
                {
                    state = State.From(store.Load());   // the batch undone: memory is what the record holds, under the same charter
                    Core.Apply(state, charter);
                }
                catch (Exception lost)
                {
                    Stop(lost);
                    return;
                }
                Arm(now);
                continue;
            }
            foreach (var (item, m, kept) in given)   // before its sender hears, so one its message did not carry is gone by then
                if (kept is { } seq) attached[seq] = new(m.To, m.Request, item);
                else Drop(item);
            foreach (var (reader, seq) in settled) Let(reader, seq);
            foreach (var d in batch.OfType<Work.Do>())   // a loan ends once its settling is in the record
                switch (d.Command)
                {
                    case Command.Ack a: lent.Remove((a.Reader, a.Seq)); break;
                    case Command.Nack n: lent.Remove((n.Reader, n.Seq)); break;
                }
            foreach (var (seq, at) in attached.Where(p => !state.Awaits(p.Key, p.Value.To, p.Value.Request)).ToList())
            {
                attached.Remove(seq);
                Drop(at.Item);
            }
            foreach (var (done, sent) in answers) done.TrySetResult(sent);
            try
            {
                Dispatch(now);
            }
            catch (Exception lost)
            {
                Stop(lost);   // what is owed can no longer be read back
                return;
            }
            Arm(clock.GetUtcNow());
        }
    }

    /// <summary>Hands each seat, for each box it reads, every message owed there that is not lent out, is ready, and is not being carried out. A confidential
    /// body goes only to a reader its access names; any other reader gets the envelope.</summary>
    void Dispatch(DateTimeOffset now)
    {
        foreach (var seat in seats)
        {
            var due = new List<(string Reader, PendingRow Row)>();
            foreach (var reader in state.Readers(seat.Principal))
                if (state.Pending.TryGetValue(reader, out var owed))
                    foreach (var row in owed.Values)
                    {
                        // a loan to a seat that no longer reads this box (it left, or the address was bound again) is over
                        if (lent.TryGetValue((reader, row.Seq), out var holder) && seats.Contains(holder) && state.Reads(holder.Principal, reader)) continue;
                        if (row.NextAt > now) continue;
                        if (state.Requests.TryGetValue(row.Seq, out var open) && open.Taken) continue;   // being carried out: never handed out again
                        due.Add((reader, row));
                    }
            foreach (var (reader, row) in due.OrderBy(d => d.Row.Seq))   // the record's order across every box the seat reads
            {
                if (store.Get(row.Seq) is not { } st) continue;
                var whole = st.Message.Access is not { } access || access.Contains(reader) || access.Contains(Boxes.Of(seat.Principal));
                if (!whole) st = st with { Message = st.Message with { Body = "" } };
                lent[(reader, row.Seq)] = seat;
                seat.Hand(new Delivery(reader, st, row.Attempts + 1, whole && attached.TryGetValue(row.Seq, out var at) && at.To == reader ? at.Hand() : null));
            }
        }
    }

    /// <summary>The core accepted a take or a settling by the reader an attachment was sent to: it is the reader's now, or disposed if it was never handed over.</summary>
    void Let(string reader, long seq)
    {
        if (!attached.TryGetValue(seq, out var at) || at.To != reader) return;
        attached.Remove(seq);
        if (!at.Handed) Drop(at.Item);
    }

    void Arm(DateTimeOffset now)
    {
        var wait = state.NextDue(now) is { } due ? due - now : Nap;
        timer.Change(wait < TimeSpan.Zero ? TimeSpan.Zero : wait > Nap ? Nap : wait, Timeout.InfiniteTimeSpan);
    }

    public async ValueTask DisposeAsync()
    {
        inbox.Writer.TryComplete();
        await loop.ConfigureAwait(false);
        await timer.DisposeAsync().ConfigureAwait(false);
        foreach (var seat in seats) seat.Close();
        DropAll();
    }

    sealed record Attached(string To, bool Request, IDisposable Item)
    {
        public bool Handed { get; private set; }

        public IDisposable Hand()
        {
            Handed = true;
            return Item;
        }
    }

    abstract record Work
    {
        public sealed record Do(Command Command, TaskCompletionSource<Sent?>? Done, IDisposable? Attachment = null) : Work;
        public sealed record Join(Seat Seat) : Work;
        public sealed record Leave(Seat Seat) : Work;
    }
}

/// <summary>A principal's place on the bus: it sends as that principal, and reads the principal's boxes. A reader settles what it is handed: done with it, or given back.</summary>
public sealed class Seat : IAsyncDisposable
{
    readonly Microkernel kernel;
    readonly Channel<Delivery> deliveries = Channel.CreateUnbounded<Delivery>(new UnboundedChannelOptions { SingleWriter = true });

    internal Seat(Microkernel kernel, long principal)
    {
        this.kernel = kernel;
        Principal = principal;
    }

    public long Principal { get; }
    public ChannelReader<Delivery> Inbox => deliveries.Reader;

    /// <summary>Sends as the principal; an attachment travels beside the message, never in the record.</summary>
    public async Task<Sent> SendAsync(Message message, IDisposable? attachment = null) =>
        (await kernel.Run(new Command.Send(Principal, message), attachment).ConfigureAwait(false))!;
    public Task Done(Delivery d) => kernel.Run(new Command.Ack(Principal, d.Reader, d.Message.Seq));
    /// <summary>Gives a message back: it is handed over again at the time given, or at once.</summary>
    public Task GiveBack(Delivery d, DateTimeOffset? at = null) => kernel.Run(new Command.Nack(Principal, d.Reader, d.Message.Seq, at));
    /// <summary>Takes a request it was handed before acting on it: returns once the start is in the record.</summary>
    public async Task<Sent> Begin(Delivery d) => (await kernel.Run(new Command.Begin(Principal, d.Reader, d.Message.Seq)).ConfigureAwait(false))!;

    internal void Hand(Delivery d) => deliveries.Writer.TryWrite(d);
    internal void Close() => deliveries.Writer.TryComplete();

    public ValueTask DisposeAsync()
    {
        kernel.Leave(this);
        return ValueTask.CompletedTask;
    }
}
