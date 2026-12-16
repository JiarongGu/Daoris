using System.Text.Json;
using Daoris.Configuration;
using Daoris.Hal;
using Daoris.Host;
using Daoris.Testing;
using Daoris.Views;
using Xunit;

namespace Daoris.Desktop.Tests;

public sealed partial class DesktopTests
{
    [Fact]
    public async Task First_use_keeps_the_Codex_conversation_and_both_door_decisions_across_quit()
    {
        var server = new CodexServer(bound.Token) { Profile = _ => new { id = ":read-only" } };
        var file = home.Path / Scope.Machine.File(false);
        await server.Files.CreateFolderAsync(file.Parent!.Value);
        await server.Files.CreateFolderAsync(FilePath.Parse("/work/garden"));
        var guide = await File.ReadAllTextAsync(Path.Combine(Root(), "docs/rebuild/46-thin-window.md"), bound.Token);
        var settings = guide.Split("```json")[1].Split("```")[0].Replace("<signed-in home>", "/agent-home/codex")
            .Replace("<tool directories>", "/work/tools").Replace("<available model id>", "requested");
        var id = "";
        HostWindow window = null!;
        long refused = 0, allowed = 0;
        server.Turns = async s =>
        {
            await s.BeginTurn("[instructions]\n\n\nremember");
            Assert.False(await s.HandBack("violet"));
            await s.Complete(new { type = "agentMessage", id = "a", text = "violet" });
            await s.Usage(s.TurnId, 31_000, 0, 12, 128_000);
            await s.Finish();
            s.TurnId = "second";
            await s.BeginTurn("count", confirm: false);
            await s.Send(JsonSerializer.Serialize(new { id = await s.Interrupt(), result = new { } }));
            await s.Finish("interrupted");
        };

        async Task<PressReply> Press(string row, string verb, object? payload = null, long version = 1)
        {
            var reply = await window.PressAsync(new(row, version, verb, JsonSerializer.SerializeToElement(payload),
                Guid.NewGuid().ToString()), () => Task.FromResult<string?>("/work/garden")).WaitAsync(bound.Token);
            Assert.Null(reply.Refusal);
            return reply;
        }
        async Task<IReadOnlyList<Row>> Until(Func<Row, bool> seen)
        {
            while (true)
            {
                var current = window.Open(new(id)).Snapshot!.Rows;
                server.Verify();
                if (current.Any(seen)) return current;
                await window.Changed.WaitAsync(bound.Token);
            }
        }
        async Task<long> Answer(string answer)
        {
            var take = await window.Asks.ReadAsync(bound.Token);
            var card = Permission.Live(take);
            Assert.False(card.DeliversRefusalReason);
            Assert.Equal(server.Processes.Clock.GetUtcNow().AddMinutes(5), card.Deadline);
            Assert.Equal((id, "hand_back", "violet"), ("session/" + card.Session, Assert.Single(card.Doors), card.Input));
            await Press($"ask/{card.Seq}", "answer", new { answer }, card.Version);
            return card.Seq;
        }
        void Finished(Row header)
        {
            Assert.Equal("violet", header.Evidence.Close?.Result);
            Assert.DoesNotContain("send", header.Acts);
            Assert.Equal([(allowed, "views.allowedOnce"), (refused, "views.declined")],
                window.Open(new(id)).Snapshot!.Rows.Where(r => r.Receipt != null).Select(r => (r.Receipt!.Card.Seq, r.Receipt.Outcome.Key)));
        }

        await Visit(async () =>
        {
            Assert.NotNull(window.Open(new("home")).Snapshot);
            var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void Read(FilePath path) { if (path == file) loaded.TrySetResult(); }
            server.Files.ReadFile += Read;
            try
            {
                await server.Files.WriteWholeAsync(file, System.Text.Encoding.UTF8.GetBytes(settings), bound.Token);
                // Configuration serves preview on the same loop that finishes this reload.
                await loaded.Task.WaitAsync(bound.Token);
            }
            finally { server.Files.ReadFile -= Read; }
            var folder = (await Press("home", "folder")).Folder;
            var draft = new { folder, role = "builder", text = "remember" };
            var preview = (await Press("home", "preview", draft)).Preview!;
            Assert.Equal("hand_back", Assert.Single(preview.Asking));
            Assert.Equal("day", preview.Cast.Account);
            id = "session/" + (await Press("home", "start", draft)).Session;
            refused = await Answer("refuse");
            var rows = await Until(r => r.Detail?.Key == "views.state.WaitingOnPerson");
            Assert.Equal("views.declined", Assert.Single(rows, r => r.Receipt != null).Receipt!.Outcome.Key);
            var turn = rows.Single(r => r.Kind == "turn").Evidence;
            Assert.Null(rows.Single(r => r.Kind == "run").Evidence.Opening!.Limit);
            Assert.Equal((preview.Cast, "actual", "medium"), (turn.Requested, turn.Ran?.Model, turn.Ran?.Effort));
            await Press(id, "send", new { text = "count" });
            await Until(r => r.Acts.Contains("interrupt"));
            await Press(id, "interrupt");
            await Press(id, "stop");
            await Until(r => r.Detail?.Key == "views.state.Stopped");
            server.Turns = async s =>
            {
                s.TurnId = "third";
                await s.BeginTurn("[message]\ncount\n\nrecall");
                await s.Complete(new { type = "agentMessage", id = "b", text = "still violet" });
                await s.Finish();
            };
            await Press(id, "resume");
            await Press(id, "send", new { text = "recall" });
            await Until(r => r.Evidence.End?.Turn == 3);
            await Until(r => r.Id == id && r.Acts.Contains("send") && r.Latest == "still violet");
        });
        server.Turns = async s =>
        {
            s.TurnId = "fourth";
            await s.BeginTurn("finish");
            Assert.True(await s.HandBack("violet"));
            await s.Finish();
        };
        await Visit(async () =>
        {
            var header = window.Open(new("home")).Snapshot!.Rows.Single(r => r.Id == id);
            var rows = window.Open(new(id)).Snapshot!.Rows;
            Assert.Equal("actual", rows.First(r => r.Kind == "turn").Evidence.Ran?.Model);
            var older = Assert.Single(rows, r => r.Receipt != null).Receipt!;
            Assert.Equal((refused, "views.declined"), (older.Card.Seq, older.Outcome.Key));
            Assert.Empty(older.Card.Choices);
            Assert.Equal(1, server.Resumes);
            Assert.Equal(("still violet", "/work/garden"), (header.Latest, header.Folder));
            Assert.Contains("send", header.Acts);
            Assert.Equal("views.noReport", rows.Single(r => r.Evidence.End?.Reason == "interrupted").Detail?.Key);
            await Press(id, "send", new { text = "finish" });
            allowed = await Answer("once");
            Finished((await Until(r => r.Detail?.Key == "views.state.Done")).Single(r => r.Id == id));
        });
        await Visit(async () => Finished(window.Open(new("home")).Snapshot!.Rows.Single(r => r.Id == id)));

        async Task Visit(Func<Task> visit)
        {
            var ready = new TaskCompletionSource<HostWindow>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var quit = CancellationTokenSource.CreateLinkedTokenSource(bound.Token);
            server.HostQuit = quit.Token;
            var running = Fake(home, server).RunAsync(w => ready.SetResult(w), e => throw e, quit.Token);
            try
            {
                window = await ready.Task.WaitAsync(bound.Token);
                await window.Ready.WaitAsync(bound.Token);
                await visit();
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
