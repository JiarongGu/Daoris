using System.Runtime.ExceptionServices;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

using Daoris.Driver.Acp;
using Daoris.Hal.Protocol;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Testing;
using Xunit;
using static Daoris.Driver.Grok.Tests.Wire;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Grok.Tests;

/// <summary>The driver over a stand-in Grok speaking the recorded lines on in-memory pipes.</summary>
public sealed partial class RunTests : IRunSink, IAsyncDisposable
{
    readonly CancellationToken ct = Patience.Token;
    readonly Channel<Report> reports = Channel.CreateUnbounded<Report>();
    readonly MemoryFiles files = new();
    readonly FakeProcesses processes;
    readonly Captures.Machine machine;
    ExceptionDispatchInfo? failure;
    StreamReader input = null!;
    ProgramIo io = null!;

    public RunTests()
    {
        processes = new(files) { RequiredEnvironment = new Dictionary<string, string> { ["SystemRoot"] = "required" } };
        machine = new(files, processes, new MemoryPaths(), processes.Clock);
        AcpTools.Enter([]);
    }

    void IRunSink.Report(Report report) => reports.Writer.TryWrite(report);
    async Task<T> Next<T>() where T : Report => Assert.IsType<T>(await reports.Reader.ReadAsync(ct));

    public async ValueTask DisposeAsync()
    {
        await machine.DisposeAsync();
        failure?.Throw();
    }

    async Task<IRun> Open(Func<Task<int?>> grok, Action<string>? connect = null)
    {
        await files.CreateFolderAsync(Daoris.Hal.FilePath.Parse("/work"));
        processes.Register("grok", async (program, killed) =>
        {
            io = program;
            using var reader = input = new StreamReader(io.Input, leaveOpen: true);
            try
            {
                Assert.Equal<string>(["agent", "--no-leader", "stdio"], io.Arguments);
                await Answer("initialize", Initialized);
                var created = await Answer("session/new", Created());
                var servers = created.GetProperty("params").GetProperty("mcpServers").EnumerateArray();
                if (connect == null) Assert.Empty(servers);
                else
                {
                    connect(Assert.Single(servers).GetProperty("args").EnumerateArray().Last().GetString()!);
                    await Send("""{"method":"_x.ai/mcp/server_status","params":{"name":"daoris","status":"ready"}}""");
                }
                await Answer("session/set_config_option", Configured(3));
                if (await grok() is { } exit) return exit;
                Assert.Null(await input.ReadLineAsync(ct));
                return 0;
            }
            catch (Exception error)
            {
                failure = ExceptionDispatchInfo.Capture(error);
                return 1;
            }
        });
        var start = connect == null ? Start : Start with { Doors = Start.Doors.Add("own.close", new("session.done", "Finish", "result")) };
        var run = await new GrokDriver(new FakeClock()).Open(start, this, machine, ct).WaitAsync(ct);
        var ready = await Next<Ready>();
        Assert.Null(ready.Mark);
        Assert.False(string.IsNullOrEmpty(ready.Tree));
        return run;
    }

    /// <summary>A server of the person's own can take its time, and the first turn does not wait for ever.</summary>
    [Fact]
    public async Task A_run_is_ready_without_a_server_of_the_project_that_is_slow_to_start()
    {
        await files.CreateFolderAsync(Daoris.Hal.FilePath.Parse("/work"));
        await files.WriteWholeAsync(Daoris.Hal.FilePath.Parse("/work/.mcp.json"), """{ "mcpServers": { "maps": { "command": "maps" } } }"""u8.ToArray());
        processes.Register("grok", async (program, killed) =>
        {
            io = program;
            using var reader = input = new StreamReader(io.Input, leaveOpen: true);
            await Answer("initialize", Initialized);
            await Answer("session/new", Created());
            await Answer("session/set_config_option", Configured(3));
            return await input.ReadLineAsync(ct) is null ? 0 : 1;
        });
        var clock = new FakeClock();
        var opening = new GrokDriver(clock).Open(Start with { Setup = new([], [Configuration.SetupPart.Mcp]) }, this, machine, ct);
        await clock.UntilWaiting(clock.Now.AddMilliseconds(250), ct);
        clock.Now = clock.Now.AddSeconds(10);
        var run = await opening.WaitAsync(ct);
        Assert.Equal(("maps", "starting"), (await Next<Ready>()).Brought.Single() is var maps ? (maps.Name, maps.Detail) : default);
        await run.DisposeAsync().AsTask().WaitAsync(ct);
        Assert.Equal(0, (await Next<RunEnded>()).Exit);
    }

