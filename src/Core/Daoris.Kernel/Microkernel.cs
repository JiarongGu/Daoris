using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;

namespace Daoris.Kernel;

/// <summary>The microkernel running (design 52): one loop, the record's one writer. It takes what the handles ask in batches (group commit), steps the core
/// through each, writes the batch in one transaction and only then answers them: no record, no read. A batch that cannot be written is undone by reading the
/// record again, and each of its senders is told; what memory alone keeps (the readings' rows, replay cursors, group memberships, the takes, the calls, the
/// waiting messages a live object goes beside) is kept as it was before that batch, and a read in it waits on. A read takes (D26): it waits until its
/// consumer may read something, the loop steps its take, and the reader has the message once the take is in the record, at least once and in read-position
/// order; it starts, acknowledges, gives back or renews the take by its receipt. One timer, set to what falls due next and never further than a minute, ticks the
/// core; after a batch the record refused, no sooner than the retry span its opener gave, until a batch is written (a handle's send is still tried at once).
/// What a sender attaches to a message is the <see cref="Attachments"/>', and a handle's calls, its takes' tokens and its waiting reads are the
/// <see cref="Waits"/>' (design 59).</summary>
public sealed class Microkernel : IAsyncDisposable
{
    const int Batch = 256;
    static readonly TimeSpan Nap = TimeSpan.FromMinutes(1);

    readonly IStore store;
    readonly ConditionalWeakTable<Exception, object?> failedWrites = new();
    readonly TimeProvider clock;
    readonly Charter charter;
    readonly TimeSpan retry, lease;
    readonly Channel<Work> queue = Channel.CreateUnbounded<Work>(new UnboundedChannelOptions { SingleReader = true });
    readonly ConcurrentDictionary<long, Handle> attached = new();
    readonly List<Handle> handles = [];
    readonly List<Command.Cut> cuts = [];
    readonly List<Work> retries = [];
    readonly Dictionary<string, (long Count, DateTimeOffset At)> had = [];   // what each group was given in this run
    readonly long openedAt;   // the last read position before it
    readonly Waits waits = new();
    readonly Attachments attachments = new();
    readonly ITimer timer;
    readonly Task loop;
    State state;
    DateTimeOffset? retryAt;
    volatile Exception? fault;
    volatile ImmutableHashSet<long> live;   // the consumers live in the record, for an attach to read off the loop

    Microkernel(IStore store, TimeProvider clock, Charter charter, TimeSpan retry, TimeSpan lease, State state)
    {
        this.store = store;
        this.clock = clock;
        this.charter = charter;
        this.retry = retry;
        this.lease = lease;
        this.state = state;
        Members = [.. state.Members];
        OpenedThrough = state.LastSeq;
        openedAt = state.LastPos;
        Declared = state.Groups.Values.ToDictionary(g => g.Name, g => Core.Root(state, g.Declarer), StringComparer.Ordinal);
        Held = state.Takes.Values.Where(t => t.Request)
            .ToLookup(t => t.Group, t => new HeldRequest(t.Seq, t.Until, state.Requests[t.Seq].About, state.Consumers[t.Taker].Attrs,
                t.Group is null ? History.DirectStart(t.Seq) : null));
        live = [.. state.Consumers.Values.Where(c => c.Ended is null).Select(c => c.Id)];
        timer = clock.CreateTimer(_ => queue.Writer.TryWrite(new Work.Do(new Command.Tick(), null)), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        loop = Task.Run(RunAsync);
    }

    /// <summary>Opens the kernel on its record with the opener's charter: what it held is read back, the run's start written (<see cref="Core.Open"/>), and
    /// the loop started. <paramref name="retry"/> is the opener's back-off (note 36, the record) and <paramref name="lease"/> how long a take of what is about
    /// one consumer holds unrenewed (a group's takes hold the group's own); zero or less, or more than the clock's timer holds, is refused. The store stays its
    /// opener's to dispose, after the kernel.</summary>
    public static Microkernel Open(IStore store, TimeProvider clock, Charter charter, TimeSpan retry, TimeSpan lease)
    {
        foreach (var span in new[] { retry, lease })
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(span, TimeSpan.Zero);
            using (clock.CreateTimer(static _ => { }, null, span, Timeout.InfiniteTimeSpan)) { }   // the timer's own limit, asked of the timer
        }
        var state = State.From(store.Load());
        store.Commit(Core.Open(state, charter, lease, clock.GetUtcNow()));
        return new Microkernel(store, clock, charter, retry, lease, state);
    }

    /// <summary>The ids of this run's charter members, in the charter's order, for the opener to attach their handles.</summary>
    public ImmutableArray<long> Members { get; }
    internal long OpenedThrough { get; }
    internal IReadOnlyDictionary<string, long> Declared { get; }
    internal IRequestHistory History => store.History;
    internal ILookup<string?, HeldRequest> Held { get; }

