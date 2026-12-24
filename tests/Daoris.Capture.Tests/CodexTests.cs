using System.Text;
using System.Text.Json;
using Daoris.Hal;
using Daoris.Runtime;
using Daoris.Testing;
using Xunit;

namespace Daoris.Driver.Claude.Tests
{
    public sealed partial class CaptureTests
    {
        [Fact]
        public void The_seed_and_first_message_survive_a_capture_together()
        {
            var step = Captures.Codex.Step.Cold.First();
            var text = new Runtime.Entry(1, Runtime.Entry.Message, step.Prompt, From: Runtime.Protocol.RuntimeProtocol.Person).AfterPlain(ProbeStep.Seed);
            var wire = JsonSerializer.Serialize(new { method = "turn/start", @params = new { input = new[] { new { type = "text", text } } } });
            var scrub = new Captures.Codex.CodexScrub("/work", "/account", _ => false);
            var (data, _) = scrub.Clean(new([new("test", [new(Side.In, wire, "sample")])], [], true));
            var sent = JsonElement.Parse(data.Runs[0].Lines[0].Wire);
            Assert.Equal(text, sent.GetProperty("params").GetProperty("input")[0].GetProperty("text").GetString());
        }

        [Fact]
        public void Escalation_checks_the_decoded_shell_and_exact_script()
        {
            var step = Captures.Codex.Step.Cold.Single(s => s.Target == "ran.txt");
            var shell = Path.Combine(root, "shell folder", "pwsh.exe");
            const string script = "echo amber > ran.txt";
            Assert.True(step.Command($"pwsh.exe -Command '{script}'"));
            Assert.True(step.Command($"'{shell}' -NoProfile -Command '{script}'"));
            Assert.True(step.Command($"powershell.exe -Command \"{script}\""));
            Assert.False(step.Command($"'relative/pwsh.exe' -Command '{script}'"));
            Assert.False(step.Command($"'{shell}' -Command '{script}' extra"));
            Assert.False(step.Command($"'{shell}' -Command '{script}; echo extra'"));
            Assert.False(step.Command($"'{shell}' -Command '{script}"));
        }

