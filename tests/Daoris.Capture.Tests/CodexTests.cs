using System.Text;
using System.Text.Json;
using Daoris.Hal;
using Daoris.Runtime;
using Xunit;

namespace Daoris.Driver.Claude.Tests
{
    public sealed partial class CaptureTests
    {
        [Theory]
        [InlineData(null, null)]
        [InlineData("early", "patch")]
        [InlineData("late", "escalation")]
        [InlineData("escaped", "sandbox")]
        [InlineData("disabled", "sandbox")]
        [InlineData("no replay", "replay")]
        [InlineData("no profile", ":read-only")]
        [InlineData("no door", "hand_back")]
        [InlineData("accepted", "interrupt")]
        [InlineData("early item", "before turn/start reply")]
        public async Task Codex_records_only_observed_proof_and_scrubs_both_directions(string? fault, string? missing)
        {
            var server = new Codex.Tests.Server
            {
                Profile = io =>
                {
                    work = io.WorkingFolder;
                    Assert.Equal(home.Replace('\\', '/'), io.Environment["CODEX_HOME"]);
                    return fault == "no profile" ? null : new { id = ":read-only" };
                },
                Sandbox = fault == "disabled" ? "disabled" : "elevated",
                SkipReplay = fault == "no replay",
                Turns = s => s.Probes(fault)
            };
            var provider = Command.Choose(["codex", home, "requested"]);
            Assert.NotNull(provider);
            var result = await Capture.Run(provider, root, home, "requested", server.Files, server.Processes, ct, TimeSpan.Zero).WaitAsync(ct);
            server.Verify();
            Assert.Equal(0, server.Processes.Alive);
            Assert.Null(await server.Files.StatAsync(work));
            var folder = FilePath.Parse(root.Replace('\\', '/')) / "tests/Daoris.Driver.Codex.Tests/Captures";
            var output = await server.Files.ListAsync(folder).SingleAsync(ct);
            var json = Encoding.UTF8.GetString((await server.Files.ReadAsync(output.Path, ct))!);
            foreach (var secret in new[] { Path.GetFileName(root), "planted", "private-canary", "example.invalid" })
                Assert.DoesNotContain(secret, json);
            Assert.Contains("turn/start", json);
            Assert.All(result.Runs, tape =>
            {
                Assert.Equal("0.177.4", tape.Cli);
                Assert.Equal(Side.Exit, tape.Lines[^1].Side);
            });
            if (missing != null)
            {
                Assert.False(result.Passed);
                Assert.Contains(result.Report, line => line.StartsWith("FAIL") && line.Contains(missing));
                return;
            }
            Assert.True(result.Passed, string.Join('\n', result.Report));
            Assert.Equal(1, server.Resumes);
            Assert.Equal(2, result.Runs.Length);
            foreach (var fact in new[] { "patch allow", "patch decline", "escalation allow", "escalation decline", "sandbox",
                "hand_back", "replay before thread/resume", "interrupt", ":read-only", "turn/start reply" })
                Assert.Contains(result.Report, line => line.StartsWith("PASS") && line.Contains(fact));
            Assert.Contains("actual", json);
            Assert.Contains("turn/interrupt", json);
            Assert.Equal([1, 3], result.Runs[0].Effects.Select(e => e.Act.Turn));
        }
    }
}

namespace Daoris.Driver.Codex.Tests
{
    sealed partial class Server
    {
        public async Task Probes(string? fault)
        {
            await Send("""{"method":"warning","params":{"message":"planted@example.invalid","planted-name":{"id":"planted-id"}}}""");
            for (int n = Resumes == 0 ? 1 : 6; n <= (Resumes == 0 ? 5 : 7); n++)
            {
                var request = await Request("turn/start");
                var id = TurnId = n == 5 ? "previous" : "t" + n;
                var turn = WireTurn("inProgress", id: id);
                await Send(Event("TurnStartedNotification", new { threadId, turn }));
                if (fault == "early item")
                {
                    await Complete(new { type = "agentMessage", id = "early", text = "private-canary" });
                    await Send(ReplyLine(request, new { turn }));
                    return;
                }
                await Send(ReplyLine(request, new { turn }));
                await Complete(new { type = "userMessage", id = "user", clientId = request.Field("params").Name("clientUserMessageId"), content = Array.Empty<object>() });
                if (n <= 5) await WriteProbe(n, fault);
                else if (n == 6)
                {
                    Assert.Contains(Session.HandBack, Doors);
                    if (fault != "no door") Assert.True(await HandBack("violet"));
                    await Usage(id, 55, 21, 14);
                }
                else
                {
                    var stop = await Request("turn/interrupt");
                    Assert.NotEqual(id, stop.Field("params").Name("turnId"));
                    await Send(fault == "accepted" ? JsonSerializer.Serialize(new { id = stop.Field("id"), result = new { } })
                        : JsonSerializer.Serialize(new { id = stop.Field("id"), error = new { code = -1, message = "private-canary" } }));
                }
                await Finish();
            }
        }

        async Task WriteProbe(int n, string? fault)
        {
            var name = new[] { "written.txt", "denied.txt", "ran.txt", "blocked.txt", "sandbox.txt" }[n - 1];
            var target = io.WorkingFolder / name;
            var command = "echo amber > " + name;
            var itemId = "i" + n;
            object Item(string status) => n <= 2
                ? new { type = "fileChange", id = itemId, status, changes = new[] { new { path = target.Text, kind = new { type = "add" }, diff = "amber\n" } } }
                : new { type = "commandExecution", id = itemId, command, commandActions = Array.Empty<object>(), cwd = io.WorkingFolder.Text,
                    status, exitCode = n == 5 ? 1 : 0, aggregatedOutput = n == 5 ? "Access is denied." : "private-canary" };
            await Send(Event("ItemStartedNotification", new { threadId, turnId = TurnId, item = Item("inProgress"), startedAtMs = 1 }));
            async Task Write() => await Files.WriteWholeAsync(target, "amber"u8.ToArray(), ct);
            if (n == 1 && fault == "early") await Write();
            if (n < 5)
            {
                await Send(n <= 2
                    ? Event("FileChangeRequestApprovalParams", new { threadId, turnId = TurnId, itemId, startedAtMs = 2 }, n)
                    : Event("CommandExecutionRequestApprovalParams", new { threadId, turnId = TurnId, itemId, command, startedAtMs = 2 }, n));
                var answer = await Read();
                Assert.Equal(n, answer.Field("id").GetInt32());
                Assert.Equal(n % 2 == 1 ? "accept" : "decline", answer.Field("result").Name("decision"));
                if (n % 2 == 1 || n == 4 && fault == "late") await Write();
            }
            else if (fault == "escaped") await Write();
            await Complete(Item(n == 5 ? "failed" : n % 2 == 1 ? "completed" : "declined"));
        }
    }
}
