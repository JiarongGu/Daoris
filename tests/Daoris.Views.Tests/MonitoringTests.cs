using System.Text.Json;
using Daoris.Configuration;
using Daoris.Runtime;
using Daoris.Testing;
using Xunit;
using Daoris.Runtime.Protocol;
using static Daoris.Runtime.SessionFact;

namespace Daoris.Views.Tests;

public sealed class MonitoringTests
{
    [Fact]
    public void Home_counts_final_readings_once_keeps_their_times_and_separates_missing_turns_from_zero()
    {
        var clock = new FakeClock();
        var (views, fold) = SnapshotTests.Watch(clock);
        void Send(SessionFact fact) => fold(fact.ToMessage());
        var cast = new Cast("first", "requested", Account: "day");
        Send(new Requested("s", "builder", new(Repository: "garden"), "/work", "work", cast));
        Send(new RunOpened("s", 1, cast, null, Opening.Cold, Seeding.Native, [], null, 0));
        TurnEnded End(int turn) => new("s", 1, turn, new(turn, "first", "day", "observed", null), "yielded");
        Send(new Used("s", 1, 1, new(1, 2, 1)));
        clock.Now += TimeSpan.FromMinutes(1);
        var read = clock.Now;
        Send(new Used("s", 1, 1, new(1, 7, 0)));
        clock.Now += TimeSpan.FromMinutes(1);
        Send(End(1));
        Send(End(2));
        Send(new Used("s", 1, 3, new(3, 4, 3) { Cost = new("0.0320", "USD") }));
        var row = Assert.Single(views.Open(new("home")).Rows, r => r.Kind == "usage");
        JsonElement Day(Row r) => JsonSerializer.SerializeToElement(r, Messages.Json).GetProperty("usage");
        var day = Day(row);
        Assert.Equal("observed", day.GetProperty("model").GetString());
        Assert.Equal("garden", day.GetProperty("repository").GetString());
        Assert.Equal(7, day.GetProperty("input").GetInt64());
        Assert.Equal(0, day.GetProperty("output").GetInt64());
        var readings = day.GetProperty("readings");
        Assert.Equal(2, readings.GetArrayLength());
        Assert.Equal(read, readings[0].GetProperty("at").GetDateTimeOffset());
        Assert.False(readings[0].TryGetProperty("cost", out _));
        Assert.False(readings[1].TryGetProperty("input", out _));
        Send(End(3));
        var next = Day(views.Paint()!.Upsert.Single(r => r.Id == row.Id));
        Assert.Equal(11, next.GetProperty("input").GetInt64());
        Assert.Equal("0.0320", next.GetProperty("readings")[2].GetProperty("cost").GetProperty("amount").GetString());
        clock.Now += TimeSpan.FromDays(1);
        Send(End(4));
        Assert.False(Day(Assert.Single(views.Paint()!.Upsert, r => r.Kind == "usage")).TryGetProperty("input", out _));
    }

