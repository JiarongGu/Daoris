using Daoris.Testing;
using Xunit;

namespace Daoris.Hal.Windows.Tests;

/// <summary>The system's processes, held to the processes contract with the stub as a real program.</summary>
public sealed class SystemProcessesTests : ProcessesChecks, IDisposable
{
    static readonly TimeSpan Bound = TimeSpan.FromSeconds(20);
    static readonly string Stub = Path.Combine(AppContext.BaseDirectory, "Daoris.Testing.exe");
    static readonly Dictionary<string, string> Least = new() { ["SystemRoot"] = Environment.GetEnvironmentVariable("SystemRoot")! };
    static readonly IPaths Paths = new WindowsPaths();
    readonly Scratch scratch = new();

    /// <summary>The stop signal's helper: this test assembly started again by `dotnet` with the helper's verb (Program.cs).</summary>
    static readonly StartSpec Helper = new("dotnet", [typeof(SystemProcessesTests).Assembly.Location],
        new Dictionary<string, string> { ["SystemRoot"] = Least["SystemRoot"], ["PATH"] = Environment.GetEnvironmentVariable("PATH")! },
        Paths.FromSystem(Path.GetDirectoryName(typeof(SystemProcessesTests).Assembly.Location)!));

    protected override (IProcesses Processes, string Stub, FilePath Folder, IReadOnlyDictionary<string, string> Environment) Open() =>
        (new SystemProcesses(TimeProvider.System, Helper), Stub, Paths.FromSystem(scratch.Path), Least);

    public void Dispose() => scratch.Dispose();

    [Fact]
    public async Task A_processor_share_holds_a_group_inside_another_and_follows_the_group_around_as_it_changes()
    {
        var processes = new SystemProcesses(TimeProvider.System, Helper);
        await using var outer = processes.OpenGroup();
        await using var inner = outer.OpenGroup();
        outer.Cap(new Caps(Processors: 4));
        inner.Cap(new Caps(Processors: 0.5));
        Assert.InRange(await Share(inner), 0.25, 0.75);   // half a processor, of the four around it
        outer.Cap(new Caps(Processors: 0.5));
        Assert.InRange(await Share(inner), 0.25, 0.75);   // half a processor still, now all that is around it

        // The processors' worth a program busy on one thread had while it was busy (one, held by none), over a second of its
        // own time: a hard rate lets a shorter burst run at full speed (design 56's spike-5, case I).
        async Task<double> Share(IGroup group)
        {
            var started = group.Start(new StartSpec(Stub, ["print ready; busy 1000; print done; hang"], Least, Paths.FromSystem(scratch.Path)));
            await using var tree = Assert.IsType<StartResult.Started>(started).Tree;
            Assert.Equal("ready", await Line(tree.Output));
            var (before, began) = (group.Measure(), System.Diagnostics.Stopwatch.GetTimestamp());
            Assert.Equal("done", await Line(tree.Output));
            var (after, ended) = (group.Measure(), System.Diagnostics.Stopwatch.GetTimestamp());
            return (after.Processor - before.Processor) / System.Diagnostics.Stopwatch.GetElapsedTime(began, ended);
        }
    }

    [Fact]
    public async Task A_share_set_around_while_groups_inside_open_and_end_is_set_without_a_fault()
    {
        var processes = new SystemProcesses(TimeProvider.System, Helper);
        await using var outer = processes.OpenGroup();
        var until = DateTime.UtcNow + TimeSpan.FromSeconds(2);
        var churn = Task.Run(async () =>
        {
            for (var round = 0; round < 2000 && DateTime.UtcNow < until; round++)
            {
                await using var inner = outer.OpenGroup();
                inner.Cap(new Caps(Processors: 0.5));
            }
        });
        for (var round = 0; round < 2000 && DateTime.UtcNow < until; round++) outer.Cap(new Caps(Processors: round % 2 == 0 ? 2 : 3));
        await churn.WaitAsync(Bound);
    }

