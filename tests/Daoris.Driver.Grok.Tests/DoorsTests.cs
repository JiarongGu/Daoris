using System.Diagnostics;
using System.IO.Pipes;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using Daoris.Driver.Acp;
using Daoris.Hal.Protocol;
using Daoris.Runtime;
using Daoris.Testing;
using Xunit;
using static Daoris.Driver.Grok.Tests.Wire;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Grok.Tests;

public sealed partial class RunTests
{
    [Fact]
    public async Task An_interrupted_door_leaves_the_next_turn_its_own_reply()
    {
        string pipe = null!;
        var run = await Open(async () =>
        {
            await Answer("session/prompt");
            await Answer("session/cancel", Stopped(4, "cancelled"));
            await Answer("session/prompt");
            return null;
        }, name => pipe = name);
        await using (run)
        {
            using var peer = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous);
            await peer.ConnectAsync(ct);
            using var read = new StreamReader(peer, leaveOpen: true);

            async Task<ActId> Ask(int turn)
            {
                await run.Turn(turn, new(turn, Entry.Brief, "go"), ct);
                using var write = new StreamWriter(peer, leaveOpen: true) { AutoFlush = true };
                await write.WriteLineAsync("""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"own_close","arguments":{"result":"稿件"}}}""");
                await Next<Ran>();
                var act = await Next<ActProposed>();
                Assert.Equal((3, turn, "own.close", "稿件"), (act.Act.Run, act.Act.Turn, act.Door, act.Input));
                return act.Act;
            }

            var first = await Ask(1);
            await run.Interrupt(1, ct);
            await Next<Usage>();
            await Next<Fill>();
            Assert.Equal(new TurnEnded(1, "interrupted"), await Next<TurnEnded>());
            var cancelled = JsonElement.Parse((await read.ReadLineAsync(ct).AsTask().WaitAsync(TimeSpan.FromSeconds(5)))!);
            Assert.True(cancelled.GetProperty("result").GetProperty("isError").GetBoolean());

            var next = await Ask(2);
            await run.Result(first, ActEnd.Refused, "late", ct);
            await run.Result(next, ActEnd.Refused, "already delivered", ct);
            var reply = JsonElement.Parse((await read.ReadLineAsync(ct))!);
            Assert.True(reply.GetProperty("result").GetProperty("isError").GetBoolean());
            Assert.Equal("already delivered", reply.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString());
            peer.Close();
            Assert.Contains("MCP", (await Next<RunEnded>().WaitAsync(TimeSpan.FromSeconds(5))).Reason);
        }
    }

    /// <summary>A door can wait for a person or a colleague for as long as they take. Meanwhile the program asks whether the tools are still there, calls
    /// another, and may give the first one up.</summary>
    [Fact]
    public async Task A_door_that_waits_holds_back_neither_a_ping_nor_the_next_door()
    {
        string pipe = null!;
        await using var run = await Open(async () =>
        {
            await Answer("session/prompt");
            while (await input.ReadLineAsync(ct) is not null) { }
            return 0;
        }, name => pipe = name);
        using var peer = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous);
        await peer.ConnectAsync(ct);
        using var read = new StreamReader(peer, leaveOpen: true);
        var write = new StreamWriter(peer, leaveOpen: true) { AutoFlush = true };
        // The pipe holds nothing back, so a line is written once the other side reads it.
        Task Says(string line) => write.WriteLineAsync(line).WaitAsync(TimeSpan.FromSeconds(5));
        async Task<JsonElement> Hears(int id)
        {
            var line = JsonElement.Parse((await read.ReadLineAsync(ct).AsTask().WaitAsync(TimeSpan.FromSeconds(5)))!);
            Assert.Equal(id, line.GetProperty("id").GetInt32());
            return line.GetProperty("result");
        }
        async Task<ActId> Calls(int id, string result)
        {
            await Says($$$$"""{"jsonrpc":"2.0","id":{{{{id}}}},"method":"tools/call","params":{"name":"own_close","arguments":{"result":"{{{{result}}}}"}}}""");
            return (await Next<ActProposed>()).Act;
        }

        await run.Turn(1, new(1, Entry.Brief, "go"), ct);
        await Says("""{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"own_close","arguments":{"result":"first"}}}""");
        await Next<Ran>();
        var first = (await Next<ActProposed>()).Act;
        await Says("""{"jsonrpc":"2.0","id":3,"method":"ping"}""");
        await Hears(3);
        var second = await Calls(4, "second");
        await run.Result(second, ActEnd.Done, "kept", ct);
        Assert.Equal("kept", (await Hears(4)).GetProperty("content")[0].GetProperty("text").GetString());

        await Says("""{"jsonrpc":"2.0","method":"notifications/cancelled","params":{"requestId":2}}""");
        await Says("""{"jsonrpc":"2.0","id":5,"method":"ping"}""");
        await Hears(5);
        await run.Result(first, ActEnd.Done, "nobody waits for this", ct);
        await Says("""{"jsonrpc":"2.0","id":6,"method":"ping"}""");
        await Hears(6);
        peer.Close();
        Assert.Contains("MCP", (await Next<RunEnded>().WaitAsync(TimeSpan.FromSeconds(5))).Reason);
    }

    /// <summary>The agent knows only what the session named, and starts it with none of this side's variables.</summary>
    [Fact]
    public async Task The_agent_reaches_the_tools_through_the_host_s_own_program_started_again()
    {
        string pipe = null!;
        await using var run = await Open(() => Task.FromResult<int?>(null), name => pipe = name);
        Assert.Equal((Environment.ProcessPath, AcpTools.Verb, "next"), AcpTools.Child("next") is var (command, args, _) ? (command, args[^2], args[^1]) : default);

        // The runner is not such a program. This assembly's own entry is.
        using var child = Process.Start(new ProcessStartInfo("dotnet", [typeof(RunTests).Assembly.Location, AcpTools.Verb, pipe])
            { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true })!;
        await child.StandardInput.WriteLineAsync("""{"jsonrpc":"2.0","id":1,"method":"tools/list"}""");
        var offered = JsonElement.Parse((await child.StandardOutput.ReadLineAsync(ct))!).GetProperty("result").GetProperty("tools");
        Assert.Equal("own_close", Assert.Single(offered.EnumerateArray()).GetProperty("name").GetString());

        child.StandardInput.Close();
        await child.WaitForExitAsync(ct);
        Assert.Equal((0, "grok MCP disconnected"), (child.ExitCode, (await Next<RunEnded>()).Reason));
    }

    /// <summary>A native plugin loads its own copy of the library beside the host's.</summary>
    [Fact]
    public void A_copy_a_plugin_brings_knows_that_its_host_answers_for_the_tools()
    {
        var copy = new AssemblyLoadContext("plugin").LoadFromAssemblyPath(typeof(AcpTools).Assembly.Location).GetType(typeof(AcpTools).FullName!)!;
        Assert.NotEqual(typeof(AcpTools), copy);
        Assert.NotNull(copy.GetMethod(nameof(AcpTools.Child), BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, ["next"]));
    }

    /// <summary>Started again, such a program would do its own work, and could open the next agent.</summary>
    [Fact]
    public async Task A_program_that_does_not_answer_for_the_tools_is_never_started_for_them()
    {
        AppContext.SetData(AcpTools.Verb, null);
        await files.CreateFolderAsync(Hal.FilePath.Parse("/work"));
        processes.Register("grok", async (program, killed) => await new StreamReader(program.Input).ReadToEndAsync(killed) is "" ? 0 : 1);
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => new GrokDriver(new FakeClock())
            .Open(Start with { Doors = Start.Doors.Add("own.close", new("session.done", "Finish", "result")) }, this, machine, ct));
        Assert.Contains("AcpTools.Enter(args)", refused.Message);
    }

    /// <summary>A program beside this system, where its account lives: neither a pipe nor a program of this system can be told to it.</summary>
    sealed class AtSite(MemoryFiles files, FakeProcesses processes) : Captures.Machine(files, processes, new MemoryPaths(), processes.Clock)
    {
        public (string Program, IReadOnlyList<string> Args, IReadOnlyDictionary<string, string> Env)? Beside { get; private set; }

        public override Task<CallResult<ProgramEnvironment>> EnvironmentAsync(CancellationToken ct) => Task.FromResult(new CallResult<ProgramEnvironment>(null,
            Value: new(new Dictionary<string, string> { ["PATH"] = "/site/bin" }, StringComparison.Ordinal) { Site = new(FakeSites.Garden, FakeSites.Home, [new("", FakeSites.Mount)]) }));

        // The one the run is made of stays the machine's own. The other has a group of its own, as the runtime gives each start.
        public override Task<CallResult<ProgramStarted>> StartAsync(string program, IReadOnlyList<string> args, string folder,
            IReadOnlyDictionary<string, string> env, ProgramGrace grace, CancellationToken ct)
        {
            if (program == "grok") return base.StartAsync(program, args, folder, env, grace, ct);
            Beside = (program, args, env);
            var tree = ((Hal.StartResult.Started)processes.Start(new(program, args, env, Hal.FilePath.Parse(folder)))).Tree;
            return Task.FromResult(new CallResult<ProgramStarted>(null, Value: new("beside/1", tree.Id)
                { Streams = new(tree.Input, tree.Output, tree.Error, () => _ = tree.DisposeAsync()) }));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task At_a_site_the_doors_go_through_a_shell_there_that_starts_once_the_program_has_answered(bool made)
    {
        await using var there = new AtSite(files, processes);
        var shell = new TaskCompletionSource<ProgramIo>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gone = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        processes.Register("/bin/sh", (io, killed) =>
        {
            shell.SetResult(io);
            return gone.Task.WaitAsync(killed);
        });
        await files.CreateFolderAsync(Hal.FilePath.Parse("/work"));
        JsonElement server = default;
        processes.Register("grok", async (program, _) =>
        {
            io = program;
            using var reader = input = new StreamReader(io.Input, leaveOpen: true);
            var hello = await Read();
            Assert.Null(there.Beside);   // or a program that is not installed there would be told by the shell's name
            await Send(Initialized);
            server = Assert.Single((await Answer("session/new", Created())).GetProperty("params").GetProperty("mcpServers").EnumerateArray().ToArray());
            var held = await shell.Task;
            if (!made)
            {
                await held.Error.WriteAsync("mkdir: read-only\n"u8.ToArray());
                gone.SetResult(1);
            }
            else
            {
                await Send("""{"method":"_x.ai/mcp/server_status","params":{"name":"daoris","status":"ready"}}""");
                await Answer("session/set_config_option", Configured(3));
                await Answer("session/prompt");
            }
            while (await input.ReadLineAsync(ct) is not null) { }
            return 0;
        });
        var opening = new GrokDriver(new FakeClock()).Open(Start with { Doors = Start.Doors.Add("own.close", new("session.done", "Finish", "result")) }, this, there, ct);
        if (!made)
        {
            await opening.WaitAsync(ct);
            Assert.Equal("grok MCP disconnected: mkdir: read-only", (await Next<RunEnded>()).Reason);
            return;
        }
        await using var run = await opening.WaitAsync(ct);
        await Next<Ready>();

        // The program starts its end with the shell of the site, and both ends are given the one place to meet.
        var (program, args, env) = there.Beside!.Value;
        var child = server.GetProperty("args").EnumerateArray().Select(a => a.GetString()!).ToArray();
        Assert.Equal(("/bin/sh", "/bin/sh", "/site/bin"), (program, server.GetProperty("command").GetString(), env["PATH"]));
        Assert.Equal(args[^1], child[^1]);

        await run.Turn(1, new(1, Entry.Brief, "go"), ct);
        var held = await shell.Task;
        using var answers = new StreamReader(held.Input, leaveOpen: true);
        await held.Output.WriteAsync("""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"own_close","arguments":{"result":"稿件"}}}"""u8.ToArray());
        await held.Output.WriteAsync("\n"u8.ToArray());
        await Next<Ran>();
        var act = await Next<ActProposed>();
        Assert.Equal(("own.close", "稿件"), (act.Door, act.Input));
        await run.Result(act.Act, ActEnd.Refused, "not yet", ct);
        Assert.Contains("not yet", await answers.ReadLineAsync(ct));

        gone.SetResult(0);
        Assert.Equal("grok MCP disconnected", (await Next<RunEnded>().WaitAsync(TimeSpan.FromSeconds(5))).Reason);
    }
}
