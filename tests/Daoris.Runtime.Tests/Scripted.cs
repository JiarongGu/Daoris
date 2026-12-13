using System.Collections.Concurrent;

namespace Daoris.Runtime.Tests;

/// <summary>The scripted driver (note 41's tests), for its provider: a run reports it is ready at its open and its end when it closes. Each turn reports what
/// ran, then plays: its text streamed in two parts and completed, then, where it hands back, the hand-back, which waits for its result; then its end, yielded.
/// A stall given holds each turn after what ran, as a provider still at work does, and an interrupt of the running turn ends it there; it keeps the token of
/// the turn last called. Its card says whether it takes a message mid-turn; a message or an interrupt naming a turn that is not running does nothing. It
/// keeps what each run opened from and reported to, each turn's input and each message said to a running turn. Broken, its run first reports a text where it
/// is not ready, its turn throws, it is deaf to an interrupt, which ends nothing, or its say throws as it is called.</summary>
sealed class Scripted(string provider, Task? stall = null, string? breaks = null, bool handsBack = true, bool midTurn = false) : IDriver
{
    public const string Said = "it is built", Result = "built, and the checks pass", NotReady = "not ready", Throws = "turn throws", Fell = "the provider fell over",
        Deaf = "deaf to an interrupt", SayThrows = "say throws";

    public static readonly string[] Parts = [Said[..6], Said[6..]];

    /// <summary>What actually runs: its model and effort are the driver's, whatever the cast asked.</summary>
    public Report.Ran Ran { get; } = new(provider, "account", "model-that-ran", "high");

    public Card Describe() => new(provider, midTurn);

    readonly TaskCompletionSource turned = new(TaskCreationOptions.RunContinuationsAsynchronously), interrupted = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>A turn was called, and the token it was given; an interrupt was called.</summary>
    public Task Turned => turned.Task;
    public Task Interrupted => interrupted.Task;
    public CancellationToken Token { get; private set; }

    public ConcurrentQueue<RunStart> Opened { get; } = new();
    public ConcurrentQueue<IRunSink> Sinks { get; } = new();
    public ConcurrentQueue<Entry> Inputs { get; } = new();
    public ConcurrentQueue<Entry> Heard { get; } = new();

    public Task<IRun> Open(RunStart start, IRunSink sink, CancellationToken ct)
    {
        Opened.Enqueue(start);
        Sinks.Enqueue(sink);
        sink.Report(breaks == NotReady ? new Report.Text(Said) : new Report.Ready("mark"));
        Report[] turn = [.. Parts.Select(p => new Report.Partial(p)), new Report.Text(Said),
            .. handsBack ? [new Report.ActProposed("act-1", Session.HandBack, Result)] : Array.Empty<Report>()];
        return Task.FromResult<IRun>(new Run(this, turn, sink, stall, breaks));
    }

    sealed class Run(Scripted driver, Report[] turn, IRunSink sink, Task? stall, string? breaks) : IRun
    {
        int next, running;
        CancellationTokenSource? interrupt;

        public async Task Turn(int number, Entry input, CancellationToken ct)
        {
            driver.Inputs.Enqueue(input);
            driver.Token = ct;
            driver.turned.TrySetResult();
            if (breaks == Throws) throw new InvalidOperationException(Fell);
            running = number;
            sink.Report(driver.Ran);
            var interrupted = interrupt = new CancellationTokenSource();
            if (stall is not null)
                try { await stall.WaitAsync(interrupted.Token).WaitAsync(Patience.Token); }
                catch (OperationCanceledException) when (interrupted.IsCancellationRequested) { return; }
            next = 0;
            Play();
        }

        public Task Say(int number, Entry message, CancellationToken ct)
        {
            if (breaks == SayThrows) throw new InvalidOperationException(Fell);
            if (number == running) driver.Heard.Enqueue(message);
            return Task.CompletedTask;
        }

        public async Task Interrupt(int number, CancellationToken ct)
        {
            driver.interrupted.TrySetResult();
            if (breaks == Deaf || number != running) return;
            await interrupt!.CancelAsync();
            End("interrupted");
        }

        public Task Result(string act, ActEnd end, string text, CancellationToken ct)
        {
            Play();
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            sink.Report(new Report.RunEnded("closed"));
            return ValueTask.CompletedTask;
        }

        /// <summary>The turn's reports up to the next act proposed, or to its end.</summary>
        void Play()
        {
            while (next < turn.Length)
            {
                sink.Report(turn[next]);
                if (turn[next++] is Report.ActProposed) return;
            }
            End("yielded");
        }

        void End(string reason)
        {
            running = 0;
            sink.Report(new Report.TurnEnded(reason));
        }
    }
}
