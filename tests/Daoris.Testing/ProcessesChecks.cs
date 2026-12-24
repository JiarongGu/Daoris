using System.Text;
using System.Text.Json;
using Daoris.Hal;
using Xunit;

namespace Daoris.Testing;

/// <summary>The processes contract, written once: the stand-in's tests and each system's derive it. Every program here is the
/// behaviour stub (<see cref="Behaviour"/>), the same script language in memory and as a real program.</summary>
public abstract class ProcessesChecks
{
    static readonly TimeSpan Bound = TimeSpan.FromSeconds(20);   // a hang fails here rather than holding the run

    /// <summary>The implementation under test, how a start names the stub, a folder that exists, and the least environment
    /// the stub needs to run on this system.</summary>
    protected abstract (IProcesses Processes, string Stub, FilePath Folder, IReadOnlyDictionary<string, string> Environment) Open();

    protected ITree Start(string script)
    {
        var (processes, spec) = Scripted();
        return Assert.IsType<StartResult.Started>(processes.Start(spec(script))).Tree;
    }

    /// <summary>The implementation under test, and the start of one stub script in its folder under its environment.</summary>
    (IProcesses Processes, Func<string, StartSpec> Spec) Scripted()
    {
        var (processes, stub, folder, environment) = Open();
        return (processes, script => new(stub, [script], environment, folder));
    }

    protected static async Task<string?> Line(Stream stream)
    {
        var bytes = new List<byte>();
        var one = new byte[1];
        while (await stream.ReadAsync(one).AsTask().WaitAsync(Bound) == 1)
        {
            if (one[0] == '\n') return Encoding.UTF8.GetString([.. bytes]).TrimEnd('\r');
            bytes.Add(one[0]);
        }
        return bytes.Count == 0 ? null : Encoding.UTF8.GetString([.. bytes]);
    }

    static async Task Send(Stream input, string text)
    {
        await input.WriteAsync(Encoding.UTF8.GetBytes(text)).AsTask().WaitAsync(Bound);
        await input.FlushAsync().WaitAsync(Bound);
    }

    static ITree Started(StartResult result)
    {
        if (result is StartResult.NotStarted refused) Assert.Fail($"not started: {refused.Why}, {refused.Detail}");
        return ((StartResult.Started)result).Tree;
    }

    /// <summary>An echoing program answers what it is sent: it still runs.</summary>
    static async Task Answers(ITree tree, string word)
    {
        await Send(tree.Input, word + "\n");
        Assert.Equal(word, await Line(tree.Output));
    }

    [Fact]
    public async Task A_group_s_end_kills_what_runs_in_it_waits_for_it_refuses_what_comes_after_and_touches_nothing_else()
    {
        var (processes, spec) = Scripted();
        var group = processes.OpenGroup();
        await using var beside = processes.OpenGroup();
        await using var first = Started(group.Start(spec("hang")));
        await using var second = Started(group.Start(spec("hang")));
        await using var other = Started(beside.Start(spec("echo")));
        await using var loose = Started(processes.Start(spec("echo")));
        await group.DisposeAsync().AsTask().WaitAsync(Bound);
        Assert.True(first.Exited.IsCompleted && second.Exited.IsCompleted);   // the end waited for both
        Assert.Equal((ExitKind.Killed, ExitKind.Killed), ((await first.Exited).Kind, (await second.Exited).Kind));
        Assert.Equal(StartFailure.GroupEnded, Assert.IsType<StartResult.NotStarted>(group.Start(spec("exit 0"))).Why);
        await group.DisposeAsync();   // again: nothing more
        await Answers(other, "still");
        await Answers(loose, "still");
    }

    const long Megabyte = 1 << 20;

    [Fact]
    public async Task A_group_measures_what_runs_and_what_ended_and_keeps_its_last_reading_after_its_end()
    {
        var (processes, spec) = Scripted();
        var group = processes.OpenGroup();
        Assert.Equal(default(Usage), group.Measure());   // nothing started yet
        await using (var done = Started(group.Start(spec("alloc 32; busy 200; exit 0"))))
            await done.Exited.WaitAsync(Bound);
        await using var live = Started(group.Start(spec("alloc 24; busy 100; print ready; hang")));
        Assert.Equal("ready", await Line(live.Output));
        var running = group.Measure();
        Assert.InRange(running.Memory, 24 * Megabyte, long.MaxValue);   // committed: what it holds, its runtime's own besides
        Assert.InRange(running.MemoryPeak, 32 * Megabyte, long.MaxValue);   // its ended program's
        Assert.InRange(running.Processor, TimeSpan.FromMilliseconds(300), TimeSpan.MaxValue);
        Assert.InRange(running.Processes, 1, int.MaxValue);
        await group.DisposeAsync().AsTask().WaitAsync(Bound);
        var ended = group.Measure();
        Assert.InRange(ended.Memory, 0, 16 * Megabyte);   // what they held went; the system keeps a remainder, about a MiB, more under load
        Assert.Equal(0, ended.Processes);
        Assert.InRange(ended.MemoryPeak, running.MemoryPeak, long.MaxValue);
        Assert.InRange(ended.Processor, running.Processor, TimeSpan.MaxValue);
        Assert.Equal(ended, group.Measure());
    }

