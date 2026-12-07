using System.Diagnostics;
using Daoris.Kernel;
using Xunit;

namespace Daoris.Kernel.Tests;

// The programs started here are `node -e` one-liners the test itself writes; no agent is ever started.
[Trait(Category.Name, Category.Process)]
public class HeldProcessesTests : IDisposable
{
    static readonly IReadOnlyDictionary<string, string?> NoEnv = new Dictionary<string, string?>();
    static readonly TimeSpan Guard = TimeSpan.FromSeconds(30);
    const string Idle = "setInterval(()=>{},1000)";

    readonly Scratch dir = new();
    readonly FakeClock clock = new();
    readonly HeldProcesses held;
    readonly List<HeldProcess> started = new();

    public HeldProcessesTests() => held = new HeldProcesses(dir.Sub("records"));

    public void Dispose()
    {
        foreach (var p in started) p.EndTreeAsync().Wait(Guard);
        dir.Dispose();
    }

    ProcessSpec Node(string script, string? stdin = null, IReadOnlyDictionary<string, string?>? env = null, bool clear = false) =>
        new("node", new[] { "-e", script }, dir.Path, env ?? NoEnv, clear, stdin);

    HeldProcess Start(ProcessSpec spec)
    {
        var p = held.Start(spec, "tests");
        started.Add(p);
        return p;
    }

    static async Task<List<string>> All(IAsyncEnumerable<string> lines)
    {
        using var cts = new CancellationTokenSource(Guard);
        var all = new List<string>();
        await foreach (var l in lines.WithCancellation(cts.Token)) all.Add(l);
        return all;
    }

    static async Task<string> First(IAsyncEnumerable<string> lines)
    {
        using var cts = new CancellationTokenSource(Guard);
        await using var e = lines.GetAsyncEnumerator(cts.Token);
        Assert.True(await e.MoveNextAsync());
        return e.Current;
    }

    string[] Records() => Directory.GetFiles(dir.Sub("records"), "*.json");

    [Fact]
    public async Task A_process_reports_its_peak_memory_and_processor_time_from_its_job_while_it_ran_and_after_it_ended()
    {
        if (!OperatingSystem.IsWindows()) return;   // the job object is Windows'
        var p = Start(Node("let x = 0; const end = Date.now() + 300; while (Date.now() < end) x++; console.log(x > 0)"));
        await All(p.Lines);
        await p.Exited;
        Assert.True(p.Usage is { PeakMemory: > 1_000_000 } usage && usage.Cpu > TimeSpan.Zero);
    }

    [Fact]
    public async Task Output_is_read_as_utf8_lines_and_the_exit_code_is_reported()
    {
        var p = Start(Node("console.log('世界 é'); console.error('warn'); process.exit(7)"));
        Assert.Equal(new[] { "世界 é" }, await All(p.Lines));
        Assert.Equal(new[] { "warn" }, await All(p.ErrorLines));
        Assert.Equal(7, await p.Exited);
    }

    [Fact]
    public async Task Input_is_utf8_without_a_byte_order_mark()
    {
        var p = Start(Node("process.stdin.on('data',d=>console.log(d.toString('hex')))"));
        await p.Input.WriteAsync("é");
        await p.Input.FlushAsync();
        Assert.Equal("c3a9", await First(p.Lines));
    }

    [Fact]
    public async Task A_stdin_text_in_the_spec_is_written_and_the_input_closed()
    {
        var p = Start(Node("process.stdin.pipe(process.stdout)", stdin: "prompt 世界\n"));
        Assert.Equal(new[] { "prompt 世界" }, await All(p.Lines));
        Assert.Equal(0, await p.Exited);
    }

    // A variable this test process inherits: set once, never changed or removed, so no test races another over it. An
    // arbitrary inherited one picked some a child is given back anyway (the processor count), and the tests failed by order.
    const string InheritedName = "DAORIS_TEST_INHERITED";
    static HeldProcessesTests() => Environment.SetEnvironmentVariable(InheritedName, "inherited");
    static string Inherited() => InheritedName;

    static string Quoted(string text) => System.Text.Json.JsonSerializer.Serialize(text);

    [Fact]
    public async Task The_environment_adds_overrides_and_a_null_removes_an_inherited_variable()
    {
        var gone = Inherited();
        var env = new Dictionary<string, string?> { ["DAORIS_T_SET"] = "yes", [gone] = null };
        var p = Start(Node($"console.log(process.env.DAORIS_T_SET+'|'+process.env[{Quoted(gone)}])", env: env));
        Assert.Equal("yes|undefined", await First(p.Lines));
    }

