using Daoris.Kernel;
using Xunit;

namespace Daoris.Testing;

/// <summary>The process port's contract (design 52, `docs/rebuild/35-core-and-hal.md`): what every side of <see cref="IProcesses"/> does, written once over the
/// port. A side gives its host and the programs the cases start, each named by what it does (the real side, HeldProcessesTests in Hal's tests, as `node -e`
/// one-liners; the fake side, MemoryProcessesTests in the kernel's tests, as in-memory programs). A case asserts what the port promises, never how a side keeps it; what only the real side has (a job's usage, a shim's resolution, a record's
/// failure) is the real side's own.</summary>
public abstract class ProcessContract : IDisposable
{
    protected static readonly TimeSpan Guard = TimeSpan.FromSeconds(30);
    protected readonly Scratch Dir = new();
    readonly List<IProcess> started = [];

    protected abstract IProcesses Processes { get; }

    /// <summary>Writes <paramref name="output"/> to its output and <paramref name="error"/> to its error stream as given, then exits with <paramref name="code"/>.</summary>
    protected abstract ProcessSpec Says(string output, string error, int code);
    /// <summary>Copies its input to its output until the input ends, then exits 0.</summary>
    protected abstract ProcessSpec Echoes();
    /// <summary>Writes each piece of its input as it reads it, as one line of the bytes' hex.</summary>
    protected abstract ProcessSpec Hexes();
    /// <summary>Writes one line: each named variable's value, or `undefined`, joined by `|`.</summary>
    protected abstract ProcessSpec Prints(params string[] variables);
    /// <summary>Writes one line: the folder it runs in.</summary>
    protected abstract ProcessSpec Where();
    /// <summary>Starts a program that idles, writes one line that names it, and idles.</summary>
    protected abstract ProcessSpec Parent();
    /// <summary>Idles until it is ended.</summary>
    protected abstract ProcessSpec Idles();
    /// <summary>Completes once the program a parent named has ended.</summary>
    protected abstract Task Ended(string named);

    public void Dispose()
    {
        foreach (var p in started) p.EndTreeAsync().Wait(Guard);
        Dir.Dispose();
    }

    protected IProcess Start(ProcessSpec spec)
    {
        var p = Processes.Start(spec, "tests");
        started.Add(p);
        return p;
    }

    protected static async Task<List<string>> All(IAsyncEnumerable<string> lines)
    {
        using var cts = new CancellationTokenSource(Guard);
        var all = new List<string>();
        await foreach (var l in lines.WithCancellation(cts.Token)) all.Add(l);
        return all;
    }

    protected static async Task<string> First(IAsyncEnumerable<string> lines)
    {
        using var cts = new CancellationTokenSource(Guard);
        await using var e = lines.GetAsyncEnumerator(cts.Token);
        Assert.True(await e.MoveNextAsync());
        return e.Current;
    }

    [Fact]
    public async Task Output_and_error_are_read_as_utf8_lines_and_the_exit_code_is_reported()
    {
        var p = Start(Says("世界 é\n", "warn\n", 7));
        Assert.Equal(["世界 é"], await All(p.Lines));
        Assert.Equal(["warn"], await All(p.ErrorLines));
        Assert.Equal(7, await p.Exited.WaitAsync(Guard));
    }

    [Fact]
    public async Task A_line_written_to_the_input_reaches_the_program_as_utf8_without_a_byte_order_mark()
    {
        var p = Start(Hexes());
        await p.Input.WriteLineAsync("é", CancellationToken.None);
        Assert.StartsWith("c3a9", await First(p.Lines));
    }

    // Each stream is read by one reader for the process's life: a reader made afresh at each read would lose the `\r` the first read ended on and take the
    // `\n` the second begins with for an empty line.
    [Fact]
    public async Task A_line_end_split_across_two_reads_of_the_output_is_one_end()
    {
        var p = Start(Echoes());
        await p.Input.WriteAsync("a\r"u8.ToArray());
        Assert.Equal("a", await First(p.Lines));
        await p.Input.WriteAsync("\nb\n"u8.ToArray());
        Assert.Equal("b", await First(p.Lines));
    }

    [Fact]
    public async Task A_stdin_text_in_the_spec_is_written_and_the_input_closed()
    {
        var p = Start(Echoes() with { Stdin = "prompt 世界\n" });
        Assert.Equal(["prompt 世界"], await All(p.Lines));
        Assert.Equal(0, await p.Exited.WaitAsync(Guard));
    }

