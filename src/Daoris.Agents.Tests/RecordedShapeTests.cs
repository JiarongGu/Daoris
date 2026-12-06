using System.Text.Json.Nodes;
using Xunit;

namespace Daoris.Agents.Tests;

/// <summary>Each shape a real adapter was recorded to use, played back through the door by the stub (its `replay.json` names what each
/// method answers, and `requests.jsonl` is what the door sent). The words are the recording's, never a test author's.</summary>
[Trait("Category", "Process")]
public class RecordedShapeTests : IDisposable
{
    readonly Harness h = new();

    public void Dispose() => h.Dispose();

    static JsonObject Ok(JsonNode result) => new() { ["result"] = result.DeepClone() };
    static JsonObject Refused(JsonNode error) => new() { ["error"] = error.DeepClone() };

    static JsonObject Reply(Recording r, string section)
    {
        var node = r.At(section);
        return node["error"] is { } error ? Refused(error) : Ok(node["result"] ?? node);
    }

    void Replay(string home, JsonObject replay)
    {
        Directory.CreateDirectory(home);
        File.WriteAllText(Path.Combine(home, "replay.json"), replay.ToJsonString());
    }

    JsonObject SignedState(Recording r, string state) => new()
    {
        ["initialize"] = Ok(r.At("initialize")),
        ["auth/status"] = Ok(r.At(state + ".authStatus")),
        ["session/new"] = Reply(r, state + ".sessionNew"),
    };

    static IEnumerable<JsonObject> Requests(string home) =>
        File.ReadAllLines(Path.Combine(home, "requests.jsonl")).Select(l => (JsonObject)JsonNode.Parse(l)!);

    [Theory]
    [MemberData(nameof(Recording.Each), MemberType = typeof(Recording))]
    public async Task Sign_in_reads_the_agent_s_own_auth_status_so_a_session_the_agent_takes_while_signed_out_is_still_signed_out(string adapter)
    {
        var r = Recording.Load(adapter);
        var account = h.Accounts.Add(TestAgents.StubReplay, h.Home("a"));

        Replay(h.Home("a"), SignedState(r, "signedOut"));
        if (r.FirstOwnerMethod() is null) Assert.Equal(SignInWhy.NoMethod, (await Assert.ThrowsAsync<SignInStopped>(() => h.Fleet.SignInAsync(account, CancellationToken.None))).Why);   // the agent offers no login: said, not a bare refusal
        else Assert.False(await h.Fleet.SignInAsync(account, CancellationToken.None));
        Assert.Equal(AccountState.SignedOut, h.Accounts.List().Single().State);
        var authenticated = Path.Combine(h.Home("a"), "authenticated");   // signed out, it authenticates with the first method that is not an API key (Claude offers none: its own login)
        Assert.Equal(r.FirstOwnerMethod(), File.Exists(authenticated) ? File.ReadAllText(authenticated) : null);

        Replay(h.Home("a"), SignedState(r, "signedIn"));
        Assert.True(await h.Fleet.SignInAsync(account, CancellationToken.None));
        Assert.Equal(AccountState.Ready, h.Accounts.List().Single().State);
    }

    // Codex 2.12.1 answers `auth/status` with {state: "unknown"} for the first moments after `initialize`, then the account's own state:
    // asked again, never read as signed out (which would run `authenticate`, and so root's browser, for an account that is signed in).
    static JsonObject Then(params JsonObject[] answers) => new() { ["sequence"] = new JsonArray(answers.Select(a => (JsonNode)a).ToArray()) };

