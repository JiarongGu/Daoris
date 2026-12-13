using System.Collections.Concurrent;
using System.Collections.Immutable;

namespace Daoris.Runtime.Tests;

/// <summary>The scripted driver (note 41's tests), for its provider: a run reports it is ready at its open and its end when it closes. Each turn reports what
/// ran, then plays: its text streamed in two parts and completed, then each act of the provider's own it is given, then, where it hands back, the hand-back,
/// which waits for its result; then its end, yielded. An act of its own that its card calls decided waits for its decision, and only one allowed happens; one
/// it only sees happens as it is proposed; either, once it happened, is reported done with its result. A stall given holds each turn after what ran, as a
/// provider still at work does, and an interrupt of the running turn ends it there.</summary>
sealed class Scripted(string provider, Task? stall = null, string? breaks = null, bool handsBack = true, bool midTurn = false, ActClass[]? acts = null,
    string output = Scripted.Output, bool restrictable = true, Action<RunStart, IRunSink>? opened = null, Task? launch = null,
    bool resumes = false, bool plain = false, string model = "model-that-ran") : IDriver
{
    public const string Said = "it is built", Result = "built, and the checks pass", Output = "it ran", NotReady = "not ready", Throws = "turn throws",
        Fell = "the provider fell over", Deaf = "deaf to an interrupt", SayThrows = "say throws", Defies = "acts after a refusal",
        Unfinished = "no outcome for the brief's own act", RefusesMark = "mark refused";

    public static readonly string[] Parts = [Said[..6], Said[6..]];

    /// <summary>What actually runs: its model and effort are the driver's, whatever the cast asked.</summary>
    public Report.Ran Ran { get; } = new(provider, "account", model, "high");

    public Card Describe() => new(provider)
    {
        Models = [new(Ran.Model!, 200_000), new("asked", 32_000), new("model-asked", 16_000), new("small", 12)],
        Resumes = resumes, Seeding = plain ? Seeding.Plain : Seeding.Native,
        MidTurn = midTurn, Restrictable = restrictable,
        Catches = ImmutableDictionary.CreateRange(new Dictionary<ActClass, Catch>
        {
            [ActClass.Read] = Catch.Decided, [ActClass.Write] = Catch.Decided, [ActClass.Run] = Catch.Decided, [ActClass.Fetch] = Catch.Decided,
            [ActClass.Helper] = Catch.Unseen, [ActClass.Other] = Catch.Seen,
        }),
    };

    readonly TaskCompletionSource interrupted = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task Interrupted => interrupted.Task;
    public ConcurrentQueue<RunStart> Starts { get; } = new();
    public IRunSink Current { get; private set; } = null!;
    public ConcurrentQueue<(Entry Input, CancellationToken Token)> Turns { get; } = new();
    public ConcurrentQueue<Entry> Heard { get; } = new();
    public ConcurrentQueue<ActId> Happened { get; } = new();
    public TaskCompletionSource Unsettled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>An act of its own happened, and is reported done with its output.</summary>
    void Did(IRunSink sink, ActId act)
    {
        Happened.Enqueue(act);
        sink.Report(new Report.ActDone(act, output));
    }

    public async Task<IRun> Open(RunStart start, IRunSink sink, CancellationToken ct)
    {
        Starts.Enqueue(start);
        if (start.Mark is not null && breaks == RefusesMark) throw new MarkRefusedException();
        var run = new Run(this, start.Run, sink, stall, breaks);
        Current = run;
        opened?.Invoke(start, run);
        if (launch is not null) await launch.WaitAsync(ct).WaitAsync(Patience.Token);
        if (!run.Ended) sink.Report(breaks == NotReady ? new Report.Text(Said) : new Report.Ready("mark"));
        return run;
    }

    Report[] Script(int run, int turn) => [.. Parts.Select(p => new Report.Partial(p)), new Report.Text(Said, Tokens: 7),
        .. (acts ?? []).Select((c, i) => new Report.ActProposed(new(run, turn, $"own-{i + 1}"), c, null, $"{c} it")),
        .. handsBack ? [new Report.ActProposed(new(run, turn, "act-1"), ActClass.Door, Session.HandBack, Result)] : Array.Empty<Report>()];

    sealed class Run(Scripted driver, int run, IRunSink sink, Task? stall, string? breaks) : IRun, IRunSink
    {
        Report[] turn = [];
        int next, running;
        CancellationTokenSource? interrupt;
        public bool Ended { get; private set; }

        public void Report(Report report)
        {
            if (report is Report.RunEnded) Ended = true;
            sink.Report(report);
        }

        public async Task Turn(int number, Entry input, CancellationToken ct)
        {
            driver.Turns.Enqueue((input, ct));
            if (breaks == Throws) throw new InvalidOperationException(Fell);
            running = number;
            sink.Report(driver.Ran);
            var interrupted = interrupt = CancellationTokenSource.CreateLinkedTokenSource(ct);
            if (stall is not null)
                try { await stall.WaitAsync(interrupted.Token).WaitAsync(Patience.Token); }
                catch (OperationCanceledException) when (interrupted.IsCancellationRequested) { return; }
            turn = breaks == Unfinished && input.Kind != Entry.Brief ? [] : driver.Script(run, number);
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
            if (allow && breaks == Unfinished)
            {
                driver.Happened.Enqueue(act);
                driver.Unsettled.TrySetResult();
                return Task.CompletedTask;
            }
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
            if (!Ended) Report(new Report.RunEnded("closed"));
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
