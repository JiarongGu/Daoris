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

    public HeldProcessesTests() => held = new HeldProcesses(dir.Sub("records"), clock);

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

    // The stray cases write records the way a crashed host leaves them: a record whose owner is gone.
    static Process Idler() => Process.Start(new ProcessStartInfo("node", new[] { "-e", Idle }) { CreateNoWindow = true, UseShellExecute = false })!;

    static ProcessRecord RecordFor(Process p, int ownerPid, DateTimeOffset ownerStart, DateTimeOffset recordedAt) =>
        new(p.Id, new DateTimeOffset(p.StartTime), "gone", ownerPid, ownerStart, recordedAt, "node");

    static (int Pid, DateTimeOffset Start) DeadOwner()
    {
        using var p = Process.Start(new ProcessStartInfo("node", new[] { "-e", "0" }) { CreateNoWindow = true, UseShellExecute = false })!;
        var start = new DateTimeOffset(p.StartTime);
        p.WaitForExit();
        return (p.Id, start);
    }

    [Fact]
    public void A_recorded_process_whose_owner_is_gone_and_is_old_enough_is_ended()
    {
        using var stray = Idler();
        var owner = DeadOwner();
        new FileStore(dir.Sub("records")).Write($"{stray.Id}", RecordFor(stray, owner.Pid, owner.Start, clock.Now.AddMinutes(-10)));
        Assert.Equal(1, held.EndStrays(TimeSpan.FromMinutes(5)));
        Assert.True(stray.WaitForExit(Guard));
        Assert.Empty(Records());
    }

    [Fact]
    public void A_recent_record_is_left_alone()
    {
        using var stray = Idler();
        try
        {
            var owner = DeadOwner();
            new FileStore(dir.Sub("records")).Write($"{stray.Id}", RecordFor(stray, owner.Pid, owner.Start, clock.Now.AddMinutes(-1)));
            Assert.Equal(0, held.EndStrays(TimeSpan.FromMinutes(5)));
            Assert.False(stray.HasExited);
        }
        finally { stray.Kill(true); }
    }

    [Fact]
    public void A_process_whose_owner_lives_is_left_alone()
    {
        using var stray = Idler();
        try
        {
            using var me = Process.GetCurrentProcess();
            new FileStore(dir.Sub("records")).Write($"{stray.Id}", RecordFor(stray, me.Id, new DateTimeOffset(me.StartTime), clock.Now.AddMinutes(-10)));
            Assert.Equal(0, held.EndStrays(TimeSpan.FromMinutes(5)));
            Assert.False(stray.HasExited);
        }
        finally { stray.Kill(true); }
    }

    [Fact]
    public async Task A_child_of_a_started_process_is_in_the_job_and_ends_with_it()
    {
        if (!OperatingSystem.IsWindows()) return;   // elsewhere there is no job: the tree is ended by its process group as before
        var p = Start(Node("const c=require('child_process').spawn(process.execPath,['-e','setInterval(()=>{},1000)'],{stdio:'ignore'});console.log(c.pid);setInterval(()=>{},1000)"));
        var child = int.Parse(await First(p.Lines));
        Assert.True(p.Holds(p.Id));
        Assert.True(p.Holds(child));

        await p.EndTreeAsync();
        await Task.Delay(500);
        Assert.Throws<ArgumentException>(() => Process.GetProcessById(child));
    }

    [Fact]
    public void A_process_without_a_record_is_never_touched()
    {
        using var unrecorded = Idler();
        try
        {
            Assert.Equal(0, held.EndStrays(TimeSpan.Zero));
            Assert.False(unrecorded.HasExited);
        }
        finally { unrecorded.Kill(true); }
    }

    [Fact]
    public void A_record_whose_pid_now_belongs_to_another_process_is_dropped_and_that_process_left_alone()
    {
        using var other = Idler();
        try
        {
            var owner = DeadOwner();
            var stale = RecordFor(other, owner.Pid, owner.Start, clock.Now.AddMinutes(-10)) with { ProcessStart = new DateTimeOffset(other.StartTime).AddHours(-3) };
            new FileStore(dir.Sub("records")).Write($"{other.Id}", stale);
            Assert.Equal(0, held.EndStrays(TimeSpan.FromMinutes(5)));
            Assert.False(other.HasExited);
            Assert.Empty(Records());
        }
        finally { other.Kill(true); }
    }
}