    [Theory]
    [MemberData(nameof(Recording.Each), MemberType = typeof(Recording))]
    public async Task A_status_of_unknown_is_asked_again_until_the_agent_says_it_never_runs_the_login_for_a_signed_in_account_and_one_that_stays_unknown_changes_nothing(string adapter)
    {
        var r = Recording.Load(adapter);
        if (r.Root["signedIn"]?["authStatusAtOnce"] is null) return;   // an adapter that always says at once has no such answer
        var account = h.Accounts.Add(TestAgents.StubReplay, h.Home("a"));

        Replay(h.Home("a"), SignedState(r, "signedIn").With("auth/status", Then(Ok(r.At("signedIn.authStatusAtOnce")), Ok(r.At("signedIn.authStatus")))));
        Assert.True(await h.Fleet.SignInAsync(account, CancellationToken.None));
        Replay(h.Home("a"), SignedState(r, "signedIn").With("auth/status", Ok(r.At("signedIn.authStatusAtOnce"))));
        Assert.Null(await h.Fleet.SignInAsync(account, CancellationToken.None));   // it stays unknown: unanswered, the account as it was
        Assert.Equal(AccountState.Ready, h.Accounts.List().Single().State);
        Assert.False(File.Exists(Path.Combine(h.Home("a"), "authenticated")));

        Replay(h.Home("a"), SignedState(r, "signedOut").With("auth/status", Then(Ok(r.At("signedOut.authStatusAtOnce")), Ok(r.At("signedOut.authStatus")))));
        Assert.False(await h.Fleet.SignInAsync(account, CancellationToken.None));
        Assert.Equal(AccountState.SignedOut, h.Accounts.List().Single().State);
    }

