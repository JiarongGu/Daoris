using System.Diagnostics;
using System.Text.Json;
using Daoris.Kernel;
using Xunit;

namespace Daoris.Hal.Tests;

// The process contract's real side: its programs are `node -e` one-liners the test itself writes; no agent is ever started. Below the overrides, what only
// the real side has: the job's usage, a failed record, and the program a name resolves to.
[Trait(Category.Name, Category.Process)]
public sealed class HeldProcessesTests : ProcessContract
{
    const string Idle = "setInterval(()=>{},1000)";

    readonly HeldProcesses held;

    public HeldProcessesTests() => held = new HeldProcesses(Dir.Sub("records"));

    protected override IProcesses Processes => held;

    static string Quoted<T>(T value) => JsonSerializer.Serialize(value);

    ProcessSpec Node(string script) => new("node", ["-e", script], Dir.Path, new Dictionary<string, string?>(), false, null);

    protected override ProcessSpec Says(string output, string error, int code) =>
        Node($"process.stdout.write({Quoted(output)}); process.stderr.write({Quoted(error)}); process.exitCode = {code}");

    protected override ProcessSpec Echoes() => Node("process.stdin.pipe(process.stdout)");

    protected override ProcessSpec Hexes() => Node("process.stdin.on('data', d => console.log(d.toString('hex')))");

    protected override ProcessSpec Prints(params string[] variables) => Node($"console.log({Quoted(variables)}.map(n => String(process.env[n])).join('|'))");

    protected override ProcessSpec Where() => Node("console.log(process.cwd())");

    protected override ProcessSpec Parent() => Node($"const c=require('child_process').spawn(process.execPath,['-e','{Idle}'],{{stdio:'ignore'}});console.log(c.pid);{Idle}");

    protected override ProcessSpec Idles() => Node(Idle);

    protected override async Task Ended(string named)
    {
        Process grandchild;
        try { grandchild = Process.GetProcessById(int.Parse(named)); }
        catch (ArgumentException) { return; }   // gone already
        using (grandchild)
        {
            using var cts = new CancellationTokenSource(Guard);
            await grandchild.WaitForExitAsync(cts.Token);
        }
    }

    [Fact]
    public async Task A_process_reports_its_peak_memory_and_processor_time_from_its_job_while_it_ran_and_after_it_ended()
    {
        if (!OperatingSystem.IsWindows()) return;   // the job object is Windows'
        var p = Start(Node("let x = 0; const end = Date.now() + 300; while (Date.now() < end) x++; console.log(x > 0)"));
        await All(p.Lines);
        await p.Exited.WaitAsync(Guard);
        Assert.True(p.Usage is { PeakMemory: > 1_000_000 } usage && usage.Cpu > TimeSpan.Zero);
    }

    string[] Records() => Directory.GetFiles(Dir.Sub("records"), "*.json");

    [Fact]
    public async Task One_record_exists_while_it_runs_naming_its_owner_and_goes_when_its_tree_is_ended()
    {
        var p = Start(Idles());
        Assert.Contains("tests", File.ReadAllText(Assert.Single(Records())));
        await p.EndTreeAsync().WaitAsync(Guard);
        Assert.Empty(Records());
    }

    [Fact]
    public async Task A_process_that_ends_by_itself_drops_its_record()
    {
        var p = Start(Says("", "", 0));
        await p.Exited.WaitAsync(Guard);
        await p.EndTreeAsync().WaitAsync(Guard);   // nothing left to end: it waits for what follows the exit, the record dropped last
        Assert.Empty(Records());
    }

    [Fact]
    public void A_failure_after_the_start_ends_the_process_and_is_thrown()
    {
        var pidFile = Dir.Sub("pid.txt");
        Directory.Delete(Dir.Sub("records"), true);
        Assert.ThrowsAny<IOException>(() => held.Start(Node($"require('fs').writeFileSync('pid.txt',String(process.pid));{Idle}"), "tests"));
        if (!File.Exists(pidFile)) return;
        using var child = Process.GetProcessById(int.Parse(File.ReadAllText(pidFile)));
        Assert.True(child.WaitForExit(Guard));
    }