    /// <summary>One start of a program for its account, on this machine.</summary>
    sealed class Checking(IMachine machine) : AccountProcess
    {
        public override string Folder => "/work";
        public override async Task<T> RunAsync<T>(string[] command, Func<ProgramStreams, Func<Task<double?>>, CancellationToken, Task<T>> exchange, CancellationToken ct)
        {
            using var streams = (await machine.StartAsync(command[0], command[1..], Folder, new Dictionary<string, string>(), ProgramGrace.AtInputsEnd, ct)).Value!.Streams!;
            return await exchange(streams, () => Task.FromResult<double?>(0), ct);
        }
    }

    /// <summary>A check of the account and a run say the same of one program. It may write a line that is no message, or hold its answer until its own
    /// request has one, and still works for both. One of another version works for neither.</summary>
    [Theory]
    [InlineData("writes")]
    [InlineData("asks")]
    [InlineData("differs")]
    public async Task A_described_program_is_met_in_a_check_of_its_account_as_in_a_run(string how)
    {
        await files.CreateFolderAsync(Daoris.Hal.FilePath.Parse("/work"));
        var starts = 0;
        processes.Register("plot", async (program, killed) =>
        {
            starts++;
            io = program;
            using var reader = input = new StreamReader(io.Input, leaveOpen: true);
            if (how == "writes") await Send("plot is starting");
            await Answer("initialize", Fill("""{"id":1,"result":{"protocolVersion":@VERSION@,"authMethods":[{"id":"own"}]}}""", ("@VERSION@", how == "differs" ? "2" : "1")));
            if (await input.ReadLineAsync(ct) is null) return 0;
            if (how == "asks")
            {
                await Send("""{"id":"r","method":"fs/read_text_file","params":{"path":"/work/a"}}""");
                Assert.Equal(-32601, (await Read()).GetProperty("error").GetProperty("code").GetInt32());
            }
            await Send(Created().Replace("grok-4.7", "sky"));
            if (await input.ReadLineAsync(ct) is null) return 0;
            await Send(Configured(3).Replace("grok-4.7", "sky"));
            return await input.ReadLineAsync(ct) is null ? 0 : 1;
        });
        var driver = new AcpDriver(AcpProgram.Read("""{ "name": "plot", "command": ["plot", "acp"] }"""), new FakeClock());
        Task<AccountReport> Check() => driver.Accounts.Read(new Checking(machine), false, _ => { }, ct);
        Task<IRun> Run() => driver.Open(Start with { Cast = new("plot", "sky", null) }, this, machine, ct);
        if (how == "differs")
        {
            await Assert.ThrowsAsync<IOException>(Check);
            await Run();
            Assert.Contains("another ACP version", (await Next<RunEnded>()).Reason);
            return;
        }
        var report = await Check();
        Assert.Equal((AccountPhase.SignedIn, "sky"), (report.Phase, report.Models![0]));
        Assert.Equal(1, starts);
        var run = await Run();
        Assert.Equal("sky", (await Next<Ready>()).Expects!.Model);
        if (how == "writes") await Next<Malformed>();
        await run.DisposeAsync().AsTask().WaitAsync(ct);
        Assert.Equal(2, starts);
    }

