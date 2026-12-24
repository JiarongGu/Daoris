using System.Threading.Channels;
using Daoris.Admission;
using Daoris.Configuration;
using Daoris.Kernel;

namespace Daoris.Runtime;

/// <summary>A session's life while the runtime holds it, from its start to its end, its stops and resumes within: what comes to it, read in order (its verbs,
/// its turn for a run, and what its runs report), the verb in hand, what its attempt holds, and the token its runs' calls take, which the runtime's stop
/// cancels. It seeds the runs the machine asks it to open. One verb is in hand at a time, the others waiting behind it in order.</summary>
sealed class Life(CancellationToken stopping, Life? previous = null) : IDisposable
{
    readonly Channel<object> inbox = Channel.CreateUnbounded<object>();
    readonly LinkedList<object> deferred = new();
    readonly CancellationTokenSource ended = CancellationTokenSource.CreateLinkedTokenSource(stopping);
    public CancellationToken Token => ended.Token;
    public void Cancel() => ended.Cancel();
    public void Seed(object first) => deferred.AddFirst(first);

    /// <summary>The life itself, once it is under way.</summary>
    public Task Ended { get; set; } = previous?.Ended ?? Task.CompletedTask;

    /// <summary>The verb in hand, taken before anything is carried out for it.</summary>
    public Asked? InHand { get; private set; }

    /// <summary>The attempt's consumer, givens with the cast in force, and driver.</summary>
    public Handle? Agent { get; set; } = previous?.Agent;
    public int Prepared { get; set; } = previous?.Prepared ?? 0;
    public Ticket? Place { get; set; }

    // A late grant can belong to a withdrawn question in this same attempt.
    sealed record Promotion(Ticket Ticket, Input Result);

    public Input.Admission Admission()
    {
        var place = Place!;
        var granted = place.Granted.IsCompletedSuccessfully;
        if (!granted) _ = AwaitGrant(place, Prepared);
        return new(Prepared, granted);
    }

    async Task AwaitGrant(Ticket place, int attempt)
    {
        try
        {
            await place.Granted.ConfigureAwait(false);
            Post(new Promotion(place, new Input.Admission(attempt, true)));
        }
        catch (OperationCanceledException) { Post(new Promotion(place, new Input.Failed("admission ended while waiting"))); }
    }

    public void Leave()
    {
        Place?.Dispose();
        Place = null;
    }
    public Task<Receipt?>? Reading { get; set; }
    public DirectReads Direct { get; } = previous?.Direct ?? new();
    public (Input.Park Timer, DateTimeOffset Due)? Park { get; set; }
    Input.Wake? paused;
    public Receipt? HeldWork { get; private set; }
    public Read? Work => HeldWork?.Read;
    public WorkTake Take => Work is null ? WorkTake.None : Work.Ended.IsCancellationRequested ? WorkTake.Lost
        : Work.Started ? WorkTake.Direct : WorkTake.Role;
    CancellationTokenRegistration withdrawn;
    public Given? Given { get; set; } = previous?.Given;
    public Given? Summary { get; set; }

    /// <summary>The last question on its way to each session it asks. The next one to the same session follows it.</summary>
    public Dictionary<string, Task> Asking { get; } = new(StringComparer.Ordinal);

    /// <summary>The files already put in the session's folder in this life, by where Daoris keeps them.</summary>
    public HashSet<string> Placed { get; } = new(StringComparer.Ordinal);
    public (IDriver? Driver, Card? Card) Provider { get; set; }

    /// <summary>The session's run, while one is open or opening.</summary>
    public Running? Current { get; private set; }

    public void Detach() => Current = null;

    public bool Post(object item) => inbox.Writer.TryWrite(item);

    // Notice a stop during preparation without overtaking earlier items. A stop that is taken back repeats the action, where there is one to repeat.
    public async Task<(T Result, bool Stopped)> PrepareAsync<T>(Do? action, Func<CancellationToken, Task<T>> open, bool atLimit = false)
    {
        bool Stops(object item) => item is Input.ParentEnded || item is Asked { Verb: Verb.Stop }
            && !(atLimit && deferred.TakeWhile(v => v != item).Any(v => v is Asked { Verb: Verb.ChangeLimit }));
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
        if (stop.IsCancellationRequested && deferred.FirstOrDefault(Stops) is Asked ask) ask.Interrupted = action;
        try { return (await pending.ConfigureAwait(false), stop.IsCancellationRequested); }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { return (default!, true); }
        finally { stop.Cancel(); }
    }

