namespace Daoris.Kernel;

/// <summary>The kernel's waits, in memory only (note 36 says how they behave): the handles' calls, the tokens of their takes of requests, and their reads
/// waiting for something to read. The core decides each (<see cref="State.Calls"/>, <see cref="State.Takes"/>); the loop, once a batch is in the record,
/// completes them here.</summary>
sealed class Waits
{
    readonly Dictionary<long, Caller> calls = [];
    readonly Dictionary<long, Taker> takes = [];
    readonly Dictionary<Handle, List<Reader>> reads = [];

    /// <summary>A call's send in the record: answered at once, or waiting by its seq.</summary>
    public void Called(Caller caller, Outcome outcome)
    {
        if (outcome.Answered is { } now) caller.Finish(now);
        else calls[outcome.Sent!.Seq] = caller;
    }

    /// <summary>Register a committed take's token before the batch can fire it, even while its reader awaits replay.</summary>
    public CancellationToken Took(Handle handle, Take take)
    {
        if (!take.Request) return CancellationToken.None;
        var taker = new Taker(handle);
        takes[take.Receipt] = taker;
        return taker.Ended;
    }

    /// <summary>What a batch in the record ended: each take's token that fires, each take, whose token goes, and then, so a caller never hears its
    /// request's end before its taker's token fires, each call with its answer (an answer's attachment its caller's, disposed where the call is gone).</summary>
    public void Woke(Changes changes, Dictionary<long, IDisposable> theirs)
    {
        foreach (var receipt in changes.Fired) if (takes.TryGetValue(receipt, out var taker)) taker.Fire();
        foreach (var take in changes.Untaken) takes.Remove(take.Receipt);
        foreach (var answer in changes.Answers)
        {
            var item = answer.Reply is { } reply && theirs.Remove(reply.Seq, out var given) ? given : null;
            if (calls.Remove(answer.Seq, out var call)) call.Finish(answer with { Attachment = item });
            else Attachments.Drop(item);
        }
    }

    /// <summary>A waiting read keeps its bound across a refused batch. Only reaching that bound can end a replay with null.</summary>
    public sealed record Reader(Command.Read Command)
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

    /// <summary>The waits of the handles a predicate picks (one detached, every one where the kernel stopped): a call ends interrupted, a take's token fires,
    /// and a waiting read ends.</summary>
    public void Interrupt(Func<Handle, bool> whose, string reason)
    {
        foreach (var (seq, call) in calls.Where(p => whose(p.Value.Handle)).ToList())
        {
            calls.Remove(seq);
            call.Finish(new Answer(seq, null, Kinds.Interrupted, reason, null));
        }
        foreach (var (receipt, take) in takes.Where(p => whose(p.Value.Handle)).ToList())
        {
            takes.Remove(receipt);
            take.Fire();
        }
        foreach (var (_, waiting) in Waiting((h, _) => whose(h)).ToList())
            foreach (var read in waiting) read.Interrupt(new InvalidOperationException(reason));
    }

    /// <summary>A handle awaiting a send's answer.</summary>
    public sealed class Caller(Handle handle, CancellationToken cancel = default)
    {
        CancellationTokenRegistration withdrawal;
        public Handle Handle => handle;
        public TaskCompletionSource<Answer> Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Arm(Action<Handle, long, string> withdraw, long seq, string subject)
        {
            if (cancel.CanBeCanceled && !Done.Task.IsCompleted) withdrawal = cancel.Register(() => withdraw(handle, seq, subject));
        }

        public void Finish(Answer answer)
        {
            withdrawal.Unregister();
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