    internal bool IsTransient(Exception failure) => failedWrites.TryGetValue(failure, out _) && store.IsTransient(failure);

    /// <summary>The consumer's handle, by the id the kernel issued: what it sends is stamped as the consumer's, and it reads what is about the consumer and
    /// what the groups it joins read. It names a live consumer: an id never issued, or one ended (every one of the last run among them), is refused.
    /// A consumer has one handle at a time: another, while one is attached, is refused. Who holds which is the opener's wiring to decide.</summary>
    public Handle Attach(long consumer) => Attach(new Handle(this, consumer));

    Handle Attach(Handle handle)
    {
        var consumer = handle.Consumer;
        if (!live.Contains(consumer)) throw new InvalidOperationException($"consumer {consumer} is not a live one of this run");
        if (!attached.TryAdd(consumer, handle)) throw new InvalidOperationException($"consumer {consumer} has a handle attached already");
        if (queue.Writer.TryWrite(new Work.Join(handle))) return handle;
        attached.TryRemove(new(consumer, handle));
        throw Stopped();
    }

    internal async Task<Handle> Open(Handle opener, Attrs attrs, IReadOnlyCollection<string> may)
    {
        var opened = await opener.CallAsync(new(Kinds.ConsumerOpen, "consumer") { Body = new JsonObject { ["attrs"] = JsonNode.Parse(attrs.ToJson()) }.ToJsonString() })
            .ConfigureAwait(false);
        var id = opened.Made ?? throw new InvalidOperationException($"consumer {opener.Consumer} opened no other: {opened.Reason ?? opened.Word}");
        var handle = Attach(new Handle(this, id, opener));
        opener.Adopt(handle);
        if (may.Count == 0) return handle;
        try
        {
            var rules = may.Select(kind => JsonNode.Parse(Rules.ToJson(new(0, Effect.Allow, new Match(kind, [new Test("consumer.id", Op.Eq, Value.Of(id))])))));
            await opener.SendAdmittedAsync(new(Kinds.ConditionRegister, "consumer")
                { Body = new JsonObject { ["origin"] = Core.Opened(id), ["conditions"] = new JsonArray([.. rules]) }.ToJsonString() }).ConfigureAwait(false);
            return handle;
        }
        catch
        {
            Leave(handle);
            throw;
        }
    }

    /// <summary>A handle disposed: detached at once, so it does nothing more and the consumer may have another, and gone from the loop in order. The handles it
    /// opened go first, and their consumers end, since nobody can attach to those again. Its leave
    /// is queued before its slot is free, so everything the consumer's next handle asks comes after it, and the cut gathered at the leave holds nothing of
    /// that handle's.</summary>
    internal void Leave(Handle handle)
    {
        if (!handle.Detach()) return;
        foreach (var opened in handle.Orphan()) Leave(opened);
        queue.Writer.TryWrite(new Work.Leave(handle));
        attached.TryRemove(new(handle.Consumer, handle));
        handle.Opener?.Disown(handle);
    }

