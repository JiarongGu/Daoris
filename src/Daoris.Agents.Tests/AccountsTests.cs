using Daoris.Kernel;
using Xunit;

namespace Daoris.Agents.Tests;

public class AccountsTests : IDisposable
{
    readonly Scratch dir = new();
    readonly FakeClock clock = new();
    readonly Accounts accounts;

    public AccountsTests() => accounts = new Accounts(new FileStore(dir.Path), clock);

    public void Dispose() => dir.Dispose();

    DateTimeOffset In(TimeSpan span) => clock.Now + span;
    static TimeSpan Min(int m) => TimeSpan.FromMinutes(m);
    static TimeSpan Day(int d) => TimeSpan.FromDays(d);

    AccountId Ready(string name, AgentId? agent = null)
    {
        var id = accounts.Add(agent ?? AgentId.ClaudeCode, name, dir.Sub(name));
        accounts.Record(id, new Ended(clock.Now, EndKind.Done, null));
        return id;
    }

    AccountState StateOf(AccountId id) => accounts.List().Single(a => a.Id == id).State;

    void Use(AccountId id, params (string Window, double Share, TimeSpan? Resets)[] windows) =>
        accounts.Record(id, new Used(clock.Now, windows.Select(w => new WindowUse(w.Window, w.Share, w.Resets is { } r ? In(r) : null)).ToList()));

    [Fact]
    public void A_new_account_is_signed_out_until_a_status_says_otherwise()
    {
        var id = accounts.Add(AgentId.ClaudeCode, "a", dir.Sub("a"));
        Assert.Equal(AccountState.SignedOut, StateOf(id));
        accounts.CheckSignIn(id, "garbage");
        Assert.Equal(AccountState.SignedOut, StateOf(id));
        accounts.CheckSignIn(id, "{\"loggedIn\": true}");
        Assert.Equal(AccountState.Ready, StateOf(id));
    }

    [Fact]
    public void Off_beats_every_other_state_and_on_makes_the_account_choosable_at_once()
    {
        var id = accounts.Add(AgentId.CodexAcp, "a", dir.Sub("a"));
        accounts.Switch(id, false);
        Assert.Equal(AccountState.Off, StateOf(id));
        accounts.Switch(id, true);
        Assert.Equal(AccountState.SignedOut, StateOf(id));
    }

    [Fact]
    public void Extra_billing_holds_the_account_back_until_the_owner_allows_it()
    {
        var id = Ready("a");
        Use(id, ("extra", 0.2, null), ("five_hour", 0.1, Min(60)));
        Assert.Equal(AccountState.ExtraBilling, StateOf(id));
        Assert.Null(accounts.Choose(AgentId.ClaudeCode, null));
        accounts.AllowExtra(id, true);
        Assert.Equal(AccountState.Ready, StateOf(id));
        Assert.Equal(id, accounts.Choose(AgentId.ClaudeCode, null));
    }

    [Fact]
    public void A_limit_holds_until_its_reset_and_the_clock_alone_lifts_it()
    {
        var id = Ready("a");
        accounts.Record(id, new Limited(clock.Now, null, In(Min(90)), "raw words"));
        Assert.Equal(AccountState.Limited, StateOf(id));
        Assert.Equal("raw words", accounts.List().Single().Note);
        clock.Now = In(Min(91));
        Assert.Equal(AccountState.Ready, StateOf(id));
    }

    [Fact]
    public void A_limit_with_no_reset_is_believed_for_sixty_minutes()
    {
        var id = Ready("a");
        accounts.Record(id, new Limited(clock.Now, null, null, "raw"));
        clock.Now = In(Min(59));
        Assert.Equal(AccountState.Limited, StateOf(id));
        clock.Now = In(Min(2));
        Assert.Equal(AccountState.Ready, StateOf(id));
    }

    [Fact]
    public void A_full_window_with_no_reset_is_unclear_and_a_nearly_full_one_is_near_the_limit()
    {
        var unclear = Ready("a");
        Use(unclear, ("five_hour", 1.0, null));
        Assert.Equal(AccountState.Unclear, StateOf(unclear));
        var near = Ready("b");
        Use(near, ("five_hour", 0.92, Min(30)));
        Assert.Equal(AccountState.NearLimit, StateOf(near));
        Assert.Equal(near, accounts.Choose(AgentId.ClaudeCode, null));
    }

    [Fact]
    public void A_readout_replaces_a_window_and_leaves_the_others()
    {
        var id = Ready("a");
        Use(id, ("five_hour", 0.5, Min(60)), ("seven_day", 0.2, Day(3)));
        Use(id, ("five_hour", 0.1, Min(60)));
        var windows = accounts.List().Single().Windows.ToDictionary(w => w.Window);
        Assert.Equal(0.1, windows["five_hour"].UsedShare);
        Assert.Equal(0.2, windows["seven_day"].UsedShare);
        Assert.All(windows.Values, w => Assert.Equal("readout", w.Source));
    }