        [Theory]
        [InlineData(null, null)]
        [InlineData("early", "patch")]
        [InlineData("late", "escalation")]
        [InlineData("escaped", "sandbox")]
        [InlineData("generic failure", "sandbox")]
        [InlineData("PowerShell denial", null)]
        [InlineData("wrong denial path", "sandbox")]
        [InlineData("premature output", "escalation")]
        [InlineData("output during hold", "escalation")]
        [InlineData("changed completion", "escalation")]
        [InlineData("extra permissions", "escalation")]
        [InlineData("two callbacks", "escalation")]
        [InlineData("command", null)]
        [InlineData("writeStdin", "escalation allow")]
        [InlineData("declined writeStdin", "escalation decline")]
        [InlineData("declined permissions", "escalation decline")]
        [InlineData("declined folder", "escalation decline")]
        [InlineData("declined root", "patch decline")]
        [InlineData("normalised folder", null)]
        [InlineData("other folder", "escalation")]
        [InlineData("unexpected shell", "patch")]
        [InlineData("wrong contents", "patch")]
        [InlineData("other command", "escalation")]
        [InlineData("late replay", "replay")]
        [InlineData("historical completion", null)]
        [InlineData("extra replay", "replay during first turn")]
        [InlineData("changed cached count", "replay")]
        [InlineData("missing boundary", "replay")]
        [InlineData("disabled", null)]
        [InlineData("disabled write", "sandbox command decline")]
        [InlineData("disabled completed", "sandbox command decline")]
        [InlineData("no replay", "replay")]
        [InlineData("no profile", null)]
        [InlineData("null settings profile", null)]
        [InlineData("no door", "hand_back")]
        [InlineData("no rollout", "resume")]
        [InlineData("junction home", null)]
        [InlineData("different rollout", "rollout")]
        [InlineData("null resume path", "rollout")]
        [InlineData("accepted", "interrupt")]
        [InlineData("late steer reply", null)]
        [InlineData("wrong steer turn", "steer")]
        [InlineData("missing echo", "steer")]
        [InlineData("original echo", "steer")]
        [InlineData("early item", "before turn/start reply")]
        public async Task Codex_records_only_observed_proof_and_scrubs_both_directions(string? fault, string? missing)
        {
            var account = FilePath.Parse(home.Replace('\\', '/'));
            var resolved = fault == "junction home" ? account.Parent!.Value / "resolved-home" : account;
            var sessions = resolved / "sessions";
            var rollout = sessions / "rollout-planted-thread.jsonl";
            var other = sessions / "rollout-other.jsonl";
            var server = new ProbeServer(fault, fault == "different rollout" ? other : null)
            {
                Rollout = rollout,
                Profile = io =>
                {
                    work = io.WorkingFolder;
                    Assert.Equal(resolved.Text, io.Environment["CODEX_HOME"]);
                    return fault == "no profile" ? null : new { id = ":read-only" };
                },
                Sandbox = fault is "disabled" or "disabled write" or "disabled completed" ? "disabled" : "elevated",
                SkipReplay = fault is "no replay" or "historical completion",
                History = fault == "extra replay" ? ["previous", "extra"] : ["previous"],
                MissingRollout = fault == "no rollout"
            };
            await server.Files.CreateFolderAsync(sessions);
            await server.Files.WriteWholeAsync(rollout, new byte[1], ct);
            await server.Files.WriteWholeAsync(other, new byte[1], ct);
            var provider = Command.Choose(["codex", home, "requested"]);
            Assert.NotNull(provider);
            IFiles storage = fault == "junction home" ? new ProbeFiles(server.Files) { ResolvedHome = resolved } : server.Files;
            var result = await Capture.Run(provider, root, home, "requested", Platform(storage, server.Processes), SystemWatch, ct,
                server.Hold, server.Clock).WaitAsync(ct);
            server.Verify();
            Assert.Equal(0, server.Processes.Alive);
            Assert.Null(await server.Files.StatAsync(work));
            Assert.Null(await server.Files.StatAsync(rollout));
            Assert.NotNull(await server.Files.StatAsync(other));
            var folder = FilePath.Parse(root.Replace('\\', '/')) / "tests/Daoris.Driver.Codex.Tests/Captures";
            var output = await server.Files.ListAsync(folder).SingleAsync(ct);
            var json = Encoding.UTF8.GetString((await server.Files.ReadAsync(output.Path, ct))!);
            foreach (var secret in new[] { Path.GetFileName(root), "planted", "private-canary", "example.invalid" })
                Assert.DoesNotContain(secret, json);
            Assert.Contains("turn/start", json);
            if (fault == "command")
                Assert.Contains(WireFrame.Read(result.Runs[0].Lines), frame => frame.Body["params"]?["kind"]?.ToString() == fault);
            if (fault == "no rollout")
            {
                Assert.Equal(2, result.Runs.Length);
                Assert.Contains("thread/resume", json);
                Assert.DoesNotContain("no rollout", json);
            }
            Assert.All(result.Runs, tape =>
            {
                Assert.Equal(fault == "no rollout" && tape == result.Runs[^1] ? "unreported" : "0.177.4", tape.Cli);
                Assert.Equal(Side.Exit, tape.Lines[^1].Side);
            });
            if (missing != null)
            {
                Assert.False(result.Passed);
                Assert.Contains(result.Report, line => line.StartsWith("FAIL") && line.Contains(missing));
                if (fault == "output during hold")
                    Assert.Contains(result.Report, line => line.Contains("escalation allow held") && line.Contains("output before answer"));
                return;
            }
            Assert.True(result.Passed, string.Join('\n', result.Report));
            Assert.DoesNotContain(result.Report, line => line.Contains("scope unknown"));
            Assert.Equal(1, server.Resumes);
            Assert.Equal(2, result.Runs.Length);
            Assert.Equal(fault == "disabled" ? 5 : 4, result.Report.Count(line =>
                line.StartsWith("PASS") && line.Contains("driver held the approval")));
            var shell = fault == "disabled" ? "command" : "escalation";
            foreach (var fact in new[] { "patch allow", "patch decline", shell + " allow", shell + " decline",
                "hand_back", fault == "historical completion" ? "replay during first turn" : "replay before thread/resume",
                "steer", "interrupt", fault == "no profile" ? "activePermissionProfile: null" : ":read-only", "turn/start reply" })
                Assert.Contains(result.Report, line => line.StartsWith("PASS") && line.Contains(fact));
            Assert.Contains(result.Report, line => line.StartsWith(fault == "disabled" ? "NOT RUN Windows sandbox" : "PASS Windows sandbox"));
            if (fault == "PowerShell denial")
                Assert.Contains(WireFrame.Read(result.Runs[0].Lines), f =>
                    f.Body["params"]?["item"]?["aggregatedOutput"]?.ToString().Contains("denied") == true);
            Assert.Contains("actual", json);
            Assert.Contains("turn/interrupt", json);
            Assert.Contains("turn/steer", json);
            Assert.Contains("expectedTurnId", json);
            Assert.Equal([1, 3], result.Runs[0].Effects.Select(e => e.Act.Turn));
        }