    internal async Task<Sent> Run(Handle by, Command command, IDisposable? attachment = null, Waits.Caller? caller = null)
    {
        var done = new TaskCompletionSource<Sent?>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!queue.Writer.TryWrite(new Work.Do(command, done, by, attachment, caller)))
        {
            Attachments.Drop(attachment);
            throw Stopped();
        }
        return (await done.Task.ConfigureAwait(false))!;
    }

    internal Task<Sent[]> Commit(Unit submission, IReadOnlyList<Unit.Member> members)
    {
        var unit = new Work.Commit(submission, members);
        if (!queue.Writer.TryWrite(unit)) unit.Fail(Stopped());
        return unit.Done.Task;
    }

    internal async Task<Read?> Read(Handle handle, (string Watch, long Through)? replay = null, CancellationToken until = default,
        bool? watches = null, string? group = null)
    {
        var read = new Waits.Reader(new Command.Read(handle.Consumer, replay, watches, group), until);
        using var wake = until.Register(() => queue.Writer.TryWrite(new Work.Wake()));
        if (!queue.Writer.TryWrite(new Work.Reading(handle, read))) read.Interrupt(Stopped());
        return await read.Done.Task.ConfigureAwait(false);
    }

    internal async Task<Answer> Call(Handle handle, Message message, IDisposable? attachment, CancellationToken cancel, long? forReceipt)
    {
        var call = new Waits.Caller(handle, cancel);
        await Run(handle, new Command.Send(handle.Consumer, message, Call: true, Attached: attachment is not null, ForReceipt: forReceipt), attachment, call).ConfigureAwait(false);
        return await call.Done.Task.ConfigureAwait(false);
    }

    internal Task<IReadOnlyList<ServiceStanding>> Standing()
    {
        var look = new Work.Look();
        if (!queue.Writer.TryWrite(look)) throw Stopped();
        return look.Done.Task;
    }

    void Cancel(Waits.Caller caller, long seq) => queue.Writer.TryWrite(new Work.Cancel(caller, seq));

    Exception Stopped() => fault is { } f ? new InvalidOperationException($"the kernel stopped: {f.Message}", f) : new ObjectDisposedException(nameof(Microkernel));

    /// <summary>A fault outside the record write stops the loop and ends all outstanding work.</summary>
    void Stop(Exception e, List<Work> batch, bool committed)
    {
        fault = e;
        queue.Writer.TryComplete();
        var error = Stopped();
        Fail(batch, error, committed);
        batch.Clear();
        while (queue.Reader.TryRead(out var w)) batch.Add(w);
        Fail(batch, error);
        Close();
    }

    /// <summary>End unsettled work. At commit the attachments have already changed hands. A read waits on only after a failed write.</summary>
    void Fail(IEnumerable<Work> works, Exception e, bool committed = false)
    {
        foreach (var w in works)
            if (w is Work.Do d)
            {
                if (!committed) Attachments.Drop(d.Attachment);
                d.Done?.TrySetException(e);
            }
            else if (w is Work.Commit unit && !unit.Done.Task.IsCompleted) unit.Fail(e);
            else if (w is Work.Reading r) r.Reader.Interrupt(e);
            else if (w is Work.Look look) look.Done.TrySetException(e);
    }

    /// <summary>What the run kept in memory ends with it: every wait, and every attachment the kernel still keeps.</summary>
    void Close()
    {
        Fail(retries, Stopped());
        waits.Interrupt();
        attachments.Close();
    }

    Changes? WriteBatch(List<Work> batch, DateTimeOffset now, List<(Work Work, Outcome Outcome)> stepped)
    {
        var changes = new Changes();
        Outcome Step(Command command, IDisposable? attachment = null)
        {
            var key = command switch { Command.Send send => send.Message.Key, Command.Rejoin j => j.Key, Command.Withdraw w => w.Key, _ => null };
            if (key is not null && !state.Keys.ContainsKey(key) && store.Find(key) is { } first)
            {
                var original = store.Get(first.Seq) ?? throw new InvalidOperationException($"missing keyed message {first.Seq}");
                state.Keys = state.Keys.Add(key, (original, first));
                if (store.Ending(first.Seq) is { } ending) state.Endings = state.Endings.SetItem(first.Seq, ending);
            }
            var last = state.LastSeq;
            var outcome = Core.Step(state, command, now);
            changes.Add(outcome.Changes);
            if (attachment is not null) attachments.Stepped(attachment, outcome.Sent, last);
            return outcome;
        }

        bool StepUnit(Work.Commit unit, State before)
        {
            for (var i = 0; i < unit.Members.Count; i++)
            {
                var member = unit.Members[i];
                var command = member.Resolve(unit.Results);
                var outcome = Step(command);
                var sent = outcome.Sent!;
                if (sent.Verdict is Verdict.Denied or Verdict.Unread)
                {
                    state = before;
                    attachments.Forget();
                    stepped.Clear();
                    changes = new Changes { LastCondition = changes.LastCondition };
                    Array.Fill(unit.Results, new Sent(0, Verdict.Undone));
                    unit.Results[i] = Core.KeepRefusal(state, changes, command, outcome, member.Re is not null);
                    return false;
                }
                unit.Results[i] = sent;
                if (member.Caller is { } caller) stepped.Add((new Work.Do(command, null, member.By, Caller: caller), outcome));
            }
            return true;
        }

        var before = batch is [Work.Commit] ? state.Snapshot() : null;
        var applied = true;
        foreach (var cut in cuts) changes.Add(Core.Step(state, cut, now).Changes);
        foreach (var work in batch)
            switch (work)
            {
                case Work.Do d:
                    stepped.Add((d, Step(d.Command, d.Attachment)));
                    break;
                case Work.Reading r:
                    if (retries.Exists(w => w is Work.Reading parked && parked.Handle == r.Handle)) retries.Add(r);
                    else stepped.Add((r, Step(r.Reader.Command)));
                    break;
                case Work.Commit unit:
                    applied = StepUnit(unit, before!);
                    break;
                case Work.Cancel c when waits.IsLast(c.Caller, c.Seq):
                    if (Core.Withdrawal(state, c.Seq) is { } withdraw && withdraw.From == c.Caller.Handle.Consumer)
                        Step(withdraw with { Call = true });
                    break;
            }
        if (!changes.Empty)
        {
            try { store.Commit(changes); }
            catch (Exception e)
            {
                failedWrites.TryAdd(e, null);
                if (batch is [Work.Cancel cancel]) retries.Add(cancel);
                var takers = changes.Taken.Select(t => t.Taker).ToHashSet();
                foreach (var (work, _) in stepped)
                    if (work is Work.Reading r)
                    {
                        if (takers.Contains(r.Handle.Consumer)) retries.Add(r);
                        else waits.Park(r.Handle, r.Reader);
                    }
                Fail(batch.Where(w => w is not Work.Reading), e);
                return null;
            }
            if (retries.Count == 0) retryAt = null;
        }
        if (applied) cuts.Clear();
        state.Keys = state.Keys.Clear();
        state.Endings = state.Endings.Clear();
        return changes;
    }

    async Task RunAsync()
    {
        var batch = new List<Work>(Batch);
        Arm(clock.GetUtcNow());
        while (await queue.Reader.WaitToReadAsync().ConfigureAwait(false))
        {
            batch.Clear();
            // A unit can undo its batch. A cancel counts the callers committed before it.
            while (batch.Count < Batch && queue.Reader.TryRead(out var item))
            {
                batch.Add(item);
                if (item is Work.Commit or Work.Cancel || !queue.Reader.TryPeek(out var next) || next is Work.Commit or Work.Cancel) break;
            }
            var now = clock.GetUtcNow();
            foreach (var w in batch)   // handles come and go whatever becomes of the batch's commands
                switch (w)
                {
                    case Work.Join j:
                        handles.Add(j.Handle);
                        break;
                    case Work.Leave l:
                        handles.Remove(l.Handle);
                        waits.Interrupt(l.Handle);
                        var consumer = l.Handle.Consumer;   // what it held as it detached is cut, in each batch until one with the cut is written
                        cuts.Add(new Command.Cut(consumer, [.. state.Takes.Values.Where(t => t.Taker == consumer).Select(t => t.Receipt)],
                            [.. state.Calls.Where(p => p.Value.Contains(consumer)).Select(p => p.Key)], Ends: l.Handle.Opener is not null));
                        break;
                }
            // what a handle no longer attached asked (just as it detached) is dropped, so it never touches the consumer's next handle's takes
            bool Detached(Work w) => w switch
            {
                Work.Do { By: { } by } => !handles.Contains(by),
                Work.Reading r => !handles.Contains(r.Handle) || r.Reader.Until.IsCancellationRequested,
                Work.Cancel c => !handles.Contains(c.Caller.Handle),
                Work.Commit c => !handles.Contains(c.Submission.Owner) || c.Members.Any(m => !handles.Contains(m.By)),
                _ => false,
            };
            bool DropDetached(Work work)
            {
                if (!Detached(work)) return false;
                Fail([work], new ObjectDisposedException(nameof(Handle)));
                return true;
            }
            batch.RemoveAll(DropDetached);
            if (retries.Count > 0 && batch.Any(w => w is Work.Leave or Work.Wake)) retries.RemoveAll(DropDetached);
            if (batch.Any(w => w is Work.Wake)) Serve(now);
            var committed = false;
            try
            {
                // Memory here is what the last batch left written, and the handles are the ones there are now.
                foreach (var look in batch.OfType<Work.Look>())
                    look.Done.TrySetResult(Core.Standings(state, handles.Select(h => h.Consumer).ToHashSet(), had));
                if (retryAt > now && batch.RemoveAll(w => w is Work.Do { Command: Command.Tick, Done: null }) > 0)
                {
                    Arm(now);
                    if (batch.Count == 0) continue;
                }
                var kept = (state.Groups, state.Readings, state.Replaying, state.Joined, state.Takes, state.Calls, state.LastTake, state.Beside, state.Passed, state.Heard, state.Away);
                var stepped = new List<(Work Work, Outcome Outcome)>();
                if (WriteBatch(batch, now, stepped) is not { } changes)
                {
                    batch.Clear();   // already failed or parked
                    attachments.Forget();
                    state = State.From(store.Load());   // the batch undone: memory is what the record holds, under the same charter, and what memory alone kept
                    Core.Apply(state, charter, lease);
                    (state.Groups, state.Readings, state.Replaying, state.Joined, state.Takes, state.Calls, state.LastTake, state.Beside, state.Passed, state.Heard, state.Away) = kept;
                    now = clock.GetUtcNow();
                    retryAt = now + retry;
                    Arm(now);
                    continue;
                }
                committed = true;
                attachments.Committed(state, changes);
                foreach (var (name, group) in changes.Groups)
                    if (group is null) had.Remove(name);
                foreach (var c in changes.Consumers) live = c.Ended is null ? live.Add(c.Id) : live.Remove(c.Id);
                var reads = new List<(Waits.Reader Reader, Take? Take, CancellationToken Ended)>();
                var resumed = new Dictionary<(Handle, long), Read>();
                void Bind(Handle caller, long verb)
                {
                    if (changes.Resumed.TryGetValue(verb, out var take) && take.Taker == caller.Consumer && !resumed.ContainsKey((caller, verb)))
                        resumed.Add((caller, verb), Reading(take, waits.Took(caller, take), now));
                }
                foreach (var (w, o) in stepped)
                    if (w is Work.Do { Caller: { } caller })
                    {
                        if (o.Answered is { } answer) Bind(caller.Handle, answer.Seq);
                        else waits.Called(caller, o.Sent!.Seq);
                    }
                    else if (w is Work.Reading r)
                    {
                        if (o.Took is { } t)
                        {
                            reads.Add((r.Reader, t, waits.Took(r.Handle, t)));
                            // A watch from the start reads history again at each open, which is nothing new.
                            if (t.Group is { } name && (t.Receipt != 0 || t.Pos > openedAt)) had[name] = (had.GetValueOrDefault(name).Count + 1, now);
                        }
                        else if (o.CaughtUp) reads.Add((r.Reader, null, default));
                        else waits.Park(r.Handle, r.Reader);
                    }
                foreach (var (verb, take) in changes.Resumed)
                    if (waits.Calling(verb, take.Taker) is { } waiting) Bind(waiting, verb);
                Answer Complete(Handle caller, Answer answer) => resumed.TryGetValue((caller, answer.Seq), out var read)
                    ? answer with { Resumed = read } : answer;
                waits.Woke(changes, attachments, Complete);
                if (batch is [Work.Cancel cancel]) waits.Cancel(state, cancel.Caller, cancel.Seq);
                foreach (var (w, o) in stepped)
                    if (w is Work.Do d)
                    {
                        if (d.Caller is { } caller)
                        {
                            if (o.Answered is { } answer) caller.Finish(Complete(caller.Handle, answer));
                            else caller.Arm(Cancel, o.Sent!.Seq);
                        }
                        d.Done?.TrySetResult(o.Sent);
                    }
                if (batch is [Work.Commit unit]) unit.Finish(now);
                foreach (var (r, take, ended) in reads)
                    r.Done.TrySetResult(take is { } t ? Reading(t, ended, now) : null);
                if (state.Replaying.Count > 0)
                {
                    Replay(state, store);
                    if (state.Replaying.Count > 0 && !queue.Reader.TryPeek(out _)) queue.Writer.TryWrite(new Work.Wake());
                }
                if (retryAt is not null && batch.Any(w => w is Work.Do { Command: Command.Tick, Done: null }))
                {
                    retryAt = null;
                    foreach (var work in retries)
                        if (!queue.Writer.TryWrite(work)) Fail([work], Stopped());
                    retries.Clear();
                }
                else if (retryAt is not null && changes.Empty) continue;
                now = clock.GetUtcNow();   // the batch written: what came due while it was is served and armed for by one time
                Serve(now);
                Arm(now);
            }
            catch (Exception lost)
            {
                Stop(lost, batch, committed);
                return;
            }
        }
    }

    Read Reading(Take take, CancellationToken ended, DateTimeOffset now)
    {
        var message = store.Get(take.Seq)!;
        return new(message, take.Offered ? 0 : take.Pos, take.Receipt, take.Attempt, attachments.ForRead(take.Receipt), take.Request, ended, take.Started, take.Group)
        {
            Intercepted = take.Offered,
            IsAnswer = take is { Group: null, Request: false } && message.Message.Re is { } request && store.Ending(request)?.Reply?.Seq == message.Seq,
            Sender = take.Receipt != 0 && message.From is { } id ? state.Consumers[id] : null,
            Revision = take.Request ? state.Requests.GetValueOrDefault(take.Seq)?.Revision : null,
            RenewAt = now + (take.Until - now) / 2,
        };
    }

    /// <summary>One range per turn, even for a sparse watch. Later broadcasts already have
    /// higher positions in the same reading. Give renewals a turn before the next range.</summary>
    internal static void Replay(State state, IStore store)
    {
        var (name, (after, through)) = state.Replaying.First();
        var end = Math.Min(through, after + Batch);
        state.Restore([state.Groups[name]], store.Broadcasts(after, end), []);
        state.Replaying = end == through ? state.Replaying.Remove(name) : state.Replaying.SetItem(name, (end, through));
    }

    /// <summary>Retry a bounded read even when its watch is empty, so the reader can learn it has caught up.</summary>
    void Serve(DateTimeOffset now)
    {
        bool Lost(Waits.Reader r) => r.Command.Replay is { } range && !state.CanReplay(r.Command.Consumer, range.Watch);
        bool Ready(Handle handle, List<Waits.Reader> pending) => !state.Live(handle.Consumer)
            || pending.Any(r => r.Until.IsCancellationRequested || Lost(r) || (r.Command.Replay is { } range
                ? !state.Replaying.ContainsKey(range.Watch) : Core.Readable(state, handle.Consumer, now, watches: r.Command.Watches, group: r.Command.Group).Any()));
        foreach (var (handle, reads) in waits.Waiting(Ready).ToList())
            foreach (var read in reads)
                if (Lost(read)) read.Interrupt(new InvalidOperationException("the consumer no longer follows this watch"));
                else if (!state.Live(handle.Consumer) || !queue.Writer.TryWrite(new Work.Reading(handle, read)))
                    read.Interrupt(new InvalidOperationException("the consumer ended or the kernel stopped"));
    }

    void Arm(DateTimeOffset now)
    {
        var wait = cuts.Count > 0 ? TimeSpan.Zero : state.NextDue(now) is { } due ? due - now : Nap;
        if (retryAt is { } at) wait = at - now;
        else if (wait > Nap) wait = Nap;
        timer.Change(wait < TimeSpan.Zero ? TimeSpan.Zero : wait, Timeout.InfiniteTimeSpan);
    }

    public async ValueTask DisposeAsync()
    {
        queue.Writer.TryComplete();
        await loop.ConfigureAwait(false);
        await timer.DisposeAsync().ConfigureAwait(false);
        Close();
    }

    abstract record Work
    {
        /// <summary>A command, and the handle that asked it (none for the loop's own).</summary>
        public sealed record Do(Command Command, TaskCompletionSource<Sent?>? Done, Handle? By = null, IDisposable? Attachment = null, Waits.Caller? Caller = null) : Work;
        public sealed record Commit(Unit Submission, IReadOnlyList<Unit.Member> Members) : Work
        {
            public Sent[] Results { get; } = new Sent[Members.Count];
            public TaskCompletionSource<Sent[]> Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public void Fail(Exception error)
            {
                foreach (var member in Members) member.Caller?.Done.TrySetException(error);
                Done.TrySetException(error);
            }

            public void Finish(DateTimeOffset now)
            {
                Submission.JudgedAt = now;
                for (var i = 0; i < Members.Count; i++)
                    if (Members[i].Caller is { } caller && Results[i] is { Verdict: Verdict.Denied or Verdict.Unread or Verdict.Undone } sent)
                        caller.Finish(new Answer(sent.Seq, null, Kinds.Refused, sent.Reason ?? "another member refused the unit", null));
                Done.TrySetResult(Results);
            }
        }
        /// <summary>A handle's read, waiting for a message unless it ends at a replay boundary.</summary>
        public sealed record Reading(Handle Handle, Waits.Reader Reader) : Work;
        public sealed record Cancel(Waits.Caller Caller, long Seq) : Work;
        public sealed record Join(Handle Handle) : Work;
        public sealed record Leave(Handle Handle) : Work;
        public sealed record Wake : Work;
        /// <summary>Asks who stands where. It changes nothing, so it is answered whatever becomes of the batch.</summary>
        public sealed record Look : Work
        {
            public TaskCompletionSource<IReadOnlyList<ServiceStanding>> Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }
}