    [Fact]
    public void Choice_takes_the_most_headroom_among_accounts_that_are_on_signed_in_and_unblocked()
    {
        var busy = Ready("busy");
        var idle = Ready("idle");
        var off = Ready("off");
        var signedOut = accounts.Add(AgentId.ClaudeCode, "out", dir.Sub("out"));
        var limited = Ready("limited");
        Use(busy, ("five_hour", 0.6, Min(60)));
        Use(idle, ("five_hour", 0.1, Min(60)));
        accounts.Switch(off, false);
        accounts.Record(limited, new Limited(clock.Now, null, In(Min(60)), "raw"));
        Assert.Equal(idle, accounts.Choose(AgentId.ClaudeCode, null));
        accounts.Switch(idle, false);
        Assert.Equal(busy, accounts.Choose(AgentId.ClaudeCode, null));
        Assert.NotEqual(signedOut, busy);
    }

    [Fact]
    public void A_tie_within_five_points_goes_to_the_weekly_window_that_lapses_first()
    {
        var later = Ready("later");
        var sooner = Ready("sooner");
        var worse = Ready("worse");
        Use(later, ("five_hour", 0.30, Min(60)), ("seven_day", 0.30, Day(5)));
        Use(sooner, ("five_hour", 0.34, Min(60)), ("seven_day", 0.34, Day(1)));
        Use(worse, ("five_hour", 0.40, Min(60)), ("seven_day", 0.40, Day(0) + Min(5)));
        Assert.Equal(sooner, accounts.Choose(AgentId.ClaudeCode, null));
    }

    [Fact]
    public void A_family_limit_holds_that_family_only()
    {
        var id = Ready("a");
        accounts.Record(id, new Limited(clock.Now, "Opus", In(Min(60)), "raw"));
        Assert.Equal(AccountState.Ready, StateOf(id));
        Assert.Null(accounts.Choose(AgentId.ClaudeCode, "Opus"));
        Assert.Equal(id, accounts.Choose(AgentId.ClaudeCode, "Sonnet"));
        Assert.Equal(id, accounts.Choose(AgentId.ClaudeCode, null));
    }

    [Fact]
    public void An_agent_chooses_among_its_own_accounts_and_no_others()
    {
        var claude = Ready("claude");
        Ready("codex", AgentId.CodexAcp);
        Assert.Equal(claude, accounts.Choose(AgentId.ClaudeCode, null));
        Assert.Null(accounts.Choose(AgentId.Dsh, null));
    }

    [Fact]
    public void A_failed_start_stores_a_wait_that_doubles_and_a_switch_clears()
    {
        var id = Ready("a");
        accounts.Record(id, new Ended(clock.Now, EndKind.Transient, "overloaded"));
        Assert.Equal(AccountState.Limited, StateOf(id));
        Assert.Equal(In(Min(1)), accounts.List().Single().RetryAt);
        clock.Now = In(Min(1));
        Assert.Equal(AccountState.Ready, StateOf(id));
        accounts.Record(id, new Ended(clock.Now, EndKind.Fatal, "odd"));
        Assert.Equal(In(Min(2)), accounts.List().Single().RetryAt);
        accounts.Switch(id, true);
        Assert.Null(accounts.List().Single().RetryAt);
        Assert.Equal(AccountState.Ready, StateOf(id));
    }

    [Fact]
    public void Waits_stop_doubling_at_sixteen_minutes_and_a_done_start_clears_them()
    {
        var id = Ready("a");
        for (var i = 0; i < 8; i++) accounts.Record(id, new Ended(clock.Now, EndKind.Transient, "x"));
        Assert.Equal(In(Min(16)), accounts.List().Single().RetryAt);
        accounts.Record(id, new Ended(clock.Now, EndKind.Done, null));
        Assert.Null(accounts.List().Single().RetryAt);
        accounts.Record(id, new Ended(clock.Now, EndKind.Transient, "x"));
        Assert.Equal(In(Min(1)), accounts.List().Single().RetryAt);
    }

    [Fact]
    public void A_sign_out_fact_signs_the_account_out_and_a_cancel_changes_nothing()
    {
        var id = Ready("a");
        accounts.Record(id, new Ended(clock.Now, EndKind.Cancelled, null));
        accounts.Record(id, new Said(clock.Now, "hello"));
        Assert.Equal(AccountState.Ready, StateOf(id));
        accounts.Record(id, new SignedOut(clock.Now, "authentication required"));
        Assert.Equal(AccountState.SignedOut, StateOf(id));
    }

    [Fact]
    public void Facts_persist_in_one_file_another_reader_sees()
    {
        var id = Ready("a");
        accounts.AllowExtra(id, true);
        var other = new Accounts(new FileStore(dir.Path), clock).List().Single();
        Assert.Equal(id, other.Id);
        Assert.True(other.AllowExtra);
        Assert.Single(Directory.GetFiles(dir.Path, "*.json"));
    }

    [Fact]
    public void A_row_for_the_window_never_carries_the_account_s_machine_path()
    {
        Ready("a");
        var json = System.Text.Json.JsonSerializer.Serialize(accounts.List());
        Assert.DoesNotContain(dir.Path.Replace("\\", "\\\\"), json);
        Assert.DoesNotContain(dir.Sub("a").Replace("\\", "\\\\"), json);
    }

    [Fact]
    public void An_unknown_agent_or_account_is_refused_naming_what_exists()
    {
        var error = Assert.Throws<ArgumentException>(() => accounts.Add(new AgentId("nope"), "a", dir.Sub("a")));
        Assert.Contains("claude-code", error.Message);
        Assert.Throws<ArgumentException>(() => accounts.Choose(new AgentId("nope"), null));
        Assert.Throws<KeyNotFoundException>(() => accounts.Switch(new AccountId("acct-none"), true));
    }
}
