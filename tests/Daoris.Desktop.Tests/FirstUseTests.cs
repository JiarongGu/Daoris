using System.Text.Json;
using Daoris.Configuration;
using Daoris.Hal;
using Daoris.Host;
using Daoris.Views;
using Xunit;
using Server = Daoris.Driver.Codex.Tests.Server;

namespace Daoris.Desktop.Tests;

public sealed partial class DesktopTests
{
    [Fact]
    public async Task First_use_with_the_configured_Codex_account()
    {
        var server = new Server();
        var file = home.Path / Scope.Machine.File(false);
        await server.Files.CreateFolderAsync(file.Parent!.Value);
        await server.Files.CreateFolderAsync(FilePath.Parse("/garden"));
        await server.Files.WriteWholeAsync(file, """
            { "version": 1,
              "accounts": { "codex": [{ "name": "day", "env": { "CODEX_HOME": "/cast" } }] },
              "doors": { "hand_back": { "kind": "act.hand_back@1", "is": "tool" } },
              "roles": { "builder": {
                "cast": { "provider": "codex", "model": "requested", "effort": "high" },
                "env": { "PATH": "/tools" }, "doors": { "hand_back": "ask" }
              } } }
            """u8.ToArray());
        server.Turns = async s =>
        {
            await s.BeginTurn("[instructions]\n\n\nremember");
            await s.Complete(new { type = "agentMessage", id = "a", text = "violet" });
            await s.Finish();
        };
        var ready = new TaskCompletionSource<HostWindow>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var quit = CancellationTokenSource.CreateLinkedTokenSource(bound.Token);
        var running = Fake(home, server).RunAsync(w => ready.SetResult(w), e => throw e, quit.Token);
        try
        {
            var window = await ready.Task.WaitAsync(bound.Token);
            await window.Initial.WaitAsync(bound.Token);
            async Task<PressReply> Press(string row, string verb, object? payload = null, long version = 1)
            {
                var reply = await window.PressAsync(new(row, version, verb, JsonSerializer.SerializeToElement(payload),
                    Guid.NewGuid().ToString()), () => Task.FromResult<string?>("/garden")).WaitAsync(bound.Token);
                Assert.Null(reply.Refusal);
                return reply;
            }
            var folder = (await Press("home", "folder")).Folder;
            var draft = new { folder, role = "builder", text = "remember" };
            var cast = (await Press("home", "preview", draft)).Preview!.Cast;
            Assert.Equal("day", cast.Account);
            var id = "session/" + (await Press("home", "start", draft)).Session;
            IReadOnlyList<Row> rows;
            while (!(rows = window.Open(new("home")).Snapshot!.Rows).Any(r => r.Id == id))
                await window.Changed.WaitAsync(bound.Token);
            while (!(rows = window.Open(new(id)).Snapshot!.Rows).Any(r => r.Text == "violet" || r.Evidence.Close != null))
                await window.Changed.WaitAsync(bound.Token);
            server.Verify();
            Assert.Null(rows.Single(r => r.Id == id).Evidence.Close);
            Assert.Equal(folder, server.ThreadSettings.GetProperty("cwd").GetString());
            Assert.Equal(cast.Model, server.ThreadSettings.GetProperty("model").GetString());
            var turn = rows.Single(r => r.Kind == "turn").Evidence;
            Assert.Equal((cast, "actual", "medium"), (turn.Requested, turn.Ran?.Model, turn.Ran?.Effort));
        }
        finally
        {
            quit.Cancel();
            await running.WaitAsync(TimeSpan.FromSeconds(10));
            server.Verify();
            Assert.Equal(0, server.Processes.Alive);
        }
    }
}