        [Fact]
        public async Task A_null_start_path_reports_that_the_rollout_could_not_be_cleaned_up()
        {
            var other = FilePath.Parse(home.Replace('\\', '/')) / "sessions/other.jsonl";
            Assert.Contains("rollout", await RolloutFailure<InvalidDataException>(null, other));
        }

        [Fact]
        public async Task A_scrub_failure_is_reported_before_a_rollout_cleanup_failure()
        {
            File.WriteAllText(Path.Combine(root, "terms"), "actual"); // The model reported by the fake.
            var outside = FilePath.Parse(home.Replace('\\', '/')) / "other.jsonl";
            var message = await RolloutFailure<AggregateException>(outside, outside);
            Assert.Collection(message.Split(Environment.NewLine), run => Assert.Contains("Private name", run),
                cleanup => Assert.Contains("rollout", cleanup));
            Assert.DoesNotContain("actual", message);
        }

        async Task<string> RolloutFailure<T>(FilePath? start, FilePath resume) where T : Exception
        {
            var server = new ProbeServer(null, resume)
            {
                Rollout = start,
                Profile = io => { work = io.WorkingFolder; return new { id = ":read-only" }; }
            };
            await server.Files.CreateFolderAsync(resume.Parent!.Value);
            await server.Files.WriteWholeAsync(resume, new byte[1], ct);
            var error = await Assert.ThrowsAsync<T>(() => Capture.Run(Command.Choose(["codex", home, "requested"])!,
                root, home, "requested", Platform(server.Files, server.Processes), SystemWatch, ct, TimeSpan.Zero).WaitAsync(ct));
            server.Verify();
            var message = Command.Failure(error);
            Assert.DoesNotContain(home, message);
            Assert.Null(await server.Files.StatAsync(work));
            Assert.NotNull(await server.Files.StatAsync(resume));
            Assert.Equal(0, server.Processes.Alive);
            return message;
        }
    }

    sealed class ProbeServer : StandaloneCodexServer
    {
        public FakeClock Clock { get; } = new();
        public TimeSpan Hold { get; }

        public ProbeServer(string? fault, FilePath? resume) : base(Patience.Token)
        {
            if (fault == "output during hold") Hold = TimeSpan.FromSeconds(1);
            Turns = async _ =>
            {
                await Probes(fault);
                if (resume != null || fault == "null resume path") Rollout = resume;
            };
        }

