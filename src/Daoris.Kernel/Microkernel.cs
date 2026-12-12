using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Threading.Channels;

namespace Daoris.Kernel;

/// <summary>The microkernel running (design 52): one loop, the record's one writer. It takes what the handles send in batches (group commit), steps the
/// core through each, writes the batch in one transaction and only then answers the senders and hands out what is owed: no record, no delivery. A batch that
/// cannot be written is undone by reading the record again, and each of its senders is told; what is about each consumer, kept in memory only, is kept as it
/// was before that batch and handed out again at once. Delivery is from the record, at least once, in order: a reader is handed
/// each message owed to it once, settles it (done, or given back with the time to hand it over again), and how it orders its own work is its own. One timer,
/// set to what falls due next and never further than a minute, ticks the core; after a batch the record refused, no sooner than the retry span its opener
/// gave, until a batch is written (a handle's send is still tried at once). What a sender attaches to a message is the <see cref="Attachments"/>', and
/// a handle's call and a reader's take are the <see cref="Waits"/>' (design 59): what is about one is settled by the loop itself, never handed to a reader.</summary>
public sealed class Microkernel : IAsyncDisposable
{
    const int Batch = 256;
    static readonly TimeSpan Nap = TimeSpan.FromMinutes(1);

    readonly IStore store;
    readonly TimeProvider clock;
    readonly Charter charter;
    readonly TimeSpan retry;
    readonly Channel<Work> inbox = Channel.CreateUnbounded<Work>(new UnboundedChannelOptions { SingleReader = true });
    readonly ConcurrentDictionary<long, Handle> attached = new();
    readonly List<Handle> handles = [];
    readonly Dictionary<(string? Reader, long Seq), Handle> lent = [];
    readonly Waits waits = new();
    readonly Attachments attachments = new();
    readonly ITimer timer;
    readonly Task loop;
    State state;
    bool refused;
    volatile Exception? fault;
    volatile ImmutableHashSet<long> live;   // the consumers live in the record, for an attach to read off the loop

    Microkernel(IStore store, TimeProvider clock, Charter charter, TimeSpan retry, State state)
    {
        this.store = store;
        this.clock = clock;
        this.charter = charter;
        this.retry = retry;
        this.state = state;
        Members = [.. state.Members];
        live = [.. state.Consumers.Values.Where(c => c.Ended is null).Select(c => c.Id)];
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

    /// <summary>The ids of this run's charter members, in the charter's order, for the opener to attach their handles.</summary>
    public ImmutableArray<long> Members { get; }

    /// <summary>The consumer's handle, by the id the kernel issued: what it sends is stamped as the consumer's, and it reads what is about the consumer and
    /// what is at the addresses bound to it. It names a
    /// live consumer: an id never issued, or one ended (every one of the last run among them), is refused. A consumer has one handle at a time: another,
    /// while one is attached, is refused. Who holds which is the opener's wiring to decide.</summary>
    public Handle Attach(long consumer)
    {
        if (!live.Contains(consumer)) throw new InvalidOperationException($"consumer {consumer} is not a live one of this run");
        var handle = new Handle(this, consumer);
        if (!attached.TryAdd(consumer, handle)) throw new InvalidOperationException($"consumer {consumer} has a handle attached already");
        if (inbox.Writer.TryWrite(new Work.Join(handle))) return handle;
        attached.TryRemove(new(consumer, handle));
        throw Stopped();
    }

    /// <summary>A handle disposed: detached at once, so it does nothing more and the consumer may have another, and gone from the loop in order.</summary>
    internal void Leave(Handle handle)
    {
        handle.Detach();
        if (attached.TryRemove(new(handle.Consumer, handle))) inbox.Writer.TryWrite(new Work.Leave(handle));
    }

    internal Task<Stepped> Run(Handle by, Command command, IDisposable? attachment = null) => Run(by, command, attachment, null, null);

    async Task<Stepped> Run(Handle by, Command command, IDisposable? attachment, Waits.Caller? caller, Waits.Taker? taker)
    {
        var done = new TaskCompletionSource<Stepped>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!inbox.Writer.TryWrite(new Work.Do(command, done, by, attachment, caller, taker)))
        {
            Attachments.Drop(attachment);
            throw Stopped();
        }
        return await done.Task.ConfigureAwait(false);
    }

    internal async Task<Answer> Call(Handle handle, Message message, IDisposable? attachment, CancellationToken cancel)
    {
        var call = new Waits.Caller(handle, message.Request && message.To != Kinds.Kernel);   // a verb opens no request
        var sent = (await Run(handle, new Command.Send(handle.Consumer, message), attachment, call, null).ConfigureAwait(false)).Sent!;
        using (call.Done.Task.IsCompleted ? default : cancel.Register(() => Withdraw(handle, sent.Seq, message.Subject)))
            return await call.Done.Task.ConfigureAwait(false);
    }