/// <summary>A request held at open, its lease end, last taker and, for a direct request,
/// the decision position of the take that began the work.</summary>
public sealed record HeldRequest(long Seq, DateTimeOffset Until, long? About, Attrs Taker, long? DirectStart);

/// <summary>The in-process object a consumer appends and reads through (D26): holding it is being the consumer. What it sends is stamped as the consumer's; a
/// read takes what is about the consumer or what a group it joined reads, and its taker starts it, acknowledges it, gives it back or renews its lease by its receipt.
/// A call awaits its answer here, never in a read.
/// It opens further consumers under itself, each with a handle of its own. Before a group it intercepts for, it settles what is not on the bus yet.
/// Disposing it detaches it, and a handle detached does nothing: each of its sends, calls, acknowledgements, give-backs and renewals throws
/// <see cref="ObjectDisposedException"/>. An ordinary read ends with nothing. An interrupted replay throws so the reader cannot mistake it for completion.</summary>
public sealed class Handle : IAsyncDisposable
{
    readonly Microkernel kernel;
    readonly List<Handle> opened = [];
    int detached;

    internal Handle(Microkernel kernel, long consumer, Handle? opener = null)
    {
        this.kernel = kernel;
        Consumer = consumer;
        Opener = opener;
    }

    public long Consumer { get; }
    /// <summary>The handle that opened this one's consumer with <see cref="OpenAsync"/>, none where the opener of the kernel attached it.</summary>
    internal Handle? Opener { get; }

