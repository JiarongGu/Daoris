using System.Text.Json;
using Daoris.Configuration;
using Daoris.Hal;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Host.Tests;

/// <summary>Settings read and written from the window, and what is in force after.</summary>
public sealed class SettingsPressTests : HostFixture
{
    [Fact]
    public async Task The_file_editor_keeps_outside_rules_while_the_person_changes_a_plugin_switch()
    {
        const string scope = "workspaces/garden";
        var path = home.Path / Scope.Workspace("garden").File(false);
        await files.CreateFolderAsync(path.Parent!.Value);
        await files.WriteWholeAsync(FilePath.Parse("/work/limits.json"), """{"rules":{"act.plugin.fruit.pick@1":false}}"""u8.ToArray());
        await files.WriteWholeAsync(path, """
            {"version":1,"outsideRules":["/work/limits.json"],"plugins":{"fruit":false}}
            """u8.ToArray());
        var window = await Interactive();
        async Task<Views.SettingsView> Read() =>
            (await Press(window, "settings", "read", new { scope, permissionRole = "preview" })).Settings!;
        var view = await Read();
        Assert.DoesNotContain("outsideRules", view.Text);
        Assert.Contains("/work/limits.json", Assert.Single(view.Excluded).Value);
        Assert.Contains(view.Permissions!.Doors, d => d.Constraint && d.Source.Path == "rules.act.plugin.fruit.pick@1");
        Assert.Equal(["plugins", "fruit"], view.Settings.Single(r => r.Key == "plugins.fruit").Path);
        Task<Views.PressReply> Save(string text) => Press(window, "settings", "write",
            new { scope, revision = view.Revision, replaces = view.Hash, text });
        var draft = System.Text.Json.Nodes.JsonNode.Parse(view.Text)!;
        draft["outsideRules"] = new System.Text.Json.Nodes.JsonArray();
        Assert.NotNull((await Save(draft.ToJsonString())).Refusal);
        draft.AsObject().Remove("outsideRules");
        draft["plugins"]!["fruit"] = System.Text.Json.Nodes.JsonNode.Parse("""{"rules":{"act.cut@1":false}}""");
        Assert.NotNull((await Save(draft.ToJsonString())).Refusal);
        draft["plugins"]!["fruit"] = true;
        Assert.True((await Save(draft.ToJsonString())).InForce);
        var after = await Read();
        Assert.Equal("true", after.Settings.Single(r => r.Key == "plugins.fruit").Effective.Value);
        Assert.Contains(after.Permissions!.Doors, d => d.Constraint && d.Source.File == "/work/limits.json"
            && d.Source.Path == "rules.act.plugin.fruit.pick@1");
    }

