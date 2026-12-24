namespace Daoris.Kernel;

/// <summary>The kernel's waits, in memory only (note 36 says how they behave): the handles' calls, the tokens of their takes of requests, and their reads
/// waiting for something to read. The core decides each (<see cref="State.Calls"/>, <see cref="State.Takes"/>); the loop, once a batch is in the record,
/// completes them here.</summary>
sealed class Waits
{
    readonly Dictionary<(long Seq, long Consumer), List<Caller>> calls = [];
    readonly Dictionary<long, Taker> takes = [];
    readonly Dictionary<Handle, List<Reader>> reads = [];

    public void Called(Caller caller, long seq)
    {
        var key = (seq, caller.Handle.Consumer);
        if (!calls.TryGetValue(key, out var waiting)) calls[key] = waiting = [];
        waiting.Add(caller);
    }

    public bool IsLast(Caller caller, long seq) =>
        calls.GetValueOrDefault((seq, caller.Handle.Consumer)) is [var only] && only == caller;

    public Handle? Calling(long seq, long consumer) => calls.GetValueOrDefault((seq, consumer))?.FirstOrDefault()?.Handle;

    public void Cancel(State state, Caller caller, long seq)
    {
        var key = (seq, caller.Handle.Consumer);
        if (!calls.TryGetValue(key, out var waiting) || !waiting.Remove(caller)) return;
        if (waiting.Count == 0)
        {
            calls.Remove(key);
            state.RemoveCaller(seq, caller.Handle.Consumer);
        }
        caller.Finish(new Answer(seq, null, Kinds.Ended, null, null));
    }

    /// <summary>Register a committed take's token before the batch can fire it.</summary>
    public CancellationToken Took(Handle handle, Take take)
    {
        if (!take.Request && !take.Offered) return CancellationToken.None;
        var taker = new Taker(handle);
        takes[take.Receipt] = taker;
        return taker.Ended;
    }

    /// <summary>What a batch in the record ended: each take's token that fires, each take, whose token goes, and then, so a caller never hears its
    /// request's end before its taker's token fires, each call with its answer (an answer's attachment its caller's, disposed where the call is gone).</summary>
    public void Woke(Changes changes, Attachments attachments, Func<Handle, Answer, Answer> complete)
    {
        foreach (var receipt in changes.Fired) if (takes.TryGetValue(receipt, out var taker)) taker.Fire();
        foreach (var take in changes.Untaken) takes.Remove(take.Receipt);
        foreach (var (consumer, answer) in changes.Answers)
        {
            var item = attachments.ForCaller(consumer, answer.Seq);
            if (calls.Remove((answer.Seq, consumer), out var waiting))
                foreach (var call in waiting)
                {
                    call.Finish(complete(call.Handle, item is null ? answer : answer with { Attachment = item }));
                    item = null;
                }
            Attachments.Drop(item);
        }
    }

    /// <summary>A waiting read keeps its bound across a refused batch. Only reaching that bound can end a replay with null.</summary>
    public sealed record Reader(Command.Read Command, CancellationToken Until)
    {
        public TaskCompletionSource<Read?> Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Interrupt(Exception error)
        {
            if (Command.Replay is null) Done.TrySetResult(null);
            else Done.TrySetException(error);
        }
    }

    public void Park(Handle handle, Reader read)
    {
        if (!reads.TryGetValue(handle, out var waiting)) reads[handle] = waiting = [];
        waiting.Add(read);
    }

    /// <summary>The reads of each handle that waits, taken out to be stepped again.</summary>
    public IEnumerable<(Handle Handle, List<Reader> Reads)> Waiting(Func<Handle, List<Reader>, bool> which)
    {
        foreach (var handle in reads.Keys.Where(h => which(h, reads[h])).ToList())
        {
            reads.Remove(handle, out var waiting);
            yield return (handle, waiting!);
        }
    }

    /// <summary>The waits of one detached handle, or all when the kernel stops: a call ends interrupted, a take's token fires,
    /// and a waiting read ends.</summary>
    public void Interrupt(Handle? detached = null)
    {
        bool Matches(Handle handle) => detached is null || handle == detached;
        var reason = detached is null ? "the kernel stopped" : "its handle detached";
        foreach (var (key, waiting) in calls.Where(p => Matches(p.Value[0].Handle)).ToList())
        {
            calls.Remove(key);
            foreach (var call in waiting) call.Finish(new Answer(key.Seq, null, Kinds.Interrupted, reason, null));
        }
        foreach (var (receipt, take) in takes.Where(p => Matches(p.Value.Handle)).ToList())
        {
            takes.Remove(receipt);
            take.Fire();
        }
        foreach (var (_, waiting) in Waiting((h, _) => Matches(h)).ToList())
            foreach (var read in waiting)
                read.Interrupt(detached is null ? new InvalidOperationException(reason) : new ObjectDisposedException(nameof(Handle)));
    }

    /// <summary>A handle awaiting a send's answer.</summary>
    public sealed class Caller(Handle handle, CancellationToken cancel = default)
    {
        CancellationTokenRegistration registration;
        public Handle Handle => handle;
        public TaskCompletionSource<Answer> Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Arm(Action<Caller, long> end, long seq)
        {
            if (cancel.CanBeCanceled && !Done.Task.IsCompleted) registration = cancel.Register(() => end(this, seq));
        }

        public void Finish(Answer answer)
        {
            registration.Unregister();
            Done.TrySetResult(answer);
        }
    }

    /// <summary>A request a handle took, and its token.</summary>
    public sealed class Taker(Handle handle)
    {
        readonly CancellationTokenSource ended = new();
        public Handle Handle => handle;
        public CancellationToken Ended => ended.Token;
        public void Fire() => _ = ended.CancelAsync();   // the token's callbacks are the reader's, never run on the loop
    }
}
