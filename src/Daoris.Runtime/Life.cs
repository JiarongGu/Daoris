using System.Collections.Immutable;
using System.Threading.Channels;
using Daoris.Configuration;
using Daoris.Kernel;

namespace Daoris.Runtime;

/// <summary>A session's life while the runtime holds it, from its start to its end, its stops and resumes within: what comes to it, read in order (its verbs,
/// its turn for a run, and what its runs report), the verb in hand, what its attempt holds, and the token its runs' calls take, which the runtime's stop
/// cancels. It seeds the runs the machine asks it to open. One verb is in hand at a time, the others waiting behind it in order.</summary>
sealed class Life(CancellationToken stopping, ImmutableArray<Do> first) : IDisposable
{
    readonly Channel<object> inbox = Channel.CreateUnbounded<object>();
    readonly LinkedList<object> deferred = new(first);

    public CancellationToken Token { get; } = stopping;

    /// <summary>The life itself, once it is under way.</summary>
    public Task Ended { get; set; } = Task.CompletedTask;

    /// <summary>The verb in hand, taken before anything is carried out for it.</summary>
    public Asked? InHand { get; private set; }

    /// <summary>The attempt's consumer, givens with the cast in force, and driver.</summary>
    public Handle? Agent { get; set; }
    public int Prepared { get; set; }
    public Task<Read?>? Reading { get; private set; }
    public (Input.Park Timer, DateTimeOffset Due)? Park { get; set; }
    RetryRead? paused;
    public Read? Work { get; private set; }
    public WorkTake Take => Work is null ? WorkTake.None : Work.Ended.IsCancellationRequested ? WorkTake.Lost
        : Work.Started ? WorkTake.Direct : WorkTake.Role;
    ITimer? renewal;
    CancellationTokenRegistration withdrawn;
    public Given? Given { get; set; }
    public Given? Summary { get; set; }
    public (IDriver? Driver, Card? Card) Provider { get; set; }
    public WindowBudget? Budget { get; set; }

    /// <summary>The session's run, while one is open or opening.</summary>
    public Running? Current { get; private set; }

    public void Detach() => Current = null;

    public bool Post(object item) => inbox.Writer.TryWrite(item);

    // Notice a stop during preparation without overtaking earlier items.
    public async Task<(T Result, bool Stopped)> PrepareAsync<T>(Func<CancellationToken, Task<T>> open)
    {
        static bool Stops(object item) => item is Asked { Verb: Verb.Stop } or Input.ParentEnded;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        if (deferred.Any(Stops)) stop.Cancel();
        var pending = open(stop.Token);
        while (!stop.IsCancellationRequested)
        {
            for (var left = inbox.Reader.Count; left > 0 && inbox.Reader.TryRead(out var item); left--)
            {
                deferred.AddLast(item);
                if (Stops(item)) { stop.Cancel(); break; }
            }
            if (pending.IsCompleted || stop.IsCancellationRequested) break;
            await Task.WhenAny(pending, inbox.Reader.WaitToReadAsync(stop.Token).AsTask()).ConfigureAwait(false);
        }
        try { return (await pending.ConfigureAwait(false), stop.IsCancellationRequested); }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { return (default!, true); }
        finally { stop.Cancel(); }
    }

