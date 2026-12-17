using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime.Tests;
using Xunit;

namespace Daoris.Views.Tests;

public sealed class SettingsTests
{
    static async Task<Message> Press(Rig rig, string scope, string? text = null, string replaces = "")
    {
        var answer = await rig.Window.CallAsync(new(text is null ? "config.read@1" : ConfigurationService.Write, "window")
        {
            Request = true, Deadline = rig.Clock.Now.AddMinutes(1), Body = text ?? "",
            Attrs = Attrs.None.With("scope", scope).With("workspace", "w").With("replaces", replaces),
        }, cancel: Patience.Token);
        return answer.Reply!.Message;
    }

    [Fact]
    public async Task Each_role_sees_the_winning_key_and_what_it_replaced_even_when_a_default_overrides_a_role()
    {
        await using var rig = await Rig.Open("""
            {"version":1,"roles":{"reader":{"instructions":"first","env":{"A.B":"old"}}}}
            """);
        Assert.Equal(ConfigurationService.Written, (await Press(rig, "workspaces/w", """
            {"version":1,"defaults":{"instructions":"second","env":{"A.B":false}}}
            """)).Kind);
        var inherited = SettingsView.Read((await Press(rig, "repositories/r")).Body);
        var row = inherited.Rows.Single(r => r.Key == "roles.reader.instructions");
        Assert.False(row.Modified);
        Assert.Equal(new SettingValue("settings/workspaces/w.json", "defaults.instructions", "second"), row.Effective);
        Assert.Contains(row.Contributions, p => p.Source.Value == "first" && p.Effect == Contribution.Overridden);
        var removed = inherited.Rows.Single(r => r.Key == "roles.reader.env.A.B");
        Assert.Equal("false", removed.Effective.Value);
        Assert.Equal("false", removed.Json);
        Assert.Equal("", inherited.Hash);
        const string edit = """{"version":1,"roles":{"reader":{"instructions":"第三"}}}""";
        Assert.Equal(ConfigurationService.Written, (await Press(rig, "repositories/r", edit)).Kind);
        var updated = SettingsView.Read((await Press(rig, "repositories/r")).Body);
        var changed = updated.Rows.Single(r => r.Key == row.Key);
        Assert.True(changed.Modified);
        Assert.Equal("第三", changed.Effective.Value);
        Assert.Contains(new SettingDeclaration(row.Effective, Contribution.Overridden), changed.Contributions);
        Assert.Equal(edit, updated.Text);
    }

    [Fact]
    public async Task A_matching_grant_can_win_over_a_modified_cell_without_becoming_the_value_edited_there()
    {
        await using var rig = await Rig.Open("""
            {"version":1,"doors":{"post":{"kind":"act.post@1","is":"tool"}},"roles":{"reader":{"doors":{"post":"ask"}}}}
            """);
        const string grant = """
            {"version":1,"roles":{"reader":{"doors":{"post":{"kind":"act.post@1","is":"tool"}}}}}
            """;
        Assert.Equal(ConfigurationService.Written, (await Press(rig, "machine.grants", grant)).Kind);
        var view = SettingsView.Read((await Press(rig, "machine")).Body);
        var cell = view.Rows.Single(r => r.Key == "roles.reader.doors.post");
        Assert.True(cell.Modified);
        Assert.Equal("\"ask\"", cell.Json);
        Assert.Equal("allow", cell.Effective.Value);
        Assert.EndsWith(".grants.json", cell.Effective.File);
        var workspace = SettingsView.Read((await Press(rig, "workspaces/w")).Body);
        Assert.Equal("\"allow\"", workspace.Rows.Single(r => r.Key == cell.Key).Json);
        var grants = SettingsView.Read((await Press(rig, "workspaces/w.grants")).Body);
        Assert.Equal("""{"kind":"act.post@1","is":"tool"}""", grants.Rows.Single(r => r.Key == cell.Key).Json);
    }

