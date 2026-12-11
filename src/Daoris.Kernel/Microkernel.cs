using System.Collections.Frozen;
using System.Threading.Channels;

namespace Daoris.Kernel;

/// <summary>The microkernel running (design 52): one loop, the record's one writer. It takes what the seats send in batches (group commit), steps the
/// core through each, writes the batch in one transaction and only then answers the senders and hands out what is owed: no record, no delivery. A batch that
/// cannot be written is undone by reading the record again, and each of its senders is told. Delivery is from the record, at least once, in order: a reader is handed
/// each message owed to it once, settles it (done, or given back with the time to hand it over again), and how it orders its own work is its own. One timer,
/// set to what falls due next and never further than a minute, ticks the core; after a batch the record refused, no sooner than the retry span its opener
/// gave, until a batch is written (a seat's send is still tried at once). What a sender attaches to a message is the <see cref="Attachments"/>', and
/// a seat's call and a reader's take are the <see cref="Waits"/>' (design 59): what is about one is settled by the loop itself, never handed to a reader.</summary>
public sealed class Microkernel : IAsyncDisposable
{
    const int Batch = 256;
    static readonly TimeSpan Nap = TimeSpan.FromMinutes(1);

    readonly IStore store;
    readonly TimeProvider clock;
    readonly Charter charter;
    readonly TimeSpan retry;
    readonly FrozenDictionary<string, long> members;
    readonly Channel<Work> inbox = Channel.CreateUnbounded<Work>(new UnboundedChannelOptions { SingleReader = true });
    readonly List<Seat> seats = [];
    readonly Dictionary<(string Reader, long Seq), Seat> lent = [];
    readonly Waits waits = new();
    readonly Attachments attachments = new();
    readonly ITimer timer;
    readonly Task loop;
    State state;
    bool refused;
    volatile Exception? fault;

    Microkernel(IStore store, TimeProvider clock, Charter charter, TimeSpan retry, State state)
    {
        this.store = store;
        this.clock = clock;
        this.charter = charter;
        this.retry = retry;
        this.state = state;
        members = charter.Members.ToFrozenDictionary(m => m.Name, m => state.Principals.Values.Single(a => a.Name == m.Name).Id, StringComparer.Ordinal);
        timer = clock.CreateTimer(_ => inbox.Writer.TryWrite(new Work.Do(new Command.Tick(), null)), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        loop = Task.Run(RunAsync);
    }

    /// <summary>Opens the kernel on its record with the opener's charter: what it held is read back, the run's start written (<see cref="Core.Open"/>), and
    /// the loop started. <paramref name="retry"/> is the opener's back-off (note 36, the record); zero or less, or more than the clock's timer holds, is
    /// refused. The store stays its opener's to dispose, after the kernel.</summary>
    public static Microkernel Open(IStore store, TimeProvider clock, Charter charter, TimeSpan retry)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(retry, TimeSpan.Zero);
        using (clock.CreateTimer(static _ => { }, null, retry, Timeout.InfiniteTimeSpan)) { }   // the timer's own limit, asked of the timer
        var state = State.From(store.Load());
        store.Commit(Core.Open(state, charter, clock.GetUtcNow()));
        return new Microkernel(store, clock, charter, retry, state);
    }

    /// <summary>The id of a charter member, for the opener to attach its seat.</summary>
    public long Member(string name) => members[name];

    /// <summary>A seat for the principal: what it sends is stamped as the principal's, and it reads the principal's boxes. Who gets which seat is the opener's to decide,
    /// beyond the seat a create hands its maker (<see cref="Sent.Seat"/>); the kernel trusts the code that holds a seat, never what a message says.</summary>
    public Seat Attach(long principal)
    {
        var seat = new Seat(this, principal);
        if (!inbox.Writer.TryWrite(new Work.Join(seat))) throw Stopped();
        return seat;
    }

    internal void Leave(Seat seat) => inbox.Writer.TryWrite(new Work.Leave(seat));

    internal Task<Stepped> Run(Command command, IDisposable? attachment = null) => Run(command, attachment, null, null);