    [Theory]
    [InlineData(1.0, null, 22, 454)]       // of the machine, to its grain below
    [InlineData(0.5, 4.0, 22, 1250)]       // a share of the group around it
    [InlineData(4.0, 2.0, 22, 10000)]      // no more than the group around gives
    [InlineData(0.00001, null, 22, 1)]     // at least the system's grain
    [InlineData(30.0, null, 22, 10000)]    // no more than the machine
    public void A_processor_share_is_a_rate_of_the_group_around_or_of_the_machine(double processors, double? around, int machine, int rate) =>
        Assert.Equal((uint)rate, JobRates.Rate(processors, around, machine));

    [Fact]
    public async Task The_environment_the_system_needs_is_offered_whole_and_a_group_offers_the_same()
    {
        var processes = new SystemProcesses();
        var required = processes.RequiredEnvironment;
        Assert.Equal([new KeyValuePair<string, string>("SystemRoot", Path.GetDirectoryName(Environment.SystemDirectory)!)], required);
        Assert.Equal(required["SystemRoot"], required["SYSTEMROOT"]);   // a name as Windows reads it, in any case
        await using var group = processes.OpenGroup();
        Assert.Equal(required, group.OpenGroup().RequiredEnvironment);
    }

    [Fact]
    public async Task A_bare_name_is_found_on_the_path_given_and_never_in_the_working_folder()
    {
        var processes = new SystemProcesses();
        var onPath = new Dictionary<string, string>(Least) { ["PATH"] = AppContext.BaseDirectory };
        var found = processes.Start(new StartSpec("Daoris.Testing", ["exit 5"], onPath, Paths.FromSystem(scratch.Path)));
        await using (var tree = Assert.IsType<StartResult.Started>(found).Tree) Assert.Equal(new Exit(ExitKind.Finished, 5), await tree.Exited.WaitAsync(Bound));

        var inFolder = processes.Start(new StartSpec("Daoris.Testing", ["exit 5"], Least, Paths.FromSystem(AppContext.BaseDirectory)));
        Assert.Equal(StartFailure.NotFound, Assert.IsType<StartResult.NotStarted>(inFolder).Why);
    }

    [Fact]
    public async Task A_batch_file_runs_through_cmd_and_hands_on_each_argument_unchanged()
    {
        var batch = scratch.Sub("hand-on.cmd");
        File.WriteAllText(batch, "@\"%DAORIS_STUB%\" args %*\r\n");   // ASCII: the stub's path comes from the environment
        string[] awkward = ["plain", "with space", "%DAORIS_PROBE%", "a&b|c<d>e^f", @"trail\", "", "with \"quotes\"", "a\\\"b", "!DAORIS_PROBE!", "(paren)",
            "tab\there", "ideographic　space", "ünïcødé 漢字"];
        var defined = new Dictionary<string, string>(Least) { ["DAORIS_PROBE"] = "expanded", ["DAORIS_STUB"] = Stub };   // cmd would expand a defined variable
        var started = new SystemProcesses().Start(new StartSpec(batch, awkward, defined, Paths.FromSystem(scratch.Path)));
        await using var tree = Assert.IsType<StartResult.Started>(started).Tree;
        var output = new StreamReader(tree.Output);
        var heard = new List<string>();
        while (await output.ReadLineAsync().WaitAsync(Bound) is { } line) heard.Add(System.Text.Json.JsonSerializer.Deserialize<string>(line)!);
        Assert.Equal(awkward, heard);
        Assert.Equal(new Exit(ExitKind.Finished, 0), await tree.Exited.WaitAsync(Bound));
    }

    [Theory]
    [InlineData("car^et.cmd")]
    [InlineData("amp&ersand.cmd")]
    [InlineData("(paren).cmd")]
    [InlineData("bang!.bat")]
    public async Task A_batch_file_whose_name_holds_a_symbol_cmd_reads_runs_as_named(string name)
    {
        File.WriteAllText(scratch.Sub(name), "@\"%DAORIS_STUB%\" args %*\r\n");
        var defined = new Dictionary<string, string>(Least) { ["DAORIS_STUB"] = Stub };
        var started = new SystemProcesses().Start(new StartSpec(scratch.Sub(name), ["x"], defined, Paths.FromSystem(scratch.Path)));
        await using var tree = Assert.IsType<StartResult.Started>(started).Tree;
        Assert.Equal("\"x\"", await Line(tree.Output));
        Assert.Equal(new Exit(ExitKind.Finished, 0), await tree.Exited.WaitAsync(Bound));
    }