    /// <summary>Opens a consumer under this one and attaches it: a reader and a sender of its own, with its own groups, takes, rules and calls. It may send the
    /// kinds named, each a kind or a glob, as far as this one may, and anything else the rules allow it. An act it lacks is asked. Disposing its handle, or this
    /// one, ends it, and its groups stay for the next to join.</summary>
    public Task<Handle> OpenAsync(Attrs attrs, params string[] may) => Attached().Open(this, attrs, may);

    internal void Adopt(Handle handle)
    {
        lock (opened)
            if (!Detached)
            {
                opened.Add(handle);
                return;
            }
        kernel.Leave(handle);
        throw new ObjectDisposedException(nameof(Handle));
    }

    internal void Disown(Handle handle)
    {
        lock (opened) opened.Remove(handle);
    }

    internal Handle[] Orphan()
    {
        lock (opened)
        {
            Handle[] all = [.. opened];
            opened.Clear();
            return all;
        }
    }

    /// <summary>The groups the record held at open, each with the service whose consumer declared it last, by that service's id in the run that did.</summary>
    public IReadOnlyDictionary<string, long> GroupsAtOpen => Attached().Declared;

    /// <summary>What each attached service of the charter does on the bus now, in the charter's order: the groups it stands in and what they have in hand. It is
    /// read from memory and leaves nothing in the record. It names no service and judges none, so whoever shows it brings the names.</summary>
    public Task<IReadOnlyList<ServiceStanding>> StandingAsync() => Attached().Standing();

