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

    protected ITree Start(string script, params string[] more)
    {
        var (processes, stub, folder, environment) = Open();
        var started = processes.Start(new StartSpec(stub, [script, .. more], environment, folder));
        return Assert.IsType<StartResult.Started>(started).Tree;
    }

    static async Task<string?> Line(Stream stream)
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

    static ITree Started(StartResult result) => Assert.IsType<StartResult.Started>(result).Tree;

    [Fact]
    public async Task Killing_a_group_ends_every_program_in_it_and_in_its_groups_and_nothing_outside_it()
    {
        var (processes, stub, folder, environment) = Open();
        StartSpec Spec(string script) => new(stub, [script], environment, folder);
        await using var group = processes.OpenGroup();
        await using var inner = group.OpenGroup();
        await using var mine = Started(group.Start(Spec("hang")));
        await using var helpers = Started(inner.Start(Spec("hang")));
        await using var outside = Started(processes.Start(Spec("hang")));
        group.Kill();
        Assert.Equal(ExitKind.Killed, (await mine.Exited.WaitAsync(Bound)).Kind);
        Assert.Equal(ExitKind.Killed, (await helpers.Exited.WaitAsync(Bound)).Kind);
        Assert.False(outside.Exited.IsCompleted);   // nothing ends it but its own kill, below
        outside.Kill();
        Assert.Equal(ExitKind.Killed, (await outside.Exited.WaitAsync(Bound)).Kind);
    }

    [Fact]
    public async Task A_program_in_a_group_ends_by_itself_as_any_other_and_the_group_starts_on()
    {
        var (processes, stub, folder, environment) = Open();
        await using var group = processes.OpenGroup();
        await using (var first = Started(group.Start(new StartSpec(stub, ["exit 3"], environment, folder))))
            Assert.Equal(new Exit(ExitKind.Finished, 3), await first.Exited.WaitAsync(Bound));
        await using var second = Started(group.Start(new StartSpec(stub, ["exit 4"], environment, folder)));
        Assert.Equal(new Exit(ExitKind.Finished, 4), await second.Exited.WaitAsync(Bound));
    }

    [Fact]
    public async Task Disposing_a_group_ends_what_runs_in_it_waits_for_it_and_refuses_what_comes_after()
    {
        var (processes, stub, folder, environment) = Open();
        var group = processes.OpenGroup();
        var inner = group.OpenGroup();
        var running = Started(inner.Start(new StartSpec(stub, ["hang"], environment, folder)));
        await group.DisposeAsync().AsTask().WaitAsync(Bound);
        Assert.True(running.Exited.IsCompleted);   // the disposal waited for it
        Assert.Equal(ExitKind.Killed, (await running.Exited).Kind);
        var late = group.Start(new StartSpec(stub, ["exit 0"], environment, folder));
        var lateInner = inner.Start(new StartSpec(stub, ["exit 0"], environment, folder));
        Assert.Equal(StartFailure.GroupEnded, Assert.IsType<StartResult.NotStarted>(late).Why);
        Assert.Equal(StartFailure.GroupEnded, Assert.IsType<StartResult.NotStarted>(lateInner).Why);
        await group.DisposeAsync();   // again: nothing more
    }

    [Fact]
    public async Task A_program_that_ends_by_itself_says_its_code()
    {
        await using var tree = Start("exit 7");
        Assert.Equal(new Exit(ExitKind.Finished, 7), await tree.Exited.WaitAsync(Bound));
    }

    [Fact]
    public async Task Output_arrives_as_it_comes_and_input_reaches_the_program_while_it_runs()
    {
        await using var tree = Start("print hello; readline; exit 0");
        Assert.Equal("hello", await Line(tree.Output));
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
        Assert.Equal(new string?[] { "a", "b" }, new[] { await Line(tree.Output), await Line(tree.Output) });
        Assert.Null(await Line(tree.Output));
        Assert.Equal(new Exit(ExitKind.Finished, 3), await tree.Exited.WaitAsync(Bound));
    }

    [Fact]
    public async Task The_error_stream_is_apart_from_the_output()
    {
        await using var tree = Start("eprint oops; print fine; exit 0");
        Assert.Equal("fine", await Line(tree.Output));
        Assert.Equal("oops", await Line(tree.Error));
        await tree.Exited.WaitAsync(Bound);
    }

    [Fact]
    public async Task The_environment_is_exactly_the_one_given_and_nothing_of_the_hosts()
    {
        var (processes, stub, folder, environment) = Open();
        Assert.NotNull(Environment.GetEnvironmentVariable("PATH"));   // the host has one: a launcher that merged it in would show it
        var given = new Dictionary<string, string>(environment) { ["DAORIS_PROBE"] = "yes" };
        Assert.DoesNotContain(given.Keys, k => k.Equals("PATH", StringComparison.OrdinalIgnoreCase));
        var started = processes.Start(new StartSpec(stub, ["env DAORIS_PROBE; env PATH; exit 0"], given, folder));
        await using var tree = Assert.IsType<StartResult.Started>(started).Tree;
        Assert.Equal(new string?[] { "yes", "<absent>" }, new[] { await Line(tree.Output), await Line(tree.Output) });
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
    public async Task A_kill_after_the_program_ended_by_itself_changes_nothing()
    {
        await using var tree = Start("exit 4");
        Assert.Null(await Line(tree.Output));   // its output ended: the program has
        tree.Kill();
        Assert.Equal(new Exit(ExitKind.Finished, 4), await tree.Exited.WaitAsync(Bound));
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
    public async Task A_program_stuck_writing_output_nobody_reads_still_ends_when_killed()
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
    public async Task The_program_runs_in_the_folder_given()
    {
        var (_, _, folder, _) = Open();
        await using var tree = Start("cwd; exit 0");
        Assert.Equal(folder, FilePath.Parse((await Line(tree.Output))!));
        await tree.Exited.WaitAsync(Bound);
    }

    [Fact]
    public async Task Each_argument_reaches_the_program_unchanged()
    {
        string[] awkward = ["plain", "with space", "with \"quotes\"", @"trailing\", @"with space and trailing\", "", @"back\\slash \"" mix", "tab\there", "ünïcødé 漢字"];
        await using var tree = Start("args; exit 0", awkward);
        var heard = new List<string>();
        while (await Line(tree.Output) is { } line) heard.Add(JsonSerializer.Deserialize<string>(line)!);
        Assert.Equal(awkward, heard);
        await tree.Exited.WaitAsync(Bound);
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
