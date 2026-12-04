using System.Text.Json.Nodes;
using Xunit;

namespace Daoris.Agents.Tests;

[Trait("Category", "Process")]
public class StubRunTests : IDisposable
{
    readonly Harness h = new();

    public void Dispose() => h.Dispose();

    AccountState StateOf(AccountId id) => h.Accounts.List().Single(a => a.Id == id).State;

    static T One<T>(IEnumerable<RunFact> facts) where T : RunFact => facts.OfType<T>().Single();

    static Tool Ask(List<string> calls) => new("ask", "Ask a role a question.", ["role", "words"], (arguments, _) =>
    {
        calls.Add(arguments["role"] + "/" + arguments["words"]);
        return Task.FromResult("YES " + arguments["words"]);
    });

    // A mode the agent reports after the open (here as the turn begins) is a fact of the run, beside the one it opened in.
    [Fact]
    public async Task A_tool_is_served_over_the_runs_own_connection_a_call_that_names_a_field_it_has_not_is_refused_and_a_later_mode_is_a_fact()
    {
        await h.SignedIn(TestAgents.Stub, "a");
        var calls = new List<string>();
        var (run, facts) = await h.Start(h.Request("stub:mode default\nstub:tool ask {\"role\":\"reviewer\",\"words\":\"may I\"}") with { Tools = [Ask(calls)], Mode = RunMode.Full });
        var turn = await facts.ThroughTurn();
        Assert.Equal((new ModeRan("bypassPermissions", Asking.Full, false), new ModeRan("default", Asking.Asks, false)), (run.Mode, One<ModeChanged>(turn).Mode));
        Assert.Equal("tools [ask] discover ok: YES may I", One<Said>(turn).Text);
        Assert.Equal(["reviewer/may I"], calls);
        Assert.Equal([false, true], turn.OfType<ServerGiven>().Where(s => s.Name == "daoris").Select(s => s.Connected));   // given at the open, connected once reached

        var handed = JsonNode.Parse(File.ReadAllText(Directory.GetFiles(h.Dir.Path, "mcp-servers", SearchOption.AllDirectories).Single()))!.AsArray();
        Assert.Equal("acp", handed.Single()!["type"]!.GetValue<string>());   // no program of ours is started for it
        Assert.Equal("bypassPermissions", File.ReadAllText(Directory.GetFiles(h.Dir.Path, "mode", SearchOption.AllDirectories).Single()));

        var (_, again) = await h.Start(h.Request("stub:tool ask {\"role\":\"r\",\"words\":\"w\",\"line\":\"other\"}") with { Tools = [Ask(calls)] });
        Assert.StartsWith("tools [ask] discover ok: error ", One<Said>(await again.ThroughTurn()).Text);
        Assert.Single(calls);   // the handler never ran
    }

    // A field may be a flag, a number or a list, and may be left out: the handler reads each given one as its JSON, and a value of another kind is refused.
    [Fact]
    public async Task A_tools_typed_fields_may_be_left_out_reach_the_handler_as_their_json_and_one_of_another_kind_is_refused()
    {
        await h.SignedIn(TestAgents.Stub, "a");
        var given = new List<string>();
        var log = new Tool("log", "Read the log.", [new Field("count", FieldKind.Number, true), new Field("paths", FieldKind.List, true), new Field("staged", FieldKind.Flag, true)],
            (a, _) => { given.Add(string.Join(";", a.OrderBy(p => p.Key).Select(p => $"{p.Key}={p.Value}"))); return Task.FromResult("ok"); });
        foreach (var (call, said) in new[] { ("""{"count":3,"paths":["a.txt"],"staged":true}""", "ok"), ("{}", "ok"), ("""{"count":"3"}""", "error ") })
            Assert.StartsWith("tools [log] discover ok: " + said, One<Said>(await (await h.Start(h.Request("stub:tool log " + call) with { Tools = [log] })).Facts.ThroughTurn()).Text);
        Assert.Equal(["count=3;paths=[\"a.txt\"];staged=true", ""], given);   // the third never ran
    }

