using System.Threading.Channels;
using Daoris.Kernel;

namespace Daoris.Agents;

/// <summary>What a run's door reports into. Facts are recorded into the account, then handed on, in the order they happen; once the
/// run is closing or ended nothing more is taken, and Ended is the last. It also holds whether a turn runs, so a say, a finish and a
/// door agree on it.</summary>
internal sealed class RunCore(Accounts accounts, AccountId account, IClock clock, Func<CancellationToken, Task<Used?>> readUsageAfterTurn, Place? place = null)
{
    readonly Channel<RunFact> channel = Channel.CreateUnbounded<RunFact>(new UnboundedChannelOptions { SingleReader = true });
    readonly object gate = new();
    readonly CancellationTokenSource life = new();
    Task tail = Task.CompletedTask;
    TaskCompletionSource settled = Completed();
    bool closing, ended, running;

    public ChannelReader<RunFact> Reader => channel.Reader;
    public DateTimeOffset Now => clock.Now;
    public bool Ended { get { lock (gate) return ended; } }

    /// <summary>Completes once the turn running now has ended (its TurnEnded handed on), or the run has. It is complete when no turn runs.</summary>
    public Task Settled { get { lock (gate) return settled.Task; } }

    /// <summary>The process this run's place is for, so its peak is what the place has taken.</summary>
    public void Watch(HeldProcess process) => place?.Watch(process);

    public void Said(string text) => Emit(new Said(Now, text));

    public void MessageEnded() => Emit(new MessageEnded(Now), record: false);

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
            running = true;
            settled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }

    /// <summary>Ends the turn: whoever reads TurnEnded may say the next turn at once. The account's usage is read after it, off this
    /// path, and handed on as Used if the run is still open then.</summary>
    public void TurnEnded()
    {
        lock (gate)
        {
            running = false;
            var done = settled;
            if (closing || ended) done.TrySetResult();
            else
            {
                var fact = new TurnEnded(Now);
                Then(() =>
                {
                    Hand(fact, record: true);
                    done.TrySetResult();
                });
            }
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

    /// <summary>Stops taking facts from the door, so that what it reports while it is being ended cannot outrank the end.</summary>
    public void Close()
    {
        lock (gate) closing = true;
        life.Cancel();
    }

    public void End(EndKind kind, string? raw)
    {
        TaskCompletionSource done;
        lock (gate)
        {
            if (ended) return;
            ended = true;
            running = false;
            done = settled;
            var fact = new Ended(Now, kind, raw);
            Then(() =>
            {
                Hand(fact, record: true);
                channel.Writer.Complete();
                done.TrySetResult();
            });
        }
        life.Cancel();
        if (kind is EndKind.Done or EndKind.Cancelled) place?.Teach();   // a session's normal end is a cancel; a failure teaches nothing
        _ = place?.DisposeAsync();
    }

    void Emit(RunFact fact, bool record = true)
    {
        lock (gate)
        {
            if (closing || ended) return;
            Then(() => Hand(fact, record));
        }
    }

    // What is to be done runs after what was queued before it, on a thread of its own: a door reports from a line peer's reading loop, which must not wait on the account's file (a lock held for up to ten seconds).
    // Call under the gate.
    void Then(Action work) => tail = tail.ContinueWith(_ => work(), TaskScheduler.Default);

    // The fact recorded into the account, then handed on; an account that cannot be written (locked past the wait, or removed) does not keep the fact from the run's stream.
    void Hand(RunFact fact, bool record)
    {
        if (record)
            try { accounts.Record(account, fact); }
            catch (Exception e) when (e is TimeoutException or IOException or KeyNotFoundException) { }
        channel.Writer.TryWrite(fact);
    }

    static TaskCompletionSource Completed()
    {
        var done = new TaskCompletionSource();
        done.SetResult();
        return done;
    }
}
