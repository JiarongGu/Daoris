using System.Collections.Frozen;
using System.Threading.Channels;

namespace Daoris.Kernel;

/// <summary>The microkernel running (design 52): one loop, the record's one writer. It takes what the seats send in batches (group commit), steps the
/// core through each, writes the batch in one transaction and only then answers the senders and hands out what is owed: no record, no delivery. A batch that
/// cannot be written is undone by reading the record again, and each of its senders is told. Delivery is from the record, at least once, in order: a reader is handed
/// each message owed to it once, settles it (done, or given back with the time to hand it over again), and how it orders its own work is its own. One timer,
/// set to what falls due next and never further than a minute, ticks the core. What a sender attaches to a message is the <see cref="Attachments"/>'.
/// A seat's call and a reader's take are waits the loop keeps (design 59): registered at their step, matched where rows are handed out, and what is about
/// one is settled by the loop itself, never handed to a reader.</summary>
public sealed class Microkernel : IAsyncDisposable
{
    const int Batch = 256;
    static readonly TimeSpan Nap = TimeSpan.FromMinutes(1);
    static readonly FrozenSet<string> Notices = new[] { Kinds.Refused, Kinds.TimedOut, Kinds.Ended, Kinds.Released }.ToFrozenSet(StringComparer.Ordinal);

    readonly IStore store;
    readonly TimeProvider clock;
    readonly Charter charter;
    readonly FrozenDictionary<string, long> members;
    readonly Channel<Work> inbox = Channel.CreateUnbounded<Work>(new UnboundedChannelOptions { SingleReader = true });
    readonly List<Seat> seats = [];
    readonly Dictionary<(string Reader, long Seq), Seat> lent = [];
    readonly HashSet<(string Reader, long Seq)> settling = [];
    readonly Dictionary<long, Caller> calls = [];
    readonly Dictionary<long, Taker> takes = [];
    readonly Attachments attachments = new();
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

    internal Task<Stepped> Run(Command command, IDisposable? attachment = null) => Run(command, attachment, null, null);