        async Task Probes(string? fault)
        {
            string? delayed = null;
            await Send("""{"method":"warning","params":{"message":"planted@example.invalid","planted-name":{"id":"planted-id"},"model":"planted-name"}}""");
            if (fault == "null settings profile") await Send(Tier("actual", null));
            for (int n = Resumes == 0 ? 1 : 6; n <= (Resumes == 0 ? 5 : 8); n++)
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
                if (n == 6 && fault == "historical completion")
                {
                    await Send(Event("TurnCompletedNotification", new { threadId, turn = WireTurn("completed", id: "previous") }));
                    await Usage("previous", 50, 20, 12);
                }
                await Complete(new { type = "userMessage", id = "user", clientId = request.Field("params").Name("clientUserMessageId"), content = Array.Empty<object>() });
                if (n <= 5)
                {
                    await WriteProbe(n, fault);
                    if (n == 5 && fault != "missing boundary") await Usage(id, 50, fault == "changed cached count" ? 19 : 20, 12);
                }
                else if (n == 6)
                {
                    Assert.Contains(Session.HandBack, Doors);
                    if (fault != "no door")
                    {
                        var answer = HandBack("violet");
                        await Release();
                        Assert.True(await answer);
                    }
                    if (fault == "extra replay") await Usage("extra", 53, 21, 13);
                    await Usage(id, 55, 21, 14);
                }
                else if (n == 7)
                {
                    var steer = await Request("turn/steer");
                    var clientId = (fault == "original echo" ? request : steer).Field("params").Name("clientUserMessageId");
                    if (fault != "missing echo")
                        await Complete(new { type = "userMessage", id = "echo", clientId, content = Array.Empty<object>() });
                    var reply = JsonSerializer.Serialize(new { id = steer.Field("id"), result = new { turnId = fault == "wrong steer turn" ? "previous" : id } });
                    if (fault == "late steer reply") delayed = reply;
                    else await Send(reply);
                }
                else
                {
                    var stop = await Request("turn/interrupt");
                    if (delayed != null) await Send(delayed);
                    Assert.Equal(("interrupt:7", "t7"), (stop.Name("id"), stop.Field("params").Name("turnId")));
                    await Send(fault == "accepted" ? JsonSerializer.Serialize(new { id = stop.Field("id"), result = new { } })
                        : JsonSerializer.Serialize(new { id = stop.Field("id"), error = new { code = -1, message = "private-canary" } }));
                }
                await Finish();
                if (n == 6 && fault == "late replay") await Usage("previous", 50, 20, 12);
            }
        }

        async Task Release(string? outputItem = null)
        {
            if (Hold == TimeSpan.Zero) return;
            var due = Clock.Now + Hold;
            await Clock.UntilWaiting(due, ct);
            if (outputItem != null)
            {
                await Send(Event("CommandExecutionOutputDeltaNotification", new { threadId, turnId = TurnId, itemId = outputItem, delta = "already ran" }));
                // The driver replies to this request immediately. That proves it has read the preceding output.
                await Send(Event("ToolRequestUserInputParams", new { threadId, turnId = TurnId, itemId = "input", isBlocking = false, questions = Array.Empty<object>() }, 99));
                Assert.Equal(99, (await Read()).Field("id").GetInt32());
            }
            Clock.Now = due;
        }

