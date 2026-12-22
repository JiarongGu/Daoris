using System.Runtime.ExceptionServices;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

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
        machine = new(files, processes, new MemoryPaths());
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
            io.TakeStopSignal(() => Task.CompletedTask);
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
        var start = connect == null ? Start : Start with { Doors = Start.Doors.Add("close", new("session.done", "Finish", "result")) };
        var run = await new GrokDriver(new FakeClock()).Open(start, this, machine, ct).WaitAsync(ct);
        var ready = await Next<Ready>();
        Assert.Null(ready.Mark);
        Assert.False(string.IsNullOrEmpty(ready.Tree));
        return run;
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
