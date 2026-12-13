namespace Daoris.Runtime.Tests;

/// <summary>The scripted driver (note 41's tests), for its provider: a run reports it is ready at its open and its end when it closes, and plays one turn: what
/// ran, a text, then the hand-back, which waits for its result before the turn ends, yielded. A stall given holds each turn before it plays, as a provider
/// still at work does, and it keeps the token of the turn last called. Broken, its run first reports a text where it is not ready, or its turn throws.</summary>
sealed class Scripted(string provider, Task? stall = null, string? breaks = null) : IDriver
{
    public const string Said = "it is built", Result = "built, and the checks pass", NotReady = "not ready", Throws = "turn throws", Fell = "the provider fell over";

    /// <summary>What actually runs: its model and effort are the driver's, whatever the cast asked.</summary>
    public Report.Ran Ran { get; } = new(provider, "account", "model-that-ran", "high");

    public Card Describe() => new(provider);

    readonly TaskCompletionSource turned = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>A turn was called, and the token it was given.</summary>
    public Task Turned => turned.Task;
    public CancellationToken Token { get; private set; }

    public Task<IRun> Open(RunStart start, IRunSink sink, CancellationToken ct)
    {
        sink.Report(breaks == NotReady ? new Report.Text(Said) : new Report.Ready("mark"));
        return Task.FromResult<IRun>(new Run(this, [Ran, new Report.Text(Said), new Report.ActProposed("act-1", Session.HandBack, Result)], sink, stall, breaks));
    }

    sealed class Run(Scripted driver, Report[] turn, IRunSink sink, Task? stall, string? breaks) : IRun
    {
        int next;

        public async Task Turn(Entry input, CancellationToken ct)
        {
            driver.Token = ct;
            driver.turned.TrySetResult();
            if (breaks == Throws) throw new InvalidOperationException(Fell);
            if (stall is not null) await stall.WaitAsync(Patience.Token);
            Play();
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
            sink.Report(new Report.TurnEnded("yielded"));
        }
    }
}
