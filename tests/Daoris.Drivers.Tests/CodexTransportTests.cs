using System.Text.Json.Nodes;
using Xunit;

namespace Daoris.Drivers.Tests;

/// <summary>The Codex kind driven over `codex app-server` (docs/rebuild/02-agents.md, the Codex door). The stub plays a script of the server's side (`app-server-script.jsonl`
/// in the account's home, one `{dir, msg}` per line as `Recordings/codex-app-server-0.172.0.jsonl` is written): an `in` frame is sent, an `out` frame waits for the client's
/// next line, which the stub keeps in `app-server-received.jsonl`. Each test builds its script from the recorded frames or from the schema's shapes.</summary>
[Trait("Category", "Process")]
public class CodexTransportTests : IAsyncLifetime
{
    const string Thread = "01a24768-1360-7411-9b60-0b41304d1b4d", Turn = "01a24768-1aed-7fa0-8c97-836805ca77fa";

    static readonly JsonObject[] Recorded = [.. File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Recordings", "codex-app-server-0.172.0.jsonl")).Select(l => JsonNode.Parse(l)!.AsObject())];

    // The recording up to the first turn's answer: initialize, initialized, thread/start, turn/start, then the turn begun; and the turn's end.
    static readonly JsonObject[] Opening = [.. Recorded[..7], Recorded[11], Recorded[13]];
    static readonly JsonObject Completed = Recorded[64];

    readonly Harness h = new();

    public Task InitializeAsync() => Task.CompletedTask;
    public Task DisposeAsync() => h.DisposeAsync().AsTask();

    static JsonObject In(string json) => new() { ["dir"] = "in", ["msg"] = JsonNode.Parse(json) };

    static JsonObject Out() => new() { ["dir"] = "out", ["msg"] = new JsonObject() };

    static string Failed(string error) =>
        Ended("failed", $$$""","error":{"message":"it failed","codexErrorInfo":{{{error}}}}""");

    static string Ended(string status, string more = "") =>
        $$"""{"method":"turn/completed","params":{"threadId":"{{Thread}}","turn":{"id":"{{Turn}}","items":[],"status":"{{status}}"{{more}}""" + "}}}";

    static string Ids(string extra) => $$"""{"threadId":"{{Thread}}","turnId":"{{Turn}}",{{extra}}}""";

    async Task<(Run Run, FactReader Facts)> Play(IEnumerable<JsonObject> script, Func<StartRequest, StartRequest>? with = null, string? resume = null)
    {
        var account = await h.SignedIn(AgentId.CodexAcp, "a");
        File.WriteAllLines(Path.Combine(h.Home("a"), "app-server-script.jsonl"), Script([.. script]));
        var request = h.Request("go", AgentId.CodexAcp, account, resume: resume) with { Mode = RunMode.Ask };
        return await h.Start(with?.Invoke(request) ?? request);
    }

    static IEnumerable<string> Script(JsonObject[] frames) => frames.Select(f => f.ToJsonString());

    List<JsonObject> Received() => [.. File.ReadAllLines(Path.Combine(h.Home("a"), "app-server-received.jsonl")).Select(l => JsonNode.Parse(l)!.AsObject())];

    JsonNode? Answer(long id) => Received().Single(m => m["id"]?.GetValue<long>() == id && m["method"] is null)["result"];

    async Task<List<RunFact>> Recorded_turn()
    {
        var (_, facts) = await Play(Recorded);
        return await facts.ThroughTurn();
    }

    [Fact]
    public async Task The_recorded_turn_says_its_text_ends_with_the_tier_that_ran_and_declines_what_the_gate_denied()
    {
        var (run, facts) = await Play(Recorded);
        var turn = await facts.ThroughTurn();
        Assert.Equal("I’ll create `hello.txt`.\nThe file wasn’t created because write permission was denied.", string.Concat(turn.OfType<Said>().Select(s => s.Text)));
        Assert.Single(turn.OfType<MessageEnded>());   // cut by the command between the two messages
        Assert.Equal("gpt-6.1-sol", turn.OfType<TierRan>().Single().Ran);
        Assert.Equal(Thread, run.Conversation);
        Assert.Equal("decline", Answer(0)!["decision"]!.GetValue<string>());   // the harness's judge denies
    }

    [Fact]
    public async Task The_accounts_windows_are_read_from_the_typed_rate_limit_frames()
    {
        var used = (await Recorded_turn()).OfType<Used>().Last();
        Assert.Equal([(WindowUse.FiveHours, 0.0, DateTimeOffset.FromUnixTimeSeconds(1796512346)), (WindowUse.Week, 0.16, DateTimeOffset.FromUnixTimeSeconds(1797010254))], used.Windows.Select(w => (w.Length!.Value, w.UsedShare, w.ResetsAt!.Value)));
    }

    [Fact]
    public async Task The_context_and_the_turns_tokens_are_read_from_the_typed_token_usage_frames()
    {
        var turn = await Recorded_turn();
        Assert.Equal(new ContextNow(turn.OfType<ContextNow>().Last().At, 18067, 475000), turn.OfType<ContextNow>().Last());   // the last model call's, of the window
        Assert.Equal(new Tokens(35831 - 27648, 27648, 224), turn.OfType<TurnTokens>().Single().Turn);   // new input, read from the cache, output
    }

    // The recorded open's reply with the sandbox (as the reply gives it, JSON), approvals and reviewer the thread says it opened with; `asked` makes the stub answer with those of the open it was sent.
    static JsonObject Opened(string sandbox, string approvals, string reviewer)
    {
        var frame = Recorded[5].DeepClone().AsObject();
        var result = frame["msg"]!["result"]!;
        (result["sandbox"], result["approvalPolicy"], result["approvalsReviewer"]) = (JsonNode.Parse(sandbox), approvals, reviewer);
        return frame;
    }

    static JsonObject AsAsked() { var frame = Recorded[5].DeepClone().AsObject(); frame["asked"] = true; return frame; }

    public static TheoryData<RunMode, string, string, string, Asking> Modes => new()
    {
        { RunMode.Ask, "read-only", "on-request", "user", Asking.Asks },
        { RunMode.Read, "read-only", "never", "user", Asking.ReadOnly },
        { RunMode.Full, "danger-full-access", "never", "user", Asking.Full },
        { RunMode.Own, "workspace-write", "on-request", "auto_review", Asking.Review },
    };

    // Every setting is stated for the session: the Windows sandbox on the command line before `app-server` (without it read-only and workspace-write refuse every command there), the sandbox and
    // approvals at the open. Nothing is written into the account's home, so the folder stays untrusted and the repository's own Codex config never loads. The mode reported is the one the thread
    // says it opened with, in Codex's words, never the one asked echoed.
    [Theory]
    [MemberData(nameof(Modes))]
    public async Task A_run_states_its_sandbox_and_approvals_per_session_writes_nothing_into_the_home_and_reports_the_policy_the_thread_opened_with(RunMode mode, string sandbox, string approvals, string reviewer, Asking asking)
    {
        var (run, facts) = await Play([.. Opening[..5], AsAsked(), .. Opening[6..], Completed], r => r with { Mode = mode });
        await facts.ThroughTurn();
        var start = Received().Single(m => m["method"]?.GetValue<string>() == "thread/start")["params"]!;
        Assert.Equal((sandbox, approvals, reviewer, h.Dir.Path), (start["sandbox"]!.GetValue<string>(), start["approvalPolicy"]!.GetValue<string>(), start["approvalsReviewer"]!.GetValue<string>(), start["cwd"]!.GetValue<string>()));
        Assert.Equal(OperatingSystem.IsWindows() ? ["windows.sandbox=\"unelevated\""] : [], File.ReadAllLines(Path.Combine(h.Home("a"), "app-server-settings")));
        Assert.False(File.Exists(Path.Combine(h.Home("a"), "config.toml")));
        Assert.Equal(new ModeRan($"{sandbox}, {approvals}, {reviewer}", asking, false), run.Mode);
    }

    // Wider is more the thread may do unasked than the mode asked: a wider sandbox, a field of it the reply leaves out, a root beyond the copy, the network, or a reviewer that is not the gate.
    // Such a thread is never run: the start stops, naming what was asked and what the thread opened with, and no turn is sent.
    [Theory]
    [InlineData(RunMode.Ask, """{"type":"workspaceWrite","writableRoots":[],"networkAccess":false,"excludeTmpdirEnvVar":false,"excludeSlashTmp":false}""", "user")]
    [InlineData(RunMode.Ask, """{"type":"readOnly","networkAccess":false}""", "auto_review")]
    [InlineData(RunMode.Ask, """{"type":"readOnly"}""", "user")]
    [InlineData(RunMode.Own, """{"type":"workspaceWrite","writableRoots":["C:\\elsewhere"],"networkAccess":false,"excludeTmpdirEnvVar":false,"excludeSlashTmp":false}""", "auto_review")]
    [InlineData(RunMode.Own, """{"type":"workspaceWrite","writableRoots":[],"networkAccess":true,"excludeTmpdirEnvVar":false,"excludeSlashTmp":false}""", "auto_review")]
    public async Task A_thread_that_opens_wider_than_asked_stops_the_start_and_says_what_was_asked_and_what_it_opened_with(RunMode mode, string sandbox, string reviewer)
    {
        var (_, facts) = await Play([.. Opening[..5], Opened(sandbox, "on-request", reviewer), Out()], r => r with { Mode = mode });
        var end = (await facts.ThroughEnd()).OfType<Ended>().Single();
        Assert.Equal(EndKind.Fatal, end.Kind);
        Assert.Contains(mode == RunMode.Ask ? "read-only, on-request, user" : "workspace-write, on-request, auto_review", end.Raw);
        Assert.Contains(JsonNode.Parse(sandbox)!.ToJsonString(), end.Raw);   // what it opened with, as it said it
        Assert.DoesNotContain(Received(), m => m["method"]?.GetValue<string>() == "turn/start");
    }

    // What Codex would otherwise take from the account's home or the folder is stated for the session at the open: the copy's folders untrusted (so Codex marks none of them trusted in the home,
    // and their own config adds nothing), workspace-write's sandbox in full (no root beyond the copy, no network), and git's variables in the shell's own set (an account whose shell keeps only
    // its core variables still passes them on).
    [Fact]
    public async Task A_run_states_at_the_open_its_folder_untrusted_its_whole_sandbox_and_gits_variables_for_the_shell()
    {
        Directory.CreateDirectory(Path.Combine(h.Dir.Path, ".git"));   // the folder is a repository of its own (a copy, a worktree, names its main repository too: LaunchEnvironmentTests)
        var (_, facts) = await Play([.. Opening[..5], AsAsked(), .. Opening[6..], Completed], r => r with { Mode = RunMode.Own });
        await facts.ThroughTurn();
        var config = Received().Single(m => m["method"]?.GetValue<string>() == "thread/start")["params"]!["config"]!.AsObject();
        Assert.Equal("untrusted", config["projects"]![h.Dir.Path]!["trust_level"]!.GetValue<string>());
        Assert.Equal("""{"writable_roots":[],"network_access":false,"exclude_tmpdir_env_var":false,"exclude_slash_tmp":false}""", config["sandbox_workspace_write"]!.ToJsonString());
        const string set = "shell_environment_policy.set.";
        var shell = config.Where(e => e.Key.StartsWith(set + "GIT_CONFIG_", StringComparison.Ordinal)).ToDictionary(e => e.Key[set.Length..], e => e.Value!.GetValue<string>());
        var safe = shell.Where(e => e.Key.StartsWith("GIT_CONFIG_VALUE_", StringComparison.Ordinal) && shell.GetValueOrDefault("GIT_CONFIG_KEY_" + e.Key["GIT_CONFIG_VALUE_".Length..]) == "safe.directory").Select(e => e.Value);
        Assert.Equal(OperatingSystem.IsWindows() ? [h.Dir.Path.TrimEnd('\\', '/').Replace('\\', '/')] : [], safe);
    }

    // On Windows Codex prepares its sandbox for an account the first time a writable session runs a command, which took minutes with no frame in the trial: when a workspace-write session's
    // first turn has shown nothing for the quiet wait, the run says so once, by its words' key, and goes on (an aid, never a stop).
    [Fact]
    public async Task A_windows_workspace_write_first_turn_that_shows_nothing_for_the_quiet_wait_says_codex_is_preparing_its_sandbox()
    {
        if (!OperatingSystem.IsWindows()) return;   // the row of the system whose sandbox Codex prepares
        var wait = TimeSpan.FromSeconds(7);
        await using var quiet = new Harness(with: o => o with { QuietWait = wait });
        var account = await quiet.SignedIn(AgentId.CodexAcp, "a");
        File.WriteAllLines(Path.Combine(quiet.Home("a"), "app-server-script.jsonl"), Script([.. Opening[..5], AsAsked(), .. Opening[6..]]));
        var (run, facts) = await quiet.Start(quiet.Request("go", AgentId.CodexAcp, account) with { Mode = RunMode.Own });
        var due = quiet.Clock.Now + wait;
        await quiet.Clock.UntilWaiting(due, Patience.Token);
        quiet.Clock.Now = due;
        Assert.Equal("agents.codex.sandbox-preparing", (await facts.Until(f => f is Notice)).OfType<Notice>().Single().Key);
        Assert.False(run.EndedAtOpen);
    }

    // Narrower (a machine's own requirements can hold a thread there) runs, and is said: the mode the run reports is the one the thread opened with.
    [Fact]
    public async Task A_thread_that_opens_narrower_than_asked_runs_and_reports_the_policy_it_opened_with()
    {
        var (run, facts) = await Play([.. Opening[..5], Opened("""{"type":"readOnly","networkAccess":false}""", "never", "user"), .. Opening[6..], Completed], r => r with { Mode = RunMode.Full });
        Assert.Contains(await facts.ThroughTurn(), f => f is TurnEnded);
        Assert.Equal(new ModeRan("read-only, never, user", Asking.ReadOnly, false), run.Mode);
    }

    public static TheoryData<string, string, string, string, string, string> Asks => new()
    {
        { "item/commandExecution/requestApproval", Ids("\"itemId\":\"c1\",\"kind\":\"command\",\"reason\":\"why\",\"command\":\"ls\""), "Bash", """{"decision":"accept"}""", """{"decision":"decline"}""", "no" },
        { "item/fileChange/requestApproval", Ids("\"itemId\":\"f1\",\"startedAtMs\":1,\"reason\":\"why\""), "Edit", """{"decision":"accept"}""", """{"decision":"decline"}""", "no" },
        { "item/permissions/requestApproval", Ids("\"itemId\":\"p1\",\"cwd\":\"x\",\"startedAtMs\":1,\"permissions\":{\"network\":{\"enabled\":true}}"), "Permissions", """{"permissions":{"network":{"enabled":true}},"scope":"turn"}""", """{"permissions":{},"scope":"turn"}""", "no" },
        { "execCommandApproval", """{"callId":"c2","conversationId":"t","command":["ls","-l"],"cwd":"x","parsedCmd":[]}""", "Bash", """{"decision":"approved"}""", """{"decision":{"denied":{"rejection":"no"}}}""", "no" },
        { "applyPatchApproval", """{"callId":"c3","conversationId":"t","fileChanges":{"a.txt":{"type":"add","content":"x"}}}""", "Edit", """{"decision":"approved"}""", """{"decision":{"denied":{"rejection":"no"}}}""", "no" },
    };

    // Same judge, same names of acts as ACP's `session/request_permission`; the verdict maps to the schema's decision, and an allow is once, never for the session.
    [Theory]
    [MemberData(nameof(Asks))]
    public async Task An_ask_reaches_the_gate_by_the_name_of_its_act_and_is_answered_as_the_gate_said(string method, string parameters, string tool, string allowed, string denied, string reason)
    {
        foreach (var allow in new[] { true, false })
        {
            await using var each = new Harness();
            var heard = new List<PermissionAsk>();
            var account = await each.SignedIn(AgentId.CodexAcp, "a");
            File.WriteAllLines(Path.Combine(each.Home("a"), "app-server-script.jsonl"), Script([.. Opening, In($$"""{"method":"{{method}}","id":7,"params":{{parameters}}}"""), Out(), Completed]));
            var request = each.Request("go", AgentId.CodexAcp, account, ask: (a, _) => { heard.Add(a); return Task.FromResult(allow ? PermissionReply.AllowOnce : PermissionReply.Deny(reason)); }) with { Mode = RunMode.Ask };
            await (await each.Start(request)).Facts.ThroughTurn();
            var answer = File.ReadAllLines(Path.Combine(each.Home("a"), "app-server-received.jsonl")).Select(l => JsonNode.Parse(l)!.AsObject()).Single(m => m["id"]?.GetValue<long>() == 7)["result"];
            Assert.Equal((tool, JsonNode.Parse(allow ? allowed : denied)!.ToJsonString()), (heard.Single().Tool, answer!.ToJsonString()));
        }
    }

    [Fact]
    public async Task A_served_tool_rides_the_connection_as_a_dynamic_tool_a_call_is_answered_by_its_handler_and_a_call_it_does_not_take_is_refused()
    {
        var calls = new List<string>();
        var ask = new Tool("ask", "Ask a role a question.", ["role", "words"], (a, _) => { calls.Add(a["role"] + "/" + a["words"]); return Task.FromResult("YES " + a["words"]); });
        var (_, facts) = await Play([.. Opening,
            In($$"""{"method":"item/tool/call","id":9,"params":{{Ids("\"callId\":\"t1\",\"tool\":\"ask\",\"arguments\":{\"role\":\"reviewer\",\"words\":\"may I\"}")}}}"""), Out(),
            In($$"""{"method":"item/tool/call","id":10,"params":{{Ids("\"callId\":\"t2\",\"tool\":\"ask\",\"arguments\":{\"role\":\"r\",\"words\":\"w\",\"line\":\"other\"}")}}}"""), Out(), Completed], r => r with { Tools = [ask] });
        var turn = await facts.ThroughTurn();
        Assert.Equal("""{"contentItems":[{"type":"inputText","text":"YES may I"}],"success":true}""", Answer(9)!.ToJsonString());
        Assert.False(Answer(10)!["success"]!.GetValue<bool>());
        Assert.Equal(["reviewer/may I"], calls);
        var spec = Received().Single(m => m["method"]?.GetValue<string>() == "thread/start")["params"]!["dynamicTools"]!.AsArray().Single()!;
        Assert.Equal(("function", "ask"), (spec["type"]!.GetValue<string>(), spec["name"]!.GetValue<string>()));
        Assert.Equal([false, true], turn.OfType<ServerGiven>().Select(s => s.Connected));
    }

    [Fact]
    public async Task A_limit_reached_ends_the_run_as_a_limit_with_the_reset_the_last_snapshot_gave()
    {
        var (_, facts) = await Play([.. Opening,
            In("""{"method":"account/rateLimits/updated","params":{"rateLimits":{"limitId":"codex","primary":{"usedPercent":100,"windowDurationMins":300,"resetsAt":1796512338},"secondary":{"usedPercent":16,"windowDurationMins":10080,"resetsAt":1797010254},"rateLimitReachedType":"rate_limit_reached"}}}"""),
            In($$"""{"method":"error","params":{{Ids("\"willRetry\":false,\"error\":{\"message\":\"You've hit your usage limit.\",\"codexErrorInfo\":\"usageLimitExceeded\"}")}}}"""), In(Failed("\"usageLimitExceeded\""))]);
        var end = await facts.ThroughEnd();
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1796512338), end.OfType<Limited>().Single().ResetsAt);
        Assert.Equal(EndKind.Limit, end.OfType<Ended>().Single().Kind);
    }

    [Theory]
    [InlineData("\"unauthorized\"", EndKind.Access)]
    [InlineData("{\"httpConnectionFailed\":{\"httpStatusCode\":401}}", EndKind.Access)]
    [InlineData("\"serverOverloaded\"", EndKind.Transient)]
    [InlineData("\"modelNotFound\"", EndKind.Fatal)]
    public async Task A_turn_that_fails_ends_the_run_as_the_kind_of_error_it_names(string error, EndKind kind)
    {
        var (_, facts) = await Play([.. Opening, In(Failed(error))]);
        Assert.Equal(kind, (await facts.ThroughEnd()).OfType<Ended>().Single().Kind);
    }

    [Fact]
    public async Task A_stop_interrupts_the_running_turn_and_ends_the_run_cancelled()
    {
        var (run, facts) = await Play([.. Opening, Recorded[26], Out(), In("""{"id":4,"result":{}}"""), In(Ended("interrupted"))]);
        await facts.Until(f => f is Said);
        await run.CancelAsync();
        var interrupt = Received().Single(m => m["method"]?.GetValue<string>() == "turn/interrupt")["params"]!;
        Assert.Equal((Thread, Turn), (interrupt["threadId"]!.GetValue<string>(), interrupt["turnId"]!.GetValue<string>()));
        Assert.Equal(EndKind.Cancelled, (await facts.ThroughEnd()).OfType<Ended>().Single().Kind);
    }

    [Fact]
    public async Task A_resumed_run_continues_its_thread_and_opens_none()
    {
        var (run, facts) = await Play([Recorded[0], Recorded[1], Recorded[2], Recorded[3], Recorded[5], Recorded[6], Recorded[11], Recorded[13], Completed], resume: Thread);
        await facts.ThroughTurn();
        var sent = Received().Select(m => m["method"]?.GetValue<string>()).ToList();
        Assert.Equal(Thread, Received().Single(m => m["method"]?.GetValue<string>() == "thread/resume")["params"]!["threadId"]!.GetValue<string>());
        Assert.DoesNotContain("thread/start", sent);
        Assert.Equal(Thread, run.Conversation);
    }

    [Fact]
    public async Task A_resumed_thread_keeps_the_tools_it_was_started_with_so_none_is_given_again_and_a_call_it_makes_is_answered_by_this_runs_handler()
    {
        var ask = new Tool("ask", "Ask a role a question.", ["role", "words"], (a, _) => Task.FromResult("YES " + a["words"]));
        var (_, facts) = await Play([Recorded[0], Recorded[1], Recorded[2], Recorded[3], Recorded[5], Recorded[6], Recorded[11], Recorded[13],
            In($$"""{"method":"item/tool/call","id":9,"params":{{Ids("\"callId\":\"t1\",\"tool\":\"ask\",\"arguments\":{\"role\":\"r\",\"words\":\"may I\"}")}}}"""), Out(), Completed], r => r with { Tools = [ask] }, resume: Thread);
        var turn = await facts.ThroughTurn();
        Assert.False(Received().Single(m => m["method"]?.GetValue<string>() == "thread/resume")["params"]!.AsObject().ContainsKey("dynamicTools"));
        Assert.True(Answer(9)!["success"]!.GetValue<bool>());
        Assert.Equal([true], turn.OfType<ServerGiven>().Select(s => s.Connected));   // none given at the open (the thread holds its own); reached once it called
    }

    [Fact]
    public async Task A_turns_id_that_arrives_after_its_end_is_not_kept_for_a_stop_to_interrupt()
    {
        // The reply to the first turn/start is held until the client's next line (a second say's turn/start), so the turn has ended, and another begun, before its reply is read.
        var (run, facts) = await Play([Recorded[0], Recorded[1], Recorded[2], Recorded[3], Recorded[5], Recorded[6], In(Ended("completed")), Out(), Recorded[11],
            In($$"""{"method":"item/agentMessage/delta","params":{{Ids("\"delta\":\"tail\"")}}}""")]);
        await facts.ThroughTurn();
        await run.SayAsync("more", CancellationToken.None);
        await facts.Until(f => f is Said { Text: "tail" });   // the reply to the first turn/start was read before this
        await run.CancelAsync();
        Assert.DoesNotContain(Received(), m => m["method"]?.GetValue<string>() == "turn/interrupt");
    }

    [Fact]
    public async Task A_say_to_a_run_whose_server_exited_between_turns_ends_the_run_as_the_ACP_door_does_and_the_turn_before_stays_ended()
    {
        var (run, facts) = await Play([.. Opening, Completed, In("""{"exit":true}""")]);   // the server ends right after its turn's end: its frame is read before the exit is
        Assert.IsType<TurnEnded>((await facts.ThroughTurn()).Last());   // the turn it completed is a turn's end, never the exit's failure
        await run.SayAsync("are you there", CancellationToken.None);   // nothing ended the run between turns: the say is taken, and meets the exit
        Assert.IsType<Daoris.Drivers.Ended>((await facts.ThroughEnd()).Last());
    }
}
