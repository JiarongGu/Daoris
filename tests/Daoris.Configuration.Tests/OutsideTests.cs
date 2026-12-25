using System.Text;
using System.Text.Json;
using Daoris.Hal;
using Daoris.Host;
using Daoris.Kernel;
using Daoris.Testing;
using Xunit;
using static Daoris.Configuration.ConfigurationService;

namespace Daoris.Configuration.Tests;

public sealed class OutsideTests
{
    const string Repo = "settings/repositories/garden.json";
    const string Config = """{"version":1,"repositoryFolder":"/work"}""";
    const string Machine = """
        {"version":1,"doors":{"publish":{"kind":"act.publish@1","is":"tool"}},
         "roles":{"reader":{"doors":{"publish":false}}}}
        """;

    static async Task<MemoryFiles> Files(string declaration)
    {
        var files = await Rig.Holding(("settings/machine.json", Encoding.UTF8.GetBytes(Machine)), (Repo, Encoding.UTF8.GetBytes(Config)));
        files.CreateFolder(FilePath.Parse("/work"));
        await files.WriteWholeAsync(FilePath.Parse("/work/daoris.json"), Encoding.UTF8.GetBytes(declaration));
        return files;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Reload_reads_beside_the_reader_and_switches_the_live_gate_when_ready(bool write)
    {
        var files = await Files("""{"rules":{"act.edit@1":false}}""");
        await using var rig = await Rig.Open(files);
        var here = Given.FromBody((await rig.Served(Prepare, "session=s attempt=1 role=writer repository=garden")).Body);
        await using var agent = rig.Kernel.Attach(here.Consumer!.Value);
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Platform.BeforeStat = path =>
        {
            if (path.Text != "/work") return Task.CompletedTask;
            held.TrySetResult();
            return resume.Task.WaitAsync(Patience.Token);
        };
        await files.WriteWholeAsync(FilePath.Parse("/work/daoris.json"), """{"rules":{"act.publish@1":false}}"""u8.ToArray());
        var saving = write ? rig.Served(Write, $"scope=repositories/garden replaces={Rig.Sha(Config)}", Config) : null;
        if (!write) await rig.Edit(Repo, Config);
        try
        {
            await held.Task.WaitAsync(Patience.Token);
            var preview = await rig.Served(Explain, "role=writer repository=garden").WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(here.Revision, Given.FromBody(preview.Body).Revision);
            var next = await rig.Served(Prepare, "session=t attempt=1 role=writer repository=garden").WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(here.Revision, Given.FromBody(next.Body).Revision);
        }
        finally { resume.TrySetResult(); }
        if (saving is not null) Assert.Equal(Written, (await saving).Kind);
        Assert.Equal(Changed, (await rig.Told()).Kind);
        Assert.Equal("Denied", await rig.Judged(agent, new("act.publish@1", "s")));
    }

    [Fact]
    public async Task Repairing_one_repository_adopts_a_shared_denial_even_after_another_already_loaded_it()
    {
        const string shared = """{"version":1,"outsideRules":["/work/shared"]}""";
        var files = await Rig.Holding(("settings/machine.json", Encoding.UTF8.GetBytes(Machine)),
            (Repo, """{"version":1,"outsideRules":["/work/shared","/work/extra"]}"""u8.ToArray()),
            ("settings/repositories/studio.json", Encoding.UTF8.GetBytes(shared)));
        files.CreateFolder(FilePath.Parse("/work"));
        var rules = FilePath.Parse("/work/shared");
        var extra = FilePath.Parse("/work/extra");
        await files.WriteWholeAsync(rules, "{}"u8.ToArray());
        await files.WriteWholeAsync(extra, """{"rules":{"act.edit@1":false}}"""u8.ToArray());
        await using var rig = await Rig.Open(files);
        async Task<Handle> Agent(string name) => rig.Kernel.Attach(Given.FromBody((await rig.Served(Prepare,
            $"session={name} attempt=1 role=writer repository={name}")).Body).Consumer!.Value);
        await using var garden = await Agent("garden");
        await using var studio = await Agent("studio");
        async Task<string> Reload()
        {
            var answer = await rig.Served(Write, $"scope=machine replaces={Rig.Sha(Machine)}", Machine);
            Assert.Equal(Written, answer.Kind);
            return JsonElement.Parse(answer.Body).GetProperty("revision").GetString()!;
        }
        await files.DeleteAsync(extra);
        await files.WriteWholeAsync(rules, """{"rules":{"act.publish@1":false}}"""u8.ToArray());
        var partial = await Reload();
        Assert.Equal("Denied", await rig.Judged(studio, new("act.publish@1", "studio")));
        Assert.Equal("Denied", await rig.Judged(garden, new("act.edit@1", "garden")));
        Assert.Equal("Admitted", await rig.Judged(garden, new("act.publish@1", "garden")));
        await files.WriteWholeAsync(extra, """{"rules":{"act.edit@1":false}}"""u8.ToArray());
        Assert.NotEqual(partial, await Reload());
        Assert.Equal("Denied", await rig.Judged(garden, new("act.publish@1", "garden")));
    }

    [Fact]
    public async Task A_repository_ask_clashing_with_a_later_workspace_denial_blocks_only_its_repository()
    {
        var files = await Rig.Holding((Repo, Encoding.UTF8.GetBytes(Config)), ("settings/workspaces/w.json", Encoding.UTF8.GetBytes(Machine)));
        files.CreateFolder(FilePath.Parse("/work"));
        await files.WriteWholeAsync(FilePath.Parse("/work/daoris.json"), """{"rules":{"act.publish@1":"ask"}}"""u8.ToArray());
        await using var rig = await Rig.Open(files);
        Assert.Equal(Repo, Assert.Single(rig.Record(), m => m.Message.Kind == Rejected).Message.Subject);
        var refused = await rig.Served(Prepare, "session=a attempt=1 role=reader workspace=w repository=garden");
        Assert.Equal(Refused, refused.Kind);
        Assert.Contains("loosen", refused.Text);
        var other = await rig.Served(Prepare, "session=b attempt=1 role=reader workspace=w repository=studio");
        Assert.Equal(Prepared, other.Kind);
        await using var agent = rig.Kernel.Attach(Given.FromBody(other.Body).Consumer!.Value);
        Assert.Equal("Denied", await rig.Judged(agent, new("act.publish@1", "b")));
    }

    [Fact]
    public async Task A_queue_clash_cannot_drop_an_outside_denial_when_there_is_no_snapshot()
    {
        var files = await Rig.Holding(("settings/machine.json", """{"version":1,"queues":{"q":"work.a@1"}}"""u8.ToArray()),
            (Repo, """{"version":1,"repositoryFolder":"/work","queues":{"q":"work.b@1"}}"""u8.ToArray()));
        files.CreateFolder(FilePath.Parse("/work"));
        await files.WriteWholeAsync(FilePath.Parse("/work/daoris.json"), """{"rules":{"act.publish@1":false}}"""u8.ToArray());
        await using var rig = await Rig.Open(files);
        var reply = await rig.Served(Prepare, "session=s attempt=1 role=writer repository=garden");
        Assert.Equal(Refused, reply.Kind);
        Assert.Contains("queues.q", reply.Text);
        Assert.Equal(Prepared, (await rig.Served(Prepare, "session=t attempt=1 role=writer repository=studio")).Kind);
    }

    [Fact]
    public async Task A_changed_repository_cannot_displace_an_existing_queue_or_lose_its_own_last_good_rules()
    {
        const string changed = """{"version":1,"repositoryFolder":"/work","queues":{"q":"work.b@1"}}""";
        var files = await Rig.Holding((Repo, Encoding.UTF8.GetBytes(Config)),
            ("settings/repositories/studio.json", """{"version":1,"queues":{"q":"work.a@1"}}"""u8.ToArray()));
        files.CreateFolder(FilePath.Parse("/work"));
        var path = FilePath.Parse("/work/daoris.json");
        await files.WriteWholeAsync(path, """{"rules":{"act.publish@1":false}}"""u8.ToArray());
        await using var rig = await Rig.Open(files);
        await files.WriteWholeAsync(path, "{}"u8.ToArray());
        await rig.Edit(Repo, changed);
        var rejected = await rig.Told();
        Assert.Equal((Rejected, Repo), (rejected.Kind, rejected.Subject));
        Assert.Equal(Written, (await rig.Served(Write, "scope=machine", Machine)).Kind);
        var garden = await rig.Served(Prepare, "session=a attempt=1 role=writer repository=garden");
        await using var agent = rig.Kernel.Attach(Given.FromBody(garden.Body).Consumer!.Value);
        Assert.Equal("Denied", await rig.Judged(agent, new("act.publish@1", "a")));
        Assert.Equal(Prepared, (await rig.Served(Prepare, "session=b attempt=1 role=writer repository=studio")).Kind);
    }

    [Fact]
    public async Task An_earlier_outside_ask_cannot_discard_a_later_repository_denial()
    {
        var files = await Rig.Holding(
            ("settings/machine.json", """{"version":1,"outsideRules":["/work/limits.json"]}"""u8.ToArray()),
            (Repo, Encoding.UTF8.GetBytes(Machine)));
        files.CreateFolder(FilePath.Parse("/work"));
        await files.WriteWholeAsync(FilePath.Parse("/work/limits.json"), """{"rules":{"act.publish@1":"ask"}}"""u8.ToArray());
        await using var rig = await Rig.Open(files);
        Assert.Contains("loosen", Assert.Single(rig.Record(), m => m.Message.Kind == Rejected).Message.Text);
        Assert.Equal(Refused, (await rig.Served(Prepare, "session=s attempt=1 role=reader repository=garden")).Kind);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\uFEFF")]
    public async Task An_invalid_install_cannot_discard_a_personal_denial_or_replace_a_valid_install(string preamble)
    {
        const string bad = """
            {"version":1,"outsideRules":["/work/missing.json"],"defaults":{"doors":{"publish":false}}}
            """;
        var bytes = preamble + bad;
        await using var rig = await Rig.Open(await Rig.Holding((Repo, Encoding.UTF8.GetBytes(bytes))));
        Assert.Equal(Refused, (await rig.Served(Prepare, "session=s attempt=1 role=writer repository=garden")).Kind);
        Assert.Equal(Refused, (await rig.Served(Write, $"scope=repositories/garden replaces={Rig.Sha(bytes)}", bad)).Kind);
    }

    [Fact]
    public async Task Settings_registers_a_repository_in_force_at_once_and_still_refuses_outside_rules_a_missing_folder_and_a_second_name()
    {
        var files = await Files("""{"rules":{}}""");
        files.CreateFolder(FilePath.Parse("/work/next"));
        await files.WriteWholeAsync(FilePath.Parse("/work/next/daoris.json"), "{}"u8.ToArray());
        await using var rig = await Rig.Open(files);
        Task<Message> Save(string name, string text, string? replaces = null) =>
            rig.Served(Write, $"scope=repositories/{name} replaces={replaces ?? ""} editor=settings", text);
        var registered = await Save("studio", """{"version":1,"repositoryFolder":"/work/next","mainLine":"trunk","workspace":"w"}""");
        Assert.Equal(Written, registered.Kind);
        Assert.True(JsonDocument.Parse(registered.Body).RootElement.GetProperty("inForce").GetBoolean());
        var told = JsonDocument.Parse((await rig.Told()).Body).RootElement.GetProperty("repositories").EnumerateArray()
            .Single(r => r.GetProperty("name").GetString() == "studio");
        Assert.Equal(("/work/next", "trunk", "w"), (told.GetProperty("folder").GetString(), told.GetProperty("line").GetString(), told.GetProperty("workspace").GetString()));
        var again = await Save("alias", """{"version":1,"repositoryFolder":"/work/next/"}""");
        Assert.Equal(Refused, again.Kind);
        Assert.Contains("studio", again.Text);
        files.CreateFolder(FilePath.Parse("/work/NEXT"));
        await files.WriteWholeAsync(FilePath.Parse("/work/NEXT/daoris.json"), "{}"u8.ToArray());
        Assert.Equal(Written, (await Save("separate", """{"version":1,"repositoryFolder":"/work/NEXT"}""")).Kind);
        var missing = await Save("ghost", """{"version":1,"repositoryFolder":"/work/ghost"}""");
        Assert.Equal(Refused, missing.Kind);
        var outside = await Save("rules", """{"version":1,"repositoryFolder":"/work","outsideRules":["/work/daoris.json"]}""");
        Assert.Equal(Refused, outside.Kind);
        Assert.Contains("outsideRules", outside.Text);
        var own = await Save("garden", """{"version":1,"repositoryFolder":"/work","mainLine":"trunk"}""", Rig.Sha(Config));
        Assert.Equal(Written, own.Kind);
    }

    // A mapped drive letter and the share's own name lead to one folder, and so does a link.
    [Fact]
    public async Task A_registered_folder_is_refused_by_any_other_name_that_leads_to_it_and_taken_again_once_it_does_not()
    {
        var files = await Files("""{"rules":{}}""");
        foreach (var name in new[] { "/drive/app", "/server/app", "/server/other" })
        {
            files.CreateFolder(FilePath.Parse(name));
            await files.WriteWholeAsync(FilePath.Parse(name + "/daoris.json"), "{}"u8.ToArray());
        }
        files.ResolveFolder = path => path.Text == "/drive/app" ? FilePath.Parse("/server/app") : path;
        await using var rig = await Rig.Open(files);
        Task<Message> Save(string name, string folder) =>
            rig.Served(Write, $"scope=repositories/{name} replaces= editor=settings", $$"""{"version":1,"repositoryFolder":"{{folder}}"}""");
        Assert.Equal(Written, (await Save("studio", "/drive/app")).Kind);
        var again = await Save("alias", "/server/app");
        Assert.Equal(Refused, again.Kind);
        Assert.Contains("/server/app is already registered as studio at /drive/app", again.Text);
        Assert.Equal(Written, (await Save("other", "/server/other")).Kind);
        // The letter was given to another share since, and nothing read the settings again.
        files.ResolveFolder = path => path;
        Assert.Equal(Written, (await Save("alias", "/server/app")).Kind);
    }

    [Fact]
    public async Task A_folder_with_no_daoris_json_is_refused_as_no_repository()
    {
        var files = await Files("""{"rules":{}}""");
        files.CreateFolder(FilePath.Parse("/work/bare"));
        await using var rig = await Rig.Open(files);
        var bare = await rig.Served(Write, "scope=repositories/bare replaces= editor=settings", """{"version":1,"repositoryFolder":"/work/bare"}""");
        Assert.Equal(Refused, bare.Kind);
        Assert.Contains("daoris.json", bare.Text);
    }

    [Fact]
    public async Task Two_files_on_disk_naming_one_folder_leave_one_registration_in_the_list_told()
    {
        var files = await Rig.Holding(("settings/machine.json", Encoding.UTF8.GetBytes(Machine)),
            (Repo, Encoding.UTF8.GetBytes(Config)), ("settings/repositories/alias.json", Encoding.UTF8.GetBytes(Config)));
        files.CreateFolder(FilePath.Parse("/work"));
        await files.WriteWholeAsync(FilePath.Parse("/work/daoris.json"), """{"rules":{}}"""u8.ToArray());
        await using var rig = await Rig.Open(files);
        files.CreateFolder(FilePath.Parse("/work/next"));
        await files.WriteWholeAsync(FilePath.Parse("/work/next/daoris.json"), "{}"u8.ToArray());
        Assert.Equal(Written, (await rig.Served(Write, "scope=repositories/extra replaces= editor=settings", """{"version":1,"repositoryFolder":"/work/next"}""")).Kind);
        var told = await rig.Told();
        while (!told.Body.Contains("extra")) told = await rig.Told();
        var folders = JsonDocument.Parse(told.Body).RootElement.GetProperty("repositories").EnumerateArray()
            .Count(r => r.GetProperty("folder").GetString() == "/work");
        Assert.Equal(1, folders);
    }

    [Fact]
    public async Task An_edited_registration_refused_for_a_taken_folder_is_not_kept_beside_the_name_that_took_it()
    {
        var files = await Files("""{"rules":{}}""");
        await using var rig = await Rig.Open(files);
        // The new alias sorts before garden and takes the folder; garden's edit is refused, and its last good reading must not stay.
        await files.WriteWholeAsync(FilePath.Parse("/agent-home/settings/repositories/alias.json"), Encoding.UTF8.GetBytes(Config));
        await files.WriteWholeAsync(FilePath.Parse("/agent-home/" + Repo), """{"version":1,"repositoryFolder":"/work","mainLine":"trunk"}"""u8.ToArray());
        Assert.Equal(Written, (await rig.Served(Write, $"scope=machine replaces={Rig.Sha(Machine)}", Machine)).Kind);
        var told = await rig.Told();
        while (!told.Body.Contains("alias")) told = await rig.Told();
        var names = JsonDocument.Parse(told.Body).RootElement.GetProperty("repositories").EnumerateArray()
            .Where(r => r.GetProperty("folder").GetString() == "/work").Select(r => r.GetProperty("name").GetString()!).ToArray();
        Assert.Equal(["alias"], names);
    }

    [Fact]
    public void The_editor_no_longer_holds_back_repositoryFolder_but_still_holds_back_outside_rules()
    {
        var (text, excluded, _) = SettingsEditor.Read("settings/repositories/garden.json",
            """{"version":1,"repositoryFolder":"/work","mainLine":"main","outsideRules":["/work/a.json"]}""");
        Assert.Equal(["outsideRules"], excluded.Select(e => e.Path));
        Assert.Contains("repositoryFolder", text);
        Assert.Contains("mainLine", text);
    }

    [Fact]
    public async Task A_checkout_adds_a_typed_action_and_its_outside_file_binds_only_that_repository()
    {
        var files = await Files("""
            {"checks":[],"doors":{"pick":{"kind":"act.pick@1","is":"tool","description":"Pick fruit","input":{"required":["name"]}}},
             "outsideRules":["garden.rules.json"]}
            """);
        await files.WriteWholeAsync(FilePath.Parse("/work/garden.rules.json"), """{"rules":{"act.publish@1":false}}"""u8.ToArray());
        await using var rig = await Rig.Open(files);
        var here = Given.FromBody((await rig.Served(Prepare, "session=a attempt=1 role=writer repository=garden")).Body);
        var there = Given.FromBody((await rig.Served(Prepare, "session=b attempt=1 role=writer repository=other")).Body);
        Assert.Equal("Pick fruit", here.Doors["pick"].Description);
        var read = ScopeReading.FromBody((await rig.Served(ReadScope, "scope=repositories/garden")).Body);
        var outside = Assert.Single(read.Settings, s => s.Key == "outsideRules");
        Assert.Equal("/work/daoris.json", Assert.Single(outside.Declarations).Source.File);
        Assert.Contains("garden.rules.json", outside.Effective.Value);
        Assert.False(outside.Modified);
        Assert.Equal("[]", outside.Json);
        Assert.Throws<JsonException>(() => here.Doors["pick"].ValidateInput(JsonElement.Parse("{}")));
        Assert.DoesNotContain("pick", there.Doors.Keys);
        await using var garden = rig.Kernel.Attach(here.Consumer!.Value);
        await using var other = rig.Kernel.Attach(there.Consumer!.Value);
        Assert.Equal("Denied", await rig.Judged(garden, new("act.publish@1", "work")));
        Assert.Equal("Admitted", await rig.Judged(other, new("act.publish@1", "work")));
    }

    [Fact]
    public async Task A_checkouts_rule_loosens_no_starters_action_and_the_persons_own_declaration_there_still_counts()
    {
        var files = await Files("""{"rules":{"act.split@1":"ask"},"doors":{"pick":{"kind":"act.pick@1","is":"tool"}}}""");
        await files.WriteWholeAsync(FilePath.Parse($"{Rig.Home}/{Repo}"), """{"version":1,"repositoryFolder":"/work","doors":{"stop":{"kind":"act.stop@1","is":"mcp"}},"roles":{"lead":{"doors":{"split":"allow"}}}}"""u8.ToArray());
        await using var rig = await Rig.Open(files);
        var here = Given.FromBody((await rig.Served(Prepare, "session=s attempt=1 role=writer repository=garden")).Body);
        Assert.Equal((Cell.Refused, Cell.Allow), (here.Doors["split"].Cell, here.Doors["pick"].Cell));
        Assert.Equal((DoorIs.Mcp, Cell.Allow), (here.Doors["stop"].Is, here.Doors["stop"].Cell));
        await using var agent = rig.Kernel.Attach(here.Consumer!.Value);
        Assert.Equal("Denied", await rig.Judged(agent, new("act.split@1", "s")));
        // Handing on is allowed to the lead and asked for here, so changing what it handed on is asked for too. The person can still say otherwise of it.
        var read = ScopeReading.FromBody((await rig.Served(ReadScope, "scope=repositories/garden permissionRole=lead")).Body);
        var redirect = read.Settings.Single(s => s.Key == "roles.lead.doors.redirect");
        Assert.Equal(("ask", "/work/daoris.json", "rules.act.split@1"), (redirect.Effective.Value, redirect.Effective.File, redirect.Effective.Path));
        Assert.Equal((false, true), (redirect.Modified, redirect.Path is not null));
        Assert.Equal(Cell.Ask, read.Permissions!.Doors.Single(d => d.Name == "redirect").Decision!.Verdict);
    }

    [Fact]
    public async Task An_outside_ask_cannot_be_saved_as_an_always_or_disappear_on_an_unreadable_reload()
    {
        var files = await Rig.Holding(("settings/machine.json", Encoding.UTF8.GetBytes(Machine)),
            ("settings/workspaces/w.json", """{"version":1,"outsideRules":["/work/limits.json"]}"""u8.ToArray()));
        files.CreateFolder(FilePath.Parse("/work"));
        var path = FilePath.Parse("/work/limits.json");
        await files.WriteWholeAsync(path, """{"rules":{"act.edit@1":"ask"}}"""u8.ToArray());
        await using var rig = await Rig.Open(files);
        var given = Given.FromBody((await rig.Served(Prepare, "session=s attempt=1 role=writer workspace=w")).Body);
        await using var agent = rig.Kernel.Attach(given.Consumer!.Value);
        await files.DeleteAsync(path);
        await rig.Edit("settings/rooms/m.json", """{"version":1}""");
        var rejected = await rig.Told();
        Assert.Equal(Rejected, rejected.Kind);
        Assert.Contains("limits.json", rejected.Text);
        var permission = rig.Judged(agent, new("act.edit@1", "s"));
        var ask = await rig.Asked();
        Assert.Empty(WindowCard.Read(ask.Message.Message).Always ?? []);
        await rig.Answer(ask, "refuse", text: "blocked");
        Assert.Equal("blocked", await permission);
    }

    [Theory]
    [InlineData("""{"doors":{"publish":{"kind":"act.other@1","is":"own"}}}""", "publish")]
    [InlineData("""{"rules":{"act.publish@1":"allow"}}""", "allow")]
    [InlineData("""{"rules":{"act.publish@1":"ask"}}""", "publish")]
    [InlineData("""{"doors":{"all":{"is":"tool","kind":"*"}}}""", "all")]
    [InlineData("""{"outsideRules":["missing.json"]}""", "missing.json")]
    // A checkout brings actions of its own. Who has one of the starters' is for the person's settings to say.
    [InlineData("""{"doors":{"split":{"kind":"act.split@1","is":"tool"}}}""", "doors.split")]
    [InlineData("""{"doors":{"reassign":{"kind":"act.reassign@1","is":"tool"}}}""", "doors.reassign")]
    [InlineData("""{"doors":{"record":{"kind":"act.record@1","is":"tool"}}}""", "doors.record")]
    public async Task Reject_a_bad_extension_with_its_reason_before_preparing_a_session(string declaration, string why)
    {
        await using var rig = await Rig.Open(await Files(declaration));
        var rejected = Assert.Single(rig.Record(), r => r.Message.Kind == Rejected);
        Assert.Contains(why, rejected.Message.Text);
        Assert.Equal(Refused, (await rig.Served(Prepare, "session=s attempt=1 role=reader repository=garden")).Kind);
        Assert.Empty(rig.Opened());
    }

    [Theory]
    [InlineData("""{"queues":{"steal":"act.plugin.p.x@1"}}""", "steal")]
    public void Refuse_an_incomplete_tool_or_competing_queue_on_read(string fields, string key)
    {
        var text = """{"version":1,"repositoryFolder":"/work",""" + fields[1..];
        Assert.Contains(key, Assert.Throws<FormatException>(() => SettingsFile.Read(Wiring.Core, text, Scope.Repository("garden"))).Message);
    }
}
