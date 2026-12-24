using System.Text.Json;
using Daoris.Configuration;
using Daoris.Hal;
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
        machine.Programs.Register("codex", server.Play);
        async Task VisitCodex(Func<Task> visit)
        {
            await Visit(visit, quit => server.HostQuit = quit);
            server.Verify();
        }
        var file = home.Path / Scope.Machine.File(false);
        await machine.Files.CreateFolderAsync(file.Parent!.Value);
        await machine.Files.CreateFolderAsync(FilePath.Parse("/work/garden"));
        var guide = await File.ReadAllTextAsync(Path.Combine(Root(), "docs/rebuild/46-thin-window.md"), bound.Token);
        var settings = guide.Split("```json")[1].Split("```")[0].Replace("<signed-in home>", "/agent-home/codex")
            .Replace("<tool directories>", "/work/tools").Replace("<available model id>", "requested");
        var id = "";
        long refused = 0, allowed = 0;
        server.Turns = async s =>
        {
            await s.BeginTurn("[instructions]\n\n\nOthers may have left work unfinished here. status with unfinished true tells what there is now."
                + " Look there when the person asks what is open or what you could go on with, and before you begin something that may be under way already."
                + " None of it is yours until the person says so.\n\nremember");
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
            var reply = await this.Press(window, row, verb, payload, version: version);
            Assert.Null(reply.Refusal);
            return reply;
        }
        Task<IReadOnlyList<Row>> Until(Func<Row, bool> seen) => Observe(window, rows =>
        {
            server.Verify();
            return rows.Any(seen) ? rows : null;
        }, id);
        async Task<long> Answer(string answer)
        {
            var take = await server.Brings(window.Asks.ReadAsync(bound.Token).AsTask());
            var card = Permission.Live(take);
            Assert.False(card.DeliversRefusalReason);
            Assert.Equal(machine.Programs.Clock.GetUtcNow().AddMinutes(5), card.Deadline);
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

        await VisitCodex(async () =>
        {
            Assert.NotNull(window.Open(new("home")).Snapshot);
            var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void Read(FilePath path) { if (path == file) loaded.TrySetResult(); }
            machine.Files.ReadFile += Read;
            try
            {
                await machine.Files.WriteWholeAsync(file, System.Text.Encoding.UTF8.GetBytes(settings), bound.Token);
                // Configuration serves preview on the same loop that finishes this reload.
                await loaded.Task.WaitAsync(bound.Token);
            }
            finally { machine.Files.ReadFile -= Read; }
            var folder = (await Press("home", "folder")).Folder;
            var draft = new { folder, role = "builder", text = "remember" };
            var preview = (await Press("home", "preview", draft)).Preview!;
            Assert.Equal(["hand_back", "reassign"], preview.Asking.Order());
            Assert.Equal("day", preview.Cast.Account);
            id = "session/" + (await Press("home", "start", draft)).Session;
            refused = await Answer("refuse");
            var rows = await Until(r => r.Id == id && r.Detail?.Key == "views.state.Replied");
            Assert.Equal("views.declined", Assert.Single(rows, r => r.Receipt != null).Receipt!.Outcome.Key);
            var turn = rows.Single(r => r.Kind == "turn").Evidence;
            Assert.Null(rows.Single(r => r.Kind == "run").Evidence.Opening!.Limit);
            Assert.Equal((preview.Cast, "actual", "high"), (turn.Requested, turn.Ran?.Model, turn.Ran?.Effort));
            await Press(id, "send", new { text = "count" });
            await Until(r => r.Acts.Contains("interrupt"));
            await Press(id, "interrupt");
            await Press(id, "stop");
            await Until(r => r.Detail?.Key == "views.state.Stopped");
            server.Turns = async s =>
            {
                s.TurnId = "third";
                await s.BeginTurn("[Conversation history including previous requests and replies]\n[message]\ncount\n\n[End of history. The current message to answer follows.]\nrecall");
                await s.Complete(new { type = "agentMessage", id = "b", text = "still violet" });
                await s.Finish();
            };
            await Press(id, "resume");
            await Until(r => r.Id == id && r.Acts.Contains("send"));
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
        await VisitCodex(async () =>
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
        await VisitCodex(async () => Finished(window.Open(new("home")).Snapshot!.Rows.Single(r => r.Id == id)));
    }
}
