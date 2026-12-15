using System.Threading.Channels;
using Daoris.Configuration;
using Daoris.Kernel;

namespace Daoris.Runtime;

/// <summary>A session's life while the runtime holds it, from its start to its end, its stops and resumes within: what comes to it, read in order (its verbs,
/// its turn for a run, and what its runs report), the verb in hand, what its attempt holds, and the token its runs' calls take, which the runtime's stop
/// cancels. It seeds the runs the machine asks it to open. One verb is in hand at a time, the others waiting behind it in order.</summary>
sealed class Life(CancellationToken stopping) : IDisposable
{
    readonly Channel<object> inbox = Channel.CreateUnbounded<object>();
    readonly LinkedList<object> deferred = new();
    readonly CancellationTokenSource ended = CancellationTokenSource.CreateLinkedTokenSource(stopping);
    public CancellationToken Token => ended.Token;
    public void Cancel() => ended.Cancel();
    public void Seed(object first) => deferred.AddFirst(first);

    /// <summary>The life itself, once it is under way.</summary>
    public Task Ended { get; set; } = Task.CompletedTask;

    /// <summary>The verb in hand, taken before anything is carried out for it.</summary>
    public Asked? InHand { get; private set; }

    /// <summary>The attempt's consumer, givens with the cast in force, and driver.</summary>
    public Handle? Agent { get; set; }
    public int Prepared { get; set; }
    public Task<Read?>? Reading { get; private set; }
    public ITimer? PendingRenewal { get; set; }
    public (Input.Park Timer, DateTimeOffset Due)? Park { get; set; }
    Input.Wake? paused;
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

    (long Receipt, Do Action)? preempted;