    /// <summary>A caller's cancel: its consumer's own `kernel.withdraw`, judged like any message. It goes as a call, so nothing of it reaches the inbox, and
    /// its answer is no one's: carried out, it is told to the caller as the end of the call it names, as any withdrawal is.</summary>
    void Withdraw(Handle handle, long seq, string subject) =>
        inbox.Writer.TryWrite(new Work.Do(new Command.Send(handle.Consumer, new Message(Kinds.Withdraw, Kinds.Kernel, subject) { Body = $$"""{"seq":{{seq}}}""" }),
            null, handle, Caller: new Waits.Caller(handle, false)));

    internal async Task<Taken?> Take(Handle handle, Delivery d)
    {
        var take = new Waits.Taker(handle);
        var stepped = await Run(handle, new Command.Take(handle.Consumer, d.Reader, d.Message.Seq), null, null, take).ConfigureAwait(false);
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
        foreach (var handle in handles) handle.Close();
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
            var stepped = new List<(Work.Do Do, Outcome Outcome, Answer? AtOnce)>();
            foreach (var w in batch)   // handles come and go whatever becomes of the batch's commands
                switch (w)
                {
                    case Work.Join j:
                        handles.Add(j.Handle);
                        break;
                    case Work.Leave l:
                        handles.Remove(l.Handle);
                        foreach (var key in lent.Where(p => p.Value == l.Handle).Select(p => p.Key).ToList()) lent.Remove(key);
                        l.Handle.Close();
                        waits.Interrupt(h => h == l.Handle, "its handle detached");
                        break;
                }
            // what a handle no longer attached asked (just as it detached) is dropped, so it never touches the consumer's next handle's take
            bool Detached(Work w) => w is Work.Do { By: { } by } && !handles.Contains(by);
            foreach (var d in batch.Where(Detached).Cast<Work.Do>())
            {
                Attachments.Drop(d.Attachment);
                d.Done?.TrySetException(new ObjectDisposedException(nameof(Handle)));
            }
            batch.RemoveAll(Detached);
            var unread = state.Unread;
            // a batch of the loop's own settlings alone writes nothing, so the record never refuses it: what a refused batch held is settled at the next
            var settling = batch.Count > 0 && batch.TrueForAll(w => w is Work.Do { Settles: not null });
            try
            {
                // the takes whose handles detached, stepped again in each other batch until one with them is written
                if (!settling) foreach (var (consumer, seq) in waits.Cut) changes.Add(Core.Step(state, new Command.Interrupt(consumer, seq), now).Changes);
                foreach (var d in batch.OfType<Work.Do>())
                {
                    if (waits.Gone(d.Command, d.Settles)) continue;
                    var last = state.LastSeq;
                    var outcome = Core.Step(state, d.Command, now);
                    changes.Add(outcome.Changes);
                    stepped.Add((d, outcome, d is { Caller: { } c, Command: Command.Send } ? Waits.AtOnce(c.Request, outcome.Sent!, last, state) : null));
                    attachments.Stepped(d.Command, d.Attachment, outcome, last);
                }
                if (!changes.Empty)
                {
                    store.Commit(changes);
                    refused = false;
                }
                if (!settling) waits.Cut.Clear();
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
                    state.Unread = unread;
                    Dispatch(now);   // and handed out again at once: a settling the batch held needs no write, so a reply it held still ends its call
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
            var given = stepped.Select(p => waits.Committed(p.Do.Command, p.Outcome, theirs, p.Do.Caller, p.AtOnce, p.Do.Taker, p.Do.Settles)).ToList();
            waits.Ended(changes);   // before any sender hears: an end it asked for has ended its consumer's waits
            foreach (var c in changes.Consumers) live = c.Ended is null ? live.Add(c.Id) : live.Remove(c.Id);   // and a consumer it opened attaches
            for (var i = 0; i < stepped.Count; i++) stepped[i].Do.Done?.TrySetResult(new Stepped(stepped[i].Outcome.Sent, given[i]));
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

    /// <summary>Hands each handle every message owed to it that is not lent out, is ready, and is not being carried out: what is about its consumer, and what
    /// is at each address bound to it. A row about a wait is lent to the loop, which settles it.</summary>
    void Dispatch(DateTimeOffset now)
    {
        foreach (var handle in handles)
        {
            var due = new List<(string? Reader, PendingRow Row)>();
            void Owed(string? reader, IEnumerable<PendingRow> rows)
            {
                foreach (var row in rows)
                {
                    // a loan to a consumer that no longer reads this address (it was bound again) is over
                    if (lent.TryGetValue((reader, row.Seq), out var holder) && (reader is null || state.Reads(holder.Consumer, reader))) continue;
                    if (waits.Settling(reader, row.Seq) || row.NextAt > now) continue;
                    if (state.Requests.TryGetValue(row.Seq, out var open) && open.TakenBy is not null) continue;   // being carried out: never handed out again
                    due.Add((reader, row));
                }
            }
            if (state.Unread.TryGetValue(handle.Consumer, out var mine)) Owed(null, mine.Values);
            foreach (var reader in state.Readers(handle.Consumer))
                if (state.Pending.TryGetValue(reader, out var owed)) Owed(reader, owed.Values);
            foreach (var (reader, row) in due.OrderBy(d => d.Row.Seq))   // the record's order across all the handle reads
            {
                if (store.Get(row.Seq) is not { } st) continue;
                if (waits.About(reader, st) is { } wait)
                {
                    inbox.Writer.TryWrite(new Work.Do(new Command.Ack(handle.Consumer, reader, row.Seq), null, Settles: wait));
                    continue;
                }
                lent[(reader, row.Seq)] = handle;
                handle.Hand(new Delivery(reader, st, row.Attempts + 1));
            }
        }
    }

    void Arm(DateTimeOffset now)
    {
        var wait = waits.Cut.Count > 0 ? TimeSpan.Zero : state.NextDue(now) is { } due ? due - now : Nap;   // a take cut after its batch: the next batch's
        wait = wait < TimeSpan.Zero ? TimeSpan.Zero : wait > Nap ? Nap : wait;
        timer.Change(refused && wait < retry ? retry : wait, Timeout.InfiniteTimeSpan);
    }

    public async ValueTask DisposeAsync()
    {
        inbox.Writer.TryComplete();
        await loop.ConfigureAwait(false);
        await timer.DisposeAsync().ConfigureAwait(false);
        foreach (var handle in handles) handle.Close();
        waits.Interrupt(_ => true, "the kernel stopped");
        attachments.Close();
    }

    /// <summary>What a command came to for its handle: the send's answer, and what a take or settling made the reader's.</summary>
    internal sealed record Stepped(Sent? Sent, IDisposable? Given);

    abstract record Work
    {
        /// <summary>A command, and the handle that asked it (none for the loop's own).</summary>
        public sealed record Do(Command Command, TaskCompletionSource<Stepped>? Done, Handle? By = null, IDisposable? Attachment = null,
            Waits.Caller? Caller = null, Waits.Taker? Taker = null, Waits.Match? Settles = null) : Work;
        public sealed record Join(Handle Handle) : Work;
        public sealed record Leave(Handle Handle) : Work;
    }
}

/// <summary>The in-process object a consumer appends and reads through (D26): holding it is being the consumer. What it sends is stamped as the consumer's,
/// and it reads what is about the consumer and what is at the addresses bound to it. A reader settles what it is handed: done with it, or given back. A call
/// awaits its answer here, never in the inbox.
/// Disposing it detaches it, and a handle detached does nothing: each of its sends, calls, takes and settlings throws <see cref="ObjectDisposedException"/>.</summary>
public sealed class Handle : IAsyncDisposable
{
    readonly Microkernel kernel;
    readonly Channel<Delivery> deliveries = Channel.CreateUnbounded<Delivery>(new UnboundedChannelOptions { SingleWriter = true });
    volatile bool detached;

    internal Handle(Microkernel kernel, long consumer)
    {
        this.kernel = kernel;
        Consumer = consumer;
    }

    public long Consumer { get; }
    public ChannelReader<Delivery> Inbox => deliveries.Reader;

    /// <summary>Sends as the consumer; an attachment travels beside the message, never in the record.</summary>
    public async Task<Sent> SendAsync(Message message, IDisposable? attachment = null) =>
        (await Attached(attachment).Run(this, new Command.Send(Consumer, message), attachment).ConfigureAwait(false)).Sent!;

    /// <summary>Sends as the consumer and awaits, once, the reply or the kernel's word on it (refused, timed out, ended, interrupted; released or refused
    /// for a held message that is no request), never <see cref="OperationCanceledException"/>: a cancel sends the consumer's own `kernel.withdraw`, and once
    /// that is carried out the call ends `kernel.ended`. It throws only where a send does.</summary>
    public Task<Answer> CallAsync(Message message, IDisposable? attachment = null, CancellationToken cancel = default) =>
        Attached(attachment).Call(this, message, attachment, cancel);

    /// <summary>Settles a message; returns what its sender attached, the reader's now (none where it was taken, or this reader is not the one it was sent to).</summary>
    public async Task<IDisposable?> Done(Delivery d) => (await Attached().Run(this, new Command.Ack(Consumer, d.Reader, d.Message.Seq)).ConfigureAwait(false)).Given;

    /// <summary>Gives a message back: it is handed over again at the time given, or at once; a request taken is untaken, its deadline holding again.</summary>
    public Task GiveBack(Delivery d, DateTimeOffset? at = null) => Attached().Run(this, new Command.Nack(Consumer, d.Reader, d.Message.Seq, at));

    /// <summary>Takes a request it was handed before acting on it, once the start is in the record; none where the kernel refuses the take.</summary>
    public Task<Taken?> Take(Delivery d) => Attached().Take(this, d);

    /// <summary>The kernel, while the handle is attached; detached, what a send would carry is disposed. One asked just as it detaches is the loop's to drop.</summary>
    Microkernel Attached(IDisposable? attachment = null)
    {
        if (!detached) return kernel;
        Attachments.Drop(attachment);
        throw new ObjectDisposedException(nameof(Handle));
    }

    internal void Detach() => detached = true;
    internal void Hand(Delivery d) => deliveries.Writer.TryWrite(d);
    internal void Close() => deliveries.Writer.TryComplete();

    public ValueTask DisposeAsync()
    {
        kernel.Leave(this);
        return ValueTask.CompletedTask;
    }
}