    async Task<Stepped> Run(Command command, IDisposable? attachment, Waits.Caller? caller, Waits.Taker? taker)
    {
        var done = new TaskCompletionSource<Stepped>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!inbox.Writer.TryWrite(new Work.Do(command, done, attachment, caller, taker)))
        {
            Attachments.Drop(attachment);
            throw Stopped();
        }
        return await done.Task.ConfigureAwait(false);
    }

    internal async Task<Answer> Call(Seat seat, Message message, IDisposable? attachment, CancellationToken cancel)
    {
        var call = new Waits.Caller(seat, message.Request && message.To != Kinds.Kernel);   // a verb opens no request
        var sent = (await Run(new Command.Send(seat.Principal, message), attachment, call, null).ConfigureAwait(false)).Sent!;
        using (call.Done.Task.IsCompleted ? default : cancel.Register(() => Withdraw(seat, sent.Seq, message.Subject)))
            return await call.Done.Task.ConfigureAwait(false);
    }

    /// <summary>A caller's cancel: its principal's own `kernel.cancel`, judged like any message. It goes as a call, so nothing of it reaches the inbox, and
    /// its answer is no one's: carried out, it is told to the caller as the end of the call it names, as any cancel is.</summary>
    void Withdraw(Seat seat, long seq, string subject) =>
        inbox.Writer.TryWrite(new Work.Do(new Command.Send(seat.Principal, new Message(Kinds.Cancel, Kinds.Kernel, subject) { Body = $$"""{"seq":{{seq}}}""" }),
            null, Caller: new Waits.Caller(seat, false)));

    internal async Task<Taken?> Take(Seat seat, Delivery d)
    {
        var take = new Waits.Taker(seat, d.Reader);
        var stepped = await Run(new Command.Take(seat.Principal, d.Reader, d.Message.Seq), null, null, take).ConfigureAwait(false);
        return stepped.Sent!.Verdict == Verdict.Delivered ? new Taken(d.Message, stepped.Given, take.Ended) : null;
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
                Attachments.Drop(d.Attachment);
                d.Done?.TrySetException(Stopped());
            }
        foreach (var seat in seats) seat.Close();
        waits.Interrupt(_ => true, "the kernel stopped");
        attachments.Close();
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
            var stepped = new List<(Work.Do Do, Outcome Outcome, Answer? AtOnce, long Last)>();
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
                        waits.Interrupt(s => s == l.Seat, "its seat left");
                        break;
                }
            try
            {
                foreach (var d in batch.OfType<Work.Do>())
                {
                    if (waits.Gone(d.Command, d.Settles)) continue;
                    var last = state.LastSeq;
                    var outcome = Core.Step(state, d.Command, now);
                    changes.Add(outcome.Changes);
                    stepped.Add((d, outcome, d is { Caller: { } c, Command: Command.Send } ? Waits.AtOnce(c.Request, outcome.Sent!, last, state) : null, last));
                    attachments.Stepped(d.Command, d.Attachment, outcome, last);
                }
                if (!changes.Empty)
                {
                    store.Commit(changes);
                    refused = false;
                }
            }
            catch (Exception e)
            {
                refused = true;
                attachments.Forget();
                foreach (var d in batch.OfType<Work.Do>())
                {
                    Attachments.Drop(d.Attachment);
                    d.Done?.TrySetException(e);
                    waits.Forget(d.Command, d.Settles);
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
            var theirs = attachments.Committed(state);
            foreach (var d in batch.OfType<Work.Do>())   // a loan ends once its settling is in the record
                switch (d.Command)
                {
                    case Command.Ack a: lent.Remove((a.Reader, a.Seq)); break;
                    case Command.Nack n: lent.Remove((n.Reader, n.Seq)); break;
                }
            var given = stepped.Select(p => waits.Committed(p.Do.Command, p.Outcome, theirs, seats, p.Do.Caller, p.AtOnce, p.Do.Taker, p.Do.Settles)).ToList();
            waits.Ended(changes);   // before any sender hears: an end it asked for has ended its principal's waits
            for (var i = 0; i < stepped.Count; i++) stepped[i].Do.Done?.TrySetResult(new Stepped(Seated(stepped[i].Do, stepped[i].Outcome.Sent, stepped[i].Last), given[i]));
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

    /// <summary>A send's answer, with the seat its create hands its sender (<see cref="Core.Seated"/>), joined before anything is handed out. A call's
    /// create hands none, as its answer names nothing made.</summary>
    Sent? Seated(Work.Do d, Sent? sent, long last)
    {
        if (d is not { Caller: null, Done: not null, Command: Command.Send send } || Core.Seated(state, send, sent, last) is not { } made) return sent;
        var seat = new Seat(this, made);
        seats.Add(seat);
        return sent! with { Seat = seat };
    }

    /// <summary>Hands each seat, for each box it reads, every message owed there that is not lent out, is ready, and is not being carried out. A row about a
    /// wait is lent to the loop, which settles it.</summary>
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
                        if (waits.Settling(reader, row.Seq) || row.NextAt > now) continue;
                        if (state.Requests.TryGetValue(row.Seq, out var open) && open.Taken) continue;   // being carried out: never handed out again
                        due.Add((reader, row));
                    }
            foreach (var (reader, row) in due.OrderBy(d => d.Row.Seq))   // the record's order across every box the seat reads
            {
                if (store.Get(row.Seq) is not { } st) continue;
                if (waits.About(reader, st, state) is { } wait)
                {
                    inbox.Writer.TryWrite(new Work.Do(new Command.Ack(seat.Principal, reader, row.Seq), null, Settles: wait));
                    continue;
                }
                lent[(reader, row.Seq)] = seat;
                seat.Hand(new Delivery(reader, st, row.Attempts + 1));
            }
        }
    }

    void Arm(DateTimeOffset now)
    {
        var wait = state.NextDue(now) is { } due ? due - now : Nap;
        wait = wait < TimeSpan.Zero ? TimeSpan.Zero : wait > Nap ? Nap : wait;
        timer.Change(refused && wait < retry ? retry : wait, Timeout.InfiniteTimeSpan);
    }

    public async ValueTask DisposeAsync()
    {
        inbox.Writer.TryComplete();
        await loop.ConfigureAwait(false);
        await timer.DisposeAsync().ConfigureAwait(false);
        foreach (var seat in seats) seat.Close();
        waits.Interrupt(_ => true, "the kernel stopped");
        attachments.Close();
    }

    /// <summary>What a command came to for its seat: the send's answer, and what a take or settling made the reader's.</summary>
    internal sealed record Stepped(Sent? Sent, IDisposable? Given);

    abstract record Work
    {
        public sealed record Do(Command Command, TaskCompletionSource<Stepped>? Done, IDisposable? Attachment = null, Waits.Caller? Caller = null,
            Waits.Taker? Taker = null, Waits.Match? Settles = null) : Work;
        public sealed record Join(Seat Seat) : Work;
        public sealed record Leave(Seat Seat) : Work;
    }
}

