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

    static void Refused(StartResult result) => Assert.Equal(StartFailure.GroupEnded, Assert.IsType<StartResult.NotStarted>(result).Why);

    /// <summary>An echoing program answers what it is sent: it still runs.</summary>
    static async Task Answers(ITree tree, string word)
    {
        await Send(tree.Input, word + "\n");
        Assert.Equal(word, await Line(tree.Output));
    }

    [Fact]
    public async Task Killing_a_group_ends_every_program_in_it_and_in_its_groups_and_nothing_outside_it()
    {
        var (processes, stub, folder, environment) = Open();
        StartSpec Spec(string script) => new(stub, [script], environment, folder);
        await using var outer = processes.OpenGroup();
        await using var group = outer.OpenGroup();
        await using var inner = group.OpenGroup();
        await using var helper = Started(inner.Start(Spec("hang")));   // the first program of all three groups
        await using var mine = Started(group.Start(Spec("hang")));
        await using var around = Started(outer.Start(Spec("echo")));
        await using var loose = Started(processes.Start(Spec("echo")));
        group.Kill();
        Assert.Equal(ExitKind.Killed, (await helper.Exited.WaitAsync(Bound)).Kind);
        Assert.Equal(ExitKind.Killed, (await mine.Exited.WaitAsync(Bound)).Kind);
        await Answers(around, "still");   // the group's own outer group, and what started outside every group, run on
        await Answers(loose, "still");
    }

    [Fact]
    public async Task A_group_starts_on_at_once_after_a_kill_in_it_and_in_its_groups_and_its_programs_end_by_themselves()
    {
        var (processes, stub, folder, environment) = Open();
        StartSpec Spec(string script) => new(stub, [script], environment, folder);
        await using var group = processes.OpenGroup();
        await using var inner = group.OpenGroup();
        for (var round = 0; round < 10; round++)   // the system takes a moment to end what a kill ends: a start must not wait on it
        {
            List<ITree> running = [];
            for (var each = 0; each < 3; each++) running.AddRange([Started(group.Start(Spec("hang"))), Started(inner.Start(Spec("hang")))]);
            group.Kill();
            await using var next = Started(group.Start(Spec("exit 5")));
            await using var nextHelper = Started(inner.Start(Spec("exit 6")));
            Assert.Equal(new Exit(ExitKind.Finished, 5), await next.Exited.WaitAsync(Bound));
            Assert.Equal(new Exit(ExitKind.Finished, 6), await nextHelper.Exited.WaitAsync(Bound));
            foreach (var tree in running) await tree.DisposeAsync();
        }
    }

    [Fact]
    public async Task Disposing_a_group_ends_what_runs_in_it_waits_for_it_and_refuses_what_comes_after()
    {
        var (processes, stub, folder, environment) = Open();
        StartSpec Spec(string script) => new(stub, [script], environment, folder);
        var group = processes.OpenGroup();
        var inner = group.OpenGroup();
        var running = Started(inner.Start(Spec("hang")));
        await group.DisposeAsync().AsTask().WaitAsync(Bound);
        Assert.True(running.Exited.IsCompleted);   // the disposal waited for it
        Assert.Equal(ExitKind.Killed, (await running.Exited).Kind);
        Refused(group.Start(Spec("exit 0")));
        Refused(inner.Start(Spec("exit 0")));
        Refused(group.OpenGroup().Start(Spec("exit 0")));   // a group opened in it after
        await group.DisposeAsync();   // again: nothing more
        await running.DisposeAsync();
    }

    const long Megabyte = 1 << 20;

    static (long Memory, long Peak, TimeSpan Processor, int Processes) Used(Usage usage) => (usage.Memory, usage.MemoryPeak, usage.Processor, usage.Processes);

    [Fact]
    public async Task A_tree_measures_its_memory_processor_and_processes_and_keeps_its_peak_and_its_time_after_its_end()
    {
        await using var tree = Start("alloc 64; busy 300; print ready; hang");
        Assert.Equal("ready", await Line(tree.Output));
        var running = tree.Measure();
        Assert.InRange(running.Memory, 64 * Megabyte, long.MaxValue);   // committed: what it holds, its runtime's own besides
        Assert.InRange(running.MemoryPeak, running.Memory, long.MaxValue);
        Assert.InRange(running.Processor, TimeSpan.FromMilliseconds(300), TimeSpan.MaxValue);
        Assert.InRange(running.Processes, 1, int.MaxValue);
        tree.Kill();
        await tree.Exited.WaitAsync(Bound);
        var ended = tree.Measure();
        Assert.Equal(0, ended.Processes);
        Assert.InRange(ended.Memory, 0, Megabyte);   // what it held went; a remainder the system keeps while its output is open to read
        Assert.InRange(ended.MemoryPeak, 64 * Megabyte, long.MaxValue);
        Assert.InRange(ended.Processor, running.Processor, TimeSpan.MaxValue);
        Assert.InRange(ended.At, running.At, TimeSpan.MaxValue);
    }

    [Fact]
    public async Task A_group_counts_what_runs_and_what_ended_in_it_and_in_its_groups()
    {
        var (processes, stub, folder, environment) = Open();
        StartSpec Spec(string script) => new(stub, [script], environment, folder);
        await using var outer = processes.OpenGroup();
        await using var inner = outer.OpenGroup();
        Assert.Equal((0L, 0L, TimeSpan.Zero, 0), Used(outer.Measure()));   // nothing started yet
        await using (var done = Started(inner.Start(Spec("alloc 32; busy 200; exit 0"))))
            await done.Exited.WaitAsync(Bound);
        await using var live = Started(inner.Start(Spec("alloc 24; print ready; hang")));
        await using var mine = Started(outer.Start(Spec("alloc 16; print ready; hang")));
        Assert.Equal("ready", await Line(live.Output));
        Assert.Equal("ready", await Line(mine.Output));
        var (innerUse, outerUse) = (inner.Measure(), outer.Measure());
        Assert.InRange(innerUse.Memory, 24 * Megabyte, long.MaxValue);
        Assert.InRange(innerUse.Processes, 1, int.MaxValue);
        Assert.InRange(innerUse.MemoryPeak, 32 * Megabyte, long.MaxValue);   // its ended program's
        Assert.InRange(innerUse.Processor, TimeSpan.FromMilliseconds(200), TimeSpan.MaxValue);
        Assert.InRange(outerUse.Memory, innerUse.Memory + 16 * Megabyte - Megabyte, long.MaxValue);   // its own and its group's, live (less a remainder let go between)
        Assert.InRange(outerUse.Processes, innerUse.Processes + 1, int.MaxValue);
        Assert.InRange(outerUse.Processor, innerUse.Processor, TimeSpan.MaxValue);
    }

    /// <summary>Now on the system's clock, which both implementations read here.</summary>
    static TimeSpan Now() => TimeProvider.System.GetElapsedTime(0, TimeProvider.System.GetTimestamp());

    [Fact]
    public async Task A_group_and_a_tree_that_ended_keep_what_they_used_at_their_end()
    {
        var (processes, stub, folder, environment) = Open();
        var group = processes.OpenGroup();
        var running = Started(group.Start(new StartSpec(stub, ["alloc 16; busy 100; print ready; hang"], environment, folder)));
        Assert.Equal("ready", await Line(running.Output));
        await group.DisposeAsync().AsTask().WaitAsync(Bound);
        var ended = Now();
        var last = group.Measure();
        Assert.InRange(last.At, TimeSpan.Zero, ended);   // read at its end: one read when asked would come after the mark
        Assert.Equal(0, last.Processes);
        Assert.InRange(last.Memory, 0, Megabyte);   // its program's remainder, its tree not yet disposed
        Assert.InRange(last.MemoryPeak, 16 * Megabyte, long.MaxValue);
        Assert.InRange(last.Processor, TimeSpan.FromMilliseconds(100), TimeSpan.MaxValue);
        Assert.Equal(last, group.Measure());
        await running.DisposeAsync();
        var disposed = Now();
        var tree = running.Measure();
        Assert.InRange(tree.At, TimeSpan.Zero, disposed);
        Assert.Equal(0, tree.Processes);
        Assert.InRange(tree.Memory, 0, Megabyte);
        Assert.InRange(tree.MemoryPeak, 16 * Megabyte, long.MaxValue);
        Assert.InRange(tree.Processor, TimeSpan.FromMilliseconds(100), TimeSpan.MaxValue);
        Assert.Equal(tree, running.Measure());
    }

    [Fact]
    public async Task A_second_disposal_of_a_tree_ends_with_the_first()
    {
        var tree = Start("onbreak ignore; print ready; hang");
        Assert.Equal("ready", await Line(tree.Output));
        tree.RequestStop();
        tree.RequestStop();   // the signal: on a system, a helper on its way, which a disposal waits for
        var first = tree.DisposeAsync().AsTask();
        await tree.DisposeAsync().AsTask().WaitAsync(Bound);
        Assert.True(first.IsCompleted);   // the second returned once the tree was disposed, its last reading kept
        await first;
    }

    /// <summary>What a group tells, as it tells it apart from the caller's steps, kept in order.</summary>
    sealed class Told
    {
        readonly System.Threading.Channels.Channel<CapReached> told = System.Threading.Channels.Channel.CreateUnbounded<CapReached>();

        public Told(IGroup group) => group.Reached += reached => told.Writer.TryWrite(reached);

        public async Task<CapKind> Next() => (await told.Reader.ReadAsync().AsTask().WaitAsync(Bound)).Kind;

        public bool Any() => told.Reader.TryPeek(out _);
    }

    [Fact]
    public async Task A_memory_notice_holds_nothing_back_and_tells_once_until_it_is_set_anew()
    {
        var (processes, stub, folder, environment) = Open();
        StartSpec Spec(string script) => new(stub, [script], environment, folder);
        await using var group = processes.OpenGroup();
        var told = new Told(group);
        group.Cap(new Caps(MemoryNotice: 48 * Megabyte));
        await using var first = Started(group.Start(Spec("alloc 64; print ready; hang")));
        Assert.Equal("ready", await Line(first.Output));   // past the notice, and it ran on
        Assert.Equal(CapKind.MemoryNotice, await told.Next());
        await using var second = Started(group.Start(Spec("alloc 16; print ready; hang")));
        Assert.Equal("ready", await Line(second.Output));
        group.Cap(new Caps(MemoryNotice: 48 * Megabyte, Processors: 2));   // the group slowed, its notice as it was: not armed again
        await using var third = Started(group.Start(Spec("alloc 8; print ready; hang")));
        Assert.Equal("ready", await Line(third.Output));
        group.Cap(new Caps(MemoryNotice: 64 * Megabyte, Processors: 2));   // a notice of another value, already passed: armed again
        await using var fourth = Started(group.Start(Spec("alloc 8; print ready; hang")));
        Assert.Equal("ready", await Line(fourth.Output));
        Assert.Equal(CapKind.MemoryNotice, await told.Next());
        Assert.False(told.Any());   // two in all: the second, third and fourth allocations past a notice told it, once
    }

    [Fact]
    public async Task A_memory_ceiling_refuses_an_allocation_past_it_and_tells_and_the_program_runs_on()
    {
        var (processes, stub, folder, environment) = Open();
        await using var group = processes.OpenGroup();
        var told = new Told(group);
        group.Cap(new Caps(MemoryCeiling: 64 * Megabyte));
        await using var tree = Started(group.Start(new StartSpec(stub, ["alloc 8; print below; alloc 96; print after; hang"], environment, folder)));
        Assert.Equal("below", await Line(tree.Output));   // under the ceiling, given
        Assert.Equal("refused", await Line(tree.Output));
        Assert.Equal("after", await Line(tree.Output));
        Assert.Equal(CapKind.MemoryCeiling, await told.Next());
    }

    [Fact]
    public async Task A_process_cap_refuses_a_start_past_it_tells_once_and_takes_one_again_once_one_ended_or_the_cap_went()
    {
        var (processes, stub, folder, environment) = Open();
        StartSpec Spec(string script) => new(stub, [script], environment, folder);
        await using var group = processes.OpenGroup();
        var told = new Told(group);
        group.Cap(new Caps(Processes: 1));
        await using var first = Started(group.Start(Spec("print ready; hang")));
        Assert.Equal("ready", await Line(first.Output));
        Assert.False(told.Any());   // a start under the cap tells nothing
        Assert.Equal(StartFailure.AtCap, Assert.IsType<StartResult.NotStarted>(group.Start(Spec("exit 0"))).Why);
        Assert.Equal(CapKind.Processes, await told.Next());
        Assert.Equal(StartFailure.AtCap, Assert.IsType<StartResult.NotStarted>(group.Start(Spec("exit 0"))).Why);
        first.Kill();
        await first.Exited.WaitAsync(Bound);   // ended, not yet disposed
        await using var next = Started(group.Start(Spec("print ready; hang")));
        Assert.Equal("ready", await Line(next.Output));
        group.Cap(new Caps());   // the cap went: what it refused starts
        await using var more = Started(group.Start(Spec("exit 5")));
        Assert.Equal(new Exit(ExitKind.Finished, 5), await more.Exited.WaitAsync(Bound));
        Assert.False(told.Any());   // once: the second refusal told nothing more
    }

    [Fact]
    public async Task A_handler_that_throws_keeps_no_other_from_being_told_and_ends_nothing()
    {
        var (processes, stub, folder, environment) = Open();
        await using var group = processes.OpenGroup();
        group.Reached += _ => throw new InvalidOperationException("a handler's own fault");
        var told = new Told(group);
        group.Cap(new Caps(MemoryNotice: 32 * Megabyte));
        await using var tree = Started(group.Start(new StartSpec(stub, ["alloc 48; print ready; hang"], environment, folder)));
        Assert.Equal("ready", await Line(tree.Output));
        Assert.Equal(CapKind.MemoryNotice, await told.Next());
    }

    [Fact]
    public async Task Caps_are_held_as_given_a_share_no_more_than_the_group_around_gives_and_none_at_or_below_zero()
    {
        var (processes, _, _, _) = Open();
        var group = processes.OpenGroup();
        await using var inner = group.OpenGroup();
        foreach (var wrong in new Caps[] { new(MemoryNotice: 0), new(MemoryCeiling: -1), new(Processors: 0), new(Processes: 0) })
            Assert.Throws<ArgumentOutOfRangeException>(() => group.Cap(wrong));
        var held = group.Cap(new Caps(MemoryNotice: 64 * Megabyte, MemoryCeiling: 128 * Megabyte, Processors: 1, Processes: 8));
        Assert.Equal((64 * Megabyte, 128 * Megabyte, 8), (held.MemoryNotice!.Value, held.MemoryCeiling!.Value, held.Processes!.Value));
        Assert.InRange(held.Processors!.Value, 0.99, 1);   // to the system's grain, never above
        Assert.InRange(inner.Cap(new Caps(Processors: 4)).Processors!.Value, 0.99, 1);   // held to the group around it
        Assert.Equal(new Caps(), group.Cap(new Caps()));   // none: the caps before go
        await group.DisposeAsync();
        Assert.Throws<ObjectDisposedException>(() => group.Cap(new Caps(Processes: 1)));
    }

    /// <summary>The grace the stop cases give: long enough for the system's polite signal to reach a program and be taken.</summary>
    protected virtual TimeSpan Grace => TimeSpan.FromSeconds(2);

    [Fact]
    public async Task A_stop_ends_the_input_first_and_a_program_that_ends_there_is_stopped_with_its_own_code()
    {
        await using var tree = Start("echo; exit 3");   // it takes no signal: one sent with the input's end would end it otherwise
        Assert.Equal(new Exit(ExitKind.Stopped, 3), await tree.StopAsync(Grace).WaitAsync(Bound));
    }

    [Fact]
    public async Task A_second_stop_joins_the_first_and_the_input_still_ends_first()
    {
        await using var tree = Start("echo; exit 3");
        var (first, second) = (tree.StopAsync(Grace), tree.StopAsync(Grace));
        Assert.Equal(new Exit(ExitKind.Stopped, 3), await first.WaitAsync(Bound));
        Assert.Equal(new Exit(ExitKind.Stopped, 3), await second.WaitAsync(Bound));
    }

    [Fact]
    public async Task A_program_that_reads_no_input_is_sent_the_polite_signal_and_ends_as_it_takes_it()
    {
        await using var tree = Start("onbreak 42; print ready; hang");
        Assert.Equal("ready", await Line(tree.Output));   // it took the signal before the stop began
        Assert.Equal(new Exit(ExitKind.Stopped, 42), await tree.StopAsync(Grace).WaitAsync(Bound));
        Assert.Equal("break", await Line(tree.Output));
    }

    [Fact]
    public async Task A_program_that_takes_no_signal_is_ended_by_it_and_told_stopped()
    {
        await using var tree = Start("hang");
        Assert.Equal(ExitKind.Stopped, (await tree.StopAsync(Grace).WaitAsync(Bound)).Kind);
    }

    [Fact]
    public async Task A_program_that_ignores_the_signal_is_killed_at_the_grace_and_no_grace_kills_at_once()
    {
        await using var stubborn = Start("onbreak ignore; print ready; hang");
        Assert.Equal("ready", await Line(stubborn.Output));
        Assert.Equal(ExitKind.Killed, (await stubborn.StopAsync(Grace).WaitAsync(Bound)).Kind);
        Assert.Equal("break", await Line(stubborn.Output));   // it was asked, and said so
        await using var hurried = Start("onbreak 5; hang");
        Assert.Equal(ExitKind.Killed, (await hurried.StopAsync(TimeSpan.Zero).WaitAsync(Bound)).Kind);
    }

    [Fact]
    public async Task A_program_stuck_writing_output_nobody_reads_is_killed_at_the_grace_though_it_takes_the_signal()
    {
        await using var tree = Start("onbreak ignore; print ready; bulk 1000000; hang");
        Assert.Equal("ready", await Line(tree.Output));
        Assert.Equal(ExitKind.Killed, (await tree.StopAsync(Grace).WaitAsync(Bound)).Kind);
    }

    [Fact]
    public async Task Once_the_input_ends_a_write_left_waiting_and_a_write_after_are_refused()
    {
        await using var tree = Start("hang");   // it reads nothing, so a large write waits on the full pipe
        var waiting = tree.Input.WriteAsync(new byte[1 << 20]).AsTask();
        tree.RequestStop();
        await Assert.ThrowsAsync<IOException>(() => waiting.WaitAsync(Bound));
        await Assert.ThrowsAsync<IOException>(() => tree.Input.WriteAsync(new byte[1]).AsTask().WaitAsync(Bound));
        tree.Kill();
    }

    [Fact]
    public async Task Asking_to_stop_ends_the_input_and_asking_again_sends_the_signal()
    {
        await using var tree = Start("onbreak 5; echo; print input ended; hang");
        tree.RequestStop();
        Assert.Equal("input ended", await Line(tree.Output));
        Assert.False(tree.Exited.IsCompleted);   // the first ask sends no signal
        tree.RequestStop();
        Assert.Equal("break", await Line(tree.Output));
        Assert.Equal(new Exit(ExitKind.Stopped, 5), await tree.Exited.WaitAsync(Bound));
    }

    [Fact]
    public async Task The_signal_is_sent_once_however_often_the_tree_is_asked()
    {
        await using var tree = Start("onbreak ignore; print ready; hang");
        Assert.Equal("ready", await Line(tree.Output));
        tree.RequestStop();   // the input
        tree.RequestStop();   // the signal
        Assert.Equal("break", await Line(tree.Output));
        tree.RequestStop();
        Assert.Equal(ExitKind.Killed, (await tree.StopAsync(Grace).WaitAsync(Bound)).Kind);   // its signal step, and the kill
        Assert.Null(await Line(tree.Output));   // no second `break` before the end
    }

    [Fact]
    public async Task A_stop_after_the_program_ended_by_itself_changes_nothing()
    {
        await using var tree = Start("exit 7");
        Assert.Equal(new Exit(ExitKind.Finished, 7), await tree.Exited.WaitAsync(Bound));
        tree.RequestStop();
        Assert.Equal(new Exit(ExitKind.Finished, 7), await tree.StopAsync(Grace).WaitAsync(Bound));
    }

    [Fact]
    public async Task Stopping_a_group_stops_every_program_in_it_and_in_its_groups_together_and_it_starts_on()
    {
        var (processes, stub, folder, environment) = Open();
        StartSpec Spec(string script) => new(stub, [script], environment, folder);
        await using var group = processes.OpenGroup();
        await using var inner = group.OpenGroup();
        await using var reader = Started(group.Start(Spec("echo; exit 1")));
        await using var sleeper = Started(inner.Start(Spec("onbreak 2; print ready; hang")));
        Assert.Equal("ready", await Line(sleeper.Output));
        await group.StopAsync(Grace).WaitAsync(Bound);
        Assert.Equal(new Exit(ExitKind.Stopped, 1), await reader.Exited.WaitAsync(Bound));
        Assert.Equal(new Exit(ExitKind.Stopped, 2), await sleeper.Exited.WaitAsync(Bound));
        await using var next = Started(group.Start(Spec("exit 3")));
        Assert.Equal(new Exit(ExitKind.Finished, 3), await next.Exited.WaitAsync(Bound));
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
