using Daoris.Configuration;
using Daoris.Runtime;
using Daoris.Testing;
using Xunit;
using Daoris.Runtime.Protocol;
using static Daoris.Runtime.SessionFact;

namespace Daoris.Views.Tests;

public sealed class AccountsTests
{
    [Fact]
    public void A_drivers_rejected_window_can_still_allow_work_without_Claude_overage_words()
    {
        var (views, _) = SnapshotTests.Watch();
        var account = new AccountReading("day", true, new(AccountPhase.SignedIn, "Day",
            Usage: [new("rejected", Overage: "extra", Blocks: false)]), ReadAt: DateTimeOffset.UtcNow, Home: "/day");
        views.Accounts([new("first", "HOME", [account])]);
        var day = views.Open(new("home")).Rows.Single(r => r.Id == "accounts").Providers![0].Accounts[0];
        Assert.True(day.Ready);
        Assert.Equal("extra", Assert.Single(day.Usage).Quota.Overage);
    }

    [Fact]
    public void Each_account_lists_only_the_models_it_reported_in_provider_order()
    {
        var (views, _) = SnapshotTests.Watch();
        views.Accounts([new("first", "HOME", [
            new("night", true, new(AccountPhase.SignedIn, "Night") { Catalog = [
                new("large", 50000) { Efforts = ["low", "high"], DefaultEffort = "low", Inputs = ["text", "image"] }, new("shared", null)] }),
            new("day", true, new(AccountPhase.SignedIn, "Day", ["small", "shared", "small"]), Home: "/day") { CanConnect = true },
            new("off", false, new(AccountPhase.Expired))]) { Catalog = [new("standard", 9000)] }]);
        var provider = Assert.Single(views.Open(new("settings")).Rows.Single(r => r.Id == "accounts").Providers!);
        Assert.Equal(["night", "day", "off"], provider.Accounts.Select(a => a.Name));
        var day = provider.Accounts[1];
        Assert.Equal("Day", day.Identity);
        Assert.True(day.CanConnect);
        Assert.False(provider.Accounts[2].CanConnect);
        Assert.Equal(["small", "shared"], day.Models);
        Assert.Null(day.Catalog);
        Assert.Equal(9000, Assert.Single(provider.Catalog!).Window);
        var night = provider.Accounts[0];
        Assert.Equal(["large", "shared"], night.Models);
        var large = night.Catalog![0];
        Assert.Equal(50000, large.Window);
        Assert.Equal(["low", "high"], large.Efforts);
        Assert.Equal("low", large.DefaultEffort);
        Assert.Equal(["text", "image"], large.Inputs);
        Assert.Null(night.Catalog[1].Efforts);
        Assert.False(provider.Accounts[2].Ready);
    }

    [Fact]
    public void An_account_says_whose_sign_in_it_uses_and_how_far_a_sign_in_is()
    {
        var (views, _) = SnapshotTests.Watch();
        var until = DateTimeOffset.UnixEpoch;
        views.Accounts([new("first", "HOME", [
            new("mine", true, new(AccountPhase.SignedIn, "Night"), Home: "/me") { Local = true, Was = "Day" },
            new("other", true, new(AccountPhase.SignedOut), Operation: "a", Prompt: new("https://example.org") { Pastes = true, Until = until }, Home: "/homes/1")
                { Step = SignInStep.Waiting }]) { Homes = "/homes" }]);
        var provider = Assert.Single(views.Open(new("settings")).Rows.Single(r => r.Id == "accounts").Providers!);
        Assert.Equal("/homes", provider.Homes);
        var (mine, other) = (provider.Accounts[0], provider.Accounts[1]);
        Assert.Equal((true, "/me", "Day", (SignInStep?)null), (mine.Local, mine.Home, mine.Was, mine.Step));
        Assert.Equal((false, SignInStep.Waiting, true, until), (other.Local, other.Step, other.Prompt!.Pastes, other.Prompt.Until));
    }

    [Fact]
    public void An_account_with_no_sign_in_is_ready_until_a_turn_on_it_is_limited()
    {
        var (views, fold) = SnapshotTests.Watch();
        views.Accounts([new("plain", null, [new("key", true, new(AccountPhase.NoSignIn))]),
            new("absent", null, []) { Problem = "accounts.noDriver" }]);
        ProviderView[] Providers() => [.. views.Open(new("home")).Rows.Single(r => r.Id == "accounts").Providers!];
        Assert.True(Providers()[0].Accounts[0].Ready);
        Assert.Equal([null, "accounts.noDriver"], Providers().Select(p => p.Problem?.Key));

        var cast = new Cast("plain", Account: "key");
        void Send(SessionFact fact) => fold(fact.ToMessage());
        Send(new Requested("s", "builder", new(), "/work", "work", cast));
        Send(new RunOpened("s", 1, cast, null, Opening.Cold, Seeding.Native, [], null, 0));
        Send(new Limited("s", 1, "key", DateTimeOffset.UtcNow.AddHours(1)));
        Send(new TurnEnded("s", 1, 1, null, "limited") { LimitedAt = DateTimeOffset.UtcNow });
        var key = Providers()[0].Accounts[0];
        Assert.Equal(AccountPhase.Limited, key.Phase);
        Assert.False(key.Ready);
        Assert.Empty(Providers()[0].Reported);
    }

