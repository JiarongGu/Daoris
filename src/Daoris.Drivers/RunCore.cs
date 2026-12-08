using System.Diagnostics;
using System.Threading.Channels;
using Daoris.Kernel;

namespace Daoris.Drivers;

/// <summary>What a run's transport reports into. Facts are handed on in the order they happen, those that change the account after they are recorded into it; once the
/// run is closing or ended nothing more is taken, and Ended is the last. It also holds whether a turn runs, so a say, a finish and a
/// transport agree on it.</summary>
internal sealed class RunCore(Accounts accounts, AccountId account, TimeProvider clock, Func<CancellationToken, Task<Used?>> readUsageAfterTurn, AdmissionLease? lease = null)
{
    readonly Channel<RunFact> channel = Channel.CreateUnbounded<RunFact>(new UnboundedChannelOptions { SingleReader = true });
    readonly object gate = new();
    readonly CancellationTokenSource life = new();
    Task tail = Task.CompletedTask;
    TaskCompletionSource settled = Completed();
    bool closing, ended, running, turned;

    public ChannelReader<RunFact> Reader => channel.Reader;
    public DateTimeOffset Now => clock.GetUtcNow();
    /// <summary>The run's clock (the units'), which a stop's grace runs on.</summary>
    public TimeProvider Clock => clock;
    public bool EndedAtOpen { get { lock (gate) return ended && !turned; } }

    /// <summary>Completes once the turn running now has ended (its TurnEnded handed on), or the run has. It is complete when no turn runs.</summary>
    public Task Settled { get { lock (gate) return settled.Task; } }

    /// <summary>The process this run's lease is for, so its peak is what the lease has taken.</summary>
    public void Watch(IProcess process) => lease?.Watch(process);

    /// <summary>The run's seal, over the values Daoris holds as it starts and since: the stream of the agent's words passes it here; the transport seals the words it puts together
    /// with it, passes its error stream through another stream of it, and refuses an ask it finds a value in.</summary>
    public Seal Seal { get; } = new(() => accounts.Secrets.Values());

    // The stream of what the agent says passes the seal, so a value split across the chunks of a message is found whole.
    public void Said(string text)
    {
        string open;
        lock (gate) open = Seal.Take(text);
        if (open.Length > 0) Emit(new Said(Now, open));
    }

    // What the seal still holds back is handed on at the end of what it held it in: the message's, the turn's, the run's, or a cancel's, before it stops taking facts.
    void Flush()
    {
        string rest;
        lock (gate) rest = Seal.Flush();
        if (rest.Length > 0) Emit(new Said(Now, rest));
    }

    public void MessageEnded()
    {
        Flush();
        Emit(new MessageEnded(Now), record: false);
    }

    /// <summary>Hands on what the agent reported during a turn; recorded into the account only where it says something of it (a live window).</summary>
    public void Report(RunFact fact, bool record = false) => Emit(fact, record);

    public void Tier(string? asked, string? acknowledged, string? ran)
    {
        if (asked is not null || acknowledged is not null || ran is not null) Emit(new TierRan(Now, asked, acknowledged, ran));
    }

    /// <summary>Marks a turn as running; refuses while one does and once the run has ended.</summary>
    public void BeginTurn()
    {
        lock (gate)
        {
            if (ended) throw new InvalidOperationException("the run has ended");
            if (running) throw new InvalidOperationException("a turn is still running");
            running = turned = true;
            settled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }

    /// <summary>Ends the turn: whoever reads TurnEnded may say the next turn at once. The account's usage is read after it, off this
    /// path, and handed on as Used if the run is still open then.</summary>
    public void TurnEnded()
    {
        Flush();
        lock (gate)
        {
            running = false;
            var done = settled;
            if (!closing && !ended) Hand(new TurnEnded(Now), record: true);
            After(() => done.TrySetResult());
        }
        _ = ReadUsage();
    }

    async Task ReadUsage()
    {
        try
        {
            if (await readUsageAfterTurn(life.Token) is { } used) Emit(used, record: false);
        }
        catch (OperationCanceledException) { }
    }

    public void Fail(Failure failure)
    {
        lock (gate) if (closing) return;
        foreach (var fact in failure.ToFacts(Now))
            if (fact is Ended e) End(e.Kind, e.Raw); else Emit(fact);
    }

    /// <summary>Stops taking facts from the transport, so that what it reports while it is being ended cannot outrank the end.</summary>
    public void Close()
    {
        Flush();
        lock (gate) closing = true;
        life.Cancel();
    }

    public void End(EndKind kind, string? raw)
    {
        Flush();
        lock (gate)
        {
            if (ended) return;
            ended = true;
            running = false;
            var done = settled;
            Hand(new Ended(Now, kind, raw), record: true);
            After(() =>
            {
                channel.Writer.Complete();
                done.TrySetResult();
            });
        }
        life.Cancel();
        if (kind is EndKind.Done or EndKind.Cancelled) lease?.Teach();   // a session's normal end is a cancel; a failure teaches nothing
        _ = lease?.DisposeAsync();
    }

    void Emit(RunFact fact, bool record = true)
    {
        lock (gate)
        {
            if (closing || ended) return;
            Hand(fact, record);
        }
    }

    // A transport reports from a line peer's reading loop, which must not wait on the account's file (a lock held for up to ten seconds), so the record is made on a
    // thread of its own, the queue's. A fact that says nothing of the account (most of them: a word, a call) is handed on at once, in its order; one that does
    // (Accounts.Changes) is handed on once it is recorded, as whoever reads it next reads the account and must find it there, and what follows it waits behind it,
    // so the stream stays in order. Call under the gate.
    void Hand(RunFact fact, bool record)
    {
        if (record && Accounts.Changes(fact)) tail = tail.ContinueWith(_ => { Record(fact); channel.Writer.TryWrite(fact); }, TaskScheduler.Default);
        else After(() => channel.Writer.TryWrite(fact));
    }

    // Work that follows what the queue holds: at once where it holds nothing. Call under the gate.
    void After(Action work)
    {
        if (tail.IsCompleted) work();
        else tail = tail.ContinueWith(_ => work(), TaskScheduler.Default);
    }

    // A record that cannot be made (locked past the wait, removed, unreadable) is told and passed over: the stream and the end do not depend on it.
    void Record(RunFact fact)
    {
        try { accounts.Record(account, fact); }
        catch (Exception e) { Trace.TraceError($"a run's fact could not be recorded into its account ({e.GetType().Name}: {e.Message})"); }
    }

    /// <summary>Waits until what has been handed on is recorded, for at most <paramref name="bound"/>: a run's end gives its last facts that long to reach the account.</summary>
    public async Task Drained(TimeSpan bound)
    {
        Task queued;
        lock (gate) queued = tail;
        try { await queued.WaitAsync(bound); }
        catch (TimeoutException) { }
    }

    static TaskCompletionSource Completed()
    {
        var done = new TaskCompletionSource();
        done.SetResult();
        return done;
    }
}
