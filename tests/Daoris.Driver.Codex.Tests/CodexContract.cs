using System.Text.Json;
using Daoris.Runtime;
using Daoris.Runtime.Tests;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.Tests.DriverContract;

namespace Daoris.Driver.Codex.Tests;

public sealed class CodexContract : DriverContract, IAsyncLifetime
{
    readonly Server server = new();

    protected override Trial Arrange(Scene scene, ActClass? act)
    {
        server.Silent = scene == Scene.Cancel;
        server.Turns = s => s.Exercise(scene, act);
        var driver = Server.Driver(new FakeClock());
        if (scene == Scene.RefusedMark) Assert.True(driver.Describe().Resumes);
        return new(driver, server.Machine, () => server.Doors, () => server.Effects, () => null,
            () => server.Launches, server.Launched.Task, () => server.Processes.Alive > 0, Env: Server.Environment);
    }

    public Task InitializeAsync() => Task.CompletedTask;
    public async Task DisposeAsync()
    {
        await server.Machine.DisposeAsync();
        server.Verify();
    }
}

sealed partial class Server
{
    public static System.Collections.Immutable.ImmutableSortedDictionary<string, string> Environment => Start.Env;

    public async Task Exercise(Scene scene, ActClass? act)
    {
        await BeginTurn();
        if (scene == Scene.Broken)
        {
            await Send("{?");
            Exit = 17;
            return;
        }
        if (scene == Scene.Interrupt)
        {
            var first = await Interrupt();
            await Finish("interrupted");
            TurnId = "second";
            await BeginTurn();
            await Send(JsonSerializer.Serialize(new { id = first, result = new { } }));
            await Send(JsonSerializer.Serialize(new { id = await Interrupt(), result = new { } }));
            await Finish("interrupted");
            return;
        }
        if (act == ActClass.Door)
        {
            await Send(Event("DynamicToolCallParams", new { threadId, turnId, callId = "c", tool = Session.HandBack,
                arguments = new { result = HandBackResult } }, 3));
            var reply = await Read();
            Assert.Equal(3, reply.GetProperty("id").GetInt32());
            Check("DynamicToolCallResponse", reply.GetProperty("result"));
            if (reply.Field("result").Flag("success")) Effects.Add(new(1, 1, "door:c"));
        }
        else
        {
            object Item(string id, string status) => act switch
            {
                ActClass.Read => new { type = "imageView", id, path = "pic" },
                ActClass.Write => new { type = "fileChange", id, status, changes = Array.Empty<object>() },
                ActClass.Run => new { type = "commandExecution", id, command = "list", cwd = "/work", commandActions = Array.Empty<object>(), status },
                ActClass.Fetch => new { type = "webSearch", id, query = "docs" },
                ActClass.Helper => new { type = "subAgentActivity", id, agentPath = "child", agentThreadId = "other", kind = "started" },
                ActClass.Other => new { type = "sleep", id, durationMs = 1 },
                _ => throw new InvalidOperationException()
            };
            foreach (var id in new[] { "a", "b" })
            {
                await Send(Event("ItemStartedNotification", new { threadId, turnId, item = Item(id, "inProgress"), startedAtMs = 1 }));
                if (act != ActClass.Write) continue;
                await Send(Event("FileChangeRequestApprovalParams", new { threadId, turnId, itemId = id, startedAtMs = 1 }, id));
                var reply = await Read();
                Assert.Equal((id, "accept"), (reply.Name("id"), reply.Field("result").Name("decision")));
            }
            foreach (var id in new[] { "b", "a" })
            {
                Effects.Add(new(1, 1, "item:" + id));
                await Complete(Item(id, "completed"));
            }
        }
        await Finish();
    }
}
