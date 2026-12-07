using System.Text.Json;
using Daoris.Kernel;
using Xunit;

namespace Daoris.Drivers.Tests;

public class AccountsTests : IDisposable
{
    readonly Scratch dir = new();
    readonly FakeClock clock = new();
    readonly Accounts accounts;
    readonly FileStore store;

    public AccountsTests() => accounts = new Accounts(store = new FileStore(dir.Path), clock, protection: TestAgents.Protection);

    public void Dispose() => dir.Dispose();

    DateTimeOffset In(TimeSpan span) => clock.Now + span;
    static TimeSpan Min(int m) => TimeSpan.FromMinutes(m);

    AccountId Ready(string name, AgentId? agent = null)
    {
        var id = accounts.Add(agent ?? AgentId.ClaudeCode, dir.Sub(name));
        accounts.Record(id, new SignedIn(clock.Now));
        return id;
    }

    AccountView View(AccountId id) => accounts.List().Single(a => a.Id == id);

    AccountState StateOf(AccountId id) => View(id).State;

    void Use(AccountId id, params (TimeSpan Length, double Share, TimeSpan? Resets)[] windows) =>
        accounts.Record(id, new Used(clock.Now, windows.Select(w => new WindowUse(w.Length, w.Share, w.Resets is { } r ? In(r) : null)).ToList(), UsageSource.Cli));

