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
    public async Task First_use_keeps_the_Codex_conversation_and_the_door_decision_across_quit(string answer, string outcome)
    {
        var server = new Server();
        var file = home.Path / Scope.Machine.File(false);
        await server.Files.CreateFolderAsync(file.Parent!.Value);
        await server.Files.CreateFolderAsync(FilePath.Parse("/garden"));
        var settings = """
            { "version": 1,
              "accounts": { "codex": [{ "name": "day", "env": { "CODEX_HOME": "/cast" } }] },
              "doors": { "hand_back": { "kind": "act.hand_back@1", "is": "tool" } },
              "roles": { "incomplete": { "cast": { "provider": "codex", "model": "requested" } },
                "unnamed": { "cast": { "provider": "codex" } }, "builder": {
                "cast": { "provider": "codex", "model": "requested", "effort": "high" },
                "env": { "PATH": "/tools" }, "doors": { "hand_back": "ask" }
              } } }
            """u8.ToArray();
        var id = "";
        var allowed = answer == "once";
        server.Turns = async s =>
        {
            await s.BeginTurn("[instructions]\n\n\nremember");
            Assert.Equal(allowed, await s.HandBack("violet"));
            await s.Complete(new { type = "agentMessage", id = "a", text = "violet" });
            await s.Finish();
            if (allowed) return;
            s.TurnId = "second";
            await s.BeginTurn("count", confirm: false);
            await s.Send(JsonSerializer.Serialize(new { id = await s.Interrupt(), result = new { } }));
            await s.Finish("interrupted");
        };

        await Visit(async window =>
        {
            await server.Files.WriteWholeAsync(file, settings, bound.Token);
            async Task<PressReply> Press(string row, string verb, object? payload = null, long version = 1)
            {
                var reply = await window.PressAsync(new(row, version, verb, JsonSerializer.SerializeToElement(payload),
                    Guid.NewGuid().ToString()), () => Task.FromResult<string?>("/garden")).WaitAsync(bound.Token);
                Assert.Null(reply.Refusal);
                return reply;
            }
            async Task<IReadOnlyList<Row>> Until(string place, Func<Row, bool> seen)
            {
                while (true)
                {
                    var current = window.Open(new(place)).Snapshot!.Rows;
                    server.Verify();
                    if (current.Any(seen)) return current;
                    await window.Changed.WaitAsync(bound.Token);
                }
            }

            var folder = (await Press("home", "folder")).Folder;
            var draft = new { folder, role = "builder", text = "remember" };
            async Task<RolePreview> Preview(string role) => (await Press("home", "preview", draft with { role = role })).Preview!;
            RolePreview preview;
            do { preview = await Preview("builder"); } while (preview.Cast.Provider is null);
            Assert.Null(preview.Missing);
            Assert.Equal("hand_back", Assert.Single(preview.Asking));
            Assert.Equal("/cast", preview.Origins["env.CODEX_HOME"].Value);
            Assert.Equal("ask", preview.Origins["doors.hand_back"].Value);
            Assert.Equal("PATH", (await Preview("incomplete")).Missing?.Args?["variables"]);
            Assert.Equal("views.needModel", (await Preview("unnamed")).Missing?.Key);
            var cast = preview.Cast;
            Assert.Equal("day", cast.Account);
            id = "session/" + (await Press("home", "start", draft)).Session;
            await Until("home", r => r.Id == id);
            var take = await window.Asks.ReadAsync(bound.Token);
            var card = Assert.Single(window.Permissions([take]).Cards);
            Assert.Equal(server.Processes.Clock.GetUtcNow().AddMinutes(5), card.Deadline);
            Assert.Equal("views.handBack", card.Prompt?.Key);
            Assert.Equal((id, "hand_back", "violet"), ("session/" + card.Session, Assert.Single(card.Doors), card.Input));
            await Press($"ask/{card.Seq}", "answer", new { answer }, card.Version);
            var rows = await Until(id, r => r.Detail?.Key == (allowed ? "views.state.Done" : "views.state.WaitingOnPerson"));
            Assert.Equal(allowed ? "violet" : null, rows.Single(r => r.Id == id).Evidence.Close?.Result);
            Assert.Equal(outcome, Assert.Single(window.Permissions([]).Receipts).Outcome.Key);
            Assert.Equal(("/tools", "/cast"), (server.LaunchEnvironment["PATH"], server.LaunchEnvironment["CODEX_HOME"]));
            Assert.Equal(folder, server.ThreadSettings.GetProperty("cwd").GetString());
            Assert.Equal(cast.Model, server.ThreadSettings.GetProperty("model").GetString());
            Assert.Equal(cast.Effort, server.ThreadSettings.GetProperty("config").GetProperty("model_reasoning_effort").GetString());
            var turn = rows.Single(r => r.Kind == "turn").Evidence;
            Assert.Null(rows.Single(r => r.Kind == "run").Evidence.Opening!.Limit);
            Assert.Equal((cast, "actual", "medium"), (turn.Requested, turn.Ran?.Model, turn.Ran?.Effort));
            if (allowed) return;
            await Press(id, "send", new { text = "count" });
            await Until(id, r => r.Acts.Contains("interrupt"));
            await Press(id, "interrupt");
            await Press(id, "stop");
            await Until(id, r => r.Detail?.Key == "views.state.Stopped");
            server.Turns = async s =>
            {
                s.TurnId = "third";
                await s.BeginTurn("[message]\ncount\n\nrecall");
                await s.Complete(new { type = "agentMessage", id = "b", text = "still violet" });
                await s.Finish();
            };
            await Press(id, "resume");
            await Press(id, "send", new { text = "recall" });
            await Until(id, r => r.Evidence.End?.Turn == 3);
        });
        await Visit(async window =>
        {
            var header = (await window.Initial).Rows.Single(r => r.Id == id);
            var rows = window.Open(new(id)).Snapshot!.Rows;
            Assert.Equal("actual", rows.First(r => r.Kind == "turn").Evidence.Ran?.Model);
            Assert.Equal(outcome, Assert.Single(window.Permissions([]).Receipts).Outcome.Key);
            if (allowed) Assert.Equal("violet", header.Evidence.Close?.Result);
            else
            {
                Assert.Equal(1, server.Resumes);
                Assert.Equal("still violet", header.Latest);
                Assert.Contains("send", header.Acts);
                Assert.Equal("views.noReport", rows.Single(r => r.Evidence.End?.Reason == "interrupted").Detail?.Key);
            }
        });

        async Task Visit(Func<HostWindow, Task> visit)
        {
            var ready = new TaskCompletionSource<HostWindow>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var quit = CancellationTokenSource.CreateLinkedTokenSource(bound.Token);
            var running = Fake(home, server).RunAsync(w => ready.SetResult(w), e => throw e, quit.Token);
            try
            {
                var window = await ready.Task.WaitAsync(bound.Token);
                await window.Initial.WaitAsync(bound.Token);
                await visit(window);
            }
            finally
            {
                quit.Cancel();
                await running.WaitAsync(TimeSpan.FromSeconds(10));
                Assert.Equal(0, server.Processes.Alive);
            }
            server.Verify();
        }
    }
}
