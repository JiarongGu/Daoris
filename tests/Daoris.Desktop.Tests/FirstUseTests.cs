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
    [Theory]
    [InlineData("once", "views.allowedOnce")]
    [InlineData("refuse", "views.declined")]
    public async Task First_use_with_the_configured_Codex_account(string answer, string outcome)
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
            Assert.Equal(answer == "once", await s.HandBack("violet"));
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
            var take = await window.Asks.ReadAsync(bound.Token);
            var card = Assert.Single(window.Permissions([take]).Cards);
            Assert.Equal("views.handBack", card.Prompt?.Key);
            Assert.Equal((id, "hand_back", "violet"), ("session/" + card.Session, Assert.Single(card.Doors), card.Input));
            await Press($"ask/{card.Seq}", "answer", new { answer }, card.Version);
            while (!(rows = window.Open(new(id)).Snapshot!.Rows).Any(r => r.Detail?.Key is "views.state.WaitingOnPerson" or "views.state.Done"))
                await window.Changed.WaitAsync(bound.Token);
            server.Verify();
            Assert.Equal(answer == "once" ? "violet" : null, rows.Single(r => r.Id == id).Evidence.Close?.Result);
            Assert.Equal(outcome, Assert.Single(window.Permissions([]).Receipts).Outcome.Key);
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