    [Fact]
    public void A_file_no_runner_knows_never_starts()
    {
        File.WriteAllText(scratch.Sub("notes.txt"), "not a program");
        File.WriteAllText(scratch.Sub("bare"), "no extension");
        var processes = new SystemProcesses();
        var notes = processes.Start(new StartSpec(scratch.Sub("notes.txt"), [], Least, Paths.FromSystem(scratch.Path)));
        var bare = processes.Start(new StartSpec(scratch.Sub("bare"), [], Least, Paths.FromSystem(scratch.Path)));
        Assert.Equal(StartFailure.NotRunnable, Assert.IsType<StartResult.NotStarted>(notes).Why);
        Assert.Equal(StartFailure.NotRunnable, Assert.IsType<StartResult.NotStarted>(bare).Why);
    }

    [Fact]
    public void An_executable_the_system_cannot_run_never_starts_and_says_which()
    {
        File.WriteAllText(scratch.Sub("bad.exe"), "not a program at all");
        var started = new SystemProcesses().Start(new StartSpec(scratch.Sub("bad.exe"), [], Least, Paths.FromSystem(scratch.Path)));
        var failed = Assert.IsType<StartResult.NotStarted>(started);
        Assert.Equal(StartFailure.NotRunnable, failed.Why);
        Assert.Contains("bad.exe", failed.Detail);
        Assert.DoesNotContain("%1", failed.Detail);
    }