    [Fact]
    public async Task A_start_says_names_its_tier_ends_its_turn_then_hands_on_the_usage_it_read_and_finishes_done()
    {
        var account = await h.SignedIn(TestAgents.Stub, "a");
        var (run, facts) = await h.Start(h.Request("hello", model: "stub-large"));
        Assert.Equal(account, run.Account);
        Assert.Equal((new ModeRan("auto", Asking.Own, false), false), (run.Mode, File.Exists(Path.Combine(h.Home("a"), "mode"))));   // no mode is set: the agent's own, as it reports
        Assert.Throws<InvalidOperationException>(() => run.Facts);   // the starter read them once
        Assert.StartsWith("stub-", run.Conversation);

        var turn = await facts.ThroughTurn();
        Assert.Equal(["Said", "TierRan", "TurnEnded"], turn.Select(f => f.GetType().Name));
        Assert.Equal("answer 1: hello", One<Said>(turn).Text);
        var tier = One<TierRan>(turn);
        Assert.Equal(("stub-large", "stub-large", "stub-large"), (tier.Asked, tier.Acknowledged, tier.Ran));
        var used = One<Used>(await facts.Until(f => f is Used));
        Assert.Equal("five_hour", used.Windows.Single().Window);
        Assert.Equal(0.25, h.Accounts.List().Single().Windows.Single(w => w.Window == "five_hour").UsedShare);

        await run.FinishAsync();
        Assert.Equal(EndKind.Done, Assert.IsType<Ended>(Assert.Single(await facts.ThroughEnd())).Kind);
        Assert.Equal(AccountState.Ready, StateOf(account));
    }

