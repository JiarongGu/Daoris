using System.Collections.Immutable;
using System.Text.Json;
using System.Threading.Channels;
using Daoris.Configuration;
using Daoris.Hal.Protocol;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Testing;
using Xunit;

namespace Daoris.Driver.Tests;

/// <summary>What every driver on the kit keeps to when the effort changes between turns (note 200), over a program that is asked for a level and says the one
/// it is at.</summary>
public sealed class EffortTests : IRunSink, IAsyncDisposable
{
    readonly CancellationToken ct = Patience.Token;
    readonly Channel<Report> reports = Channel.CreateUnbounded<Report>();
    readonly FakeClock clock = new();
    readonly FakeProcesses processes;
    readonly Captures.Machine machine;
    readonly List<string> asked = [];

    public EffortTests()
    {
        var files = new MemoryFiles();
        files.CreateFolder(Daoris.Hal.FilePath.Parse("/trip"));
        processes = new(files);
        machine = new(files, processes, new MemoryPaths(), clock);
    }

    void IRunSink.Report(Report report) => reports.Writer.TryWrite(report);
    async Task<T> Next<T>() where T : Report => Assert.IsType<T>(await reports.Reader.ReadAsync(ct));
    public ValueTask DisposeAsync() => machine.DisposeAsync();

    /// <summary>The program is at `low`. Each request for a level gets the next answer, and none once they are used up. `gone` ends it.</summary>
    async Task<IRun> Open(params string[] answers)
    {
        var left = new Queue<string>(answers);
        processes.Register("fifth", async (io, _) =>
        {
            using var reader = new StreamReader(io.Input);
            await using var writer = new StreamWriter(io.Output) { NewLine = "\n", AutoFlush = true };
            while (await reader.ReadLineAsync() is { } line)
            {
                if (line is "go" or "stop") await writer.WriteLineAsync("done");
                else if (line == "wait") continue;
                else
                {
                    asked.Add(line);
                    if (!left.TryDequeue(out var answer)) continue;
                    if (answer == "gone") return 3;
                    await writer.WriteLineAsync(answer);
                }
            }
            return 0;
        });
        var start = new RunStart("s", 1, new Cast("fifth", "m", "low"), OwnRules.Free, ImmutableSortedDictionary<string, RunDoor>.Empty, [], "", null, "/trip",
            ImmutableSortedDictionary<string, string>.Empty);
        var run = await StreamRun.StartAsync(machine, clock, (system, _) => Task.FromResult(new StreamRun.Prepared("fifth", [], "/trip", system.Start(start.Env),
            program => new Run(this, machine, program, clock))), ct).WaitAsync(ct);
        await Next<Report.Ready>();
        return run;
    }

    [Theory]
    [InlineData("low", "True", "")]
    [InlineData("high", "True", "high", "at high")]
    [InlineData("max", "False", "max", "at low")]
    [InlineData("max", "False", "max", "unknown")]
    [InlineData("max", "not today", "max", "refused not today")]
    [InlineData("max", "the program would run at high effort, not max", "max low", "at high", "at low")]
    public async Task Only_the_program_s_own_word_makes_a_change_and_otherwise_it_runs_on_as_it_was(string effort, string outcome, string sent, params string[] answers)
    {
        await using var run = await Open(answers);
        Assert.Equal(outcome, await Outcome(run, effort));
        Assert.Equal(sent, string.Join(' ', asked));
        await run.Turn(1, new(1, Entry.Brief, "go"), ct);
        Assert.Equal(1, (await Next<Report.TurnEnded>()).Turn);
    }

    [Theory]
    [InlineData("at high", "at high")]
    [InlineData("at high", "refused no")]
    [InlineData("gone")]
    public async Task A_program_left_at_a_level_nobody_asked_for_ends(params string[] answers)
    {
        await using var run = await Open(answers);
        await Assert.ThrowsAsync<IOException>(() => Set(run, "max"));
        await Next<Report.RunEnded>();
        await Assert.ThrowsAsync<InvalidOperationException>(() => Set(run, "low"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_answer_that_never_comes_ends_the_run_since_nobody_knows_its_level(bool cancelled)
    {
        await using var run = await Open();
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var due = clock.Now.AddSeconds(15);
        var setting = ((IEffortRun)run).SetEffort("high", cancel.Token);
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await run.Turn(1, new(1, Entry.Brief, "go"), ct));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Set(run, "max"));
        if (cancelled) cancel.Cancel();
        else
        {
            await clock.UntilWaiting(due, ct);
            clock.Now = due;
        }
        if (cancelled) await Assert.ThrowsAnyAsync<OperationCanceledException>(() => setting.WaitAsync(ct));
        else await Assert.ThrowsAsync<TimeoutException>(() => setting.WaitAsync(ct));
        Assert.Contains("effort", (await Next<Report.RunEnded>()).Reason);
    }

    [Fact]
    public async Task A_level_is_set_between_turns_only()
    {
        await using var run = await Open("at high");
        await run.Turn(1, new(1, Entry.Brief, "wait"), ct);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Set(run, "high"));
        await run.Interrupt(1, ct);
        await Next<Report.TurnEnded>();
        Assert.True(await Set(run, "high"));
    }

    Task<bool> Set(IRun run, string? effort) => ((IEffortRun)run).SetEffort(effort, ct).WaitAsync(ct);

    async Task<string> Outcome(IRun run, string? effort)
    {
        try { return (await Set(run, effort)).ToString(); }
        catch (InvalidOperationException refused) { return refused.Message; }
    }

    sealed class Run(IRunSink sink, IMachine machine, ProgramStarted program, TimeProvider clock) : StreamRun(sink, machine, program, clock, false)
    {
        int turn;
        protected override void Initialize() => Publish(new Report.Ready(null, Tree));
        protected override void Turn(int number, Entry input) { turn = number; Send(input.Text); }
        protected override void SetEffort(string? effort) => MoveEffort("low", effort, level => level == effort);
        protected override void PutEffort(string? level) => Send(level!);
        protected override void Read(string? line, string loss)
        {
            if (line is null) Lost(loss);
            else if (line == "done") Publish(new Report.TurnEnded(turn, "yielded"));
            else EffortAnswered(line.Split(' ', 2) switch
            {
                ["at", var level] => new(level), ["refused", var why] => new() { Refused = why }, _ => new() { Unknown = true },
            });
        }
        protected override void Result(ActId act, ActEnd end, string text) { }
        protected override void Interrupt(int? number) { if (number is not null) Send("stop"); }
        protected override void Say(int number, Entry message) { }
        protected override void Decide(ActId act, bool allow, string? reason) { }
    }
}