    /// <summary>Ask this kernel's record whether a write that threw can be retried.</summary>
    public bool IsTransient(Exception failure) => kernel.IsTransient(failure);

    /// <summary>The last sequence and held requests at open. A direct reading with no consumer spans all takers.
    /// Each resume still goes through the gate.</summary>
    public (long Through, IEnumerable<HeldRequest> Held) AtOpen(Reading reading) => (Attached().OpenedThrough,
        kernel.Held[reading.Group].Where(r => reading.About == 0 || r.About == reading.About));

    /// <summary>The decision position of a message delivered to a reading.</summary>
    public long AdmittedAt(long seq) => Attached().History.AdmittedAt(seq);

    /// <summary>Collect sends, calls, starts, acknowledgements and give-backs from handles of this kernel for one commit.</summary>
    public Unit BeginUnit() => new(this);

    /// <summary>Sends as the consumer; an attachment travels beside the message, never in the record.</summary>
    public async Task<Sent> SendAsync(Message message, IDisposable? attachment = null) =>
        await Attached(attachment).Run(this, new Command.Send(Consumer, message, Attached: attachment is not null), attachment).ConfigureAwait(false);

    /// <summary>Sends as <see cref="SendAsync"/> does, and returns what the send came to where it was admitted, or scheduled for the time it is due. Anything else
    /// throws, naming the kind and why.</summary>
    public async Task<Sent> SendAdmittedAsync(Message message)
    {
        var sent = await SendAsync(message).ConfigureAwait(false);
        return sent.Verdict is Verdict.Admitted or Verdict.Scheduled ? sent : throw new InvalidOperationException($"consumer {Consumer}'s {message.Kind} was refused: {sent.Reason}");
    }