    [Fact]
    public async Task A_program_that_takes_the_ask_ends_stopped_with_its_own_code()
    {
        await using var tree = Start("onbreak 42; print ready; hang");
        Assert.Equal("ready", await Line(tree.Output));   // it took the signal before the ask
        Assert.True(tree.RequestStop());
        Assert.Equal(new Exit(ExitKind.Stopped, 42), await tree.Exited.WaitAsync(Bound));
        Assert.Equal("break", await Line(tree.Output));
    }

    [Fact]
    public async Task A_program_that_ignores_the_ask_runs_on_shows_one_break_and_ends_killed_when_the_caller_kills()
    {
        await using var tree = Start("onbreak ignore; print ready; hang");
        Assert.Equal("ready", await Line(tree.Output));
        Assert.True(tree.RequestStop());
        Assert.Equal("break", await Line(tree.Output));
        Assert.True(tree.RequestStop());   // the one ask is out
        Assert.False(tree.Exited.IsCompleted);
        tree.Kill();
        Assert.False(tree.RequestStop());
        Assert.Equal(ExitKind.Killed, (await tree.Exited.WaitAsync(Bound)).Kind);
        Assert.Null(await Line(tree.Output));   // no second `break` before the end
    }

    [Fact]
    public async Task An_ask_after_the_program_ended_by_itself_changes_nothing()
    {
        await using var tree = Start("exit 7");
        Assert.Equal(new Exit(ExitKind.Finished, 7), await tree.Exited.WaitAsync(Bound));
        Assert.False(tree.RequestStop());
        Assert.Equal(new Exit(ExitKind.Finished, 7), await tree.Exited.WaitAsync(Bound));
    }

    [Fact]
    public async Task A_kill_after_the_program_ended_by_itself_changes_nothing()
    {
        await using var tree = Start("exit 4");
        Assert.Equal(new Exit(ExitKind.Finished, 4), await tree.Exited.WaitAsync(Bound));
        tree.Kill();
        Assert.Equal(new Exit(ExitKind.Finished, 4), await tree.Exited.WaitAsync(Bound));
    }

    [Fact]
    public async Task A_flush_after_the_program_read_what_was_written_and_ended_is_no_failure()
    {
        await using var tree = Start("readline; exit 0");
        await tree.Input.WriteAsync("x\n"u8.ToArray()).AsTask().WaitAsync(Bound);
        Assert.Equal("x", await Line(tree.Output));   // it read the line
        Assert.Equal(new Exit(ExitKind.Finished, 0), await tree.Exited.WaitAsync(Bound));
        await tree.Input.FlushAsync().WaitAsync(Bound);   // what was written was delivered: nothing is left to refuse
    }

    [Fact]
    public async Task Output_and_error_arrive_apart_as_they_come_and_input_reaches_the_program_while_it_runs()
    {
        await using var tree = Start("eprint oops; print hello; readline; exit 0");
        Assert.Equal("hello", await Line(tree.Output));   // apart from the error written first
        Assert.Equal("oops", await Line(tree.Error));
        await Send(tree.Input, "back\n");
        Assert.Equal("back", await Line(tree.Output));
        Assert.Equal(new Exit(ExitKind.Finished, 0), await tree.Exited.WaitAsync(Bound));
    }

    [Fact]
    public async Task Closing_the_input_ends_what_the_program_reads()
    {
        await using var tree = Start("echo; exit 3");
        await Send(tree.Input, "a\nb\n");
        tree.Input.Close();
        await Assert.ThrowsAsync<ObjectDisposedException>(() => tree.Input.WriteAsync(new byte[1]).AsTask());
        Assert.Equal(new string?[] { "a", "b" }, new[] { await Line(tree.Output), await Line(tree.Output) });
        Assert.Null(await Line(tree.Output));
        Assert.Equal(new Exit(ExitKind.Finished, 3), await tree.Exited.WaitAsync(Bound));
    }