    [Fact]
    public async Task Clearing_the_inherited_environment_keeps_only_what_the_spec_names()
    {
        var inherited = Inherited();
        var env = new Dictionary<string, string?> { ["PATH"] = Environment.GetEnvironmentVariable("PATH"), ["SystemRoot"] = Environment.GetEnvironmentVariable("SystemRoot") };
        var p = Start(Node($"console.log(String(process.env[{Quoted(inherited)}]))", env: env, clear: true));
        Assert.Equal("undefined", await First(p.Lines));
    }

    [Fact]
    public async Task The_process_runs_in_the_working_directory()
    {
        var p = Start(Node("console.log(process.cwd())"));
        Assert.Equal(Path.GetFullPath(dir.Path), Path.GetFullPath(await First(p.Lines)), ignoreCase: true);
    }

    [Fact]
    public async Task One_record_exists_while_it_runs_naming_pid_and_owner_and_goes_when_it_ends()
    {
        var p = Start(Node(Idle));
        var record = Assert.Single(Records());
        Assert.Equal($"{p.Id}.json", Path.GetFileName(record));
        Assert.Contains("tests", File.ReadAllText(record));
        await p.EndTreeAsync();
        Assert.Empty(Records());
    }

    [Fact]
    public async Task A_process_that_ends_by_itself_drops_its_record()
    {
        var p = Start(Node("0"));
        await p.Exited;
        Assert.Empty(Records());
    }

    [Fact]
    public async Task Ending_the_tree_ends_a_process_the_child_started()
    {
        var p = Start(Node($"const c=require('child_process').spawn(process.execPath,['-e','{Idle}'],{{stdio:'ignore'}});console.log(c.pid);{Idle}"));
        var grandchild = Process.GetProcessById(int.Parse(await First(p.Lines)));
        await p.EndTreeAsync();
        using var cts = new CancellationTokenSource(Guard);
        await grandchild.WaitForExitAsync(cts.Token);
        Assert.True(grandchild.HasExited);
    }

    [Fact]
    public void A_failure_after_the_start_ends_the_process_and_is_thrown()
    {
        var pidFile = dir.Sub("pid.txt");
        Directory.Delete(dir.Sub("records"), true);
        Assert.ThrowsAny<IOException>(() => held.Start(Node($"require('fs').writeFileSync('pid.txt',String(process.pid));{Idle}"), "tests"));
        if (!File.Exists(pidFile)) return;
        using var child = Process.GetProcessById(int.Parse(File.ReadAllText(pidFile)));
        Assert.True(child.WaitForExit(Guard));
    }