    /// <summary>The check goes through the models in the one session it opened. A model the program would not go to, and those after the time is up, stay
    /// open, and a written description fills in only what the program leaves out.</summary>
    [Fact]
    public async Task A_check_can_ask_a_described_program_for_the_efforts_of_each_model()
    {
        await files.CreateFolderAsync(Daoris.Hal.FilePath.Parse("/work"));
        var clock = new FakeClock();
        List<string> asked = [];
        static string Now(string model, params string[] efforts) => JsonSerializer.Serialize(new[]
        {
            new { id = "model", category = "model", type = "select", currentValue = model, options = new[] { "a", "b", "c", "d", "e", "f" }.Select(v => new { value = v }) },
            new { id = "effort", category = "thought_level", type = "select", currentValue = efforts.FirstOrDefault() ?? "", options = efforts.Select(v => new { value = v }) },
        }[..(efforts.Length > 0 ? 2 : 1)]);
        processes.Register("plot", async (program, killed) =>
        {
            io = program;
            using var reader = input = new StreamReader(io.Input, leaveOpen: true);
            await Answer("initialize", """{"id":1,"result":{"protocolVersion":1,"agentCapabilities":{"sessionCapabilities":{"delete":{}}}}}""");
            await Answer("session/new", Took(2, Now("a", "high", "low")).Replace("\"result\":{", "\"result\":{\"sessionId\":\"s\","));
            while (await input.ReadLineAsync(ct) is { } line)
            {
                var request = JsonElement.Parse(line);
                var id = request.GetProperty("id").GetInt32();
                var model = request.GetProperty("params").TryGetProperty("value", out var value) ? value.GetString()! : request.GetProperty("method").GetString()!;
                asked.Add(model);
                if (model == "e") clock.Now = clock.Now.AddMinutes(1);
                await Send(model switch
                {
                    // It stays on the model before.
                    "b" or "c" => Took(id, Now("b", "max", "min")),
                    "e" => Took(id, Now("e")),
                    _ => Took(id, "[]"),
                });
            }
            return 0;
        });
        var driver = new AcpDriver(AcpProgram.Read("""
            { "name": "plot", "command": ["plot"], "eachModel": true, "models": [{ "name": "a", "window": 9, "efforts": ["x"] }, { "name": "d", "efforts": ["y"], "defaultEffort": "y" }] }
            """), clock);
        var catalog = (await driver.Accounts.Read(new Checking(machine), false, _ => { }, ct)).Catalog!;
        Assert.Equal(["b", "c", "e", "session/delete"], asked);
        Assert.Equal(["a high low, high", "b max min, ", "c open, ", "d y, y", "e , ", "f open, "],
            catalog.Select(m => $"{m.Name} {(m.Efforts is { } efforts ? string.Join(' ', efforts) : "open")}, {m.DefaultEffort}"));
        Assert.Equal(9, catalog[0].Window);
    }

    async Task<JsonElement> Read() => JsonElement.Parse(Assert.IsType<string>(await input.ReadLineAsync(ct)));

    async Task<JsonElement> Answer(string method, string? reply = null)
    {
        var request = await Read();
        Assert.Equal(method, request.GetProperty("method").GetString());
        if (reply != null) await Send(reply);
        return request;
    }

    Task Send(string line) => io.Output.WriteAsync(Encoding.UTF8.GetBytes(line + "\n"), ct).AsTask();

    [Fact]
    public async Task A_run_prompts_routes_a_decision_takes_no_mid_turn_message_and_cancels_its_turn()
    {
        var granted = new TaskCompletionSource<JsonElement>();
        var run = await Open(async () =>
        {
            var prompt = await Answer("session/prompt");
            Assert.Equal(4, prompt.GetProperty("id").GetInt32());
            Assert.Equal("seed\n\ngo", prompt.GetProperty("params").GetProperty("prompt")[0].GetProperty("text").GetString());
            await Send(Said("Running it."));
            await Send(ToolCall);
            await Send(Permission);
            granted.SetResult(await Read());
            await Send(Completed("ok"));
            await Send(Stopped(4));

            await Answer("session/prompt");
            await Send(Thought("thinking"));
            await Answer("session/cancel");
            await Send(Stopped(5, "cancelled"));
            return null;
        });
        try
        {
            await run.Turn(1, new(1, Entry.Brief, "go"), ct).WaitAsync(ct);
            Assert.Equal(("grok-4.7", "low"), (await Next<Ran>()) is var ran ? (ran.Model, ran.Effort) : default);
            await Next<Partial>();
            await Next<Text>();
            var act = await Next<ActProposed>();
            Assert.True(act.NeedsDecision);
            await run.Say(1, new(2, Entry.Message, "late", From: RuntimeProtocol.Person), ct).WaitAsync(ct);
            Assert.Equal(2, (await Next<SayNotTaken>()).Entry);
            await run.Decide(act.Act, true, null, ct);
            Assert.Equal("ok", (await Next<ActDone>()).Result);
            await Next<Usage>();
            await Next<Fill>();
            Assert.Equal("yielded", (await Next<TurnEnded>()).Reason);
            Assert.Equal("allow-once", (await granted.Task.WaitAsync(ct)).GetProperty("result").GetProperty("outcome").GetProperty("optionId").GetString());

            await run.Turn(2, new(3, Entry.Brief, "more"), ct).WaitAsync(ct);
            Assert.Equal(2, (await Next<Ran>()).Turn);
            await run.Interrupt(2, ct).WaitAsync(ct);
            await Next<Thought>();
            await Next<Usage>();
            await Next<Fill>();
            Assert.Equal(new TurnEnded(2, "interrupted"), await Next<TurnEnded>());
        }
        finally { await run.DisposeAsync().AsTask().WaitAsync(ct); }
        Assert.Equal(0, (await Next<RunEnded>()).Exit);
        Assert.False(reports.Reader.TryRead(out _));
    }

