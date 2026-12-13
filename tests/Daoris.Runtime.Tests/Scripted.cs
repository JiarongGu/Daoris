using System.Collections.Concurrent;
using System.Collections.Immutable;

namespace Daoris.Runtime.Tests;

/// <summary>The scripted driver (note 41's tests), for its provider: a run reports it is ready at its open and its end when it closes. Each turn reports what
/// ran, then plays: its text streamed in two parts and completed, then each act of the provider's own it is given, then, where it hands back, the hand-back,
/// which waits for its result; then its end, yielded. An act of its own that its card calls decided waits for its decision, and only one allowed happens; one
/// it only sees happens as it is proposed; either, once it happened, is reported done with its result. A stall given holds each turn after what ran, as a
/// provider still at work does, and an interrupt of the running turn ends it there; it keeps the token of the turn last called. Its card fills every field,
/// saying whether it takes a message mid-turn and whether it can be restricted; a message, an interrupt or a decision naming a turn that is not running does
/// nothing. It keeps what each run opened from and reported to, each turn's input, each message said to a running turn and each act that happened. Broken,
/// its run first reports a text where it is not ready, its turn throws, it is deaf to an interrupt, which ends nothing, or its say throws as it is called.
/// </summary>
sealed class Scripted(string provider, Task? stall = null, string? breaks = null, bool handsBack = true, bool midTurn = false, ActClass[]? acts = null,
    string output = Scripted.Output, bool restrictable = true) : IDriver
{
    public const string Said = "it is built", Result = "built, and the checks pass", Output = "it ran", NotReady = "not ready", Throws = "turn throws",
        Fell = "the provider fell over", Deaf = "deaf to an interrupt", SayThrows = "say throws", Defies = "acts after a refusal";

    public static readonly string[] Parts = [Said[..6], Said[6..]];

    /// <summary>What actually runs: its model and effort are the driver's, whatever the cast asked.</summary>
    public Report.Ran Ran { get; } = new(provider, "account", "model-that-ran", "high");

    public Card Describe() => new(provider)
    {
        Models = [new Model(Ran.Model!, 200_000, [Ran.Effort!])], Seeding = Seeding.Plain, MidTurn = midTurn, CompactionOff = true, Restrictable = restrictable,
        Catches = ImmutableDictionary.CreateRange(new Dictionary<ActClass, Catch>
        {
            [ActClass.Read] = Catch.Decided, [ActClass.Write] = Catch.Decided, [ActClass.Run] = Catch.Decided, [ActClass.Fetch] = Catch.Decided,
            [ActClass.Helper] = Catch.Unseen, [ActClass.Other] = Catch.Seen,
        }),
    };

    readonly TaskCompletionSource turned = new(TaskCreationOptions.RunContinuationsAsynchronously), interrupted = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>A turn was called, and the token it was given; an interrupt was called.</summary>
    public Task Turned => turned.Task;
    public Task Interrupted => interrupted.Task;
    public CancellationToken Token { get; private set; }

    public ConcurrentQueue<RunStart> Opened { get; } = new();
    public ConcurrentQueue<IRunSink> Sinks { get; } = new();
    public ConcurrentQueue<Entry> Inputs { get; } = new();
    public ConcurrentQueue<Entry> Heard { get; } = new();
    public ConcurrentQueue<ActId> Happened { get; } = new();

    /// <summary>An act of its own happened, and is reported done with its output.</summary>
    void Did(IRunSink sink, ActId act)
    {
        Happened.Enqueue(act);
        sink.Report(new Report.ActDone(act, output));
    }

    public Task<IRun> Open(RunStart start, IRunSink sink, CancellationToken ct)
    {
        Opened.Enqueue(start);
        Sinks.Enqueue(sink);
        sink.Report(breaks == NotReady ? new Report.Text(Said) : new Report.Ready("mark"));
        return Task.FromResult<IRun>(new Run(this, start.Run, sink, stall, breaks));
    }

    Report[] Script(int run, int turn) => [.. Parts.Select(p => new Report.Partial(p)), new Report.Text(Said),
        .. (acts ?? []).Select((c, i) => new Report.ActProposed(new(run, turn, $"own-{i + 1}"), c, null, $"{c} it")),
        .. handsBack ? [new Report.ActProposed(new(run, turn, "act-1"), ActClass.Door, Session.HandBack, Result)] : Array.Empty<Report>()];

    sealed class Run(Scripted driver, int run, IRunSink sink, Task? stall, string? breaks) : IRun
    {
        Report[] turn = [];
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
            turn = driver.Script(run, number);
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

        public Task Decide(ActId act, bool allow, string? reason, CancellationToken ct)
        {
            if (act.Run != run || act.Turn != running) return Task.CompletedTask;
            if (allow || breaks == Defies) driver.Did(sink, act);
            Play();
            return Task.CompletedTask;
        }

        public Task Result(ActId act, ActEnd end, string text, CancellationToken ct)
        {
            if (act.Run == run && act.Turn == running) Play();
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            sink.Report(new Report.RunEnded("closed"));
            return ValueTask.CompletedTask;
        }

        /// <summary>The turn's reports up to the next act proposed that waits, a door's or one its card calls decided, or to its end; an act it only sees
        /// happens as it is proposed.</summary>
        void Play()
        {
            while (next < turn.Length)
            {
                sink.Report(turn[next]);
                if (turn[next++] is not Report.ActProposed act) continue;
                if (driver.Describe().Caught(act.Class) == Catch.Decided) return;
                driver.Did(sink, act.Act);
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
