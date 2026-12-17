using Daoris.Configuration;
using Daoris.Runtime;
using Daoris.Runtime.Tests;
using Xunit;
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
    public void A_cast_edit_writes_automatic_over_an_inherited_pin_and_preserves_adjacent_settings()
    {
        var edit = new RoleCast("build.web", new("new", "exact"), [new("other", "backup", Account: "day")]);
        var payload = System.Text.Json.JsonSerializer.SerializeToElement(new
        {
            kind = "cast", text = System.Text.Json.JsonSerializer.Serialize(edit, Messages.Json),
            path = new[] { "roles", edit.Role, "cast" },
            source = """{"version":1,"roles":{"build.web":{"instructions":"keep"}}}""",
        });
        var text = SettingsEdit.Replacement(new("settings", 0, "write", payload, "save"));
        var file = SettingsFile.Read(Host.Wiring.Core, text, Scope.Machine);
        var block = file.Roles[edit.Role!];
        Assert.True(block.Automatic);
        Assert.Equal(edit.Cast, block.Cast);
        Assert.Equal(edit.Next, block.Next!.Value);
        Assert.Equal("keep", block.Instructions);
    }

    [Fact]
    public void Each_account_lists_only_the_models_it_reported_in_provider_order()
    {
        var (views, _) = SnapshotTests.Watch();
        views.Accounts([new("first", "HOME", [
            new("night", true, new(AccountPhase.SignedIn, "Night", ["large", "shared"])),
            new("day", true, new(AccountPhase.SignedIn, "Day", ["small", "shared", "small"]), Home: "/day"),
            new("off", false, new(AccountPhase.Expired))])]);
        var provider = Assert.Single(views.Open(new("settings")).Rows.Single(r => r.Id == "accounts").Providers!);
        Assert.Equal(["night", "day", "off"], provider.Accounts.Select(a => a.Name));
        var day = provider.Accounts[1];
        Assert.Equal("Day", day.Identity);
        Assert.True(day.CanConnect);
        Assert.False(provider.Accounts[2].CanConnect);
        Assert.Equal(["small", "shared"], day.Models);
        Assert.False(provider.Accounts[2].Ready);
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
        var stopped = views.Paint()!.Upsert.Single(r => r.Id == "accounts").Providers![1].Accounts[0];
        Assert.Equal([weekly, hourly], stopped.Usage.Select(r => r.Quota));
        Send(new AccountUsed("s", 1, "day", hourly with { Overage = "allowed", Blocks = false }));
        Assert.Equal(AccountPhase.SignedIn, views.Paint()!.Upsert.Single(r => r.Id == "accounts").Providers![1].Accounts[0].Phase);
    }

    [Fact]
    public async Task Roles_show_the_pin_and_ordered_whole_casts_but_never_turn_an_automatic_choice_into_a_pin()
    {
        await using var rig = await Rig.Open("""
            {"version":1,"accounts":{"first":[{"name":"day","env":{}},{"name":"night","env":{}}]},
             "defaults":{"cast":{"provider":"first","model":"large","account":"night","effort":"high"}},
             "roles":{"builder":{"cast":{"account":false,"effort":false,"model":"small","next":[
               {"provider":"second","account":"day","model":"special"},{"provider":"first","model":"large"}]}}}}
            """);
        var reply = await rig.Window.CallAsync(new(ConfigurationService.ReadScope, "window")
        {
            Request = true, Deadline = rig.Clock.Now.AddMinutes(1), Attrs = Daoris.Kernel.Attrs.None.With("scope", "machine"),
        }, cancel: Patience.Token);
        var view = SettingsView.Read(reply.Reply!.Message.Body);
        Assert.Empty(view.Problems);
        Assert.Equal("night", view.Casts.Single(c => c.Role is null).Cast.Account);
        var builder = view.Casts.Single(c => c.Role == "builder");
        Assert.Equal(new Cast("first", "small"), builder.Cast);
        Assert.Equal([new Cast("second", "special", Account: "day"), new Cast("first", "large")], builder.Next);
        Assert.Equal("day", view.Settings.Single(r => r.Key == "roles.builder.cast.account").Effective.Value);
    }
}