    // Notice a stop during preparation without overtaking earlier items.
    public async Task<(T Result, bool Stopped)> PrepareAsync<T>(Do action, Func<CancellationToken, Task<T>> open, bool atLimit = false)
    {
        var needsCast = false;
        bool Stops(object item)
        {
            if (item is Input.ParentEnded) return true;
            if (atLimit && item is Asked { Verb: Verb.ChangeLimit }) needsCast = true;
            if (needsCast || item is not Asked { Verb: Verb.Stop } ask) return false;
            preempted = (ask.Read.Receipt, action);
            return true;
        }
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

    Lookup? lookup;

    sealed record FromAttempt(Handle From, object What);

    public Input.Offer Offer(Read read, ITimer timer, bool returning = false)
    {
        if (returning)
        {
            PendingRenewal = timer;
            return new(read.Message.Message.Body);
        }
        Reading = null;
        PendingRenewal = null;
        Work = read;
        renewal = timer;
        withdrawn = read.Ended.Register(() => Post(new Input.Withdrawn(read.Receipt)));
        return new(read.Message.Message.Body, Work: new(read.Message.Seq, read.Group));
    }

    public void Inherit(Life previous, Session session, Read? pending)
    {
        (Agent, Given, Prepared) = (previous.Agent, previous.Given, previous.Prepared);
        if (previous.Work is { Started: true } work)
        {
            if (session.TakenQuestion is not null) Offer(work, previous.renewal!);
            else (pending, PendingRenewal) = (work, previous.renewal);
        }
        if (pending is { Started: true }) SeedRead(pending, PendingRenewal ?? previous.PendingRenewal);
    }

    public void SeedRead(Read read, ITimer? timer)
    {
        PendingRenewal = timer;
        Reading = Task.FromResult<Read?>(read);
        Seed(new FromAttempt(Agent!, read));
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
        Reading = agent.ReadAsync(Token);
        _ = AwaitAsync(agent, Reading);
    }

    public void PausePull(TimeSpan span, TimeProvider clock) =>
        After(paused = new Input.Wake(), Task.Delay(span, clock, Token));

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

    public void FinishRead()
    {
        PendingRenewal?.Dispose();
        PendingRenewal = null;
        Reading = null;
    }

    public void Release()
    {
        EndWork();
        FinishRead();
        paused = null;
        (Agent, Given, Summary, Provider, Budget) = (null, null, null, default, null);
    }

    FromRun? retryingNotice;

    public void After(object input, Task delay) =>
        _ = delay.ContinueWith(_ => Post(input), CancellationToken.None, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);

    public Verb Hold(Asked asked) => (InHand = asked).Verb;

    public void StartVerb() => InHand = InHand! with { Read = InHand.Read with { Started = true } };

    /// <summary>The verb in hand, let go to be answered.</summary>
    public void Answered(bool lost = false)
    {
        if (preempted is { } p && InHand?.Read is { } held && held.Receipt == p.Receipt)
        {
            preempted = null;
            if (lost && !held.Started) Seed(p.Action);
        }
        InHand?.Renewal.Dispose();
        InHand = null;
    }

    public void Open(RunPlan.Seed seed, IDriver driver, Card card, Func<Action<object>, RunMachine> machine)
    {
        Token.ThrowIfCancellationRequested();
        if (Current is not null) throw new InvalidOperationException("the previous run is still held");
        Current = new Running(this, seed, driver, card, machine);
    }

    // Take the oldest eligible item. A blocked verb holds later verbs, a notice
    // holds proof, and a closing run holds replacement. Other inputs can pass.
    public async Task<object> Next()
    {
        var closing = Current?.Closing is not null;
        var holdVerbs = InHand is not null;

        bool Blocked(object item) => item switch
        {
            FromRun { What: Proved } => retryingNotice is not null,
            Asked ask => holdVerbs |= closing && ask.Verb is Verb.Resume or Verb.Interrupt,
            Input.Admission or Input.Retry => closing,
            _ => false,
        };

        // Drop stale deliveries before handing the next input to the machine.
        while (true)
        {
            var node = deferred.First;
            while (node is not null && Blocked(node.Value)) node = node.Next;
            if (node is { Value: var next }) deferred.Remove(node);
            else
                while (Blocked(next = await inbox.Reader.ReadAsync(Token).ConfigureAwait(false)))
                    deferred.AddLast(next);
            lookup = next as Lookup;
            if (next is not Asked) Token.ThrowIfCancellationRequested();
            // The timer posts the original item. Preparation may already have
            // buffered it, so release its place only when it is actually taken.
            if (ReferenceEquals(next, retryingNotice)) retryingNotice = null;
            if (next is FromRun sent && (sent.From != Current || sent.From.Closing is not null && sent.What is not (Proved or SessionFact.RunWaiting))) continue;
            if (next is Input.Wake && !ReferenceEquals(next, paused)) continue;
            if (next is Input.Wake) ResumePull();
            if (next is Input.Withdrawn lost && lost.Receipt != Work?.Receipt) continue;
            if (next is FromAttempt attempt)
            {
                if (attempt.From != Agent) continue;
                next = attempt.What;
                if (next is Read { Request: false }) Reading = null;
            }
            return next;
        }
    }

    /// <summary>What is still asked of the session at its life's end, the verb in hand first; nothing can be asked of it after.</summary>
    public Asked[] Left(Session session, Life? replacement = null)
    {
        inbox.Writer.TryComplete();
        if (lookup is { Task.IsCompleted: false }) deferred.AddFirst(lookup);
        if (InHand is { } held) deferred.AddFirst(held);
        while (inbox.Reader.TryRead(out var incoming)) deferred.AddLast(incoming);
        var left = new List<Asked>();
        foreach (var item in deferred)
            if (item is Asked ask && (replacement is null || session.Accepted(ask.Read.Message))) left.Add(ask);
            else if (item is Lookup or Asked && replacement is not null) replacement.Post(item);
            else if (item is Lookup pending) pending.TrySetResult(null);
        return [.. left];
    }

    public void Dispose()
    {
        withdrawn.Dispose();
        if (Work is not { Started: true }) renewal?.Dispose();
        if (Reading is { IsCompletedSuccessfully: true, Result.Started: false }) PendingRenewal?.Dispose();
        ended.Dispose();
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
        Task dispatch = Task.CompletedTask;
        public Task? Closing { get; private set; }
        public Do.Close? Request { get; private set; }
        public RunPlan.Seed? Cold { get; private set; }
        public RunMachine Machine { get; }
        public Card Card { get; }

        public Running(Life life, RunPlan.Seed seed, IDriver driver, Card card, Func<Action<object>, RunMachine> machine)
        {
            this.life = life;
            Card = card;
            closed = CancellationTokenSource.CreateLinkedTokenSource(life.Token);
            Machine = machine(Send);
            opening = new RunOpening(seed.Opened, Send, Machine);
            launched = Task.Run(() => opening.StartAsync(seed, driver, closed.Token));
        }

        public SessionFact.RunOpened Opened => opening.Opened;
        public CancellationToken Token => closed.Token;
        public Report.RunEnded? End => opening.End;

        void Send(object what) => life.inbox.Writer.TryWrite(new FromRun(this, what));

        public void Retry(FromRun item, Task delay)
        {
            // A repeated notice must still precede proof already waiting in the list.
            if (item.What is SessionFact.RunWaiting) life.retryingNotice = item;
            life.After(item, delay);
        }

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
            life.After(new FromRun(this, expiry), Task.Delay(span, clock, closed.Token));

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

        public void Abandon()
        {
            Machine.Seal();
            opening.Detach();
            if (Closing is null) _ = Task.Run(EndAsync);
        }

        async Task FinishAsync(Policy policy, TimeProvider clock)
        {
            try
            {
                var until = life.Token;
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
                if (!until.IsCancellationRequested) await Machine.SettleAsync().ConfigureAwait(false);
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
    public sealed record FromRun(Running From, object What, DateTimeOffset? Deadline = null);
    public sealed record Due(int Turn);
    public sealed class SummaryDue() : TimeoutException("the summary timed out");
}

record Receipt(Read Read, ITimer Renewal);
sealed record Asked(Read Read, Verb Verb, ITimer Renewal) : Receipt(Read, Renewal);
