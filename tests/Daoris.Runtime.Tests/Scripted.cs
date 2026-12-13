using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Hal.Protocol;

namespace Daoris.Runtime.Tests;

/// <summary>The scripted driver (note 41's tests), for its provider: a run reports it is ready at its open and its end when it closes. Each turn reports what
/// ran, then plays: its text streamed in two parts and completed, then each act of the provider's own it is given, then, where it hands back, the hand-back,
/// which waits for its result; then its end, yielded. An act of its own that its card calls decided waits for its decision, and only one allowed happens; one
/// it only sees happens as it is proposed; either, once it happened, is reported done with its result. A stall given holds each turn after what ran, as a
/// provider still at work does, and an interrupt of the running turn ends it there.</summary>
sealed class Scripted(string provider, Task? stall = null, string? breaks = null, bool handsBack = true, bool midTurn = false, ActClass[]? acts = null,
    string output = Scripted.Output, bool restrictable = true, Action<RunStart, IRunSink>? opened = null, Task? launch = null,
    bool resumes = false, bool plain = false, string model = "model-that-ran", bool probe = false) : IDriver
{
    public const string Said = "it is built", Result = DriverContract.HandBackResult, Output = "it ran", NotReady = "not ready", Throws = "turn throws",
        Fell = "the provider fell over", Deaf = "deaf to an interrupt", SayThrows = "say throws", Defies = "acts after a refusal",
        Unfinished = "no outcome for the brief's own act", RefusesMark = "mark refused", Missed = "say not taken", Broken = "bad line then death";

    public static readonly string[] Parts = [Said[..6], Said[6..]];
    public const string CloseThrows = "close throws";
    public const string OpenThrows = "dies before open throws";
    public const string Late = "opens after cancellation";

    /// <summary>What actually runs: its model and effort are the driver's, whatever the cast asked.</summary>
    public Report.Ran Ran { get; } = new(provider, "account", model, "high");

    public Card Describe() => new(provider)
    {
        Models = [new(Ran.Model!, 200_000), new("asked", 32_000), new("model-asked", 16_000), new("small", 12)],
        Resumes = resumes, Seeding = plain ? Seeding.Plain : Seeding.Native,
        MidTurn = midTurn, Restrictable = restrictable, NativeRefusalReason = true,
        Catches = ImmutableDictionary.CreateRange(new Dictionary<ActClass, Catch>
        {
            [ActClass.Read] = Catch.Decided, [ActClass.Write] = Catch.Decided, [ActClass.Run] = Catch.Decided, [ActClass.Fetch] = Catch.Decided,
            [ActClass.Helper] = Catch.Unseen, [ActClass.Other] = Catch.Seen,
        }),
    };

    readonly TaskCompletionSource interrupted = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task Interrupted => interrupted.Task;
    public CancellationToken Opening { get; private set; }
    public ConcurrentQueue<RunStart> Starts { get; } = new();
    public IRunSink Current { get; private set; } = null!;
    public ConcurrentQueue<(Entry Input, CancellationToken Token)> Turns { get; } = new();
    public ConcurrentQueue<Entry> Heard { get; } = new();
    public ConcurrentQueue<ActId> Happened { get; } = new();
    public string? Refusal { get; private set; }
    public TaskCompletionSource Unsettled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Disposed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>An act of its own happened, and is reported done with its output.</summary>
    void Did(IRunSink sink, ActId act)
    {
        Happened.Enqueue(act);
        sink.Report(new Report.ActDone(act, output));
    }

    public async Task<IRun> Open(RunStart start, IRunSink sink, IMachine machine, CancellationToken ct)
    {
        Starts.Enqueue(start);
        Opening = ct;
        if (start.Mark is not null && breaks == RefusesMark) throw new MarkRefusedException();
        if (breaks == OpenThrows)
        {
            sink.Report(new Report.RunEnded("died", 12));
            throw new InvalidOperationException(Fell);
        }
        ProgramStarted? program = null;
        if (probe)
        {
            await machine.EnvironmentAsync(ct);
            program = (await machine.StartAsync("probe", [.. start.Doors.Keys], start.Folder, start.Env, ct)).Value!;
        }
        var run = new Run(this, start, sink, stall, breaks, machine, program);
        Current = run;
        try
        {
            opened?.Invoke(start, run);
            if (launch is not null) await launch.WaitAsync(breaks == Late ? Patience.Token : ct).WaitAsync(Patience.Token);
        }
        catch
        {
            program?.Streams?.Dispose();
            throw;
        }
        if (!run.Ended) sink.Report(breaks == NotReady ? new Report.Text(Said) : new Report.Ready(resumes ? "mark" : null, program?.Tree));
        return run;
    }

    IEnumerable<Report> Script(RunStart start, int turn)
    {
        foreach (var part in Parts) yield return new Report.Partial(part);
        yield return new Report.Text(Said, Tokens: 7);
        if (start.Harness == Harness.Full)
            foreach (var (index, of) in (acts ?? []).Index())
            {
                var id = new ActId(start.Run, turn, $"own-{index + 1}");
                if (Describe().Caught(of) == Catch.Unseen) Happened.Enqueue(id);
                else yield return new Report.ActProposed(id, of, null, $"{of} it");
            }
        if (handsBack && start.Doors.TryGetValue(Session.HandBack, out var door))
        {
            var arguments = JsonSerializer.SerializeToElement(new { result = Result });
            yield return new Report.ActProposed(new(start.Run, turn, "act-1"), ActClass.Door, Session.HandBack, door.ReadInput(arguments));
        }
    }

    sealed class Run(Scripted driver, RunStart start, IRunSink sink, Task? stall, string? breaks, IMachine machine, ProgramStarted? program) : IRun, IRunSink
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
            if (breaks == Broken)
            {
                Report(new Report.Malformed("{?"));
                Report(new Report.RunEnded(Fell));
                return;
            }
            var interrupted = interrupt = CancellationTokenSource.CreateLinkedTokenSource(ct);
            if (stall is not null)
                try { await stall.WaitAsync(interrupted.Token).WaitAsync(Patience.Token); }
                catch (OperationCanceledException) when (interrupted.IsCancellationRequested) { return; }
            turn = breaks == Unfinished && input.Kind != Entry.Brief ? [] : [.. driver.Script(start, number)];
            next = 0;
            Play();
        }

        public Task Say(int number, Entry message, CancellationToken ct)
        {
            if (breaks == SayThrows) throw new InvalidOperationException(Fell);
            if (number == running && breaks != Missed)
            {
                driver.Heard.Enqueue(message);
                sink.Report(new Report.SayTaken(message.N));
            }
            else sink.Report(new Report.SayNotTaken(message.N));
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
            if (act.Run != start.Run || act.Turn != running) return Task.CompletedTask;
            if (!allow) driver.Refusal = reason;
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
            if (act.Run == start.Run && act.Turn == running)
            {
                if (end == ActEnd.Refused) driver.Refusal = text;
                Play();
            }
            return Task.CompletedTask;
        }

        public async ValueTask DisposeAsync()
        {
            if (breaks == CloseThrows) throw new InvalidOperationException(Fell);
            using var streams = program?.Streams;
            int? exit = program is null ? null : await machine.EndedAsync(program.Tree, Patience.Token);
            driver.Disposed.TrySetResult();
            if (!Ended) Report(new Report.RunEnded("closed", exit));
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

public sealed class ScriptedContract : DriverContract, IMachine
{
    readonly TaskCompletionSource launched = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly List<IReadOnlyList<string>> launches = [];
    bool live;

    protected override Trial Arrange(Scene scene, ActClass? act)
    {
        var driver = new Scripted("scripted", scene == Scene.Interrupt ? new TaskCompletionSource().Task : null,
            scene switch { Scene.RefusedMark => Scripted.RefusesMark, Scene.Broken => Scripted.Broken, _ => null },
            midTurn: true, acts: act is { } own && own != ActClass.Door ? [own, own] : [], resumes: true, probe: true,
            launch: scene == Scene.Cancel ? new TaskCompletionSource().Task : null);
        return new(driver, this, () => launches.Single(), () => driver.Happened, () => driver.Refusal, () => launches.Count, launched.Task, () => live);
    }

    public Task<CallResult<FileEntry>> StatAsync(string path, CancellationToken ct) => throw new NotSupportedException();
    public Task<CallResult<IReadOnlyDictionary<string, string>>> EnvironmentAsync(CancellationToken ct) =>
        Task.FromResult(new CallResult<IReadOnlyDictionary<string, string>>(null, Value: ImmutableDictionary<string, string>.Empty));
    public Task<CallResult<ProgramStarted>> StartAsync(string program, IReadOnlyList<string> args, string folder,
        IReadOnlyDictionary<string, string> env, CancellationToken ct)
    {
        launches.Add(args);
        live = true;
        launched.TrySetResult();
        var started = new ProgramStarted("tree", 1) { Streams = new(Stream.Null, Stream.Null, Stream.Null, () => live = false) };
        return Task.FromResult(new CallResult<ProgramStarted>(null, Value: started));
    }
    public Task<CallResult> StopAsync(string tree, CancellationToken ct) => throw new NotSupportedException();
    public Task<int> EndedAsync(string tree, CancellationToken ct) => Task.FromResult(0);
    public Task<CallResult> KillAsync(string tree, CancellationToken ct) => throw new NotSupportedException();
}
