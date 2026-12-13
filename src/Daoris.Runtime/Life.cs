using System.Text;
using System.Threading.Channels;
using Daoris.Configuration;
using Daoris.Kernel;

namespace Daoris.Runtime;

/// <summary>A session's life while the runtime holds it, from its start to its end, its stops and resumes within: what comes to it, read in order (its verbs,
/// its turn for a run, and what its runs report), the verb in hand, what its attempt holds, and the token its runs' calls take, which the runtime's stop
/// cancels. It decides nothing: the machine does. One verb is in hand at a time; one that comes meanwhile waits behind it, in its order.</summary>
sealed class Life(CancellationToken stopping) : IDisposable
{
    readonly Channel<object> inbox = Channel.CreateUnbounded<object>();
    readonly Queue<Asked> behind = [];
    readonly CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(stopping);
    ITimer? renewing;

    public CancellationToken Token => stop.Token;

    /// <summary>The life itself, once it is under way.</summary>
    public Task Ended { get; set; } = Task.CompletedTask;

    /// <summary>The verb in hand, taken as it comes, before anything is carried out for it, its take renewed until it is answered.</summary>
    public Asked? InHand { get; private set; }

    /// <summary>The attempt's: the consumer it acts through, its cast, its harness and the driver of its provider.</summary>
    public Handle? Agent { get; set; }
    public Cast? Cast { get; set; }
    public Harness Harness { get; set; }
    public IDriver? Driver { get; set; }

    /// <summary>The session's run, while one is open or opening.</summary>
    public Running? Current { get; set; }

    /// <summary>A verb for the session; false once its life has ended.</summary>
    public bool Ask(Asked asked) => inbox.Writer.TryWrite(asked);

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

    public void Hold(Asked asked, ITimer renewal) => (InHand, renewing) = (asked, renewal);

    /// <summary>The verb in hand, let go to be answered, its renewal ended.</summary>
    public Asked? Answered()
    {
        var asked = InHand;
        renewing?.Dispose();
        (InHand, renewing) = (null, null);
        return asked;
    }

    /// <summary>A run opening, by its number, the session's from now on.</summary>
    public Running Open(int number) => Current = new Running(this, number);

    /// <summary>What comes next: a verb, unless one is in hand, an admission, or what a run made.</summary>
    public async Task<object> Next()
    {
        while (true)
        {
            if (InHand is null && behind.TryDequeue(out var waited)) return waited;
            var next = await inbox.Reader.ReadAsync(Token).ConfigureAwait(false);
            if (next is Asked asked && InHand is not null) behind.Enqueue(asked);
            else return next;
        }
    }

    /// <summary>What is still asked of the session at its life's end, the verb in hand first; nothing can be asked of it after.</summary>
    public IEnumerable<Asked> Left()
    {
        inbox.Writer.TryComplete();
        if (Answered() is { } held) yield return held;
        foreach (var waited in behind) yield return waited;
        while (inbox.Reader.TryRead(out var next))
            if (next is Asked asked) yield return asked;
    }

    public void Dispose()
    {
        renewing?.Dispose();
        stop.Dispose();
    }

    /// <summary>A run as the life holds it, by its number: the sink its reports come through, the calls made of it or for its acts and a stop's wait for its
    /// turn's end, each read as its own, so a report, a call's answer or failure, a wait run out or a cancel of a run gone never reaches another; what ran in
    /// its turn, kept for the turn's end; and the token its calls and its wait take, cancelled once it is closed.</summary>
    public sealed class Running(Life life, int number) : IRunSink
    {
        readonly CancellationTokenSource closed = CancellationTokenSource.CreateLinkedTokenSource(life.Token);
        readonly StringBuilder partial = new();

        public int Number => number;
        public Card Card { get; } = life.Driver!.Describe();
        public CancellationToken Token => closed.Token;
        public IRun? Run { get; set; }
        public Report.Ran? Ran { get; private set; }
        public string Partial => partial.ToString();

        public void Report(Report report)
        {
            if (report is Report.Ran ran) Ran = ran;
            else
            {
                if (report is Report.Partial p) partial.Append(p.Part);
                if (report is Report.Text) partial.Clear();
                life.inbox.Writer.TryWrite(new Reported(this, report));
            }
        }

        /// <summary>A turn about to start: nothing has run in it yet.</summary>
        public void Turning()
        {
            Ran = null;
            partial.Clear();
        }

        /// <summary>A call of the run's, which no one waits on: if it fails, as it is called or later, its failure is read as the run's.</summary>
        public void Call(Func<IRun, CancellationToken, Task> call) => Await(async ct =>
        {
            await call(Run!, ct).ConfigureAwait(false);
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
                if (c.IsFaulted) life.inbox.Writer.TryWrite(new Faulted(this, c.Exception!.InnerException!));
                else if (c.IsCompletedSuccessfully && c.Result is { } came) life.inbox.Writer.TryWrite(came);
            }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        }

        /// <summary>A stop's wait for the turn's end, bounded: once the span has passed on the clock, the run not closed first, it is read as run out.</summary>
        public void Bound(TimeSpan span, TimeProvider clock) => _ = life.AfterAsync(new Due(this), Task.Delay(span, clock, closed.Token));

        public async Task CloseAsync()
        {
            await closed.CancelAsync().ConfigureAwait(false);
            if (Run is { } run) await run.DisposeAsync().ConfigureAwait(false);
        }
    }

    public sealed record Reported(Running From, Report Report);

    public sealed record Faulted(Running From, Exception Error);

    public sealed record Due(Running From);
}

/// <summary>A verb the person asked, as its request was read.</summary>
sealed record Asked(Read Read, Verb Verb);