    // A host that ends while it starts processes (a test host ending while the fleet's reads after a turn start their agents: the strays of 12-08 and 12-09,
    // `Daoris.Drivers.Stub.exe usage` and `app-server`, their parents gone) leaves none of them running. The program is a copy of ping under a name of this
    // case's own, so what is left is found by its name; one left is waited for to the guard, so one held outside every job fails the case. At most five hosts
    // (before the fix the first left one in each of three runs), and past the second only while ten seconds have not passed.
    [Fact]
    public async Task A_host_that_ends_while_it_starts_processes_leaves_none_of_them_running()
    {
        if (!OperatingSystem.IsWindows()) return;   // the job object is Windows'
        var name = "daoris-started-" + Guid.NewGuid().ToString("N")[..8];
        var program = Dir.Sub(name + ".exe");
        File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), program);
        try
        {
            var clock = Stopwatch.StartNew();
            for (var round = 0; round < 5 && (round < 2 || clock.Elapsed < TimeSpan.FromSeconds(10)); round++)
            {
                using (var host = Process.Start(new ProcessStartInfo("dotnet", [typeof(Program).Assembly.Location, "starts", Dir.Sub("records"), program, "-n", "600", "127.0.0.1"])
                    { UseShellExecute = false, CreateNoWindow = true })!)
                {
                    using var bound = new CancellationTokenSource(Guard);
                    await host.WaitForExitAsync(bound.Token);
                }
                foreach (var left in Process.GetProcessesByName(name))
                    using (left)
                    {
                        using var bound = new CancellationTokenSource(Guard);
                        try { await left.WaitForExitAsync(bound.Token); }   // ended with its job, or never: held outside every job, suspended, nothing resumes it
                        catch (OperationCanceledException) { Assert.Fail($"host {round + 1} left a process it was starting running ({left.Threads[0].WaitReason})"); }
                    }
            }
        }
        finally
        {
            foreach (var left in Process.GetProcessesByName(name)) using (left) left.Kill();
        }
    }

    [Fact]
    public async Task An_npm_program_starts_as_node_plus_its_script_never_the_shim()
    {
        var bin = Dir.Sub("npm-bin");
        Directory.CreateDirectory(Path.Combine(bin, "node_modules", "tool"));
        File.WriteAllText(Path.Combine(bin, "node_modules", "tool", "cli.js"), "console.log(JSON.stringify(process.argv.slice(2)))");
        File.WriteAllText(Path.Combine(bin, "tool.cmd"), """
            @ECHO off
            SETLOCAL
            IF EXIST "%dp0%\node.exe" (SET "_prog=%dp0%\node.exe") ELSE (SET "_prog=node")
            endLocal & goto #_undefined_# 2>NUL || title %COMSPEC% & "%_prog%"  "%dp0%\node_modules\tool\cli.js" %*
            """);
        var env = new Dictionary<string, string?> { ["PATH"] = bin + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH") };
        var p = Start(new ProcessSpec("tool", ["a", "b c"], Dir.Path, env, false, null));
        Assert.Equal("[\"a\",\"b c\"]", await First(p.Lines));
    }

    [Fact]
    public void A_bare_name_with_only_a_cmd_that_is_not_an_npm_shim_is_refused()
    {
        var bin = Dir.Sub("cmd-bin");
        Directory.CreateDirectory(bin);
        File.WriteAllText(Path.Combine(bin, "plain.cmd"), "@echo hi");
        var env = new Dictionary<string, string?> { ["PATH"] = bin };
        Assert.Throws<FileNotFoundException>(() => held.Start(new ProcessSpec("plain", [], Dir.Path, env, false, null), "tests"));
    }
}