    [Fact]
    public async Task Outside_constraints_stay_read_only_and_an_override_shows_the_builtin_it_will_reset_to()
    {
        await using var rig = await Rig.Open("""{"version":1,"defaults":{"askSeconds":45}}""");
        var outside = Hal.FilePath.Parse("/work/policy.json");
        await rig.Files.CreateFolderAsync(outside.Parent!.Value);
        await rig.Files.WriteWholeAsync(outside, """{"rules":{"act.publish@1":false}}"""u8.ToArray());
        const string text = """{"version":1,"outsideRules":["/work/policy.json"]}""";
        Assert.Equal(ConfigurationService.Written, (await Press(rig, "workspaces/w", text)).Kind);
        await rig.Files.WriteWholeAsync(Hal.FilePath.Parse("/work/room.json"), """{"rules":{"act.send@1":"ask"}}"""u8.ToArray());
        const string room = """{"version":1,"outsideRules":["/work/room.json"]}""";
        Assert.Equal(ConfigurationService.Written, (await Press(rig, "rooms/m", room)).Kind);
        var view = SettingsView.Read((await Press(rig, "rooms/m")).Body);
        var constraints = view.Rows.Single(r => r.Key == "outsideRules");
        Assert.Contains(outside.Text, constraints.Effective.Value);
        Assert.Contains("/work/room.json", constraints.Effective.Value);
        Assert.Equal([Contribution.Constrains, Contribution.Constrains], constraints.Contributions.Select(d => d.Effect));
        Assert.Equal("""["/work/room.json"]""", constraints.Json);
        var rule = Assert.Single(view.Rows, row => row.Effective.File == outside.Text && row.Effective.Value == "false");
        Assert.Contains("act.publish", rule.Effective.Path);
        Assert.Null(rule.Path);
        var wait = view.Rows.Single(r => r.Key == "defaults.askSeconds");
        Assert.Equal(Profile.DefaultAskSeconds.ToString(), Assert.Single(wait.Contributions).Source.Value);
    }

    [Fact]
    public async Task A_conflict_reads_back_the_new_disk_value_without_changing_the_value_in_force_on_refusal()
    {
        const string original = """{"version":1,"general":{"theme":"dark"}}""";
        await using var rig = await Rig.Open(original);
        var first = SettingsView.Read((await Press(rig, "machine")).Body);
        Assert.Contains(first.General.Theme, first.Rows.Single(r => r.Key == "general.theme").Choices!);
        var disk = original.Replace("dark", "missing");
        var rejection = new TaskCompletionSource<Message>(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Store.Wrote = row =>
        {
            if (row.Message.Kind == ConfigurationService.Rejected) rejection.TrySetResult(row.Message);
        };
        await rig.Files.WriteWholeAsync(Hal.FilePath.Parse("/agent-home/settings/machine.json"), System.Text.Encoding.UTF8.GetBytes(disk));
        var rejected = await rejection.Task.WaitAsync(Patience.Token);
        var refused = await Press(rig, "machine", original.Replace("dark", "light"), first.Hash);
        Assert.Equal(ConfigurationService.Refused, refused.Kind);
        var current = SettingsView.Read((await Press(rig, "machine")).Body);
        Assert.Contains(current.Hash, refused.Text);
        Assert.NotEqual(first.Hash, current.Hash);
        Assert.Equal(disk, current.Text);
        Assert.Equal(rejected.Text, current.Problems["settings/machine.json"]);
        Assert.Equal(first.Hash, current.ActiveHash);
        Assert.Equal(first.General, current.General);
        Assert.Equal("dark", current.Rows.Single(r => r.Key == "general.theme").Effective.Value);
    }

    [Fact]
    public void Settings_is_restorable_and_a_refusal_refreshes_it_without_losing_the_active_place()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(new(ConfigurationService.Loaded, "settings") { Body = """{"repositories":[]}""" });
        var before = views.Open(new("home")).Rows.Single(r => r.Id == "settings");
        fold(views.Navigation(new("settings", before.Version, "select", null, "visit"))!);
        Assert.Equal("settings", views.Open(new("workspace")).Place);
        fold(new(ConfigurationService.Rejected, "settings/machine.json") { Text = "bad value" });
        var update = views.Paint()!.Upsert.Single(r => r.Id == before.Id);
        Assert.True(update.Version > before.Version);
        Assert.Contains("bad value", update.Text);
        Assert.Equal("settings", views.Open(new("workspace")).Place);
    }
}