    public sealed record Attempt(Handle Agent, Given Given);
    public sealed class Lookup() : TaskCompletionSource<Attempt?>(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task<Attempt?> AttemptAsync()
    {
        var ready = new Lookup();
        if (!inbox.Writer.TryWrite(ready)) ready.SetResult(null);
        return ready.Task;
    }

    sealed record FromAttempt(Handle From, object What);
    sealed class RetryRead;

    public Input.Offer Offer(Read read, ITimer timer)
    {
        Work = read;
        renewal = timer;
        withdrawn = read.Ended.Register(() => Post(new Input.Withdrawn(read.Receipt)));
        return new(read.Message.Message.Body, Work: new(read.Message.Seq, read.Group));
    }

    public void StartWork() => Work = Work! with { Started = true };

    public void EndWork()
    {
        withdrawn.Dispose();
        renewal?.Dispose();
        renewal = null;
        Work = null;
    }

    public void Pull()
    {
        if (paused is not null || Reading is not null || Agent is not { } agent) return;
        Reading = agent.ReadAsync();
        _ = AwaitAsync(agent, Reading);
    }

    public void PausePull(TimeSpan span, TimeProvider clock) =>
        _ = AfterAsync(paused = new RetryRead(), Task.Delay(span, clock, Token));

    public void ResumePull() => paused = null;

    public async Task AwaitAsync<T>(Handle agent, Task<T> pending)
    {
        try
        {
            if (await pending.ConfigureAwait(false) is { } item)
                inbox.Writer.TryWrite(new FromAttempt(agent, item));
        }
        catch (Exception e) { inbox.Writer.TryWrite(new FromAttempt(agent, new Input.Failed(e.Message))); }
    }

    public void Release()
    {
        EndWork();
        Reading = null;
        paused = null;
        (Agent, Given, Summary, Provider, Budget) = (null, null, null, default, null);
    }

    sealed record Retrying(FromRun Notice);

    public void Backoff(object retry, TimeSpan span, TimeProvider clock)
    {
        // Keep the failed notice in front of its proof, including on a second
        // failure when the proof may already be waiting in the list.
        if (retry is FromRun { What: SessionFact.RunWaiting } notice)
            deferred.AddFirst(new Retrying(notice));
        _ = AfterAsync(retry, Task.Delay(span, clock, Token));
    }

    async Task AfterAsync(object input, Task delay)
    {
        try
        {
            await delay.ConfigureAwait(false);
            inbox.Writer.TryWrite(input);
        }
        catch (OperationCanceledException) { }
    }

    public Verb Hold(Asked asked) => (InHand = asked).Verb;

    /// <summary>The verb in hand, let go to be answered.</summary>
    public Asked? Answered()
    {
        var asked = InHand;
        InHand = null;
        return asked;
    }

    public void Open(RunPlan.Seed seed, IDriver driver, Card card, Func<Action<object>, RunMachine> machine)
    {
        Token.ThrowIfCancellationRequested();
        if (Current is not null) throw new InvalidOperationException("the previous run is still held");
        Current = new Running(this, driver, card, machine);
        Current.Start(seed);
    }

    // Take the oldest eligible item. A blocked verb holds later verbs, a notice
    // holds proof, and a closing run holds replacement. Other inputs can pass.
    async Task<object> ReadyAsync()
    {
        var closing = Current?.Closing is not null;
        var holdVerbs = InHand is not null;
        var holdProof = false;

        bool Blocked(object item)
        {
            switch (item)
            {
                case Retrying:
                    holdProof = true;
                    return true;
                case FromRun { What: Proved }:
                    return holdProof;
                case Asked asked:
                    if (closing && asked.Verb is Verb.Resume or Verb.Interrupt) holdVerbs = true;
                    return holdVerbs;
                case Input.Admission or Input.Retry:
                    return closing;
                default:
                    return false;
            }
        }

        for (var node = deferred.First; node is not null; node = node.Next)
        {
            if (Blocked(node.Value)) continue;
            deferred.Remove(node);
            return node.Value;
        }
        while (true)
        {
            var next = await inbox.Reader.ReadAsync(Token).ConfigureAwait(false);
            if (!Blocked(next)) return next;
            deferred.AddLast(next);
        }
    }

    /// <summary>Drop stale deliveries before handing the next input to the machine.</summary>
    public async Task<object> Next()
    {
        while (true)
        {
            var next = await ReadyAsync().ConfigureAwait(false);
            // The timer posts the original item. Preparation may already have
            // buffered it, so release its place only when it is actually taken.
            if (deferred.First?.Value is Retrying due && ReferenceEquals(next, due.Notice))
                deferred.RemoveFirst();
            if (next is FromRun sent && (sent.From != Current || sent.From.Closing is not null && sent.What is not (Proved or SessionFact.RunWaiting))) continue;
            if (next is RetryRead retry)
            {
                if (retry != paused) continue;
                paused = null;
                return new Input.Wake();
            }
            if (next is Input.Withdrawn lost && lost.Receipt != Work?.Receipt) continue;
            if (next is FromAttempt attempt)
            {
                if (attempt.From != Agent) continue;
                next = attempt.What;
                if (next is Read) Reading = null;
            }
            return next;
        }
    }

    /// <summary>What is still asked of the session at its life's end, the verb in hand first; nothing can be asked of it after.</summary>
    public IEnumerable<Asked> Left()
    {
        inbox.Writer.TryComplete();
        if (Answered() is { } held)
        {
            if (Token.IsCancellationRequested && held.StopCommitted) held.Renewal.Dispose();
            else yield return held;
        }
        while (inbox.Reader.TryRead(out var incoming)) deferred.AddLast(incoming);
        while (deferred.First is { Value: var next })
        {
            deferred.RemoveFirst();
            if (next is Asked asked) yield return asked;
            else if (next is Lookup ready) ready.TrySetResult(null);
        }
    }

    public void Dispose()
    {
        // Only started work needs its lease until the kernel ends its handle.
        if (Token.IsCancellationRequested && Work is { Started: true } work && renewal is { } timer)
        {
            work.Ended.Register(timer.Dispose);
            renewal = null;
        }
        EndWork();
        foreach (var left in Left()) left.Renewal.Dispose();
    }

    /// <summary>A run as the life holds it, by its number: the sink its reports come through, the calls made of it or for its acts and an interrupt's wait for its
    /// turn's end, each read as its own, so a report, a call's answer or failure, a wait run out or a cancel of a run gone never reaches another; what ran in
    /// its turn goes through the same inbox. Its calls and wait take a token cancelled once it is closed.</summary>
    public sealed class Running(Life life, IDriver driver, Card card, Func<Action<object>, RunMachine> machine)
    {
        readonly CancellationTokenSource closed = CancellationTokenSource.CreateLinkedTokenSource(life.Token);
        RunOpening opening = null!;
        Task launched = Task.CompletedTask;
        Task dispatch = Task.CompletedTask;
        public Task? Closing { get; private set; }
        public Do.Close? Request { get; private set; }
        public RunPlan.Seed? Cold { get; private set; }

        public RunMachine Machine { get; private set; } = null!;

        public void Start(RunPlan.Seed seed)
        {
            Machine = machine(Send);
            var next = opening = new RunOpening(seed.Opened, Send, Machine);
            launched = Task.Run(() => next.StartAsync(seed, driver, closed.Token));
        }

        public SessionFact.RunOpened Opened => opening.Opened;
        public Card Card { get; } = card;
        public CancellationToken Token => closed.Token;
        public Report.RunEnded? End => opening.End;

        void Send(object what) => life.inbox.Writer.TryWrite(new FromRun(this, what));

        // Enter driver calls in inbox order off the inbox. Only their synchronous parts
        // queue behind one another, so an interrupt can reach a turn still in flight.
        public void Call(Func<IRun, CancellationToken, Task> call) =>
            dispatch = dispatch.ContinueWith(previous => { _ = CallAsync(call); }, TaskScheduler.Default);

        async Task CallAsync(Func<IRun, CancellationToken, Task> call)
        {
            try { if (!closed.IsCancellationRequested && opening.Run is { } run) await call(run, Token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (closed.IsCancellationRequested) { }
            catch (Exception e) { Send(e); }
        }

        public void Bound(object expiry, TimeSpan span, TimeProvider clock) =>
            _ = life.AfterAsync(new FromRun(this, expiry), Task.Delay(span, clock, closed.Token));

        public Task Close(Policy policy, TimeProvider clock, Do.Close? request = null, RunPlan.Seed? cold = null)
        {
            // A later session failure (such as losing a parent) still ends the session.
            // It cannot change who started the run's cleanup.
            if (Request is null) Request = request;
            else if (Request.Failure is null && request?.Failure is { } why) Request = Request with { Failure = why };
            if (Closing is not null) return Closing;
            Cold = cold;
            Machine.Seal();
            return Closing = FinishAsync(policy, clock);
        }

        async Task FinishAsync(Policy policy, TimeProvider clock)
        {
            try
            {
                // Even entering DisposeAsync can block. Arm the bound before giving it a thread.
                var expired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                using var due = clock.CreateTimer(_ =>
                {
                    opening.Detach();
                    Send(new SessionFact.RunWaiting(Opened.Session, Opened.Run));
                    expired.TrySetResult();
                }, null, policy.Ending, Timeout.InfiniteTimeSpan);
                await Task.WhenAny(Task.Run(EndAsync), expired.Task).ConfigureAwait(false);
                opening.Detach();
                await Machine.SettleAsync().ConfigureAwait(false);
            }
            finally { Send(new Proved()); }
        }

        async Task EndAsync()
        {
            using (closed)
            try
            {
                try { await closed.CancelAsync().ConfigureAwait(false); }
                finally
                {
                    await launched.ConfigureAwait(false);
                    if (opening.Run is { } run) await run.DisposeAsync().ConfigureAwait(false);
                }
            }
            catch (Exception) { } // Only the group end proves cleanup, even if disposal fails late.
        }
    }

    public sealed record Proved;
    public sealed record FromRun(Running From, object What);
    public sealed record Due(int Turn);
    public sealed class SummaryDue() : TimeoutException("the summary timed out");
}

/// <summary>A verb the person asked, as its request was read.</summary>
sealed record Asked(Read Read, Verb Verb, ITimer Renewal)
{
    public bool StopCommitted { get; set; }
}