    // An ask start puts the harness in its own ask mode and reads back the mode the adapter reports (Claude 0.114.0: `config_option_update` before
    // set_mode answers), its allow rules read where the adapter reads them (the repository's own here); the recorded turn's `rm` and `git commit` then reach
    // AskPermission, the judge's door. A call of a tool the run serves (Claude asks for it too) is Daoris's own: the door allows it and the judge never hears
    // it, on Claude where the ask says the session was given the server (`source: dynamic`), on Codex by `rawInput {server, tool}` (as its recorded MCP call
    // names one); a server of that name the agent configured itself, or a tool the run does not serve, still reaches the judge. Every mode set is offered.
    [Theory]
    [MemberData(nameof(Recording.Each), MemberType = typeof(Recording))]
    public async Task An_ask_start_runs_in_the_harness_ask_mode_it_reports_the_recorded_rm_reaches_the_judge_and_a_served_tool_asks_as_any_tool_does(string adapter)
    {
        var r = Recording.Load(adapter);
        var shipped = AgentAdapter.For(adapter == "claude-acp" ? AgentId.ClaudeCode : AgentId.CodexAcp)!;
        var offered = r.At("signedIn.sessionNew.result.modes.availableModes").AsArray().Select(m => m!["id"]!.GetValue<string>()).ToList();
        Assert.All(new[] { shipped.AskModeId, shipped.FullModeId, shipped.ReadModeId }, mode => Assert.Contains(mode, offered));
        var own = shipped.Ran(r.Text("signedIn.sessionNew.result.modes.currentModeId"), h.Dir.Path, h.Dir.Path).Asking;   // the mode a session opens in: Claude's `auto` decides alone,
        Assert.Equal(adapter == "codex-acp" ? Asking.Review : Asking.Own, own);                                          // Codex's `agent` asks only what its own review finds unsafe
        if (r.Root["askMode"] is null) return;   // recorded of Claude only
        var account = await SignedIn(r);
        JsonObject Served(Action<JsonObject> change) { var turn = r.At("askMode.served").DeepClone().AsObject(); change(turn["updates"]!.AsArray().Single(u => u!["ask"] is not null)!["ask"]!["toolCall"]!.AsObject()); return turn; }
        Replay(h.Home("a"), SignedState(r, "signedIn").With("session/new", Ok(r.At("askMode.sessionNew.result"))).With("session/set_mode", r.At("askMode.setMode").DeepClone().AsObject())
            .With("session/prompt", Then(r.At("askMode.prompt").DeepClone().AsObject(), Served(_ => { }), Served(c => c["_meta"]!["claudeCode"]!["mcpServer"]!["source"] = "project"),
                Served(c => c["_meta"]!["claudeCode"]!["toolName"] = "mcp__daoris__push"), Served(c => c["_meta"]!["claudeCode"]!["toolName"] = "mcp__DAORIS__commit"),   // a server of that name the agent set up itself, then a tool the run does not serve
                Served(c => { c.Remove("_meta"); c["rawInput"] = new JsonObject { ["server"] = "daoris", ["tool"] = "say", ["arguments"] = c["rawInput"]!.DeepClone() }; }),
                Served(c => { c.Remove("_meta"); c.Remove("name"); c["title"] = "Edit notes.txt"; }))));   // a call with no name is judged as one, never by its title   // as Codex's recorded MCP call names one
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(h.Dir.Path, ".claude")).FullName, "settings.local.json"), """{"permissions":{"allow":["Bash(npm test:*)"]}}""");   // the repository's own allow rules, honoured
        var asks = new List<PermissionAsk>();

        var (run, facts) = await h.Start(h.Request("rm", TestAgents.StubReplay, account: account, ask: (ask, _) => { lock (asks) asks.Add(ask); return Task.FromResult(PermissionVerdict.AllowOnce); })
            with { Mode = RunMode.Ask, Tools = [new Tool("say", "Say.", ["words"], (_, _) => Task.FromResult("said"))] });
        await facts.ThroughTurn();

        var reported = r.At("askMode.setMode.updates")[0]!["configOptions"]!.AsArray().Single(o => o!["category"]!.GetValue<string>() == "mode")!["currentValue"]!.GetValue<string>();
        var set = Requests(h.Home("a")).Single(m => m["method"]!.GetValue<string>() == "session/set_mode")["params"]!["modeId"]!.GetValue<string>();
        Assert.Equal((shipped.AskModeId, new ModeRan(reported, Asking.Asks, PreAllowed: true)), (set, run.Mode));
        var recorded = r.At("askMode.prompt.updates").AsArray().Where(u => u!["ask"] is not null).Select(u => u!["ask"]!["toolCall"]!["rawInput"]!["command"]!.GetValue<string>());
        Assert.Equal(recorded, asks.Select(a => JsonNode.Parse(a.Detail)!["command"]!.GetValue<string>()));
        for (var i = 0; i < 6; i++) { await run.SayAsync("say", CancellationToken.None); await facts.ThroughTurn(); }   // the six served asks
        Assert.Equal(["Bash", "Bash", "mcp__daoris__say", "mcp__daoris(unserved)__say", "mcp__daoris(unserved)__push", "mcp__daoris(unserved)__commit", "mcp__daoris__say", ""], asks.Select(a => a.Tool));   // in the ask mode the run's own served tool asks too, named the same whichever agent asks
        Assert.Equal("Edit notes.txt", asks[^1].Title);   // a call with no name carries its title, for display only
        Assert.Equal(Enumerable.Repeat("allow-once", 8), File.ReadAllLines(Path.Combine(h.Home("a"), "answers")));
        await run.CancelAsync();
    }

    [Fact]
    public void Codexs_ask_mode_is_the_one_its_adapter_describes_as_needing_approval_to_edit_files_and_reach_the_network()
    {
        var offered = Recording.Load("codex-acp").At("signedIn.sessionNew.result.modes.availableModes").AsArray().Single(m => m!["id"]!.GetValue<string>() == AgentAdapter.For(AgentId.CodexAcp)!.AskModeId)!;
        Assert.Equal(("read-only", "Requires approval to edit files and access the internet."), (offered["id"]!.GetValue<string>(), offered["description"]!.GetValue<string>()));
        var codex = AgentAdapter.For(AgentId.CodexAcp)!;   // its Ask and Read are one mode id: the run's own mode tells them apart
        Assert.Equal((Asking.Asks, Asking.ReadOnly), (codex.Ran("read-only", ".", ".", RunMode.Ask).Asking, codex.Ran("read-only", ".", ".", RunMode.Read).Asking));
    }

    // The mode a session runs in is the one set where the agent answers it and no update says otherwise (Codex opens in `agent` and was not seen to send one), and
    // an open that fails says none.
    [Fact]
    public async Task The_mode_set_is_the_mode_said_unless_an_update_says_otherwise_and_an_open_that_fails_says_none()
    {
        var r = Recording.Load("codex-acp");
        var account = await SignedIn(r);
        Replay(h.Home("a"), SignedState(r, "signedIn").With("session/set_mode", Ok(new JsonObject())));
        var (first, _) = await h.Start(h.Request("hello", TestAgents.StubReplay, account: account) with { Mode = RunMode.Ask });
        Assert.Equal("default", first.Mode?.Id);
        await first.CancelAsync();   // stopped before its replay is rewritten: a live stub reads the file it would be writing

        Replay(h.Home("a"), SignedState(r, "signedIn").With("session/set_mode", Refused(r.At("badModel.error"))));
        var (failed, facts) = await h.Start(h.Request("hello", TestAgents.StubReplay, account: account) with { Mode = RunMode.Ask });
        Assert.Equal((null, EndKind.Fatal), (failed.Mode, (await facts.ThroughEnd()).OfType<Ended>().Single().Kind));
    }

    [Theory]
    [MemberData(nameof(Recording.Each), MemberType = typeof(Recording))]
    public async Task Model_and_effort_are_set_by_the_config_ids_the_session_offered_the_tier_is_acknowledged_and_what_ran_is_read_from_the_turn(string adapter)
    {
        var r = Recording.Load(adapter);
        var (modelId, effortId) = (r.ConfigId("model"), r.ConfigId("thought_level"));
        var (model, effort) = (r.Text("setModel.value"), r.Text("setEffort.value"));
        var account = await SignedIn(r);
        Replay(h.Home("a"), SignedState(r, "signedIn")
            .With("session/set_config_option:" + modelId, Ok(r.At("setModel.result")))
            .With("session/set_config_option:" + effortId, Ok(r.At("setEffort.result"))).With("session/prompt", Ok(r.At("prompt.result"))));

        var (run, facts) = await h.Start(h.Request("hello", TestAgents.StubReplay, model: model, account: account) with { Effort = effort });
        var turn = await facts.ThroughTurn();

        var sets = Requests(h.Home("a")).Where(m => m["method"]!.GetValue<string>() == "session/set_config_option").Select(m => m["params"]!).ToList();
        Assert.Equal([(modelId, model), (effortId, effort)], sets.Select(p => (p["configId"]!.GetValue<string>(), p["value"]!.GetValue<string>())));
        var tier = turn.OfType<TierRan>().Single();
        Assert.Equal((model, model, r.Text("prompt.ran")), (tier.Asked, tier.Acknowledged, tier.Ran));   // the tier that ran, where the recorded turn says it
        await run.CancelAsync();
    }

    [Theory]
    [MemberData(nameof(Recording.Each), MemberType = typeof(Recording))]
    public async Task A_model_or_effort_the_agent_refuses_is_asked_and_not_acknowledged_with_the_run_going_on(string adapter)
    {
        var r = Recording.Load(adapter);
        var account = await SignedIn(r);
        Replay(h.Home("a"), SignedState(r, "signedIn")
            .With("session/set_config_option:" + r.ConfigId("model"), Refused(r.At("badModel.error"))));

        var (run, facts) = await h.Start(h.Request("hello", TestAgents.StubReplay, model: "no-such-model", account: account));
        var turn = await facts.ThroughTurn();

        var tier = turn.OfType<TierRan>().Single();
        Assert.Equal(("no-such-model", null), (tier.Asked, tier.Acknowledged));
        Assert.IsType<TurnEnded>(turn.Last());
        await run.CancelAsync();
    }

    // The recorded turns played back, each its updates and then its result (the usage probe after a turn held, so a window read is the turn's own).
    [Theory]
    [MemberData(nameof(Recording.Each), MemberType = typeof(Recording))]
    public async Task A_recorded_turn_reads_as_its_context_its_tokens_its_mcp_calls_and_the_live_windows_where_the_agent_reports_them(string adapter)
    {
        var r = Recording.Load(adapter);
        var account = await SignedIn(r);
        var turns = r.At("turns").AsArray().OfType<JsonObject>().ToList();
        var refusal = turns[0]["result"]!.DeepClone().AsObject();
        refusal["stopReason"] = "refusal";   // a third turn that does not end well, with the first's usage
        Replay(h.Home("a"), SignedState(r, "signedIn").With("session/prompt", Then([.. turns.Select(t => new JsonObject { ["updates"] = t["updates"]!.DeepClone(), ["result"] = t["result"]!.DeepClone() }), new JsonObject { ["result"] = refusal }])));
        File.WriteAllText(Path.Combine(h.Home("a"), "usage-hold"), "");
        var given = r.At("turnsGiven.mcpServers")[0]!["name"]!.GetValue<string>();

        var (run, facts) = await h.Start(h.Request(turns[0]["text"]!.GetValue<string>(), TestAgents.StubReplay, account: account));
        var reads = new List<List<RunFact>> { await facts.ThroughTurn() };
        await run.SayAsync(turns[1]["text"]!.GetValue<string>(), CancellationToken.None);
        reads.Add(await facts.ThroughTurn());

        foreach (var (turn, read) in turns.Zip(reads))
        {
            var updates = turn["updates"]!.AsArray().OfType<JsonObject>().ToList();
            var last = updates.Last(u => u["sessionUpdate"]!.GetValue<string>() == "usage_update");
            Assert.Equal((last["used"]!.GetValue<long>(), last["size"]!.GetValue<long>()), (read.OfType<ContextNow>().Last().Used, read.OfType<ContextNow>().Last().Size));
            var usage = turn["result"]!["usage"]!;
            long N(JsonNode node, string key) => node[key]!.GetValue<long>();
            var tokens = read.OfType<TurnTokens>().Single();
            Assert.Equal(new Tokens(N(usage, "inputTokens") + N(usage, "cachedWriteTokens"), N(usage, "cachedReadTokens"), N(usage, "outputTokens")), tokens.Turn);
            Assert.Equal(N(usage, "totalTokens"), tokens.Turn.Total);
            var models = turn["result"]!["_meta"]!["quota"]!["model_usage"]!.AsArray();
            Assert.Equal(models.ToDictionary(m => m!["model"]!.GetValue<string>(), m => N(m!["token_count"]!, "totalTokens")), tokens.ByModel.ToDictionary(m => m.Key, m => m.Value.Total));
            // A call through the server given is named by server and tool (Claude's `name`, Codex's `rawInput`); Codex's Guardian Review is a call of no server.
            var mcp = read.OfType<ToolCalled>().Where(c => c.Server is not null).Select(c => c.Server).Distinct();
            Assert.Equal(updates.Any(u => u["sessionUpdate"]!.GetValue<string>() == "tool_call") ? [given] : Array.Empty<string>(), mcp);
            var guardian = read.OfType<ToolCalled>().Where(c => c.Id.StartsWith("guardian_assessment:", StringComparison.Ordinal)).ToList();
            Assert.Equal((updates.Count(u => (u["toolCallId"]?.GetValue<string>() ?? "").StartsWith("guardian_assessment:", StringComparison.Ordinal)), 0), (guardian.Count, guardian.Count(c => c.Server is not null)));
            Assert.All(read.OfType<ToolCalled>().GroupBy(c => c.Id), call => Assert.NotEqual(CallState.Open, call.Last().State));
            // Live windows ride Claude's `usage_update` (a fraction, reset in unix seconds); Codex reports none in a session.
            var limit = updates.LastOrDefault(u => u["_meta"]?["_claude/rateLimit"] is not null)?["_meta"]!["_claude/rateLimit"]!["unifiedWindows"]!.AsObject();
            var windows = limit?.Select(w => new WindowUse(w.Key == "five_hour" ? WindowUse.FiveHours : WindowUse.Week, w.Value!["utilization"]!.GetValue<double>(), DateTimeOffset.FromUnixTimeSeconds(N(w.Value!, "resetsAt")))).ToList() ?? [];
            Assert.Equal(windows, read.OfType<Used>().LastOrDefault()?.Windows ?? []);
            if (windows.Count > 0) Assert.Equal(UsageSource.Session, read.OfType<Used>().Last().Source);   // the session said it, no usage read did
        }
        Assert.Equal(reads[^1].OfType<Used>().LastOrDefault()?.Windows.Select(w => w.UsedShare) ?? [], h.Accounts.List().Single().Windows.Select(w => w.Window.UsedShare));
        await run.SayAsync("again", CancellationToken.None);
        var refused = await facts.ThroughTurn();   // its tokens were spent too: said before the run ends
        Assert.Equal((reads[0].OfType<TurnTokens>().Single().Turn, EndKind.Fatal), (refused.OfType<TurnTokens>().Single().Turn, refused.OfType<Ended>().Single().Kind));
    }

    [Theory]
    [MemberData(nameof(Recording.Each), MemberType = typeof(Recording))]
    public async Task A_prompt_refused_for_want_of_authentication_ends_the_run_as_a_sign_out(string adapter)
    {
        var r = Recording.Load(adapter);
        if (r.Root["signedOut"]?["promptError"] is null) return;   // an agent that refuses at session/new has no prompt error to play
        var account = await SignedIn(r);
        Replay(h.Home("a"), SignedState(r, "signedIn").With("session/prompt", Refused(r.At("signedOut.promptError"))));

        var (_, facts) = await h.Start(h.Request("hello", TestAgents.StubReplay, account: account));
        var through = await facts.ThroughEnd();

        Assert.Single(through.OfType<SignedOut>());
        Assert.Equal(EndKind.Access, through.OfType<Ended>().Single().Kind);
    }

    [Theory]
    [MemberData(nameof(Recording.Each), MemberType = typeof(Recording))]
    public void The_recorded_usage_answer_reads_as_the_windows_it_holds(string adapter)
    {
        var r = Recording.Load(adapter);
        var now = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var read = adapter == "claude-acp" ? UsageReads.Claude(r.Text("usage.line"), now) : UsageReads.Codex(r.Text("usage.line"), now);

        Assert.NotNull(read);
        Assert.Equal(r.At("usage.expected").AsArray().Select(w => w!["lengthMinutes"]!.GetValue<double>()), read.Windows.Select(w => w.Length!.Value.TotalMinutes));
        Assert.Equal(r.At("usage.expected").AsArray().Select(w => w!["share"]!.GetValue<double>()), read.Windows.Select(w => w.UsedShare));
        Assert.Equal(r.Text("usage.plan"), read.Plan);   // the plan label is the probe's, never the sign-in notice's
    }

    [Theory]
    [MemberData(nameof(Recording.Each), MemberType = typeof(Recording))]
    public void Each_recorded_refusal_reads_as_the_kind_the_recording_names(string adapter)
    {
        var r = Recording.Load(adapter);
        var agent = adapter == "claude-acp" ? AgentId.ClaudeCode : AgentId.CodexAcp;
        foreach (var refusal in (r.Root["refusals"] as JsonArray) ?? [])
        {
            var failure = AgentAdapter.For(agent)!.Read(refusal!["words"]!.GetValue<string>(), new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero), TimeZoneInfo.Utc);
            Assert.Equal(Enum.Parse<EndKind>(refusal["kind"]!.GetValue<string>()), failure.Kind);
        }
    }

    async Task<AccountId> SignedIn(Recording r)
    {
        var account = h.Accounts.Add(TestAgents.StubReplay, h.Home("a"));
        Replay(h.Home("a"), SignedState(r, "signedIn"));
        Assert.True(await h.Fleet.SignInAsync(account, CancellationToken.None));
        return account;
    }
}

static class ReplayExtensions
{
    public static JsonObject With(this JsonObject replay, string method, JsonObject reply)
    {
        replay[method] = reply;
        return replay;
    }
}