    [Fact]
    public void A_new_identity_in_the_same_slot_does_not_get_the_previous_logins_limits()
    {
        var (views, _) = SnapshotTests.Watch();
        var at = DateTimeOffset.UtcNow;
        var first = new AccountReading("day", true, new(AccountPhase.SignedIn, "Day", Usage: [new("rejected", Blocks: true)]), ReadAt: at, Home: "/day");
        views.Accounts([new("first", "HOME", [first])]);
        var row = views.Open(new("home")).Rows.Single(r => r.Id == "accounts");
        Assert.Equal(AccountPhase.Limited, row.Providers![0].Accounts[0].Phase);
        var second = first with { Report = new(AccountPhase.SignedIn, "Evening"), ReadAt = at.AddMinutes(1) };
        views.Accounts([new("first", "HOME", [second])]);
        var changed = views.Paint()!.Upsert.Single(r => r.Id == row.Id).Providers![0].Accounts[0];
        Assert.Empty(changed.Usage);
        Assert.True(changed.Ready);
    }

    [Fact]
    public void Usage_follows_the_run_even_on_home_and_keeps_each_reported_window()
    {
        var (views, fold) = SnapshotTests.Watch();
        var day = new AccountReading("day", true, new(AccountPhase.SignedIn, "Day", ["small"]), Home: "/day");
        views.Accounts([new("first", "HOME", [day]), new("second", "HOME", [day])]);
        var before = views.Open(new("home")).Rows.Single(r => r.Id == "accounts");
        var cast = new Cast("second", "small", Account: "day");
        var reset = DateTimeOffset.UtcNow.AddHours(1);
        Report.Quota weekly = new("allowed_warning", reset, "allowed", .875, "week");
        Report.Quota hourly = new("rejected", reset, "rejected", 1, "hour", Blocks: true);
        void Send(SessionFact fact) => fold(fact.ToMessage());
        Send(new Requested("s", "builder", new(), "/work", "build", cast));
        Send(new Opened("s", 1, "builder", new(), cast, 1) { Resolved = cast });
        Send(new RunOpened("s", 1, cast, null, Opening.Cold, Seeding.Native, [], null, 0) { AccountId = day.AccountId });
        Send(new AccountUsed("s", 1, "day", weekly));
        Send(new AccountUsed("s", 1, "day", hourly));
        var row = views.Paint()!.Upsert.Single(r => r.Id == "accounts");
        Assert.True(row.Version > before.Version);
        Assert.Empty(row.Providers![0].Accounts[0].Usage);
        var used = row.Providers[1].Accounts[0];
        Assert.Equal(AccountPhase.Limited, used.Phase);
        Assert.Equal([weekly, hourly], used.Usage.Select(r => r.Quota));
        Send(new Limited("s", 1, "day", reset));
        Send(new TurnEnded("s", 1, 1, null, "limited") { LimitedAt = reset.AddHours(-1) });
        var provider = views.Paint()!.Upsert.Single(r => r.Id == "accounts").Providers![1];
        var stopped = provider.Accounts[0];
        Assert.Equal([weekly, hourly], stopped.Usage.Select(r => r.Quota));
        Assert.Equal(reset, stopped.Limit?.Resets);
        var affected = Assert.Single(Assert.Single(provider.SharedResets).Accounts);
        Assert.True(affected.Turn);
        Assert.Equal(["week", "hour"], affected.Windows);
        Send(new AccountUsed("s", 1, "day", hourly with { Overage = "allowed", Blocks = false }));
        var refreshed = views.Paint()!.Upsert.Single(r => r.Id == "accounts").Providers![1].Accounts[0];
        Assert.Equal(AccountPhase.SignedIn, refreshed.Phase);
        Assert.Equal(stopped.Limit, refreshed.Limit);
    }

    [Fact]
    public void An_account_at_its_limit_is_shown_until_the_runtime_tries_it_whichever_session_met_it()
    {
        var clock = new FakeClock();
        var (views, fold) = SnapshotTests.Watch(clock);
        views.Accounts([new("plain", null, [new("key", true, new(AccountPhase.NoSignIn))])]);
        var cast = new Cast("plain", Account: "key");
        var scope = AccountScope.Of("plain", "key", null);
        var (table, seq) = (new SessionTable(StringComparer.Ordinal), 0L);
        // The window and the runtime read the same record.
        void Send(SessionFact fact) { fold(fact.ToMessage()); table = table.Fold(fact, ++seq, clock.Now); }
        AccountView Key() => views.Open(new("home")).Rows.Single(r => r.Id == "accounts").Providers![0].Accounts[0];
        void Stopped(string session, DateTimeOffset? reset = null)
        {
            Send(new Requested(session, "builder", new(), "/" + session, "work", cast));
            Send(new Opened(session, 1, "builder", new(), cast, 1) { Resolved = cast });
            Send(new RunOpened(session, 1, cast, null, Opening.Cold, Seeding.Native, [], null, 0));
            Send(new AccountUsed(session, 1, "key", new("rejected", Blocks: true)));
            Send(new Limited(session, 1, "key", reset));
            Send(new TurnEnded(session, 1, 1, null, "limited") { LimitedAt = clock.Now });
        }
        void Agree()
        {
            var next = table.Accounts[scope].Limit!.Next;
            Assert.Equal((AccountPhase.Limited, new AccountHold(next, false)), (Key().Phase, Key().Hold));
            clock.Now = next.AddSeconds(-1);
            Assert.Equal(AccountPhase.Limited, Key().Phase);
            clock.Now = next;
            Assert.Equal((true, null), (Key().Ready, Key().Hold));
        }
        Stopped("s");
        Agree();
        // Stopped again at once, by another session. The runtime no longer takes the early reset at its word.
        Stopped("t", clock.Now.AddMinutes(1));
        Agree();
    }
}
