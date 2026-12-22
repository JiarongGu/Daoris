using System.IO.Pipes;
using System.Text.Json;
using Daoris.Runtime;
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
                await write.WriteLineAsync("""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"close","arguments":{"result":"稿件"}}}""");
                await Next<Ran>();
                var act = await Next<ActProposed>();
                Assert.Equal((3, turn, "close", "稿件"), (act.Act.Run, act.Act.Turn, act.Door, act.Input));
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
}
