using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Hal.Protocol;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime.Tests;

/// <summary>The scripted driver (note 41's tests), for its provider: a run reports it is ready at its open and its end when it closes. Each turn reports what
/// ran, then plays: its text streamed in two parts and completed, then each act of the provider's own it is given, then, where it hands back, the hand-back,
/// which waits for its result; then its end, yielded. An act of its own that its card calls decided waits for its decision, and only one allowed happens; one
/// it only sees happens as it is proposed; either, once it happened, is reported done with its result. A stall given holds each turn after what ran, as a
/// provider still at work does, and an interrupt of the running turn ends it there. So does the result of a door call a test proposes in it: a turn that makes
/// several is given them as <see cref="Tools"/>, since a second one proposed by hand would race its end.</summary>
sealed class Scripted(string provider, Task? stall = null, string? breaks = null, bool handsBack = true, bool midTurn = false, ActClass[]? acts = null,
    string output = Scripted.Output, bool restrictable = true, Action<RunStart, IRunSink>? opened = null, Task? launch = null,
    bool resumes = false, bool plain = false, string model = "model-that-ran", bool probe = false, bool deliversReason = true) : IDriver
{
    public const string Said = "it is built", Result = DriverContract.HandBackResult, Output = "it ran", NotReady = "not ready", Throws = "turn throws",
        Fell = "the provider fell over", Deaf = "deaf to an interrupt", SayThrows = "say throws", Defies = "acts after a refusal",
        Unfinished = "no outcome for the brief's own act", RefusesMark = "mark refused", Missed = "say not taken", Broken = "bad line then death";

    public static readonly string[] Parts = [Said[..6], Said[6..]];

    // Resolve a batch from the words the agent saw, without looking at the files on the record.
    public static string ListedFile(string words, string name, string version)
    {
        var lines = words.Split('\n');
        var directory = lines.Single(line => line.StartsWith("[Files under ", StringComparison.Ordinal))[13..^1];
        var file = lines.Single(line => line.StartsWith("[" + version, StringComparison.Ordinal)
            && (line.EndsWith("/" + name, StringComparison.Ordinal) || line.EndsWith("] " + name, StringComparison.Ordinal)
                || line.Contains("[file " + name + "] ", StringComparison.Ordinal)));
        return directory + file[(file.LastIndexOf("] ", StringComparison.Ordinal) + 2)..];
    }
    public const string CloseThrows = "close throws";
    public const string NoExit = "exit unconfirmed";
    public const string NoYield = "stalled after hand-back";
    /// <summary>As Claude Code does after hand-back: no yield, then a turn still open at the close ends interrupted and the program exits 1.</summary>
    public const string FailsWhenClosed = "fails when closed mid-turn";
    public const string OpenThrows = "dies before open throws";
    public const string Late = "opens after cancellation";

    /// <summary>What actually runs: its model and effort are the driver's, whatever the cast asked.</summary>
    public Report.Ran Ran { get; } = new(0, provider, null, model, "high");
    public AccountAccess? Accounts { get; init; }

    public Card Describe() => new(provider)
    {
        Models = [.. new Model[] { new("asked", 32_000, Ran.Model), new("model-asked", 16_000), new("small", 12), new(Ran.Model!, 200_000) }
            .DistinctBy(m => m.Name).OrderByDescending(m => m.Name == Ran.Model)],
        Resumes = resumes, Seeding = plain ? Seeding.Plain : Seeding.Native,
        MidTurn = midTurn, DeliversRefusalReason = deliversReason, ReadOnly = restrictable ? [ActClass.Read] : [],
        Own = ImmutableDictionary.CreateRange(new Dictionary<ActClass, Hold>
        {
            [ActClass.Read] = Hold.Waits, [ActClass.Write] = Hold.Waits, [ActClass.Run] = Hold.Waits, [ActClass.Fetch] = Hold.Waits,
            [ActClass.Helper] = Hold.Absent, [ActClass.Other] = restrictable ? Hold.Omits : Hold.Loose,
        }),
    };

    readonly TaskCompletionSource interrupted = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task Interrupted => interrupted.Task;
    public CancellationToken Opening { get; private set; }
    public ConcurrentQueue<RunStart> Starts { get; } = new();
    public Run Current { get; private set; } = null!;
    public ConcurrentQueue<(Entry Input, CancellationToken Token)> Turns { get; } = new();
    public ConcurrentQueue<Entry> Heard { get; } = new();
    public ConcurrentQueue<ActId> Happened { get; } = new();
    public string? Refusal { get; private set; }
    /// <summary>What its tools answered it.</summary>
    public ConcurrentQueue<string> Results { get; } = new();
    public TaskCompletionSource Unsettled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Disposed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Closing { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Task? BeforeReady { get; set; } = launch;
    public Task? BeforeTurn { get; set; } = stall;
    public Func<string> HandBackText { get; set; } = () => Result;
    /// <summary>What a turn of this session says, where it is not <see cref="Said"/>.</summary>
    public Func<RunStart, int, string>? Saying { get; set; }
    public (string Name, object Arguments)[] Tools { get; set; } = [];
    public Task? BeforeDispose { get; set; }
    public Func<Task>? Interrupting { get; set; }
    public Action<Entry>? Offering { get; set; }
    /// <summary>What a waiting run answers where it is asked for another effort. Without this it cannot change one in place (note 199).</summary>
    public Func<string?, CancellationToken, Task<bool>>? Adjusting { get; set; }
    /// <summary>The efforts its waiting runs were asked for.</summary>
    public ConcurrentQueue<string?> Efforts { get; } = new();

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
            program = (await machine.StartAsync("probe", [.. start.Doors.Keys], start.Folder, start.Env, default, ct)).Value!;
        }
        var run = new Run(this, start, sink, BeforeTurn, breaks, machine, program);
        Current = run;
        try
        {
            opened?.Invoke(start, run);
            if (BeforeReady is { } wait) await wait.WaitAsync(breaks == Late ? Patience.Token : ct).WaitAsync(Patience.Token);
        }
        catch
        {
            program?.Streams?.Dispose();
            throw;
        }
        if (!run.Ended) sink.Report(breaks == NotReady ? new Report.Text(1, Said) : new Report.Ready(resumes ? "mark" : null, program?.Tree));
        return run;
    }

    IEnumerable<Report> Script(RunStart start, int turn)
    {
        var said = Saying?.Invoke(start, turn);
        foreach (var part in said is null ? Parts : [said]) yield return new Report.Partial(turn, part);
        yield return new Report.Text(turn, said ?? Said, Tokens: 7);
        if (start.Own != OwnRules.None)
            foreach (var (index, of) in (acts ?? []).Index())
            {
                var id = new ActId(start.Run, turn, $"own-{index + 1}");
                var hold = Describe().Own.GetValueOrDefault(of);
                if (hold == Hold.Absent || hold == Hold.Omits && start.Own[of] == Cell.Refused) continue;
                yield return new Report.ActProposed(id, of, null, $"{of} it") { NeedsDecision = hold == Hold.Waits, About = new(Deed.Other, $"{of} it") };
            }
        foreach (var (i, tool) in Tools.Index())
            yield return start.Doors[tool.Name].Propose(new(start.Run, turn, $"tool-{i}"), tool.Name, JsonSerializer.SerializeToElement(tool.Arguments));
        if (handsBack && start.Doors.TryGetValue(Session.HandBack, out var door))
        {
            var arguments = JsonSerializer.SerializeToElement(new { result = HandBackText() });
            yield return door.Propose(new(start.Run, turn, "act-1"), Session.HandBack, arguments);
        }
    }

    public sealed class Run(Scripted driver, RunStart start, IRunSink sink, Task? stall, string? breaks, IMachine machine, ProgramStarted? program)
        : IRun, IEffortRun, IRunSink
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
            sink.Report(driver.Ran with { Turn = number, Account = start.Cast.Account });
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
                if (driver.Offering is { } offer) offer(message);
                else sink.Report(new Report.SayTaken(message.N));
            }
            else sink.Report(new Report.SayNotTaken(message.N));
            return Task.CompletedTask;
        }

        public async Task Interrupt(int number, CancellationToken ct)
        {
            driver.interrupted.TrySetResult();
            if (driver.Interrupting is { } interrupting) await interrupting().WaitAsync(Patience.Token);
            if (breaks == Deaf || number != running) return;
            await interrupt!.CancelAsync();
            End("interrupted");
        }

        public Task<bool> SetEffort(string? effort, CancellationToken ct)
        {
            if (running != 0) throw new NotSupportedException("asked while a turn runs");
            driver.Efforts.Enqueue(effort);
            return driver.Adjusting?.Invoke(effort, ct) ?? Task.FromResult(false);
        }

        public Task Decide(ActId act, bool allow, string? reason, CancellationToken ct)
        {
            if (act.Run != start.Run || act.Turn != running) return Task.CompletedTask;
            if (!allow && driver.Describe().DeliversRefusalReason) driver.Refusal = reason;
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
                driver.Results.Enqueue(text);
                if (end == ActEnd.Refused) driver.Refusal = text;
                Play();
            }
            return Task.CompletedTask;
        }

        public async ValueTask DisposeAsync()
        {
            driver.Closing.TrySetResult();
            if (driver.BeforeDispose is { } wait) await wait.WaitAsync(Patience.Token);
            if (breaks == CloseThrows) throw new InvalidOperationException(Fell);
            using var streams = program?.Streams;
            int? exit = program is null ? 0 : await machine.EndedAsync(program.Tree, Patience.Token);
            driver.Disposed.TrySetResult();
            if (breaks == FailsWhenClosed && running != 0)
            {
                End("interrupted");
                exit = 1;
            }
            if (!Ended) Report(new Report.RunEnded("closed", breaks == NoExit ? null : exit));
        }

        /// <summary>The turn's reports up to the next act proposed that waits, a door's or one its card calls decided, or to its end; an act it only sees
        /// happens as it is proposed.</summary>
        void Play()
        {
            while (next < turn.Length)
            {
                sink.Report(turn[next]);
                if (turn[next++] is not Report.ActProposed act) continue;
                if (act.Door is not null || act.NeedsDecision) return;
                driver.Did(sink, act.Act);
            }
            if (breaks is not (NoYield or FailsWhenClosed)) End("yielded");
        }

        public void Text(string text, int? tokens = null) => Report(new Report.Text(running, text, tokens));
        public void Thought(string text, int? tokens = null) => Report(new Report.Thought(running, text, tokens));
        public void Fill(long tokens, int window, string? model = null) => Report(new Report.Fill(running, tokens, window, model ?? driver.Ran.Model!));
        public void End(string reason, string? detail = null, Outage? outage = null)
        {
            var end = new Report.TurnEnded(running, reason, detail) { Outage = outage };
            running = 0;
            sink.Report(end);
        }
    }
}
