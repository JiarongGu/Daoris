using System.Collections.Immutable;
using System.Threading.Channels;
using Daoris.Configuration;
using Daoris.Kernel;

namespace Daoris.Runtime;

/// <summary>A session's life while the runtime holds it, from its start to its end, its stops and resumes within: what comes to it, read in order (its verbs,
/// its turn for a run, and what its runs report), the verb in hand, what its attempt holds, and the token its runs' calls take, which the runtime's stop
/// cancels. It seeds the runs the machine asks it to open. One verb is in hand at a time, the others waiting behind it in order.</summary>
sealed class Life : IDisposable
{
    readonly Channel<object> inbox = Channel.CreateUnbounded<object>();
    readonly Queue<Asked> behind = [];
    readonly Queue<object> deferred = [];

    public Life(CancellationToken stopping, ImmutableArray<Do> first)
    {
        Token = stopping;
        foreach (var action in first) inbox.Writer.TryWrite(action);
    }

    public CancellationToken Token { get; }

    /// <summary>The life itself, once it is under way.</summary>
    public Task Ended { get; set; } = Task.CompletedTask;

    /// <summary>The verb in hand, taken before anything is carried out for it.</summary>
    public Asked? InHand { get; private set; }

    /// <summary>The attempt's consumer, givens with the cast in force, and driver.</summary>
    public RunMachine? Machine { get; set; }
    public Handle? Agent => Machine?.Agent;
    public Task<Read?>? Reading { get; private set; }
    RetryRead? paused;
    public Read? Work { get; set; }
    public WorkTake Take => Work is null ? WorkTake.None : Work.Ended.IsCancellationRequested ? WorkTake.Lost
        : Work.Message.Message.About is null ? WorkTake.Role : WorkTake.Direct;
    ITimer? renewal;
    CancellationTokenRegistration withdrawn;
    public Given? Given { get; set; }
    public IDriver? Driver
    {
        get;
        set { field = value; Card = value?.Describe(); }
    }
    public Card? Card { get; private set; }
    public WindowBudget? Budget { get; set; }

    /// <summary>The session's run, while one is open or opening.</summary>
    public Running? Current { get; private set; }

    public void Detach()
    {
        Current?.Detach();
        Current = null;
    }

    public bool Post(object item) => inbox.Writer.TryWrite(item);

