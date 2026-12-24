using Daoris.Testing;
using Xunit;

namespace Daoris.Hal.Tests;

/// <summary>The time a program is given to end by itself, on a clock of the test's own.</summary>
public sealed class GraceTests
{
    static readonly TimeSpan Bound = TimeSpan.FromSeconds(20);
    static readonly Grace Both = new(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(3));
    readonly FakeClock clock = new();
    readonly TaskCompletionSource ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly TaskCompletionSource asked = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly TaskCompletionSource finish = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly FakeProcesses processes;

    public GraceTests()
    {
        var files = new MemoryFiles();
        files.CreateFolder(FilePath.Parse("C:/work"));
        processes = new(files) { Clock = clock };
    }

    /// <summary>It tells its input's end and the ask, and ends when the case says.</summary>
    ITree Start()
    {
        processes.Register("program", async (io, killed) =>
        {
            io.TakeStopSignal(() => { asked.SetResult(); return Task.CompletedTask; });
            await io.Input.CopyToAsync(Stream.Null, killed);
            ended.SetResult();
            await finish.Task.WaitAsync(killed);
            return 7;
        });
        return Assert.IsType<StartResult.Started>(processes.Start(new("program", [], new Dictionary<string, string>(), FilePath.Parse("C:/work")))).Tree;
    }

    async Task Waiting(TimeSpan due)
    {
        using var bound = new CancellationTokenSource(Bound);
        await clock.UntilWaiting(clock.Now + due, bound.Token);
    }

    [Fact]
    public async Task A_program_that_finishes_at_its_inputs_end_is_never_asked()
    {
        await using var tree = Start();
        var giving = Both.GiveAsync(tree, clock);
        await ended.Task.WaitAsync(Bound);
        await Waiting(Both.AfterInput);
        Assert.False(asked.Task.IsCompleted);   // its time after the input is its own
        finish.SetResult();
        await giving.WaitAsync(Bound);
        Assert.Equal(new Exit(ExitKind.Finished, 7), await tree.Exited);
    }

    [Fact]
    public async Task A_program_that_runs_on_is_asked_then_left_to_the_caller()
    {
        await using var tree = Start();
        var giving = Both.GiveAsync(tree, clock);
        await Waiting(Both.AfterInput);
        clock.Now += Both.AfterInput;
        await asked.Task.WaitAsync(Bound);
        await Waiting(Both.AfterAsk);
        Assert.False(giving.IsCompleted);
        clock.Now += Both.AfterAsk;
        await giving.WaitAsync(Bound);
        Assert.False(tree.Exited.IsCompleted);   // the kill is the caller's
    }

    [Fact]
    public async Task No_time_is_spent_on_an_ask_that_cannot_go_out_or_that_the_starter_never_wanted()
    {
        processes.Asks = false;   // no such signal on this system
        await using (var tree = Start())
            await new Grace(TimeSpan.Zero, TimeSpan.FromHours(1)).GiveAsync(tree, clock).WaitAsync(Bound);
        processes.Asks = true;
        await using (var tree = Start()) await default(Grace).GiveAsync(tree, clock).WaitAsync(Bound);
        Assert.False(asked.Task.IsCompleted);
    }
}