    /// <summary>The seed is in the session already, so the next prompt is the new words alone.</summary>
    [Fact]
    public async Task Another_effort_stays_in_the_session_and_one_it_keeps_from_is_refused_there()
    {
        var run = await Open(async () =>
        {
            await Answer("session/prompt");
            await Send(Stopped(4));
            await Answer("session/set_config_option", Configured(5, effort: "xhigh"));
            await Answer("session/set_config_option", Configured(6, effort: "xhigh"));
            var prompt = await Answer("session/prompt");
            Assert.Equal("more", prompt.GetProperty("params").GetProperty("prompt")[0].GetProperty("text").GetString());
            await Send(Stopped(7));
            return null;
        });
        async Task<string?> Turn(int turn, string text)
        {
            await run.Turn(turn, new(turn, Entry.Brief, text), ct).WaitAsync(ct);
            var ran = await Next<Ran>();
            await Next<Usage>();
            await Next<Fill>();
            await Next<TurnEnded>();
            return ran.Effort;
        }
        await using (run)
        {
            Assert.Equal("low", await Turn(1, "go"));
            var effort = (IEffortRun)run;
            Assert.True(await effort.SetEffort("xhigh", ct).WaitAsync(ct));
            Assert.Contains("kept xhigh", (await Assert.ThrowsAsync<InvalidOperationException>(() => effort.SetEffort("medium", ct).WaitAsync(ct))).Message);
            Assert.Equal("xhigh", await Turn(2, "more"));
        }
        Assert.Equal(0, (await Next<RunEnded>()).Exit);
    }

    [Fact]
    public async Task The_session_window_takes_precedence_and_a_model_can_name_its_size_without_a_count()
    {
        var run = await Open(async () =>
        {
            await Answer("session/prompt");
            await Send(Update(new { sessionUpdate = "usage_update", used = 12_345, size = 500_000 }));
            await Send(Stopped(4));
            await Answer("session/prompt");
            await Send(Stopped(5, model: "grok-4.6").Replace("\"totalTokens\":18389,", ""));
            return null;
        });
        try
        {
            await run.Turn(1, new(1, Entry.Brief, "go"), ct).WaitAsync(ct);
            await Next<Ran>();
            Assert.Equal(500_000, (await Next<Fill>()).Window);
            await Next<Usage>();
            await Next<TurnEnded>();

            await run.Turn(2, new(2, Entry.Message, "next", From: RuntimeProtocol.Person), ct).WaitAsync(ct);
            Assert.Equal("grok-4.6", (await Next<Ran>()).Model);
            await Next<Usage>();
            var capacity = await Next<Fill>();
            Assert.Equal(new Fill(2, null, 256_000, "grok-4.6"), capacity);
            await Next<TurnEnded>();
        }
        finally { await run.DisposeAsync().AsTask().WaitAsync(ct); }
    }

    [Fact]
    public async Task A_run_whose_grok_ends_mid_turn_is_lost_with_its_last_lines()
    {
        var run = await Open(async () =>
        {
            await Answer("session/prompt");
            await Send("{?");
            return 17;
        });
        await using (run)
        {
            await run.Turn(1, new(1, Entry.Brief, "go"), ct).WaitAsync(ct);
            Assert.Equal("{?", (await Next<Malformed>()).Raw);
            var end = await Next<RunEnded>();
            Assert.Equal(17, end.Exit);
            Assert.Contains("{?", end.LastLines!.Value);
        }
        Assert.False(reports.Reader.TryRead(out _));
    }
}