    [Fact]
    public async Task A_name_with_its_extension_is_looked_for_exactly()
    {
        var (first, second) = (Directory.CreateDirectory(scratch.Sub("first")).FullName, Directory.CreateDirectory(scratch.Sub("second")).FullName);
        File.WriteAllText(Path.Combine(first, "tool.exe.exe"), "a decoy no one asked for: picking it would not run");
        File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), Path.Combine(second, "tool.exe"));
        var onPath = new Dictionary<string, string>(Least) { ["PATH"] = $"{first};{second}" };
        var started = new SystemProcesses().Start(new StartSpec("tool.exe", ["/d", "/c", "exit 6"], onPath, Paths.FromSystem(scratch.Path)));
        await using var tree = Assert.IsType<StartResult.Started>(started).Tree;
        Assert.Equal(new Exit(ExitKind.Finished, 6), await tree.Exited.WaitAsync(Bound));
    }

    [Fact]
    public void A_working_folder_that_is_no_place_on_windows_never_starts()
    {
        var started = new SystemProcesses().Start(new StartSpec(Stub, ["exit 0"], Least, FilePath.Parse("/work")));
        Assert.Equal(StartFailure.NoWorkingFolder, Assert.IsType<StartResult.NotStarted>(started).Why);
    }

    [Fact]
    public void Names_that_differ_only_in_case_or_a_command_line_past_the_systems_limit_never_start()
    {
        var processes = new SystemProcesses();
        var twice = processes.Start(new StartSpec(Stub, ["exit 0"], new Dictionary<string, string>(Least) { ["Path"] = "a", ["PATH"] = "b" }, Paths.FromSystem(scratch.Path)));
        var long_ = processes.Start(new StartSpec(Stub, ["exit 0", new string('x', 40000)], Least, Paths.FromSystem(scratch.Path)));
        Assert.Equal(StartFailure.Unrepresentable, Assert.IsType<StartResult.NotStarted>(twice).Why);
        Assert.Equal(StartFailure.Unrepresentable, Assert.IsType<StartResult.NotStarted>(long_).Why);
    }

    [Fact]
    public async Task What_a_program_started_ends_with_the_program()
    {
        await using var tree = Start($"spawn hold {scratch.Sub("held.txt")}; readline; exit 0");
        var holding = (await new StreamReader(tree.Output).ReadLineAsync().WaitAsync(Bound))!.Split(' ');
        Assert.Equal("holding", holding[0]);   // the grandchild runs and holds a file
        using var grandchild = System.Diagnostics.Process.GetProcessById(int.Parse(holding[1]));   // taken while it runs: its id cannot be another's
        await tree.Input.WriteAsync("go\n"u8.ToArray());
        await tree.Input.FlushAsync();   // the program ends; the grandchild still runs
        Assert.Equal(new Exit(ExitKind.Finished, 0), await tree.Exited.WaitAsync(Bound));
        await grandchild.WaitForExitAsync().WaitAsync(Bound);   // the system ends it as the program ends
    }

    [Fact]
    public async Task A_program_may_set_its_input_pipe_as_a_runtime_does()
    {
        await using var tree = Start("nowait; exit 0");
        Assert.Equal("ok", await new StreamReader(tree.Output).ReadLineAsync().WaitAsync(Bound));
        await tree.Exited.WaitAsync(Bound);
    }

    [Fact]
    public async Task Programs_started_at_the_same_time_never_hold_each_others_output_open()
    {
        var processes = new SystemProcesses();
        var folder = Paths.FromSystem(scratch.Path);
        var trees = new List<ITree>();
        try
        {
            var starts = Enumerable.Range(0, 12).Select(i => Task.Run(() =>
            {
                var tree = Assert.IsType<StartResult.Started>(processes.Start(new StartSpec(Stub, [i == 0 ? "print done; exit 0" : "hang"], Least, folder))).Tree;
                lock (trees) trees.Add(tree);
                return tree;
            })).ToArray();
            var first = await starts[0].WaitAsync(Bound);
            await Task.WhenAll(starts).WaitAsync(Bound);
            var output = new StreamReader(first.Output);
            Assert.Equal("done", await output.ReadLineAsync().WaitAsync(Bound));
            Assert.Null(await output.ReadLineAsync().WaitAsync(Bound));   // its end comes while the others still run
        }
        finally
        {
            foreach (var tree in trees) await tree.DisposeAsync().AsTask().WaitAsync(Bound);
        }
    }

    [Fact]
    public async Task The_polite_signal_reaches_a_program_and_its_child_on_the_trees_own_console()
    {
        await using var tree = Start("onbreak ignore; spawn onbreak ignore|print child ready|hang; hang");
        Assert.Equal("child ready", await Line(tree.Output));
        tree.RequestStop();   // the input ends
        tree.RequestStop();   // the signal, to every process on the tree's console
        Assert.Equal(new string?[] { "break", "break" }, new[] { await Line(tree.Output), await Line(tree.Output) });
        tree.Kill();
        Assert.Equal(ExitKind.Killed, (await tree.Exited.WaitAsync(Bound)).Kind);
    }

    [Fact]
    public async Task A_program_that_ends_by_itself_with_the_kill_code_is_told_finished()
    {
        await using var tree = Start($"exit {unchecked((int)0xDA0510FF)}");
        Assert.Equal(new Exit(ExitKind.Finished, unchecked((int)0xDA0510FF)), await tree.Exited.WaitAsync(Bound));
    }

    [Fact]
    public async Task A_program_that_crashes_ends_and_its_end_is_told()
    {
        await using var tree = Start("crash");   // no error dialog may hold it
        var exit = await tree.Exited.WaitAsync(Bound);
        Assert.Equal(ExitKind.Finished, exit.Kind);
        Assert.NotEqual(0, exit.Code);
    }

    [Fact]
    public async Task A_program_that_joined_another_programs_console_is_sent_no_signal_there_and_is_killed_at_the_grace()
    {
        await using var other = Start("onbreak ignore; print ready; hang");   // another tree's program, on its own console
        Assert.Equal("ready", await Line(other.Output));
        await using var mover = Start($"onbreak ignore; joinconsole {other.Id}; hang");
        Assert.Equal("joined", await Line(mover.Output));
        Assert.Equal(ExitKind.Killed, (await mover.StopAsync(Grace).WaitAsync(Bound)).Kind);   // no signal that stays in its tree
        other.Kill();
        await other.Exited.WaitAsync(Bound);
        Assert.Null(await Line(other.Output));   // nothing reached the other tree: after `ready`, the end
    }

    [Fact]
    public async Task A_tree_busy_starting_children_still_takes_the_signal()
    {
        await using var tree = Start("onbreak 7; print ready; churn");   // children come and go while the helper starts
        Assert.Equal("ready", await Line(tree.Output));
        Assert.Equal(new Exit(ExitKind.Stopped, 7), await tree.StopAsync(Grace).WaitAsync(Bound));
    }
}