    [Fact]
    public async Task An_npm_program_starts_as_node_plus_its_script_never_the_shim()
    {
        var bin = dir.Sub("npm-bin");
        Directory.CreateDirectory(Path.Combine(bin, "node_modules", "tool"));
        File.WriteAllText(Path.Combine(bin, "node_modules", "tool", "cli.js"), "console.log(JSON.stringify(process.argv.slice(2)))");
        File.WriteAllText(Path.Combine(bin, "tool.cmd"), """
            @ECHO off
            SETLOCAL
            IF EXIST "%dp0%\node.exe" (SET "_prog=%dp0%\node.exe") ELSE (SET "_prog=node")
            endLocal & goto #_undefined_# 2>NUL || title %COMSPEC% & "%_prog%"  "%dp0%\node_modules\tool\cli.js" %*
            """);
        var env = new Dictionary<string, string?> { ["PATH"] = bin + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH") };
        var p = Start(new ProcessSpec("tool", new[] { "a", "b c" }, dir.Path, env, false, null));
        Assert.Equal("[\"a\",\"b c\"]", await First(p.Lines));
    }

    [Fact]
    public void A_bare_name_with_only_a_cmd_that_is_not_an_npm_shim_is_refused()
    {
        var bin = dir.Sub("cmd-bin");
        Directory.CreateDirectory(bin);
        File.WriteAllText(Path.Combine(bin, "plain.cmd"), "@echo hi");
        var env = new Dictionary<string, string?> { ["PATH"] = bin };
        Assert.Throws<FileNotFoundException>(() => held.Start(new ProcessSpec("plain", Array.Empty<string>(), dir.Path, env, false, null), "tests"));
    }

    [Fact]
    public void A_name_found_nowhere_is_refused_naming_it()
    {
        var error = Assert.Throws<FileNotFoundException>(() => held.Start(new ProcessSpec("no-such-program-xyz", Array.Empty<string>(), dir.Path, NoEnv, false, null), "tests"));
        Assert.Contains("no-such-program-xyz", error.Message);
    }

    [Fact]
    public async Task A_child_of_a_started_process_is_in_the_job_and_ends_with_it()
    {
        if (!OperatingSystem.IsWindows()) return;   // elsewhere there is no job: the tree is ended by its process group as before
        var p = Start(Node("const c=require('child_process').spawn(process.execPath,['-e','setInterval(()=>{},1000)'],{stdio:'ignore'});console.log(c.pid);setInterval(()=>{},1000)"));
        var child = int.Parse(await First(p.Lines));

        await p.EndTreeAsync();
        await Task.Delay(500);
        Assert.Throws<ArgumentException>(() => Process.GetProcessById(child));
    }

    [Fact]
    public async Task A_character_split_across_reads_then_a_full_read_decodes_whole_and_a_sequence_left_dangling_at_the_end_is_a_replacement_character()
    {
        // 3 of the 4 bytes of one character, then (after a pause) its last byte with a full 4096-byte read's worth: 2 + 4095 characters from 4096 bytes and the held three.
        var p = Start(Node(@"process.stdout.write(Buffer.from([0xF0, 0x9F, 0x98]));
            setTimeout(() => { process.stdout.write(Buffer.concat([Buffer.from([0x80]), Buffer.from('a'.repeat(4095))])); process.stdout.write('\nsecond\n'); process.stdout.write(Buffer.from([0xF0, 0x9F])); }, 300)"));
        Assert.Equal(new[] { "\U0001F600" + new string('a', 4095), "second", "�" }, await All(p.Lines));
    }

    [Fact]
    public async Task A_line_past_the_bound_is_cut_with_its_rest_up_to_the_next_newline_and_the_next_line_is_read_whole()
    {
        var p = Start(Node("process.stdout.write('x'.repeat(300) + '\\nok\\n')") with { MaxLine = 100 });
        using var cts = new CancellationTokenSource(Guard);
        await Assert.ThrowsAsync<InvalidDataException>(async () => { await foreach (var _ in p.Lines.WithCancellation(cts.Token)) { } });
        Assert.Equal(new[] { "ok" }, await All(p.Lines));   // the read goes on after the line, not from the middle of it
    }

    [Fact]
    public async Task A_byte_order_mark_at_the_start_of_a_stream_is_not_part_of_its_first_line()
    {
        var p = Start(Node("process.stdout.write(Buffer.concat([Buffer.from([0xEF, 0xBB, 0xBF]), Buffer.from('first\\nsecond\\n')]))"));
        var lines = await All(p.Lines);
        Assert.Equal(new[] { 5, 6 }, lines.Select(l => l.Length));   // a mark left in would make the first six, and no JSON line starting with it parses
        Assert.Equal(new[] { "first", "second" }, lines);
    }

    [Fact]
    public async Task A_line_is_read_the_moment_it_is_complete_when_it_fills_a_read_and_a_long_line_written_in_pauses_is_read_whole()
    {
        // The first line is exactly 1024 bytes, the byte buffer of the StreamReader the lines were once read through (the reader now reads 4096), and the writer then waits on us: a reader that waits for more before it hands a full read's lines over would never return it.
        var p = Start(Node(@"process.stdout.write('x'.repeat(1023) + '\n');
            process.stdin.once('data', () => { let at = 0; const long = 'y'.repeat(1300);
              const t = setInterval(() => { if (at < long.length) { process.stdout.write(long.slice(at, at + 256)); at += 256; } else { process.stdout.write('\nsecond\n'); clearInterval(t); } }, 30); });
            setInterval(() => {}, 1000)"));
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await using var lines = p.Lines.GetAsyncEnumerator(cts.Token);
        Assert.True(await lines.MoveNextAsync());
        Assert.Equal(new string('x', 1023), lines.Current);
        p.Input.WriteLine("go");
        Assert.True(await lines.MoveNextAsync());
        Assert.Equal(new string('y', 1300), lines.Current);
        Assert.True(await lines.MoveNextAsync());
        Assert.Equal("second", lines.Current);
    }
}