    [Fact]
    public async Task The_next_turn_continues_the_same_conversation_and_may_not_start_while_one_runs()
    {
        await h.SignedIn(TestAgents.Stub, "a");
        var (run, facts) = await h.Start(h.Request("stub:wait"));
        await facts.Until(f => f is Said);
        await Assert.ThrowsAsync<InvalidOperationException>(() => run.SayAsync("too soon", CancellationToken.None));
        await run.CancelAsync();
        await facts.ThroughEnd();
        await Assert.ThrowsAsync<InvalidOperationException>(() => run.SayAsync("after the end", CancellationToken.None));

        var (second, secondFacts) = await h.Start(h.Request("one"));
        await secondFacts.ThroughTurn();
        await second.SayAsync("two", CancellationToken.None);
        Assert.Equal("answer 2: two", One<Said>(await secondFacts.ThroughTurn()).Text);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_resume_continues_the_conversation_and_discards_a_replay(bool onlyLoad)
    {
        var account = await h.SignedIn(TestAgents.Stub, "a");
        var (first, firstFacts) = await h.Start(h.Request("one"));
        await firstFacts.ThroughTurn();
        await first.FinishAsync();
        if (onlyLoad) File.WriteAllText(Path.Combine(h.Home("a"), "load-only"), "");

        var (second, facts) = await h.Start(h.Request("two", account: account, resume: first.Conversation));
        var turn = await facts.ThroughTurn();
        Assert.Equal("answer 2: two", One<Said>(turn).Text);
        Assert.Equal(first.Conversation, second.Conversation);
        Assert.True(JsonNode.Parse(File.ReadAllText(Path.Combine(h.Home("a"), "initialize.json")))!["clientCapabilities"]!["sessionFailure"]!.GetValue<bool>());
    }

    [Theory]
    [InlineData("stub:limit", EndKind.Limit, "session limit", AccountState.Limited)]
    [InlineData("stub:signout", EndKind.Access, "authentication required", AccountState.SignedOut)]
    [InlineData("hello", EndKind.Access, "Authentication required", AccountState.SignedOut)]   // refused a session, with the stub signed out
    [InlineData("stub:refuse", EndKind.Fatal, "refusal", AccountState.Limited)]
    [InlineData("stub:crash", EndKind.Fatal, "stub crashed", AccountState.Limited)]
    public async Task A_failing_agent_ends_the_run_with_its_kind_and_words_and_the_account_shows_it(string prompt, EndKind kind, string words, AccountState state)
    {
        var account = await h.SignedIn(TestAgents.Stub, "a");
        if (prompt == "hello") File.WriteAllText(Path.Combine(h.Home("a"), "signed-out"), "");
        var (_, facts) = await h.Start(h.Request(prompt));
        var read = await facts.ThroughEnd();
        Assert.Equal(kind, One<Ended>(read).Kind);
        Assert.Contains(words, One<Ended>(read).Raw);
        Assert.Equal(state, StateOf(account));
        Assert.Equal(kind == EndKind.Access, read.Any(f => f is SignedOut));
        Assert.Equal(kind == EndKind.Limit, read.Any(f => f is Limited { ResetsAt: { } r } && r == new DateTimeOffset(2026, 12, 2, 7, 2, 0, TimeSpan.Zero)));
        Assert.Equal(kind == EndKind.Fatal ? h.Clock.Now.AddMinutes(1) : null, h.Accounts.List().Single().RetryAt);
    }

    [Fact]
    public async Task An_auth_code_during_a_prompt_is_not_a_sign_out_and_the_words_a_failure_carries_hold_no_key_and_no_url_userinfo()
    {
        var account = await h.SignedIn(TestAgents.Stub, "a");
        var (_, internalError) = await h.Start(h.Request("stub:internal"));
        var read = await internalError.ThroughEnd();
        Assert.DoesNotContain(read, f => f is SignedOut);
        Assert.Equal(EndKind.Fatal, One<Ended>(read).Kind);
        Assert.NotEqual(AccountState.SignedOut, StateOf(account));

        h.Accounts.Switch(account, true);
        var (_, leak) = await h.Start(h.Request("stub:leak", account: account));
        var raw = One<Ended>(await leak.ThroughEnd()).Raw!;
        Assert.DoesNotContain("sk-sekret-1", raw);
        Assert.DoesNotContain("hunter2", raw);
        Assert.Contains("https://***@host.example", raw);
    }

    [Fact]
    public async Task A_cancel_reaps_the_agent_and_what_it_started_and_ends_cancelled()
    {
        await h.SignedIn(TestAgents.Stub, "a");
        var (run, facts) = await h.Start(h.Request("stub:spawn"));
        var held = One<Said>(await facts.Until(f => f is Said)).Text["child holds ".Length..];
        Assert.Throws<IOException>(() => File.Open(held, FileMode.Open, FileAccess.ReadWrite, FileShare.None));

        await run.CancelAsync();
        Assert.True(SpinWait.SpinUntil(() => { try { File.Open(held, FileMode.Open, FileAccess.ReadWrite, FileShare.None).Dispose(); return true; } catch (IOException) { return false; } }, Harness.Guard));
        Assert.Equal(EndKind.Cancelled, One<Ended>(await facts.ThroughEnd()).Kind);
    }

    [Fact]
    public async Task An_unknown_agent_a_model_not_offered_a_foreign_account_an_off_account_and_a_start_in_a_mode_the_agent_has_not_are_refused_by_name()
    {
        var account = await h.SignedIn(TestAgents.Stub, "a");
        foreach (var mode in new[] { RunMode.Read, RunMode.Ask, RunMode.Full })
            Assert.Contains("openai-compatible", (await Assert.ThrowsAsync<ArgumentException>(() => h.Fleet.StartAsync(h.Request("x", agent: AgentId.OpenAiCompatible) with { Mode = mode }, CancellationToken.None))).Message);
        var unknown = await Assert.ThrowsAsync<ArgumentException>(() => h.Fleet.StartAsync(h.Request("x", new AgentId("nope")), CancellationToken.None));
        Assert.Equal((true, true), (unknown.Message.Contains("stub"), unknown.Message.Contains("claude-code")));
        var model = await Assert.ThrowsAsync<ArgumentException>(() => h.Fleet.StartAsync(h.Request("x", model: "gpt"), CancellationToken.None));
        Assert.Contains("stub-small", model.Message);
        var other = h.Accounts.Add(AgentId.ClaudeCode, h.Home("c"));
        await Assert.ThrowsAsync<ArgumentException>(() => h.Fleet.StartAsync(h.Request("x", account: other), CancellationToken.None));
        h.Accounts.Switch(account, false);
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Fleet.StartAsync(h.Request("x", account: account), CancellationToken.None));
        h.Accounts.Switch(account, false);
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Fleet.StartAsync(h.Request("x"), CancellationToken.None));
        Assert.Contains(h.Fleet.Known, a => a.Id == TestAgents.Stub && a.Models.Contains("stub-large"));
    }

    static string[] Names(IEnumerable<RunFact> facts) => [.. facts.Select(f => f.GetType().Name)];

    [Theory]
    [InlineData("The service was temporarily unavailable earlier and the queue overloaded, but here is the result.")]
    [InlineData("The log said API Error: 529 overloaded_error, which I ignored, and the answer is 4.")]
    public async Task A_final_answer_that_only_mentions_a_failure_mid_sentence_ends_its_turn_and_the_run_ends_done(string answer)
    {
        var account = await h.SignedIn(TestAgents.Stub, "a");
        var (run, facts) = await h.Start(h.Request("stub:say " + answer));
        var turn = await facts.ThroughTurn();
        Assert.Equal(answer, One<Said>(turn).Text);
        Assert.IsType<TurnEnded>(turn.Last());

        await run.FinishAsync();
        var end = (Ended)(await facts.ThroughEnd()).Last();
        Assert.Equal(EndKind.Done, end.Kind);
        Assert.Equal(AccountState.Ready, h.Accounts.List().Single(a => a.Id == account).State);
    }

    [Fact]
    public async Task A_resume_under_another_account_is_refused_naming_both_and_without_one_goes_to_the_conversation_s_own()
    {
        var a = await h.SignedIn(TestAgents.Stub, "alpha");
        var b = await h.SignedIn(TestAgents.Stub, "beta");
        var (first, firstFacts) = await h.Start(h.Request("one", account: a));
        await firstFacts.ThroughTurn();
        await first.FinishAsync();

        var refused = await Assert.ThrowsAsync<ArgumentException>(() => h.Fleet.StartAsync(h.Request("two", account: b, resume: first.Conversation), CancellationToken.None));
        Assert.Contains("'stub #1'", refused.Message);
        Assert.Contains("'stub #2'", refused.Message);
        Assert.Contains("home", refused.Message);

        h.Accounts.Record(a, new Used(h.Clock.Now, [new WindowUse("five_hour", 0.8, h.Clock.Now.AddHours(2))]));
        Assert.Equal(b, h.Accounts.Choose(TestAgents.Stub, null));
        var (second, facts) = await h.Start(h.Request("two", resume: first.Conversation));
        Assert.Equal(a, second.Account);
        Assert.Equal("answer 2: two", One<Said>(await facts.ThroughTurn()).Text);
    }

    [Fact]
    public async Task Finishing_in_the_middle_of_a_turn_waits_for_the_turn_to_end_and_then_ends_done()
    {
        await h.SignedIn(TestAgents.Stub, "a");
        var (run, facts) = await h.Start(h.Request("stub:hold"));
        var finish = run.FinishAsync();
        Assert.False(finish.IsCompleted);

        File.WriteAllText(Path.Combine(h.Home("a"), "release"), "");
        await finish.WaitAsync(Harness.Guard);
        var read = await facts.ThroughEnd();
        Assert.Contains(read, f => f is TurnEnded);
        Assert.Equal(EndKind.Done, ((Ended)read.Last()).Kind);
    }

    [Fact]
    public async Task A_quiet_turn_that_says_no_end_is_ended_once_the_clock_passes_the_quiet_bound()
    {
        await h.SignedIn(TestAgents.StubQuiet, "q");
        var (run, facts) = await h.Start(h.Request("stub:silent", TestAgents.StubQuiet));
        await facts.Until(f => f is Said);
        h.Clock.Now += Harness.QuietEnd;
        var turn = await facts.ThroughTurn();
        Assert.True(Assert.IsType<TurnEnded>(turn.Last()).Quiet);   // the agent never said so

        await run.FinishAsync();
        Assert.Equal(EndKind.Done, ((Ended)(await facts.ThroughEnd()).Last()).Kind);
    }

    [Fact]
    public async Task A_model_the_agent_refuses_to_set_lets_the_open_go_on_with_the_tier_asked_and_not_acknowledged()
    {
        await h.SignedIn(TestAgents.Stub, "a");
        File.WriteAllText(Path.Combine(h.Home("a"), "reject-model"), "");
        var (_, facts) = await h.Start(h.Request("hello", model: "stub-large"));
        var turn = await facts.ThroughTurn();
        var tier = One<TierRan>(turn);
        Assert.Equal(("stub-large", null, "stub-small"), (tier.Asked, tier.Acknowledged, tier.Ran));
        Assert.IsType<TurnEnded>(turn.Last());
    }

    [Fact]
    public async Task A_permission_ask_goes_to_the_caller_for_each_call_whose_verdict_the_agent_is_told_and_allow_once_never_picks_an_always_option()
    {
        await h.SignedIn(TestAgents.Stub, "a");
        var asked = new List<PermissionAsk>();
        Task<PermissionVerdict> Ask(PermissionAsk ask, CancellationToken _)
        {
            asked.Add(ask);
            return Task.FromResult(PermissionVerdict.AllowOnce);
        }
        var (_, facts) = await h.Start(h.Request("stub:allowkeys", ask: Ask));
        Assert.Equal("answers: yes yes yes", One<Said>(await facts.ThroughTurn()).Text);
        Assert.Equal(3, asked.Count);   // every call is asked

        var (_, denied) = await h.Start(h.Request("stub:allowkeys", ask: (_, _) => Task.FromResult(PermissionVerdict.Deny("not here"))));
        Assert.Equal("answers: no no no", One<Said>(await denied.ThroughTurn()).Text);
        File.WriteAllText(Path.Combine(h.Home("a"), "always-only"), "");
        var (_, once) = await h.Start(h.Request("stub:allowkeys", ask: (_, _) => Task.FromResult(PermissionVerdict.AllowOnce)));
        Assert.Equal("answers: no no no", One<Said>(await once.ThroughTurn()).Text);   // where the agent offers only an always option, the one left to select is the reject
    }

    [Fact]
    public async Task Usage_follows_a_turn_after_it_and_at_most_once_in_five_minutes_for_an_account()
    {
        await h.SignedIn(TestAgents.Stub, "a");
        var (run, facts) = await h.Start(h.Request("one"));
        var read = await facts.Until(f => f is Used);
        await run.SayAsync("two", CancellationToken.None);
        read.AddRange(await facts.ThroughTurn());
        h.Clock.Now += TimeSpan.FromMinutes(5);
        await run.SayAsync("three", CancellationToken.None);
        read.AddRange(await facts.Until(f => f is Used));

        Assert.Equal(["Said", "TierRan", "TurnEnded", "Used", "Said", "TierRan", "TurnEnded", "Said", "TierRan", "TurnEnded", "Used"], Names(read));
    }

    [Fact]
    public async Task A_build_cue_writes_the_named_file_and_commits_it_on_the_current_branch_then_ends_its_turn()
    {
        await h.SignedIn(TestAgents.Stub, "a");
        var copy = Directory.CreateDirectory(h.Dir.Sub("copy")).FullName;   // a folder of its own: the scratch root holds the harness's store and records, written all the while, and `git add -A` there reads them
        foreach (var args in new string[][] { ["init", "-q", "-b", "work"], ["config", "user.name", "t"], ["config", "user.email", "t@example.invalid"] })
            Git(copy, args);
        var (_, facts) = await h.Start(h.Request("make it\nstub:build out.txt hello there\nthanks") with { WorkingDirectory = copy });
        var turn = await facts.ThroughTurn();

        Assert.IsType<TurnEnded>(turn[^1]);
        Assert.Equal("hello there", Git(copy, "show", "HEAD:out.txt").Trim());
        Assert.Equal("work 1", Git(copy, "rev-parse", "--abbrev-ref", "HEAD").Trim() + " " + Git(copy, "rev-list", "--count", "HEAD").Trim());
    }

    // A sign-in of a kind with no installed adapter installs it first, once for two accounts at once (test-only: the install points the toolchain at the
    // stub, where the host runs npm); a failed or late install, no installer and a program that does not start are each said with their reason.
    [Fact]
    public async Task A_sign_in_installs_a_missing_adapter_first_once_for_two_accounts_and_one_that_cannot_be_installed_or_started_says_why()
    {
        var (gate, installs, waiting, log, phases, chain) = (new TaskCompletionSource(), 0, 0, new List<string>(), new List<SignInPhase>(), (Toolchain?)null);
        Func<AgentId, CancellationToken, Task> install = async (kind, ct) => { Interlocked.Increment(ref installs); await gate.Task.WaitAsync(ct); chain!.Set(kind, new ToolEntry("stub", "stub", Harness.Stub)); };
        using var fleet = new Harness(with: o => (chain = o.Toolchain) is null ? o : o with { Install = (kind, ct) => install(kind, ct), Log = line => { lock (log) log.Add(line); } });
        void Heard(SignInPhase p) { lock (phases) phases.Add(p); if (p == SignInPhase.Installing && Interlocked.Increment(ref waiting) == 2) gate.SetResult(); }
        var (a, b) = (fleet.Accounts.Add(AgentId.ClaudeCode, fleet.Home("a")), fleet.Accounts.Add(AgentId.ClaudeCode, fleet.Home("b")));

        Assert.Equal(new bool?[] { true, true }, await Task.WhenAll(fleet.Fleet.SignInAsync(a, CancellationToken.None, Heard), fleet.Fleet.SignInAsync(b, CancellationToken.None, Heard)));
        Assert.Equal((1, "Installing Installing Starting Starting"), (installs, string.Join(" ", phases)));
        install = (_, _) => throw new System.Net.Http.HttpRequestException("npm view failed: E404");   // whatever the installer throws keeps its cause
        var failed = await Assert.ThrowsAsync<AgentUnstarted>(() => fleet.Fleet.SignInAsync(fleet.Accounts.Add(AgentId.CodexAcp, fleet.Home("c")), CancellationToken.None));
        Assert.Equal((UnstartedKind.InstallFailed, "npm view failed: E404", true), (failed.Kind, failed.Why, log.Any(l => l.Contains("installed claude-code")) && log.Any(l => l.Contains("E404"))));   // and logged

        using var late = new Harness(with: o => o with { Install = (_, ct) => Task.Delay(Timeout.Infinite, ct), InstallTimeout = TimeSpan.FromMilliseconds(50) });
        Assert.Equal(UnstartedKind.InstallLate, (await Assert.ThrowsAsync<AgentUnstarted>(() => late.Fleet.SignInAsync(late.Accounts.Add(AgentId.ClaudeCode, late.Home("a")), CancellationToken.None))).Kind);
        Assert.Equal(UnstartedKind.NotInstalled, (await Assert.ThrowsAsync<AgentUnstarted>(() => h.Fleet.SignInAsync(h.Accounts.Add(AgentId.ClaudeCode, h.Home("a")), CancellationToken.None))).Kind);   // nothing installs it
        var d = h.Accounts.Add(AgentId.OpenAiCompatible, h.Home("d"));   // its program is on no path
        Assert.Equal(UnstartedKind.NotStarted, (await Assert.ThrowsAsync<AgentUnstarted>(() => h.Fleet.SignInAsync(d, CancellationToken.None))).Kind);
        Assert.Equal((null, AccountState.SignedOut), (await h.Fleet.ReadUsageAsync(d, CancellationToken.None), StateOf(d)));   // the account as it was
    }

    // The owner cancels the install a sign-in waits on: the sign-in stops saying so, nothing is recorded, and a later sign-in installs afresh.
    [Fact]
    public async Task A_cancelled_install_stops_the_sign_in_waiting_on_it_records_nothing_and_the_next_sign_in_installs_afresh()
    {
        var (gate, started, installs, chain) = (new TaskCompletionSource(), new TaskCompletionSource(), 0, (Toolchain?)null);
        using var fleet = new Harness(with: o => (chain = o.Toolchain) is null ? o : o with
        {
            Install = async (kind, ct) => { Interlocked.Increment(ref installs); started.TrySetResult(); await gate.Task.WaitAsync(ct); chain!.Set(kind, new ToolEntry("stub", "stub", Harness.Stub)); },
        });
        var account = fleet.Accounts.Add(AgentId.ClaudeCode, fleet.Home("a"));

        var signing = fleet.Fleet.SignInAsync(account, CancellationToken.None);
        await started.Task.WaitAsync(Harness.Guard);
        Assert.True(await fleet.Fleet.CancelInstallAsync(AgentId.ClaudeCode));

        Assert.Equal(UnstartedKind.InstallCancelled, (await Assert.ThrowsAsync<AgentUnstarted>(() => signing)).Kind);
        Assert.False(fleet.Fleet.Installed(AgentId.ClaudeCode));
        gate.SetResult();
        Assert.Equal((true, 2), (await fleet.Fleet.SignInAsync(account, CancellationToken.None), installs));
    }

    // An install that is past the point it can be stopped finishes: the cancel is answered false (it had already completed) and the sign-in goes on.
    [Fact]
    public async Task A_cancel_that_comes_after_the_install_cannot_be_stopped_answers_that_it_had_already_completed()
    {
        var (gate, started, chain) = (new TaskCompletionSource(), new TaskCompletionSource(), (Toolchain?)null);
        using var fleet = new Harness(with: o => (chain = o.Toolchain) is null ? o : o with
        {
            Install = async (kind, _) => { started.TrySetResult(); await gate.Task; chain!.Set(kind, new ToolEntry("stub", "stub", Harness.Stub)); },   // it does not stop for a cancel
        });
        var account = fleet.Accounts.Add(AgentId.ClaudeCode, fleet.Home("a"));
        var signing = fleet.Fleet.SignInAsync(account, CancellationToken.None);
        await started.Task.WaitAsync(Harness.Guard);

        var cancelling = fleet.Fleet.CancelInstallAsync(AgentId.ClaudeCode);
        gate.SetResult();

        Assert.Equal((false, true), (await cancelling, await signing));
        Assert.False(await fleet.Fleet.CancelInstallAsync(AgentId.ClaudeCode));   // none runs now
    }

    static string Git(string folder, params string[] args)
    {
        var info = new System.Diagnostics.ProcessStartInfo("git") { WorkingDirectory = folder, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) info.ArgumentList.Add(a);
        using var process = System.Diagnostics.Process.Start(info)!;
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        if (!process.WaitForExit(30_000)) { process.Kill(true); throw new TimeoutException($"git {string.Join(' ', args)}"); }
        return process.ExitCode == 0 ? output : throw new InvalidOperationException($"git {string.Join(' ', args)}: {error.Result}");
    }
}