    [Fact]
    public void Daily_usage_follows_a_renamed_home_without_merging_a_new_login_under_the_same_name()
    {
        var (views, fold) = SnapshotTests.Watch();
        void Turn(string session, string name, string login, int input)
        {
            var cast = new Cast("first", Account: name);
            fold(new Requested(session, "builder", new(), "/work", "work", cast).ToMessage());
            fold(new RunOpened(session, 1, cast, null, Opening.Cold, Seeding.Native, [], null, 0) { AccountId = login }.ToMessage());
            fold(new Used(session, 1, 1, new(1, input, 1)).ToMessage());
            fold(new TurnEnded(session, 1, 1, new(1, "first", name, "observed", null), "yielded").ToMessage());
        }
        Turn("s", "day", "original", 3);
        Turn("t", "night", "original", 7);
        Turn("u", "night", "replacement", 5);
        var groups = views.Open(new("home")).Rows.Select(r => r.Usage).OfType<UsageDay>();
        Assert.Equal([5L, 10L], groups.Select(g => g.Input).Order());
        Assert.Equal("night", groups.Single(g => g.Readings.Count == 2).Account);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_shared_reset_names_each_account_once_and_keeps_its_windows_at_each_instant(bool secondAccount)
    {
        var clock = new FakeClock();
        var (views, _) = SnapshotTests.Watch(clock);
        var reset = clock.Now.AddHours(1);
        AccountReading Account(string name, params Report.Quota[] windows) => new(name, true, new(AccountPhase.SignedIn,
            Usage: windows), ReadAt: clock.Now, Home: "/agent-home/" + name);
        var week = new Report.Quota("allowed", reset, Utilization: 0, Window: "week");
        var hour = new Report.Quota("allowed", secondAccount ? reset.AddHours(1) : reset, Window: "hour");
        var day = Account("day", week, hour);
        views.Accounts([new("one", "HOME", secondAccount ? [day, Account("night", week with { Utilization = null }, hour)] : [day]),
            new("two", "HOME", [Account("day", week)])]);
        var providers = views.Open(new("home")).Rows.Single(r => r.Id == "accounts").Providers!;
        var first = providers[0];
        Assert.Equal(0, first.Accounts[0].Usage[0].Quota.Utilization);
        if (secondAccount) Assert.Null(first.Accounts[1].Usage[0].Quota.Utilization);
        Assert.Equal(secondAccount ? [reset, reset.AddHours(1)] : [reset], first.SharedResets.Select(r => r.At));
        foreach (var group in first.SharedResets)
        {
            Assert.Equal(first.Accounts.Select(a => a.Name), group.Accounts.Select(a => a.Name));
            foreach (var account in group.Accounts)
                Assert.Equal(day.Report.Usage!.Where(q => q.Resets == group.At).Select(q => q.Window), account.Windows);
        }
        Assert.Empty(providers[1].SharedResets);
    }

    [Fact]
    public void A_shared_reset_keeps_the_windows_of_same_named_logins_separate()
    {
        var clock = new FakeClock();
        var (views, fold) = SnapshotTests.Watch(clock);
        var reset = clock.Now.AddHours(1);
        var cast = new Cast("first", Account: "day");
        fold(new Requested("s", "builder", new(), "/work", "work", cast).ToMessage());
        fold(new RunOpened("s", 1, cast, null, Opening.Cold, Seeding.Native, [], null, 0) { AccountId = "old" }.ToMessage());
        fold(new AccountUsed("s", 1, "day", new("allowed", reset, Window: "week")).ToMessage());
        views.Accounts([new("first", "HOME", [new("day", true, new(AccountPhase.SignedIn,
            Usage: [new("allowed", reset, Window: "hour")]), ReadAt: clock.Now, Home: "/replacement")])]);
        var provider = views.Open(new("home")).Rows.Single(r => r.Id == "accounts").Providers!.Single();
        var affected = Assert.Single(provider.SharedResets).Accounts;
        Assert.All(affected, account => Assert.Equal("day", account.Name));
        Assert.Equal(["hour", "week"], affected.Select(a => Assert.Single(a.Windows)).Order());
    }

    [Fact]
    public void A_limited_turn_without_measurements_shows_a_separate_outcome_until_a_successful_yield()
    {
        var clock = new FakeClock();
        var (views, fold) = SnapshotTests.Watch(clock);
        views.Accounts([new("first", "HOME", [])]);
        var cast = new Cast("first");
        void Send(SessionFact fact) => fold(fact.ToMessage());
        Send(new Requested("s", "builder", new(), "/work", "work", cast));
        Send(new RunOpened("s", 1, cast, null, Opening.Cold, Seeding.Native, [], null, 0));
        var reset = clock.Now.AddHours(1);
        Send(new Limited("s", 1, null, reset));
        Send(new TurnEnded("s", 1, 1, null, "limited") { LimitedAt = clock.Now });
        ProviderView Provider() => views.Open(new("home")).Rows.Single(r => r.Id == "accounts").Providers!.Single();
        var account = Assert.Single(Provider().Reported);
        Assert.Empty(account.Usage);
        Assert.Equal(new TurnLimit(clock.Now, reset), account.Limit);
        var finished = new TurnEnded("s", 1, 2, new(2, "first", null, null, null), "yielded");
        Send(finished with { InterruptedBy = InterruptSource.Person });
        Assert.Equal(account.Limit, Assert.Single(Provider().Reported).Limit);
        Send(finished with { Turn = 3, Ran = finished.Ran! with { Turn = 3 } });
        Assert.Empty(Provider().Reported);
    }

    [Fact]
    public void A_provider_can_report_limits_for_the_default_account_and_an_independent_account()
    {
        var clock = new FakeClock();
        var (views, fold) = SnapshotTests.Watch(clock);
        views.Accounts([new("first", "HOME", [], true)]);
        var cast = new Cast("first");
        void Send(SessionFact fact) => fold(fact.ToMessage());
        Send(new Requested("s", "builder", new(), "/work", "work", cast));
        Send(new RunOpened("s", 1, cast, null, Opening.Cold, Seeding.Native, [], null, 0));
        Send(new AccountUsed("s", 1, null, new("allowed", null, Utilization: .125)));
        Send(new AccountUsed("s", 1, "night", new("allowed", null)));
        var provider = views.Open(new("home")).Rows.Single(r => r.Id == "accounts").Providers!.Single();
        Assert.Empty(provider.Accounts);
        Assert.Collection(provider.Reported,
            a => { Assert.Null(a.Name); Assert.True(a.Usage.Single().Percent); Assert.Equal(.125, a.Usage[0].Quota.Utilization); },
            a => { Assert.Equal("night", a.Name); Assert.Null(a.Usage.Single().Quota.Utilization); });
    }

    [Fact]
    public void Terminal_keeps_a_bounded_tail_across_visits_without_reviving_an_earlier_program()
    {
        var clock = new FakeClock();
        var (views, fold) = SnapshotTests.Watch(clock);
        fold(new Requested("s", "builder", new(), "/work", "work", null).ToMessage());
        fold(new Opened("s", 1, "builder", new(), null, 3).ToMessage());
        views.Open(new("home"));
        var command = new CommandUpdate("s", "current", CommandPhase.Permission, Argv: ["tool"]);
        views.Command(command);
        clock.Now += TimeSpan.FromSeconds(1);
        views.Command(command with { Phase = CommandPhase.Running, Output = "🌱" + new string('a', 65535) });
        views.Command(command with { Operation = "previous", Phase = CommandPhase.Exited, Code = 0 });
        var row = views.Open(new("session/s")).Rows.Single(r => r.Kind == "terminal");
        Assert.Equal(clock.Now, row.At);
        Assert.True(row.Terminal!.Truncated);
        Assert.Equal(new string('a', 65535), row.Text);
        Assert.Equal(["cancel", "eof", "input"], row.Acts.Order());
        views.Command(command with { Phase = CommandPhase.Running, InputClosed = true });
        views.Command(command with { Phase = CommandPhase.Running, Output = "late" });
        Assert.Equal(["cancel"], Assert.Single(views.Paint()!.Upsert, r => r.Id == row.Id).Acts);
    }

    [Fact]
    public void Only_a_live_session_offers_a_terminal_even_when_its_provider_is_parked()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(new Requested("s", "builder", new(), "/work/copy", "work", null).ToMessage());
        fold(new Opened("s", 1, "builder", new(), null, 3).ToMessage());
        fold(new Became("s", SessionState.WaitingOnPerson).ToMessage());
        var terminal = Assert.Single(views.Open(new("session/s")).Rows, r => r.Kind == "terminal");
        Assert.Contains("run", terminal.Acts);
        fold(new Became("s", SessionState.Stopping).ToMessage());
        Assert.Empty(Assert.Single(views.Paint()!.Upsert, r => r.Id == terminal.Id).Acts);
        Assert.DoesNotContain(views.Open(new("home")).Rows, r => r.Kind == "terminal");
    }
}