    /// <summary>Declares and joins a taking group. Work starts at take unless the group returns lost takes until <see cref="Unit.Start"/> commits.</summary>
    public Task DeclareAndJoinAsync(string group, IEnumerable<string> kinds, int limit, TimeSpan lease, bool startAtCommit = false,
        CancellationToken until = default) =>
        DeclareAndJoinAsync(group, TakingGroup(group, kinds, limit, lease, startAtCommit), until);

    internal static Message TakingGroup(string group, IEnumerable<string> kinds, int limit, TimeSpan lease, bool startAtCommit)
    {
        var milliseconds = (long)lease.TotalMilliseconds;
        return Create(group, startAtCommit
            ? new { name = group, kinds, limit, lease = milliseconds, startAtCommit }
            : new { name = group, kinds, limit, lease = milliseconds });
    }

    /// <summary>Declares and joins an intercepting group: from here on it has each request and each call of these kinds after the gate and before any reader
    /// (<see cref="Read.Intercepted"/>), up to the limit at once. Acknowledge one to let it on, or with an answer to end a request here. <see cref="Change"/> and
    /// <see cref="Refuse"/> do as they say, and a give-back holds it until its time. Renew the lease while deciding. Lost with one in hand, that one is refused.
    /// What it has not begun goes on without it once it leaves, or takes nothing for a lease.</summary>
    public Task InterceptAsync(string group, IEnumerable<string> kinds, int limit, TimeSpan lease, CancellationToken until = default) =>
        DeclareAndJoinAsync(group, Create(group, new { name = group, kinds, intercepts = true, limit, lease = (long)lease.TotalMilliseconds }), until);

    /// <summary>Declares and joins a watch. Returns the record's last read position at the reset, or zero for an ordinary watch.</summary>
    public Task<long> DeclareAndJoinAsync(string group, IEnumerable<string> kinds, bool fromStart, CancellationToken until = default) =>
        DeclareAndJoinAsync(group, Create(group, new { name = group, kinds, watches = true, fromStart }), until);

    static Message Create(string group, object declaration) =>
        new(Kinds.GroupCreate, group) { Body = JsonSerializer.Serialize(declaration) };