    [Fact]
    public async Task A_repository_registered_from_Settings_is_in_force_at_once_and_opens_a_task_from_the_repository_alone()
    {
        await files.CreateFolderAsync(FilePath.Parse("/work/garden"));
        await files.WriteWholeAsync(FilePath.Parse("/work/garden/daoris.json"), "{}"u8.ToArray());
        var window = await Interactive();
        const string scope = "repositories/garden";
        var read = (await Press(window, "settings", "read", new { scope })).Settings!;
        Task<Views.PressReply> Save(string text) => Press(window, "settings", "write",
            new { scope, revision = read.Revision, replaces = read.Hash, source = read.Text, path = new[] { "repositoryFolder" }, text });
        Assert.NotNull((await Press(window, "home", "open", new { repository = "garden", title = "Early", brief = "x", role = "builder" })).Refusal);
        Assert.NotNull((await Save("\"/work/missing\"")).Refusal);
        Assert.NotNull((await Save("\"/work\"")).Refusal);
        var saved = await Save(JsonSerializer.Serialize(home.Platform.Paths.ToSystem(FilePath.Parse("/work/garden"))));
        Assert.True(saved.InForce, saved.Refusal?.Text);
        var opened = await Press(window, "home", "open", new { repository = "garden", title = "Plant", brief = "x", role = "builder" });
        Assert.Null(opened.Refusal);
        Assert.NotNull(opened.TaskId);
        var refused = await Press(window, "home", "open", new { repository = "nowhere", title = "Plant", brief = "x", role = "builder" });
        Assert.Contains("register", refused.Refusal?.Text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_registration_written_by_hand_as_the_system_spells_folders_is_told_and_held_under_one_name()
    {
        string Native(string path) => home.Platform.Paths.ToSystem(FilePath.Parse(path));
        await files.CreateFolderAsync(FilePath.Parse("C:/work/ledger"));
        await files.WriteWholeAsync(FilePath.Parse("C:/work/ledger/daoris.json"), "{}"u8.ToArray());
        await files.WriteWholeAsync(FilePath.Parse("C:/work/limits.json"), "{}"u8.ToArray());
        await files.WriteWholeAsync(home.Path / Scope.Repository("ledger").File(false), JsonSerializer.SerializeToUtf8Bytes(
            new { version = 1, repositoryFolder = Native("C:/work/ledger"), outsideRules = new[] { Native("C:/work/limits.json") } }));
        var window = await Interactive();
        var read = (await Press(window, "settings", "read", new { scope = "repositories/alias" })).Settings!;
        Assert.Empty(read.Problems);
        var again = await Press(window, "settings", "write", new { scope = "repositories/alias", revision = read.Revision, replaces = "",
            text = """{"version":1,"repositoryFolder":"C:/work/ledger"}""" });
        Assert.Contains("C:/work/ledger is already registered as ledger", again.Refusal?.Text);
    }

    [Fact]
    public async Task A_permission_draft_keeps_the_revision_of_the_explanation_across_files()
    {
        var window = await Interactive();
        var file = (await Press(window, "settings", "read", new
        {
            scope = "rooms/r", permissionRole = "preview", requestKind = "act.send@1",
        })).Settings!;
        Assert.Equal(Cell.Ask, file.Permissions!.Request!.Verdict);
        Assert.NotNull((await Press(window, "settings", "write", new
        {
            scope = file.Selected.Id, replaces = file.Hash, text = """{"version":1,"defaults":{"doors":{"send":"allow"}}}""",
        })).Refusal);
        var changed = await Press(window, "settings", "write", new
        {
            scope = file.Selected.Id, replaces = file.Hash, revision = file.Revision, source = """{"version":1}""",
            path = new[] { "doors", "post" }, kind = "declaration",
            text = """{"kind":"act.post@1","is":"tool","input":"{\u0022minimum\u0022:9007199254740993}"}""",
        });
        Assert.True(changed.InForce, changed.Refusal?.Text);
        var now = (await Press(window, "settings", "read", new { scope = file.Selected.Id })).Settings!;
        Assert.Contains("9007199254740993", now.Text);
        var stale = await Press(window, "settings", "write", new
        {
            scope = file.Permissions.Companion, replaces = "", revision = file.Revision, text = """{"version":1}""",
        });
        Assert.Equal("permissions.changed", stale.Refusal?.Words.Key);
        Assert.Contains(now.Revision, stale.Refusal?.Text);
    }

    [Fact]
    public async Task A_setting_press_edits_one_key_preserves_the_rest_and_keeps_its_original_hash_on_retry()
    {
        var window = await Interactive();
        var room = await Press(window, "settings", "read", new { scopeKind = "room", name = "study" });
        Assert.Equal("rooms/study", room.Settings?.Selected.Id);
        Assert.NotNull((await Press(window, "settings", "read", new { scopeKind = "workspace", name = "a/b" })).Refusal);
        const string scope = "machine";
        async Task<Views.SettingsView> Read() => (await Press(window, "settings", "read", new { scope })).Settings!;
        var start = await Read();
        var change = new { scope, replaces = start.Hash, revision = start.Revision, source = start.Text, path = new[] { "general", "theme" }, text = "\"dark\"" };
        var saved = await Press(window, "settings", "write", change, "save");
        Assert.True(saved.InForce);
        var now = await Read();
        Assert.Equal("dark", now.General.Theme);
        Assert.Equal(start.Settings.Single(r => r.Key == "roles.preview.askSeconds").Effective,
            now.Settings.Single(r => r.Key == "roles.preview.askSeconds").Effective);
        Assert.Equal(saved.Sequence, (await Press(window, "settings", "write", change, "save")).Sequence);
        Assert.Contains(now.Hash, (await Press(window, "settings", "write",
            new { scope, change.replaces, revision = now.Revision, change.source, change.path, change.text })).Refusal?.Text);
        var reset = new { scope, replaces = now.Hash, revision = now.Revision, source = now.Text, change.path, reset = true };
        Assert.True((await Press(window, "settings", "write", reset)).InForce);
        Assert.False((await Read()).Settings.Single(r => r.Key == "general.theme").Modified);
    }

    [Fact]
    public async Task Preview_carries_the_doors_answer_time_limit_steps_and_launch_guidance_on_the_wire()
    {
        var window = await Interactive();
        async Task<JsonElement> Preview(string role) =>
            JsonSerializer.SerializeToElement((await Press(window, "home", "preview", new { role })).Preview, Views.Messages.Json);
        var wire = await Preview("preview");
        Assert.Equal(["ask", "edit", "hand_back", "helper.start", "read_source", "reassign", "resume", "send", "status"], wire.GetProperty("doors").EnumerateArray().Select(d => d.GetString()));
        Assert.Equal(["reassign", "send"], wire.GetProperty("asking").EnumerateArray().Select(d => d.GetString()));
        Assert.Equal(45, wire.GetProperty("askSeconds").GetInt32());
        Assert.Equal(["status.account", "status.agent", "status.wait"],
            wire.GetProperty("steps").EnumerateArray().Select(step => step.GetProperty("key").GetString()));
        var limited = await Preview("limited");
        Assert.Equal("views.needFullHarness", limited.GetProperty("missing").GetProperty("key").GetString());
    }

    // What the opening offers has to be what a start there goes by. The page asks for a place's roles with the names it gives the start itself (note 186).
    [Fact]
    public async Task The_roles_read_at_a_place_are_the_ones_a_start_there_goes_by()
    {
        async Task Write(Scope scope, string text)
        {
            var path = home.Path / scope.File(false);
            await files.CreateFolderAsync(path.Parent!.Value);
            await files.WriteWholeAsync(path, System.Text.Encoding.UTF8.GetBytes(text));
        }
        await files.CreateFolderAsync(FilePath.Parse("/work/site"));
        await files.WriteWholeAsync(FilePath.Parse("/work/site/daoris.json"), "{}"u8.ToArray());
        await Write(Scope.Machine, """
            {"version":1,"roles":{"writer":{"description":"Writes.","cast":{"provider":"scripted","model":"wide"}}}}
            """);
        await Write(Scope.Workspace("garden"), """{"version":1,"roles":{"keeper":{"description":"Keeps the garden.","cast":{"provider":"scripted","model":"green"}}}}""");
        await Write(Scope.Repository("site"), """
            {"version":1,"repositoryFolder":"/work/site","workspace":"garden",
             "roles":{"writer":{"description":"Writes for the site.","cast":{"model":"narrow"}},"painter":{"cast":{"provider":"scripted","model":"red"}}}}
            """);
        await Write(Scope.Room("beds", "garden"), """{"version":1,"roles":{"digger":{"cast":{"provider":"scripted","model":"brown"}}}}""");
        var window = await Interactive();

        async Task Agree(object read, object start, params string[] expected)
        {
            var view = (await Press(window, "settings", "read", read)).Settings!;
            Assert.Equal(expected.Order(), view.Casts.Select(c => c.Role).OfType<string>().Order());
            foreach (var cast in view.Casts.Where(c => c.Role is not null))
            {
                var press = JsonSerializer.SerializeToNode(start)!.AsObject();
                press["role"] = cast.Role;
                var preview = (await Press(window, "home", "preview", press)).Preview!;
                Assert.Equal((cast.Cast.Provider, cast.Cast.Model), (preview.Cast.Provider, preview.Cast.Model));
            }
        }
        await Agree(new { scope = "machine" }, new { }, "writer");
        await Agree(new { scope = "workspaces/garden" }, new { workspace = "garden" }, "writer", "keeper");
        await Agree(new { scope = "rooms/garden/beds", workspace = "garden" }, new { workspace = "garden", room = "beds" }, "writer", "keeper", "digger");
        await Agree(new { scope = "repositories/site", workspace = "garden" }, new { repository = "site", workspace = "garden" }, "writer", "keeper", "painter");
        await Agree(new { scope = "repositories/site", workspace = "lake" }, new { repository = "site", workspace = "lake" }, "writer", "painter");
        // A conversation started in a project whose workspace the person took out goes by the project alone. Left out of a read, the registration's would fill in.
        await Agree(new { scope = "repositories/site", workspace = "" }, new { repository = "site" }, "writer", "painter");

        var site = (await Press(window, "settings", "read", new { scope = "repositories/site", workspace = "garden" })).Settings!;
        Assert.Equal("narrow", site.Casts.Single(c => c.Role == "writer").Cast.Model);
        var told = site.Settings.Single(s => s.Key == "roles.writer.description");
        Assert.Equal(("Writes for the site.", "settings/repositories/site.json"), (told.Effective.Value, told.Effective.File));
        Assert.Equal("settings/machine.json", Assert.Single(told.Declarations).Source.File);
    }

    /// <summary>The page has to say that a place lacks a role before it sends the work: the start itself is accepted.</summary>
    [Fact]
    public async Task A_role_no_place_has_starts_on_the_defaults_and_fails_after_the_press_where_there_are_none()
    {
        var window = await Interactive();
        async Task<(Views.RolePreview Preview, string Row)> Start()
        {
            var preview = (await Press(window, "home", "preview", new { role = "nobody" })).Preview!;
            var began = await Press(window, "home", "start", new { role = "nobody", text = "Paint it." });
            Assert.Null(began.Refusal);
            return (preview, "session/" + began.Session);
        }
        var (usual, _) = await Start();
        Assert.Equal(("scripted", null), (usual.Cast.Provider, usual.Missing));
        await Written(TurnRan);

        var view = (await Press(window, "settings", "read", new { scope = "machine" })).Settings!;
        Assert.True((await Press(window, "settings", "write", new { scope = "machine", revision = view.Revision, replaces = view.Hash,
            text = """{"version":1,"roles":{"writer":{"cast":{"provider":"scripted"}}}}""" })).InForce);
        var (none, row) = await Start();
        Assert.Equal("views.needProvider", none.Missing?.Key);
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Detail?.Key == "views.state.Failed"));
    }
}