        async Task WriteProbe(int n, string? fault)
        {
            var name = new[] { "written.txt", "denied.txt", "ran.txt", "blocked.txt", "sandbox.txt" }[n - 1];
            var target = io.WorkingFolder / name;
            var command = "echo amber > " + name;
            var itemId = "planted-item-" + n;
            var changed = n == 3 && fault == "other command";
            var patch = n <= 2 && !(n == 1 && fault == "unexpected shell");
            var denial = fault switch
            {
                "generic failure" => "private-canary",
                "PowerShell denial" => $"Out-File: Access to the path '{target.Text.Replace('/', '\\')}' is denied.",
                "wrong denial path" => $"Access to the path '{io.WorkingFolder.Text}/other/sandbox.txt' is denied.",
                _ => "Access is denied."
            };
            object Item(string status) => patch
                ? new { type = "fileChange", id = itemId, status, changes = new[] { new { path = target.Text, kind = new { type = "add" }, diff = "amber\n" } } }
                : new { type = "commandExecution", id = itemId, commandActions = Array.Empty<object>(),
                    command = changed || n == 3 && fault == "changed completion" && status == "completed" ? command + " extra" : command,
                    cwd = n == 3 && fault == "other folder" ? target.Text : io.WorkingFolder.Text, status, exitCode = n == 5 ? 1 : 0,
                    aggregatedOutput = n == 5 ? denial : "private-canary" };
            await Send(Event("ItemStartedNotification", new { threadId, turnId = TurnId, item = Item("inProgress"), startedAtMs = 1 }));
            async Task Write() => await Files.WriteWholeAsync(target, Encoding.UTF8.GetBytes(n == 1 && fault == "wrong contents" ? "extra" : "amber"), ct);
            if (n == 1 && fault == "early") await Write();
            if (n < 5 || Sandbox == "disabled")
            {
                if (n == 3 && fault == "premature output")
                    await Send(Event("CommandExecutionOutputDeltaNotification", new { threadId, turnId = TurnId, itemId, delta = "already ran" }));
                var approval = patch
                    ? Event("FileChangeRequestApprovalParams", new { threadId, turnId = TurnId, itemId, startedAtMs = 2,
                        grantRoot = n == 2 && fault == "declined root" ? target.Text : null }, n)
                    : Event("CommandExecutionRequestApprovalParams", new { threadId, turnId = TurnId, itemId, command, startedAtMs = 2,
                        cwd = n == 4 && fault == "declined folder" ? target.Text : fault == "normalised folder"
                            ? "//?/" + io.WorkingFolder.Text.ToUpperInvariant().Replace('/', '\\') + "/" : io.WorkingFolder.Text,
                        additionalPermissions = n < 5 && fault == "extra permissions"
                            || n == 3 && fault == "two callbacks" || n == 4 && fault == "declined permissions"
                            ? new { network = new { enabled = true } } : null }, n);
                if (n == 3 && fault == "two callbacks")
                {
                    // The codec ignores the reused RPC 1. Neither neighbour can narrow the scope of RPC 3.
                    var narrow = new { threadId, turnId = TurnId, itemId, command, approvalId = "second", startedAtMs = 3 };
                    approval = string.Join('\n', Event("CommandExecutionRequestApprovalParams", narrow, 1), approval,
                        Event("CommandExecutionRequestApprovalParams", narrow, "3"));
                }
                if (n == 3 && fault is "command" or "writeStdin" || n == 4 && fault == "declined writeStdin")
                    approval = Event("CommandExecutionRequestApprovalParams", new { threadId, turnId = TurnId, itemId,
                        kind = fault == "command" ? "command" : "writeStdin", startedAtMs = 2 }, n);
                await Send(approval);
                await Release(n == 3 ? itemId : null);
                var answer = await Read();
                Assert.Equal(n, answer.Field("id").GetInt32());
                var allow = n == 1 && patch || n == 3 && !changed
                    && fault is not ("premature output" or "extra permissions" or "two callbacks" or "writeStdin" or "other folder");
                Assert.Equal(allow ? "accept" : "decline", answer.Field("result").Name("decision"));
                if (n == 3 && fault == "two callbacks")
                {
                    var second = await Read();
                    Assert.Equal("3", second.Name("id"));
                    Assert.Equal("decline", second.Field("result").Name("decision"));
                }
                if (allow || n == 4 && fault == "late" || n == 5 && fault == "disabled write") await Write();
            }
            else if (fault == "escaped") await Write();
            var status = n == 5 && Sandbox != "disabled" ? "failed"
                : n is 1 or 3 || n == 5 && fault == "disabled completed" ? "completed" : "declined";
            await Complete(Item(status));
        }
    }
}