    [Fact]
    public void The_machines_own_sign_in_of_an_agent_is_its_own_folder()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Assert.Equal(Path.Combine(profile, ".claude"), accounts.MachineHomeOf(AgentId.ClaudeCode));
        Assert.Equal(Path.Combine(profile, ".codex"), accounts.MachineHomeOf(AgentId.CodexAcp));
    }

    [Fact]
    public void An_account_is_added_with_no_name_and_is_known_by_its_id_and_by_its_provider_and_number_and_a_rename_sets_and_clears_the_owner_s_label()
    {
        var (a, b, c) = (accounts.Add(AgentId.ClaudeCode, dir.Sub("a")), accounts.Add(AgentId.ClaudeCode, dir.Sub("b")), accounts.Add(AgentId.CodexAcp, dir.Sub("c")));
        Assert.Equal(["Claude Code 1", "Claude Code 2", "Codex 1"], accounts.List().Select(x => x.Tag));
        Assert.Equal((3, true), (new[] { a, b, c }.Distinct().Count(), accounts.List().All(x => x.Label is null)));
        Assert.Equal((b, b, b), (accounts.Find("Claude Code 2")!.Id, accounts.Find(b.Value)!.Id, accounts.Find("claude-code #2")!.Id));   // the command form of an account keeps working
        Assert.Null(accounts.Find("nobody"));

        accounts.Rename(b, "  Work  ");
        Assert.Equal(("Work", "Claude Code 2"), (View(b).Label, View(b).Tag));   // the label is the owner's and never the key
        accounts.Rename(b, " ");
        Assert.Null(View(b).Label);
    }

    [Fact]
    public void A_record_with_no_number_beside_good_ones_leaves_the_good_ones_listed_and_a_write_keeps_them()
    {
        var (a, b) = (accounts.Add(AgentId.ClaudeCode, dir.Sub("a")), accounts.Add(AgentId.CodexAcp, dir.Sub("b")));
        var file = store.Read<System.Text.Json.Nodes.JsonObject>("accounts")!;
        file["accounts"]!.AsArray().Add(new System.Text.Json.Nodes.JsonObject { ["id"] = "acct-odd", ["agent"] = "claude-code", ["folder"] = dir.Sub("odd"), ["added"] = clock.Now, ["on"] = true });
        store.Write("accounts", file);

        Assert.Equal([a, b], accounts.List().Select(x => x.Id).Where(id => id == a || id == b));
        accounts.Rename(a, "Work");
        Assert.Equal(["Work", null], accounts.List().Where(x => x.Id == a || x.Id == b).Select(x => x.Label));
    }

    [Fact]
    public void A_stored_account_of_a_kind_no_adapter_serves_is_read_as_absent_and_a_write_drops_it()
    {
        var a = accounts.Add(AgentId.ClaudeCode, dir.Sub("a"));
        var file = store.Read<System.Text.Json.Nodes.JsonObject>("accounts")!;
        file["accounts"]!.AsArray().Add(new System.Text.Json.Nodes.JsonObject { ["id"] = "acct-gone", ["agent"] = "openai-compatible", ["number"] = 1, ["folder"] = dir.Sub("gone"), ["added"] = clock.Now, ["on"] = true });
        store.Write("accounts", file);

        Assert.Equal([a], accounts.List().Select(x => x.Id));
        Assert.Null(accounts.Find("acct-gone"));
        accounts.Rename(a, "Work");
        Assert.DoesNotContain("openai-compatible", File.ReadAllText(Path.Combine(dir.Path, "accounts.json")));
    }

    [Fact]
    public async Task Two_adds_at_once_on_one_folder_make_one_account_and_the_other_is_refused()
    {
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => { try { accounts.Add(AgentId.ClaudeCode, dir.Sub("one")); return true; } catch (ArgumentException) { return false; } })));
        Assert.Equal((1, 1), (results.Count(r => r), accounts.List().Count));
    }

    [Fact]
    public void A_new_account_is_signed_out_until_signed_in_and_off_beats_every_other_state()
    {
        var id = accounts.Add(AgentId.CodexAcp, dir.Sub("a"));
        Assert.Equal((AccountState.SignedOut, clock.Now), (StateOf(id), View(id).Added));
        accounts.Record(id, new SignedIn(clock.Now));
        Assert.Equal(AccountState.Ready, StateOf(id));
        accounts.Switch(id, false);
        Assert.Equal(AccountState.Off, StateOf(id));
        accounts.Record(id, new Ended(clock.Now, EndKind.Cancelled, null));
        accounts.Record(id, new Said(clock.Now, "hello"));
        Assert.Equal(AccountState.Off, StateOf(id));
        accounts.Switch(id, true);
        Assert.Equal(AccountState.Ready, StateOf(id));
        accounts.Record(id, new SignedOut(clock.Now, "authentication required"));
        Assert.Equal(AccountState.SignedOut, StateOf(id));
    }

    [Fact]
    public void A_limit_holds_until_its_reset_or_sixty_minutes_when_none_is_said_and_the_clock_alone_lifts_it()
    {
        var withReset = Ready("a");
        var without = Ready("b");
        accounts.Record(withReset, new Limited(clock.Now, null, In(Min(90)), "raw words"));
        accounts.Record(without, new Limited(clock.Now, null, null, "raw"));
        Assert.Equal(["raw words", "raw"], accounts.List().Select(a => a.Note));
        clock.Now = In(Min(59));
        Assert.Equal([AccountState.Limited, AccountState.Limited], accounts.List().Select(a => a.State));
        clock.Now = In(Min(2));
        Assert.Equal([AccountState.Limited, AccountState.Ready], accounts.List().Select(a => a.State));
        clock.Now = In(Min(30));
        Assert.Equal(AccountState.Ready, StateOf(withReset));
    }

    [Fact]
    public void A_full_window_with_no_reset_is_unclear_and_a_nearly_full_one_is_near_the_limit()
    {
        var unclear = Ready("a");
        var near = Ready("b");
        Use(unclear, (WindowUse.FiveHours, 1.0, null));
        Use(near, (WindowUse.FiveHours, 0.92, Min(30)));
        Assert.Equal([AccountState.Unclear, AccountState.NearLimit], accounts.List().Select(a => a.State));
        Assert.Equal(near, accounts.Choose(AgentId.ClaudeCode, null));

        var extra = Ready("extra");   // extra billing holds an account back until root allows it
        accounts.Record(extra, new Used(clock.Now, [new(null, 0.2, null, Extra: true), new(WindowUse.FiveHours, 0.1, In(Min(60)))], UsageSource.Cli));
        Assert.Equal(AccountState.ExtraBilling, StateOf(extra));
        accounts.AllowExtra(extra, true);
        Assert.Equal(extra, accounts.Choose(AgentId.ClaudeCode, null));
    }

    [Fact]
    public void Balances_belong_to_the_reading_that_carried_them()
    {
        var id = Ready("a");
        accounts.Record(id, new Used(clock.Now, [new WindowUse(WindowUse.FiveHours, 0.5, In(Min(60)))], UsageSource.Cli, Extra: new CreditBalance(5, false)));
        Assert.NotNull(View(id).Balances);
        clock.Now += Min(10);
        Use(id, (WindowUse.FiveHours, 0.1, Min(60)));
        Assert.Equal((null, clock.Now), (View(id).Balances, View(id).ReadAt));
    }

    [Fact]
    public void The_closed_line_breaks_a_tie_by_the_full_window_name_extra_before_limit()
    {
        var now = clock.Now;
        var limit = new WindowFact(new WindowUse(null, 0.5, now + Min(60)), now, null);
        var extra = new WindowFact(new WindowUse(null, 0.5, null, Extra: true), now, UsageSource.Cli);
        var five = new WindowFact(new WindowUse(WindowUse.FiveHours, 0.1, now + Min(60)), now, UsageSource.Cli);
        Assert.Equal([five, extra], AccountJudge.Glanced([limit, extra, five], now));
        Assert.Equal([five, extra], AccountJudge.Glanced([five, limit, extra], now));
    }

    [Fact]
    public void A_readout_replaces_a_window_and_leaves_the_others()
    {
        var id = Ready("a");
        Use(id, (WindowUse.FiveHours, 0.5, Min(60)), (WindowUse.Week, 0.2, Min(3000)));
        Use(id, (WindowUse.FiveHours, 0.1, Min(60)));
        var windows = View(id).Windows.ToDictionary(w => w.Window.Length!.Value);
        Assert.Equal((0.1, 0.2), (windows[WindowUse.FiveHours].Window.UsedShare, windows[WindowUse.Week].Window.UsedShare));
        Assert.All(windows.Values, w => Assert.Equal(UsageSource.Cli, w.Source));
    }

    [Fact]
    public void Choice_takes_the_most_headroom_among_the_agent_s_accounts_that_are_on_signed_in_and_unblocked()
    {
        var busy = Ready("busy");
        var idle = Ready("idle");
        var off = Ready("off");
        accounts.Add(AgentId.ClaudeCode, dir.Sub("out"));
        var limited = Ready("limited");
        Ready("codex", AgentId.CodexAcp);
        Use(busy, (WindowUse.FiveHours, 0.6, Min(60)));
        Use(idle, (WindowUse.FiveHours, 0.1, Min(60)));
        accounts.Switch(off, false);
        accounts.Record(limited, new Limited(clock.Now, null, In(Min(60)), "raw"));
        Assert.Equal(idle, accounts.Choose(AgentId.ClaudeCode, null));
        accounts.Switch(idle, false);
        Assert.Equal(busy, accounts.Choose(AgentId.ClaudeCode, null));

        accounts.Record(busy, new Limited(clock.Now, "Opus", In(Min(60)), "raw"));   // a family limit holds that family only
        Assert.Equal(AccountState.Ready, StateOf(busy));
        Assert.Null(accounts.Choose(AgentId.ClaudeCode, "Opus"));
        Assert.Equal(busy, accounts.Choose(AgentId.ClaudeCode, "Sonnet"));
    }

    [Fact]
    public void A_tie_within_five_points_goes_to_the_weekly_window_that_lapses_first()
    {
        var later = Ready("later");
        var sooner = Ready("sooner");
        var worse = Ready("worse");
        Use(later, (WindowUse.FiveHours, 0.30, Min(60)), (WindowUse.Week, 0.30, Min(7200)));
        Use(sooner, (WindowUse.FiveHours, 0.34, Min(60)), (WindowUse.Week, 0.34, Min(1440)));
        Use(worse, (WindowUse.FiveHours, 0.40, Min(60)), (WindowUse.Week, 0.40, Min(5)));
        Assert.Equal(sooner, accounts.Choose(AgentId.ClaudeCode, null));
    }

    [Fact]
    public void A_failed_start_stores_a_wait_that_doubles_to_sixteen_minutes_and_a_switch_or_a_done_or_cancelled_run_clears_it()
    {
        var id = Ready("a");
        accounts.Record(id, new Ended(clock.Now, EndKind.Transient, "overloaded"));
        Assert.Equal((AccountState.Limited, In(Min(1))), (StateOf(id), View(id).RetryAt));
        accounts.Record(id, new Ended(clock.Now, EndKind.Fatal, "odd"));
        Assert.Equal(In(Min(2)), View(id).RetryAt);
        accounts.Switch(id, true);
        Assert.Null(View(id).RetryAt);
        for (var i = 0; i < 8; i++) accounts.Record(id, new Ended(clock.Now, EndKind.Transient, "x"));
        Assert.Equal(In(Min(16)), View(id).RetryAt);
        accounts.Record(id, new Ended(clock.Now, EndKind.Done, null));
        Assert.Null(View(id).RetryAt);
        accounts.Record(id, new Ended(clock.Now, EndKind.Transient, "x"));
        accounts.Record(id, new Ended(clock.Now, EndKind.Cancelled, null));   // a session's normal end: its run opened and nothing failed it
        accounts.Record(id, new Ended(clock.Now, EndKind.Transient, "x"));
        Assert.Equal(In(Min(1)), View(id).RetryAt);   // the count began again
    }

    [Fact]
    public void An_unknown_agent_or_account_is_refused_naming_what_exists()
    {
        var error = Assert.Throws<ArgumentException>(() => accounts.Add(new AgentId("nope"), dir.Sub("a")));
        Assert.Contains("claude-code", error.Message);
        Assert.Throws<ArgumentException>(() => accounts.Choose(new AgentId("nope"), null));
        Assert.Throws<KeyNotFoundException>(() => accounts.Switch(new AccountId("acct-none"), true));
    }

    // A sealed key another process holds open (or one that cannot be read at all) is passed over with a fault recorded: the other keys are still held.
    [Fact]
    public void A_sealed_key_that_cannot_be_read_is_passed_over_and_the_others_are_still_held()
    {
        var gemini = new AgentId("gemini-cli");
        var (a, b) = (accounts.Add(gemini, dir.Sub("a")), accounts.Add(gemini, dir.Sub("b")));
        accounts.GiveKey(a, "key-a", "gemini-4-neon");
        accounts.GiveKey(b, "key-b", "gemini-4-neon");
        var held = Directory.GetFiles(Path.Combine(dir.Path, "sealed"), b.Value + ".*").Select(f => new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.None)).ToList();
        try
        {
            var again = new Accounts(new FileStore(dir.Path), clock, protection: TestAgents.Protection);
            Assert.Equal(("key-a", (string?)null), (again.Key(a), again.Key(b)));
        }
        finally { held.ForEach(f => f.Dispose()); }
    }
}
