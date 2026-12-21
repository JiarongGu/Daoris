using System.Runtime.InteropServices;
using Daoris.Testing;
using Microsoft.Win32.SafeHandles;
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
        (new SystemProcesses(Helper), Stub, Paths.FromSystem(scratch.Path), Least);

    public void Dispose() => scratch.Dispose();

    [Fact]
    public async Task A_processor_share_holds_a_group_inside_another_and_follows_the_group_around_as_it_changes()
    {
        var processes = new SystemProcesses(Helper);
        await using var outer = processes.OpenGroup();
        await using var inner = outer.OpenGroup();
        var around = outer.Cap(new Caps(Processors: 4));
        inner.Cap(new Caps(Processors: 0.5));
        var started = inner.Start(new StartSpec(Stub, ["print ready; readline; exit 0"], Least, Paths.FromSystem(scratch.Path)));
        await using var tree = Assert.IsType<StartResult.Started>(started).Tree;
        Assert.Equal("ready", await Line(tree.Output));
        using var program = System.Diagnostics.Process.GetProcessById(tree.Id);
        Check(4, around);
        Check(0.5, outer.Cap(new Caps(Processors: 0.5)));
        // The rate checks need a live member. Let it finish before disposing two nested, capped jobs.
        await tree.Input.WriteAsync("go\n"u8.ToArray());
        await tree.Input.FlushAsync();
        Assert.Equal(new Exit(ExitKind.Finished, 0), await tree.Exited.WaitAsync(Bound));

        // A hard cap guarantees no minimum under contention. Read both actual rates from Windows
        // while the same program runs in both jobs. The program's own job is a third, uncapped one.
        void Check(double requested, Caps parent)
        {
            Assert.NotNull(parent.Processors);
            var machine = SystemLoad.Processors();
            Assert.Equal(JobRates.Rate(requested, null, machine), Rate(outer, program.SafeHandle));
            Assert.Equal(JobRates.Rate(0.5, parent.Processors, machine), Rate(inner, program.SafeHandle));
        }
    }

    static uint Rate(IGroup group, SafeProcessHandle program)
    {
        static object Field(object owner, string name) => owner.GetType().GetField(name,
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(owner)!;
        var job = (SafeFileHandle)Field(Field(group, "place"), "job");
        if (!IsProcessInJob(program, job, out var member)) throw new System.ComponentModel.Win32Exception();
        Assert.True(member);
        const int cpuRateControlInformation = 15;
        if (!QueryInformationJobObject(job, cpuRateControlInformation, out var rate, 8, out _))
            throw new System.ComponentModel.Win32Exception();
        Assert.Equal(0x1u | 0x4u, rate.Flags);   // enabled, hard cap
        return rate.Value;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct CpuRate { public uint Flags, Value; }

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool QueryInformationJobObject(SafeFileHandle job, int kind, out CpuRate rate, uint length, out uint returned);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool IsProcessInJob(SafeProcessHandle process, SafeFileHandle job, out bool member);

    [Fact]
    public async Task A_share_set_around_while_groups_inside_open_and_end_is_set_without_a_fault()
    {
        var processes = new SystemProcesses(Helper);
        await using var outer = processes.OpenGroup();
        using var bound = new CancellationTokenSource(Bound);
        var opened = System.Threading.Channels.Channel.CreateBounded<int>(1);
        var churn = Task.Run(async () =>
        {
            try
            {
                for (var round = 0; round < 300; round++)
                {
                    await using var inner = outer.OpenGroup();
                    await opened.Writer.WriteAsync(round, bound.Token);
                    inner.Cap(new Caps(Processors: 0.5));
                }
            }
            catch (OperationCanceledException) when (bound.IsCancellationRequested) { }
            finally { opened.Writer.Complete(); }
        });
        try
        {
            await foreach (var round in opened.Reader.ReadAllAsync(bound.Token))
                outer.Cap(new Caps(Processors: round % 2 == 0 ? 2 : 3));
            bound.Token.ThrowIfCancellationRequested();
        }
        finally
        {
            bound.Cancel();
            await churn.WaitAsync(Bound);
        }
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

    [Theory]
    [InlineData("car^et&amp.cmd")]
    [InlineData("(paren)bang!.bat")]
    public async Task A_batch_file_whose_name_holds_symbols_cmd_reads_runs_as_named(string name)
    {
        File.WriteAllText(scratch.Sub(name), "@\"%DAORIS_STUB%\" args %*\r\n");
        var defined = new Dictionary<string, string>(Least) { ["DAORIS_STUB"] = Stub };
        var started = new SystemProcesses().Start(new StartSpec(scratch.Sub(name), ["x"], defined, Paths.FromSystem(scratch.Path)));
        await using var tree = Assert.IsType<StartResult.Started>(started).Tree;
        Assert.Equal("\"x\"", await Line(tree.Output));
        Assert.Equal(new Exit(ExitKind.Finished, 0), await tree.Exited.WaitAsync(Bound));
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

    sealed class Signal() : EventWaitHandle(false, EventResetMode.ManualReset)
    {
        public TaskCompletionSource Released { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) Released.TrySetResult();
        }
    }

    [Fact]
    public async Task A_quiet_job_releases_a_signalled_handle_without_another_join()
    {
        using var signal = new Signal();
        using var exits = new SystemProcesses.JobExits(_ => signal);
        exits.Joined(1);
        Assert.False(signal.Released.Task.IsCompleted);
        signal.Set();
        // The pool can still own a reference after JobExits disposes its wait handle.
        await signal.Released.Task.WaitAsync(Bound);
    }

    [Fact]
    public void Every_group_limit_keeps_kill_on_close()
    {
        const uint killOnClose = 0x2000;
        Assert.Equal(killOnClose, SystemProcesses.GroupFlags(null) & killOnClose);
        Assert.Equal(killOnClose, SystemProcesses.GroupFlags(2) & killOnClose);
    }

    [Fact]
    public void A_refused_job_termination_is_reported()
    {
        using var invalid = new Microsoft.Win32.SafeHandles.SafeFileHandle(IntPtr.Zero, false);
        Assert.Throws<System.ComponentModel.Win32Exception>(() => SystemProcesses.Terminate(invalid));
    }

    [Fact]
    public void A_denied_join_blocks_release_until_the_process_is_provably_gone()
    {
        var error = Native.AccessDenied;
        var exits = new SystemProcesses.JobExits(_ => throw new System.ComponentModel.Win32Exception(error));
        exits.Joined(1);
        Assert.Throws<System.ComponentModel.Win32Exception>(() => exits.Empty());
        error = Native.InvalidParameter;   // the id no longer names a process
        Assert.True(exits.Empty());
    }

    [Fact]
    public async Task A_group_ends_only_after_the_grandchild_its_program_left_is_gone()
    {
        var (processes, stub, folder, environment) = Open();
        await using var group = processes.OpenGroup();
        var script = $"spawn spawn hold {scratch.Sub("held.txt")}|hang; hang";
        await using var tree = Assert.IsType<StartResult.Started>(group.Start(new(stub, [script], environment, folder))).Tree;
        var holding = (await Line(tree.Output))!.Split(' ');
        Assert.Equal("holding", holding[0]);
        using var grandchild = System.Diagnostics.Process.GetProcessById(int.Parse(holding[1]));
        _ = grandchild.SafeHandle;   // keep the same process across the end
        Assert.False(grandchild.WaitForExit(0));

        await group.DisposeAsync().AsTask().WaitAsync(Bound);
        var gone = grandchild.WaitForExit(0);
        await grandchild.WaitForExitAsync().WaitAsync(Bound);   // clean up even on an early answer
        Assert.Equal((true, 0), (gone, group.Measure().Processes));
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
        tree.RequestStop();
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
}