/// <summary>A principal's place on the bus: it sends as that principal, and reads the principal's boxes. A reader settles what it is handed: done with it,
/// or given back. A call awaits its answer here, never in the inbox.</summary>
public sealed class Seat : IAsyncDisposable, IDisposable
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
        (await kernel.Run(new Command.Send(Principal, message), attachment).ConfigureAwait(false)).Sent!;

    /// <summary>Sends as the principal and awaits, once, the reply or the kernel's word on it (refused, timed out, ended, interrupted; released or refused
    /// for a held message that is no request), never <see cref="OperationCanceledException"/>: a cancel sends the principal's own `kernel.cancel`, and once that
    /// is carried out the call ends `kernel.ended`. It throws only where a send does.</summary>
    public Task<Answer> CallAsync(Message message, IDisposable? attachment = null, CancellationToken cancel = default) => kernel.Call(this, message, attachment, cancel);

    /// <summary>Settles a message; returns what its sender attached, the reader's now (none where it was taken, or this reader is not the one it was sent to).</summary>
    public async Task<IDisposable?> Done(Delivery d) => (await kernel.Run(new Command.Ack(Principal, d.Reader, d.Message.Seq)).ConfigureAwait(false)).Given;

    /// <summary>Gives a message back: it is handed over again at the time given, or at once.</summary>
    public Task GiveBack(Delivery d, DateTimeOffset? at = null) => kernel.Run(new Command.Nack(Principal, d.Reader, d.Message.Seq, at));

    /// <summary>Takes a request it was handed before acting on it, once the start is in the record; none where the kernel refuses the take.</summary>
    public Task<Taken?> Take(Delivery d) => kernel.Take(this, d);

    internal void Hand(Delivery d) => deliveries.Writer.TryWrite(d);
    internal void Close() => deliveries.Writer.TryComplete();

    /// <summary>Leaves: it reads nothing more, and its calls and takes end. As a message's attachment that no reader took, the kernel disposes it so.</summary>
    public void Dispose() => kernel.Leave(this);

    public ValueTask DisposeAsync()
    {
        Dispose();
        return ValueTask.CompletedTask;
    }
}