    [Fact]
    public async Task The_program_gets_the_arguments_the_environment_and_the_folder_given_and_nothing_of_the_hosts()
    {
        var (processes, stub, folder, environment) = Open();
        Assert.NotNull(Environment.GetEnvironmentVariable("PATH"));   // the host has one: a launcher that merged it in would show it
        var given = new Dictionary<string, string>(environment) { ["DAORIS_PROBE"] = "yes" };
        Assert.DoesNotContain(given.Keys, k => k.Equals("PATH", StringComparison.OrdinalIgnoreCase));
        string[] awkward = ["plain", "with space", "with \"quotes\"", @"trailing\", @"with space and trailing\", "", @"back\\slash \"" mix", "tab\there", "ünïcødé 漢字"];
        var started = processes.Start(new StartSpec(stub, ["env DAORIS_PROBE; env PATH; cwd; args; exit 0", .. awkward], given, folder));
        await using var tree = Assert.IsType<StartResult.Started>(started).Tree;
        Assert.Equal(new string?[] { "yes", "<absent>" }, new[] { await Line(tree.Output), await Line(tree.Output) });
        Assert.Equal(folder, FilePath.Parse((await Line(tree.Output))!));
        var heard = new List<string>();
        while (await Line(tree.Output) is { } line) heard.Add(JsonSerializer.Deserialize<string>(line)!);
        Assert.Equal(awkward, heard);
        await tree.Exited.WaitAsync(Bound);
    }

    [Fact]
    public void An_argument_or_variable_no_system_can_carry_never_starts_and_says_why()
    {
        var (processes, stub, folder, environment) = Open();
        StartResult With(string[] arguments, Dictionary<string, string> variables) => processes.Start(new StartSpec(stub, arguments, variables, folder));
        var nulArgument = With(["exit 0", "a\0b"], new(environment));
        var nulValue = With(["exit 0"], new(environment) { ["A"] = "1\0B=injected" });
        var equalsInName = With(["exit 0"], new(environment) { ["A=B"] = "1" });
        var emptyName = With(["exit 0"], new(environment) { [""] = "1" });
        Assert.All(new[] { nulArgument, nulValue, equalsInName, emptyName },
            r => Assert.Equal(StartFailure.Unrepresentable, Assert.IsType<StartResult.NotStarted>(r).Why));
    }

    [Fact]
    public async Task Output_written_before_the_end_stays_whole_to_read_after_it()
    {
        await using var tree = Start("bulk 50000; eprint done; exit 0");   // less than a pipe holds, so it ends unread
        var ended = await tree.Exited.WaitAsync(Bound);
        var all = new MemoryStream();
        await tree.Output.CopyToAsync(all).WaitAsync(Bound);
        Assert.Equal(new Exit(ExitKind.Finished, 0), ended);
        Assert.Equal(50000 + 1, all.Length);
        Assert.Equal("done", await Line(tree.Error));
    }

    [Fact]
    public async Task A_second_disposal_of_a_tree_ends_with_the_first()
    {
        var tree = Start("onbreak ignore; print ready; hang");
        Assert.Equal("ready", await Line(tree.Output));
        tree.RequestStop();   // on a system, a helper on its way, which a disposal ends
        var first = tree.DisposeAsync().AsTask();
        await tree.DisposeAsync().AsTask().WaitAsync(Bound);
        Assert.True(first.IsCompleted);   // the second returned once the tree was disposed
        await first;
    }

    [Fact]
    public async Task Disposing_twice_and_killing_after_disposing_change_nothing()
    {
        var tree = Start("hang");
        await tree.DisposeAsync().AsTask().WaitAsync(Bound);
        await tree.DisposeAsync().AsTask().WaitAsync(Bound);
        tree.Kill();
        Assert.Equal(ExitKind.Killed, (await tree.Exited).Kind);
    }

    [Fact]
    public async Task A_program_with_a_great_deal_of_output_nobody_reads_ends_when_killed()
    {
        await using var tree = Start("bulk 1000000; hang");
        tree.Kill();
        Assert.Equal(ExitKind.Killed, (await tree.Exited.WaitAsync(Bound)).Kind);
    }

    [Fact]
    public async Task Writing_to_a_program_that_ended_is_refused()
    {
        await using var tree = Start("exit 0");
        await tree.Exited.WaitAsync(Bound);
        await Assert.ThrowsAnyAsync<IOException>(() => Send(tree.Input, "too late\n"));
    }

    [Fact]
    public void A_program_that_is_nowhere_or_a_folder_that_is_not_there_never_starts_and_says_why()
    {
        var (processes, stub, folder, environment) = Open();
        var nowhere = processes.Start(new StartSpec("daoris-no-such-program", [], environment, folder));
        var noFolder = processes.Start(new StartSpec(stub, ["exit 0"], environment, folder / "not-there"));
        Assert.Equal(StartFailure.NotFound, Assert.IsType<StartResult.NotStarted>(nowhere).Why);
        Assert.Equal(StartFailure.NoWorkingFolder, Assert.IsType<StartResult.NotStarted>(noFolder).Why);
    }

    [Fact]
    public async Task A_killed_program_ends_as_killed_and_its_output_ends()
    {
        await using var tree = Start("print up; hang");
        Assert.Equal("up", await Line(tree.Output));
        tree.Kill();
        Assert.Equal(ExitKind.Killed, (await tree.Exited.WaitAsync(Bound)).Kind);
        Assert.Null(await Line(tree.Output));
    }
}