    public sealed record Attempt(Handle Agent, Given Given);
    public interface Lookup
    {
        bool Completed { get; }
        Task ResolveAsync(Life life, Session session);
        void Refuse();
    }

    public sealed class Lookup<T>(Func<Life, Session, Task<T>> resolve)
        : TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously), Lookup
    {
        public bool Completed => Task.IsCompleted;
        public async Task ResolveAsync(Life life, Session session) => TrySetResult(await resolve(life, session).ConfigureAwait(false));
        public void Refuse() => TrySetResult(default!);
    }

    public TerminalCommand? Command { get; set; }

    public async Task EndCommandAsync()
    {
        if (Command is not { } command) return;
        command.Cancel();
        await command.Ended.ConfigureAwait(false);
        Command = null;
    }

    Lookup? lookup;

    sealed record FromAttempt(Handle From, object What);

    public Input.Offer Offer(Receipt receipt)
    {
        HeldWork = receipt;
        var read = receipt.Read;
        withdrawn = read.Ended.Register(() => Post(new Input.Withdrawn(read.Receipt)));
        var from = read.Sender is { } sender ? Services.From(sender) : null;
        return new(read.Message.Message.Body, Work: new(read.Message.Seq, read.Group))
        {
            Files = RuntimeService.FilesOf(read.Message.Message),
            From = from?.StartsWith(Protocol.RuntimeProtocol.SessionPrefix, StringComparison.Ordinal) == true ? from : null,
        };
    }

    public void SeedRead(Receipt pending)
    {
        Reading = Task.FromResult<Receipt?>(pending);
        Seed(new FromAttempt(Agent!, pending));
    }

    /// <summary>What a notice to this attempt said, ahead of everything else and with nothing left to acknowledge.</summary>
    public void Repeat(object said) => Seed(new FromAttempt(Agent!, said));

    public void StartWork() => HeldWork = HeldWork! with { Read = Work! with { Started = true } };

    public void EndWork()
    {
        withdrawn.Dispose();
        HeldWork?.Renewal?.Dispose();
        HeldWork = null;
    }

    // A stop can interrupt a resume between attaching the consumer and committing its opening.
    public bool CanPull(Session s) => s.Idle && s.Attempt == Prepared && paused is null && Reading is null && Current?.Closing is null;

    public void Pull(Handle agent, Func<Handle, CancellationToken, Task<Receipt?>> read)
    {
        if (Direct.Take() is { } next) SeedRead(next);
        else _ = AwaitAsync(agent, Reading = read(agent, Token));
    }

    public void PausePull(TimeSpan span, TimeProvider clock) =>
        After(paused = new Input.Wake(), Task.Delay(span, clock, Token));

    public void ResumePull() => paused = null;

    public async Task AwaitAsync<T>(Handle agent, Task<T> pending)
    {
        try
        {
            if (await pending.ConfigureAwait(false) is { } item)
                Post(new FromAttempt(agent, item));
        }
        catch (Exception e) { Post(new FromAttempt(agent, new Input.Failed(e.Message))); }
    }

    public void Release()
    {
        EndWork();
        Direct.Release();
        Reading = null;
        paused = null;
        (Agent, Given, Summary, Provider) = (null, null, null, default);
    }

    FromRun? retryingNotice;

    public void After(object input, Task delay) =>
        _ = delay.ContinueWith(_ => Post(input), CancellationToken.None, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);

    public Verb Hold(Asked asked) => (InHand = asked).Verb;

    public void StartVerb() => InHand = InHand! with { Read = InHand.Read with { Started = true } };

    /// <summary>The verb in hand, let go to be answered.</summary>
    public void Answered(bool lost = false)
    {
        if (lost && InHand is { Read.Started: false, Interrupted: { } retry }) Seed(retry);
        InHand?.Renewal?.Dispose();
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
            Promotion or Input.Retry => closing,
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
            if (next is Asked ask) return Hold(ask);
            Token.ThrowIfCancellationRequested();
            // The timer posts the original item. Preparation may already have
            // buffered it, so release its place only when it is actually taken.
            if (ReferenceEquals(next, retryingNotice)) retryingNotice = null;
            // The run detaches its sink before posting proof. Settle receipts ahead of that fence.
            if (next is FromRun sent && (sent.From != Current || sent.From.Closing is not null
                && sent.What is not (Proved or SessionFact.RunWaiting or Report.SayTaken or Report.SayNotTaken))) continue;
            if (next is Input.Wake && !ReferenceEquals(next, paused)) continue;
            if (next is Input.Wake) ResumePull();
            if (next is Input.Withdrawn lost && lost.Receipt != Work?.Receipt) continue;
            if (next is Promotion promotion)
            {
                if (promotion.Ticket != Place) continue;
                return promotion.Result;
            }
            if (next is not FromAttempt attempt) return next;
            if (attempt.From == Agent) return attempt.What;
        }
    }

    /// <summary>What is still asked of the session at its life's end, the verb in hand first; nothing can be asked of it after.</summary>
    public Asked[] Left(Session? session = null, Life? replacement = null)
    {
        inbox.Writer.TryComplete();
        if (replacement is not null) (replacement.Place, Place) = (Place, null);
        if (lookup is { Completed: false }) deferred.AddFirst(lookup);
        if (InHand is { } held) deferred.AddFirst(held);
        while (inbox.Reader.TryRead(out var incoming)) deferred.AddLast(incoming);
        var left = new List<Asked>();
        foreach (var item in deferred)
            if (item is Asked ask && (replacement is null || session?.Accepted(ask.Read.Message) == true)) left.Add(ask);
            else if (replacement is not null && item is Lookup or Asked)
                replacement.Post(item is Asked verb ? verb with { Interrupted = null } : item);
            else if (item is Lookup pending) pending.Refuse();
        return [.. left];
    }

    public void Dispose()
    {
        Leave();
        withdrawn.Dispose();
        if (Work is not { Started: true }) HeldWork?.Renewal?.Dispose();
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
        public Task? Closing { get; private set; }
        public Do.Close? Request { get; private set; }
        public RunPlan.Seed? Cold { get; private set; }
        public RunMachine Machine { get; }
        public Card Card { get; }
        public RunStart Start { get; }
        public bool ReadsSources { get; }

        public Running(Life life, RunPlan.Seed seed, IDriver driver, Card card, Func<Action<object>, RunMachine> machine)
        {
            this.life = life;
            (Card, Start, Opened) = (card, seed.Start, seed.Opened);
            ReadsSources = seed.Window.SourceDoor is not null;
            closed = CancellationTokenSource.CreateLinkedTokenSource(life.Token);
            Machine = machine(Send);
            opening = new RunOpening(seed.Opened, Send, Machine);
            launched = Task.Run(() => opening.StartAsync(seed, driver, closed.Token));
        }

        /// <summary>How it was opened, at the effort it has since taken in place.</summary>
        public SessionFact.RunOpened Opened { get; private set; }
        public void Adjusted(SessionFact.Moved move) => Opened = Opened.At(move);
        public Task<bool> SetEffort(string? effort, CancellationToken ct) => opening.Run is IEffortRun run ? run.SetEffort(effort, ct) : Task.FromResult(false);
        public CancellationToken Token => closed.Token;
        public Report.RunEnded? End => opening.End;

        void Send(object what) => life.Post(new FromRun(this, what));

        public void Retry(FromRun item, Task delay)
        {
            // A repeated notice must still precede proof already waiting in the list.
            if (item.What is SessionFact.RunWaiting) life.retryingNotice = item;
            life.After(item, delay);
        }

        // An interrupt can follow even if a driver returns a pending task.
        public void Call(Func<IRun, CancellationToken, Task> call) => _ = CallAsync(call);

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
                }, null, policy.Ending + Machine.Grace, Timeout.InfiniteTimeSpan);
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
    public sealed record OfferDue(int Entry);
    public sealed class SummaryDue() : TimeoutException("the summary timed out");
}

record Receipt(Read Read, ITimer? Renewal);
/// <summary>A verb as its request was read, with the preparation it interrupted in this inbox.</summary>
sealed record Asked(Read Read, Verb Verb, ITimer? Renewal) : Receipt(Read, Renewal)
{
    public Do? Interrupted { get; set; }
}
