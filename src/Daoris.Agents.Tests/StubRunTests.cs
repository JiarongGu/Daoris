using Xunit;

namespace Daoris.Agents.Tests;

[Trait("Category", "Process")]
public class StubRunTests : IDisposable
{
    readonly Harness h = new();

    public void Dispose() => h.Dispose();

    AccountState StateOf(AccountId id) => h.Accounts.List().Single(a => a.Id == id).State;

    static T One<T>(IEnumerable<RunFact> facts) where T : RunFact => facts.OfType<T>().Single();

    [Fact]
    public async Task A_start_says_names_its_tier_ends_its_turn_then_hands_on_the_usage_it_read_and_finishes_done()
    {
        var account = await h.SignedIn(TestAgents.Stub, "a");
        var (run, facts) = await h.Start(h.Request("hello", model: "stub-large"));
        Assert.Equal(account, run.Account);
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
        var end = Assert.IsType<Ended>(Assert.Single(await facts.ThroughEnd()));
        Assert.Equal(EndKind.Done, end.Kind);
        Assert.Equal(AccountState.Ready, StateOf(account));
    }

    [Fact]
    public async Task The_chosen_account_is_the_one_the_run_reports()
    {
        await h.SignedIn(TestAgents.Stub, "a");
        var second = await h.SignedIn(TestAgents.Stub, "b");
        h.Accounts.Record(h.Accounts.List()[0].Id, new Used(h.Clock.Now, [new WindowUse("five_hour", 0.8, h.Clock.Now.AddHours(2))]));
        var (run, _) = await h.Start(h.Request("hello"));
        Assert.Equal(second, run.Account);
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
    }

    [Fact]
    public async Task A_conversation_the_agent_does_not_know_ends_the_run_fatally_with_its_words()
    {
        var account = await h.SignedIn(TestAgents.Stub, "a");
        var (_, facts) = await h.Start(h.Request("x", account: account, resume: "stub-nowhere"));
        var end = Assert.IsType<Ended>((await facts.ThroughEnd()).Last());
        Assert.Equal(EndKind.Fatal, end.Kind);
        Assert.Contains("unknown conversation", end.Raw);
    }

    [Fact]
    public async Task A_limit_says_when_it_lifts_ends_with_limit_and_holds_the_account_back()
    {
        var account = await h.SignedIn(TestAgents.Stub, "a");
        var (_, facts) = await h.Start(h.Request("stub:limit"));
        var read = await facts.ThroughEnd();
        var limited = One<Limited>(read);
        Assert.Equal(new DateTimeOffset(2026, 12, 2, 7, 2, 0, TimeSpan.Zero), limited.ResetsAt);
        Assert.Equal(EndKind.Limit, One<Ended>(read).Kind);
        Assert.Equal(AccountState.Limited, StateOf(account));
        Assert.Null(h.Accounts.Choose(TestAgents.Stub, null));
    }

    [Fact]
    public async Task A_sign_out_ends_with_access_and_marks_the_account_signed_out()
    {
        var account = await h.SignedIn(TestAgents.Stub, "a");
        var (_, facts) = await h.Start(h.Request("stub:signout"));
        var read = await facts.ThroughEnd();
        Assert.IsType<SignedOut>(read.Single(f => f is SignedOut));
        Assert.Equal(EndKind.Access, One<Ended>(read).Kind);
        Assert.Equal(AccountState.SignedOut, StateOf(account));
    }

    [Fact]
    public async Task A_refusal_and_a_crash_end_fatally_and_a_failed_start_gives_the_account_a_wait()
    {
        var account = await h.SignedIn(TestAgents.Stub, "a");
        var (_, refused) = await h.Start(h.Request("stub:refuse"));
        var refusal = One<Ended>(await refused.ThroughEnd());
        Assert.Equal(EndKind.Fatal, refusal.Kind);
        Assert.Contains("refusal", refusal.Raw);
        Assert.Equal(h.Clock.Now.AddMinutes(1), h.Accounts.List().Single().RetryAt);

        h.Accounts.Switch(account, false);
        h.Accounts.Switch(account, true);
        var (_, crashed) = await h.Start(h.Request("stub:crash", account: account));
        var crash = One<Ended>(await crashed.ThroughEnd());
        Assert.Equal(EndKind.Fatal, crash.Kind);
        Assert.Contains("stub crashed", crash.Raw);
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
        var end = One<Ended>(await facts.ThroughEnd());
        Assert.Equal(EndKind.Cancelled, end.Kind);
    }

    [Fact]
    public async Task A_permission_ask_goes_to_the_caller_and_its_verdict_decides_what_the_agent_is_told()
    {
        await h.SignedIn(TestAgents.Stub, "a");
        var asked = new List<PermissionAsk>();
        Task<PermissionVerdict> Ask(PermissionAsk ask, CancellationToken _)
        {
            asked.Add(ask);
            return Task.FromResult(asked.Count == 2 ? PermissionVerdict.Deny("no") : PermissionVerdict.AllowForRun);
        }
        var (run, facts) = await h.Start(h.Request("stub:permission", ask: Ask));

        Assert.Equal("permission: yes", One<Said>(await facts.ThroughTurn()).Text);
        Assert.Equal("Edit", Assert.Single(asked).Tool);
        await run.SayAsync("stub:permission", CancellationToken.None);
        Assert.Equal("permission: yes", One<Said>(await facts.ThroughTurn()).Text);
        Assert.Single(asked);
    }

    [Fact]
    public async Task A_denied_permission_tells_the_agent_no()
    {
        await h.SignedIn(TestAgents.Stub, "a");
        var (_, facts) = await h.Start(h.Request("stub:permission", ask: (_, _) => Task.FromResult(PermissionVerdict.Deny("not here"))));
        Assert.Equal("permission: no", One<Said>(await facts.ThroughTurn()).Text);
    }

    [Fact]
    public async Task An_unknown_agent_a_model_not_offered_a_foreign_account_and_an_off_account_are_refused_by_name()
    {
        var account = await h.SignedIn(TestAgents.Stub, "a");
        var unknown = await Assert.ThrowsAsync<ArgumentException>(() => h.Fleet.StartAsync(h.Request("x", new AgentId("nope")), CancellationToken.None));
        Assert.Contains("stub", unknown.Message);
        Assert.Contains("claude-code", unknown.Message);
        var model = await Assert.ThrowsAsync<ArgumentException>(() => h.Fleet.StartAsync(h.Request("x", model: "gpt"), CancellationToken.None));
        Assert.Contains("stub-small", model.Message);
        var other = h.Accounts.Add(AgentId.ClaudeCode, "c", h.Home("c"));
        await Assert.ThrowsAsync<ArgumentException>(() => h.Fleet.StartAsync(h.Request("x", account: other), CancellationToken.None));
        h.Accounts.Switch(account, false);
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Fleet.StartAsync(h.Request("x", account: account), CancellationToken.None));
        h.Accounts.Switch(account, false);
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Fleet.StartAsync(h.Request("x"), CancellationToken.None));
        Assert.Contains(h.Fleet.Known, a => a.Id == TestAgents.Stub && a.Models.Contains("stub-large"));
    }

    [Fact]
    public async Task The_facts_of_a_run_are_read_once()
    {
        await h.SignedIn(TestAgents.Stub, "a");
        var (run, _) = await h.Start(h.Request("hello"));
        Assert.Throws<InvalidOperationException>(() => run.Facts);
    }
}
