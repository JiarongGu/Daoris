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
        Assert.Equal(new RoleSetting("settings/workspaces/w.json", "defaults.instructions", "second"), row.Effective);
        Assert.Contains(row.Previous, p => p.Value == "first");
        Assert.Equal("false", inherited.Rows.Single(r => r.Key == "roles.reader.env.A.B").Effective.Value);
        Assert.Equal("", inherited.Hash);
        const string edit = """{"version":1,"roles":{"reader":{"instructions":"第三"}}}""";
        Assert.Equal(ConfigurationService.Written, (await Press(rig, "repositories/r", edit)).Kind);
        var updated = SettingsView.Read((await Press(rig, "repositories/r")).Body);
        var changed = updated.Rows.Single(r => r.Key == row.Key);
        Assert.True(changed.Modified);
        Assert.Equal("第三", changed.Effective.Value);
        Assert.Contains(row.Effective, changed.Previous);
        Assert.Equal(edit, updated.Text);
    }

    [Fact]
    public async Task A_conflict_reads_back_the_new_disk_value_without_changing_the_value_in_force_on_refusal()
    {
        const string original = """{"version":1,"general":{"theme":"dark"}}""";
        await using var rig = await Rig.Open(original);
        var first = SettingsView.Read((await Press(rig, "machine")).Body);
        var disk = original.Replace("dark", "missing");
        await rig.Files.WriteWholeAsync(Hal.FilePath.Parse("/agent-home/settings/machine.json"), System.Text.Encoding.UTF8.GetBytes(disk));
        var refused = await Press(rig, "machine", original.Replace("dark", "light"), first.Hash);
        Assert.Equal(ConfigurationService.Refused, refused.Kind);
        var current = SettingsView.Read((await Press(rig, "machine")).Body);
        Assert.Contains(current.Hash, refused.Text);
        Assert.NotEqual(first.Hash, current.Hash);
        Assert.Equal(disk, current.Text);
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