    // A variable this test process inherits: set once, never changed or removed, so no test races another over it. An arbitrary inherited one picked some a
    // child is given back anyway (the processor count), and the tests failed by order.
    const string Inherited = "DAORIS_TEST_INHERITED";
    static ProcessContract() => Environment.SetEnvironmentVariable(Inherited, "inherited");

    [Fact]
    public async Task The_environment_adds_overrides_and_a_null_removes_an_inherited_variable()
    {
        var p = Start(Prints("DAORIS_T_SET", Inherited) with { Environment = new Dictionary<string, string?> { ["DAORIS_T_SET"] = "yes", [Inherited] = null } });
        Assert.Equal("yes|undefined", await First(p.Lines));
    }

    [Fact]
    public async Task Clearing_the_inherited_environment_keeps_only_what_the_spec_names()
    {
        var kept = new Dictionary<string, string?> { ["PATH"] = Environment.GetEnvironmentVariable("PATH"), ["SystemRoot"] = Environment.GetEnvironmentVariable("SystemRoot") };
        var p = Start(Prints(Inherited) with { Environment = kept, ClearInherited = true });
        Assert.Equal("undefined", await First(p.Lines));
    }

    [Fact]
    public async Task The_program_runs_in_the_working_directory()
    {
        var p = Start(Where());
        Assert.Equal(Path.GetFullPath(Dir.Path), Path.GetFullPath(await First(p.Lines)), ignoreCase: true);
    }

    [Fact]
    public async Task Ending_the_tree_ends_the_program_and_what_it_started()
    {
        var p = Start(Parent());
        var named = await First(p.Lines);
        await p.EndTreeAsync().WaitAsync(Guard);
        Assert.True(p.Exited.IsCompleted);
        await Ended(named).WaitAsync(Guard);
    }

    // The tree's end is known only once what the program started is gone, as a caller that waits on it then frees what the tree held.
    [Fact]
    public async Task Ending_the_tree_returns_once_what_the_program_started_is_gone()
    {
        var p = Start(Parent());
        var named = await First(p.Lines);
        await p.EndTreeAsync().WaitAsync(Guard);
        Assert.True(Ended(named).IsCompleted);
    }

    [Fact]
    public async Task A_started_program_is_live_until_its_tree_is_ended()
    {
        var spec = Idles();
        var p = Start(spec);
        Assert.Contains(spec.Program, Processes.LivePrograms());
        await p.EndTreeAsync().WaitAsync(Guard);
        Assert.Empty(Processes.LivePrograms());
    }

    [Fact]
    public async Task A_program_that_ends_by_itself_is_no_longer_live()
    {
        var p = Start(Says("", "", 0));
        await p.Exited.WaitAsync(Guard);
        Assert.Empty(Processes.LivePrograms());
    }

    [Fact]
    public void A_program_found_nowhere_is_refused_naming_it()
    {
        var error = Assert.Throws<FileNotFoundException>(() => Processes.Start(new ProcessSpec("no-such-program-xyz", [], Dir.Path, new Dictionary<string, string?>(), false, null), "tests"));
        Assert.Contains("no-such-program-xyz", error.Message);
    }

    [Fact]
    public async Task The_bounded_run_hands_each_line_of_both_streams_to_its_listener_and_returns_the_exit_code()
    {
        var heard = new List<string>();
        var code = await Processes.RunAsync(Says("out 1\nout 2\n", "err\n", 3), "tests", Guard, line => { lock (heard) heard.Add(line); }, CancellationToken.None);
        Assert.Equal(3, code);
        lock (heard) Assert.Equal(["err", "out 1", "out 2"], heard.Order());   // the two streams are read at once, in no order between them
    }

    [Fact]
    public async Task A_bounded_run_past_its_deadline_ends_its_tree_and_returns_no_code()
    {
        Assert.Null(await Processes.RunAsync(Idles(), "tests", TimeSpan.FromSeconds(1), _ => { }, CancellationToken.None).WaitAsync(Guard));
        Assert.Empty(Processes.LivePrograms());
    }

    [Fact]
    public async Task A_line_past_the_bound_is_said_cut_and_the_run_hears_the_lines_after_it()
    {
        var heard = new List<string>();
        var code = await Processes.RunAsync(Says(new string('x', 300) + "\nok\n", "", 0) with { MaxLine = 100 }, "tests", Guard, line => { lock (heard) heard.Add(line); }, CancellationToken.None);
        Assert.Equal(0, code);
        lock (heard)
        {
            Assert.Contains("ok", heard);
            Assert.Contains(heard, line => line.Contains("past 100 characters"));
            Assert.DoesNotContain(heard, line => line.StartsWith('x'));
        }
    }
}