    internal Message Join(string group) =>
        new(Kinds.GroupJoin, group) { Body = JsonSerializer.Serialize(new { group, consumer = Consumer }) };

    async Task<long> DeclareAndJoinAsync(string group, Message declaration, CancellationToken until)
    {
        // A commit already submitted runs to completion. Cancellation bars the next one.
        until.ThrowIfCancellationRequested();
        var created = await SendAdmittedAsync(declaration).ConfigureAwait(false);
        until.ThrowIfCancellationRequested();
        await SendAdmittedAsync(Join(group)).ConfigureAwait(false);
        return created.Made ?? 0;
    }

    /// <summary>Sends as the consumer and awaits the answer or the kernel's word. A permitted resend joins the original wait or returns its recorded ending.
    /// Cancellation returns `kernel.ended` to this caller alone. Only the maker's last waiting caller cancelling sends a judged `kernel.withdraw`.
    /// An explicit withdrawal still ends the request for everyone. With a receipt, send only while this consumer
    /// holds that open request and its maker still carries the admitted revision.</summary>
    public Task<Answer> CallAsync(Message message, IDisposable? attachment = null, CancellationToken cancel = default, long? forReceipt = null) =>
        Attached(attachment).Call(this, message, attachment, cancel, forReceipt);

    /// <summary>Takes the next message the consumer may read, waiting until there is one, and hands it over once the take is in the record; a take the record
    /// refuses waits on. None once detached, ended, or cancelled before the take. A racing committed take still belongs to the reader.
    /// Set watches to true for watches alone or false for takes alone, including direct messages, even during replay.
    /// Naming a group restricts the read to that membership and excludes direct messages before any take.</summary>
    public Task<Read?> ReadAsync(CancellationToken until = default, bool? watches = null, string? group = null) =>
        Detached ? Task.FromResult<Read?>(null) : kernel.Read(this, until: until, watches: watches, group: group);

    /// <summary>Reads only the named watch from the start, through its declaration's position inclusive. Returns null as soon as the watch has
    /// caught up, even if the last position belongs to another kind. Later broadcasts stay for <see cref="ReadAsync"/>.
    /// Detaching interrupts even a parked read with <see cref="ObjectDisposedException"/>.</summary>
    public Task<Read?> ReadThroughAsync(string watch, long through) => Attached().Read(this, (watch, through));

    /// <summary>Ends a take: a request taken with its answer, which the kernel makes about the request's maker, `re` the request, what goes beside it its
    /// caller's (refused late where the request ended first); anything else with none. A receipt not of a take this consumer holds changes nothing.</summary>
    public async Task<Sent> Acknowledge(long receipt, Message? answer = null, IDisposable? attachment = null) =>
        await Attached(attachment).Run(this, new Command.Ack(Consumer, receipt, answer), attachment).ConfigureAwait(false);

    /// <summary>Sends an intercepted request on with the subject, attributes, text and body given, still its sender's and of its kind. Refused where the sender
    /// may not send that, and then the take stays as it was.</summary>
    public async Task<Sent> Change(long receipt, Message message) => await Attached().Run(this, new Command.Change(Consumer, receipt, message)).ConfigureAwait(false);

    /// <summary>Ends an intercepted message. Its sender reads the reason with `kernel.refused`.</summary>
    public async Task<Sent> Refuse(long receipt, string reason) => await Attached().Run(this, new Command.Refuse(Consumer, receipt, reason)).ConfigureAwait(false);

    /// <summary>Returns a take for another read no sooner than the time given. A group that starts at commit allows this only before start.
    /// The last give-back restores a request's deadline. Any attachment returns to the kernel at commit.</summary>
    public async Task<Sent> GiveBack(long receipt, DateTimeOffset at) => await Attached().Run(this, new Command.GiveBack(Consumer, receipt, at)).ConfigureAwait(false);

    /// <summary>Renews a take's lease from now: its group's lease length, or the open's for what is about the consumer.</summary>
    public async Task<Sent> Renew(long receipt) => await Attached().Run(this, new Command.Renew(Consumer, receipt)).ConfigureAwait(false);

    /// <summary>The kernel, while the handle is attached; detached, what a send would carry is disposed. One asked just as it detaches is the loop's to drop.</summary>
    internal Microkernel Attached(IDisposable? attachment = null)
    {
        if (!Detached) return kernel;
        Attachments.Drop(attachment);
        throw new ObjectDisposedException(nameof(Handle));
    }

    bool Detached => Volatile.Read(ref detached) != 0;

    /// <summary>Detaches the handle: true the first time only.</summary>
    internal bool Detach() => Interlocked.Exchange(ref detached, 1) == 0;

    public ValueTask DisposeAsync()
    {
        kernel.Leave(this);
        return ValueTask.CompletedTask;
    }
}
