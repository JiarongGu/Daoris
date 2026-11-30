using System.Text.Json.Nodes;
using Xunit;

namespace Daoris.Agents.Tests;

/// <summary>The rules of a run, against the stub: what is read as a failure, which account a conversation may be resumed under, what
/// ends a quiet turn, what a refused setting and a permission key do, when usage follows a turn.</summary>
[Trait("Category", "Process")]
public class RunRulesTests : IDisposable
{
    readonly Harness h = new();

    public void Dispose() => h.Dispose();

    static T One<T>(IEnumerable<RunFact> facts) where T : RunFact => facts.OfType<T>().Single();

    static string[] Names(IEnumerable<RunFact> facts) => [.. facts.Select(f => f.GetType().Name)];

    [Theory]
    [InlineData("The service was temporarily unavailable earlier and the queue overloaded, but here is the result.")]
    [InlineData("The log said API Error: 529 overloaded_error, which I ignored, and the answer is 4.")]
    [InlineData("Note: You've hit your session limit · resets 7am (UTC) is what the tool printed, not what I got.")]
    [InlineData("Result: authentication required was in the page I fetched.")]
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
    public async Task A_final_message_that_begins_with_a_recorded_limit_ends_the_run_with_limit()
    {
        await h.SignedIn(TestAgents.Stub, "a");
        var (_, facts) = await h.Start(h.Request("stub:say You've hit your weekly limit · resets Dec 5, 4pm (UTC)"));
        var read = await facts.ThroughEnd();
        Assert.Equal(new DateTimeOffset(2026, 12, 5, 16, 2, 0, TimeSpan.Zero), One<Limited>(read).ResetsAt);
        Assert.Equal(EndKind.Limit, One<Ended>(read).Kind);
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
        Assert.Contains("'alpha'", refused.Message);
        Assert.Contains("'beta'", refused.Message);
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
        Assert.IsType<TurnEnded>(turn.Last());

        await run.FinishAsync();
        Assert.Equal(EndKind.Done, ((Ended)(await facts.ThroughEnd()).Last()).Kind);
    }

    [Fact]
    public async Task A_quiet_turn_with_a_call_open_is_not_ended_until_the_call_is_done_and_the_quiet_bound_has_passed_again()
    {
        await h.SignedIn(TestAgents.StubQuiet, "q");
        var (_, facts) = await h.Start(h.Request("stub:calling", TestAgents.StubQuiet));
        await facts.Until(f => f is Said);
        h.Clock.Now += Harness.QuietEnd + Harness.QuietEnd;
        File.WriteAllText(Path.Combine(h.Home("q"), "release"), "");

        var done = await facts.Until(f => f is Said);
        Assert.Equal("call done", One<Said>(done).Text);
        Assert.DoesNotContain(done, f => f is TurnEnded);
        h.Clock.Now += Harness.QuietEnd;
        Assert.IsType<TurnEnded>((await facts.ThroughTurn()).Last());
    }

    [Fact]
    public async Task The_client_negotiates_session_failure_when_it_initializes_the_agent()
    {
        await h.SignedIn(TestAgents.Stub, "a");
        var (_, facts) = await h.Start(h.Request("hello"));
        await facts.ThroughTurn();
        var sent = JsonNode.Parse(File.ReadAllText(Path.Combine(h.Home("a"), "initialize.json")))!;
        Assert.True(sent["clientCapabilities"]!["sessionFailure"]!.GetValue<bool>());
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
    public async Task Allow_for_the_run_is_keyed_by_the_tool_s_kind_and_name_not_its_title()
    {
        await h.SignedIn(TestAgents.Stub, "a");
        var asked = new List<PermissionAsk>();
        Task<PermissionVerdict> Ask(PermissionAsk ask, CancellationToken _)
        {
            asked.Add(ask);
            return Task.FromResult(PermissionVerdict.AllowForRun);
        }
        var (_, facts) = await h.Start(h.Request("stub:allowkeys", ask: Ask));
        Assert.Equal("answers: yes yes yes", One<Said>(await facts.ThroughTurn()).Text);
        // the second ask has another title but the same kind and name; the third has the first's title with another kind and name
        Assert.Equal(["Write", "Bash"], asked.Select(a => a.Tool));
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
}