    async Task<Stepped> Run(Command command, IDisposable? attachment, Caller? caller, Taker? taker)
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
        var call = new Caller(seat, message.Request);
        var sent = (await Run(new Command.Send(seat.Principal, message), attachment, call, null).ConfigureAwait(false)).Sent!;
        using (call.Done.Task.IsCompleted ? default : cancel.Register(() => Withdraw(seat, sent.Seq, message.Subject)))
            return await call.Done.Task.ConfigureAwait(false);
    }

    /// <summary>A caller's cancel: its principal's own `kernel.cancel`, judged like any message. It goes as a call, so nothing of it reaches the inbox, and
    /// its answer is no one's: carried out, it is told to the caller as the end of the call it names, as any cancel is.</summary>
    void Withdraw(Seat seat, long seq, string subject) =>
        inbox.Writer.TryWrite(new Work.Do(new Command.Send(seat.Principal, new Message(Kinds.Cancel, Kinds.Kernel, subject) { Body = $$"""{"seq":{{seq}}}""" }),
            null, Caller: new Caller(seat, false)));

    internal async Task<Taken?> Take(Seat seat, Delivery d)
    {
        var take = new Taker(seat, d.Reader);
        var stepped = await Run(new Command.Begin(seat.Principal, d.Reader, d.Message.Seq), null, null, take).ConfigureAwait(false);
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
        Interrupt(_ => true, "the kernel stopped");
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
                        Interrupt(s => s == l.Seat, "its seat left");
                        break;
                }
            try
            {
                foreach (var d in batch.OfType<Work.Do>())
                {
                    if (d is { Settles.Take: false, Command: Command.Ack gone } && !calls.ContainsKey(d.Settles.Wait))
                    {
                        settling.Remove((gone.Reader, gone.Seq));   // its call ended first: the row stays owed, a plain message to the next seat
                        continue;
                    }
                    var last = state.LastSeq;
                    var outcome = Core.Step(state, d.Command, now);
                    changes.Add(outcome.Changes);
                    stepped.Add((d, outcome, d is { Caller: not null, Command: Command.Send s } ? AtOnce(s.Message, outcome.Sent!, last) : null));
                    attachments.Stepped(d.Command, d.Attachment, outcome, last);
                }
                if (!changes.Empty) store.Commit(changes);
            }
            catch (Exception e)
            {
                attachments.Forget();
                var resettle = false;
                foreach (var d in batch.OfType<Work.Do>())
                {
                    Attachments.Drop(d.Attachment);
                    d.Done?.TrySetException(e);
                    if (d is { Settles: not null, Command: Command.Ack a }) resettle |= settling.Remove((a.Reader, a.Seq));   // still owed: matched and settled again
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
                if (resettle) timer.Change(TimeSpan.Zero, Timeout.InfiniteTimeSpan);   // the loop's own settling, handed out again at once
                else Arm(now);
                continue;
            }
            var theirs = attachments.Committed(state);
            foreach (var d in batch.OfType<Work.Do>())   // a loan ends once its settling is in the record
                switch (d.Command)
                {
                    case Command.Ack a: lent.Remove((a.Reader, a.Seq)); break;
                    case Command.Nack n: lent.Remove((n.Reader, n.Seq)); break;
                }
            foreach (var (d, outcome, atOnce) in stepped) Committed(d, outcome, atOnce, theirs);
            var ended = changes.Principals.Where(p => p.Ended is not null).Select(p => p.Id).ToHashSet();
            if (ended.Count > 0) Interrupt(s => ended.Contains(s.Principal), "its principal ended");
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

    /// <summary>A call's send, right after its step: nothing yet where something about it is still to come (an open request, a held message, a request
    /// not yet due), else its answer at once: refused (denied, no address, or a resend of a key already used), or gone where it asks nothing.</summary>
    Answer? AtOnce(Message m, Sent sent, long last) =>
        sent.Verdict is Verdict.Denied or Verdict.NoAddress ? new Answer(sent.Seq, null, Kinds.Refused, sent.Reason, null)
        : sent.Seq <= last ? new Answer(sent.Seq, null, Kinds.Refused, "a resend of a key already used is no call", null)
        : state.Requests.ContainsKey(sent.Seq) || state.Held.ContainsKey(sent.Seq) || m.Request && state.Timers.ContainsKey(sent.Seq) ? null
        : new Answer(sent.Seq, null, null, null, null);

    /// <summary>A command whose batch is in the record: the waits it makes or ends, then its sender answered with what it was given.</summary>
    void Committed(Work.Do d, Outcome outcome, Answer? atOnce, Dictionary<(string Reader, long Seq), IDisposable> theirs)
    {
        IDisposable? given = null;
        switch (d.Command)
        {
            case Command.Send { Message.ReplyTo: { } to } send when outcome.Changes.Closed.Contains(to) && takes.Remove(to, out var answered):
                if (answered.Seat.Principal != send.From) answered.Fire();   // only its reader's own answer ends a take without firing it
                break;
            case Command.Begin b when outcome.Sent?.Verdict == Verdict.Delivered && d.Taker is { } take:
                theirs.Remove((b.Reader, b.Seq), out given);
                takes[b.Seq] = take;
                if (!seats.Contains(take.Seat)) Interrupt(s => s == take.Seat, "its seat left");
                break;
            case Command.Ack a:
                var done = outcome.Changes.Done.Contains((a.Reader, a.Seq));
                if (done) theirs.Remove((a.Reader, a.Seq), out given);
                if (d.Settles is not { } about) break;
                settling.Remove((a.Reader, a.Seq));
                if (done) Settled(about, given);
                given = null;
                break;
        }
        if (d.Caller is { } call)
            if (atOnce is not null) call.Done.TrySetResult(atOnce);
            else
            {
                calls[outcome.Sent!.Seq] = call;
                if (!seats.Contains(call.Seat)) Interrupt(s => s == call.Seat, "its seat left");
            }
        d.Done?.TrySetResult(new Stepped(outcome.Sent, given));
    }

    /// <summary>A row about a wait, settled by the loop and that in the record: a take's notice ends the take; a reply, or a notice that ends a call,
    /// completes it, the reply's attachment its caller's (disposed where the call is gone).</summary>
    void Settled(Match about, IDisposable? given)
    {
        if (about.Take && takes.TryGetValue(about.Wait, out var take) && take.Told == about.Row.Seq) takes.Remove(about.Wait);
        if (!about.Take && about.Ends && calls.Remove(about.Wait, out var call))
            call.Done.TrySetResult(about.Row.From is null ? new Answer(about.Wait, null, about.Row.Message.Kind, null, null)
                : new Answer(about.Wait, about.Row, null, null, given));
        else Attachments.Drop(given);
    }

    /// <summary>The waits of the seats a predicate picks (one that left, those of a principal ended, every one where the kernel stopped): a call ends
    /// interrupted, a take's token fires.</summary>
    void Interrupt(Func<Seat, bool> whose, string reason)
    {
        foreach (var (seq, call) in calls.Where(p => whose(p.Value.Seat)).ToList())
        {
            calls.Remove(seq);
            call.Done.TrySetResult(new Answer(seq, null, Kinds.Interrupted, reason, null));
        }
        foreach (var (seq, take) in takes.Where(p => whose(p.Value.Seat)).ToList())
        {
            takes.Remove(seq);
            take.Fire();
        }
    }

    /// <summary>Hands each seat, for each box it reads, every message owed there that is not lent out, is ready, and is not being carried out. A confidential
    /// body goes only to a reader its access names; any other reader, or caller, gets the envelope. A row about a wait is lent to the loop, which settles it.</summary>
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
                        if (settling.Contains((reader, row.Seq)) || row.NextAt > now) continue;
                        if (state.Requests.TryGetValue(row.Seq, out var open) && open.Taken) continue;   // being carried out: never handed out again
                        due.Add((reader, row));
                    }
            foreach (var (reader, row) in due.OrderBy(d => d.Row.Seq))   // the record's order across every box the seat reads
            {
                if (store.Get(row.Seq) is not { } st) continue;
                if (!Whole(st.Message, reader, seat.Principal)) st = st with { Message = st.Message with { Body = "" } };
                if (About(reader, st) is { } wait)
                {
                    settling.Add((reader, row.Seq));
                    inbox.Writer.TryWrite(new Work.Do(new Command.Ack(seat.Principal, reader, row.Seq), null, Settles: wait));
                    continue;
                }
                lent[(reader, row.Seq)] = seat;
                seat.Hand(new Delivery(reader, st, row.Attempts + 1));
            }
        }
    }

    /// <summary>What wait a row is about, in the box it was sent to: the end of a take, in the box that took it and not told yet (a take is served
    /// before a call waiting in the same box), whose token fires now; else a reply to a call or a notice of the kernel's naming it, in a box its caller
    /// reads. A request's release is progress: it ends no call.</summary>
    Match? About(string reader, Stored st)
    {
        var m = st.Message;
        if (reader != m.To) return null;
        if (st.From is null && m.Cause is { } cause && Notices.Contains(m.Kind))
        {
            if (m.Kind is Kinds.TimedOut or Kinds.Ended && takes.TryGetValue(cause, out var take) && take.Reader == reader && (take.Told ?? st.Seq) == st.Seq)
            {
                take.Told = st.Seq;
                take.Fire();
                return new Match(cause, st, Take: true, Ends: true);
            }
            return calls.TryGetValue(cause, out var call) && state.Reads(call.Seat.Principal, reader) ? new Match(cause, st, false, m.Kind != Kinds.Released || !call.Request) : null;
        }
        return st.From is not null && m.ReplyTo is { } to && calls.TryGetValue(to, out var asked) && state.Reads(asked.Seat.Principal, reader) ? new Match(to, st, false, true) : null;
    }

    /// <summary>Whether a reader gets a message's body: a confidential one only where its access names the box or the reader's principal.</summary>
    internal static bool Whole(Message m, string reader, long principal) =>
        m.Access is not { } access || access.Contains(reader) || access.Contains(Boxes.Of(principal));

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
        Interrupt(_ => true, "the kernel stopped");
        attachments.Close();
    }

    /// <summary>What a command came to for its seat: the send's answer, and what a take or settling made the reader's.</summary>
    internal sealed record Stepped(Sent? Sent, IDisposable? Given);

    /// <summary>A seat awaiting a send's answer.</summary>
    sealed record Caller(Seat Seat, bool Request)
    {
        public TaskCompletionSource<Answer> Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    /// <summary>A request a seat's reader took, its token, and the notice that told it ended.</summary>
    sealed class Taker(Seat seat, string reader)
    {
        readonly CancellationTokenSource ended = new();
        public Seat Seat => seat;
        public string Reader => reader;
        public long? Told { get; set; }
        public CancellationToken Ended => ended.Token;
        public void Fire() => _ = ended.CancelAsync();   // the token's callbacks are the reader's, never run on the loop
    }

    /// <summary>A row lent to the loop: the wait it is about (a take's, or a call's, and whether it ends the call).</summary>
    sealed record Match(long Wait, Stored Row, bool Take, bool Ends);

    abstract record Work
    {
        public sealed record Do(Command Command, TaskCompletionSource<Stepped>? Done, IDisposable? Attachment = null, Caller? Caller = null, Taker? Taker = null,
            Match? Settles = null) : Work;
        public sealed record Join(Seat Seat) : Work;
        public sealed record Leave(Seat Seat) : Work;
    }
}

/// <summary>A principal's place on the bus: it sends as that principal, and reads the principal's boxes. A reader settles what it is handed: done with it,
/// or given back. A call awaits its answer here, never in the inbox.</summary>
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

    public ValueTask DisposeAsync()
    {
        kernel.Leave(this);
        return ValueTask.CompletedTask;
    }
}