    // During a consumer open, notice a stop in the same inbox without overtaking earlier items.
    public async Task<(T Result, bool Stopped)> PrepareAsync<T>(Func<CancellationToken, Task<T>> open)
    {
        static bool Stops(object item) => item is Asked { Verb: Verb.Stop } or Input.ParentEnded;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        if (behind.Any(Stops) || deferred.Any(Stops)) stop.Cancel();
        var pending = open(stop.Token);
        while (!stop.IsCancellationRequested)
        {
            for (var left = inbox.Reader.Count; left > 0 && inbox.Reader.TryRead(out var item); left--)
            {
                deferred.Enqueue(item);
                if (Stops(item)) { stop.Cancel(); break; }
            }
            if (pending.IsCompleted || stop.IsCancellationRequested) break;
            await Task.WhenAny(pending, inbox.Reader.WaitToReadAsync(stop.Token).AsTask()).ConfigureAwait(false);
        }
        var stopped = stop.IsCancellationRequested;
        stop.Cancel();
        return (await pending.ConfigureAwait(false), stopped || Token.IsCancellationRequested);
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

    public void RenewWork(ITimer timer)
    {
        var read = Work!;
        renewal = timer;
        withdrawn = read.Ended.Register(() => Post(new Input.Withdrawn(read.Receipt)));
    }

    public Read? EndWork()
    {
        var work = Work;
        withdrawn.Dispose();
        renewal?.Dispose();
        renewal = null;
        Work = null;
        return work;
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
        (Machine, Given, Driver, Budget) = (null, null, null, null);
    }

    /// <summary>The attempt's turn for a run has come.</summary>
    public void Admit(int attempt) => inbox.Writer.TryWrite(new Input.Admission(attempt, Given: true));

    public void Backoff(Input.Retry retry, TimeSpan span, TimeProvider clock) => _ = AfterAsync(retry, Task.Delay(span, clock, Token));

    async Task AfterAsync(object input, Task delay)
    {
        try
        {
            await delay.ConfigureAwait(false);
            inbox.Writer.TryWrite(input);
        }
        catch (OperationCanceledException) { }
    }

    public void Hold(Asked asked) => InHand = asked;

    /// <summary>The verb in hand, let go to be answered.</summary>
    public Asked? Answered()
    {
        var asked = InHand;
        InHand = null;
        return asked;
    }

    public void Open(RunPlan.Seed seed, IDriver driver, Card card)
    {
        Token.ThrowIfCancellationRequested();
        Current = new Running(this, seed, Machine!, driver, card);
    }

    /// <summary>What comes next: a verb, unless one is in hand, an admission, or what a run made.</summary>
    public async Task<object> Next()
    {
        while (true)
        {
            if (InHand is null && behind.TryDequeue(out var waited)) return waited;
            var next = deferred.TryDequeue(out var earlier) ? earlier : await inbox.Reader.ReadAsync(Token).ConfigureAwait(false);
            if (next is FromRun sent && sent.From != Current) continue;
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
            if (next is Asked asked && InHand is not null) behind.Enqueue(asked);
            else return next;
        }
    }

    /// <summary>What is still asked of the session at its life's end, the verb in hand first; nothing can be asked of it after.</summary>
    public IEnumerable<Asked> Left()
    {
        inbox.Writer.TryComplete();
        if (Answered() is { } held) yield return held;
        while (behind.TryDequeue(out var waited)) yield return waited;
        while (deferred.TryDequeue(out var next) || inbox.Reader.TryRead(out next))
            if (next is Asked asked) yield return asked;
            else if (next is Lookup ready) ready.TrySetResult(null);
    }

    public void Dispose()
    {
        EndWork();
        foreach (var left in Left()) left.Renewal.Dispose();
    }

    /// <summary>A run as the life holds it, by its number: the sink its reports come through, the calls made of it or for its acts and an interrupt's wait for its
    /// turn's end, each read as its own, so a report, a call's answer or failure, a wait run out or a cancel of a run gone never reaches another; what ran in
    /// its turn goes through the same inbox. Its calls and wait take a token cancelled once it is closed.</summary>
    public sealed class Running
    {
        readonly Life life;
        readonly CancellationTokenSource closed;
        readonly RunOpening opening;
        readonly Task launched;
        Task? closing;

        public Running(Life life, RunPlan.Seed seed, IMachine machine, IDriver driver, Card card)
        {
            this.life = life;
            closed = CancellationTokenSource.CreateLinkedTokenSource(life.Token);
            opening = new RunOpening(seed.Opened, Send);
            Card = card;
            launched = Task.Run(() => opening.StartAsync(seed, driver, machine, closed.Token));
        }

        public SessionFact.RunOpened Opened => opening.Opened;
        public Card Card { get; }
        public bool Closing => closing is not null;

        public void Detach() => opening.Detach();

        void Send(object what) => life.inbox.Writer.TryWrite(new FromRun(this, what));

        /// <summary>A call of the run's, which no one waits on: if it fails, as it is called or later, its failure is read as the run's.</summary>
        public void Call(Func<IRun, CancellationToken, Task> call) => Await(async ct =>
        {
            if (opening.Run is { } run) await call(run, ct).ConfigureAwait(false);
            return null;
        });

        /// <summary>A call for the run, which no one waits on: what it comes to, where it is something, is read as the run's next, and so is its failure, as
        /// it is called or later.</summary>
        public void Await(Func<CancellationToken, Task<object?>> call)
        {
            Task<object?> made;
            try { made = call(closed.Token); }
            catch (Exception e) { made = Task.FromException<object?>(e); }
            made.ContinueWith(c =>
            {
                if (c.IsFaulted) Send(c.Exception!.InnerException!);
                else if (c.IsCompletedSuccessfully && c.Result is { } came) life.inbox.Writer.TryWrite(came);
            }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        }

        public void Bound(object expiry, TimeSpan span, TimeProvider clock) =>
            _ = life.AfterAsync(new FromRun(this, expiry), Task.Delay(span, clock, closed.Token));

        public async Task CloseAsync(TimeSpan span, TimeProvider clock)
        {
            closing ??= EndAsync();
            try { await closing.WaitAsync(span, clock).ConfigureAwait(false); }
            catch (TimeoutException)
            {
                // EndAsync still owns the cancelled opening and any run it returns.
                _ = closing.ContinueWith(t => _ = t.Exception, CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
                throw;
            }
        }

        async Task EndAsync()
        {
            using (closed)
            {
                try { await closed.CancelAsync().ConfigureAwait(false); }
                finally
                {
                    await launched.ConfigureAwait(false);
                    if (opening.Run is { } run) await run.DisposeAsync().ConfigureAwait(false);
                }
            }
        }
    }

    public sealed record FromRun(Running From, object What);
    public sealed record Due(int Turn);
}

/// <summary>A verb the person asked, as its request was read.</summary>
sealed record Asked(Read Read, Verb Verb, ITimer Renewal);
