using System.Text.Json;
using Daoris.Configuration;
using Daoris.Runtime;
using Daoris.Testing;
using Xunit;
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
    public void A_shared_reset_names_each_account_once_without_combining_allowances_or_providers()
    {
        var clock = new FakeClock();
        var (views, _) = SnapshotTests.Watch(clock);
        var reset = clock.Now.AddHours(1);
        AccountReading Account(string name, double? used) => new(name, true, new(AccountPhase.SignedIn,
            Usage: [new("allowed", reset, Utilization: used, Window: "week")]), ReadAt: clock.Now, Home: "/agent-home/" + name);
        var day = Account("day", 0);
        views.Accounts([new("one", "HOME", [day, Account("night", null)]), new("two", "HOME", [day])]);
        var providers = views.Open(new("home")).Rows.Single(r => r.Id == "accounts").Providers!;
        var first = providers[0];
        Assert.Equal(0, first.Accounts[0].Usage.Single().Quota.Utilization);
        Assert.Null(first.Accounts[1].Usage.Single().Quota.Utilization);
        var shared = Assert.Single(JsonSerializer.SerializeToElement(first, Messages.Json).GetProperty("sharedResets").EnumerateArray());
        Assert.Equal(reset, shared.GetProperty("at").GetDateTimeOffset());
        Assert.Equal(["day", "night"], shared.GetProperty("accounts").EnumerateArray().Select(a => a.GetString()));
        Assert.Empty(JsonSerializer.SerializeToElement(providers[1], Messages.Json).GetProperty("sharedResets").EnumerateArray());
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
        Assert.Contains("cancel", row.Acts);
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
